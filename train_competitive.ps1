# train_competitive.ps1
# Launches two AI agents to train against each other in the NewAIGameEngine C# Arena.

Write-Host "[Competitive Link] Initializing Red and Blue Neural Threads..." -ForegroundColor Cyan

# 1. Start RED Agent (Client 0)
Start-Process python -ArgumentList "train_dqn.py --name RED" -WorkingDirectory "src/Brain"

# 2. Wait a bit for the first client to establish connection
Start-Sleep -Seconds 2

# 3. Start BLUE Agent (Client 1)
Start-Process python -ArgumentList "train_dqn.py --name BLUE" -WorkingDirectory "src/Brain"

Write-Host "[Competitive Link] Both agents launched. Observe the arena!" -ForegroundColor Green
