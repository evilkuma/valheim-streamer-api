using ValheimStreamerApi.Core;

namespace ValheimStreamerApi.Actions
{
    /// <summary>Служебные действия для проверки связи на каждом участке маршрута.</summary>
    public sealed class SystemActions : ActionModule
    {
        public override string Category => "system";

        public override void Register(ActionRegistry.Builder actions)
        {
            actions.Client<NoArgs>("ping", Ping)
                .WithTitle("Проверка клиента")
                .WithDescription("Выполняется на клиенте целевого игрока и возвращает его имя и позицию. " +
                                 "Проверяет весь путь: HTTP → (сервер) → клиент.");

            actions.Server<NoArgs>("server-ping", ServerPing)
                .WithTitle("Проверка сервера")
                .WithDescription("Выполняется на сервере мира и возвращает сведения о нём и о целевом игроке.");
        }

        private static object Ping(ActionContext ctx, NoArgs _)
        {
            var p = ctx.Player;
            var pos = p.transform.position;
            return new
            {
                player = p.GetPlayerName(),
                position = new { x = pos.x, y = pos.y, z = pos.z },
                isServer = ZNet.instance.IsServer(),
            };
        }

        private static object ServerPing(ActionContext ctx, NoArgs _)
        {
            var znet = ZNet.instance;
            var pos  = ctx.Target?.Position;
            return new
            {
                dedicated = znet.IsDedicated(),
                players   = znet.GetPeers().Count + (Player.m_localPlayer != null ? 1 : 0),
                worldTime = znet.GetTimeSeconds(),
                target    = ctx.Target == null ? null : new
                {
                    name     = ctx.Target.Name,
                    local    = ctx.Target.IsLocal,
                    position = new { x = pos.Value.x, y = pos.Value.y, z = pos.Value.z },
                },
            };
        }
    }
}
