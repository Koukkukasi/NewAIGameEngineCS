using System;
using System.IO;
using System.Net.Sockets;
using System.Threading.Tasks;

public class BrainNetworkClient : IDisposable
{
    private TcpClient? _client;
    private StreamReader? _reader;
    private StreamWriter? _writer;

    public async Task Connect(string ip, int port)
    {
        _client = new TcpClient();
        await _client.ConnectAsync(ip, port);
        
        var stream = _client.GetStream();
        _reader = new StreamReader(stream);
        _writer = new StreamWriter(stream) { AutoFlush = true };
        
        Console.WriteLine($"[Brain] Connected to Engine at {ip}:{port}");
    }

    public async Task<Shared.EngineState?> ReceiveStateAsync()
    {
        if (_reader == null) return null;
        
        try
        {
            var line = await _reader.ReadLineAsync();
            if (line == null) return null;
            return System.Text.Json.JsonSerializer.Deserialize<Shared.EngineState>(line);
        }
        catch
        {
            return null;
        }
    }

    public async Task SendCommandAsync(Shared.AICommand cmd)
    {
        if (_writer == null) return;
        var json = System.Text.Json.JsonSerializer.Serialize(cmd);
        await _writer.WriteLineAsync(json);
    }

    public void Dispose()
    {
        _reader?.Dispose();
        _writer?.Dispose();
        _client?.Dispose();
    }
}
