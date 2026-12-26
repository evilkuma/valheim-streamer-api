using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ValheimStreamerApi.Core
{
    /// <summary>Запрос на выполнение действия на другом узле.</summary>
    internal sealed class RequestPacket
    {
        public int    Protocol;
        public long   Id;
        public string Action;
        public string Target;     // имя целевого игрока ("" — сам получатель)
        public string Args;       // JSON
        public string Source;     // JSON или ""
        public string RequestId;  // id запроса для журнала (сквозной)
        public int    TimeoutMs;

        public ZPackage Write()
        {
            var p = new ZPackage();
            p.Write(Protocol); p.Write(Id); p.Write(Action ?? ""); p.Write(Target ?? "");
            p.Write(Args ?? "{}"); p.Write(Source ?? ""); p.Write(RequestId ?? ""); p.Write(TimeoutMs);
            return p;
        }

        public static RequestPacket Read(ZPackage p) => new RequestPacket
        {
            Protocol = p.ReadInt(), Id = p.ReadLong(), Action = p.ReadString(), Target = p.ReadString(),
            Args = p.ReadString(), Source = p.ReadString(), RequestId = p.ReadString(), TimeoutMs = p.ReadInt(),
        };
    }

    /// <summary>
    /// Сетевой транспорт поверх ZRoutedRpc: запрос/ответ с id, таймауты, handshake версий.
    /// Запросы и ответы идут разными RPC, поэтому ответ никогда не может быть принят за запрос
    /// (это и вызывало бесконечную рекурсию в старой реализации).
    /// </summary>
    public sealed class NetTransport
    {
        public const int Protocol = 1;

        private const string RpcRequest  = "StreamerApi.Request";
        private const string RpcResponse = "StreamerApi.Response";
        private const string RpcHello    = "StreamerApi.Hello";
        private const string RpcHelloAck = "StreamerApi.HelloAck";

        private const int   HelloAttempts = 3;
        private const float HelloInterval = 3f;

        /// <summary>Что клиент знает о сервере.</summary>
        public enum ServerModState { Unknown, Present, Missing, Incompatible }

        private sealed class Pending
        {
            public TaskCompletionSource<ActionResult> Tcs;
            public float Deadline;
            public long  PeerUid;
            public string Action;
        }

        private readonly ApiConfig _config;
        private readonly string _version;
        private ActionRouter _router;

        private ZRoutedRpc _registeredOn;
        private long _nextId = 1;
        private readonly Dictionary<long, Pending> _pending = new Dictionary<long, Pending>();

        // Клиент: состояние мода на сервере.
        public ServerModState ServerState { get; private set; } = ServerModState.Unknown;
        public string ServerVersion       { get; private set; }
        public bool   ServerAllowsCrossPlayer { get; private set; }
        public bool   ServerAllowsTimeChange  { get; private set; }
        private int   _helloSent;
        private float _nextHelloAt;

        // Сервер: версии протокола пиров, у которых установлен мод.
        private readonly Dictionary<long, int> _peerProtocols = new Dictionary<long, int>();

        public NetTransport(ApiConfig config, string version)
        {
            _config  = config;
            _version = version;
        }

        internal void Attach(ActionRouter router) => _router = router;

        public bool IsReady => ZRoutedRpc.instance != null && _registeredOn == ZRoutedRpc.instance;

        /// <summary>Есть ли мод совместимой версии у пира (на сервере).</summary>
        public bool PeerHasMod(long uid) =>
            _peerProtocols.TryGetValue(uid, out var proto) && proto == Protocol;

        public bool PeerHasIncompatibleMod(long uid) =>
            _peerProtocols.TryGetValue(uid, out var proto) && proto != Protocol;

        public int ModdedPeerCount => _peerProtocols.Count;

        /// <summary>Регистрирует RPC на текущем экземпляре ZRoutedRpc (он создаётся заново в каждом мире).</summary>
        internal void RegisterRpcs()
        {
            var rpc = ZRoutedRpc.instance;
            if (rpc == null || rpc == _registeredOn) return;

            Reset("Смена мира");
            rpc.Register<ZPackage>(RpcRequest,  OnRequest);
            rpc.Register<ZPackage>(RpcResponse, OnResponse);
            rpc.Register<ZPackage>(RpcHello,    OnHello);
            rpc.Register<ZPackage>(RpcHelloAck, OnHelloAck);
            _registeredOn = rpc;
            Log.LogInfo("Сетевой транспорт StreamerApi зарегистрирован");
        }

        private void Reset(string reason)
        {
            foreach (var p in _pending.Values)
                p.Tcs.TrySetResult(ActionResult.Error(ErrorCodes.NotInGame, reason));
            _pending.Clear();
            _peerProtocols.Clear();
            ServerState = ServerModState.Unknown;
            ServerVersion = null;
            _helloSent = 0;
            _nextHelloAt = 0;
        }

        /// <summary>Вызывается каждый кадр с главного потока.</summary>
        internal void Tick()
        {
            if (_registeredOn != null && ZRoutedRpc.instance != _registeredOn)
            {
                _registeredOn = null;
                Reset("Выход из мира");
            }

            float now = Time.realtimeSinceStartup;

            if (_pending.Count > 0)
            {
                List<long> expired = null;
                foreach (var kv in _pending)
                    if (now >= kv.Value.Deadline) (expired ??= new List<long>()).Add(kv.Key);

                if (expired != null)
                    foreach (var id in expired)
                    {
                        var p = _pending[id];
                        _pending.Remove(id);
                        p.Tcs.TrySetResult(ActionResult.Error(ErrorCodes.Timeout,
                            $"Узел не ответил на '{p.Action}' вовремя"));
                    }
            }

            TickHandshake(now);
            CleanupPeers();
        }

        // ------------------------------------------------------------------ запросы

        /// <summary>Отправляет запрос пиру и ждёт ответ (главный поток).</summary>
        internal Task<ActionResult> Send(long peerUid, RequestPacket req)
        {
            if (!IsReady)
                return Task.FromResult(ActionResult.Error(ErrorCodes.NotInGame, "Нет подключения к миру"));

            req.Protocol = Protocol;
            req.Id = _nextId++;

            var tcs = new TaskCompletionSource<ActionResult>();
            _pending[req.Id] = new Pending
            {
                Tcs      = tcs,
                Deadline = Time.realtimeSinceStartup + req.TimeoutMs / 1000f,
                PeerUid  = peerUid,
                Action   = req.Action,
            };

            ZRoutedRpc.instance.InvokeRoutedRPC(peerUid, RpcRequest, req.Write());
            return tcs.Task;
        }

        private void OnRequest(long sender, ZPackage pkg)
        {
            RequestPacket req;
            try { req = RequestPacket.Read(pkg); }
            catch (Exception ex)
            {
                Log.LogWarning($"Повреждённый запрос от {sender}: {ex.Message}");
                return;
            }

            if (req.Protocol != Protocol)
            {
                Reply(sender, req.Id, ActionResult.Error(ErrorCodes.VersionMismatch,
                    $"Версия протокола мода не совпадает (у отправителя {req.Protocol}, здесь {Protocol}). Обновите мод."));
                return;
            }

            Task<ActionResult> task;
            try { task = _router.HandleRemote(sender, req); }
            catch (Exception ex) { task = Task.FromResult(ActionRouter.FromException(ex, req.Action)); }

            task.ContinueWith(t =>
            {
                var result = t.IsFaulted ? ActionRouter.FromException(t.Exception.GetBaseException(), req.Action) : t.Result;
                MainThread.Post(() => Reply(sender, req.Id, result));
            });
        }

        private void Reply(long peerUid, long id, ActionResult result)
        {
            if (!IsReady) return;
            var p = new ZPackage();
            p.Write(id);
            p.Write(result.Ok);
            if (result.Ok)
            {
                p.Write(JsonParser.Serialize(result.Data));
            }
            else
            {
                p.Write(result.Code ?? ErrorCodes.Internal);
                p.Write(result.Message ?? "");
                p.Write(result.Details == null ? "" : JsonParser.Serialize(result.Details));
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(peerUid, RpcResponse, p);
        }

        private void OnResponse(long sender, ZPackage pkg)
        {
            long id;
            ActionResult result;
            try
            {
                id = pkg.ReadLong();
                bool ok = pkg.ReadBool();
                if (ok)
                {
                    result = ActionResult.Success(ParseToken(pkg.ReadString()));
                }
                else
                {
                    string code = pkg.ReadString(), message = pkg.ReadString(), details = pkg.ReadString();
                    result = ActionResult.Error(code, message, ParseToken(details));
                }
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Повреждённый ответ от {sender}: {ex.Message}");
                return;
            }

            // Ответ без ожидающего запроса (опоздал после таймаута) просто игнорируется.
            if (_pending.TryGetValue(id, out var pending) && pending.PeerUid == sender)
            {
                _pending.Remove(id);
                pending.Tcs.TrySetResult(result);
            }
        }

        private static JToken ParseToken(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return JToken.Parse(json); } catch { return json; }
        }

        // ------------------------------------------------------------------ handshake

        private void TickHandshake(float now)
        {
            var znet = ZNet.instance;
            if (!IsReady || znet == null || znet.IsServer()) return;
            if (ServerState != ServerModState.Unknown) return;
            if (znet.GetServerPeer() == null || now < _nextHelloAt) return;

            if (_helloSent >= HelloAttempts)
            {
                ServerState = ServerModState.Missing;
                Log.LogWarning("На сервере не установлен Valheim Streamer API: доступны только действия на этом клиенте");
                return;
            }

            _helloSent++;
            _nextHelloAt = now + HelloInterval;
            var p = new ZPackage();
            p.Write(Protocol);
            p.Write(_version);
            ZRoutedRpc.instance.InvokeRoutedRPC(znet.GetServerPeer().m_uid, RpcHello, p);
        }

        private void OnHello(long sender, ZPackage pkg)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer()) return;

            int protocol = pkg.ReadInt();
            string version = pkg.ReadString();
            _peerProtocols[sender] = protocol;
            Log.LogInfo($"Клиент {sender} с модом {version} (протокол {protocol})" +
                        (protocol != Protocol ? " — НЕСОВМЕСТИМАЯ версия" : ""));

            var ack = new ZPackage();
            ack.Write(Protocol);
            ack.Write(_version);
            ack.Write(_config.AllowCrossPlayer.Value);
            ack.Write(_config.AllowTimeChange.Value);
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, RpcHelloAck, ack);
        }

        private void OnHelloAck(long sender, ZPackage pkg)
        {
            int protocol = pkg.ReadInt();
            ServerVersion = pkg.ReadString();
            ServerAllowsCrossPlayer = pkg.ReadBool();
            ServerAllowsTimeChange  = pkg.ReadBool();
            ServerState = protocol == Protocol ? ServerModState.Present : ServerModState.Incompatible;

            if (ServerState == ServerModState.Incompatible)
                Log.LogWarning($"Версия мода на сервере ({ServerVersion}) несовместима с этой ({_version}). Обновите мод.");
            else
                Log.LogInfo($"Сервер с Valheim Streamer API {ServerVersion}");
        }

        private void CleanupPeers()
        {
            if (_peerProtocols.Count == 0 || ZNet.instance == null) return;
            if (Time.frameCount % 120 != 0) return;

            foreach (var uid in _peerProtocols.Keys.ToList())
                if (ZNet.instance.GetPeer(uid) == null)
                    _peerProtocols.Remove(uid);
        }
    }
}
