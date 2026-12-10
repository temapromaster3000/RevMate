using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// Текущее выделение и навигация по элементам.
    /// </summary>
    internal static class SelectionService
    {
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
    }
}
