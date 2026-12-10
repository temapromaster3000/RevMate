using System;
using Autodesk.Revit.UI;
using RevMate.Core.Common;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.Modules;
using RevMate.Revit.Ribbon;
using RevMate.Revit.UI;

namespace RevMate.Revit
{
    /// <summary>
    /// Точка входа плагина: создаёт вкладку и кнопки модулей.
    /// </summary>
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                Theme.EnsureLoaded();
                RibbonBuilder.Build(application, ModuleRegistry.All);
                PluginServices.Initialize(application);
                Logger.Info($"RevMate {PluginConstants.Version} загружен.");
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Logger.Error("Ошибка запуска: " + ex);
                TaskDialog.Show(PluginConstants.Name, "Не удалось запустить RevMate:\n" + ex.Message);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            PluginServices.Shutdown();
            Logger.Info("RevMate выгружен.");
            return Result.Succeeded;
        }
    }
}
