using System;
using System.IO;

namespace RevMate.Revit.Infrastructure
{
    /// <summary>
    /// Простой файловый лог. Пишет в %APPDATA%\RevMate\Logs\RevMate.log.
    /// </summary>
    internal static class Logger
    {
        private static readonly object Sync = new object();

        private static string LogDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RevMate",
            "Logs");

        private static string LogPath => Path.Combine(LogDirectory, "RevMate.log");

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Warn(string message)
        {
            Write("WARN", message);
        }

        public static void Error(string message)
        {
            Write("ERROR", message);
        }

        private static void Write(string level, string message)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}";
                lock (Sync)
                {
                    File.AppendAllText(LogPath, line);
                }
            }
            catch
            {
                // Сбой логирования не должен ронять Revit.
            }
        }
    }
}
