import json
import matplotlib.pyplot as plt
import seaborn as sns
import pandas as pd
import os

# Configuration
Q_FILE = "q_table.json"

def scan_brain():
    # 1. Load the Memory
    if not os.path.exists(Q_FILE):
        print(f"Error: {Q_FILE} not found. You need to run training first!")
        print("Run: ./run_all.ps1 -Train")
        return

    with open(Q_FILE, "r") as f:
        try:
            data = json.load(f)
        except Exception as e:
            print(f"Error reading Q-Table: {e}")
            return

    if not data:
        print("Brain is empty! Let the training run longer.")
        return

    print(f"Scanning Brain... found {len(data)} learned states.")

    # 2. Convert to DataFrame (Spreadsheet format)
    # Rows = World States (e.g., CRIT_CLOSE), Columns = Actions (e.g., BUILD)
    df = pd.DataFrame(data).T 
    df = df.fillna(0) # Fill gaps with 0 (neutral)

    # 3. Generate Heatmap
    plt.figure(figsize=(12, 8))
    
    # Red = Bad Idea (Death), Green = Good Idea (Kill/Survive)
    sns.heatmap(df, annot=True, cmap="RdYlGn", fmt=".1f", linewidths=.5)
    
    plt.title("Artificial Intelligence 'Brain Scan' (Q-Table)", fontsize=16)
    plt.xlabel("Actions", fontsize=12)
    plt.ylabel("World States", fontsize=12)
    plt.xticks(rotation=45)
    plt.tight_layout()
    
    # 4. Show the Report
    print("Displaying Heatmap...")
    plt.show()

if __name__ == "__main__":
    scan_brain()
