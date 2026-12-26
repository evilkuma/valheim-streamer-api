using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// HTTP API. Принимает запросы в фоновом потоке, проверяет ключ и разбирает тело,
    /// а само действие выполняет на главном потоке через <see cref="MainThread"/>.
    /// </summary>
    public sealed class ApiHttpServer : IDisposable
    {
        private const int MaxBodyBytes = 64 * 1024;
        private const int MainThreadGuardMs = 5000;

        private readonly ApiConfig      _config;
        private readonly ActionRegistry _registry;
        private readonly ActionRouter   _router;
        private readonly string         _version;
        private readonly MetaApi        _meta;

        private HttpListener _listener;
        private Thread _thread;
        private volatile bool _running;
        private int _requestCounter;

        public bool IsRunning => _running;

        public ApiHttpServer(ApiConfig config, ActionRegistry registry, ActionRouter router, MetaApi meta, string version)
        {
            _meta     = meta;
            _config   = config;
            _registry = registry;
            _router   = router;
            _version  = version;
        }

        public void Start()
        {
            if (!HttpListener.IsSupported)
            {
                Log.LogError("HttpListener не поддерживается — HTTP API не запущен");
                return;
            }

            int port = _config.Port.Value;
            string bind = (_config.BindAddress.Value ?? "").Trim();
            bool loopback = bind == "127.0.0.1" || bind.Equals("localhost", StringComparison.OrdinalIgnoreCase);
            string host = bind == "" || bind == "0.0.0.0" || bind == "*" ? "*"
                        : loopback ? "127.0.0.1"
                        : bind;

            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add($"http://{host}:{port}/");
                // Mono привязывает "localhost" к ::1, а "127.0.0.1" — к IPv4: для локального режима нужны оба.
                if (loopback) _listener.Prefixes.Add($"http://localhost:{port}/");
                _listener.Start();
            }
            catch (Exception ex)
            {
                Log.LogError($"Не удалось запустить HTTP API на {host}:{port}: {ex.Message}. " +
                             "Возможно, порт занят — измените Http.Port в конфиге.");
                _listener = null;
                return;
            }

            _running = true;
            _thread = new Thread(AcceptLoop) { IsBackground = true, Name = "StreamerApi.Http" };
            _thread.Start();
            Log.LogInfo($"HTTP API запущен: http://{(host == "*" ? "0.0.0.0" : host)}:{port}/ " +
                        "(ключ — Security.ApiKey в конфиге)");
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                HttpListenerContext context;
                try
                {
                    context = _listener.GetContext();
                }
                catch (Exception ex)
                {
                    if (!_running) break;
                    if (_listener == null || !_listener.IsListening)
                    {
                        Log.LogError($"HTTP API остановлен: {ex.Message}");
                        _running = false;
                        break;
                    }
                    Log.LogWarning($"HTTP: ошибка приёма соединения: {ex.Message}");
                    Thread.Sleep(100);
                    continue;
                }

                Task.Run(() => Process(context));
            }
        }

        private async Task Process(HttpListenerContext context)
        {
            var request  = context.Request;
            var response = context.Response;
            var sw = Stopwatch.StartNew();
            string requestId = NextRequestId();
            string path = request.Url.AbsolutePath.TrimEnd('/').ToLowerInvariant();
            int status = 500;
            bool quiet = false;

            try
            {
                if (request.HttpMethod == "OPTIONS")
                {
                    status = 204;
                    response.StatusCode = status;
                    return;
                }

                if (path == "/api/_meta/ping")
                {
                    status = await Write(response, 200, new
                    {
                        ok = true, id = requestId,
                        data = new { name = "Valheim Streamer API", version = _version, protocol = NetTransport.Protocol },
                    });
                    return;
                }

                if (!path.StartsWith("/api/"))
                {
                    if (WebAssets.TryServe(path, response, out status)) return;
                    status = await WriteResult(response, requestId,
                        ActionResult.Error(ErrorCodes.UnknownAction, $"Неизвестный адрес {path}"));
                    return;
                }

                var access = Access(request);
                bool isMeta = path.StartsWith("/api/_meta/");
                if (access == KeyAccess.None || (access == KeyAccess.Overlay && !MetaApi.IsOverlayAllowed(path, request.HttpMethod)))
                {
                    status = await WriteResult(response, requestId,
                        ActionResult.Error(ErrorCodes.Unauthorized, "Неверный или отсутствующий ключ (заголовок X-Api-Key)"));
                    return;
                }

                if (isMeta)
                {
                    quiet = request.HttpMethod == "GET";
                    var reply = await _meta.Handle(context, path);
                    if (reply == null)
                        status = await WriteResult(response, requestId,
                            ActionResult.Error(ErrorCodes.UnknownAction, $"Неизвестный адрес {path}"));
                    else if (reply.Handled)
                        status = await Write(response, reply.Status, reply.Body);
                    else
                        status = 200;
                    return;
                }

                if (request.HttpMethod != "POST")
                {
                    status = await Write(response, 405, ActionResult
                        .Error(ErrorCodes.BadRequest, "Действия вызываются методом POST").ToBody(requestId));
                    return;
                }

                string bodyText = ReadBody(request);
                string actionId = path.Substring("/api/".Length);

                var roulette = System.Text.RegularExpressions.Regex.Match(actionId, "^roulette/([A-Za-z0-9_-]+)/(spin|preview)$");
                bool isAction = _registry.TryGet(actionId, out var def);
                if (isAction || roulette.Success)
                {
                    JObject body;
                    try
                    {
                        body = string.IsNullOrWhiteSpace(bodyText) ? new JObject() : JObject.Parse(bodyText);
                    }
                    catch (JsonException ex)
                    {
                        status = await WriteResult(response, requestId,
                            ActionResult.Error(ErrorCodes.BadRequest, "Тело запроса — не JSON-объект: " + ex.Message));
                        return;
                    }

                    if (!isAction)
                    {
                        var spin = RouletteService.Spin(roulette.Groups[1].Value, body, requestId,
                            execute: roulette.Groups[2].Value == "spin");
                        status = await WriteResult(response, requestId, await WithGuard(spin, 120_000));
                        return;
                    }

                    var task = MainThread.Run(() => _router.ExecuteHttp(def, body, requestId));
                    var result = await WithGuard(task, def.TimeoutMs + MainThreadGuardMs);
                    status = await WriteResult(response, requestId, result);
                    return;
                }

                status = await WriteResult(response, requestId,
                    ActionResult.Error(ErrorCodes.UnknownAction, $"Действие '{actionId}' не найдено"));
            }
            catch (Exception ex)
            {
                try
                {
                    status = await WriteResult(response, requestId, ActionRouter.FromException(ex, path));
                }
                catch { /* соединение уже закрыто */ }
            }
            finally
            {
                try { response.Close(); } catch { /* клиент отключился */ }
                if (path != "/api/_meta/ping" && !quiet && path.StartsWith("/api/"))
                    Log.LogInfo($"HTTP {request.HttpMethod} {path} → {status} [{requestId}] {sw.ElapsedMilliseconds} мс");
            }
        }

        private static async Task<ActionResult> WithGuard(Task<ActionResult> task, int timeoutMs)
        {
            var finished = await Task.WhenAny(task, Task.Delay(timeoutMs));
            if (finished != task)
                return ActionResult.Error(ErrorCodes.Timeout, "Действие не завершилось вовремя");
            try { return await task; }
            catch (Exception ex) { return ActionRouter.FromException(ex, "http"); }
        }

        private enum KeyAccess { None, Overlay, Full }

        private KeyAccess Access(HttpListenerRequest request)
        {
            string key = request.Headers["X-Api-Key"];
            if (string.IsNullOrEmpty(key)) key = request.QueryString["key"];
            if (string.IsNullOrEmpty(key)) return KeyAccess.None;
            if (SecureEquals(key, _config.ApiKey.Value)) return KeyAccess.Full;
            if (SecureEquals(key, _config.OverlayKey.Value)) return KeyAccess.Overlay;
            return KeyAccess.None;
        }

        private static bool SecureEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            byte[] x = Encoding.UTF8.GetBytes(a), y = Encoding.UTF8.GetBytes(b);
            int diff = x.Length ^ y.Length;
            for (int i = 0; i < Math.Min(x.Length, y.Length); i++) diff |= x[i] ^ y[i];
            return diff == 0;
        }

        private static string ReadBody(HttpListenerRequest request)
        {
            if (!request.HasEntityBody) return "";
            if (request.ContentLength64 > MaxBodyBytes)
                throw new ApiException(ErrorCodes.BadRequest, "Слишком большое тело запроса");

            using (var reader = new StreamReader(request.InputStream, request.ContentEncoding ?? Encoding.UTF8))
            {
                var buffer = new char[MaxBodyBytes + 1];
                int read = reader.ReadBlock(buffer, 0, buffer.Length);
                if (read > MaxBodyBytes)
                    throw new ApiException(ErrorCodes.BadRequest, "Слишком большое тело запроса");
                return new string(buffer, 0, read);
            }
        }

        private static Task<int> WriteResult(HttpListenerResponse response, string requestId, ActionResult result) =>
            Write(response, result.HttpStatus, result.ToBody(requestId));

        private static async Task<int> Write(HttpListenerResponse response, int status, object body)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonParser.Serialize(body));
            response.StatusCode = status;
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength64 = bytes.Length;
            await response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
            return status;
        }

        private string NextRequestId()
        {
            int n = Interlocked.Increment(ref _requestCounter);
            return $"{n:x}-{RandomHex(2)}";
        }

        private static string RandomHex(int bytes)
        {
            var b = new byte[bytes];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        public void Dispose()
        {
            _running = false;
            try { _listener?.Stop(); _listener?.Close(); } catch { /* уже остановлен */ }
            _thread?.Join(500);
        }
    }
}
