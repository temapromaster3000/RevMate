using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevMate.Core.Common;
using RevMate.Mcp.Contracts;
using RevMate.Revit.Services;

namespace RevMate.Revit.Mcp
{
    /// <summary>
    /// Исполнение MCP-инструментов на главном потоке Revit. Транспорт и сериализация —
    /// в McpBridgeService; здесь только операции и проверки.
    /// </summary>
    internal sealed class McpToolDispatcher
    {
        private readonly McpBridgeService _bridge;
        private readonly McpWriteService _writes = new McpWriteService();

        public McpToolDispatcher(McpBridgeService bridge)
        {
            _bridge = bridge;
        }

        public void ClearPreviews()
        {
            _writes.ClearPreviews();
        }

        public object Dispatch(UIApplication uiApplication, string tool, string argsJson)
        {
            try
            {
                switch (tool)
                {
                    case "status":
                        return Status(uiApplication);

                    case "get_active_view":
                        return ViewService.GetActiveView(uiApplication);

                    case "get_selection":
                        return GetSelection(uiApplication, argsJson);

                    case "list_levels":
                        return ListLevels(uiApplication, argsJson);

                    case "list_views":
                        return ListViews(uiApplication, argsJson);

                    case "list_sheets":
                        return ListSheets(uiApplication, argsJson);

                    case "list_schedules":
                        return ListSchedules(uiApplication, argsJson);

                    case "get_element":
                        return GetElement(uiApplication, argsJson);

                    case "get_parameters":
                        return GetParameters(uiApplication, argsJson);

                    case "select_elements":
                        return SelectElements(uiApplication, argsJson);

                    case "zoom_to_elements":
                        return ZoomToElements(uiApplication, argsJson);

                    case "highlight_elements":
                        return HighlightElements(uiApplication, argsJson);

                    case "activate_view":
                        return ActivateView(uiApplication, argsJson);

                    case "preview_set_parameters":
                        return _writes.PreviewSetParameters(
                            RequireWritableDocument(uiApplication),
                            Parse<PreviewSetParametersArgs>(argsJson));

                    case "apply_set_parameters":
                        return _writes.ApplySetParameters(
                            RequireWritableDocument(uiApplication),
                            Parse<PreviewRefArgs>(argsJson).PreviewId);

                    case "preview_create_sheet":
                        return _writes.PreviewCreateSheet(
                            RequireWritableDocument(uiApplication),
                            Parse<PreviewCreateSheetArgs>(argsJson));

                    case "apply_create_sheet":
                        return _writes.ApplyCreateSheet(
                            RequireWritableDocument(uiApplication),
                            Parse<PreviewRefArgs>(argsJson).PreviewId);

                    case "preview_place_view":
                        return _writes.PreviewPlaceView(
                            RequireWritableDocument(uiApplication),
                            Parse<PreviewPlaceViewArgs>(argsJson));

                    case "apply_place_view":
                        return _writes.ApplyPlaceView(
                            RequireWritableDocument(uiApplication),
                            Parse<PreviewRefArgs>(argsJson).PreviewId);

                    case "preview_create_view":
                        return _writes.PreviewCreateView(
                            RequireWritableDocument(uiApplication),
                            Parse<PreviewCreateViewArgs>(argsJson));

                    case "apply_create_view":
                        return _writes.ApplyCreateView(
                            RequireWritableDocument(uiApplication),
                            Parse<PreviewRefArgs>(argsJson).PreviewId);

                    case "preview_create_schedule":
                        return _writes.PreviewCreateSchedule(
                            RequireWritableDocument(uiApplication),
                            Parse<PreviewCreateScheduleArgs>(argsJson));

                    case "apply_create_schedule":
                        return _writes.ApplyCreateSchedule(
                            RequireWritableDocument(uiApplication),
                            Parse<PreviewRefArgs>(argsJson).PreviewId);

                    default:
                        throw new RevitServiceException(
                            McpErrorCodes.InvalidArgument,
                            "Неизвестный инструмент: " + tool + ".");
                }
            }
            finally
            {
                // Держим файл обнаружения в актуальном состоянии для list_instances.
                _bridge.RefreshDocumentInfo(uiApplication?.ActiveUIDocument?.Document);
            }
        }

        private McpStatusResult Status(UIApplication uiApplication)
        {
            McpStatusResult result = new McpStatusResult
            {
                Connected = true,
                Protocol = McpProtocol.Version,
                PluginVersion = PluginConstants.Version,
                RevitVersion = uiApplication?.Application?.VersionNumber,
                RevitBuild = uiApplication?.Application?.VersionBuild,
                UserName = Environment.UserName,
                PipeName = _bridge.PipeName,
                StartedUtcMs = _bridge.StartedUtcMs,
                WriteEnabled = _bridge.WriteEnabled
            };

            Document document = uiApplication?.ActiveUIDocument?.Document;
            if (document == null)
            {
                return result;
            }

            result.Document = DocumentService.GetInfo(document);
            result.LengthUnit = DocumentService.GetLengthUnitLabel(document);

            View activeView = uiApplication.ActiveUIDocument.ActiveView;
            if (activeView != null)
            {
                result.ActiveView = ViewService.Describe(document, activeView);
            }

            return result;
        }

        private static McpSelectionResult GetSelection(UIApplication uiApplication, string argsJson)
        {
            GetSelectionArgs args = McpJson.Deserialize<GetSelectionArgs>(argsJson)
                                    ?? new GetSelectionArgs();
            int limit = ClampLimit(args.Limit, 200, 1000);

            int total;
            List<ElementInfo> items = SelectionService.GetSelection(uiApplication, limit, out total);

            return new McpSelectionResult
            {
                Total = total,
                Returned = items.Count,
                Truncated = total > items.Count,
                Items = items
            };
        }

        private static McpLevelListResult ListLevels(UIApplication uiApplication, string argsJson)
        {
            Document document = DocumentService.RequireDocument(uiApplication);
            ListLevelsArgs args = McpJson.Deserialize<ListLevelsArgs>(argsJson)
                                  ?? new ListLevelsArgs();
            int limit = ClampLimit(args.Limit, 500, 1000);

            List<LevelInfo> all = DocumentService.GetLevels(document);
            List<LevelInfo> items = Page(all, limit);

            return new McpLevelListResult
            {
                LengthUnit = DocumentService.GetLengthUnitLabel(document),
                Total = all.Count,
                Returned = items.Count,
                Truncated = all.Count > items.Count,
                Items = items
            };
        }

        private static McpViewListResult ListViews(UIApplication uiApplication, string argsJson)
        {
            Document document = DocumentService.RequireDocument(uiApplication);
            ListViewsArgs args = McpJson.Deserialize<ListViewsArgs>(argsJson) ?? new ListViewsArgs();
            int limit = ClampLimit(args.Limit, 200, 1000);

            int total;
            List<ViewInfo> items = ViewService.ListViews(
                document,
                args.NameContains,
                args.ViewType,
                args.IncludeTemplates ?? false,
                limit,
                out total);

            return new McpViewListResult
            {
                Total = total,
                Returned = items.Count,
                Truncated = total > items.Count,
                Items = items
            };
        }

        private static McpSheetListResult ListSheets(UIApplication uiApplication, string argsJson)
        {
            Document document = DocumentService.RequireDocument(uiApplication);
            ListSheetsArgs args = McpJson.Deserialize<ListSheetsArgs>(argsJson) ?? new ListSheetsArgs();
            int limit = ClampLimit(args.Limit, 200, 1000);

            int total;
            List<SheetInfo> items = SheetService.ListSheets(document, args.NameContains, limit, out total);

            return new McpSheetListResult
            {
                Total = total,
                Returned = items.Count,
                Truncated = total > items.Count,
                Items = items
            };
        }

        private static McpScheduleListResult ListSchedules(UIApplication uiApplication, string argsJson)
        {
            Document document = DocumentService.RequireDocument(uiApplication);
            ListSchedulesArgs args = McpJson.Deserialize<ListSchedulesArgs>(argsJson)
                                     ?? new ListSchedulesArgs();
            int limit = ClampLimit(args.Limit, 200, 1000);

            int total;
            List<ScheduleInfo> items =
                ViewService.ListSchedules(document, args.NameContains, limit, out total);

            return new McpScheduleListResult
            {
                Total = total,
                Returned = items.Count,
                Truncated = total > items.Count,
                Items = items
            };
        }

        private static McpElementResult GetElement(UIApplication uiApplication, string argsJson)
        {
            Document document = DocumentService.RequireDocument(uiApplication);
            GetElementArgs args = McpJson.Deserialize<GetElementArgs>(argsJson) ?? new GetElementArgs();
            if (args.ElementId <= 0)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "elementId должен быть положительным числом.");
            }

            Element element = ElementService.RequireElement(document, args.ElementId);

            return new McpElementResult
            {
                Element = ElementService.Describe(document, element),
                ParameterCount = ElementService.GetParameters(element).Count
            };
        }

        private static McpParameterListResult GetParameters(UIApplication uiApplication, string argsJson)
        {
            Document document = DocumentService.RequireDocument(uiApplication);
            GetParametersArgs args = McpJson.Deserialize<GetParametersArgs>(argsJson)
                                     ?? new GetParametersArgs();
            if (args.ElementId <= 0)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "elementId должен быть положительным числом.");
            }

            int limit = ClampLimit(args.Limit, 300, 2000);
            Element element = ElementService.RequireElement(document, args.ElementId);
            List<ParameterInfo> all = ElementService.GetParameters(element);
            List<ParameterInfo> items = Page(all, limit);

            return new McpParameterListResult
            {
                ElementId = args.ElementId,
                Total = all.Count,
                Returned = items.Count,
                Truncated = all.Count > items.Count,
                Parameters = items
            };
        }

        private static SelectionResult SelectElements(UIApplication uiApplication, string argsJson)
        {
            SelectElementsArgs args = McpJson.Deserialize<SelectElementsArgs>(argsJson)
                                      ?? new SelectElementsArgs();

            return SelectionService.Select(uiApplication, args.ElementIds ?? new List<int>());
        }

        private static ZoomResult ZoomToElements(UIApplication uiApplication, string argsJson)
        {
            ZoomToElementsArgs args = McpJson.Deserialize<ZoomToElementsArgs>(argsJson)
                                      ?? new ZoomToElementsArgs();

            return SelectionService.Zoom(uiApplication, args.ElementIds ?? new List<int>());
        }

        private static HighlightResult HighlightElements(UIApplication uiApplication, string argsJson)
        {
            HighlightElementsArgs args = McpJson.Deserialize<HighlightElementsArgs>(argsJson)
                                         ?? new HighlightElementsArgs();

            return SelectionService.Highlight(uiApplication, args.ElementIds ?? new List<int>());
        }

        private static ViewInfo ActivateView(UIApplication uiApplication, string argsJson)
        {
            ActivateViewArgs args = McpJson.Deserialize<ActivateViewArgs>(argsJson)
                                    ?? new ActivateViewArgs();

            if (args.ViewId <= 0)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "viewId должен быть положительным числом.");
            }

            return SelectionService.ActivateView(uiApplication, args.ViewId);
        }

        private static T Parse<T>(string argsJson) where T : class, new()
        {
            return McpJson.Deserialize<T>(argsJson) ?? new T();
        }

        private Document RequireWritableDocument(UIApplication uiApplication)
        {
            if (!_bridge.WriteEnabled)
            {
                throw new RevitServiceException(
                    McpErrorCodes.WriteDisabled,
                    "Запись в модель выключена. Включите «Разрешить запись» в Revit → RevMate → Настройки → MCP-мост.");
            }

            Document document = DocumentService.RequireDocument(uiApplication);
            if (document.IsReadOnly)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ReadOnlyDocument,
                    "Документ открыт только для чтения: запись невозможна.");
            }

            return document;
        }

        private static int ClampLimit(int? limit, int defaultValue, int maxValue)
        {
            int value = limit.GetValueOrDefault(defaultValue);
            if (value <= 0)
            {
                value = defaultValue;
            }

            return Math.Min(value, maxValue);
        }

        private static List<T> Page<T>(List<T> items, int limit)
        {
            if (items.Count <= limit)
            {
                return items;
            }

            return items.GetRange(0, limit);
        }
    }
}
