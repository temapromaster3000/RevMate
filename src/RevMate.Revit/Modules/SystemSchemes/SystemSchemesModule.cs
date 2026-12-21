using System;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.Services;
using RevMate.Revit.UI;
using RevMate.Revit.UI.Controls;

namespace RevMate.Revit.Modules.SystemSchemes
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public sealed class SystemSchemesModule : RevitModuleBase
    {
        public override string Id => "system-schemes";

        public override string Title => "Схемы систем";

        public override string Icon => "schemes";

        public override string Panel => "Инженерия";

        public override int Order => 10;

        public override string ToolTip =>
            "3D-схемы инженерных систем: выбор систем, автосоздание параметра проекта, " +
            "фильтры и виды, в том числе одна общая схема для нескольких систем.";

        public override bool CanRun(UIApplication uiApplication, out string reason)
        {
            if (uiApplication?.ActiveUIDocument?.Document == null)
            {
                reason = "Откройте модель Revit.";
                return false;
            }

            if (uiApplication.ActiveUIDocument.Document.IsFamilyDocument)
            {
                reason = "Модуль работает только в проекте, а не в семействе.";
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

                UIDocument uiDocument = uiApplication.ActiveUIDocument;
                Document document = uiDocument.Document;
                View activeView = uiDocument.ActiveView;
                long? activeViewId = activeView is View3D
                    ? RevitId.ToLong(activeView.Id)
                    : (long?)null;

                SystemSchemesWindow window = new SystemSchemesWindow(
                    document,
                    activeViewId,
                    new SystemSchemeService(),
                    viewId => ActivateView(uiDocument, document, viewId));
                new WindowInteropHelper(window)
                {
                    Owner = uiApplication.MainWindowHandle
                };

                window.ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Logger.Error("Схемы систем: не удалось открыть окно: " + ex);
                ShowOpenError(ex.Message);
                return Result.Failed;
            }
        }

        private static void ActivateView(UIDocument uiDocument, Document document, long viewId)
        {
            try
            {
                View view = document.GetElement(RevitId.FromLong(viewId)) as View;
                if (view == null || view.IsTemplate)
                {
                    return;
                }

                if (uiDocument.ActiveView == null ||
                    RevitId.ToLong(uiDocument.ActiveView.Id) != viewId)
                {
                    uiDocument.ActiveView = view;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("Схемы систем: не удалось активировать созданный вид: " + ex);
            }
        }

        private static void ShowOpenError(string message)
        {
            try
            {
                RevMateMessageDialog.ShowError(null, "Схемы систем", message);
            }
            catch (Exception dialogException)
            {
                Logger.Error(
                    "Схемы систем: не удалось показать диалог ошибки: " + dialogException +
                    "\nИсходная ошибка: " + message);
                TaskDialog.Show("RevMate — Схемы систем", "Не удалось открыть окно:\n" + message);
            }
        }
    }
}
