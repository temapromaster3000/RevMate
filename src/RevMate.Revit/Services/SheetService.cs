using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// Листы документа.
    /// </summary>
    internal static class SheetService
    {
        public static List<SheetInfo> ListSheets(
            Document document,
            string nameContains,
            int limit,
            out int total)
        {
            List<SheetInfo> result = new List<SheetInfo>();
            total = 0;

            FilteredElementCollector collector =
                new FilteredElementCollector(document).OfClass(typeof(ViewSheet));

            foreach (Element element in collector)
            {
                ViewSheet sheet = element as ViewSheet;
                if (sheet == null || sheet.IsTemplate)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(nameContains) &&
                    sheet.SheetNumber.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) < 0 &&
                    sheet.Name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                total++;
                if (result.Count < limit)
                {
                    result.Add(new SheetInfo
                    {
                        Id = RevitId.ToLong(sheet.Id),
                        Number = sheet.SheetNumber,
                        Name = sheet.Name,
                        IsPlaceholder = sheet.IsPlaceholder
                    });
                }
            }

            result.Sort((left, right) =>
            {
                int byNumber = string.Compare(left.Number, right.Number, StringComparison.OrdinalIgnoreCase);
                return byNumber != 0
                    ? byNumber
                    : string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });

            return result;
        }

        public static ViewSheet CreateSheet(
            Document document,
            string number,
            string name,
            ElementId titleBlockTypeId)
        {
            ViewSheet sheet = ViewSheet.Create(
                document,
                titleBlockTypeId ?? ElementId.InvalidElementId);

            sheet.SheetNumber = number;
            sheet.Name = name;
            return sheet;
        }

        public static Viewport PlaceView(
            Document document,
            ViewSheet sheet,
            View view,
            XYZ point)
        {
            return Viewport.Create(document, sheet.Id, view.Id, point);
        }
    }
}
