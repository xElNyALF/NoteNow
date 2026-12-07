using System;
using System.IO;
using System.Windows.Forms;

namespace SalsaNOW
{
    internal static class SalsaLogger
    {
        private static string _logFilePath;

        // Initializes the local log file in the global directory
        public static void Initialize(string globalDirectory)
        {
            _logFilePath = Path.Combine(globalDirectory, "SalsaNOW.log");
            try
            {
                File.WriteAllText(_logFilePath, $"--- SalsaNOW Session Log [{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ---\n");
            }
            catch { }
        }

        public static void Info(string message) => Write("[+]", message, ConsoleColor.Gray);
        public static void Warn(string message) => Write("[!]", message, ConsoleColor.Yellow);
        public static void Error(string message) => Write("[ERR]", message, ConsoleColor.Red);

        // Steam-related info, shown in Steam's light blue (closest console color to #66C0F4)
        public static void Steam(string message) => Write("[+]", message, ConsoleColor.Cyan);

        // Outputs formatted messages to the console and appends them to the local log file
        private static void Write(string prefix, string message, ConsoleColor color)
        {
            var original = Console.ForegroundColor;
            Console.ForegroundColor = color;
            Console.WriteLine($"{prefix} {message}");
            Console.ForegroundColor = original;

            if (!string.IsNullOrEmpty(_logFilePath))
            {
                try { File.AppendAllText(_logFilePath, $"[{DateTime.Now:HH:mm:ss}] {prefix} {message}\n"); }
                catch { } 
            }
        }

        // Shows a fatal error without transmitting logs or diagnostic data.
        public static void ShowFatalError(string fatalErrorMessage)
        {
            Error(fatalErrorMessage);

            string logLocation = !string.IsNullOrWhiteSpace(_logFilePath) && File.Exists(_logFilePath)
                ? "Local log: " + _logFilePath
                : "A local log file was not available.";

            string message =
                "NoteNOW could not complete startup.\n\n" +
                "Error:\n" + fatalErrorMessage + "\n\n" +
                logLocation + "\n\n" +
                "No crash report was uploaded.";

            MessageBox.Show(
                message,
                "NoteNOW - Fatal Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}