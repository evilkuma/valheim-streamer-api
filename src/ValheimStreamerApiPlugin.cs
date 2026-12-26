using System.Reflection;
using BepInEx;
using HarmonyLib;
using ValheimStreamerApi.Core;

namespace ValheimStreamerApi
{
    [BepInPlugin(Guid, "Valheim Streamer API", Version)]
    public class ValheimStreamerApiPlugin : BaseUnityPlugin
    {
        public const string Guid    = "ru.evilkuma.valheimstreamerapi";
        public const string Version = "1.0.0";

        public static ValheimStreamerApiPlugin Instance { get; private set; }

        public ApiConfig      ApiConfig { get; private set; }
        public ActionRegistry Registry  { get; private set; }
        public NetTransport   Transport { get; private set; }
        public ActionRouter   Router    { get; private set; }

        private ApiHttpServer _http;

        private void Awake()
        {
            Instance = this;
            Log.Initialize(Logger);
            MainThread.Initialize();

            ApiConfig = new ApiConfig(Config);
            Registry  = ActionRegistry.Discover();
            Transport = new NetTransport(ApiConfig, Version);
            Router    = new ActionRouter(ApiConfig, Registry, Transport, new RateLimiter(ApiConfig));
            EventJournal.Initialize();
            Stats.Initialize();
            Cooldowns.Apply(Registry, Router.Limiter);
            RouletteService.Initialize(Registry, Router);
            Services.CustomPrefabs.Define();

            Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly());

            // HTTP живёт всё время работы игры: в меню действия отвечают not_in_game,
            // а порт не нужно заново открывать при каждом входе в мир.
            if (ApiConfig.HttpEnabled.Value)
            {
                _http = new ApiHttpServer(ApiConfig, Registry, Router, new MetaApi(ApiConfig, Registry, Router, Transport, Version), Version);
                _http.Start();
            }
            else
            {
                Log.LogInfo("HTTP API выключен (Http.Enabled = false)");
            }

            Log.LogInfo($"=== Valheim Streamer API {Version} загружен ===");
        }

        private void Update()
        {
            MainThread.Pump();
            Transport.Tick();
            Services.WeatherService.Tick();
        }

        /// <summary>Вызывается из Game.Start Postfix: ZNet и ZRoutedRpc уже созданы для нового мира.</summary>
        internal void OnWorldStart()
        {
            Transport.RegisterRpcs();
            Broadcast.RegisterRpc();
        }

        [HarmonyPatch(typeof(Game), "Start")]
        private static class GameStartPatch
        {
            [HarmonyPostfix] private static void Postfix() => Instance?.OnWorldStart();
        }

        private void OnDestroy()
        {
            _http?.Dispose();
            EventJournal.Shutdown();
        }
    }
}
