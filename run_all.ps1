param (
    [switch]$Train,
    [switch]$DQN,
    [switch]$Turbo,
    [switch]$Duel
)

Write-Host "==========================================" -ForegroundColor Cyan
if ($DQN) {
    Write-Host "   STARTING AI GYM (DEEP Q-LEARNING MODE)" -ForegroundColor Cyan
}
elseif ($Train) {
    Write-Host "   STARTING AI GYM (TABULAR TRAINING)" -ForegroundColor Cyan
}
else {
    Write-Host "   STARTING AI SIMULATION (PLAY MODE)" -ForegroundColor Cyan
}
Write-Host "==========================================" -ForegroundColor Cyan

# 1. Build
Write-Host "[Launcher] Building Engine..." -ForegroundColor Yellow
dotnet build
if ($LASTEXITCODE -ne 0) { exit }

# 2. Start Engine
Write-Host "[Launcher] Starting Host..." -ForegroundColor Green
$hostArgs = "run --project src/Game/Game.csproj"
if ($Turbo) { $hostArgs += " -- -turbo" }
Start-Process dotnet -ArgumentList $hostArgs

# 3. Wait
Write-Host "[Launcher] Waiting for Server..." -ForegroundColor DarkGray
Start-Sleep -Seconds 10

# 4. Start the Brain
if ($Duel) {
    Write-Host "[Launcher] STARTING DUEL OF THE FATES (Self-Play RL)..." -ForegroundColor Red
    Start-Process python -ArgumentList "src/Brain/train_dqn.py --name GREEN"
    Start-Process python -ArgumentList "src/Brain/train_dqn.py --name RED"
}
elseif ($DQN) {
    Write-Host "[Launcher] Launching DEEP Neural Agent..." -ForegroundColor Cyan
    Start-Process python -ArgumentList "src/Brain/train_dqn.py"
}
elseif ($Train) {
    Write-Host "[Launcher] Launching Tabular Q-Learning Agent..." -ForegroundColor Magenta
    Start-Process python -ArgumentList "src/Brain/train.py"
}
else {
    Write-Host "[Launcher] Launching Standard Heuristic Agents..." -ForegroundColor Magenta
    Start-Process python -ArgumentList "src/Brain/brain.py"
    Start-Process python -ArgumentList "src/Brain/brain.py"
}

Write-Host "==========================================" -ForegroundColor Cyan
Write-Host "   SIMULATION ACTIVE" -ForegroundColor Cyan
Write-Host "==========================================" -ForegroundColor Cyan
