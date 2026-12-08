# RevMate

[![Revit](https://img.shields.io/badge/Revit-2021%E2%80%932027-0696D7)](https://github.com/temapromaster3000/RevMate)
[![.NET](https://img.shields.io/badge/.NET-net48%20%7C%20net8.0--windows%20%7C%20net10.0--windows-512BD4)](https://github.com/temapromaster3000/RevMate)
[![Version](https://img.shields.io/badge/version-0.1.0-blue)](https://github.com/temapromaster3000/RevMate)
[![License](https://img.shields.io/github/license/temapromaster3000/RevMate?label=license)](LICENSE)

Универсальный плагин для Autodesk Revit: набор независимых модулей, которые не привязаны к конкретному проекту.

> **Статус:** каркас и первый рабочий модуль. «Сортаменты труб» показывает каталоги PipeSegment, позволяет править диаметры и толщину стенки, добавлять и удалять размеры с заменой сегмента и переносом труб. «Настройки» — версия, ссылки и переход к релизам. Тестовый «Привет» остаётся для проверки загрузки.

## Требования

- Autodesk Revit 2021–2027;
- Windows 10/11 x64;
- [.NET SDK 8.0](https://dotnet.microsoft.com/download) — для сборки версий 2021–2026;
- [.NET SDK 10.0](https://dotnet.microsoft.com/download) — для сборки под Revit 2027 (SDK 10 также собирает все остальные версии).

## Сборка

```powershell
dotnet build build\RevMate.sln -c Debug.R21
dotnet build build\RevMate.sln -c Debug.R25
dotnet build build\RevMate.sln -c Debug.R26
dotnet build build\RevMate.sln -c Debug.R27
```

Конфигурации: `Debug.R21` … `Debug.R27` и `Release.R21` … `Release.R27`.
Конфигурации `Debug` и `Release` без суффикса собирают версию для Revit 2025.

Результат: `bin\<Конфигурация>\<Год>\RevMate.dll` и манифест `RevMate.addin` рядом с DLL.

## Установка

```powershell
build-and-deploy.bat
```

Скрипт собирает все версии, копирует DLL в `%APPDATA%\RevMate\<Год>\` и регистрирует плагин в `%APPDATA%\Autodesk\Revit\Addins\<Год>\`. Версии Revit, которых нет на машине, пропускаются. Для сборки под Revit 2027 должен быть установлен .NET SDK 10.

После запуска Revit на ленте появится вкладка **RevMate**: группа **Настройки** слева, группа **Трубы** с кнопкой **Сортаменты** и группа **Общее** с тестовой кнопкой **Привет**.

Лог: `%APPDATA%\RevMate\Logs\RevMate.log`.

## Структура

```
RevMate/
├─ src/
│  ├─ RevMate.Core/              # логика без Revit API, тесты
│  └─ RevMate.Revit/
│     ├─ App.cs                  # точка входа
│     ├─ Ribbon/                 # построение ленты по метаданным модулей
│     ├─ Modules/                # контракт, реестр и сами модули
│     ├─ UI/                     # общая тема, стили и контролы
│     └─ Infrastructure/         # логирование и общие сервисы
├─ addins/2021…2027/             # манифесты .addin
├─ build/RevMate.sln
├─ docs/
│  ├─ architecture.md            # правила универсальных модулей
│  └─ ui-style.md                # визуальный канон
├─ tools/                        # локальный MCP Revit API (exe не коммитится)
├─ opencode.mcp.example.json     # шаблон локальной конфигурации MCP
├─ Directory.Build.props/targets # мультиверсионная сборка
├─ Version.txt                   # единый источник версии
└─ build-and-deploy.bat
```

## Как добавить модуль

1. Создать issue с ярлыками `feature` и `module`, дождаться `status:ready`.
2. Создать папку `src/RevMate.Revit/Modules/<Имя>/`.
3. Унаследовать класс модуля от `RevitModuleBase`.
4. Добавить одну строку в `ModuleRegistry`.

Планы и задачи ведутся только в GitHub issues. Новый issue по умолчанию получает `status:blocked`; ярлык `status:ready` означает, что задачу можно брать в работу.

```csharp
public sealed class MyModule : RevitModuleBase
{
    public override string Id => "my.module";
    public override string Title => "Мой модуль";
    public override string Icon => "hello";
    public override string Panel => "Общее";
    public override int Order => 10;
    public override string ToolTip => "Что делает модуль.";

    public override Result Run(UIApplication uiApplication)
    {
        // ...
        return Result.Succeeded;
    }
}
```

Кнопка на ленте появится сама. Подробные правила — в [docs/architecture.md](docs/architecture.md).

## UI

Все модули используют единый стиль: бумажный фон `#F3EEE4`, Aqua Splash `#85CED1` для главных кнопок, одинаковые списки, поля и типографика. Группа «Настройки» всегда первая слева; внутри — краткая информация, версия и автообновление.

Правила — в [docs/ui-style.md](docs/ui-style.md).

## Лицензия

[MIT](LICENSE). Исходный код можно использовать, изменять и распространять при сохранении копирайта.
