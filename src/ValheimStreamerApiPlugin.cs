using System;
using System.Collections.Concurrent;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;

namespace ValheimStreamerApi
{
    [BepInPlugin("ru.evilkuma.valheimstreamerapi", "Valheim Streamer API", "1.0.0")]
    public class ValheimStreamerApiPlugin : BaseUnityPlugin
    {
        public static ValheimStreamerApiPlugin Instance;

        private ConfigEntry<int> _port;
        private HttpServer _httpServer;

        private readonly ConcurrentQueue<Action> _mainThreadQueue = new ConcurrentQueue<Action>();

        public void EnqueueOnMainThread(Action action) => _mainThreadQueue.Enqueue(action);

        private void Update()
        {
            while (_mainThreadQueue.TryDequeue(out var action))
                action();
        }

        private void Awake()
        {
            Instance = this;
            Log.Initialize(base.Logger);
            _port = Config.Bind("Server", "Port", 8080, "HTTP порт. Требует перезапуска.");
            Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly());
        }

        // Вызывается из Game.Start Postfix — ZNet.m_isServer уже доступен
        internal void OnGameStart()
        {
            var httpEvents = ApiController.Init();

            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                _httpServer = new HttpServer(_port.Value, httpEvents);
                _httpServer.Start();
                Log.LogInfo($"HTTP Server: http://localhost:{_port.Value}");
            }

            Log.LogInfo("=== Valheim Streamer API загружен ===");
        }

        private void OnDestroy()
        {
            _httpServer?.Dispose();
        }
    }
}
