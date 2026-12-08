using System;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.UI;

namespace RevMate.Revit.Settings
{
    [Transaction(TransactionMode.ReadOnly)]
    [Regeneration(RegenerationOption.Manual)]
    public sealed class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                Theme.EnsureLoaded();

                SettingsWindow window = new SettingsWindow(commandData.Application);
                new WindowInteropHelper(window)
                {
                    Owner = commandData.Application.MainWindowHandle
                };

                window.ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Logger.Error("Не удалось открыть настройки RevMate: " + ex);
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
