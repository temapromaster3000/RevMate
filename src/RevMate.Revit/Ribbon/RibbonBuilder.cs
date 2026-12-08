using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.UI;
using RevMate.Core.Common;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.Modules;

namespace RevMate.Revit.Ribbon
{
    /// <summary>
    /// Строит вкладку RevMate по смысловым группам зарегистрированных модулей.
    /// Визуальные правила ленты — docs/ui-style.md.
    /// </summary>
    internal static class RibbonBuilder
    {
        public static Result Build(UIControlledApplication application, IReadOnlyList<IRevitModule> modules)
        {
            EnsureTab(application);

            string assemblyPath = Assembly.GetExecutingAssembly().Location;

            CreateSettingsPanel(application, assemblyPath);

            foreach (IGrouping<string, IRevitModule> panelGroup in modules
                         .OrderBy(module => module.Order)
                         .GroupBy(module => module.Panel))
            {
                RibbonPanel panel = GetOrCreatePanel(application, panelGroup.Key);

                foreach (IRevitModule module in panelGroup)
                {
                    if (panel.GetItems().Any(item =>
                            string.Equals(item.Name, module.Id, StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    var buttonData = new PushButtonData(
                        module.Id,
                        module.Title,
                        assemblyPath,
                        module.GetType().FullName);

                    PushButton button = panel.AddItem(buttonData) as PushButton;
                    if (button == null)
                    {
                        continue;
                    }

                    button.ToolTip = module.ToolTip;
                    button.LongDescription = module.ToolTip;
                    button.LargeImage = RibbonIcons.Get(module.Icon, 32);
                    button.Image = RibbonIcons.Get(module.Icon, 16);
                }
            }

            return Result.Succeeded;
        }

        private static void CreateSettingsPanel(UIControlledApplication application, string assemblyPath)
        {
            RibbonPanel panel = GetOrCreatePanel(application, "Настройки");
            if (panel.GetItems().Any(item =>
                    string.Equals(item.Name, "RevMate.Settings", StringComparison.Ordinal)))
            {
                return;
            }

            var buttonData = new PushButtonData(
                "RevMate.Settings",
                "Настройки",
                assemblyPath,
                "RevMate.Revit.Settings.SettingsCommand");

            PushButton button = panel.AddItem(buttonData) as PushButton;
            if (button == null)
            {
                return;
            }

            button.ToolTip = "Общая информация о RevMate, версия плагина и обновления.";
            button.LongDescription = "Настройки плагина, ссылки на проект и релизы.";
            button.LargeImage = RibbonIcons.Get("settings", 32);
            button.Image = RibbonIcons.Get("settings", 16);
        }

        private static void EnsureTab(UIControlledApplication application)
        {
            try
            {
                application.CreateRibbonTab(PluginConstants.TabName);
            }
            catch (Autodesk.Revit.Exceptions.ArgumentException)
            {
                Logger.Info($"Вкладка «{PluginConstants.TabName}» уже существует.");
            }
        }

        private static RibbonPanel GetOrCreatePanel(
            UIControlledApplication application,
            string panelName)
        {
            foreach (RibbonPanel panel in application.GetRibbonPanels(PluginConstants.TabName))
            {
                if (string.Equals(panel.Name, panelName, StringComparison.Ordinal))
                {
                    return panel;
                }
            }

            return application.CreateRibbonPanel(PluginConstants.TabName, panelName);
        }
    }
}
