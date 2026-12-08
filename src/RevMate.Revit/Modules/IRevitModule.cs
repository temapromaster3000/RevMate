using Autodesk.Revit.UI;

namespace RevMate.Revit.Modules
{
    /// <summary>
    /// Контракт универсального модуля RevMate.
    /// Класс модуля дополнительно реализует <see cref="IExternalCommand"/>:
    /// Revit создаёт отдельный экземпляр по полному имени класса, указанному на кнопке.
    /// </summary>
    public interface IRevitModule
    {
        /// <summary>Стабильный идентификатор: имя кнопки и ключ настроек. Не менять после релиза.</summary>
        string Id { get; }

        /// <summary>Подпись кнопки. Перевод строки делит подпись на две строки.</summary>
        string Title { get; }

        /// <summary>Ключ иконки из общего набора RibbonIcons.</summary>
        string Icon { get; }

        /// <summary>Смысловая группа на вкладке RevMate (например, «Общее», «Оформление»).</summary>
        string Panel { get; }

        /// <summary>Порядок кнопки внутри смысловой группы.</summary>
        int Order { get; }

        /// <summary>Всплывающая подсказка кнопки.</summary>
        string ToolTip { get; }

        /// <summary>Можно ли запускать модуль в текущем состоянии Revit.</summary>
        bool CanRun(UIApplication uiApplication, out string reason);

        /// <summary>Выполнить модуль.</summary>
        Result Run(UIApplication uiApplication);
    }
}
