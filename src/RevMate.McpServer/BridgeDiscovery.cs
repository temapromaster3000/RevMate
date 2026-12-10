using System.Diagnostics;
using System.Text.Json;
using RevMate.Mcp.Contracts;

namespace RevMate.McpServer;

/// <summary>
/// Читает файлы обнаружения мостов и выбирает нужный экземпляр Revit.
/// </summary>
public sealed class BridgeDiscovery
{
    public IReadOnlyList<BridgeDiscoveryFile> ReadAll()
    {
        string directory = McpProtocol.BridgesDirectory;
        if (!Directory.Exists(directory))
        {
            return Array.Empty<BridgeDiscoveryFile>();
        }

        List<BridgeDiscoveryFile> result = new();

        foreach (string path in Directory.EnumerateFiles(directory, "bridge-*.json"))
        {
            try
            {
                using FileStream stream = File.OpenRead(path);
                BridgeDiscoveryFile? file = JsonSerializer.Deserialize<BridgeDiscoveryFile>(
                    stream,
                    BridgeJson.Bridge);

                if (file == null ||
                    file.Pid <= 0 ||
                    string.IsNullOrWhiteSpace(file.PipeName) ||
                    string.IsNullOrWhiteSpace(file.Token))
                {
                    continue;
                }

                if (!IsProcessAlive(file.Pid))
                {
                    continue;
                }

                result.Add(file);
            }
            catch (Exception)
            {
                // Мост может переписывать файл прямо сейчас; повторим на следующем вызове.
            }
        }

        return result
            .OrderByDescending(file => file.StartedUtcMs)
            .ToList();
    }

    public BridgeDiscoveryFile Select(int? instancePid)
    {
        IReadOnlyList<BridgeDiscoveryFile> instances = ReadAll();

        if (instancePid.HasValue)
        {
            BridgeDiscoveryFile? selected =
                instances.FirstOrDefault(file => file.Pid == instancePid.Value);
            if (selected != null)
            {
                return selected;
            }

            throw new BridgeNotFoundException(
                "Revit с pid " + instancePid.Value + " не найден среди запущенных MCP-мостов. " +
                "Проверь list_instances.",
                instances);
        }

        if (instances.Count == 0)
        {
            throw new BridgeNotFoundException(
                "Revit не запущен или MCP-мост выключен. Открой Revit и включи " +
                "«Включить мост» в Revit → RevMate → Настройки. Каталог обнаружения: " +
                McpProtocol.BridgesDirectory,
                instances);
        }

        if (instances.Count == 1)
        {
            return instances[0];
        }

        throw new BridgeNotFoundException(
            "Найдено несколько запущенных Revit. Укажи instancePid: " +
            Describe(instances) + ".",
            instances);
    }

    public static string Describe(IEnumerable<BridgeDiscoveryFile> instances)
    {
        return string.Join(
            "; ",
            instances.Select(file =>
                "pid " + file.Pid +
                " (Revit " + (string.IsNullOrWhiteSpace(file.RevitVersion) ? "?" : file.RevitVersion) +
                ", документ: " +
                (string.IsNullOrWhiteSpace(file.DocumentTitle) ? "<нет>" : file.DocumentTitle) +
                ")"));
    }

    private static bool IsProcessAlive(int pid)
    {
        try
        {
            using Process process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (Exception)
        {
            return false;
        }
    }
}

public sealed class BridgeNotFoundException : Exception
{
    public BridgeNotFoundException(string message, IReadOnlyList<BridgeDiscoveryFile> instances)
        : base(message)
    {
        Instances = instances;
    }

    public IReadOnlyList<BridgeDiscoveryFile> Instances { get; }
}

public sealed class BridgeToolException : Exception
{
    public BridgeToolException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
