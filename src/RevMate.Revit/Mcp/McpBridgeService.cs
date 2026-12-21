using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevMate.Core.Common;
using RevMate.Mcp.Contracts;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.Services;

namespace RevMate.Revit.Mcp
{
    /// <summary>
    /// Мост внутри процесса Revit: именованный канал для MCP-сервера, файл обнаружения,
    /// токен сессии и передача вызовов на главный поток через ExternalEvent.
    /// </summary>
    internal sealed class McpBridgeService : IDisposable
    {
        private readonly object _sync = new object();
        private readonly string _revitVersion;
        private readonly string _revitBuild;
        private readonly string _userName;
        private readonly McpSettings _settings;
        private readonly McpToolDispatcher _dispatcher;

        private bool _running;
        private int _pid;
        private string _pipeName;
        private string _token;
        private long _startedUtcMs;
        private string _documentTitle;
        private string _documentPath;
        private bool _documentReadOnly;
        private bool _documentWorkshared;
        private bool _documentModified;
        private bool _documentIsFamily;
        private long _activeViewId;
        private string _activeViewName;
        private string _activeViewType;
        private int _activeViewScale;
        private string _lengthUnit;
        private string _lastError;

        private CancellationTokenSource _cts;
        private McpBridgeEventHandler _handler;
        private ExternalEvent _externalEvent;

        public McpBridgeService(string revitVersion, string revitBuild, McpSettings settings)
        {
            _revitVersion = revitVersion;
            _revitBuild = revitBuild;
            _settings = settings ?? new McpSettings();
            _userName = Environment.UserName;
            _dispatcher = new McpToolDispatcher(this);
        }

        public bool IsRunning
        {
            get
            {
                lock (_sync)
                {
                    return _running;
                }
            }
        }

        public bool Enabled
        {
            get
            {
                lock (_sync)
                {
                    return _settings.Enabled;
                }
            }
        }

        public bool WriteEnabled
        {
            get
            {
                lock (_sync)
                {
                    return _settings.WriteEnabled;
                }
            }
        }

        public string PipeName
        {
            get
            {
                lock (_sync)
                {
                    return _pipeName;
                }
            }
        }

        public long StartedUtcMs
        {
            get
            {
                lock (_sync)
                {
                    return _startedUtcMs;
                }
            }
        }

        public string LastError
        {
            get
            {
                lock (_sync)
                {
                    return _lastError;
                }
            }
        }

        public void StartIfEnabled()
        {
            if (!Enabled)
            {
                return;
            }

            try
            {
                Start();
            }
            catch (Exception ex)
            {
                Logger.Error("[MCP] Не удалось запустить мост: " + ex);
            }
        }

        /// <summary>
        /// Создаёт ExternalEvent на главном потоке при старте плагина. Дальше включение
        /// и выключение моста только открывает и закрывает канал, не трогая Revit API.
        /// </summary>
        public void Initialize()
        {
            lock (_sync)
            {
                if (_externalEvent != null)
                {
                    return;
                }

                _handler = new McpBridgeEventHandler(_dispatcher);
                _externalEvent = ExternalEvent.Create(_handler);
                _handler.Attach(_externalEvent);
            }
        }

        public void UpdateSettings(bool enabled, bool writeEnabled)
        {
            bool shouldStop;
            bool shouldStart;

            lock (_sync)
            {
                _settings.Enabled = enabled;
                _settings.WriteEnabled = writeEnabled;
                shouldStop = !enabled && _running;
                shouldStart = enabled && !_running;

                if (_running)
                {
                    WriteDiscoveryFileLocked();
                }
            }

            _settings.Save();

            if (shouldStop)
            {
                Stop();
            }

            if (shouldStart)
            {
                try
                {
                    Start();
                }
                catch (Exception ex)
                {
                    Logger.Error("[MCP] Не удалось запустить мост: " + ex);
                }
            }
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_running)
                {
                    return;
                }

                try
                {
                    if (_externalEvent == null)
                    {
                        throw new InvalidOperationException(
                            "MCP-мост не инициализирован: нет ExternalEvent.");
                    }

                    _pid = Process.GetCurrentProcess().Id;
                    _pipeName = McpProtocol.PipePrefix + _pid + "." + Guid.NewGuid().ToString("N");
                    _token = CreateToken();
                    _startedUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    _lastError = null;
                    _running = true;

                    WriteDiscoveryFileLocked();

                    _cts = new CancellationTokenSource();
                    CancellationToken token = _cts.Token;
                    Task.Run(() => AcceptLoopAsync(token));

                    Logger.Info(
                        "[MCP] Мост запущен. Канал " + _pipeName +
                        ", Revit " + _revitVersion + ", запись " +
                        (_settings.WriteEnabled ? "включена" : "выключена") + ".");
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    _running = false;
                    SafeCleanupLocked();
                    DeleteDiscoveryFile();
                    throw;
                }
            }
        }

        public void Stop()
        {
            CancellationTokenSource cts;

            lock (_sync)
            {
                if (!_running && _cts == null)
                {
                    return;
                }

                _running = false;
                cts = _cts;
                _cts = null;
            }

            try
            {
                cts?.Cancel();
            }
            catch (Exception)
            {
                // Канал уже закрыт.
            }

            cts?.Dispose();
            DeleteDiscoveryFile();
            Logger.Info("[MCP] Мост остановлен.");
        }

        public void Dispose()
        {
            Stop();

            ExternalEvent externalEvent;
            lock (_sync)
            {
                externalEvent = _externalEvent;
                _externalEvent = null;
                _handler = null;
            }

            try
            {
                externalEvent?.Dispose();
            }
            catch (Exception)
            {
                // Revit уже выгружается.
            }
        }

        public void ClearPreviews()
        {
            _dispatcher.ClearPreviews();
        }

        public void RefreshDocumentInfo(Document document)
        {
            try
            {
                lock (_sync)
                {
                    _documentTitle = document?.Title;
                    _documentPath = document?.PathName;
                    _documentReadOnly = document?.IsReadOnly ?? false;
                    _documentWorkshared = document?.IsWorkshared ?? false;
                    _documentModified = document?.IsModified ?? false;
                    _documentIsFamily = document?.IsFamilyDocument ?? false;
                    _lengthUnit = document == null
                        ? null
                        : DocumentService.GetLengthUnitLabel(document);

                    View activeView = document?.ActiveView;
                    ViewInfo viewInfo = document == null || activeView == null
                        ? null
                        : ViewService.Describe(document, activeView);

                    _activeViewId = viewInfo?.Id ?? 0;
                    _activeViewName = viewInfo?.Name;
                    _activeViewType = viewInfo?.ViewType;
                    _activeViewScale = viewInfo?.Scale ?? 0;

                    if (_running)
                    {
                        WriteDiscoveryFileLocked();
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("[MCP] Не удалось обновить сведения о документе: " + ex.Message);
            }
        }

        /// <summary>
        /// Снимок состояния без обращения к Revit API: отвечает на bridge_status с
        /// фонового потока канала. Нужен selftest, когда главный поток занят модальным окном.
        /// </summary>
        public McpStatusResult GetCachedStatus()
        {
            lock (_sync)
            {
                return new McpStatusResult
                {
                    Connected = true,
                    Protocol = McpProtocol.Version,
                    PluginVersion = PluginConstants.Version,
                    RevitVersion = _revitVersion,
                    RevitBuild = _revitBuild,
                    UserName = _userName,
                    PipeName = _pipeName,
                    StartedUtcMs = _startedUtcMs,
                    WriteEnabled = _settings.WriteEnabled,
                    LengthUnit = _lengthUnit,
                    Document = _documentPath == null && _documentTitle == null
                        ? null
                        : new DocumentInfo
                        {
                            Title = _documentTitle,
                            PathName = _documentPath,
                            IsReadOnly = _documentReadOnly,
                            IsWorkshared = _documentWorkshared,
                            IsModified = _documentModified,
                            IsFamilyDocument = _documentIsFamily
                        },
                    ActiveView = _activeViewName == null
                        ? null
                        : new ViewInfo
                        {
                            Id = _activeViewId,
                            Name = _activeViewName,
                            ViewType = _activeViewType,
                            Scale = _activeViewScale
                        }
                };
            }
        }

        private NamedPipeServerStream CreatePipe()
        {
#if NET8_0_OR_GREATER || NET10_0_OR_GREATER
            return new NamedPipeServerStream(
                _pipeName,
                PipeDirection.InOut,
                4,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
#else
            // В .NET Framework нет PipeOptions.CurrentUserOnly: задаём DACL явно.
            System.Security.Principal.SecurityIdentifier currentUser =
                System.Security.Principal.WindowsIdentity.GetCurrent().User;

            if (currentUser == null)
            {
                return new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    4,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);
            }

            System.IO.Pipes.PipeSecurity security = new System.IO.Pipes.PipeSecurity();
            security.SetAccessRuleProtection(true, false);
            security.AddAccessRule(new System.IO.Pipes.PipeAccessRule(
                currentUser,
                System.IO.Pipes.PipeAccessRights.FullControl,
                System.Security.AccessControl.AccessControlType.Allow));

            return new NamedPipeServerStream(
                _pipeName,
                PipeDirection.InOut,
                4,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                4096,
                4096,
                security);
#endif
        }

        private async Task AcceptLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                NamedPipeServerStream pipe = null;

                try
                {
                    pipe = CreatePipe();
                    await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                    _ = HandleConnectionSafeAsync(pipe, token);
                }
                catch (OperationCanceledException)
                {
                    pipe?.Dispose();
                    break;
                }
                catch (ObjectDisposedException)
                {
                    pipe?.Dispose();
                    break;
                }
                catch (Exception ex)
                {
                    pipe?.Dispose();
                    SetLastError(ex.Message);
                    Logger.Warn("[MCP] Ошибка канала: " + ex.Message);

                    try
                    {
                        await Task.Delay(200, token).ConfigureAwait(false);
                    }
                    catch (Exception)
                    {
                        break;
                    }
                }
            }
        }

        private async Task HandleConnectionSafeAsync(
            NamedPipeServerStream pipe,
            CancellationToken token)
        {
            using (pipe)
            {
                try
                {
                    await HandleConnectionAsync(pipe, token).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Logger.Warn("[MCP] Ошибка обработки запроса: " + ex.Message);
                }
            }
        }

        private async Task HandleConnectionAsync(NamedPipeServerStream pipe, CancellationToken token)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();

            using (StreamReader reader = new StreamReader(
                pipe,
                new UTF8Encoding(false),
                false,
                4096,
                true))
            using (StreamWriter writer = new StreamWriter(
                pipe,
                new UTF8Encoding(false),
                4096,
                true)
            {
                AutoFlush = true
            })
            {
                string requestJson;
                try
                {
                    requestJson = await ReadLineWithTimeoutAsync(reader, 10000, token)
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Logger.Warn("[MCP] Запрос не получен: " + ex.Message);
                    return;
                }

                if (string.IsNullOrWhiteSpace(requestJson))
                {
                    return;
                }

                BridgeRequest request;
                try
                {
                    request = McpJson.Deserialize<BridgeRequest>(requestJson);
                }
                catch (Exception ex)
                {
                    await WriteResponseAsync(
                        writer,
                        McpBridgeEventHandler.Fail(
                            null,
                            "BRIDGE_PROTOCOL_ERROR",
                            "Не удалось разобрать запрос моста: " + ex.Message,
                            stopwatch.ElapsedMilliseconds)).ConfigureAwait(false);
                    McpCallLog.Write("?", false, "BRIDGE_PROTOCOL_ERROR", stopwatch.ElapsedMilliseconds);
                    return;
                }

                if (request == null)
                {
                    return;
                }

                if (request.Protocol != McpProtocol.Version)
                {
                    await WriteResponseAsync(
                        writer,
                        McpBridgeEventHandler.Fail(
                            request,
                            McpErrorCodes.ProtocolMismatch,
                            "Версия протокола моста " + request.Protocol +
                            " не совпадает с сервером " + McpProtocol.Version +
                            ". Обнови RevMate и MCP-сервер.",
                            stopwatch.ElapsedMilliseconds)).ConfigureAwait(false);
                    McpCallLog.Write(
                        request.Tool ?? "?",
                        false,
                        McpErrorCodes.ProtocolMismatch,
                        stopwatch.ElapsedMilliseconds);
                    return;
                }

                if (!FixedTimeEquals(request.Token, _token))
                {
                    await WriteResponseAsync(
                        writer,
                        McpBridgeEventHandler.Fail(
                            request,
                            McpErrorCodes.Unauthorized,
                            "Неверный токен MCP-моста. Перезапусти MCP-клиент, " +
                            "чтобы он перечитал файл обнаружения.",
                            stopwatch.ElapsedMilliseconds)).ConfigureAwait(false);
                    McpCallLog.Write(
                        request.Tool ?? "?",
                        false,
                        McpErrorCodes.Unauthorized,
                        stopwatch.ElapsedMilliseconds);
                    return;
                }

                if (string.IsNullOrWhiteSpace(request.Tool))
                {
                    await WriteResponseAsync(
                        writer,
                        McpBridgeEventHandler.Fail(
                            request,
                            McpErrorCodes.InvalidArgument,
                            "Не указан инструмент.",
                            stopwatch.ElapsedMilliseconds)).ConfigureAwait(false);
                    return;
                }

                // Служебный вызов для selftest: отвечает на фоновом потоке, не занимая
                // главный поток Revit. Нужен, когда открыто модальное окно настроек.
                if (string.Equals(request.Tool, "bridge_status", StringComparison.Ordinal))
                {
                    BridgeResponse cached = McpBridgeEventHandler.Ok(
                        request,
                        McpJson.Serialize(GetCachedStatus()),
                        stopwatch.ElapsedMilliseconds);
                    await WriteResponseAsync(writer, cached).ConfigureAwait(false);
                    return;
                }

                BridgeResponse response;
                McpBridgeEventHandler handler;
                lock (_sync)
                {
                    handler = _handler;
                }

                if (handler == null)
                {
                    response = McpBridgeEventHandler.Fail(
                        request,
                        McpErrorCodes.BridgeUnavailable,
                        "MCP-мост уже остановлен.",
                        stopwatch.ElapsedMilliseconds);
                }
                else
                {
                    response = handler.Call(request);
                }

                response.ElapsedMs = stopwatch.ElapsedMilliseconds;
                await WriteResponseAsync(writer, response).ConfigureAwait(false);
            }
        }

        private static async Task WriteResponseAsync(StreamWriter writer, BridgeResponse response)
        {
            string json = McpJson.Serialize(response);
            await writer.WriteLineAsync(json).ConfigureAwait(false);
            await writer.FlushAsync().ConfigureAwait(false);
        }

        private static async Task<string> ReadLineWithTimeoutAsync(
            StreamReader reader,
            int timeoutMs,
            CancellationToken token)
        {
            Task<string> readTask = reader.ReadLineAsync();
            Task delayTask = Task.Delay(timeoutMs, token);
            Task completed = await Task.WhenAny(readTask, delayTask).ConfigureAwait(false);

            if (completed != readTask)
            {
                throw new TimeoutException("Запрос моста не получен за " + timeoutMs + " мс.");
            }

            return await readTask.ConfigureAwait(false);
        }

        private void WriteDiscoveryFileLocked()
        {
            BridgeDiscoveryFile file = new BridgeDiscoveryFile
            {
                Protocol = McpProtocol.Version,
                Pid = _pid,
                PipeName = _pipeName,
                Token = _token,
                PluginVersion = PluginConstants.Version,
                RevitVersion = _revitVersion,
                UserName = _userName,
                DocumentTitle = _documentTitle,
                DocumentPath = _documentPath,
                WriteEnabled = _settings.WriteEnabled,
                StartedUtcMs = _startedUtcMs
            };

            string directory = McpProtocol.BridgesDirectory;
            Directory.CreateDirectory(directory);

            string path = McpProtocol.GetBridgeFilePath(_pid);
            string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tempPath, McpJson.Serialize(file), new UTF8Encoding(false));

            try
            {
                if (File.Exists(path))
                {
                    File.Replace(tempPath, path, null);
                }
                else
                {
                    File.Move(tempPath, path);
                }
            }
            catch (Exception)
            {
                // Атомарная замена не удалась — публикуем простым копированием.
                File.Copy(tempPath, path, true);
                File.Delete(tempPath);
            }
        }

        private void DeleteDiscoveryFile()
        {
            try
            {
                string path = McpProtocol.GetBridgeFilePath(_pid);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("[MCP] Не удалось удалить файл обнаружения: " + ex.Message);
            }
        }

        private void SetLastError(string message)
        {
            lock (_sync)
            {
                _lastError = message;
            }
        }

        private void SafeCleanupLocked()
        {
            _cts?.Dispose();
            _cts = null;
            _running = false;
        }

        private static string CreateToken()
        {
            byte[] bytes = new byte[32];
            using (RandomNumberGenerator generator = RandomNumberGenerator.Create())
            {
                generator.GetBytes(bytes);
            }

            return Convert.ToBase64String(bytes)
                .Replace("+", "-")
                .Replace("/", "_")
                .TrimEnd('=');
        }

        private static bool FixedTimeEquals(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
            {
                return false;
            }

            byte[] leftBytes = Encoding.UTF8.GetBytes(left);
            byte[] rightBytes = Encoding.UTF8.GetBytes(right);

            if (leftBytes.Length != rightBytes.Length)
            {
                return false;
            }

            int difference = 0;
            for (int i = 0; i < leftBytes.Length; i++)
            {
                difference |= leftBytes[i] ^ rightBytes[i];
            }

            return difference == 0;
        }
    }
}
