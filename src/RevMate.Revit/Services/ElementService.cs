using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.Revit.DB;
using RevMate.Mcp.Contracts;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// Элементы модели: краткие сведения и параметры.
    /// </summary>
    internal static class ElementService
    {
        public static Element RequireElement(Document document, int elementId)
        {
            Element element = document.GetElement(RevitId.FromInt(elementId));
            if (element == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ElementNotFound,
                    "Элемент с id " + elementId + " не найден в документе.");
            }

            return element;
        }

        public static ElementInfo Describe(Document document, Element element)
        {
            if (element == null)
            {
                return null;
            }

            ElementType type = null;
            try
            {
                type = document.GetElement(element.GetTypeId()) as ElementType;
            }
            catch (Exception)
            {
                // У части системных элементов типа нет.
            }

            string levelName = null;
            try
            {
                ElementId levelId = element.LevelId;
                if (levelId != null && levelId != ElementId.InvalidElementId)
                {
                    Level level = document.GetElement(levelId) as Level;
                    levelName = level?.Name;
                }
            }
            catch (Exception)
            {
                // Не все элементы привязаны к уровню.
            }

            string ownerViewName = null;
            try
            {
                ElementId ownerViewId = element.OwnerViewId;
                if (ownerViewId != null && ownerViewId != ElementId.InvalidElementId)
                {
                    View ownerView = document.GetElement(ownerViewId) as View;
                    ownerViewName = ownerView?.Name;
                }
            }
            catch (Exception)
            {
                // У элементов модели владельца-вида нет.
            }

            FamilySymbol familySymbol = type as FamilySymbol;

            return new ElementInfo
            {
                Id = RevitId.ToLong(element.Id),
                Name = SafeName(element),
                Category = SafeCategory(element),
                TypeName = element is ElementType ? null : type?.Name,
                FamilyName = familySymbol?.Family?.Name,
                LevelName = levelName,
                OwnerViewName = ownerViewName,
                IsElementType = element is ElementType,
                IsPinned = SafePinned(element)
            };
        }

        public static List<ParameterInfo> GetParameters(Element element)
        {
            List<ParameterInfo> result = new List<ParameterInfo>();

            if (element == null)
            {
                return result;
            }

            foreach (Parameter parameter in element.Parameters)
            {
                if (parameter == null || parameter.Definition == null)
                {
                    continue;
                }

                bool isBuiltIn = parameter.Definition is InternalDefinition definition &&
                                 definition.BuiltInParameter != BuiltInParameter.INVALID;

                result.Add(new ParameterInfo
                {
                    Name = parameter.Definition.Name,
                    Id = RevitId.ToLong(parameter.Id),
                    StorageType = parameter.StorageType.ToString(),
                    Value = GetParameterValue(parameter),
                    IsReadOnly = parameter.IsReadOnly,
                    IsShared = parameter.IsShared,
                    IsBuiltIn = isBuiltIn
                });
            }

            result.Sort((left, right) =>
            {
                int byName = string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
                return byName != 0 ? byName : left.Id.CompareTo(right.Id);
            });

            return result;
        }

        private static string GetParameterValue(Parameter parameter)
        {
            try
            {
                string text = parameter.AsValueString();
                if (!string.IsNullOrEmpty(text))
                {
                    return text;
                }
            }
            catch (Exception)
            {
                // У некоторых параметров нет строкового представления; ниже — сырое значение.
            }

            try
            {
                switch (parameter.StorageType)
                {
                    case StorageType.String:
                        return parameter.AsString();
                    case StorageType.Integer:
                        return parameter.AsInteger().ToString(CultureInfo.InvariantCulture);
                    case StorageType.Double:
                        return parameter.AsDouble().ToString("0.###", CultureInfo.InvariantCulture);
                    case StorageType.ElementId:
                        return RevitId.ToLong(parameter.AsElementId())
                            .ToString(CultureInfo.InvariantCulture);
                    default:
                        return null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string SafeName(Element element)
        {
            try
            {
                return element.Name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string SafeCategory(Element element)
        {
            try
            {
                return element.Category?.Name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool SafePinned(Element element)
        {
            try
            {
                return element.Pinned;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
