import socket
import json
import math
import random
import os
import time

# --- CONFIGURATION ---
HOST = '127.0.0.1'
PORT = 5005 # Matches your server port
Q_FILE = "q_table.json"

# The AI's Toolkit
ACTIONS = ["APPROACH", "RETREAT", "STRAFE", "SHOOT", "BUILD", "IDLE"]

# Hyperparameters (The "Personality" of the Learner)
ALPHA = 0.1     # Learning Rate: How fast we override old beliefs
GAMMA = 0.9     # Discount Factor: How much we care about future rewards
EPSILON = 0.3   # Exploration Rate: 30% chance to try something random

q_table = {}

def load_q_table():
    global q_table
    if os.path.exists(Q_FILE):
        try:
            with open(Q_FILE, 'r') as f:
                q_table = json.load(f)
            print(f"[Trainer] Loaded Intelligence from {Q_FILE}")
        except:
            print("[Trainer] Failed to load Q-Table, starting fresh.")

def save_q_table():
    with open(Q_FILE, 'w') as f:
        json.dump(q_table, f)

def get_state_key(player, enemy):
    """Buckets complex 3D data into a simple string for the Q-Table."""
    if not enemy: return "NO_ENEMY"
    
    # 1. Health Bucket
    hp = "CRIT" if player['Health'] < 30 else "FINE"
    
    # 2. Distance Bucket
    dist = math.sqrt((player['Position']['X'] - enemy['Position']['X'])**2 + 
                     (player['Position']['Z'] - enemy['Position']['Z'])**2)
    
    if dist < 5: d_state = "CLOSE"
    elif dist < 15: d_state = "MID"
    else: d_state = "FAR"
    
    return f"{hp}_{d_state}"

def choose_action(state):
    # Exploration: Try random stuff to discover new tactics
    if random.uniform(0, 1) < EPSILON:
        return random.choice(ACTIONS)
    
    # Exploitation: Do what we know works
    if state not in q_table:
        q_table[state] = {a: 0.0 for a in ACTIONS}
    
    return max(q_table[state], key=q_table[state].get)

def send_action(sock, action, player, enemy):
    cmd = {
        "MoveInput": {"X": 0.0, "Y": 0.0},
        "LookDirection": enemy['Position'] if enemy else {"X": 0, "Y": 0, "Z": 0},
        "Shoot": False, "Build": False, 
        "DebugColor": {"X": 1.0, "Y": 1.0, "Z": 1.0} # White = Thinking
    }

    # Physics Translation
    if enemy:
        dx = enemy['Position']['X'] - player['Position']['X']
        dz = enemy['Position']['Z'] - player['Position']['Z']
        length = math.sqrt(dx*dx + dz*dz) or 1
        nx, nz = dx/length, dz/length

        if action == "APPROACH": cmd['MoveInput'] = {"X": nx, "Y": nz}
        elif action == "RETREAT": cmd['MoveInput'] = {"X": -nx, "Y": -nz}
        elif action == "STRAFE": cmd['MoveInput'] = {"X": -nz, "Y": nx}
        elif action == "SHOOT": 
            cmd['Shoot'] = True
            cmd['DebugColor'] = {"X": 1.0, "Y": 1.0, "Z": 0.0} # Yellow
        elif action == "BUILD": 
            cmd['Build'] = True
            cmd['DebugColor'] = {"X": 0.0, "Y": 0.0, "Z": 1.0} # Blue

    sock.sendall((json.dumps(cmd) + "\n").encode('utf-8'))

def calculate_reward(prev, curr):
    reward = -1 # Living penalty (encourages ending fights quickly)
    
    # Big Penalties/Rewards
    if not curr['Player']['IsAlive']: return -100 # Death is bad
    
    # Wall Collision Penalty (Encourages changing course)
    if curr['Player'].get('IsCollidingWithWall', False):
        reward -= 5
    
    # Did we hurt the enemy?
    prev_enemy_hp = prev['Enemies'][0]['Health'] if prev['Enemies'] else 0
    curr_enemy_hp = curr['Enemies'][0]['Health'] if curr['Enemies'] else 0
    if curr_enemy_hp < prev_enemy_hp: reward += 20 

    # Did we get hurt?
    if curr['Player']['Health'] < prev['Player']['Health']: reward -= 10

    return reward

def train_loop():
    load_q_table()
    sock = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    
    try:
        sock.connect((HOST, PORT))
        print(f"[Trainer] Connected to Gym on port {PORT}")
    except:
        print("[Trainer] Engine offline.")
        return

    file = sock.makefile('r', encoding='utf-8')
    
    prev_state_data = None
    prev_q_key = None
    prev_action = None
    step_count = 0

    while True:
        line = file.readline()
        if not line: break
        
        try:
            curr_state_data = json.loads(line)
            player = curr_state_data['Player']
            enemy = curr_state_data['Enemies'][0] if curr_state_data['Enemies'] else None
            curr_q_key = get_state_key(player, enemy)

            # --- LEARNING STEP ---
            if prev_state_data and prev_action:
                reward = calculate_reward(prev_state_data, curr_state_data)
                
                # Ensure keys exist
                if prev_q_key not in q_table: q_table[prev_q_key] = {a: 0.0 for a in ACTIONS}
                if curr_q_key not in q_table: q_table[curr_q_key] = {a: 0.0 for a in ACTIONS}
                
                old_val = q_table[prev_q_key][prev_action]
                next_max = max(q_table[curr_q_key].values())
                
                # The Bellman Equation
                new_val = (1 - ALPHA) * old_val + ALPHA * (reward + GAMMA * next_max)
                q_table[prev_q_key][prev_action] = new_val

                # Periodic Autosave
                step_count += 1
                if step_count % 100 == 0:
                    save_q_table()
                    print(f"Step {step_count} | Saved Q-Table")

            # --- ACTION STEP ---
            action = choose_action(curr_q_key)
            send_action(sock, action, player, enemy)

            prev_state_data = curr_state_data
            prev_q_key = curr_q_key
            prev_action = action

        except Exception as e:
            print(f"Error: {e}")
            break

if __name__ == "__main__":
    train_loop()
    sock.close()
