using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ValheimStreamerApi.Core;

namespace ValheimStreamerApi.Actions
{
    public sealed class InventoryActions : ActionModule
    {
        public override string Category => "inventory";

        public override void Register(ActionRegistry.Builder actions)
        {
            actions.Client<NoArgs>("get", GetInventory)
                .WithTitle("Инвентарь игрока")
                .WithDescription("Список предметов в инвентаре (для ботов и отладки).");

            actions.Client<NoArgs>("disarmament", Disarmament)
                .WithTitle("Разоружение")
                .WithDescription("Снимает всё надетое (оружие, щит, броню, плащ, аксессуары) и раскидывает вокруг игрока.")
                .WithImpact(ActionImpact.Bad).ForRoulette();

            actions.Client<NoArgs>("scatter-inventory", ScatterInventory)
                .WithTitle("Раскидать инвентарь")
                .WithDescription("Все не надетые предметы вылетают из инвентаря и разлетаются вокруг игрока.")
                .WithImpact(ActionImpact.Bad).ForRoulette();

            actions.Client<NoArgs>("loki-theft", LokiTheft)
                .WithTitle("Кража Локи")
                .WithDescription("Случайный предмет из инвентаря бесследно исчезает.")
                .WithImpact(ActionImpact.Bad).ForRoulette();
        }

        private static object GetInventory(ActionContext ctx, NoArgs _)
        {
            var items = ctx.Player.GetInventory().GetAllItems().Select(i => new
            {
                name       = i.m_shared.m_name,
                prefab     = i.m_dropPrefab != null ? i.m_dropPrefab.name : null,
                stack      = i.m_stack,
                quality    = i.m_quality,
                durability = i.m_durability,
                equipped   = i.m_equipped,
            }).ToList();
            return new { count = items.Count, items };
        }

        private static object Disarmament(ActionContext ctx, NoArgs _)
        {
            var player = ctx.Player;
            var equipped = player.GetInventory().GetAllItems().Where(i => i.m_equipped).ToList();
            if (equipped.Count == 0)
                throw new ApiException(ErrorCodes.Failed, "На игроке ничего не надето");

            foreach (var item in equipped)
                player.UnequipItem(item, triggerEquipEffects: false);
            int dropped = Scatter(player, equipped);
            return new { dropped };
        }

        private static object ScatterInventory(ActionContext ctx, NoArgs _)
        {
            var player = ctx.Player;
            var items = player.GetInventory().GetAllItems().Where(i => !i.m_equipped).ToList();
            if (items.Count == 0)
                throw new ApiException(ErrorCodes.Failed, "В инвентаре нет предметов, кроме надетых");
            return new { dropped = Scatter(player, items) };
        }

        private static object LokiTheft(ActionContext ctx, NoArgs _)
        {
            var player = ctx.Player;
            var inventory = player.GetInventory();
            var items = inventory.GetAllItems();
            if (items.Count == 0)
                throw new ApiException(ErrorCodes.Failed, "Инвентарь пуст");

            var item = items[Random.Range(0, items.Count)];
            string name = Localization.instance.Localize(item.m_shared.m_name);
            if (item.m_equipped) player.UnequipItem(item);
            inventory.RemoveItem(item);
            return new { stolen = name, stack = item.m_stack };
        }

        /// <summary>Выбрасывает предметы штатным ItemDrop.DropItem и разбрасывает их по кругу.</summary>
        private static int Scatter(Player player, List<ItemDrop.ItemData> items)
        {
            var inventory = player.GetInventory();
            Vector3 center = player.transform.position;
            int dropped = 0;

            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.m_dropPrefab == null) continue;

                float angle = 2f * Mathf.PI * i / items.Count;
                var pos = new Vector3(center.x + 3f * Mathf.Cos(angle), center.y + 1f, center.z + 3f * Mathf.Sin(angle));
                var drop = ItemDrop.DropItem(item, 0, pos, Quaternion.identity);
                if (drop != null && drop.GetComponent<Rigidbody>() is Rigidbody rb)
                    rb.linearVelocity = (pos - center).normalized * 4f + Vector3.up * 3f;

                inventory.RemoveItem(item);
                dropped++;
            }
            return dropped;
        }
    }
}
