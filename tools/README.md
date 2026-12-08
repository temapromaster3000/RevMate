# tools

## `Rvt_Docs_MCP-windows.exe`

Локальный MCP-сервер `revit-api-docs` для поиска по официальной документации
Revit API. Форк <https://github.com/Alexandrisius/Rvt_Docs_MCP>.

- Файл не коммитится (`tools/*.exe` в `.gitignore`).
- На новой машине скопировать `Rvt_Docs_MCP-windows.exe` из
  `assembling-manager/tools/` или собрать из форка.
- Рабочая конфигурация OpenCode: `opencode.json` в корне проекта.
  Шаблон — `opencode.mcp.example.json`:

  ```json
  {
    "mcp": {
      "servers": {
        "revit-api-docs": {
          "type": "local",
          "command": ["tools/Rvt_Docs_MCP-windows.exe"]
        }
      }
    }
  }
  ```

- Инструменты: `search-docs`, `retrieve-doc`, `retrieve-docs`.
- `year` — версия Revit от 2020 до 2027.
- Сервер работает только онлайн, кэша нет.
