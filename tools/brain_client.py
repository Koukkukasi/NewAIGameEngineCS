import socket
import json
import time
import math
import sys

# CONFIG
HOST = '127.0.0.1'
PORT = 5005
FACTION = "RED" # or BLUE

def main():
    print(f"🧠 Connecting to Maritime Brain Server ({HOST}:{PORT}) as {FACTION}...")
    
    try:
        sock = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        sock.connect((HOST, PORT))
        
        # 1. Handshake
        sock.sendall(f"IDENTITY {FACTION}\n".encode())
        print("✅ Connected! Waiting for State...")
        
        # Buffer
        f = sock.makefile()
        
        t = 0.0
        
        while True:
            # 2. Receive State (JSON Line)
            line = f.readline()
            if not line: break
            
            try:
                state = json.loads(line)
                
                # Check my ship (Player)
                me = state.get("Player")
                if me:
                    pos = me["Position"]
                    # print(f"🚢 My Pos: {pos['x']:.1f}, {pos['z']:.1f} | Vel: {me['Velocity']['x']:.1f}")
                    
                    # 3. Decision Logic 🧠
                    # Simple behavior: Drive in circles and pulse throttle
                    t += 0.1
                    
                    # Throttle (Y): Sine wave -1 to 1
                    throttle = math.sin(t * 0.5)
                    
                    # Steering (X): Constant turn
                    steer = 0.5 # Hard Right
                    
                    cmd = {
                        "MoveInput": {"x": steer, "y": throttle},
                        "LookDirection": {"x": 0, "y": 0, "z": 0},
                        "Shoot": False,
                        "DebugColor": {"x": 1, "y": 0, "z": 1} # Purple Mood
                    }
                    
                    # 4. Send Command
                    sock.sendall((json.dumps(cmd) + "\n").encode())
                    
            except json.JSONDecodeError:
                print("⚠ Bad JSON")
                pass
                
    except Exception as e:
        print(f"❌ Error: {e}")
    finally:
        sock.close()

if __name__ == "__main__":
    main()
