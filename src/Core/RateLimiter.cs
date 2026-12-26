using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace ValheimStreamerApi.Core
{
    /// <summary>Защита от спама: общий лимит запросов в секунду и кулдауны отдельных действий.</summary>
    public sealed class RateLimiter
    {
        private readonly ApiConfig _config;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly object _lock = new object();

        private double _tokens;
        private double _lastRefill;
        private readonly Dictionary<string, double> _lastUsed = new Dictionary<string, double>();
        private readonly Dictionary<string, float> _cooldownOverrides = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        public RateLimiter(ApiConfig config)
        {
            _config = config;
            _tokens = Math.Max(1, config.MaxRequestsPerSecond.Value) * 2;
        }

        private double Now => _clock.Elapsed.TotalSeconds;

        /// <summary>Переопределить кулдаун действия (настройки из веб-интерфейса).</summary>
        public void SetCooldown(string actionId, float? seconds)
        {
            lock (_lock)
            {
                if (seconds.HasValue) _cooldownOverrides[actionId] = seconds.Value;
                else _cooldownOverrides.Remove(actionId);
            }
        }

        public float GetCooldown(ActionDefinition def)
        {
            lock (_lock)
                return _cooldownOverrides.TryGetValue(def.Id, out var s) ? s : def.DefaultCooldownSec;
        }

        /// <summary>Проверить лимиты. Возвращает ошибку или null, если выполнять можно.</summary>
        public ActionResult Check(ActionDefinition def)
        {
            lock (_lock)
            {
                double now = Now;
                int perSecond = _config.MaxRequestsPerSecond.Value;
                if (perSecond > 0)
                {
                    double capacity = perSecond * 2;
                    _tokens = Math.Min(capacity, _tokens + (now - _lastRefill) * perSecond);
                    _lastRefill = now;
                    if (_tokens < 1)
                        return ActionResult.Error(ErrorCodes.RateLimited,
                            "Слишком много запросов", new { retryAfter = Math.Round(1.0 / perSecond, 2) });
                    _tokens -= 1;
                }

                float cooldown = _cooldownOverrides.TryGetValue(def.Id, out var s) ? s : def.DefaultCooldownSec;
                if (cooldown > 0 && _lastUsed.TryGetValue(def.Id, out var last))
                {
                    double left = last + cooldown - now;
                    if (left > 0)
                        return ActionResult.Error(ErrorCodes.Cooldown,
                            $"Действие '{def.Id}' на перезарядке", new { retryAfter = Math.Round(left, 1) });
                }
                return null;
            }
        }

        /// <summary>Сколько секунд осталось до конца кулдауна (0 — готово).</summary>
        public double CooldownLeft(ActionDefinition def)
        {
            lock (_lock)
            {
                float cooldown = _cooldownOverrides.TryGetValue(def.Id, out var s) ? s : def.DefaultCooldownSec;
                if (cooldown <= 0 || !_lastUsed.TryGetValue(def.Id, out var last)) return 0;
                return Math.Max(0, last + cooldown - Now);
            }
        }

        /// <summary>Отметить успешное выполнение (запускает кулдаун).</summary>
        public void MarkUsed(ActionDefinition def)
        {
            lock (_lock) _lastUsed[def.Id] = Now;
        }
    }
}
