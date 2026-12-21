# RevMate

[![Revit](https://img.shields.io/badge/Revit-2021%E2%80%932027-0696D7)](https://github.com/temapromaster3000/RevMate)
[![.NET](https://img.shields.io/badge/.NET-net48%20%7C%20net8.0--windows%20%7C%20net10.0--windows-512BD4)](https://github.com/temapromaster3000/RevMate)
[![Version](https://img.shields.io/badge/version-0.1.0-blue)](https://github.com/temapromaster3000/RevMate)
[![License](https://img.shields.io/github/license/temapromaster3000/RevMate?label=license)](LICENSE)

Универсальный плагин для Autodesk Revit: набор независимых модулей, которые не привязаны к конкретному проекту.

> **Статус:** каркас и рабочие модули. «Сортаменты труб» показывает каталоги PipeSegment, позволяет править диаметры и толщину стенки, добавлять и удалять размеры с заменой сегмента и переносом труб. «Схемы систем» строит 3D-схемы инженерных систем: список систем, автоматический параметр проекта, фильтры и виды, включая одну общую схему для нескольких систем. «Настройки» — версия, ссылки и переход к релизам. Тестовый «Привет» остаётся для проверки загрузки. MCP-мост позволяет управлять открытой моделью из чата: чтение, навигация и запись через preview/apply (параметры, листы, виды, спецификации).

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

Скрипт собирает все версии, копирует DLL в `%APPDATA%\RevMate\<Год>\`, регистрирует плагин в `%APPDATA%\Autodesk\Revit\Addins\<Год>\` и публикует MCP-сервер в `%LOCALAPPDATA%\RevMate\Mcp\` (self-contained, отдельный .NET runtime не нужен). Версии Revit, которых нет на машине, пропускаются. Для сборки под Revit 2027 должен быть установлен .NET SDK 10.

После запуска Revit на ленте появится вкладка **RevMate**: группа **Настройки** слева, группа **Трубы** с кнопкой **Сортаменты**, группа **Инженерия** с кнопкой **Схемы систем** и группа **Общее** с тестовой кнопкой **Привет**.

Лог: `%APPDATA%\RevMate\Logs\RevMate.log`.

## MCP-мост (чат)

Мост даёт MCP-клиенту (opencode, Claude, Cursor, Cline и другим stdio-клиентам) доступ к открытой модели Revit. Инструменты не появляются на ленте: это платформенный сервис, который включается в «Настройках».

1. Откройте **RevMate → Настройки → MCP-мост** и включите **Включить мост**.
2. Нажмите **Скопировать промпт** и вставьте его в чат MCP-клиента. Клиент сам добавит сервер своим штатным способом: для opencode — `opencode mcp add` и `opencode reload`, для остальных — своя команда `mcp add` или файл конфига.
3. Если клиент без агента (обычный чат Claude Desktop), промпт покажет готовый фрагмент `mcpServers` — его нужно вставить в настройки MCP вручную. После добавления перезапустите клиент, если он этого требует; инструменты появятся с префиксом `revmate_`.
4. Кнопка **Проверить подключение** запускает `RevMate.McpServer.exe --selftest` и проверяет связку без клиента.

Доступные инструменты (чтение и навигация):

| Инструмент | Что возвращает |
|---|---|
| `status` | Revit, документ, активный вид, единицы длины, флаг записи |
| `list_instances` | Запущенные Revit с мостом; используйте `instancePid`, если их несколько |
| `get_active_view` | Активный вид: id, имя, тип, масштаб |
| `get_selection` | Текущее выделение: элементы с категорией, типом, семейством, уровнем |
| `list_levels` | Уровни с отметками в единицах проекта |
| `list_views` | Виды с фильтрами по имени и типу |
| `list_sheets` | Листы: номер, имя, признак placeholder |
| `list_schedules` | Спецификации: имя, категория |
| `get_element` | Один элемент по id, включая `categoryId` |
| `get_parameters` | Параметры элемента с отображаемыми значениями |
| `select_elements` | Выделяет элементы по id в активном виде |
| `zoom_to_elements` | Приближает активный графический вид к элементам |
| `highlight_elements` | Выделяет и приближает (визуальная подсветка, модель не меняется) |
| `activate_view` | Переключает активный вид или лист |

Запись (preview/apply):

| Инструмент | Что делает |
|---|---|
| `preview_set_parameters` / `apply_set_parameters` | Значения параметров элемента: текст, целое, число в единицах проекта, id элемента |
| `preview_create_sheet` / `apply_create_sheet` | Лист: номер, имя, необязательный штамп |
| `preview_place_view` / `apply_place_view` | Вид на листе в точке (координаты в единицах проекта) |
| `preview_create_view` / `apply_create_view` | План этажа по уровню с уникальным именем |
| `preview_create_schedule` / `apply_create_schedule` | Пустая спецификация по категории (`categoryId` из `get_element`) |

Запись работает только при включённом **Разрешить запись**; иначе `WRITE_DISABLED`, для документа только для чтения — `READ_ONLY_DOCUMENT`, для занятого в файл-хранилище элемента — `WORKSHARING_BUSY`. `preview_*` строит план и возвращает `previewId` (живёт 10 минут, одноразовый); `apply_*` применяет ровно этот план одной транзакцией — один Ctrl+Z. Повторный `apply`, чужой или устаревший `previewId` — `PREVIEW_EXPIRED`: нужно вызвать `preview_*` заново.

`zoom_to_elements` и `highlight_elements` работают только в графическом виде (план, разрез, 3D, узел); на листе или спецификации они вернут `INVALID_VIEW` — сначала вызовите `activate_view`. Если у элементов нет габарита в активном виде, вернётся `ELEMENT_NOT_VISIBLE`.

Пути и диагностика:

- сервер: `%LOCALAPPDATA%\RevMate\Mcp\RevMate.McpServer.exe` — один и тот же для Revit 2021–2027;
- обнаружение запущенных мостов: `%LOCALAPPDATA%\RevMate\Mcp\bridges\bridge-<pid>.json`;
- настройки: `%APPDATA%\RevMate\mcp-settings.json`;
- журнал вызовов: `%APPDATA%\RevMate\Logs\mcp.log`.

Если Revit не запущен или мост выключен, инструменты возвращают `BRIDGE_NOT_FOUND`. Если Revit занят модальным окном — `TIMEOUT`. При нескольких запущенных Revit вызовите `list_instances` и передайте `instancePid`.

## Структура

```
RevMate/
├─ src/
│  ├─ RevMate.Core/              # логика без Revit API, тесты
│  ├─ RevMate.Mcp.Contracts/      # общие модели моста (netstandard2.0)
│  ├─ RevMate.McpServer/          # stdio-MCP-сервер (net8, отдельный exe)
│  └─ RevMate.Revit/
│     ├─ App.cs                  # точка входа
│     ├─ Ribbon/                 # построение ленты по метаданным модулей
│     ├─ Modules/                # контракт, реестр и сами модули
│     ├─ Services/               # общие сервисы документа, видов, листов, элементов
│     ├─ Mcp/                    # мост внутри Revit: канал, discovery, инструменты
│     ├─ UI/                     # общая тема, стили и контролы
│     └─ Infrastructure/         # логирование, платформенные сервисы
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

1. Создать issue с ярлыками `feature`, `module` и `status:ready` (если зависимостей и блокеров нет).
2. Создать папку `src/RevMate.Revit/Modules/<Имя>/`.
3. Унаследовать класс модуля от `RevitModuleBase`.
4. Добавить одну строку в `ModuleRegistry`.

Планы и задачи ведутся только в GitHub issues. Если зависимостей и блокеров нет, issue сразу получает `status:ready`; иначе — `status:blocked`.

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
