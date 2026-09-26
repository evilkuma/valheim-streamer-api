using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Splatform;
using UnityEngine;

namespace ValheimStreamerApi
{
    public class SpawnApiController : ApiController<SpawnApiController.ActionMainData>
    {
        public class ActionMainData
        {
            [JsonProperty("playerName")] public string playerName { get; set; }
            [JsonProperty("prefabName")] public string prefabName { get; set; }
            [JsonProperty("amount")]     public int    amount     { get; set; }
            [JsonProperty("level")]      public int    level      { get; set; }
            [JsonProperty("pickup")]     public bool   pickup     { get; set; }
        }

        private class ChestItemData
        {
            [JsonProperty("name")]   public string name   { get; set; }
            [JsonProperty("amount")] public int    amount { get; set; }
        }

        private class RpcActionData
        {
            [JsonProperty("prefabName")] public string prefabName { get; set; }
            [JsonProperty("amount")]     public int    amount     { get; set; }
            [JsonProperty("level")]      public int    level      { get; set; }
            [JsonProperty("pickup")]     public bool   pickup     { get; set; }
        }

        private class RpcResponseData
        {
            [JsonProperty("status")] public string status { get; set; }
        }

        private class RpcActionChestData
        {
            [JsonProperty("chest")] public string          chest { get; set; }
            [JsonProperty("items")] public List<ChestItemData> items { get; set; }
        }

        private class RpcActionInvisibleEnemyData
        {
            [JsonProperty("name")] public string name { get; set; }
        }

        private class RpcActionSkeletonArmyData
        {
            [JsonProperty("prefabName")] public string prefabName { get; set; }
            [JsonProperty("amount")]     public int    amount     { get; set; }
            [JsonProperty("level")]      public int    level      { get; set; }
        }

        private class RpcActionFollowerData
        {
            [JsonProperty("prefabName")] public string prefabName { get; set; }
            [JsonProperty("level")]      public int    level      { get; set; }
        }

        private class RpcActionBerserkerSquadData
        {
            [JsonProperty("prefabName")] public string prefabName { get; set; }
            [JsonProperty("level")]      public int    level      { get; set; }
        }

        private class RpcActionBoarHerdData
        {
            [JsonProperty("level")] public int level { get; set; }
        }

        private class RpcActionTornadoData
        {
            [JsonProperty("items")] public List<ChestItemData> items { get; set; }
        }

        private struct TornadoPoolItem
        {
            public string name;
            public int    amount;
            public TornadoPoolItem(string name, int amount) { this.name = name; this.amount = amount; }
        }

        public SpawnApiController()
        {
            http = "/api/spawn";
            rpc  = "ValheimStreamerApi/api/spawn";

            RegisterHttpAction<PlayerActionData>("wooden-prison",    ActionWoodenPrison);
            RegisterHttpAction<PlayerActionData>("stone-prison",     ActionStonePrison);
            RegisterHttpAction<PlayerActionData>("golden-rain",      ActionGoldenRain);
            RegisterHttpAction<PlayerActionData>("starter-kit",      ActionStarterKit);
            RegisterHttpAction<PlayerActionData>("invisible-enemy",  ActionInvisibleEnemy);
            RegisterHttpAction<PlayerActionData>("skeleton-army",    ActionSkeletonArmy);
            RegisterHttpAction<PlayerActionData>("follower",          ActionFollower);
            RegisterHttpAction<PlayerActionData>("dragon-companion",  ActionDragonCompanion);
            RegisterHttpAction<PlayerActionData>("boar-herd",         ActionBoarHerd);
            RegisterHttpAction<PlayerActionData>("odin-gift",         ActionOdinGift);
            RegisterHttpAction<PlayerActionData>("berserker-squad",   ActionBerserkerSquad);
            RegisterHttpAction<PlayerActionData>("tornado-resources", ActionTornadoResources);
            RegisterHttpAction<PlayerActionData>("mead-rain",         ActionMeadRain);
            RegisterHttpAction<PlayerActionData>("moder-visit",       ActionModerVisit);
            RegisterHttpAction<PlayerActionData>("viking-festival",   ActionVikingFestival);

            RegisterRpcAction<RpcActionData>("main",                     Spawn);
            RegisterRpcAction<object>("wooden-prison",                   WoodenPrison);
            RegisterRpcAction<object>("stone-prison",                    StonePrison);
            RegisterRpcAction<object>("golden-rain",                     GoldenRain);
            RegisterRpcAction<RpcActionChestData>("chest",               Chest);
            RegisterRpcAction<RpcActionInvisibleEnemyData>("invisible-enemy", InvisibleEnemy);
            RegisterRpcAction<RpcActionSkeletonArmyData>("skeleton-army", SkeletonArmy);
            RegisterRpcAction<RpcActionFollowerData>("follower",          Follower);
            RegisterRpcAction<object>("dragon-companion",               DragonCompanion);
            RegisterRpcAction<RpcActionBoarHerdData>("boar-herd",      BoarHerd);
            RegisterRpcAction<RpcActionBerserkerSquadData>("berserker-squad", BerserkerSquad);
            RegisterRpcAction<RpcActionTornadoData>("tornado-resources",       TornadoResources);
            RegisterRpcAction<object>("mead-rain",                             MeadRain);
            RegisterRpcAction<object>("moder-visit",                           ModerVisit);
            RegisterRpcAction<object>("viking-festival",                       VikingFestival);
        }

        // === Server (HTTP) ===

        protected override async Task<object> Action(ActionMainData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "main",
                new RpcActionData
                {
                    prefabName = data.prefabName,
                    amount     = data.amount,
                    level      = data.level,
                    pickup     = data.pickup
                }
            );
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionWoodenPrison(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "wooden-prison", new {});
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionStonePrison(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "stone-prison", new {});
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionGoldenRain(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "golden-rain", new {});
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionStarterKit(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            string chest;
            List<ChestItemData> items;

            if (!ZoneSystem.instance.GetGlobalKey("defeated_eikthyr"))
            {
                chest = "piece_chest_wood";
                items = new List<ChestItemData>
                {
                    new ChestItemData{ name = "Wood",          amount = 100 },
                    new ChestItemData{ name = "Stone",         amount = 50  },
                    new ChestItemData{ name = "Flint",         amount = 25  },
                    new ChestItemData{ name = "LeatherScraps", amount = 20  },
                    new ChestItemData{ name = "Feathers",      amount = 15  },
                    new ChestItemData{ name = "Mushroom",      amount = 10  },
                    new ChestItemData{ name = "Raspberry",     amount = 20  },
                    new ChestItemData{ name = "Blueberries",   amount = 20  },
                };
            }
            else if (!ZoneSystem.instance.GetGlobalKey("defeated_gdking"))
            {
                chest = "piece_chest_wood";
                items = new List<ChestItemData>
                {
                    new ChestItemData{ name = "RoundLog",   amount = 40 },
                    new ChestItemData{ name = "Resin",      amount = 30 },
                    new ChestItemData{ name = "Coal",       amount = 20 },
                    new ChestItemData{ name = "CopperOre",  amount = 40 },
                    new ChestItemData{ name = "TinOre",     amount = 20 },
                    new ChestItemData{ name = "Honey",      amount = 10 },
                    new ChestItemData{ name = "Carrot",     amount = 15 },
                    new ChestItemData{ name = "CookedMeat", amount = 10 },
                };
            }
            else if (!ZoneSystem.instance.GetGlobalKey("defeated_bonemass"))
            {
                chest = "piece_chest";
                items = new List<ChestItemData>
                {
                    new ChestItemData{ name = "ElderBark",      amount = 30 },
                    new ChestItemData{ name = "IronScrap",      amount = 40 },
                    new ChestItemData{ name = "WitheredBone",   amount = 5  },
                    new ChestItemData{ name = "Guck",           amount = 10 },
                    new ChestItemData{ name = "Turnip",         amount = 15 },
                    new ChestItemData{ name = "CookedDeerMeat", amount = 10 },
                };
            }
            else if (!ZoneSystem.instance.GetGlobalKey("defeated_dragon"))
            {
                chest = "piece_chest";
                items = new List<ChestItemData>
                {
                    new ChestItemData{ name = "Obsidian",   amount = 30 },
                    new ChestItemData{ name = "SilverOre",  amount = 40 },
                    new ChestItemData{ name = "WolfPelt",   amount = 15 },
                    new ChestItemData{ name = "WolfFang",   amount = 10 },
                    new ChestItemData{ name = "Onion",      amount = 20 },
                    new ChestItemData{ name = "FreezeGland", amount = 5 },
                };
            }
            else
            {
                chest = "piece_chest_blackmetal";
                items = new List<ChestItemData>
                {
                    new ChestItemData{ name = "BlackMetalScrap", amount = 40 },
                    new ChestItemData{ name = "LinenThread",     amount = 20 },
                    new ChestItemData{ name = "Tar",             amount = 15 },
                    new ChestItemData{ name = "Resin",           amount = 20 },
                    new ChestItemData{ name = "Flax",            amount = 30 },
                    new ChestItemData{ name = "Barley",          amount = 30 },
                    new ChestItemData{ name = "CloudBerry",      amount = 20 },
                };
            }

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "chest",
                new RpcActionChestData{ chest = chest, items = items }
            );
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionInvisibleEnemy(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            string[][] mobsByTier =
            {
                new[] { "Greydwarf_Elite", "Greydwarf_Shaman"      },
                new[] { "Troll", "Greydwarf_Elite"                 },
                new[] { "Draugr_Elite", "BlobElite", "Abomination" },
                new[] { "Fenring", "StoneGolem", "Drake"           },
                new[] { "FulingBerserker", "Deathsquito", "Lox"   },
            };

            int tier = GetProgressionTier();

            string[] pool = mobsByTier[tier];
            string prefabName = pool[Random.Range(0, pool.Length)];

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "invisible-enemy",
                new RpcActionInvisibleEnemyData{ name = prefabName }
            );
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionSkeletonArmy(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var tiers = new[]
            {
                (prefab: "Skeleton",        level: 1, min: 5, max: 6),
                (prefab: "Skeleton",        level: 2, min: 5, max: 7),
                (prefab: "Skeleton_Poison", level: 2, min: 6, max: 8),
                (prefab: "Skeleton_Poison", level: 3, min: 7, max: 9),
                (prefab: "Skeleton_Poison", level: 3, min: 8, max: 10),
            };

            int tier = GetProgressionTier();

            var t = tiers[tier];
            int amount = Random.Range(t.min, t.max + 1);

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "skeleton-army",
                new RpcActionSkeletonArmyData { prefabName = t.prefab, amount = amount, level = t.level }
            );
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionFollower(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var tiers = new[]
            {
                (prefab: "Draugr",       level: 1),
                (prefab: "Draugr",       level: 2),
                (prefab: "Draugr_Elite", level: 2),
                (prefab: "Draugr_Elite", level: 3),
                (prefab: "Draugr_Elite", level: 3),
            };

            int tier = GetProgressionTier();

            var t = tiers[tier];

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "follower",
                new RpcActionFollowerData { prefabName = "StreamerApi.Follower", level = t.level }
            );
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionDragonCompanion(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "dragon-companion", new {});
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionBoarHerd(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            int tier = GetProgressionTier();

            int[] levels = { 1, 1, 2, 2, 3 };

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "boar-herd",
                new RpcActionBoarHerdData { level = levels[tier] });
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private static readonly string[][] ArmorTiers =
        {
            new[] { "HelmetLeather",       "ArmorLeatherChest",       "ArmorLeatherLegs",      "CapeDeerHide"  }, // 0 — старт
            new[] { "HelmetTrollLeather",  "ArmorTrollLeatherChest",  "ArmorTrollLeatherLegs", "CapeTrollHide" }, // 1 — Эйктюр
            new[] { "HelmetBronze",        "ArmorBronzeChest",        "ArmorBronzeLegs",       "CapeDeerHide"  }, // 2 — Древний
            new[] { "HelmetIron",          "ArmorIronChest",          "ArmorIronLegs",         "CapeWolf"      }, // 3 — Болотник
            new[] { "HelmetDrake",         "ArmorWolfChest",          "ArmorWolfLegs",         "CapeWolf"      }, // 4 — Модер
            new[] { "HelmetPadded",        "ArmorPaddedCuirass",      "ArmorPaddedGreaves",    "CapeLinen"     }, // 5 — Яглут
            new[] { "HelmetCarapace",      "ArmorCarapaceChest",      "ArmorCarapaceLegs",     "CapeFeather"   }, // 6 — Королева
        };

        private async Task<object> ActionOdinGift(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            int tier = GetProgressionTier(6);

            string[] chests = {
                "piece_chest_wood", "piece_chest_wood", "piece_chest",
                "piece_chest", "piece_chest_blackmetal",
                "piece_chest_blackmetal", "piece_chest_blackmetal",
            };

            var items = new List<ChestItemData>();
            foreach (var name in ArmorTiers[tier])
                items.Add(new ChestItemData { name = name, amount = 1 });

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "chest",
                new RpcActionChestData { chest = chests[tier], items = items });
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionBerserkerSquad(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var tiers = new[]
            {
                (prefab: "Greyling",         level: 1),
                (prefab: "Greydwarf",        level: 2),
                (prefab: "Greydwarf_Elite",  level: 2),
                (prefab: "Greydwarf_Elite",  level: 3),
                (prefab: "Fuling",           level: 2),
                (prefab: "FulingBerserker",  level: 3),
            };

            int tier = GetProgressionTier(5);

            var t = tiers[tier];

            var squadData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "berserker-squad",
                new RpcActionBerserkerSquadData { prefabName = t.prefab, level = t.level }
            );
            return JsonParser.Parse<RpcResponseData>(squadData);
        }

        private async Task<object> ActionModerVisit(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "moder-visit", new {});
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionMeadRain(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "mead-rain", new {});
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionTornadoResources(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var pools = new TornadoPoolItem[][]
            {
                // Тир 0: до Эйктюра
                new[] {
                    new TornadoPoolItem("Coins", 200),      new TornadoPoolItem("Amber", 10),
                    new TornadoPoolItem("Ruby", 4),          new TornadoPoolItem("Honey", 25),
                    new TornadoPoolItem("Mushroom", 30),     new TornadoPoolItem("Feathers", 50),
                    new TornadoPoolItem("BoneFragments", 30),new TornadoPoolItem("TrophyBoar", 5),
                    new TornadoPoolItem("SpearFlint", 1),    new TornadoPoolItem("AxeFlint", 1),
                    new TornadoPoolItem("ShieldWood", 1),    new TornadoPoolItem("HelmetLeather", 1),
                },
                // Тир 1: после Эйктюра
                new[] {
                    new TornadoPoolItem("Coins", 300),       new TornadoPoolItem("Ruby", 8),
                    new TornadoPoolItem("AmberPearl", 6),    new TornadoPoolItem("CopperOre", 60),
                    new TornadoPoolItem("FineWood", 40),     new TornadoPoolItem("HardAntler", 4),
                    new TornadoPoolItem("TrophyEikthyr", 1), new TornadoPoolItem("Resin", 40),
                    new TornadoPoolItem("SwordBronze", 1),   new TornadoPoolItem("AtgeirBronze", 1),
                    new TornadoPoolItem("ShieldBronzeBuckler", 1), new TornadoPoolItem("ArmorBronzeChest", 1),
                },
                // Тир 2: после Старейшины
                new[] {
                    new TornadoPoolItem("Coins", 400),       new TornadoPoolItem("Ruby", 12),
                    new TornadoPoolItem("Amber", 20),        new TornadoPoolItem("IronScrap", 60),
                    new TornadoPoolItem("ElderBark", 50),    new TornadoPoolItem("WitheredBone", 12),
                    new TornadoPoolItem("AncientSeed", 4),   new TornadoPoolItem("Guck", 15),
                    new TornadoPoolItem("SwordIron", 2),     new TornadoPoolItem("AtgeirIron", 2),
                    new TornadoPoolItem("ShieldIronSquare", 2), new TornadoPoolItem("ArmorIronChest", 2),
                },
                // Тир 3: после Бонемасса
                new[] {
                    new TornadoPoolItem("Coins", 500),       new TornadoPoolItem("Ruby", 15),
                    new TornadoPoolItem("AmberPearl", 12),   new TornadoPoolItem("SilverOre", 50),
                    new TornadoPoolItem("WolfPelt", 20),     new TornadoPoolItem("WolfFang", 12),
                    new TornadoPoolItem("FreezeGland", 8),   new TornadoPoolItem("TrophyBonemass", 1),
                    new TornadoPoolItem("SwordSilver", 2),   new TornadoPoolItem("MaceSilver", 2),
                    new TornadoPoolItem("ArmorWolfChest", 2),new TornadoPoolItem("CapeLox", 2),
                },
                // Тир 4: после Модер
                new[] {
                    new TornadoPoolItem("Coins", 600),          new TornadoPoolItem("Ruby", 20),
                    new TornadoPoolItem("AmberPearl", 15),      new TornadoPoolItem("BlackMetalScrap", 50),
                    new TornadoPoolItem("LinenThread", 30),     new TornadoPoolItem("Flax", 50),
                    new TornadoPoolItem("DragonTear", 4),       new TornadoPoolItem("TrophyDragonQueen", 1),
                    new TornadoPoolItem("SwordBlackmetal", 3),  new TornadoPoolItem("AtgeirBlackmetal", 3),
                    new TornadoPoolItem("ArmorWolfChest", 3), new TornadoPoolItem("ShieldBlackmetalTower", 3),
                },
                // Тир 5: после Ягглюта
                new[] {
                    new TornadoPoolItem("Coins", 800),          new TornadoPoolItem("Ruby", 25),
                    new TornadoPoolItem("AmberPearl", 20),      new TornadoPoolItem("BlackMetalScrap", 70),
                    new TornadoPoolItem("LinenThread", 50),     new TornadoPoolItem("YmirRemains", 5),
                    new TornadoPoolItem("TrophyGoblinKing", 1), new TornadoPoolItem("JuteRed", 15),
                    new TornadoPoolItem("SwordMistwalker", 3),       new TornadoPoolItem("StaffFireball", 3),
                    new TornadoPoolItem("HelmetCarapace", 3),new TornadoPoolItem("ShieldCarapace", 3),
                },
            };

            int tier = GetProgressionTier(5);

            int pickCount = Random.Range(6, 9);
            List<ChestItemData> selected = ShuffleAndPick(pools[tier], pickCount);

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "tornado-resources",
                new RpcActionTornadoData { items = selected }
            );
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private async Task<object> ActionVikingFestival(PlayerActionData data)
        {
            var targetPeer = RpcManager.FindPlayerByName(data.playerName);
            if (targetPeer == null) return new { error = "no player peer" };

            var zData = await RpcManager.SendMessageAsync(rpc, targetPeer.m_uid, "viking-festival", new {});
            return JsonParser.Parse<RpcResponseData>(zData);
        }

        private object VikingFestival(object _data)
        {
            Player player = Player.m_localPlayer;
            if (player == null) return new { status = "not a player" };

            Vector3 forward  = Vector3.Scale(player.transform.forward, new Vector3(1f, 0f, 1f)).normalized;
            Vector3 castFrom = player.transform.position + forward * 15f + Vector3.up * 50f;
            Vector3 center   = Physics.Raycast(castFrom, Vector3.down, out RaycastHit hit, 200f)
                ? hit.point
                : player.transform.position + forward * 15f;

            var coordinator = new GameObject("VikingParty");
            coordinator.transform.position = center;
            coordinator.AddComponent<VikingPartyBehaviour>().Init(center, player);

            return new { status = "ok" };
        }

        private object ModerVisit(object _data)
        {
            Player player = Player.m_localPlayer;
            if (player == null) return new { status = "not a player" };

            GameObject prefab = ZNetScene.instance.GetPrefab("StreamerApi.ModerVisit");
            if (!prefab) return new { status = "Prefab not found: StreamerApi.ModerVisit" };

            // Spawn close overhead so AI engages immediately with natural animations
            Vector3 pos = player.transform.position + new Vector3(10f, 20f, 15f);
            GameObject go = GameObject.Instantiate(prefab, pos, Quaternion.identity);
            go.GetComponent<ModerVisitBehaviour>()?.Init(player);

            return new { status = "ok" };
        }

        private object MeadRain(object _data)
        {
            Player player = Player.m_localPlayer;
            if (player == null) return new { status = "not a player" };
            player.StartCoroutine(MeadRainRoutine(player));
            return new { status = "ok" };
        }

        private static IEnumerator MeadRainRoutine(Player player)
        {
            const int   count    = 20;
            const float interval = 0.25f;
            const float spread   = 3f;
            const float height   = 20f;

            GameObject meadPrefab = ZNetScene.instance.GetPrefab("MeadStaminaMedium");
            if (!meadPrefab) yield break;

            float staminaChunk = player.GetMaxStamina() / count;

            player.StartCoroutine(MeadAuraRoutine(player, count * interval + 1f));

            for (int i = 0; i < count; i++)
            {
                if (player == null) yield break;

                Vector2 rnd       = Random.insideUnitCircle * spread;
                Vector3 groundPos = player.transform.position + new Vector3(rnd.x, 0f, rnd.y);
                Vector3 spawnPos  = groundPos + Vector3.up * height;

                GameObject go = Object.Instantiate(meadPrefab, spawnPos, Quaternion.identity);

                var trail = go.AddComponent<TrailRenderer>();
                trail.time       = 1.5f;
                trail.startWidth = 0.08f;
                trail.endWidth   = 0f;
                trail.startColor = new Color(1f, 0.75f, 0.1f, 1f);
                trail.endColor   = new Color(1f, 0.5f,  0f,   0f);
                var partRenderer = ZNetScene.instance.GetPrefab("vfx_Potion_stamina_medium")
                    ?.GetComponentInChildren<Renderer>(true);
                if (partRenderer != null) trail.material = partRenderer.sharedMaterial;

                player.StartCoroutine(MeadLandingRoutine(go, groundPos, staminaChunk));

                yield return new WaitForSeconds(interval);
            }
        }

        private static IEnumerator MeadAuraRoutine(Player player, float duration)
        {
            GameObject vfxPrefab = ZNetScene.instance.GetPrefab("vfx_Potion_stamina_medium");
            float elapsed = 0f;
            while (elapsed < duration && player != null)
            {
                if (vfxPrefab != null)
                    Object.Instantiate(vfxPrefab, player.transform.position + Vector3.up, Quaternion.identity);
                yield return new WaitForSeconds(0.4f);
                elapsed += 0.4f;
            }
        }

        private static IEnumerator MeadLandingRoutine(GameObject mead, Vector3 groundPos, float staminaChunk)
        {
            float targetY  = groundPos.y + 0.5f;
            float timeout  = 6f;
            float elapsed  = 0f;

            while (mead != null && elapsed < timeout)
            {
                if (mead.transform.position.y <= targetY) break;
                elapsed += Time.deltaTime;
                yield return null;
            }

            GameObject fx = ZNetScene.instance?.GetPrefab("vfx_Potion_stamina_medium");
            if (fx != null) Object.Instantiate(fx, groundPos, Quaternion.identity);

            Player player = Player.m_localPlayer;
            if (player != null)
                player.AddStamina(staminaChunk);
        }

        private static int GetProgressionTier(int maxTier = 4)
        {
            int tier = 0;
            if (ZoneSystem.instance.GetGlobalKey("defeated_eikthyr"))                     tier = 1;
            if (ZoneSystem.instance.GetGlobalKey("defeated_gdking"))                      tier = 2;
            if (ZoneSystem.instance.GetGlobalKey("defeated_bonemass"))                    tier = 3;
            if (ZoneSystem.instance.GetGlobalKey("defeated_dragon"))                      tier = 4;
            if (maxTier >= 5 && ZoneSystem.instance.GetGlobalKey("defeated_goblinking")) tier = 5;
            if (maxTier >= 6 && ZoneSystem.instance.GetGlobalKey("defeated_queen"))      tier = 6;
            return tier;
        }

        private static List<ChestItemData> ShuffleAndPick(TornadoPoolItem[] pool, int pickCount)
        {
            var arr = (TornadoPoolItem[])pool.Clone();
            for (int i = arr.Length - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                TornadoPoolItem tmp = arr[i]; arr[i] = arr[j]; arr[j] = tmp;
            }
            var result = new List<ChestItemData>();
            int count = Mathf.Min(pickCount, arr.Length);
            for (int k = 0; k < count; k++)
                result.Add(new ChestItemData { name = arr[k].name, amount = arr[k].amount });
            return result;
        }

        // === Client (RPC) ===

        private object Spawn(RpcActionData data)
        {
            Log.LogInfo($"Получили запрос на спавн {data.prefabName}");
            var status = SpawnPrefab(data.prefabName, data.amount, data.level, data.pickup);
            return new { status };
        }

        private object WoodenPrison(object _data)
        {
            string prefabName = "Beech1";
            int count = 10;
            float radius = 2.5f;

            GameObject prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (!prefab) return new { status = $"Prefab not found: {prefabName}" };

            Player player = Player.m_localPlayer;
            Vector3 center = player.transform.position;

            for (int i = 0; i < count; i++)
            {
                float angle = 2 * Mathf.PI * i / count;
                Vector3 position = new Vector3(
                    center.x + radius * Mathf.Cos(angle),
                    center.y,
                    center.z + radius * Mathf.Sin(angle)
                );
                Quaternion rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
                GameObject.Instantiate(prefab, position, rotation);
            }

            return new { status = "ok" };
        }

        private object StonePrison(object _data)
        {
            const string wallPrefabName = "stone_wall_2x1";
            const int wallCount = 10;
            const int layers = 3;
            const float wallWidth = 2f;
            const float wallHeight = 1f;

            float radius = wallCount * wallWidth / (2 * Mathf.PI);

            GameObject prefab = ZNetScene.instance.GetPrefab(wallPrefabName);
            if (!prefab) return new { status = $"Prefab not found: {wallPrefabName}" };

            Player player = Player.m_localPlayer;
            Vector3 center = player.transform.position;

            for (int layer = 0; layer < layers; layer++)
            {
                float y = center.y + layer * wallHeight;

                for (int i = 0; i < wallCount; i++)
                {
                    float angle = 2 * Mathf.PI * i / wallCount;

                    Vector3 position = new Vector3(
                        center.x + radius * Mathf.Cos(angle),
                        y,
                        center.z + radius * Mathf.Sin(angle)
                    );

                    Quaternion rotation = Quaternion.Euler(0, angle * Mathf.Rad2Deg + 90f, 0);

                    GameObject go = GameObject.Instantiate(prefab, position, rotation);
                    go.GetComponent<Piece>()?.SetCreator(player.GetPlayerID(), PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);
                }
            }

            return new { status = "ok" };
        }

        private object GoldenRain(object _data)
        {
            Player.m_localPlayer.StartCoroutine(CoinRainRoutine());
            return new { status = "ok" };
        }

        private object Chest(RpcActionChestData data)
        {
            Player player = Player.m_localPlayer;

            GameObject prefab = ZNetScene.instance.GetPrefab(data.chest);
            if (!prefab) return new { status = $"Prefab not found: {data.chest}" };

            Vector3 position = player.transform.position + player.transform.forward * 2f;
            GameObject go = GameObject.Instantiate(prefab, position, Quaternion.identity);

            go.GetComponent<Piece>()?.SetCreator(player.GetPlayerID(), PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);

            Container container = go.GetComponent<Container>();
            if (container != null)
            {
                Inventory inventory = container.GetInventory();
                foreach (var item in data.items)
                    inventory.AddItem(item.name, item.amount, 1, 0, 0L, "", false);
            }

            return new { status = "ok" };
        }

        private object InvisibleEnemy(RpcActionInvisibleEnemyData data)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(data.name);
            if (!prefab) return new { status = $"Prefab not found: {data.name}" };

            Player player = Player.m_localPlayer;
            Vector3 position = player.transform.position + player.transform.forward * 5f;

            GameObject go = GameObject.Instantiate(prefab, position, Quaternion.identity);
            go.GetComponent<Character>()?.SetLevel(2);
            go.AddComponent<InvisibleEnemyBehaviour>();

            return new { status = "ok" };
        }

        private object SkeletonArmy(RpcActionSkeletonArmyData data)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(data.prefabName);
            if (!prefab) return new { status = $"Prefab not found: {data.prefabName}" };

            Player player = Player.m_localPlayer;
            Vector3 center = player.transform.position;
            const float radius = 4f;

            for (int i = 0; i < data.amount; i++)
            {
                float angle = 2 * Mathf.PI * i / data.amount;
                Vector3 position = new Vector3(
                    center.x + radius * Mathf.Cos(angle),
                    center.y,
                    center.z + radius * Mathf.Sin(angle)
                );
                GameObject go = GameObject.Instantiate(prefab, position, Quaternion.identity);
                go.GetComponent<Character>()?.SetLevel(data.level);
            }

            return new { status = "ok" };
        }

        private object Follower(RpcActionFollowerData data)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab("StreamerApi.Follower");
            if (!prefab) return new { status = $"Prefab not found: StreamerApi.Follower" };

            Player player = Player.m_localPlayer;
            Vector3 position = player.transform.position + player.transform.forward * 3f;

            GameObject go = GameObject.Instantiate(prefab, position, Quaternion.identity);

            return new { status = "ok" };
        }

        private object DragonCompanion(object _data)
        {
            Player player = Player.m_localPlayer;
            if (player == null) return new { status = "not a player" };

            GameObject prefab = ZNetScene.instance.GetPrefab("StreamerApi.DragonCompanion");
            if (!prefab) return new { status = "Prefab not found: StreamerApi.DragonCompanion" };

            Vector3 pos = player.transform.position + player.transform.forward * 5f;
            GameObject go = GameObject.Instantiate(prefab, pos, Quaternion.identity);
            go.GetComponent<DragonCompanionBehaviour>()?.Init(player);

            return new { status = "ok" };
        }

        private object BoarHerd(RpcActionBoarHerdData data)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab("Boar");
            if (!prefab) return new { status = "Prefab not found: Boar" };

            Player player = Player.m_localPlayer;
            if (player == null) return new { status = "not a player" };

            const int   count = 15;
            var targetField = typeof(MonsterAI).GetField("m_targetCreature",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            for (int i = 0; i < count; i++)
            {
                float angle    = 2f * Mathf.PI * i / count;
                float distance = Random.Range(6f, 12f);
                Vector3 pos    = player.transform.position
                               + new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);

                GameObject go = GameObject.Instantiate(prefab, pos, Quaternion.identity);
                go.GetComponent<Character>()?.SetLevel(data.level);
                go.GetComponent<BaseAI>()?.Alert();
                MonsterAI monsterAI = go.GetComponent<MonsterAI>();
                if (monsterAI != null)
                    targetField?.SetValue(monsterAI, player);
            }

            return new { status = "ok", count, level = data.level };
        }

        private object BerserkerSquad(RpcActionBerserkerSquadData data)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(data.prefabName);
            if (!prefab) return new { status = $"Prefab not found: {data.prefabName}" };

            Player player = Player.m_localPlayer;
            const int count = 3;

            for (int i = 0; i < count; i++)
            {
                float angle = 2f * Mathf.PI * i / count;
                float distance = Random.Range(8f, 12f);
                Vector3 position = new Vector3(
                    player.transform.position.x + distance * Mathf.Cos(angle),
                    player.transform.position.y,
                    player.transform.position.z + distance * Mathf.Sin(angle)
                );

                GameObject go = GameObject.Instantiate(prefab, position, Quaternion.identity);
                go.GetComponent<Character>()?.SetLevel(data.level);
                go.GetComponent<BaseAI>()?.Alert();
                MonsterAI monsterAI = go.GetComponent<MonsterAI>();
                if (monsterAI != null)
                    typeof(MonsterAI)
                        .GetField("m_targetCreature", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                        ?.SetValue(monsterAI, player);
            }

            return new { status = "ok" };
        }

        private object TornadoResources(RpcActionTornadoData data)
        {
            Player.m_localPlayer.StartCoroutine(TornadoRoutine(data.items));
            return new { status = "ok" };
        }

        private static IEnumerator TornadoRoutine(List<ChestItemData> items)
        {
            Player player = Player.m_localPlayer;
            if (player == null) yield break;

            // Собираем задания: stackable дробим на стаки по smallStackSize
            const int smallStackSize = 15;
            var jobs = new List<(GameObject prefab, int stack, int quality)>();
            foreach (var item in items)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(item.name);
                if (!prefab) continue;
                ItemDrop itemDrop = prefab.GetComponent<ItemDrop>();
                if (itemDrop == null) continue;

                if (itemDrop.m_itemData.IsEquipable())
                {
                    jobs.Add((prefab, 1, item.amount));
                }
                else
                {
                    int stackSize = Mathf.Min(smallStackSize, Mathf.Max(1, itemDrop.m_itemData.m_shared.m_maxStackSize));
                    int remaining = item.amount;
                    while (remaining > 0)
                    {
                        int thisStack = Mathf.Min(stackSize, remaining);
                        jobs.Add((prefab, thisStack, 1));
                        remaining -= thisStack;
                    }
                }
            }

            int total = jobs.Count;
            if (total == 0) yield break;

            const float spawnInterval  = 0.025f;
            const float orbitRadius    = 3.5f;
            const float helixTurns     = 3f;    // оборотов вдоль высоты спирали
            const float initialSpread  = 4f;    // начальная высота вихря (м)
            const float angularSpeed   = 3f * Mathf.PI; // ~1.5 об/сек
            const float riseSpeed      = 1.8f;
            const float orbitDuration  = 4f;

            // Фаза 1: спавн по спирали — каждый предмет своя высота и угол
            var spawned = new List<(GameObject go, Rigidbody rb, float phase, float hOffset)>(total);
            for (int i = 0; i < total; i++)
            {
                player = Player.m_localPlayer;
                if (player == null) yield break;

                var (prefab, stack, quality) = jobs[i];

                // Угол и высота по спирали — создаёт 3D вихрь
                float t      = (float)i / total;
                float phase  = 2f * Mathf.PI * helixTurns * t;
                float hOffset = initialSpread * t;

                Vector3 pos = player.transform.position + new Vector3(
                    orbitRadius * Mathf.Cos(phase), hOffset, orbitRadius * Mathf.Sin(phase)
                );

                GameObject go = GameObject.Instantiate(prefab, pos, Quaternion.identity);

                ItemDrop drop = go.GetComponent<ItemDrop>();
                if (drop != null)
                {
                    drop.m_itemData.m_stack = stack;
                    if (quality > 1)
                    {
                        drop.m_itemData.m_quality    = quality;
                        drop.m_itemData.m_durability = drop.m_itemData.GetMaxDurability();
                    }
                }

                Rigidbody rb = go.GetComponent<Rigidbody>();
                if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }

                spawned.Add((go, rb, phase, hOffset));
                yield return new WaitForSeconds(spawnInterval);
            }

            // Фаза 2: вихрь поднимается — каждый предмет сохраняет свой вертикальный слой
            float elapsed = 0f;
            while (elapsed < orbitDuration)
            {
                player = Player.m_localPlayer;
                if (player == null) break;

                float angle = elapsed * angularSpeed;

                foreach (var entry in spawned)
                {
                    if (entry.go == null) continue;
                    float phi    = angle + entry.phase;
                    float height = entry.hOffset + elapsed * riseSpeed;
                    entry.go.transform.position = player.transform.position + new Vector3(
                        orbitRadius * Mathf.Cos(phi), height, orbitRadius * Mathf.Sin(phi)
                    );
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            // Фаза 3: выброс — каждый предмет летит по своей траектории
            float finalAngle = elapsed * angularSpeed;
            foreach (var entry in spawned)
            {
                if (entry.go == null || entry.rb == null) continue;

                entry.rb.isKinematic = false;
                entry.rb.useGravity  = true;

                float phi    = finalAngle + entry.phase;
                Vector3 rad  = new Vector3(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
                Vector3 tang = new Vector3(-Mathf.Sin(phi), 0f, Mathf.Cos(phi));
                entry.rb.linearVelocity = rad * 8f + tang * 4f + Vector3.up * 3f;
            }
        }

        private static IEnumerator CoinRainRoutine()
        {
            const string prefabName = "Coins";
            const int iterations = 20;
            const int stackSize = 25;
            const float interval = 0.15f;
            const float spawnHeight = 13f;
            const float spreadRadius = 2.5f;

            GameObject prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (prefab == null) yield break;

            for (int i = 0; i < iterations; i++)
            {
                Player player = Player.m_localPlayer;
                if (player == null) yield break;

                Vector2 spread = Random.insideUnitCircle * spreadRadius;
                Vector3 position = new Vector3(
                    player.transform.position.x + spread.x,
                    player.transform.position.y + spawnHeight,
                    player.transform.position.z + spread.y
                );

                GameObject go = GameObject.Instantiate(prefab, position, Quaternion.identity);

                ItemDrop itemDrop = go.GetComponent<ItemDrop>();
                if (itemDrop != null)
                    itemDrop.m_itemData.m_stack = stackSize;

                Rigidbody rb = go.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    Vector2 impulse = Random.insideUnitCircle * 2f;
                    rb.linearVelocity = new Vector3(impulse.x, 0f, impulse.y);
                }

                yield return new WaitForSeconds(interval);
            }
        }

        private static string SpawnPrefab(string prefabName, int amount, int level, bool pickup)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (!prefab) return "Not find prefab";

            if (prefab.GetComponent<Character>())
                return SpawnCharacter(prefab, amount, level);

            if (prefab.GetComponent<ItemDrop>())
                return SpawnItem(prefab, amount, level, pickup);

            SpawnItem(false, prefab);
            return "ok";
        }

        private static string SpawnCharacter(GameObject prefab, int amount, int level)
        {
            Player player = Player.m_localPlayer;
            Vector3 position = player.transform.position + player.transform.forward * 2f + Vector3.up;

            for (int i = 0; i < amount; i++)
            {
                GameObject spawnedChar = GameObject.Instantiate(prefab, position, Quaternion.identity);
                spawnedChar.GetComponent<Character>()?.SetLevel(level);
            }

            return "ok";
        }

        private static string SpawnItem(GameObject prefab, int amount, int level, bool pickup)
        {
            ItemDrop itemPrefab = prefab.GetComponent<ItemDrop>();

            if (itemPrefab.m_itemData.IsEquipable())
            {
                itemPrefab.m_itemData.m_quality = level;
                itemPrefab.m_itemData.m_durability = itemPrefab.m_itemData.GetMaxDurability();

                for (int i = 0; i < amount; i++)
                    SpawnItem(pickup, prefab);
            }
            else
            {
                int maxStack = itemPrefab.m_itemData.m_shared.m_maxStackSize;
                if (maxStack < 1) maxStack = 1;

                itemPrefab.m_itemData.m_stack = maxStack;
                int stacksCount = amount / maxStack;
                int lastStack = amount % maxStack;

                for (int i = 0; i < stacksCount; i++)
                    SpawnItem(pickup, prefab);

                if (lastStack != 0)
                {
                    itemPrefab.m_itemData.m_stack = lastStack;
                    SpawnItem(pickup, prefab);
                }
            }

            itemPrefab.m_itemData.m_stack = 1;
            itemPrefab.m_itemData.m_quality = 1;

            return "ok";
        }

        private static GameObject SpawnItem(bool pickup, GameObject prefab)
        {
            Player player = Player.m_localPlayer;

            if (pickup)
            {
                player.PickupPrefab(prefab);
                return null;
            }

            return GameObject.Instantiate(
                prefab,
                player.transform.position + player.transform.forward * 2f + Vector3.up,
                Quaternion.identity
            );
        }
    }
}
