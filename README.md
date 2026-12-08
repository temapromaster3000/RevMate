# RevMate

[![Revit](https://img.shields.io/badge/Revit-2021%E2%80%932025-0696D7)](https://github.com/temapromaster3000/RevMate)
[![.NET](https://img.shields.io/badge/.NET-net48%20%7C%20net8.0--windows-512BD4)](https://github.com/temapromaster3000/RevMate)
[![Version](https://img.shields.io/badge/version-0.1.0-blue)](https://github.com/temapromaster3000/RevMate)
[![License](https://img.shields.io/github/license/temapromaster3000/RevMate?label=license)](LICENSE)

Универсальный плагин для Autodesk Revit: набор независимых модулей, которые не привязаны к конкретному проекту.

> **Статус:** ранний каркас. Сейчас в плагине только тестовый модуль «Привет» — он проверяет, что сборка, манифест и загрузка в Revit работают. Реальные модули будут добавляться по одному.

## Требования

- Autodesk Revit 2021–2025;
- Windows 10/11 x64;
- [.NET SDK 8.0](https://dotnet.microsoft.com/download) — только для сборки из исходников.

## Сборка

```powershell
dotnet build build\RevMate.sln -c Debug.R21
dotnet build build\RevMate.sln -c Debug.R25
```

Конфигурации: `Debug.R21` … `Debug.R25` и `Release.R21` … `Release.R25`.
Конфигурации `Debug` и `Release` без суффикса собирают версию для Revit 2025.

Результат: `bin\<Конфигурация>\<Год>\RevMate.dll` и манифест `RevMate.addin` рядом с DLL.

## Установка

```powershell
build-and-deploy.bat
```

Скрипт собирает все версии, копирует DLL в `%APPDATA%\RevMate\<Год>\` и регистрирует плагин в `%APPDATA%\Autodesk\Revit\Addins\<Год>\`. Версии Revit, которых нет на машине, пропускаются.

После запуска Revit на ленте появится вкладка **RevMate** с панелью **Общее** и кнопкой **Привет**.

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
│     └─ Infrastructure/         # логирование и общие сервисы
├─ addins/2021…2025/             # манифесты .addin
├─ build/RevMate.sln
├─ docs/architecture.md          # правила универсальных модулей
├─ Directory.Build.props/targets # мультиверсионная сборка
├─ Version.txt                   # единый источник версии
└─ build-and-deploy.bat
```

## Как добавить модуль

1. Создать папку `src/RevMate.Revit/Modules/<Имя>/`.
2. Унаследовать класс модуля от `RevitModuleBase`.
3. Добавить одну строку в `ModuleRegistry`.

```csharp
public sealed class MyModule : RevitModuleBase
{
    public override string Id => "my.module";
    public override string Title => "Мой модуль";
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

## Лицензия

[MIT](LICENSE). Исходный код можно использовать, изменять и распространять при сохранении копирайта.
