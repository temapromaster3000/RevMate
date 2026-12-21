using System;
using System.IO;

namespace RevMate.Mcp.Contracts
{
    /// <summary>
    /// Общие константы моста: версия протокола и стандартные пути установки.
    /// Пути не зависят от версии Revit, поэтому один конфиг клиента работает для R21–R27.
    /// </summary>
    public static class McpProtocol
    {
        /// <summary>Версия протокола «MCP-сервер ↔ мост в Revit».</summary>
        public const int Version = 1;

        /// <summary>Таймаут вызова по умолчанию, мс.</summary>
        public const int DefaultTimeoutMs = 15000;

        /// <summary>Таймаут навигации (активация вида, зум): Revit может долго перегенерировать вид.</summary>
        public const int NavigationTimeoutMs = 30000;

        /// <summary>Таймаут операций записи (preview/apply), мс.</summary>
        public const int WriteTimeoutMs = 120000;

        /// <summary>Максимальный таймаут вызова, мс.</summary>
        public const int MaxTimeoutMs = 300000;

        /// <summary>Префикс имени канала. Полное имя: RevMate.Mcp.&lt;pid&gt;.&lt;guid&gt;.</summary>
        public const string PipePrefix = "RevMate.Mcp.";

        /// <summary>Имя исполняемого файла сервера.</summary>
        public const string ServerFileName = "RevMate.McpServer.exe";

        /// <summary>%LOCALAPPDATA%\RevMate\Mcp.</summary>
        public static string McpDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RevMate",
                    "Mcp");
            }
        }

        /// <summary>%LOCALAPPDATA%\RevMate\Mcp\bridges — файлы обнаружения запущенных мостов.</summary>
        public static string BridgesDirectory
        {
            get { return Path.Combine(McpDirectory, "bridges"); }
        }

        /// <summary>%LOCALAPPDATA%\RevMate\Mcp\RevMate.McpServer.exe.</summary>
        public static string ServerPath
        {
            get { return Path.Combine(McpDirectory, ServerFileName); }
        }

        /// <summary>Файл обнаружения конкретного запущенного Revit.</summary>
        public static string GetBridgeFilePath(int pid)
        {
            return Path.Combine(BridgesDirectory, "bridge-" + pid + ".json");
        }
    }
}
