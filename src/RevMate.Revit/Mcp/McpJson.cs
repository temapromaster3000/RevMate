using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace RevMate.Revit.Mcp
{
    /// <summary>
    /// JSON внутри плагина. Используется DataContractJsonSerializer: он есть и в .NET
    /// Framework 4.8 (Revit 2021–2024), и в .NET 8/10 (Revit 2025–2027), поэтому
    /// System.Text.Json не тянется в net48-сборку.
    /// </summary>
    internal static class McpJson
    {
        public static string Serialize(object value)
        {
            if (value == null)
            {
                return null;
            }

            DataContractJsonSerializer serializer =
                new DataContractJsonSerializer(value.GetType());

            using (MemoryStream stream = new MemoryStream())
            {
                serializer.WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static T Deserialize<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            DataContractJsonSerializer serializer =
                new DataContractJsonSerializer(typeof(T));

            using (MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                return serializer.ReadObject(stream) as T;
            }
        }
    }
}
