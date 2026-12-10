using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Autodesk.Revit.UI;
using RevMate.Mcp.Contracts;
using RevMate.Revit.Infrastructure;
using RevMate.Revit.Services;

namespace RevMate.Revit.Mcp
{
    /// <summary>
    /// Мост «именованный канал → главный поток Revit». Запрос ставится в ожидание,
    /// ExternalEvent выполняет его на главном потоке и заполняет ответ.
    /// </summary>
    internal sealed class McpBridgeEventHandler : IExternalEventHandler
    {
        private readonly McpToolDispatcher _dispatcher;
        private readonly object _sync = new object();
        private readonly object _callSync = new object();
        private PendingCall _pending;
        private ExternalEvent _externalEvent;

        public McpBridgeEventHandler(McpToolDispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        public void Attach(ExternalEvent externalEvent)
        {
            _externalEvent = externalEvent;
        }

        public BridgeResponse Call(BridgeRequest request)
        {
            lock (_callSync)
            {
                return CallCore(request);
            }
        }

        private BridgeResponse CallCore(BridgeRequest request)
        {
            PendingCall pending = new PendingCall(request);

            lock (_sync)
            {
                _pending = pending;
            }

            ExternalEvent externalEvent = _externalEvent;
            if (externalEvent == null)
            {
                return Error(
                    request,
                    McpErrorCodes.BridgeUnavailable,
                    "MCP-мост не запущен.",
                    0);
            }

            try
            {
                externalEvent.Raise();
            }
            catch (Exception ex)
            {
                pending.Abandon();
                return Error(
                    request,
                    McpErrorCodes.BridgeUnavailable,
                    "Не удалось передать вызов в Revit: " + ex.Message,
                    0);
            }

            int timeout = request.TimeoutMs <= 0
                ? McpProtocol.DefaultTimeoutMs
                : Math.Min(request.TimeoutMs, McpProtocol.MaxTimeoutMs);

            if (!pending.Completion.Task.Wait(timeout))
            {
                pending.Abandon();
                McpCallLog.Write(request.Tool, false, McpErrorCodes.Timeout, timeout);
                return Error(
                    request,
                    McpErrorCodes.Timeout,
                    "Revit не ответил за " + timeout + " мс. " +
                    "Возможно, открыто модальное окно — закрой его и повтори.",
                    timeout);
            }

            return pending.Completion.Task.Result;
        }

        public void Execute(UIApplication application)
        {
            PendingCall pending;
            lock (_sync)
            {
                pending = _pending;
                _pending = null;
            }

            if (pending == null || pending.IsAbandoned)
            {
                return;
            }

            BridgeRequest request = pending.Request;
            Stopwatch stopwatch = Stopwatch.StartNew();

            try
            {
                object result = _dispatcher.Dispatch(application, request.Tool, request.ArgsJson);
                string resultJson = McpJson.Serialize(result);
                stopwatch.Stop();

                McpCallLog.Write(request.Tool, true, null, stopwatch.ElapsedMilliseconds);
                pending.TryComplete(Ok(request, resultJson, stopwatch.ElapsedMilliseconds));
            }
            catch (RevitServiceException ex)
            {
                stopwatch.Stop();
                McpCallLog.Write(request.Tool, false, ex.Code, stopwatch.ElapsedMilliseconds);
                pending.TryComplete(Fail(request, ex.Code, ex.Message, stopwatch.ElapsedMilliseconds));
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                Logger.Error("[MCP] Ошибка " + request.Tool + ": " + ex);
                McpCallLog.Write(
                    request.Tool,
                    false,
                    McpErrorCodes.Internal,
                    stopwatch.ElapsedMilliseconds);
                pending.TryComplete(Fail(
                    request,
                    McpErrorCodes.Internal,
                    ex.Message,
                    stopwatch.ElapsedMilliseconds));
            }
        }

        public string GetName()
        {
            return "RevMate MCP bridge";
        }

        public static BridgeResponse Ok(BridgeRequest request, string resultJson, long elapsedMs)
        {
            return new BridgeResponse
            {
                Protocol = McpProtocol.Version,
                RequestId = request?.RequestId,
                Ok = true,
                ResultJson = resultJson,
                ElapsedMs = elapsedMs
            };
        }

        public static BridgeResponse Fail(
            BridgeRequest request,
            string code,
            string message,
            long elapsedMs)
        {
            return new BridgeResponse
            {
                Protocol = McpProtocol.Version,
                RequestId = request?.RequestId,
                Ok = false,
                ErrorCode = code,
                ErrorMessage = message,
                ElapsedMs = elapsedMs
            };
        }

        private static BridgeResponse Error(
            BridgeRequest request,
            string code,
            string message,
            long elapsedMs)
        {
            return Fail(request, code, message, elapsedMs);
        }

        private sealed class PendingCall
        {
            private int _abandoned;

            public PendingCall(BridgeRequest request)
            {
                Request = request;
                Completion = new TaskCompletionSource<BridgeResponse>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
            }

            public BridgeRequest Request { get; }

            public TaskCompletionSource<BridgeResponse> Completion { get; }

            public bool IsAbandoned
            {
                get { return Volatile.Read(ref _abandoned) != 0; }
            }

            public void Abandon()
            {
                Interlocked.Exchange(ref _abandoned, 1);
            }

            public void TryComplete(BridgeResponse response)
            {
                Completion.TrySetResult(response);
            }
        }
    }
}
