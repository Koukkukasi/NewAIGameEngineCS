---
description: Run the xUnit test suite to verify engine integrity
---
# Run Tests

Run the automated test suite to check for regressions.

// turbo-all

## Steps

1. Build and run all tests:
```
dotnet test src/Tests/Tests.csproj --verbosity normal
```

2. If any tests fail, review the output for the failing test name and error message. Common categories:
   - **Asset integrity failures**: A `.glb` file was deleted but is still referenced in code. Restore the file or update the reference.
   - **Signal flag failures**: A timer field was removed or renamed on `ShipComponent`. Check `AccuracyBoostTimer` and `SpeedBoostTimer`.
   - **Ship contract failures**: Ship defaults changed (armor, torpedoes, morale). Verify `ShipComponent` constructor.
   - **Thread safety failures**: `BattleLog` concurrent access issue.

3. To run only maritime regression tests:
```
dotnet test src/Tests/Tests.csproj --filter "FullyQualifiedName~MaritimeRegressionTests" --verbosity normal
```

4. To run only asset integrity tests:
```
dotnet test src/Tests/Tests.csproj --filter "FullyQualifiedName~AssetIntegrityTests" --verbosity normal
```
