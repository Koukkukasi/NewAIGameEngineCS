using System;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using System.IO;
using Shared;

namespace Engine.Networking
{
    public class TrainingServer : IDisposable
    {
        private TcpListener _listener;
        private TcpClient? _client;
        private NetworkStream? _stream;
        private StreamReader? _reader;
        private StreamWriter? _writer;
        private ConcurrentQueue<AICommand> _commandQueue = new();
        private bool _isRunning;

        public bool IsConnected => _client != null && _client.Connected;

        public TrainingServer(int port)
        {
            try 
            {
                _listener = new TcpListener(IPAddress.Any, port);
                _listener.Start();
                _isRunning = true;
                Console.WriteLine($"[TrainingServer] Listening on Port {port}...");
                
                // Start Accept Loop
                Task.Run(AcceptLoop);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[TrainingServer] Failed to bind port {port}: {ex.Message}");
            }
        }

        private async Task AcceptLoop()
        {
            while (_isRunning)
            {
                try 
                {
                    var client = await _listener.AcceptTcpClientAsync();
                    Console.WriteLine("[TrainingServer] Client Connected! 🤖");
                    
                    if (_client != null) _client.Close(); // Only 1 client supported
                    
                    _client = client;
                    _stream = client.GetStream();
                    _reader = new StreamReader(_stream);
                    _writer = new StreamWriter(_stream) { AutoFlush = true };

                    // Start Listening for Commands
                    _ = Task.Run(ReceiveLoop);
                }
                catch (Exception ex) { if (_isRunning) Console.WriteLine($"[Accept] Error: {ex.Message}"); }
            }
        }

        private async Task ReceiveLoop()
        {
            while (_client != null && _client.Connected)
            {
                try
                {
                    string? line = await _reader.ReadLineAsync();
                    if (line == null) break; // Disconnected

                    var cmd = JsonSerializer.Deserialize<AICommand>(line);
                    if (cmd != null) _commandQueue.Enqueue(cmd);
                }
                catch 
                {
                    break; 
                }
            }
            Console.WriteLine("[TrainingServer] Client Disconnected.");
            _client?.Close();
            _client = null;
        }

        public void BroadcastState(EngineState state)
        {
            if (_writer == null || !_client.Connected) return;

            try
            {
                string json = JsonSerializer.Serialize(state);
                _writer.WriteLine(json);
            }
            catch
            {
                // Ignore write errors (socket likely closed)
            }
        }

        public bool TryGetCommand(out AICommand cmd)
        {
            return _commandQueue.TryDequeue(out cmd);
        }

        public void Dispose()
        {
            _isRunning = false;
            _listener.Stop();
            _client?.Close();
        }
    }
}
