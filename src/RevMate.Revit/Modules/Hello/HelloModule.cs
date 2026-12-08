using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using RevMate.Core.Common;
using RevMate.Revit.Infrastructure;

namespace RevMate.Revit.Modules.Hello
{
    /// <summary>
    /// Тестовый модуль: проверяет, что плагин собирается, загружается и показывает диалог.
    /// При добавлении реальных модулей его можно удалить.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    [Regeneration(RegenerationOption.Manual)]
    public sealed class HelloModule : RevitModuleBase
    {
        public override string Id => "hello";

        public override string Title => "Привет";

        public override string Icon => "hello";

        public override string Panel => "Общее";

        public override int Order => 100;

        public override string ToolTip => "Проверка установки RevMate: показывает версии плагина и Revit.";

        public override Result Run(UIApplication uiApplication)
        {
            string revitVersion = uiApplication?.Application?.VersionNumber ?? "неизвестно";
            Logger.Info($"Модуль hello запущен. Revit {revitVersion}.");
            TaskDialog.Show(
                PluginConstants.Name,
                $"RevMate {PluginConstants.Version} работает.\nRevit {revitVersion}.");
            return Result.Succeeded;
        }
    }
}
