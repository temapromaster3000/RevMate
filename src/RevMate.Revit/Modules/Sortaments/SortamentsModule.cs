using System;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.Services;
using RevMate.Revit.UI;
using RevMate.Revit.UI.Controls;

namespace RevMate.Revit.Modules.Sortaments
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public sealed class SortamentsModule : RevitModuleBase
    {
        public override string Id => "sortaments";

        public override string Title => "Сортаменты";

        public override string Icon => "sortaments";

        public override string Panel => "Трубы";

        public override int Order => 10;

        public override string ToolTip =>
            "Просмотр и правка каталогов PipeSegment: DN, наружный и внутренний диаметр, " +
            "толщина стенки и количество труб в модели.";

        public override bool CanRun(UIApplication uiApplication, out string reason)
        {
            if (uiApplication?.ActiveUIDocument?.Document == null)
            {
                reason = "Откройте модель Revit.";
                return false;
            }

            reason = null;
            return true;
        }

        public override Result Run(UIApplication uiApplication)
        {
            try
            {
                Theme.EnsureLoaded();

                Document document = uiApplication.ActiveUIDocument.Document;
                SortamentsWindow window = new SortamentsWindow(document, new SortamentService());
                new WindowInteropHelper(window)
                {
                    Owner = uiApplication.MainWindowHandle
                };

                window.ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Logger.Error("Сортаменты: не удалось открыть окно: " + ex);
                RevMateMessageDialog.ShowError(
                    null,
                    "Сортаменты труб",
                    ex.Message);
                return Result.Failed;
            }
        }
    }
}
