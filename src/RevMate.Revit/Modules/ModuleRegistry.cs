using System.Collections.Generic;
using RevMate.Revit.Modules.Hello;
using RevMate.Revit.Modules.Sortaments;
using RevMate.Revit.Modules.SystemSchemes;

namespace RevMate.Revit.Modules
{
    /// <summary>
    /// Явный список модулей. Новый модуль добавляется одной строкой.
    /// Reflection-сканирование намеренно не используется: состав плагина
    /// должен быть предсказуемым и проверяться компилятором.
    /// </summary>
    internal static class ModuleRegistry
    {
        public static IReadOnlyList<IRevitModule> All { get; } = new IRevitModule[]
        {
            new SortamentsModule(),
            new SystemSchemesModule(),
            new HelloModule(),
        };
    }
}
