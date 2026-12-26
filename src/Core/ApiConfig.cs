using System;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Configuration;

namespace ValheimStreamerApi.Core
{
    /// <summary>Настройки мода (BepInEx/config/ru.evilkuma.valheimstreamerapi.cfg).</summary>
    public sealed class ApiConfig
    {
        public bool   IsDedicatedProcess { get; }

        public ConfigEntry<bool>   HttpEnabled          { get; }
        public ConfigEntry<string> BindAddress          { get; }
        public ConfigEntry<int>    Port                 { get; }
        public ConfigEntry<string> ApiKey               { get; }
        public ConfigEntry<string> OverlayKey           { get; }
        public ConfigEntry<bool>   AllowCrossPlayer     { get; }
        public ConfigEntry<bool>   AllowTimeChange      { get; }
        public ConfigEntry<int>    MaxRequestsPerSecond { get; }
        public ConfigEntry<int>    MaxSpawnCreatures    { get; }
        public ConfigEntry<int>    MaxSpawnItems        { get; }
        public ConfigEntry<bool>   DeveloperMode        { get; }

        public ApiConfig(ConfigFile config)
        {
            IsDedicatedProcess = Paths.ProcessName.IndexOf("server", StringComparison.OrdinalIgnoreCase) >= 0;

            HttpEnabled = config.Bind("Http", "Enabled", !IsDedicatedProcess,
                "Запускать HTTP API на этом узле. На клиенте включено по умолчанию, " +
                "на выделенном сервере выключено. Требует перезапуска.");
            BindAddress = config.Bind("Http", "BindAddress", "0.0.0.0",
                "Адрес для HTTP API. 0.0.0.0 — доступен из локальной сети (второй ПК со стримом), " +
                "127.0.0.1 — только с этого ПК. Требует перезапуска.");
            Port = config.Bind("Http", "Port", 8080, "HTTP порт. Требует перезапуска.");

            ApiKey = config.Bind("Security", "ApiKey", "",
                "Ключ API: передаётся в заголовке X-Api-Key. Генерируется при первом запуске. " +
                "Очистите значение, чтобы сгенерировать новый.");
            OverlayKey = config.Bind("Security", "OverlayKey", "",
                "Ключ только для чтения (оверлей OBS). Генерируется при первом запуске.");

            AllowCrossPlayer = config.Bind("Server", "AllowCrossPlayer", false,
                "Действует на сервере: разрешить игрокам вызывать события на других игроках " +
                "через свой API (playerName другого игрока).");
            AllowTimeChange = config.Bind("Server", "AllowTimeChange", true,
                "Действует на сервере: разрешить событиям менять время суток для всего мира.");

            MaxRequestsPerSecond = config.Bind("Limits", "MaxRequestsPerSecond", 10,
                "Общий лимит HTTP-запросов к действиям в секунду (0 — без лимита).");
            MaxSpawnCreatures = config.Bind("Limits", "MaxSpawnCreatures", 30,
                "Максимум существ за один запрос спавна.");
            MaxSpawnItems = config.Bind("Limits", "MaxSpawnItems", 20,
                "Максимум стаков предметов за один запрос спавна.");

            DeveloperMode = config.Bind("Developer", "DeveloperMode", false,
                "Режим разработчика: открывает spawn/prefab (спавн любого префаба по имени). " +
                "На стриме держите выключенным.");

            if (string.IsNullOrWhiteSpace(ApiKey.Value))     ApiKey.Value     = GenerateKey();
            if (string.IsNullOrWhiteSpace(OverlayKey.Value)) OverlayKey.Value = GenerateKey();
        }

        private static string GenerateKey()
        {
            var bytes = new byte[18];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_');
        }
    }
}
