using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevMate.Mcp.Contracts;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// Виды и спецификации: активный вид, списки, активация.
    /// </summary>
    internal static class ViewService
    {
        public static ViewInfo GetActiveView(UIApplication uiApplication)
        {
            Document document = DocumentService.RequireDocument(uiApplication);
            View view = uiApplication.ActiveUIDocument?.ActiveView;
            if (view == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.NoDocument,
                    "В документе нет активного вида.");
            }

            return Describe(document, view);
        }

        public static List<ViewInfo> ListViews(
            Document document,
            string nameContains,
            string viewType,
            bool includeTemplates,
            int limit,
            out int total)
        {
            List<ViewInfo> result = new List<ViewInfo>();
            total = 0;

            FilteredElementCollector collector =
                new FilteredElementCollector(document).OfClass(typeof(View));

            foreach (Element element in collector)
            {
                View view = element as View;
                if (view == null)
                {
                    continue;
                }

                if (!includeTemplates && view.IsTemplate)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(nameContains) &&
                    view.Name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(viewType) &&
                    !string.Equals(
                        view.ViewType.ToString(),
                        viewType,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                total++;
                if (result.Count < limit)
                {
                    result.Add(Describe(document, view));
                }
            }

            result.Sort((left, right) =>
            {
                int byType = string.Compare(left.ViewType, right.ViewType, StringComparison.OrdinalIgnoreCase);
                return byType != 0
                    ? byType
                    : string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });

            return result;
        }

        public static List<ScheduleInfo> ListSchedules(
            Document document,
            string nameContains,
            int limit,
            out int total)
        {
            List<ScheduleInfo> result = new List<ScheduleInfo>();
            total = 0;

            FilteredElementCollector collector =
                new FilteredElementCollector(document).OfClass(typeof(ViewSchedule));

            foreach (Element element in collector)
            {
                ViewSchedule schedule = element as ViewSchedule;
                if (schedule == null || schedule.IsTemplate)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(nameContains) &&
                    schedule.Name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                total++;
                if (result.Count < limit)
                {
                    result.Add(new ScheduleInfo
                    {
                        Id = RevitId.ToLong(schedule.Id),
                        Name = schedule.Name,
                        Category = GetScheduleCategoryName(document, schedule),
                        IsTemplate = schedule.IsTemplate
                    });
                }
            }

            result.Sort((left, right) =>
                string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));

            return result;
        }

        public static View RequireView(Document document, int viewId)
        {
            View view = document.GetElement(RevitId.FromInt(viewId)) as View;
            if (view == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ElementNotFound,
                    "Вид с id " + viewId + " не найден в документе.");
            }

            return view;
        }

        public static ViewInfo Describe(Document document, View view)
        {
            int scale = 0;
            try
            {
                scale = view.Scale;
            }
            catch (Exception)
            {
                // У неграфических видов масштаба нет.
            }

            return new ViewInfo
            {
                Id = RevitId.ToLong(view.Id),
                Name = view.Name,
                ViewType = view.ViewType.ToString(),
                IsTemplate = view.IsTemplate,
                Scale = scale
            };
        }

        private static string GetScheduleCategoryName(Document document, ViewSchedule schedule)
        {
            try
            {
                ElementId categoryId = schedule.Definition?.CategoryId;
                if (categoryId == null || categoryId == ElementId.InvalidElementId)
                {
                    return null;
                }

                Category category = Category.GetCategory(document, categoryId);
                return category?.Name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static ViewPlan CreatePlan(
            Document document,
            ElementId viewFamilyTypeId,
            ElementId levelId,
            string name)
        {
            ViewPlan view = ViewPlan.Create(document, viewFamilyTypeId, levelId);
            view.Name = name;
            return view;
        }

        public static ViewSchedule CreateSchedule(
            Document document,
            ElementId categoryId,
            string name)
        {
            ViewSchedule schedule = ViewSchedule.CreateSchedule(document, categoryId);
            schedule.Name = name;
            return schedule;
        }

        public static bool IsGraphicalView(ViewType viewType)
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

        public static ViewFamilyType GetDefaultFloorPlanType(Document document)
        {
            FilteredElementCollector collector =
                new FilteredElementCollector(document).OfClass(typeof(ViewFamilyType));

            foreach (Element element in collector)
            {
                ViewFamilyType type = element as ViewFamilyType;
                if (type != null && type.ViewFamily == ViewFamily.FloorPlan)
                {
                    return type;
                }
            }

            return null;
        }
    }
}
