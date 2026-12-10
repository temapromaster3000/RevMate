using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using RevMate.McpServer;
using RevMate.McpServer.Tools;

internal static class Program
{
    private const string ServerInstructions =
        "You are connected to Autodesk Revit through the RevMate plugin. " +
        "Call status first; it reports the Revit version, active document, active view, " +
        "length unit and whether model changes are enabled. " +
        "Use list_instances when more than one Revit is running and pass the chosen pid as " +
        "instancePid to other tools. Tools return JSON objects: {ok:true, data:...} on success, " +
        "{ok:false, error:{code,message}} on failure. Read the error code instead of inventing " +
        "results. All element ids are Revit element ids (integers). Values in lists are in " +
        "project units; status.data.lengthUnit tells the unit name. Read-only operations never " +
        "modify the document. Do not invent element ids or parameter names: use get_selection, " +
        "list_views, list_sheets, get_element and get_parameters first.";

    public static async Task<int> Main(string[] args)
    {
        if (args.Contains("--selftest", StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            }
            catch (Exception)
            {
                // Консоль может быть без кодировки; JSON всё равно уйдёт в stdout.
            }

            try
            {
                return await SelfTest.RunAsync();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("selftest failed: " + ex);
                return 1;
            }
        }

        try
        {
            HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

            // stdout занят протоколом MCP: любой лог обязан уходить в stderr.
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(options =>
            {
                options.LogToStandardErrorThreshold = LogLevel.Trace;
            });
            builder.Logging.SetMinimumLevel(LogLevel.Warning);

            builder.Services.AddSingleton<BridgeDiscovery>();
            builder.Services.AddSingleton<BridgeClient>();
            builder.Services
                .AddMcpServer(options =>
                {
                    options.ServerInfo = new()
                    {
                        Name = "revmate",
                        Version = RevitTools.ServerVersion
                    };
                    options.ServerInstructions = ServerInstructions;
                })
                .WithStdioServerTransport()
                .WithToolsFromAssembly();

            await builder.Build().RunAsync();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("MCP server failed: " + ex);
            return 1;
        }
    }
}
