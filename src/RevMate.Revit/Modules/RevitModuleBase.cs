using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace RevMate.Revit.Modules
{
    /// <summary>
    /// Базовая реализация модуля: связывает контракт с точкой входа Revit
    /// и централизованно проверяет <see cref="IRevitModule.CanRun"/>.
    /// </summary>
    public abstract class RevitModuleBase : IRevitModule, IExternalCommand
    {
        public abstract string Id { get; }

        public abstract string Title { get; }

        public abstract string Icon { get; }

        public abstract string Panel { get; }

        public abstract int Order { get; }

        public abstract string ToolTip { get; }

        public virtual bool CanRun(UIApplication uiApplication, out string reason)
        {
            reason = null;
            return true;
        }

        public abstract Result Run(UIApplication uiApplication);

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            if (!CanRun(commandData.Application, out string reason))
            {
                message = reason;
                return Result.Cancelled;
            }

            return Run(commandData.Application);
        }
    }
}
