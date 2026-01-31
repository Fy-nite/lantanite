using System;
using StarChart.stdlib.W11;

namespace Lantanite
{
    class Program
    {
        static void Main(string[] args)
        {
            Console.WriteLine("Lantanite - OpenBox-style Window Manager for StarChart");
            Console.WriteLine("Usage: Start from XTerm with './lantanite.dll'");
            Console.WriteLine();
            
            // Try to get the display server from environment or context
            // In StarChart, the display server is typically passed via runtime context
            // For now, we'll create a basic instance
            var server = StarChart.stdlib.W11.GlobalDisplayServer.Instance;
            
            if (server == null)
            {
                Console.WriteLine("Error: No display server available.");
                Console.WriteLine("Lantanite must be run from within StarChart's windowing environment.");
                return;
            }

            if (server.WindowManager != null)
            {
                Console.WriteLine("Error: A window manager is already running.");
                Console.WriteLine("Stop the existing window manager first with 'stopwm'.");
                return;
            }

            try
            {
                var wm = new LantaniteWindowManager(server);
                Console.WriteLine("Lantanite window manager started successfully.");
                Console.WriteLine("Press Ctrl+C to stop.");
                
                // Keep the app running
                Console.CancelKeyPress += (s, e) =>
                {
                    e.Cancel = true;
                    Console.WriteLine("\nStopping Lantanite...");
                    wm.Stop();
                    Environment.Exit(0);
                };

                // Simple update loop (in real scenario, this would be event-driven)
                while (true)
                {
                    wm.Update();
                    System.Threading.Thread.Sleep(16); // ~60 FPS
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error starting Lantanite: {ex.Message}");
            }
        }
    }
}
