using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// Служебные эндпоинты /api/_meta/*: каталог действий, статус узла, журнал (polling и SSE),
    /// статистика, лог и OpenAPI. Методы GET (и POST — для совместимости с ботами).
    /// </summary>
    public sealed class MetaApi
    {
        private const int MaxStreams = 16;

        private readonly ApiConfig      _config;
        private readonly ActionRegistry _registry;
        private readonly ActionRouter   _router;
        private readonly NetTransport   _transport;
        private readonly string         _version;
        private readonly Stopwatch      _uptime = Stopwatch.StartNew();
        private int _streams;

        public MetaApi(ApiConfig config, ActionRegistry registry, ActionRouter router, NetTransport transport, string version)
        {
            _config    = config;
            _registry  = registry;
            _router    = router;
            _transport = transport;
            _version   = version;
        }

        /// <summary>Эндпоинты, доступные по ключу оверлея (только чтение журнала и настроек оверлея).</summary>
        public static bool IsOverlayAllowed(string path, string method) =>
            path == "/api/_meta/events" || path == "/api/_meta/stream"
            || (path == "/api/_meta/overlay" && method == "GET");

        public sealed class Reply
        {
            public int    Status = 200;
            public object Body;
            public bool   Handled = true;   // false — ответ уже записан (SSE)
        }

        public async Task<Reply> Handle(HttpListenerContext ctx, string path)
        {
            var q = ctx.Request.QueryString;
            switch (path)
            {
                case "/api/_meta/actions":
                    return Ok(Actions(q["all"] == "1" || q["all"] == "true"));

                case "/api/_meta/status":
                    return Ok(await MainThread.Run(() => Task.FromResult(Status())));

                case "/api/_meta/events":
                    return Ok(new
                    {
                        events = EventJournal.Since(ParseLong(q["since"]), Clamp(ParseInt(q["limit"], 100), 1, EventJournal.Capacity)),
                    });

                case "/api/_meta/stats":
                    return Ok(Stats.Snapshot(q["period"] ?? "session", Clamp(ParseInt(q["top"], 20), 1, 200)));

                case "/api/_meta/log":
                    return Ok(new { lines = Log.Since(ParseLong(q["since"]), Clamp(ParseInt(q["limit"], 200), 1, Log.Capacity)) });

                case "/api/_meta/openapi":
                    return new Reply { Body = OpenApi.Build(_registry, _version) };

                case "/api/_meta/cooldowns":
                    if (ctx.Request.HttpMethod != "POST") return Ok(Cooldowns.Current(_registry, _router.Limiter));
                    return Ok(Cooldowns.Set(_registry, _router.Limiter, ReadJson(ctx.Request)));

                case "/api/_meta/overlay":
                    if (ctx.Request.HttpMethod != "POST") return Ok(LoadOverlay());
                    {
                        var settings = ReadJson(ctx.Request).ToObject<OverlaySettings>(JsonParser.Serializer) ?? new OverlaySettings();
                        settings.Validate();
                        SettingsStore.Save(OverlaySettings.File, settings);
                        OverlayBus.Publish("overlay-settings", settings);
                        return Ok(settings);
                    }

                case "/api/_meta/overlay/test":
                    OverlayBus.Publish("notify", new
                    {
                        seq = 0, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), kind = "action", action = "test/overlay", title = "Проверка оверлея",
                        impact = new[] { "good", "bad", "chaos" }[DateTime.UtcNow.Second % 3], ok = true, test = true,
                        source = new { user = "Зритель", amount = 100, currency = "RUB", message = "Так выглядит уведомление" },
                    });
                    return Ok(new { sent = true });

                case "/api/_meta/roulettes":
                    if (ctx.Request.HttpMethod != "POST") return Ok(RouletteService.List());
                    return Ok(RouletteService.Save(ReadJson(ctx.Request)));

                case "/api/_meta/stream":
                    await Stream(ctx, ParseLong(q["since"] ?? ctx.Request.Headers["Last-Event-ID"]), q["log"] == "1");
                    return new Reply { Handled = false };
            }
            return null;
        }

        private static OverlaySettings LoadOverlay()
        {
            var settings = SettingsStore.Load<OverlaySettings>(OverlaySettings.File);
            settings.Validate();
            return settings;
        }

        private static Reply Ok(object data) => new Reply { Body = new { ok = true, data } };

        // ───────────────────────────────────────────── каталог действий

        private object Actions(bool includeHidden)
        {
            return new
            {
                actions = _registry.All
                    .Where(d => includeHidden || !d.Hidden)
                    .OrderBy(d => d.Id)
                    .Select(d => new
                    {
                        id = d.Id, category = d.Category, name = d.Name,
                        title = d.Title ?? d.Id, description = d.Description,
                        side = d.Side.ToString().ToLowerInvariant(),
                        impact = d.Impact.ToString().ToLowerInvariant(),
                        roulette = d.RouletteSafe, hidden = d.Hidden,
                        timeoutSeconds = d.TimeoutMs / 1000,
                        cooldownSeconds = _router.Limiter.GetCooldown(d),
                        defaultCooldownSeconds = d.DefaultCooldownSec,
                        cooldownLeft = Math.Round(_router.Limiter.CooldownLeft(d), 1),
                        @params = d.Params.Select(p => new
                        {
                            name = p.Name, type = p.Type, description = p.Description, required = p.Required,
                            @default = p.Default, min = p.Min, max = p.Max, allowed = p.Allowed,
                        }),
                    }).ToList(),
                common = new object[]
                {
                    new { name = "playerName", type = "string", description = "Игрок, на котором выполнить событие. По умолчанию — свой персонаж (на выделенном сервере обязателен)." },
                    new { name = "source", type = "object", description = "Кто вызвал: user, amount, currency, platform, message. Попадает в журнал, статистику и оверлей." },
                },
            };
        }

        // ───────────────────────────────────────────── статус

        private object Status()
        {
            var znet = ZNet.instance;
            bool inGame = znet != null && _transport.IsReady;
            bool isServer = inGame && znet.IsServer();
            bool dedicated = inGame && znet.IsDedicated();
            var player = Player.m_localPlayer;

            string role = !inGame ? "menu" : dedicated ? "dedicated" : isServer ? "host" : "client";

            object peers = null;
            if (isServer)
            {
                peers = znet.GetPeers().Select(p => new
                {
                    name = p.m_playerName, uid = p.m_uid, ready = p.IsReady(),
                    mod = _transport.PeerHasMod(p.m_uid) ? "ok" : _transport.PeerHasIncompatibleMod(p.m_uid) ? "incompatible" : "missing",
                }).ToList();
            }

            return new
            {
                node = new
                {
                    name = "Valheim Streamer API", version = _version, protocol = NetTransport.Protocol, role,
                    process = _config.IsDedicatedProcess ? "dedicated_server" : "game",
                    http = new { bind = _config.BindAddress.Value, port = _config.Port.Value, addresses = LocalAddresses() },
                    uptimeSeconds = (long)_uptime.Elapsed.TotalSeconds,
                },
                game = new
                {
                    inGame,
                    world = inGame ? ZNet.instance.GetWorldName() : null,
                    player = player == null ? null : new
                    {
                        name = player.GetPlayerName(), dead = player.IsDead(),
                        health = Math.Round(player.GetHealth(), 1), maxHealth = Math.Round(player.GetMaxHealth(), 1),
                        position = new { x = Math.Round(player.transform.position.x, 1), y = Math.Round(player.transform.position.y, 1), z = Math.Round(player.transform.position.z, 1) },
                    },
                    server = isServer ? null : new
                    {
                        mod = _transport.ServerState.ToString().ToLowerInvariant(),
                        version = _transport.ServerVersion,
                        allowCrossPlayer = _transport.ServerAllowsCrossPlayer,
                        allowTimeChange = _transport.ServerAllowsTimeChange,
                    },
                    peers,
                },
                config = new
                {
                    allowCrossPlayer = _config.AllowCrossPlayer.Value,
                    allowTimeChange = _config.AllowTimeChange.Value,
                    developerMode = _config.DeveloperMode.Value,
                    maxRequestsPerSecond = _config.MaxRequestsPerSecond.Value,
                    maxSpawnCreatures = _config.MaxSpawnCreatures.Value,
                    maxSpawnItems = _config.MaxSpawnItems.Value,
                },
                unavailablePrefabs = PrefabRegistry.Unavailable,
                keys = new { overlay = _config.OverlayKey.Value },
                journal = new { last = EventJournal.Since(0, 1).Select(e => e.Seq).FirstOrDefault() },
            };
        }

        // ───────────────────────────────────────────── SSE

        /// <summary>
        /// Server-Sent Events: «event: action» для записей журнала (и «event: log» при ?log=1).
        /// Сначала досылаются записи после since / Last-Event-ID. Каждые 15 с — комментарий-пинг.
        /// </summary>
        private async Task Stream(HttpListenerContext ctx, long since, bool withLog)
        {
            var response = ctx.Response;
            if (Interlocked.Increment(ref _streams) > MaxStreams)
            {
                Interlocked.Decrement(ref _streams);
                response.StatusCode = 503;
                return;
            }

            var queue = new BlockingCollection<string>(1000);
            Action<JournalEntry> onEntry = e => queue.TryAdd(Frame("action", e.Seq.ToString(), e));
            Action<LogLine> onLog = l => queue.TryAdd(Frame("log", null, l));
            Action<string, object> onBus = (type, payload) => queue.TryAdd(Frame(type, null, payload));
            EventJournal.Subscribe(onEntry);
            OverlayBus.Subscribe(onBus);
            if (withLog) Log.Subscribe(onLog);
            try
            {
                response.StatusCode = 200;
                response.ContentType = "text/event-stream; charset=utf-8";
                response.Headers["Cache-Control"] = "no-cache";
                response.SendChunked = true;
                var output = response.OutputStream;

                await WriteText(output, "retry: 3000\n\n");
                if (since > 0)
                    foreach (var e in EventJournal.Since(since, EventJournal.Capacity))
                        await WriteText(output, Frame("action", e.Seq.ToString(), e));

                while (true)
                {
                    string frame = await Task.Run(() => queue.TryTake(out var f, 15000) ? f : null);
                    await WriteText(output, frame ?? ": ping\n\n");
                }
            }
            catch (Exception)
            {
                // клиент отключился
            }
            finally
            {
                EventJournal.Unsubscribe(onEntry);
                OverlayBus.Unsubscribe(onBus);
                if (withLog) Log.Unsubscribe(onLog);
                Interlocked.Decrement(ref _streams);
            }
        }

        private static string Frame(string evt, string id, object data)
        {
            var sb = new StringBuilder();
            sb.Append("event: ").Append(evt).Append('\n');
            if (id != null) sb.Append("id: ").Append(id).Append('\n');
            sb.Append("data: ").Append(JsonParser.Serialize(data)).Append("\n\n");
            return sb.ToString();
        }

        private static async Task WriteText(System.IO.Stream output, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            await output.WriteAsync(bytes, 0, bytes.Length);
            await output.FlushAsync();
        }

        // ───────────────────────────────────────────── утилиты

        private static List<string> _addresses;

        /// <summary>IPv4-адреса этого ПК в локальной сети (для подключения со второго ПК).</summary>
        private static List<string> LocalAddresses()
        {
            if (_addresses != null) return _addresses;
            var list = new List<string>();
            try
            {
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    foreach (var a in ni.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                            !IPAddress.IsLoopback(a.Address))
                            list.Add(a.Address.ToString());
                }
            }
            catch (Exception ex) { Log.LogWarning($"[Meta] адреса сети: {ex.Message}"); }
            return _addresses = list.Distinct().ToList();
        }

        private static JObject ReadJson(HttpListenerRequest request)
        {
            using (var reader = new System.IO.StreamReader(request.InputStream, Encoding.UTF8))
            {
                var text = reader.ReadToEnd();
                if (text.Length > 64 * 1024) throw new ApiException(ErrorCodes.BadRequest, "Слишком большое тело запроса");
                try { return string.IsNullOrWhiteSpace(text) ? new JObject() : JObject.Parse(text); }
                catch (JsonException ex) { throw new ApiException(ErrorCodes.BadRequest, "Тело запроса — не JSON-объект: " + ex.Message); }
            }
        }

        private static long ParseLong(string s) => long.TryParse(s, out var v) ? v : 0;
        private static int ParseInt(string s, int def) => int.TryParse(s, out var v) ? v : def;
        private static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(max, v));
    }
}
