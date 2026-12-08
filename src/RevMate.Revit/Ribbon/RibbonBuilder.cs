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

            foreach (IGrouping<string, IRevitModule> panelGroup in modules
                         .OrderBy(module => module.Order)
                         .GroupBy(module => module.Panel))
            {
                RibbonPanel panel = application.CreateRibbonPanel(PluginConstants.TabName, panelGroup.Key);

                foreach (IRevitModule module in panelGroup)
                {
                    var buttonData = new PushButtonData(
                        module.Id,
                        module.Title,
                        assemblyPath,
                        module.GetType().FullName)
                    {
                        ToolTip = module.ToolTip
                    };

                    panel.AddItem(buttonData);
                }
            }

            return Result.Succeeded;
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
    }
}
