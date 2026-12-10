using System;
using System.IO;

namespace RevMate.Revit.Mcp
{
    /// <summary>
    /// Журнал вызовов MCP без аргументов и секретов: время, инструмент, результат, длительность.
    /// Пишется в %APPDATA%\RevMate\Logs\mcp.log и ротируется при 512 КБ.
    /// </summary>
    internal static class McpCallLog
    {
        private const long MaxFileBytes = 512 * 1024;
        private static readonly object Sync = new object();

        public static string LogDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "RevMate",
                    "Logs");
            }
        }

        public static string LogPath
        {
            get { return Path.Combine(LogDirectory, "mcp.log"); }
        }

        public static void Write(string tool, bool ok, string errorCode, long elapsedMs)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                lock (Sync)
                {
                    RotateIfNeeded();
                    string result = ok ? "ok" : (string.IsNullOrWhiteSpace(errorCode) ? "error" : errorCode);
                    string line = string.Format(
                        "{0:yyyy-MM-dd HH:mm:ss} {1} {2} {3}ms{4}",
                        DateTime.Now,
                        tool,
                        result,
                        elapsedMs,
                        Environment.NewLine);
                    File.AppendAllText(LogPath, line);
                }
            }
            catch (Exception)
            {
                // Сбой журнала не должен ломать вызов.
            }
        }

        private static void RotateIfNeeded()
        {
            FileInfo info = new FileInfo(LogPath);
            if (!info.Exists || info.Length < MaxFileBytes)
            {
                return;
            }

            string oldPath = LogPath + ".old";
            if (File.Exists(oldPath))
            {
                File.Delete(oldPath);
            }

            File.Move(LogPath, oldPath);
        }
    }
}
