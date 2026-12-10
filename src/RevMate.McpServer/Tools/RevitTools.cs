using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using ModelContextProtocol.Server;
using RevMate.Mcp.Contracts;

namespace RevMate.McpServer.Tools;

[McpServerToolType]
public sealed class RevitTools
{
    private readonly BridgeDiscovery _discovery;
    private readonly BridgeClient _client;

    public RevitTools(BridgeDiscovery discovery, BridgeClient client)
    {
        _discovery = discovery;
        _client = client;
    }

    [McpServerTool]
    [Description(
        "Returns the connection status of the Revit document: Revit version, active document, " +
        "active view, length unit and whether model changes are enabled in the Revit plugin. " +
        "Call this first. Use instancePid when more than one Revit is running.")]
    public Task<string> Status(
        int? instancePid = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(
            instancePid,
            "status",
            null,
            McpProtocol.DefaultTimeoutMs,
            cancellationToken);
    }

    [McpServerTool]
    [Description(
        "Lists running Revit MCP bridges (Revit instances). Use this when more than one Revit " +
        "is open, then pass the chosen pid as instancePid to other tools.")]
    public string ListInstances()
    {
        IReadOnlyList<BridgeDiscoveryFile> instances = _discovery.ReadAll();
        return JsonSerializer.Serialize(
            new
            {
                ok = true,
                bridgesDirectory = McpProtocol.BridgesDirectory,
                instances = instances.Select(InstanceInfo).ToArray()
            },
            BridgeJson.Output);
    }

    [McpServerTool]
    [Description(
        "Returns the active view of the active Revit document: id, name, view type, scale and " +
        "template flag. Read-only.")]
    public Task<string> GetActiveView(
        int? instancePid = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(
            instancePid,
            "get_active_view",
            null,
            McpProtocol.DefaultTimeoutMs,
            cancellationToken);
    }

    [McpServerTool]
    [Description(
        "Returns the current Revit selection: element ids with category, type, family and level. " +
        "limit defaults to 200, maximum 1000. Read-only.")]
    public Task<string> GetSelection(
        int? limit = null,
        int? instancePid = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(
            instancePid,
            "get_selection",
            new GetSelectionArgs { Limit = limit },
            McpProtocol.DefaultTimeoutMs,
            cancellationToken);
    }

    [McpServerTool]
    [Description(
        "Lists levels of the active Revit document with elevation in project units. " +
        "limit defaults to 500, maximum 1000. Read-only.")]
    public Task<string> ListLevels(
        int? limit = null,
        int? instancePid = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(
            instancePid,
            "list_levels",
            new ListLevelsArgs { Limit = limit },
            McpProtocol.DefaultTimeoutMs,
            cancellationToken);
    }

    [McpServerTool]
    [Description(
        "Lists views of the active Revit document. nameContains is a case-insensitive substring; " +
        "viewType filters by type name (FloorPlan, Section, Sheet, Schedule, ...); templates are " +
        "excluded unless includeTemplates is true. limit defaults to 200, maximum 1000. Read-only.")]
    public Task<string> ListViews(
        string? nameContains = null,
        string? viewType = null,
        bool? includeTemplates = null,
        int? limit = null,
        int? instancePid = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(
            instancePid,
            "list_views",
            new ListViewsArgs
            {
                NameContains = nameContains,
                ViewType = viewType,
                IncludeTemplates = includeTemplates,
                Limit = limit
            },
            McpProtocol.DefaultTimeoutMs,
            cancellationToken);
    }

    [McpServerTool]
    [Description(
        "Lists sheets of the active Revit document with sheet number and name. " +
        "nameContains is a case-insensitive substring over number and name. " +
        "limit defaults to 200, maximum 1000. Read-only.")]
    public Task<string> ListSheets(
        string? nameContains = null,
        int? limit = null,
        int? instancePid = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(
            instancePid,
            "list_sheets",
            new ListSheetsArgs { NameContains = nameContains, Limit = limit },
            McpProtocol.DefaultTimeoutMs,
            cancellationToken);
    }

    [McpServerTool]
    [Description(
        "Lists schedules of the active Revit document with name and category. " +
        "nameContains is a case-insensitive substring. limit defaults to 200, maximum 1000. " +
        "Read-only.")]
    public Task<string> ListSchedules(
        string? nameContains = null,
        int? limit = null,
        int? instancePid = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(
            instancePid,
            "list_schedules",
            new ListSchedulesArgs { NameContains = nameContains, Limit = limit },
            McpProtocol.DefaultTimeoutMs,
            cancellationToken);
    }

    [McpServerTool]
    [Description(
        "Returns one Revit element by id: category, type, family, level, owner view and flags. " +
        "Read-only.")]
    public Task<string> GetElement(
        int elementId,
        int? instancePid = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(
            instancePid,
            "get_element",
            new GetElementArgs { ElementId = elementId },
            McpProtocol.DefaultTimeoutMs,
            cancellationToken);
    }

    [McpServerTool]
    [Description(
        "Returns parameters of one Revit element with display values. limit defaults to 300, " +
        "maximum 2000. Read-only.")]
    public Task<string> GetParameters(
        int elementId,
        int? limit = null,
        int? instancePid = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(
            instancePid,
            "get_parameters",
            new GetParametersArgs { ElementId = elementId, Limit = limit },
            McpProtocol.DefaultTimeoutMs,
            cancellationToken);
    }

    private async Task<string> ExecuteAsync(
        int? instancePid,
        string tool,
        object? args,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        try
        {
            BridgeDiscoveryFile instance = _discovery.Select(instancePid);
            JsonElement rawData = await _client.CallAsync(
                instance,
                tool,
                args,
                timeoutMs,
                cancellationToken);

            object? data = rawData.ValueKind == JsonValueKind.Undefined
                ? null
                : BridgeJson.ToCamelCase(rawData);

            return JsonSerializer.Serialize(
                new
                {
                    ok = true,
                    pid = instance.Pid,
                    revitVersion = instance.RevitVersion,
                    data
                },
                BridgeJson.Output);
        }
        catch (BridgeNotFoundException ex)
        {
            return Error(McpErrorCodes.BridgeNotFound, ex.Message, ex.Instances);
        }
        catch (BridgeToolException ex)
        {
            return Error(ex.Code, ex.Message, null);
        }
        catch (OperationCanceledException)
        {
            return Error(McpErrorCodes.Cancelled, "Запрос отменён.", null);
        }
        catch (Exception ex)
        {
            return Error("MCP_SERVER_ERROR", ex.Message, null);
        }
    }

    private static string Error(
        string code,
        string message,
        IReadOnlyList<BridgeDiscoveryFile>? instances)
    {
        return JsonSerializer.Serialize(
            new
            {
                ok = false,
                error = new { code, message },
                instances = instances?.Select(InstanceInfo).ToArray()
            },
            BridgeJson.Output);
    }

    private static object InstanceInfo(BridgeDiscoveryFile file)
    {
        return new
        {
            pid = file.Pid,
            revitVersion = file.RevitVersion,
            pluginVersion = file.PluginVersion,
            documentTitle = file.DocumentTitle,
            documentPath = file.DocumentPath,
            writeEnabled = file.WriteEnabled,
            startedUtc = DateTimeOffset
                .FromUnixTimeMilliseconds(file.StartedUtcMs)
                .UtcDateTime
                .ToString("o")
        };
    }

    internal static string ServerVersion
    {
        get
        {
            Version? version = Assembly.GetExecutingAssembly().GetName().Version;
            return version == null ? "0.0.0" : version.ToString(3);
        }
    }
}
