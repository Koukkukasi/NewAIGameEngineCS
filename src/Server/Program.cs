using System;
using System.Threading;
using Engine.Networking;

namespace Server
{
    class Program
    {
        static void Main(string[] args)
        {
            Console.WriteLine("=======================================================");
            Console.WriteLine("    ANTIGRAVITY [SERVER] - DEDICATED ENGINE HOST");
            Console.WriteLine("=======================================================");
            
            // 1. Initialize Networking Layer (Static API)
            int port = 5005; // Port should match Brain/Engine expectation
            NetworkManager.StartServer(port);
            
            Console.WriteLine($"[Server] Antigravity Networking Active on Port {port}");
            Console.WriteLine("[Server] CTRL+C to Shutdown.");

            // Keep the process alive
            Thread.Sleep(Timeout.Infinite);
        }
    }
}
