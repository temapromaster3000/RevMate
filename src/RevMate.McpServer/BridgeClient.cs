using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using RevMate.Mcp.Contracts;

namespace RevMate.McpServer;

/// <summary>
/// Клиент именованного канала: один вызов — одно соединение.
/// </summary>
public sealed class BridgeClient
{
    public async Task<JsonElement> CallAsync(
        BridgeDiscoveryFile instance,
        string tool,
        object? args,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        if (instance == null)
        {
            throw new BridgeToolException(McpErrorCodes.BridgeNotFound, "MCP-мост не выбран.");
        }

        int bridgeTimeout = Math.Clamp(
            timeoutMs <= 0 ? McpProtocol.DefaultTimeoutMs : timeoutMs,
            1000,
            McpProtocol.MaxTimeoutMs);
        int clientTimeout = bridgeTimeout + 5000;

        using CancellationTokenSource timeoutSource =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(clientTimeout);

        try
        {
            using NamedPipeClientStream pipe = new(
                ".",
                instance.PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);

            await pipe.ConnectAsync(Math.Min(5000, bridgeTimeout), timeoutSource.Token);

            using StreamReader reader = new(
                pipe,
                new UTF8Encoding(false),
                false,
                4096,
                true);

            using StreamWriter writer = new(
                pipe,
                new UTF8Encoding(false),
                4096,
                true)
            {
                AutoFlush = true
            };

            BridgeRequest request = new()
            {
                Protocol = McpProtocol.Version,
                Token = instance.Token,
                RequestId = Guid.NewGuid().ToString("N"),
                Tool = tool,
                ArgsJson = args == null ? null : JsonSerializer.Serialize(args, BridgeJson.Bridge),
                TimeoutMs = bridgeTimeout
            };

            string requestJson = JsonSerializer.Serialize(request, BridgeJson.Bridge);
            await writer.WriteLineAsync(requestJson);
            await writer.FlushAsync();

            string? responseJson = await reader.ReadLineAsync(timeoutSource.Token);
            if (string.IsNullOrWhiteSpace(responseJson))
            {
                throw new BridgeToolException(
                    McpErrorCodes.BridgeUnavailable,
                    "MCP-мост Revit закрыл соединение без ответа. " +
                    "Проверь, что Revit не закрывается и мост включён в настройках.");
            }

            BridgeResponse? response;
            try
            {
                response = JsonSerializer.Deserialize<BridgeResponse>(responseJson, BridgeJson.Bridge);
            }
            catch (JsonException ex)
            {
                throw new BridgeToolException(
                    "BRIDGE_PROTOCOL_ERROR",
                    "Некорректный ответ MCP-моста: " + ex.Message);
            }

            if (response == null)
            {
                throw new BridgeToolException(
                    "BRIDGE_PROTOCOL_ERROR",
                    "Пустой ответ MCP-моста.");
            }

            if (!response.Ok)
            {
                throw new BridgeToolException(
                    string.IsNullOrWhiteSpace(response.ErrorCode)
                        ? McpErrorCodes.Internal
                        : response.ErrorCode,
                    string.IsNullOrWhiteSpace(response.ErrorMessage)
                        ? "Revit вернул ошибку без описания."
                        : response.ErrorMessage);
            }

            if (string.IsNullOrWhiteSpace(response.ResultJson))
            {
                return default;
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(response.ResultJson);
                return document.RootElement.Clone();
            }
            catch (JsonException ex)
            {
                throw new BridgeToolException(
                    "BRIDGE_PROTOCOL_ERROR",
                    "Некорректный JSON результата: " + ex.Message);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BridgeToolException(
                McpErrorCodes.Timeout,
                "Revit не ответил за " + bridgeTimeout + " мс. " +
                "Возможно, открыто модальное окно — закрой его и повтори.");
        }
        catch (TimeoutException ex)
        {
            throw new BridgeToolException(
                McpErrorCodes.BridgeUnavailable,
                "Не удалось подключиться к MCP-мосту Revit: " + ex.Message);
        }
        catch (IOException ex)
        {
            throw new BridgeToolException(
                McpErrorCodes.BridgeUnavailable,
                "Связь с MCP-мостом Revit потеряна: " + ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new BridgeToolException(
                McpErrorCodes.BridgeUnavailable,
                "Нет доступа к каналу MCP-моста Revit: " + ex.Message);
        }
    }
}
