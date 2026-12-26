using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ValheimStreamerApi.Core
{
    /// <summary>Переопределения кулдаунов из веб-интерфейса (cooldowns.json).</summary>
    public static class Cooldowns
    {
        public const string File = "cooldowns.json";

        public static void Apply(ActionRegistry registry, RateLimiter limiter)
        {
            foreach (var kv in SettingsStore.Load<Dictionary<string, float>>(File))
                if (registry.TryGet(kv.Key, out _)) limiter.SetCooldown(kv.Key, kv.Value);
        }

        public static object Current(ActionRegistry registry, RateLimiter limiter) => new
        {
            overrides = SettingsStore.Load<Dictionary<string, float>>(File),
        };

        /// <summary>{ "action": "trap/freeze", "seconds": 60 } — seconds: null сбрасывает к значению по умолчанию.</summary>
        public static object Set(ActionRegistry registry, RateLimiter limiter, JObject body)
        {
            string action = (string)body["action"];
            if (string.IsNullOrEmpty(action) || !registry.TryGet(action, out var def))
                throw new ApiException(ErrorCodes.BadRequest, $"Действие '{action}' не найдено");

            var token = body["seconds"];
            float? seconds = token == null || token.Type == JTokenType.Null ? (float?)null : token.Value<float>();
            if (seconds.HasValue && (seconds < 0 || seconds > 86400))
                throw new ApiException(ErrorCodes.LimitExceeded, "Кулдаун — от 0 до 86400 секунд");

            var all = SettingsStore.Load<Dictionary<string, float>>(File);
            if (seconds.HasValue) all[action] = seconds.Value; else all.Remove(action);
            SettingsStore.Save(File, all);
            limiter.SetCooldown(action, seconds);
            return new { action, cooldownSeconds = limiter.GetCooldown(def), overridden = seconds.HasValue };
        }
    }
}
