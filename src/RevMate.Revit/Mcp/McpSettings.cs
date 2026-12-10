using System;
using System.IO;
using System.Runtime.Serialization;
using System.Text;
using RevMate.Revit.Infrastructure;

namespace RevMate.Revit.Mcp
{
    /// <summary>
    /// Настройки MCP-моста: %APPDATA%\RevMate\mcp-settings.json.
    /// По умолчанию мост и запись выключены.
    /// </summary>
    [DataContract]
    internal sealed class McpSettings
    {
        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public bool WriteEnabled { get; set; }

        public static string SettingsDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "RevMate");
            }
        }

        public static string SettingsFilePath
        {
            get { return Path.Combine(SettingsDirectory, "mcp-settings.json"); }
        }

        public static McpSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsFilePath))
                {
                    return new McpSettings();
                }

                string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                return McpJson.Deserialize<McpSettings>(json) ?? new McpSettings();
            }
            catch (Exception ex)
            {
                Logger.Warn("[MCP] Не удалось прочитать настройки: " + ex.Message);
                return new McpSettings();
            }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                string json = McpJson.Serialize(this);
                File.WriteAllText(SettingsFilePath, json, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Logger.Warn("[MCP] Не удалось сохранить настройки: " + ex.Message);
            }
        }
    }
}
