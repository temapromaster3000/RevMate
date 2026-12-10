using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.Revit.DB;
using RevMate.Mcp.Contracts;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// Чтение документа: активный документ, единицы проекта, уровни.
    /// </summary>
    internal static class DocumentService
    {
        public static Document RequireDocument(Autodesk.Revit.UI.UIApplication uiApplication)
        {
            Document document = uiApplication?.ActiveUIDocument?.Document;
            if (document == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.NoDocument,
                    "В Revit не открыт документ.");
            }

            return document;
        }

        public static DocumentInfo GetInfo(Document document)
        {
            return new DocumentInfo
            {
                Title = document.Title,
                PathName = document.PathName,
                IsReadOnly = document.IsReadOnly,
                IsWorkshared = document.IsWorkshared,
                IsModified = document.IsModified,
                IsFamilyDocument = document.IsFamilyDocument
            };
        }

        public static string GetLengthUnitLabel(Document document)
        {
            try
            {
                return LabelUtils.GetLabelForUnit(GetLengthUnitId(document));
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static double ConvertFromInternal(Document document, double value)
        {
            return UnitUtils.ConvertFromInternalUnits(value, GetLengthUnitId(document));
        }

        public static List<LevelInfo> GetLevels(Document document)
        {
            List<LevelInfo> result = new List<LevelInfo>();
            FilteredElementCollector collector =
                new FilteredElementCollector(document).OfClass(typeof(Level));

            foreach (Element element in collector)
            {
                Level level = element as Level;
                if (level == null)
                {
                    continue;
                }

                string elevationText = null;
                try
                {
                    elevationText = level
                        .get_Parameter(BuiltInParameter.LEVEL_ELEV)?
                        .AsValueString();
                }
                catch (Exception)
                {
                    // Отметка — украшение ответа; имя и число важнее.
                }

                result.Add(new LevelInfo
                {
                    Id = RevitId.ToLong(level.Id),
                    Name = level.Name,
                    Elevation = ConvertFromInternal(document, level.Elevation),
                    ElevationText = elevationText
                });
            }

            result.Sort((left, right) =>
            {
                int byElevation = left.Elevation.CompareTo(right.Elevation);
                return byElevation != 0
                    ? byElevation
                    : string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });

            return result;
        }

        public static string FormatNumber(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static ForgeTypeId GetLengthUnitId(Document document)
        {
            return document.GetUnits()
                .GetFormatOptions(SpecTypeId.Length)
                .GetUnitTypeId();
        }
    }
}
