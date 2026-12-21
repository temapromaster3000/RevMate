using System;
using Autodesk.Revit.UI;
using RevMate.Revit.Mcp;

namespace RevMate.Revit.Infrastructure
{
    /// <summary>
    /// Платформенные сервисы плагина, не привязанные к ленте: сейчас это MCP-мост.
    /// </summary>
    internal static class PluginServices
    {
        private static McpBridgeService _mcp;

        public static McpBridgeService Mcp
        {
            get { return _mcp; }
        }

        public static void Initialize(UIControlledApplication application)
        {
            try
            {
                McpSettings settings = McpSettings.Load();
                _mcp = new McpBridgeService(
                    application.ControlledApplication.VersionNumber,
                    application.ControlledApplication.VersionBuild,
                    settings);

                application.ControlledApplication.DocumentOpened +=
                    (sender, args) => _mcp?.RefreshDocumentInfo(args.Document);
                application.ControlledApplication.DocumentSaved +=
                    (sender, args) => _mcp?.RefreshDocumentInfo(args.Document);
                application.ControlledApplication.DocumentSavedAs +=
                    (sender, args) => _mcp?.RefreshDocumentInfo(args.Document);
                application.ControlledApplication.DocumentClosed +=
                    (sender, args) =>
                    {
                        _mcp?.RefreshDocumentInfo(null);
                        _mcp?.ClearPreviews();
                    };

                _mcp.Initialize();
                _mcp.StartIfEnabled();
            }
            catch (Exception ex)
            {
                Logger.Error("Не удалось инициализировать MCP-мост: " + ex);
                _mcp = null;
            }
        }

        public static void Shutdown()
        {
            try
            {
                _mcp?.Dispose();
            }
            catch (Exception ex)
            {
                Logger.Warn("Ошибка остановки MCP-моста: " + ex.Message);
            }
            finally
            {
                _mcp = null;
            }
        }
    }
}
