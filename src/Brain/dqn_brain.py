import torch
import torch.nn as nn
import torch.optim as optim
import random
import numpy as np
import os

# --- THE NEURAL NETWORK ---
class DQN(nn.Module):
    def __init__(self, input_size, output_size):
        super(DQN, self).__init__()
        self.network = nn.Sequential(
            nn.Linear(input_size, 128),
            nn.ReLU(),
            nn.Linear(128, 128),
            nn.ReLU(),
            nn.Linear(128, output_size)
        )

    def forward(self, x):
        return self.network(x)

# --- THE AGENT (The one that plays) ---
class Agent:
    def __init__(self, input_size, action_size, brain_file="brain.pth"):
        self.device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
        self.policy_net = DQN(input_size, action_size).to(self.device)
        self.optimizer = optim.Adam(self.policy_net.parameters(), lr=0.001)
        self.loss_fn = nn.MSELoss()
        
        self.brain_file = brain_file
        self.gamma = 0.99       # Future reward discount
        self.epsilon = 1.0      # Start 100% Random (Explore)
        self.epsilon_min = 0.05 # End 5% Random
        self.epsilon_decay = 0.995
        
        # Memory (Experience Replay)
        self.memory = []
        self.batch_size = 64
        self.memory_capacity = 10000

        # Load existing brain if valid
        if os.path.exists(self.brain_file):
            try:
                self.policy_net.load_state_dict(torch.load(self.brain_file, map_location=self.device))
                self.policy_net.eval()
                print(f"[Neural Net] Loaded '{self.brain_file}' successfully.")
                self.epsilon = 0.3 # Start smarter if we have a brain
            except:
                print(f"[Neural Net] Starting fresh brain for '{self.brain_file}'.")

    def select_action(self, state, action_size):
        # Exploration
        if random.random() < self.epsilon:
            return random.randrange(action_size)
        
        # Exploitation (Neural Net Decision)
        with torch.no_grad():
            state_tensor = torch.tensor(state, dtype=torch.float32).unsqueeze(0).to(self.device)
            q_values = self.policy_net(state_tensor)
            return q_values.argmax().item()

    def remember(self, state, action, reward, next_state, done):
        if len(self.memory) > self.memory_capacity:
            self.memory.pop(0)
        self.memory.append((state, action, reward, next_state, done))

    def replay(self):
        if len(self.memory) < self.batch_size:
            return

        batch = random.sample(self.memory, self.batch_size)
        states, actions, rewards, next_states, dones = zip(*batch)
        
        states = torch.tensor(np.array(states), dtype=torch.float32).to(self.device)
        actions = torch.tensor(actions, dtype=torch.long).unsqueeze(1).to(self.device)
        rewards = torch.tensor(rewards, dtype=torch.float32).unsqueeze(1).to(self.device)
        next_states = torch.tensor(np.array(next_states), dtype=torch.float32).to(self.device)
        dones = torch.tensor(dones, dtype=torch.float32).unsqueeze(1).to(self.device)

        curr_q = self.policy_net(states).gather(1, actions)
        
        with torch.no_grad():
            next_q = self.policy_net(next_states).max(1)[0].unsqueeze(1)
            expected_q = rewards + (self.gamma * next_q * (1 - dones))

        loss = self.loss_fn(curr_q, expected_q)
        self.optimizer.zero_grad()
        loss.backward()
        self.optimizer.step()

        if self.epsilon > self.epsilon_min:
            self.epsilon *= self.epsilon_decay

    def save(self):
        torch.save(self.policy_net.state_dict(), self.brain_file)
