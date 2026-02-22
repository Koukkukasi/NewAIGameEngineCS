using Shared.Components;

namespace Tests;

/// <summary>
/// Tests for AI behavior components.
/// </summary>
public class AIBehaviorTests
{
    [Fact]
    public void AIBehavior_DefaultState_IsSearching()
    {
        // Arrange & Act
        var behavior = new AIBehavior();

        // Assert
        Assert.Equal(AIState.Searching, behavior.CurrentState);
    }

    [Theory]
    [InlineData(AIState.Chasing)]
    [InlineData(AIState.Retreating)]
    [InlineData(AIState.SolvingPuzzle)]
    [InlineData(AIState.Searching)]
    public void AIBehavior_CanTransition_ToAllStates(AIState targetState)
    {
        // Arrange
        var behavior = new AIBehavior();

        // Act
        behavior.CurrentState = targetState;

        // Assert
        Assert.Equal(targetState, behavior.CurrentState);
    }

    [Fact]
    public void Dormant_DefaultState_IsAsleep()
    {
        // Arrange & Act - Use constructor to get default values
        var dormant = new Dormant(15.0f); // Uses default roomId = -1

        // Assert
        Assert.False(dormant.IsAwake);
    }

    [Fact]
    public void Dormant_WakeRange_DefaultsTo15()
    {
        // Arrange & Act - Must use constructor for default values
        var dormant = new Dormant(15.0f);

        // Assert
        Assert.Equal(15.0f, dormant.WakeRange);
    }

    [Fact]
    public void Dormant_RoomId_DefaultsToNegativeOne()
    {
        // Arrange & Act - Must call constructor for defaults
        var dormant = new Dormant(15.0f);

        // Assert
        Assert.Equal(-1, dormant.RoomId);
    }

    [Fact]
    public void Dormant_CanBe_WokenUp()
    {
        // Arrange
        var dormant = new Dormant(20.0f, 1234);

        // Act
        dormant.IsAwake = true;

        // Assert
        Assert.True(dormant.IsAwake);
        Assert.Equal(1234, dormant.RoomId);
    }

    [Fact]
    public void Door_DefaultState_IsClosed()
    {
        // Arrange & Act
        var door = new Door(5.0f);

        // Assert
        Assert.False(door.IsOpen);
        Assert.Equal(0, door.OpenProgress);
    }

    [Fact]
    public void Door_Reach_DefaultsTo6()
    {
        // Arrange & Act
        var door = new Door(5.0f);

        // Assert
        Assert.Equal(6.0f, door.Reach);
    }

    [Fact]
    public void Door_RequiredTriggerId_DefaultsToZero()
    {
        // Arrange & Act
        var door = new Door(5.0f);

        // Assert
        Assert.Equal(0, door.RequiredTriggerId);
    }

    [Fact]
    public void PressurePlate_CanLink_ToDoor()
    {
        // Arrange
        int triggerId = 12345;
        var plate = new PressurePlate(triggerId);
        var door = new Door(5.0f);
        door.RequiredTriggerId = triggerId;

        // Assert
        Assert.Equal(plate.TriggerId, door.RequiredTriggerId);
    }

    // --- NEW: Staggered Wake Tests 🆕 ---

    [Fact]
    public void Dormant_WakeDelay_CanBeSet()
    {
        // Arrange & Act
        var dormant = new Dormant(15.0f, 100, 0.5f);

        // Assert
        Assert.Equal(0.5f, dormant.WakeDelay);
    }

    [Fact]
    public void Dormant_VisualState_DefaultsToSleeping()
    {
        // Arrange & Act
        var dormant = new Dormant(15.0f);

        // Assert
        Assert.Equal(DormantVisualState.Sleeping, dormant.VisualState);
    }

    [Fact]
    public void Dormant_VisualState_CanTransitionToWaking()
    {
        // Arrange
        var dormant = new Dormant(15.0f, 100, 1.0f);

        // Act
        dormant.VisualState = DormantVisualState.Waking;
        dormant.WakeTimer = dormant.WakeDelay;

        // Assert
        Assert.Equal(DormantVisualState.Waking, dormant.VisualState);
        Assert.Equal(1.0f, dormant.WakeTimer);
    }

    [Fact]
    public void Dormant_VisualState_CanTransitionToAwake()
    {
        // Arrange
        var dormant = new Dormant(15.0f);
        
        // Act
        dormant.IsAwake = true;
        dormant.VisualState = DormantVisualState.Awake;

        // Assert
        Assert.True(dormant.IsAwake);
        Assert.Equal(DormantVisualState.Awake, dormant.VisualState);
    }
}
