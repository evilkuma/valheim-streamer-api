using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimStreamerApi.Core;

namespace ValheimStreamerApi.Services
{
    /// <summary>Общие помощники спавна: предметы (без изменения префаба) и существа.</summary>
    public static class Spawner
    {
        public const int MaxCreatureLevel = 10;

        private static readonly AccessTools.FieldRef<MonsterAI, Character> TargetCreature =
            AccessTools.FieldRefAccess<MonsterAI, Character>("m_targetCreature");

        public struct GiveResult
        {
            public int Stacks;
            public int ToInventory;
            public int Dropped;
        }

        /// <summary>Префаб предмета по имени или bad_request.</summary>
        public static GameObject RequireItemPrefab(string name)
        {
            var prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(name) : null;
            if (prefab == null || prefab.GetComponent<ItemDrop>() == null)
                throw new ApiException(ErrorCodes.BadRequest, $"Предмет {name} не найден");
            return prefab;
        }

        /// <summary>Сколько стаков займёт amount предметов.</summary>
        public static int CountStacks(GameObject itemPrefab, int amount)
        {
            int max = Mathf.Max(1, itemPrefab.GetComponent<ItemDrop>().m_itemData.m_shared.m_maxStackSize);
            return (amount + max - 1) / max;
        }

        /// <summary>Новый экземпляр ItemData (префаб не трогаем).</summary>
        public static ItemDrop.ItemData MakeItem(GameObject itemPrefab, int stack, int quality)
        {
            var template = itemPrefab.GetComponent<ItemDrop>().m_itemData;
            var item = template.Clone();
            item.m_dropPrefab = itemPrefab;
            item.m_stack      = stack;
            item.m_quality    = Mathf.Clamp(quality, 1, Mathf.Max(1, template.m_shared.m_maxQuality));
            item.m_durability = item.GetMaxDurability(item.m_quality);
            item.m_worldLevel = (byte)Game.m_worldLevel;
            item.m_equipped   = false;
            return item;
        }

        /// <summary>
        /// Выдаёт предметы: в инвентарь (toInventory), а что не влезло — к ногам игрока.
        /// Без toInventory всё бросается на землю перед игроком.
        /// </summary>
        public static GiveResult Give(Player player, GameObject itemPrefab, int amount, int quality, bool toInventory)
        {
            var result = new GiveResult();
            int maxStack = Mathf.Max(1, itemPrefab.GetComponent<ItemDrop>().m_itemData.m_shared.m_maxStackSize);
            var inventory = player.GetInventory();

            int left = amount;
            while (left > 0)
            {
                int stack = Mathf.Min(maxStack, left);
                left -= stack;
                result.Stacks++;

                var item = MakeItem(itemPrefab, stack, quality);
                if (toInventory)
                {
                    if (inventory.AddItem(item)) { result.ToInventory += stack; continue; }
                    // AddItem при неудаче оставляет в item.m_stack то, что не поместилось
                    result.ToInventory += stack - item.m_stack;
                    stack = item.m_stack;
                    if (stack <= 0) continue;
                }

                Drop(player, item, stack, toInventory ? 0.6f : 2f);
                result.Dropped += stack;
            }
            return result;
        }

        public static ItemDrop Drop(Player player, ItemDrop.ItemData item, int stack, float forward)
        {
            var t = player.transform;
            var pos = t.position + t.forward * forward + Vector3.up + (Vector3)(Random.insideUnitCircle * 0.3f);
            return ItemDrop.DropItem(item, stack, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        }

        private static readonly int SolidMask =
            LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");

        /// <summary>
        /// Точка на поверхности: рельеф (или вода), а поверх него — невысокие камни и постройки.
        /// Луч сверху не используем: он попадает в кроны деревьев.
        /// </summary>
        public static Vector3 OnSurface(Vector3 pos, float lift = 0.2f)
        {
            var zs = ZoneSystem.instance;
            if (zs == null) return pos;
            float top = zs.GetGroundHeight(pos);
            if (Physics.Raycast(new Vector3(pos.x, top + 3f, pos.z), Vector3.down, out RaycastHit hit, 6f, SolidMask))
                top = Mathf.Max(top, hit.point.y);
            top = Mathf.Max(top, zs.m_waterLevel);
            return new Vector3(pos.x, top + lift, pos.z);
        }

        /// <summary>Точки по кругу вокруг центра на случайном расстоянии [minR, maxR].</summary>
        public static List<Vector3> Ring(Vector3 center, int count, float minR, float maxR)
        {
            var points = new List<Vector3>(count);
            float offset = Random.Range(0f, Mathf.PI * 2f);
            for (int i = 0; i < count; i++)
            {
                float angle = offset + Mathf.PI * 2f * i / count;
                float r = Random.Range(minR, maxR);
                points.Add(OnSurface(center + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r)));
            }
            return points;
        }

        /// <summary>Создаёт существ по кругу вокруг игрока; aggro — сразу нацелить на игрока.</summary>
        public static List<GameObject> SpawnCreatures(Player player, GameObject prefab, int count, int level,
            float minR, float maxR, bool aggro)
        {
            var result = new List<GameObject>(count);
            foreach (var pos in Ring(player.transform.position, count, minR, maxR))
            {
                var dir = Vector3.Scale(player.transform.position - pos, new Vector3(1f, 0f, 1f));
                var look = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir) : Quaternion.identity;
                var go = Object.Instantiate(prefab, pos, look);
                var character = go.GetComponent<Character>();
                if (character != null && level > 1) character.SetLevel(Mathf.Clamp(level, 1, MaxCreatureLevel));
                if (aggro) Aggro(go, player);
                result.Add(go);
            }
            return result;
        }

        public static void Aggro(GameObject go, Character target)
        {
            var ai = go.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.Alert();
                TargetCreature(ai) = target;
            }
            else
            {
                go.GetComponent<BaseAI>()?.Alert();
            }
        }

        public static void RequireCreatureCount(ActionContext ctx, int count)
        {
            int max = ctx.Config.MaxSpawnCreatures.Value;
            if (count > max)
                throw new ApiException(ErrorCodes.LimitExceeded, $"Не больше {max} существ за раз (MaxSpawnCreatures)");
        }

        public static void RequireStackCount(ActionContext ctx, int stacks)
        {
            int max = ctx.Config.MaxSpawnItems.Value;
            if (stacks > max)
                throw new ApiException(ErrorCodes.LimitExceeded, $"Не больше {max} стаков за раз (MaxSpawnItems), запрошено {stacks}");
        }

        /// <summary>Тир прогресса мира по убитым боссам (0..maxTier).</summary>
        public static int ProgressionTier(int maxTier = 4)
        {
            var zs = ZoneSystem.instance;
            int tier = 0;
            if (zs.GetGlobalKey("defeated_eikthyr"))                     tier = 1;
            if (zs.GetGlobalKey("defeated_gdking"))                      tier = 2;
            if (zs.GetGlobalKey("defeated_bonemass"))                    tier = 3;
            if (zs.GetGlobalKey("defeated_dragon"))                      tier = 4;
            if (maxTier >= 5 && zs.GetGlobalKey("defeated_goblinking")) tier = 5;
            if (maxTier >= 6 && zs.GetGlobalKey("defeated_queen"))      tier = 6;
            return Mathf.Min(tier, maxTier);
        }
    }
}
