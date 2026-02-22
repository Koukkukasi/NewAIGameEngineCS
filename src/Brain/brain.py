import socket
import json
import math
import time

# Configuration
HOST = '127.0.0.1'
PORT = 5005 # Synchronized with GameEngine.cs

def connect_to_engine():
    """Establishes a socket connection to the Game Engine."""
    print(f"[Python] Attempting to connect to {HOST}:{PORT}...")
    while True:
        try:
            s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
            s.connect((HOST, PORT))
            # IDENTITY handshake (required by NetworkManager)
            s.sendall(b"IDENTITY RED\n")
            print("[Python] Connected to Engine! Handshake: IDENTITY RED")
            return s
        except ConnectionRefusedError:
            print("[Python] Connection refused. Retrying in 1s...")
            time.sleep(1)

def calculate_distance(p1, p2):
    return math.sqrt((p1['X'] - p2['X'])**2 + (p1['Z'] - p2['Z'])**2)

def logic_loop(sock):
    """The main thinking loop."""
    file = sock.makefile('r', encoding='utf-8')  # Wrap socket to read lines easily
    
    while True:
        try:
            # 1. PERCEIVE (Read JSON from Engine)
            line = file.readline()
            if not line:
                print("[Python] Engine disconnected.")
                break
            
            state = json.loads(line)
            player = state['Player']
            enemies = state['Enemies']
            
            # Default Command Structure
            command = {
                "MoveInput": {"X": 0.0, "Y": 0.0},
                "LookDirection": {"X": 0.0, "Y": 0.0, "Z": 0.0},
                "Shoot": False,
                "Build": False,
                "DebugColor": {"X": 0.0, "Y": 1.0, "Z": 0.0} # Green (Idle)
            }

            # 2. THINK (The "AI" Logic)
            nearest_enemy = None
            min_dist = 9999.0
            
            # Find nearest alive enemy
            for enemy in enemies:
                if not enemy['IsAlive']: continue
                
                dist = calculate_distance(player['Position'], enemy['Position'])
                if dist < min_dist:
                    min_dist = dist
                    nearest_enemy = enemy

            if nearest_enemy:
                # Vector to Enemy
                dx = nearest_enemy['Position']['X'] - player['Position']['X']
                dz = nearest_enemy['Position']['Z'] - player['Position']['Z']
                
                # Normalize look direction
                command['LookDirection'] = nearest_enemy['Position']
                
                # --- STRATEGY: Self Preservation ---
                is_low_health = player['Health'] < 30.0
                
                if is_low_health:
                    # PANIC MODE (Blue)
                    print(f"[Python] PANIC! Health: {player['Health']:.1f}")
                    command['MoveInput'] = {"X": 0.0, "Y": 0.0} # Stop
                    command['Build'] = True
                    command['DebugColor'] = {"X": 0.2, "Y": 0.2, "Z": 1.0} # Blue
                else:
                    # AGGRESSIVE MODE (Red)
                    # Normalize movement vector
                    length = math.sqrt(dx*dx + dz*dz)
                    if length > 0.0001:
                        move_x = dx / length
                        move_y = dz / length
                        command['MoveInput'] = {"X": move_x, "Y": move_y}
                    
                    if min_dist < 15.0:
                        command['Shoot'] = True
                        
                    command['DebugColor'] = {"X": 1.0, "Y": 0.2, "Z": 0.2} # Red

            # 3. ACT (Send JSON to Engine)
            # Important: Append newline '\n' because Engine uses ReadLine()
            msg = json.dumps(command) + "\n"
            sock.sendall(msg.encode('utf-8'))

        except json.JSONDecodeError:
            print("[Python] Error decoding JSON from Engine")
        except Exception as e:
            print(f"[Python] Error: {e}")
            break

if __name__ == "__main__":
    s = connect_to_engine()
    logic_loop(s)
    s.close()
