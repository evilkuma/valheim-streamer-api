using System.Linq;
using Newtonsoft.Json;
using ValheimStreamerApi.Core;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi.Actions
{
    public sealed class DebugActions : ActionModule
    {
        public override string Category => "debug";

        public sealed class MessageArgs
        {
            [JsonProperty("message")]
            [Param("Текст, который будет записан в лог игрока", Required = true)]
            public string Message { get; set; }
        }

        public override void Register(ActionRegistry.Builder actions)
        {
            actions.Client<MessageArgs>("terminal-message", (ctx, a) =>
            {
                Log.LogInfo($"[debug] Сообщение для {ctx.Player.GetPlayerName()}: {a.Message}");
                return new { logged = true };
            })
            .WithTitle("Сообщение в лог").WithDescription("Пишет сообщение в лог BepInEx у игрока.");

            actions.Client<NoArgs>("log-environments", (ctx, _) =>
            {
                var names = EnvMan.instance.m_environments.ConvertAll(e => e.m_name);
                foreach (var n in names) Log.LogInfo($"[ENV] {n}");
                return new { environments = names };
            })
            .WithTitle("Список окружений").WithDescription("Имена всех погодных окружений игры.");

            actions.Client<NoArgs>("log-status-effects", (ctx, _) =>
            {
                var names = ObjectDB.instance.m_StatusEffects.ConvertAll(se => se.name);
                foreach (var n in names) Log.LogInfo($"[SE] {n}");
                return new { statusEffects = names };
            })
            .WithTitle("Список статус-эффектов").WithDescription("Имена всех статус-эффектов игры.");

            actions.Client<NoArgs>("player-state", (ctx, _) =>
            {
                var p = ctx.Player;
                return new
                {
                    name          = p.GetPlayerName(),
                    health        = p.GetHealth(),
                    stealth       = p.GetStealthFactor(),
                    statusEffects = p.GetSEMan().GetStatusEffects().Select(se => new { se.name, ttl = se.m_ttl, remaining = se.GetRemaningTime() }),
                    weather       = new
                    {
                        current = EnvMan.instance.GetCurrentEnvironment()?.m_name,
                        effects = WeatherService.Active.Select(e => new { e.Key, e.Environment, remaining = e.Remaining }),
                    },
                    equipped = p.GetInventory().GetAllItems().Where(i => i.m_equipped).Select(i => i.m_shared.m_name),
                    inventoryCount = p.GetInventory().GetAllItems().Count,
                };
            })
            .WithTitle("Состояние игрока").WithDescription("Здоровье, скрытность, статусы, погода и экипировка — для отладки событий.");
        }
    }
}
