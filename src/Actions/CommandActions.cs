using System.Linq;
using ValheimStreamerApi.Core;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi.Actions
{
    public sealed class CommandActions : ActionModule
    {
        public override string Category => "command";

        public override void Register(ActionRegistry.Builder actions)
        {
            actions.Client<NoArgs>("undress", Undress)
                .WithTitle("Раздевание")
                .WithDescription("Снимает всю надетую экипировку в инвентарь.")
                .WithImpact(ActionImpact.Bad).ForRoulette();

            actions.Server<NoArgs>("skip-to-morning", SkipToMorning)
                .WithTitle("Перемотка к утру")
                .WithDescription("Плавно перематывает время мира к ближайшему утру, как сон. Время только идёт вперёд. " +
                                 "Требует разрешения сервера (Server.AllowTimeChange).")
                .WithImpact(ActionImpact.Neutral);
        }

        private static object Undress(ActionContext ctx, NoArgs _)
        {
            var player = ctx.Player;
            var equipped = player.GetInventory().GetAllItems().Where(i => i.m_equipped).ToList();
            foreach (var item in equipped)
                player.UnequipItem(item, true);
            return new { unequipped = equipped.Count };
        }

        private static object SkipToMorning(ActionContext ctx, NoArgs _)
        {
            switch (WorldTime.SkipToMorning(ctx.Config.AllowTimeChange.Value, onlyAtNight: false))
            {
                case WorldTime.SkipResult.Forbidden:
                    throw new ApiException(ErrorCodes.Forbidden, "Сервер запрещает менять время (Server.AllowTimeChange = false)");
                case WorldTime.SkipResult.AlreadySkipping:
                    return new { status = "already_skipping" };
                default:
                    return new { status = "skipping" };
            }
        }
    }
}
