using MemoryPack;
using System.Numerics;

namespace Shared.Networking;

[MemoryPackable]
public partial class PacketHeader
{
    public PacketType Type { get; set; }
}

public enum PacketType
{
    Login,
    PlayerInput,
    GameState
}

[MemoryPackable]
public partial class LoginPacket
{
    public string Username { get; set; } = null!;
}

[MemoryPackable]
public partial class PlayerInputPacket
{
    public Vector2 Movement { get; set; }
    public float Rotation { get; set; }
    public bool FireAction { get; set; }
}

[MemoryPackable]
public partial class GameStatePacket
{
    public int Tick { get; set; }
    public List<PlayerState> Players { get; set; } = null!;
}

[MemoryPackable]
public partial class PlayerState
{
    public int Id { get; set; }
    public Vector3 Position { get; set; }
    public Quaternion Rotation { get; set; }
}
