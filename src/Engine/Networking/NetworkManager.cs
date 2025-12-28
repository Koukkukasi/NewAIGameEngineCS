using System.Net;
using LiteNetLib;
using LiteNetLib.Utils;
using Shared.Networking;
using MemoryPack;

namespace Engine.Networking;

public class NetworkManager
{
    private NetManager _netManager;
    private EventBasedNetListener _listener;
    
    public bool IsServer { get; private set; }
    public bool IsRunning => _netManager != null && _netManager.IsRunning;
    public NetPeer? Peer => _netManager?.FirstPeer;

    public event Action<NetPeer>? OnConnected;
    public event Action<NetPeer, LoginPacket>? OnLoginReceived;
    public event Action<NetPeer, PlayerInputPacket>? OnInputReceived;
    public event Action<GameStatePacket>? OnGameStateReceived;

    public NetworkManager(bool isServer)
    {
        IsServer = isServer;
        _listener = new EventBasedNetListener();
        _netManager = new NetManager(_listener);
        
        _listener.NetworkReceiveEvent += OnNetworkReceive;
        // EndPoint might not be directly exposed as a property in this version, using ToString() usually gives the address
        _listener.PeerConnectedEvent += (peer) => 
        {
             Console.WriteLine($"Peer Connected: {peer}");
             OnConnected?.Invoke(peer);
        };
        _listener.ConnectionRequestEvent += request => request.AcceptIfKey("SomeKey"); // Accepting specific key for now
    }

    public void Start(int port)
    {
        _netManager.Start(port);
        Console.WriteLine($"NetworkManager started on port {port}");
    }

    public void Connect(string ip, int port, string key)
    {
        _netManager.Start();
        _netManager.Connect(ip, port, key);
    }

    public void Poll()
    {
        _netManager.PollEvents();
    }

    public void Send<T>(NetPeer peer, T packet, DeliveryMethod method = DeliveryMethod.ReliableOrdered)
    {
        byte[] data = MemoryPackSerializer.Serialize(packet);
        
        // Simple header: Type (byte) + Payload
        var type = GetPacketType(packet);
        var writer = new NetDataWriter();
        writer.Put((byte)type);
        writer.Put(data);
        
        peer.Send(writer, method);
    }
    
    // Broadcast for Server
    public void Broadcast<T>(T packet, DeliveryMethod method = DeliveryMethod.ReliableOrdered)
    {
        if (!IsServer) return;
        
        byte[] data = MemoryPackSerializer.Serialize(packet);
        var type = GetPacketType(packet);
        var writer = new NetDataWriter();
        writer.Put((byte)type);
        writer.Put(data);
        
        _netManager.SendToAll(writer, method);
    }

    private void OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
    {
        if (reader.AvailableBytes == 0) return;

        PacketType type = (PacketType)reader.GetByte();
        byte[] data = reader.GetRemainingBytes();

        switch (type)
        {
            case PacketType.Login:
                var login = MemoryPackSerializer.Deserialize<LoginPacket>(data);
                if (login != null) OnLoginReceived?.Invoke(peer, login);
                break;
            case PacketType.PlayerInput:
                var input = MemoryPackSerializer.Deserialize<PlayerInputPacket>(data);
                if (input != null) OnInputReceived?.Invoke(peer, input);
                break;
            case PacketType.GameState:
                var state = MemoryPackSerializer.Deserialize<GameStatePacket>(data);
                if (state != null) OnGameStateReceived?.Invoke(state);
                break;
        }
    }

    private PacketType GetPacketType<T>(T packet)
    {
        if (packet is LoginPacket) return PacketType.Login;
        if (packet is PlayerInputPacket) return PacketType.PlayerInput;
        if (packet is GameStatePacket) return PacketType.GameState;
        return PacketType.Login; // Fallback/Error
    }

    public void Stop()
    {
        _netManager.Stop();
    }
}
