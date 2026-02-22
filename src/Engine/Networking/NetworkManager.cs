using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Shared;

namespace Engine.Networking;

public struct NetworkCommand
{
    public int ClientId;
    public AICommand Command;
    public string RawMessage;
}

public static class NetworkManager
{
    private static ConcurrentQueue<NetworkCommand> _commandQueue = new();
    private static TcpListener? _listener;
    private static ConcurrentDictionary<int, StreamWriter> _clients = new();
    private static int _nextClientId = 0;
    private static bool _isRunning;
    private static readonly object _lock = new();
    
    private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        IncludeFields = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    public static void StartServer(int port)
    {
        if (_isRunning) return; // RESTORED SAFETY 🛡️
        
        _isRunning = true;
        try 
        {
            _listener = new TcpListener(IPAddress.Any, port);
            
            // FIX: Increase Buffer Size to 512KB to handle massive maps
            _listener.Server.ReceiveBufferSize = 512 * 1024; 
            _listener.Server.SendBufferSize = 512 * 1024;
            
            _listener.Start();
            
            Task.Run(() => AcceptLoop());
            Console.WriteLine($"[Network] Multi-Client Server started on port {port}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CRITICAL WARNING] Network Server failed to start on port {port}: {ex.Message}");
            Console.WriteLine("[Network] AI Brains may not be able to connect! Check for zombie 'Game.exe' processes.");
            _isRunning = false;
        }
    }

    private static async Task AcceptLoop()
    {
        while (_isRunning && _listener != null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync();
                
                Console.WriteLine($"[Network] Socket connected: {client.Client.RemoteEndPoint}. Waiting for IDENTITY handshake...");
                _ = Task.Run(() => HandleClient(client));
            }
            catch (Exception ex)
            {
                if (_isRunning) Console.WriteLine($"[Network] Accept Error: {ex.Message}");
            }
        }
    }

    public static IEnumerable<int> GetConnectedClientIds() => _clients.Keys;

    private static async Task HandleClient(TcpClient client)
    {
        client.ReceiveBufferSize = 512 * 1024;
        client.SendBufferSize = 512 * 1024;

        using (client)
        {
            int clientId = -1;
            try
            {
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream);
                // Large buffer to handle JSON payloads (default is 1024 which truncates!) 🛡️
                var writer = new StreamWriter(stream, bufferSize: 65536) { AutoFlush = true };
                
                // 1. IDENTITY HANDSHAKE 🤝
                var handshake = await reader.ReadLineAsync();
                if (handshake == null) return;

                if (handshake.StartsWith("IDENTITY RED")) clientId = 0;
                else if (handshake.StartsWith("IDENTITY BLUE")) clientId = 1;
                else
                {
                    lock (_lock)
                    {
                        clientId = 2;
                        while (_clients.ContainsKey(clientId)) clientId++;
                    }
                }

                // If already taken, kick the old one (clean takeover) 🔄
                if (_clients.TryGetValue(clientId, out var oldWriter))
                {
                    Console.WriteLine($"[Network] ID {clientId} taken by new connection. Kicking old client.");
                    try { oldWriter.WriteLine("REPLACED"); oldWriter.Dispose(); } catch { }
                    _clients.TryRemove(clientId, out _);
                }

                _clients.TryAdd(clientId, writer);
                Console.WriteLine($"[Network] Client identified as {handshake.Replace("IDENTITY ", "")} (ID {clientId})");

                while (client.Connected && _isRunning)
                {
                    var line = await reader.ReadLineAsync();
                    if (line == null) break;

                    try
                    {
                        AICommand? cmd = null;
                        if (line.Trim().StartsWith("{"))
                        {
                            cmd = JsonSerializer.Deserialize<AICommand>(line, _jsonOptions);
                        }

                        // Always enqueue as a raw message for the Brain (AntigravityCore) to see 🧠
                        _commandQueue.Enqueue(new NetworkCommand 
                        { 
                            ClientId = clientId, 
                            Command = cmd ?? new AICommand(),
                            RawMessage = line
                        });
                    }
                    catch { /* Ignore parse errors, still send as raw */ }
                }
            }
            catch (Exception ex)
            {
                if (clientId >= 0) Console.WriteLine($"[Network] Client {clientId} Error: {ex.Message}");
            }
            finally
            {
                if (clientId >= 0)
                {
                    _clients.TryRemove(clientId, out _);
                    Console.WriteLine($"[Network] Client {clientId} Disconnected");
                }
            }
        }
    }

    public static NetworkCommand? GetNextCommand()
    {
        if (_commandQueue.TryDequeue(out var cmd)) return cmd;
        return null;
    }

    public static void BroadcastState(EngineState state)
    {
        var json = JsonSerializer.Serialize(state, _jsonOptions);
        foreach (var writer in _clients.Values)
        {
            try { writer.WriteLine(json); } catch { }
        }
    }

    public static void SendStateToClient(int clientId, EngineState state)
    {
        if (_clients.TryGetValue(clientId, out var writer))
        {
            Task.Run(() => 
            {
                try
                {
                    var json = JsonSerializer.Serialize(state, _jsonOptions);
                    writer.WriteLine(json);
                }
                catch (Exception ex)
                {
                    // Client disconnected or buffer overflow
                }
            });
        }
    }

    public static void SendMessageToClient(int clientId, string message)
    {
        if (_clients.TryGetValue(clientId, out var writer))
        {
            try { writer.WriteLine(message); } catch { }
        }
    }

    public static void Stop()
    {
        _isRunning = false;
        _listener?.Stop();
        foreach (var writer in _clients.Values)
        {
            try { writer.Dispose(); } catch { }
        }
        _clients.Clear();
    }
}

