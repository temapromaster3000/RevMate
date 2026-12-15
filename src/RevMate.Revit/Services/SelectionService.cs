using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevMate.Mcp.Contracts;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// Текущее выделение и навигация по элементам.
    /// </summary>
    internal static class SelectionService
    {
        private const int MaxElementsPerCall = 5000;

        public static List<ElementInfo> GetSelection(
            UIApplication uiApplication,
            int limit,
            out int total)
        {
            Document document = DocumentService.RequireDocument(uiApplication);
            UIDocument uidocument = uiApplication.ActiveUIDocument;
            List<ElementInfo> result = new List<ElementInfo>();
            total = 0;

            if (uidocument == null)
            {
                return result;
            }

            ICollection<ElementId> selectedIds = uidocument.Selection.GetElementIds();
            foreach (ElementId elementId in selectedIds)
            {
                Element element = document.GetElement(elementId);
                if (element == null)
                {
                    continue;
                }

                total++;
                if (result.Count < limit)
                {
                    result.Add(ElementService.Describe(document, element));
                }
            }

            return result;
        }

        public static SelectionResult Select(
            UIApplication uiApplication,
            IReadOnlyList<int> requestedIds)
        {
            UIDocument uidocument = RequireUidocument(uiApplication);
            List<ElementId> elementIds = RequireElementIds(uidocument.Document, requestedIds);

            try
            {
                uidocument.Selection.SetElementIds(elementIds);
            }
            catch (Exception ex)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Не удалось выделить элементы: " + ex.Message);
            }

            uidocument.RefreshActiveView();

            return new SelectionResult
            {
                Requested = requestedIds.Count,
                Selected = elementIds.Count
            };
        }

        public static ZoomResult Zoom(
            UIApplication uiApplication,
            IReadOnlyList<int> requestedIds)
        {
            UIDocument uidocument = RequireUidocument(uiApplication);
            RequireGraphicalView(uidocument.ActiveView);
            List<ElementId> elementIds = RequireElementIds(uidocument.Document, requestedIds);

            ZoomToElements(uidocument, elementIds);
            uidocument.RefreshActiveView();

            return new ZoomResult
            {
                Requested = requestedIds.Count,
                Affected = elementIds.Count
            };
        }

        /// <summary>
        /// Подсветка = выделение + зум. Модель и вид не изменяются.
        /// </summary>
        public static HighlightResult Highlight(
            UIApplication uiApplication,
            IReadOnlyList<int> requestedIds)
        {
            UIDocument uidocument = RequireUidocument(uiApplication);
            RequireGraphicalView(uidocument.ActiveView);
            List<ElementId> elementIds = RequireElementIds(uidocument.Document, requestedIds);

            ZoomToElements(uidocument, elementIds);

            try
            {
                uidocument.Selection.SetElementIds(elementIds);
            }
            catch (Exception ex)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Не удалось выделить элементы: " + ex.Message);
            }

            uidocument.RefreshActiveView();

            return new HighlightResult
            {
                Requested = requestedIds.Count,
                Selected = elementIds.Count,
                Zoomed = true
            };
        }

        public static ViewInfo ActivateView(UIApplication uiApplication, int viewId)
        {
            UIDocument uidocument = RequireUidocument(uiApplication);
            View view = ViewService.RequireView(uidocument.Document, viewId);

            if (view.IsTemplate)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidView,
                    "Шаблон вида нельзя сделать активным.");
            }

            try
            {
                uidocument.ActiveView = view;
            }
            catch (Exception ex)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidView,
                    "Не удалось активировать вид «" + view.Name + "»: " + ex.Message);
            }

            uidocument.RefreshActiveView();
            return ViewService.Describe(uidocument.Document, view);
        }

        /// <summary>
        /// Зум по габариту элементов в активном виде. Не использует UIDocument.ShowElements:
        /// тот показывает модальное окно Revit, если элемент не виден в виде, и блокирует мост.
        /// </summary>
        private static void ZoomToElements(UIDocument uidocument, List<ElementId> elementIds)
        {
            View view = uidocument.ActiveView;
            BoundingBoxXYZ union = null;

            foreach (ElementId elementId in elementIds)
            {
                Element element = uidocument.Document.GetElement(elementId);
                if (element == null)
                {
                    continue;
                }

                BoundingBoxXYZ box = null;
                try
                {
                    box = element.get_BoundingBox(view);
                }
                catch (Exception)
                {
                    // У части элементов габарита в виде нет.
                }

                if (box == null || box.Min == null || box.Max == null)
                {
                    continue;
                }

                union = union == null ? CloneBox(box) : UnionBox(union, box);
            }

            if (union == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ElementNotVisible,
                    "Элементы не видны в активном виде.");
            }

            const double minSize = 1e-6;
            const double pad = 1.201; // ~1 фут во внутренних единицах Revit
            double minX = union.Min.X;
            double minY = union.Min.Y;
            double minZ = union.Min.Z;
            double maxX = union.Max.X;
            double maxY = union.Max.Y;
            double maxZ = union.Max.Z;

            if (maxX - minX < minSize)
            {
                minX -= pad;
                maxX += pad;
            }

            if (maxY - minY < minSize)
            {
                minY -= pad;
                maxY += pad;
            }

            if (maxZ - minZ < minSize)
            {
                minZ -= pad;
                maxZ += pad;
            }

            UIView uiView = null;
            foreach (UIView openView in uidocument.GetOpenUIViews())
            {
                if (openView.ViewId.Equals(view.Id))
                {
                    uiView = openView;
                    break;
                }
            }

            if (uiView == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidView,
                    "Активный вид не открыт в окне Revit.");
            }

            try
            {
                uiView.ZoomAndCenterRectangle(
                    new XYZ(minX, minY, minZ),
                    new XYZ(maxX, maxY, maxZ));
            }
            catch (Exception ex)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidView,
                    "Не удалось изменить масштаб вида: " + ex.Message);
            }
        }

        private static BoundingBoxXYZ CloneBox(BoundingBoxXYZ box)
        {
            return new BoundingBoxXYZ
            {
                Min = new XYZ(box.Min.X, box.Min.Y, box.Min.Z),
                Max = new XYZ(box.Max.X, box.Max.Y, box.Max.Z)
            };
        }

        private static BoundingBoxXYZ UnionBox(BoundingBoxXYZ left, BoundingBoxXYZ right)
        {
            return new BoundingBoxXYZ
            {
                Min = new XYZ(
                    Math.Min(left.Min.X, right.Min.X),
                    Math.Min(left.Min.Y, right.Min.Y),
                    Math.Min(left.Min.Z, right.Min.Z)),
                Max = new XYZ(
                    Math.Max(left.Max.X, right.Max.X),
                    Math.Max(left.Max.Y, right.Max.Y),
                    Math.Max(left.Max.Z, right.Max.Z))
            };
        }

        private static UIDocument RequireUidocument(UIApplication uiApplication)
        {
            UIDocument uidocument = uiApplication?.ActiveUIDocument;
            if (uidocument == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.NoDocument,
                    "В Revit не открыт документ.");
            }

            return uidocument;
        }

        private static List<ElementId> RequireElementIds(
            Document document,
            IReadOnlyList<int> requestedIds)
        {
            if (requestedIds == null || requestedIds.Count == 0)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Передайте хотя бы один elementId.");
            }

            if (requestedIds.Count > MaxElementsPerCall)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "За один вызов можно передать не больше " +
                    MaxElementsPerCall + " элементов.");
            }

            List<ElementId> result = new List<ElementId>();
            HashSet<int> seen = new HashSet<int>();

            foreach (int requestedId in requestedIds)
            {
                if (requestedId <= 0)
                {
                    throw new RevitServiceException(
                        McpErrorCodes.InvalidArgument,
                        "elementId должен быть положительным числом: " + requestedId + ".");
                }

                if (!seen.Add(requestedId))
                {
                    continue;
                }

                Element element = document.GetElement(RevitId.FromInt(requestedId));
                if (element == null)
                {
                    throw new RevitServiceException(
                        McpErrorCodes.ElementNotFound,
                        "Элемент с id " + requestedId + " не найден в документе.");
                }

                result.Add(element.Id);
            }

            return result;
        }

        private static void RequireGraphicalView(View view)
        {
            if (view == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.NoDocument,
                    "В документе нет активного вида.");
            }

            if (!IsGraphicalView(view.ViewType))
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidView,
                    "Активный вид " + view.ViewType +
                    " не поддерживает зум. Переключитесь на вид модели через activate_view.");
            }
        }

        private static bool IsGraphicalView(ViewType viewType)
        {
            switch (viewType)
            {
                case ViewType.FloorPlan:
                case ViewType.CeilingPlan:
                case ViewType.Elevation:
                case ViewType.ThreeD:
                case ViewType.DraftingView:
                case ViewType.Legend:
                case ViewType.EngineeringPlan:
                case ViewType.AreaPlan:
                case ViewType.Section:
                case ViewType.Detail:
                    return true;
                default:
                    return false;
            }
        }
    }
}
