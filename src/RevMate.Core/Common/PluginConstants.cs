namespace RevMate.Core.Common
{
    /// <summary>
    /// Общие константы плагина, не зависящие от Revit API.
    /// </summary>
    public static class PluginConstants
    {
        public const string Name = "RevMate";
        public const string TabName = "RevMate";

        /// <summary>Версия плагина из Version.txt (через версию сборки).</summary>
        public static string Version =>
            typeof(PluginConstants).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
