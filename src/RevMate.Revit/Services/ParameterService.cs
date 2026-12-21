using System;
using System.Globalization;
using Autodesk.Revit.DB;
using RevMate.Mcp.Contracts;

namespace RevMate.Revit.Services
{
    /// <summary>
    /// Поиск, чтение, проверка и запись параметров элементов.
    /// </summary>
    internal static class ParameterService
    {
        public static Parameter RequireParameter(Element element, string name, int? parameterId)
        {
            if (element == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ElementNotFound,
                    "Элемент не найден.");
            }

            if (parameterId.HasValue)
            {
                foreach (Parameter parameter in element.Parameters)
                {
                    if (parameter == null || parameter.Definition == null)
                    {
                        continue;
                    }

                    if (RevitId.ToLong(parameter.Id) == parameterId.Value)
                    {
                        return parameter;
                    }
                }

                throw new RevitServiceException(
                    McpErrorCodes.ParameterNotFound,
                    "Параметр с id " + parameterId.Value + " не найден у элемента.");
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidArgument,
                    "Укажите имя или id параметра.");
            }

            string trimmed = name.Trim();
            Parameter match = null;

            foreach (Parameter parameter in element.Parameters)
            {
                if (parameter == null || parameter.Definition == null)
                {
                    continue;
                }

                if (!string.Equals(
                    parameter.Definition.Name,
                    trimmed,
                    StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (match != null)
                {
                    throw new RevitServiceException(
                        McpErrorCodes.InvalidArgument,
                        "У элемента несколько параметров с именем «" + trimmed +
                        "». Укажите parameterId.");
                }

                match = parameter;
            }

            if (match == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ParameterNotFound,
                    "Параметр «" + trimmed + "» не найден у элемента.");
            }

            return match;
        }

        public static void RequireWritable(Parameter parameter)
        {
            if (parameter.IsReadOnly)
            {
                throw new RevitServiceException(
                    McpErrorCodes.ParameterReadOnly,
                    "Параметр «" + parameter.Definition.Name + "» только для чтения.");
            }
        }

        public static void ValidateValue(Document document, Parameter parameter, string value)
        {
            if (value == null)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidParameterValue,
                    "Не задано значение параметра «" + parameter.Definition.Name + "».");
            }

            switch (parameter.StorageType)
            {
                case StorageType.String:
                    return;

                case StorageType.Integer:
                    int integerValue;
                    if (!int.TryParse(
                        value.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out integerValue))
                    {
                        throw new RevitServiceException(
                            McpErrorCodes.InvalidParameterValue,
                            "Параметр «" + parameter.Definition.Name +
                            "» целочисленный: ожидается целое число.");
                    }
                    return;

                case StorageType.Double:
                    double doubleValue;
                    if (!TryParseDouble(value, out doubleValue))
                    {
                        throw new RevitServiceException(
                            McpErrorCodes.InvalidParameterValue,
                            "Параметр «" + parameter.Definition.Name +
                            "» числовой: ожидается число в единицах проекта.");
                    }
                    return;

                case StorageType.ElementId:
                    int elementId;
                    if (!int.TryParse(
                        value.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out elementId) ||
                        elementId <= 0)
                    {
                        throw new RevitServiceException(
                            McpErrorCodes.InvalidParameterValue,
                            "Параметр «" + parameter.Definition.Name +
                            "» ссылается на элемент: ожидается положительный id элемента.");
                    }

                    if (document.GetElement(RevitId.FromInt(elementId)) == null)
                    {
                        throw new RevitServiceException(
                            McpErrorCodes.ElementNotFound,
                            "Элемент с id " + elementId + " не найден в документе.");
                    }
                    return;

                default:
                    throw new RevitServiceException(
                        McpErrorCodes.InvalidParameterValue,
                        "Неподдерживаемый тип параметра «" + parameter.Definition.Name + "».");
            }
        }

        public static void ApplyValue(Parameter parameter, string value)
        {
            bool success;

            switch (parameter.StorageType)
            {
                case StorageType.String:
                    success = parameter.Set(value);
                    break;

                case StorageType.Integer:
                    int integerValue = int.Parse(
                        value.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture);
                    success = parameter.Set(integerValue);
                    break;

                case StorageType.Double:
                    success = parameter.SetValueString(value.Trim());
                    break;

                case StorageType.ElementId:
                    int elementId = int.Parse(
                        value.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture);
                    success = parameter.Set(RevitId.FromInt(elementId));
                    break;

                default:
                    success = false;
                    break;
            }

            if (!success)
            {
                throw new RevitServiceException(
                    McpErrorCodes.InvalidParameterValue,
                    "Revit не принял значение для параметра «" +
                    parameter.Definition.Name + "».");
            }
        }

        public static string GetValueText(Parameter parameter)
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

        private static bool TryParseDouble(string text, out double value)
        {
            string trimmed = text.Trim();
            const NumberStyles styles = NumberStyles.Float | NumberStyles.AllowThousands;

            if (double.TryParse(trimmed, styles, CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) &&
                !double.IsInfinity(value))
            {
                return true;
            }

            if (double.TryParse(trimmed, styles, CultureInfo.CurrentCulture, out value) &&
                !double.IsNaN(value) &&
                !double.IsInfinity(value))
            {
                return true;
            }

            value = 0;
            return false;
        }
    }
}
