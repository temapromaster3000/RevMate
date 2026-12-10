using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Encodings.Web;

namespace RevMate.McpServer;

/// <summary>
/// Форматы JSON: мост говорит в PascalCase (его пишет DataContractJsonSerializer
/// внутри Revit), ответы инструментов — в camelCase для моделей.
/// </summary>
public static class BridgeJson
{
    public static readonly JsonSerializerOptions Bridge = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static readonly JsonSerializerOptions Output = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// Revit отвечает PascalCase (DataContractJsonSerializer), а модели ждут camelCase.
    /// Приводим весь ответ моста к одному стилю, включая вложенные объекты и массивы.
    /// </summary>
    public static JsonNode? ToCamelCase(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                JsonObject result = new();
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    result[JsonNamingPolicy.CamelCase.ConvertName(property.Name)] =
                        ToCamelCase(property.Value);
                }
                return result;

            case JsonValueKind.Array:
                JsonArray array = new();
                foreach (JsonElement item in element.EnumerateArray())
                {
                    array.Add(ToCamelCase(item));
                }
                return array;

            case JsonValueKind.String:
                return JsonValue.Create(element.GetString());

            case JsonValueKind.Number:
                return element.TryGetInt64(out long integer)
                    ? JsonValue.Create(integer)
                    : JsonValue.Create(element.GetDouble());

            case JsonValueKind.True:
                return JsonValue.Create(true);

            case JsonValueKind.False:
                return JsonValue.Create(false);

            default:
                return null;
        }
    }
}
