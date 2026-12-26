using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// Решает, где выполнить действие, и выполняет его: локально, на сервере или у другого игрока.
    /// Все методы вызываются только с главного потока.
    /// </summary>
    public sealed class ActionRouter
    {
        /// <summary>Запас к таймауту при пересылке через сервер, чтобы ошибка сервера успела прийти раньше.</summary>
        private const int RelayMarginMs = 2000;

        private readonly ApiConfig      _config;
        private readonly ActionRegistry _registry;
        private readonly NetTransport   _transport;
        private readonly RateLimiter    _limiter;

        public RateLimiter Limiter => _limiter;

        public ActionRouter(ApiConfig config, ActionRegistry registry, NetTransport transport, RateLimiter limiter)
        {
            _config    = config;
            _registry  = registry;
            _transport = transport;
            _limiter   = limiter;
            transport.Attach(this);
        }

        /// <summary>Id HTTP-запросов, которые этот узел выполняет прямо сейчас.</summary>
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _ownRequests =
            new System.Collections.Concurrent.ConcurrentDictionary<string, byte>();

        // ================================================================== вход из HTTP

        /// <summary>Выполнить действие по HTTP-запросу (или прокрутке рулетки), принятому этим узлом.</summary>
        public async Task<ActionResult> ExecuteHttp(ActionDefinition def, JObject body, string requestId,
            string origin = "http", string roulette = null)
        {
            body ??= new JObject();
            string targetName = TakeString(body, "playerName");
            SourceInfo source = TakeSource(body);
            var sw = System.Diagnostics.Stopwatch.StartNew();

            var result = _limiter.Check(def);
            if (result == null)
            {
                requestId ??= Guid.NewGuid().ToString("N");
                _ownRequests.TryAdd(requestId, 0);
                try
                {
                    result = await Route(def, body, targetName, source, requestId);
                }
                finally
                {
                    _ownRequests.TryRemove(requestId, out _);
                }
                if (result.Ok) _limiter.MarkUsed(def);
            }

            Journal(def, result, requestId, origin, targetName, source, sw.ElapsedMilliseconds, roulette);
            return result;
        }

        private static void Journal(ActionDefinition def, ActionResult result, string requestId, string origin,
            string targetName, SourceInfo source, long durationMs, string roulette = null)
        {
            // Служебные проверки связи (system/*) не засоряют журнал и статистику
            if (def.Category == "system") return;
            EventJournal.Record(new JournalEntry
            {
                Kind       = "action",
                RequestId  = requestId,
                Action     = def.Id,
                Title      = def.Title ?? def.Id,
                Impact     = def.Impact.ToString().ToLowerInvariant(),
                Origin     = origin,
                Target     = string.IsNullOrEmpty(targetName) ? Player.m_localPlayer?.GetPlayerName() : targetName,
                Source     = source,
                Ok         = result.Ok,
                Error      = result.Ok ? null : result.Code,
                Message    = result.Ok ? null : result.Message,
                DurationMs = durationMs,
                Roulette   = roulette,
            });
        }

        private Task<ActionResult> Route(ActionDefinition def, JObject args, string targetName, SourceInfo source, string requestId)
        {
            var znet = ZNet.instance;
            if (znet == null || !_transport.IsReady)
                return Done(ErrorCodes.NotInGame, "Игра не запущена: войдите в мир");

            bool isServer = znet.IsServer();
            if (IsLocalPlayerName(targetName)) targetName = null;

            if (def.Side == ActionSide.Client)
            {
                if (targetName == null)
                {
                    if (Player.m_localPlayer != null || !isServer)
                        return RunClientLocal(def, args, source, requestId, null);
                    return Done(ErrorCodes.PlayerRequired, "На выделенном сервере нужно указать playerName");
                }

                if (isServer)
                    return RunClientOnTarget(def, args, source, requestId, FindTarget(targetName), targetName);

                return SendToServer(def, args, targetName, source, requestId);
            }

            // ActionSide.Server
            if (isServer)
            {
                TargetInfo target = targetName == null ? LocalTarget() : FindTarget(targetName);
                return RunServerLocal(def, args, source, requestId, target, targetName);
            }

            return SendToServer(def, args, targetName, source, requestId);
        }

        // ================================================================== вход из сети

        /// <summary>Обработать запрос, пришедший от другого узла по RPC (с записью в журнал узла).</summary>
        internal async Task<ActionResult> HandleRemote(long sender, RequestPacket req)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = await HandleRemoteCore(sender, req);
            // Вложенный вызов собственного запроса (серверное действие вызвало клиентское у нас же,
            // например sunny-day → clear-weather): исходный запрос уже попадёт в журнал, второй записи не нужно.
            bool nested = !string.IsNullOrEmpty(req.RequestId) && _ownRequests.ContainsKey(req.RequestId);
            if (!nested && _registry.TryGet(req.Action, out var def))
                Journal(def, result, req.RequestId, "remote", req.Target, ParseSource(req.Source), sw.ElapsedMilliseconds);
            return result;
        }

        private Task<ActionResult> HandleRemoteCore(long sender, RequestPacket req)
        {
            if (!_registry.TryGet(req.Action, out var def))
                return Done(ErrorCodes.UnknownAction, $"Действие '{req.Action}' не найдено на узле (разные версии мода?)");

            JObject args = ParseObject(req.Args);
            SourceInfo source = ParseSource(req.Source);
            var znet = ZNet.instance;

            // Клиент получает от сервера только клиентские действия для своего игрока.
            if (znet == null || !znet.IsServer())
            {
                if (def.Side != ActionSide.Client)
                    return Done(ErrorCodes.BadRequest, $"Серверное действие '{def.Id}' пришло на клиент");
                return RunClientLocal(def, args, source, req.RequestId, null);
            }

            // Сервер: определяем целевого игрока. Пустое имя — сам отправитель.
            var senderPeer = znet.GetPeer(sender);
            string targetName = string.IsNullOrEmpty(req.Target) ? senderPeer?.m_playerName : req.Target;
            bool isCrossPlayer = senderPeer != null && targetName != null &&
                                 !string.Equals(targetName, senderPeer.m_playerName, StringComparison.OrdinalIgnoreCase);

            if (isCrossPlayer && !_config.AllowCrossPlayer.Value)
                return Done(ErrorCodes.Forbidden,
                    "Сервер запрещает события на других игроках (Server.AllowCrossPlayer = false)");

            TargetInfo target = targetName == null ? null : FindTarget(targetName);

            if (def.Side == ActionSide.Server)
                return RunServerLocal(def, args, source, req.RequestId, target, targetName);

            return RunClientOnTarget(def, args, source, req.RequestId, target, targetName);
        }

        /// <summary>Вызов клиентского действия у целевого игрока из серверного действия.</summary>
        internal Task<ActionResult> CallClientFromServer(ActionContext ctx, string actionId, object args)
        {
            if (!_registry.TryGet(actionId, out var def) || def.Side != ActionSide.Client)
                return Done(ErrorCodes.Internal, $"Клиентское действие '{actionId}' не найдено");

            var json = args == null ? new JObject() : JObject.FromObject(args, JsonParser.Serializer);
            return RunClientOnTarget(def, json, ctx.Source, ctx.RequestId, ctx.RequireTarget());
        }

        // ================================================================== выполнение

        private Task<ActionResult> RunClientOnTarget(ActionDefinition def, JObject args, SourceInfo source,
            string requestId, TargetInfo target, string requestedName = null)
        {
            if (target == null)
                return Done(ErrorCodes.PlayerNotFound, $"Игрок '{requestedName}' не найден на сервере");

            if (target.IsLocal)
                return RunClientLocal(def, args, source, requestId, target);

            if (!_transport.PeerHasMod(target.PeerUid))
            {
                return _transport.PeerHasIncompatibleMod(target.PeerUid)
                    ? Done(ErrorCodes.VersionMismatch, $"У игрока '{target.Name}' несовместимая версия мода")
                    : Done(ErrorCodes.TargetModMissing, $"У игрока '{target.Name}' не установлен мод");
            }

            return _transport.Send(target.PeerUid, new RequestPacket
            {
                Action    = def.Id,
                Target    = target.Name,
                Args      = args.ToString(Newtonsoft.Json.Formatting.None),
                Source    = SerializeSource(source),
                RequestId = requestId,
                TimeoutMs = def.TimeoutMs,
            });
        }

        private Task<ActionResult> SendToServer(ActionDefinition def, JObject args, string targetName,
            SourceInfo source, string requestId)
        {
            var server = ZNet.instance.GetServerPeer();
            if (server == null)
                return Done(ErrorCodes.NotInGame, "Нет подключения к серверу");

            switch (_transport.ServerState)
            {
                case NetTransport.ServerModState.Unknown:
                    return Done(ErrorCodes.Unavailable, "Идёт проверка мода на сервере, повторите через несколько секунд");
                case NetTransport.ServerModState.Missing:
                    return Done(ErrorCodes.ServerModMissing,
                        $"Для '{def.Id}' нужен Valheim Streamer API на сервере");
                case NetTransport.ServerModState.Incompatible:
                    return Done(ErrorCodes.VersionMismatch,
                        $"Версия мода на сервере ({_transport.ServerVersion}) несовместима с этой");
            }

            return _transport.Send(server.m_uid, new RequestPacket
            {
                Action    = def.Id,
                Target    = targetName ?? "",
                Args      = args.ToString(Newtonsoft.Json.Formatting.None),
                Source    = SerializeSource(source),
                RequestId = requestId,
                TimeoutMs = def.TimeoutMs + RelayMarginMs,
            });
        }

        private Task<ActionResult> RunClientLocal(ActionDefinition def, JObject args, SourceInfo source,
            string requestId, TargetInfo target)
        {
            var player = Player.m_localPlayer;
            if (player == null)
                return Done(ErrorCodes.NotInGame, "Персонаж ещё не загружен");
            if (player.IsDead())
                return Done(ErrorCodes.PlayerDead, $"Игрок {player.GetPlayerName()} мёртв");

            var ctx = new ActionContext
            {
                RequestId  = requestId,
                Action     = def,
                Source     = source,
                TargetName = player.GetPlayerName(),
                Target     = target ?? LocalTarget(),
                Router     = this,
            };
            return Invoke(def, ctx, args);
        }

        private Task<ActionResult> RunServerLocal(ActionDefinition def, JObject args, SourceInfo source,
            string requestId, TargetInfo target, string requestedName)
        {
            if (requestedName != null && target == null)
                return Done(ErrorCodes.PlayerNotFound, $"Игрок '{requestedName}' не найден на сервере");

            var ctx = new ActionContext
            {
                RequestId  = requestId,
                Action     = def,
                Source     = source,
                TargetName = target?.Name,
                Target     = target,
                Router     = this,
            };
            return Invoke(def, ctx, args);
        }

        private static async Task<ActionResult> Invoke(ActionDefinition def, ActionContext ctx, JObject args)
        {
            try
            {
                object parsed = def.ParseArgs(args);
                object data = await def.Invoke(ctx, parsed);
                return data as ActionResult ?? ActionResult.Success(data);
            }
            catch (Exception ex)
            {
                return FromException(ex, def.Id);
            }
        }

        internal static ActionResult FromException(Exception ex, string actionId)
        {
            if (ex is AggregateException agg) ex = agg.GetBaseException();
            if (ex is ApiException api) return ActionResult.From(api);

            Log.LogError($"Ошибка в действии '{actionId}': {ex}");
            return ActionResult.Error(ErrorCodes.Internal, $"Внутренняя ошибка: {ex.Message}");
        }

        // ================================================================== игроки

        private static bool IsLocalPlayerName(string name) =>
            name != null && Player.m_localPlayer != null &&
            string.Equals(name.Trim(), Player.m_localPlayer.GetPlayerName(), StringComparison.OrdinalIgnoreCase);

        private static TargetInfo LocalTarget()
        {
            var p = Player.m_localPlayer;
            return p == null ? null : new TargetInfo { Name = p.GetPlayerName(), PeerUid = 0, Position = p.transform.position };
        }

        /// <summary>Ищет игрока по имени (без учёта регистра): локальный игрок хоста или подключённый пир.</summary>
        private static TargetInfo FindTarget(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = name.Trim();

            if (IsLocalPlayerName(name)) return LocalTarget();

            foreach (var peer in ZNet.instance.GetPeers())
            {
                if (peer.IsReady() && string.Equals(peer.m_playerName, name, StringComparison.OrdinalIgnoreCase))
                    return new TargetInfo { Name = peer.m_playerName, PeerUid = peer.m_uid, Position = peer.m_refPos };
            }
            return null;
        }

        // ================================================================== разбор

        private static string TakeString(JObject body, string key)
        {
            var token = body.GetValue(key, StringComparison.OrdinalIgnoreCase);
            if (token == null) return null;
            body.Remove(((JProperty)token.Parent).Name);
            string s = token.Type == JTokenType.String ? (string)token : null;
            return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        }

        private static SourceInfo TakeSource(JObject body)
        {
            var token = body.GetValue("source", StringComparison.OrdinalIgnoreCase);
            if (token == null) return null;
            body.Remove(((JProperty)token.Parent).Name);
            if (token.Type != JTokenType.Object) return null;
            try { return token.ToObject<SourceInfo>(JsonParser.Serializer); }
            catch { return null; }
        }

        private static JObject ParseObject(string json)
        {
            if (string.IsNullOrEmpty(json)) return new JObject();
            try { return JObject.Parse(json); } catch { return new JObject(); }
        }

        private static SourceInfo ParseSource(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonParser.Parse<SourceInfo>(json); } catch { return null; }
        }

        private static string SerializeSource(SourceInfo source) =>
            source == null ? "" : JsonParser.Serialize(source);

        private static Task<ActionResult> Done(string code, string message) =>
            Task.FromResult(ActionResult.Error(code, message));
    }
}
