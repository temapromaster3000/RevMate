using System.Text.Json;
using RevMate.Mcp.Contracts;
using RevMate.McpServer.Tools;

namespace RevMate.McpServer;

/// <summary>
/// Проверка связки без MCP-клиента: находит запущенные мосты и вызывает status у каждого.
/// Используется кнопкой «Проверить подключение» в настройках RevMate.
/// </summary>
public static class SelfTest
{
    public static async Task<int> RunAsync()
    {
        BridgeDiscovery discovery = new();
        BridgeClient client = new();
        IReadOnlyList<BridgeDiscoveryFile> instances = discovery.ReadAll();

        List<object> report = new();
        bool hasFailure = false;

        foreach (BridgeDiscoveryFile instance in instances)
        {
            try
            {
                JsonElement status = await client.CallAsync(
                    instance,
                    "bridge_status",
                    null,
                    McpProtocol.DefaultTimeoutMs,
                    CancellationToken.None);

                report.Add(new
                {
                    pid = instance.Pid,
                    revitVersion = instance.RevitVersion,
                    pluginVersion = instance.PluginVersion,
                    documentTitle = instance.DocumentTitle,
                    documentPath = instance.DocumentPath,
                    startedUtc = DateTimeOffset
                        .FromUnixTimeMilliseconds(instance.StartedUtcMs)
                        .UtcDateTime
                        .ToString("o"),
                    status = (object?)status,
                    error = (string?)null
                });
            }
            catch (Exception ex)
            {
                hasFailure = true;
                report.Add(new
                {
                    pid = instance.Pid,
                    revitVersion = instance.RevitVersion,
                    pluginVersion = instance.PluginVersion,
                    documentTitle = instance.DocumentTitle,
                    documentPath = instance.DocumentPath,
                    startedUtc = DateTimeOffset
                        .FromUnixTimeMilliseconds(instance.StartedUtcMs)
                        .UtcDateTime
                        .ToString("o"),
                    status = (object?)null,
                    error = (string?)ex.Message
                });
            }
        }

        string? message = null;
        if (instances.Count == 0)
        {
            hasFailure = true;
            message =
                "Revit не запущен или MCP-мост выключен. Открой Revit и включи " +
                "«Включить мост» в Revit → RevMate → Настройки.";
        }

        Console.WriteLine(
            JsonSerializer.Serialize(
                new
                {
                    ok = !hasFailure,
                    serverVersion = RevitTools.ServerVersion,
                    bridgesDirectory = McpProtocol.BridgesDirectory,
                    message,
                    instances = report
                },
                BridgeJson.Output));

        return hasFailure ? 1 : 0;
    }
}
