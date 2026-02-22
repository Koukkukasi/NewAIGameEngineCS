import socket
import json
import math
import random
import torch
import numpy as np
import sys
import os
from dqn_brain import Agent

# --- CONFIGURATION ---
HOST = '127.0.0.1'
PORT = 5005
# EXPANDED ACTION SPACE: 12 tactical movements 🎮
ACTIONS = [
    "APPROACH",         # Move toward enemy
    "RETREAT",          # Move away from enemy
    "STRAFE_LEFT",      # Circle strafe left
    "STRAFE_RIGHT",     # Circle strafe right
    "APPROACH_LEFT",    # Diagonal approach (left)
    "APPROACH_RIGHT",   # Diagonal approach (right)
    "RETREAT_LEFT",     # Diagonal retreat (left)
    "RETREAT_RIGHT",    # Diagonal retreat (right)
    "SHOOT",            # Fire weapon (stationary)
    "SHOOT_APPROACH",   # Aggressive advance + fire
    "SHOOT_RETREAT",    # Tactical withdrawal + fire
    "IDLE"              # Hold position
]
INPUT_SIZE = 22 # 11 Base + 9 Exploration Grid + 2 RPG Stats
OUTPUT_SIZE = len(ACTIONS)

# DEFAULT IDENTITY (RED SQUARE = CLIENT 0)
AGENT_NAME = "RED"
BRAIN_FILE = "brain_red_rpg.pth"

# Handle Arguments: python train_dqn.py --name RED
if len(sys.argv) > 2 and sys.argv[1] == "--name":
    AGENT_NAME = sys.argv[2].upper()
    BRAIN_FILE = f"brain_{sys.argv[2].lower()}.pth"
    print(f"[Neuro-Link] Identity Assigned: {AGENT_NAME}")
    print(f"[Neuro-Link] Memory Storage: {BRAIN_FILE}")
    
def get_safe(obj, key, default=None):
    """Defensive getter to handle PascalCase/camelCase/lowercase inconsistencies."""
    if obj is None: return default
    if not isinstance(obj, dict): return default
    
    if key in obj: return obj[key]
    
    # Try all permutations to be safe
    for k in [key, key.lower(), key[0].lower() + key[1:], key.upper()]:
        if k in obj: return obj[k]
    return default

def connect_engine():
    s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    try:
        s.connect((HOST, PORT))
        print(f"[{AGENT_NAME}] Connected to Engine on port {PORT}")
        
        # --- NEW: IDENTITY HANDSHAKE ---
        s.sendall(f"IDENTITY {AGENT_NAME}\n".encode('utf-8'))
        return s
    except Exception as e:
        print(f"[{AGENT_NAME}] Engine offline: {e}")
        return None

def normalize_state(me, opponent, projectiles, health_packs, ammo_packs):
    if not me:
        return [0.0] * INPUT_SIZE
    
    # 1. My Health
    norm_health = get_safe(me, 'Health') / 100.0 if get_safe(me, 'Health') is not None else 1.0

    # 2. Opponent Position
    norm_dist = 1.0
    dir_x, dir_z = 0, 0
    if opponent:
        my_pos = get_safe(me, 'Position')
        opp_pos = get_safe(opponent, 'Position')
        if my_pos and opp_pos:
            dx = get_safe(opp_pos, 'X') - get_safe(my_pos, 'X')
            dz = get_safe(opp_pos, 'Z') - get_safe(my_pos, 'Z')
            dist = math.sqrt(dx*dx + dz*dz)
            norm_dist = min(dist, 50.0) / 50.0
            if dist > 0:
                dir_x = dx / dist
                dir_z = dz / dist

    # 3. Danger Sense (Nearest Projectile)
    is_danger = 0.0
    for p in projectiles:
        p_pos = get_safe(p, 'Position')
        if not p_pos: continue
        my_pos = get_safe(me, 'Position')
        my_x, my_z = get_safe(my_pos, 'X'), get_safe(my_pos, 'Z')
        p_dist = math.sqrt((get_safe(p_pos, 'X') - my_x)**2 + 
                           (get_safe(p_pos, 'Z') - my_z)**2)
        if p_dist < 8.0:
            is_danger = 1.0
            break

    # 4. Nearest Health Pack
    hp_dist_norm = 1.0
    hp_dir_x, hp_dir_z = 0, 0
    available_hps = [hp for hp in health_packs if get_safe(hp, 'IsAvailable')]
    if available_hps:
        my_pos = get_safe(me, 'Position')
        my_x, my_z = get_safe(my_pos, 'X'), get_safe(my_pos, 'Z')
        dists = []
        for hp in available_hps:
            pos = get_safe(hp, 'Position')
            dists.append((math.sqrt((get_safe(pos, 'X') - my_x)**2 + (get_safe(pos, 'Z') - my_z)**2), hp))
        dists.sort(key=lambda x: x[0])
        best_hp_dist, best_hp = dists[0]
        hp_dist_norm = min(best_hp_dist, 50.0) / 50.0
        if best_hp_dist > 0:
            hp_dir_x = (get_safe(get_safe(best_hp, 'Position'), 'X') - my_x) / best_hp_dist
            hp_dir_z = (get_safe(get_safe(best_hp, 'Position'), 'Z') - my_z) / best_hp_dist

    # 5. Nearest Ammo Pack
    ammo_dist_norm = 1.0
    ammo_dir_x, ammo_dir_z = 0, 0
    available_ammos = [ap for ap in ammo_packs if get_safe(ap, 'IsAvailable')]
    if available_ammos:
        my_pos = get_safe(me, 'Position')
        my_x, my_z = get_safe(my_pos, 'X'), get_safe(my_pos, 'Z')
        dists = []
        for ap in available_ammos:
            pos = get_safe(ap, 'Position')
            dists.append((math.sqrt((get_safe(pos, 'X') - my_x)**2 + (get_safe(pos, 'Z') - my_z)**2), ap))
        dists.sort(key=lambda x: x[0])
        best_ammo_dist, best_ammo = dists[0]
        ammo_dist_norm = min(best_ammo_dist, 50.0) / 50.0
        if best_ammo_dist > 0:
            ammo_dir_x = (get_safe(get_safe(best_ammo, 'Position'), 'X') - my_x) / best_ammo_dist
            ammo_dir_z = (get_safe(get_safe(best_ammo, 'Position'), 'Z') - my_z) / best_ammo_dist

    # 6. Exploration Grid (3x3 Local Memory) 🗺️
    # 0 = Unknown, 1 = Visited
    expl_grid = []
    my_pos = get_safe(me, 'Position')
    if my_pos:
        ctx = int(get_safe(my_pos, 'X') / TILE_SIZE)
        ctz = int(get_safe(my_pos, 'Z') / TILE_SIZE)
        for dz in [-1, 0, 1]:
            for dx in [-1, 0, 1]:
                if (ctx + dx, ctz + dz) in VISITED_TILES:
                    expl_grid.append(1.0)
                else:
                    expl_grid.append(0.0)
    else:
        expl_grid = [0.0] * 9

    # 7. RPG Stats (Level + XP) 🛡️✨
    norm_level = 0.0
    norm_xp = 0.0
    if me:
        lvl = get_safe(me, 'Level', 1)
        curr_xp = get_safe(me, 'CurrentXP', 0.0)
        max_xp = get_safe(me, 'MaxXP', 100.0)
        
        norm_level = min(lvl, 20.0) / 20.0 # Normalize assuming max level 20
        norm_xp = curr_xp / max_xp if max_xp > 0 else 0.0

    return [norm_health, norm_dist, dir_x, dir_z, is_danger, 
            hp_dist_norm, hp_dir_x, hp_dir_z, 
            ammo_dist_norm, ammo_dir_x, ammo_dir_z] + expl_grid + [norm_level, norm_xp]

def send_action(sock, action_idx, me, opponent):
    action_str = ACTIONS[action_idx]
    
    # Define debug colors based on Identity (Use x,y,z for CamelCase JSON compat)
    debug_color = {"x": 1.0, "y": 0.2, "z": 0.2} # Red Default
    if AGENT_NAME == "BLUE" or AGENT_NAME == "PURPLE":
        debug_color = {"x": 0.5, "y": 0.0, "z": 1.0} # Purple/Blue
    
    cmd = {
        "moveInput": {"x": 0.0, "y": 0.0},
        "lookDirection": get_safe(opponent, 'position') if opponent else {"x": 0, "y": 0, "z": 0},
        "shoot": False, "build": False, 
        "debugColor": debug_color
    }

    if me and opponent:
        my_pos = get_safe(me, 'Position')
        opp_pos = get_safe(opponent, 'Position')
        if my_pos and opp_pos:
            dx = get_safe(opp_pos, 'X') - get_safe(my_pos, 'X')
            dz = get_safe(opp_pos, 'Z') - get_safe(my_pos, 'Z')
            dist = math.sqrt(dx*dx + dz*dz) or 1
            nx, nz = dx/dist, dz/dist  # Toward enemy
            sx, sz = -nz, nx  # Strafe direction (perpendicular)

            # --- 12 TACTICAL ACTIONS ---
            if action_str == "APPROACH": 
                cmd['moveInput'] = {"x": nx, "y": nz}
            elif action_str == "RETREAT": 
                cmd['moveInput'] = {"x": -nx, "y": -nz}
            elif action_str == "STRAFE_LEFT": 
                cmd['moveInput'] = {"x": sx, "y": sz}
            elif action_str == "STRAFE_RIGHT": 
                cmd['moveInput'] = {"x": -sx, "y": -sz}
            elif action_str == "APPROACH_LEFT": 
                cmd['moveInput'] = {"x": (nx + sx) * 0.7, "y": (nz + sz) * 0.7}
            elif action_str == "APPROACH_RIGHT": 
                cmd['moveInput'] = {"x": (nx - sx) * 0.7, "y": (nz - sz) * 0.7}
            elif action_str == "RETREAT_LEFT": 
                cmd['moveInput'] = {"x": (-nx + sx) * 0.7, "y": (-nz + sz) * 0.7}
            elif action_str == "RETREAT_RIGHT": 
                cmd['moveInput'] = {"x": (-nx - sx) * 0.7, "y": (-nz - sz) * 0.7}
            elif action_str == "SHOOT": 
                cmd['shoot'] = True
            elif action_str == "SHOOT_APPROACH": 
                cmd['shoot'] = True
                cmd['moveInput'] = {"x": nx * 0.5, "y": nz * 0.5}  # Slower when shooting
            elif action_str == "SHOOT_RETREAT": 
                cmd['shoot'] = True
                cmd['moveInput'] = {"x": -nx * 0.5, "y": -nz * 0.5}
            # IDLE = no movement (default)

    sock.sendall((json.dumps(cmd) + "\n").encode('utf-8'))


# --- STATE MEMORY ---
VISITED_TILES = set()
TILE_SIZE = 8.0 # Approx grid size for exploration quantization

def calculate_reward(curr_json, prev_json, state_vec):
    """
    Priority: Use the reward signal DIRECTLY from the engine.
    The Engine handles perspective: state.Player is ALWAYS the local script's agent.
    """
    total_reward = 0.0
    
    me = get_safe(curr_json, 'Player')
    if not me: return 0.0

    # 1. Authoritative Engine Signal 🧠
    engine_reward = get_safe(curr_json, 'LastReward')
    if engine_reward is not None and abs(float(engine_reward)) > 0.0001:
        total_reward += float(engine_reward)

    # 2. Death Penalty
    if not get_safe(me, 'IsAlive', True):
        return -100.0 # Instant fail, override everything
            
    # 3. Exploration Reward (Memory Based) 🗺️✨
    pos = get_safe(me, 'Position')
    if pos:
        # Quantize position to tile grid
        tx = int(get_safe(pos, 'X') / TILE_SIZE)
        tz = int(get_safe(pos, 'Z') / TILE_SIZE)
        tile_key = (tx, tz)
        
        if tile_key not in VISITED_TILES:
            VISITED_TILES.add(tile_key)
            total_reward += 1.0 # NEW TILE DISCOVERED!

    # 4. Time Penalty (Idle deterrent)
    total_reward -= 0.01 

    # --- 5. ROLE SPECIFIC REWARDS (Strategic Divergence) 🎭 ---
    if prev_json:
        prev_me = get_safe(prev_json, 'Player')
        if prev_me:
            # Calculate Deltas
            delta_kills = get_safe(me, 'Kills', 0) - get_safe(prev_me, 'Kills', 0)
            delta_diamonds = get_safe(me, 'DiamondsCollected', 0) - get_safe(prev_me, 'DiamondsCollected', 0)
            delta_reward = get_safe(me, 'LastReward', 0) - get_safe(prev_me, 'LastReward', 0)
            
            # RED: THE BERSERKER 🔴💀
            if AGENT_NAME == "RED":
                # Bloodlust: Huge Bonus for Kills
                if delta_kills > 0:
                    print(f"[{AGENT_NAME}] 🩸 KILL CONFIRMED! (+100.0)")
                    total_reward += 100.0
                
                # Hit Confirmation: Reward dealing damage (delta reward != kill)
                if delta_reward > 0 and delta_kills == 0:
                    total_reward += 0.5 * min(delta_reward / 10.0, 5.0)  # Cap at +2.5 per hit
                
                # Aggression: Reward being close to enemy (In Your Face!)
                enemies = get_safe(curr_json, 'Enemies')
                if enemies:
                    opp = enemies[0]
                    opp_pos = get_safe(opp, 'Position')
                    if opp_pos and pos:
                        dist = math.sqrt((get_safe(opp_pos, 'X') - get_safe(pos, 'X'))**2 + 
                                       (get_safe(opp_pos, 'Z') - get_safe(pos, 'Z'))**2)
                        if dist < 8.0: 
                             total_reward += 0.3 # Close Quarters Combat Bonus
                        elif dist > 30.0:
                             total_reward -= 0.2 # Cowardice Penalty - stronger!
                else:
                    # No enemies visible = BAD for Berserker (should be hunting!)
                    total_reward -= 0.1  # Idle penalty
                
            # BLUE: THE SCOUT 🔵👟
            elif AGENT_NAME == "BLUE":
                # Mission: Secure Resources
                if delta_diamonds > 0:
                    print(f"[{AGENT_NAME}] 💎 DIAMOND SECURED! (+50.0)")
                    total_reward += 50.0
                
                # Exploration Bonus: Reward moving toward unexplored areas
                if delta_reward > 0:
                    total_reward += 0.3 * min(delta_reward / 50.0, 2.0)
                    
                # Survival Protocol: Penalize Combat Proximity
                enemies = get_safe(curr_json, 'Enemies')
                if enemies:
                    opp = enemies[0]
                    opp_pos = get_safe(opp, 'Position')
                    if opp_pos and pos:
                        dist = math.sqrt((get_safe(opp_pos, 'X') - get_safe(pos, 'X'))**2 + 
                                       (get_safe(opp_pos, 'Z') - get_safe(pos, 'Z'))**2)
                        if dist < 15.0: # Danger Zone!
                            total_reward -= 0.8 # Panic penalty - stronger!
                        elif dist > 25.0:
                            total_reward += 0.2 # Safety Bonus - stronger!
                
                # Loot Proximity Bonus: Reward moving toward pickups
                health_packs = get_safe(curr_json, 'HealthPacks')
                if health_packs:
                    available_hps = [hp for hp in health_packs if get_safe(hp, 'IsAvailable')]
                    if available_hps:
                        hp_pos = get_safe(available_hps[0], 'Position')
                        if hp_pos and pos:
                            hp_dist = math.sqrt((get_safe(hp_pos, 'X') - get_safe(pos, 'X'))**2 + 
                                              (get_safe(hp_pos, 'Z') - get_safe(pos, 'Z'))**2)
                            if hp_dist < 10.0:
                                total_reward += 0.2 # Close to loot!
    
    return total_reward 

def run_dqn():
    agent = Agent(INPUT_SIZE, OUTPUT_SIZE, BRAIN_FILE) 
    sock = connect_engine()
    if not sock: return

    # Increase buffer size for large map JSON
    sock.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 1024 * 1024)
    file = sock.makefile('r', encoding='utf-8', errors='ignore')
    
    # Client 0 (RED) = Player, Client 1 (GREEN) = Enemy
    my_id = 0 if AGENT_NAME == "RED" else 1

    prev_state_vec = None
    prev_action_idx = None
    prev_json = None
    
    # --- TRAINING PROGRESS METRICS ---
    step_count = 0
    total_reward = 0.0
    episode_reward = 0.0
    
    print(f"[{AGENT_NAME}] Neural Network Initialized. Training Started...")

    while True:
        line = file.readline()
        if not line: break
        
        # Skip tiny/empty lines
        if len(line) < 10:
            continue
        
        if random.random() < 0.01:
            print(f"[{AGENT_NAME}] Raw Data In ({len(line)} chars): {line[:80]}...")
        
        try:
            # Sanitize NaN/Infinity from C# (Python json doesn't support them)
            line = line.replace('NaN', 'null').replace('Infinity', '999999').replace('-Infinity', '-999999')
            curr_json = json.loads(line)
            
            # Identify Self and Opponent from JSON (Perspectivly) 🧠
            # The Engine already provides the local agent in 'Player'
            # and opponents in 'Enemies'.
            me = get_safe(curr_json, 'Player')
            enemies = get_safe(curr_json, 'Enemies') or []
            opponent = enemies[0] if enemies else None

            # If I don't exist yet, skip
            if not me: 
                if random.random() < 0.1:
                    print(f"[{AGENT_NAME}] Waiting for Spawn... (Sent ID: {my_id})")
                continue

            if random.random() < 0.05:
                pos = get_safe(me, 'Position')
                x = get_safe(pos, 'X') if pos else None
                print(f"[{AGENT_NAME}] Receiving State: Pos={x if x is not None else '?'}, Health={get_safe(me, 'Health')}")

            projectiles = get_safe(curr_json, 'Projectiles') or []
            health_packs = get_safe(curr_json, 'HealthPacks') or []
            ammo_packs = get_safe(curr_json, 'AmmoPacks') or []
            curr_state_vec = normalize_state(me, opponent, projectiles, health_packs, ammo_packs)

            # Learn
            if prev_state_vec is not None and prev_json is not None:
                reward = calculate_reward(curr_json, prev_json, curr_state_vec)
                episode_reward += reward
                total_reward += reward
                done = not get_safe(me, 'IsAlive', True)
                if done: VISITED_TILES.clear() # Reset memory on death!
                agent.remember(prev_state_vec, prev_action_idx, reward, curr_state_vec, done)
                agent.replay()
                if done: 
                    agent.save()
                    episode_reward = 0.0  # Reset episode reward on death

            # Act
            action_idx = agent.select_action(curr_state_vec, OUTPUT_SIZE)
            send_action(sock, action_idx, me, opponent)
            
            step_count += 1

            # --- TRAINING PROGRESS REPORT (every 500 steps) ---
            if step_count % 500 == 0:
                kills = get_safe(me, 'Kills', 0)
                diamonds = get_safe(me, 'DiamondsCollected', 0)
                print(f"")
                print(f"╔══════════════════════════════════════════════════════╗")
                print(f"║  [{AGENT_NAME}] TRAINING PROGRESS - Step {step_count:,}         ")
                print(f"╠══════════════════════════════════════════════════════╣")
                print(f"║  🎯 Epsilon (Exploration): {agent.epsilon:.3f} ({'Exploring' if agent.epsilon > 0.5 else 'Exploiting'})")
                print(f"║  🧠 Memory Size: {len(agent.memory):,} / {agent.memory_capacity:,}")
                print(f"║  💰 Total Reward: {total_reward:.0f}")
                print(f"║  📊 Episode Reward: {episode_reward:.0f}")
                print(f"║  🎯 Kills: {kills}")
                print(f"║  💎 Diamonds: {diamonds}")
                print(f"╚══════════════════════════════════════════════════════╝")

            prev_state_vec = curr_state_vec
            prev_action_idx = action_idx
            prev_json = curr_json

        except json.JSONDecodeError as e:
            # Non-fatal: Skip malformed frames and continue training 🛡️
            if random.random() < 0.01:
                print(f"[{AGENT_NAME}] Skipped malformed frame (char {e.pos})")
            continue
        except Exception as e:
            print(f"\n[WARN] Frame processing error: {e}")
            continue # Don't crash - just skip this frame

if __name__ == "__main__":
    run_dqn()
