using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Splatform;
using UnityEngine;
using ValheimStreamerApi.Core;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi.Actions
{
    public sealed class SpawnActions : ActionModule
    {
        public override string Category => "spawn";

        public sealed class PrefabArgs
        {
            [JsonProperty("prefab")] [Param("Имя префаба (предмет, существо или объект)", Required = true)]
            public string Prefab { get; set; }

            [JsonProperty("amount")] [Param("Количество (для предметов — штук, для существ — особей)", Min = 1, Max = 10000)]
            public int Amount { get; set; } = 1;

            [JsonProperty("level")] [Param("Уровень существа (1–10) или качество предмета (до максимума предмета)", Min = 1, Max = 10)]
            public int Level { get; set; } = 1;

            [JsonProperty("pickup")] [Param("Предметы сразу в инвентарь (что не влезло — к ногам)")]
            public bool Pickup { get; set; } = true;
        }

        public override void Register(ActionRegistry.Builder actions)
        {
            actions.Client<PrefabArgs>("prefab", SpawnPrefab)
                .WithTitle("Спавн префаба (режим разработчика)")
                .WithDescription("Спавн любого префаба по имени. Работает только при включённом [Developer] DeveloperMode.");

            actions.Client<NoArgs>("wooden-prison", WoodenPrison)
                .WithTitle("Деревянная тюрьма").WithDescription("Кольцо буков вокруг игрока.")
                .WithImpact(ActionImpact.Bad).ForRoulette().WithCooldown(30);
            actions.Client<NoArgs>("stone-prison", StonePrison)
                .WithTitle("Каменная тюрьма").WithDescription("Каменные стены в три яруса вокруг игрока.")
                .WithImpact(ActionImpact.Bad).ForRoulette().WithCooldown(30);
            actions.Client<NoArgs>("golden-rain", GoldenRain)
                .WithTitle("Золотой дождь").WithDescription("С неба падают монеты (20 × 25).")
                .WithImpact(ActionImpact.Good).ForRoulette();
            actions.Client<NoArgs>("starter-kit", StarterKit)
                .WithTitle("Набор выживания").WithDescription("Сундук с ресурсами по прогрессу мира.")
                .WithImpact(ActionImpact.Good).ForRoulette();
            actions.Client<NoArgs>("odin-gift", OdinGift)
                .WithTitle("Дар Одина").WithDescription("Сундук с комплектом брони по прогрессу мира.")
                .WithImpact(ActionImpact.Good).ForRoulette();
            actions.Client<NoArgs>("tornado-resources", TornadoResources)
                .WithTitle("Вихрь ресурсов").WithDescription("Вихрь из ценных предметов кружит вокруг игрока и разлетается.")
                .WithImpact(ActionImpact.Good).ForRoulette();
            actions.Client<NoArgs>("mead-rain", MeadRain)
                .WithTitle("Медовый дождь").WithDescription("С неба падают медовухи выносливости, каждая восстанавливает часть выносливости.")
                .WithImpact(ActionImpact.Good).ForRoulette();

            actions.Client<NoArgs>("invisible-enemy", InvisibleEnemy)
                .WithTitle("Невидимый враг").WithDescription("Рядом появляется почти невидимый монстр по прогрессу мира.")
                .WithImpact(ActionImpact.Bad).ForRoulette().WithCooldown(30);
            actions.Client<NoArgs>("skeleton-army", SkeletonArmy)
                .WithTitle("Армия скелетов").WithDescription("Кольцо скелетов вокруг игрока.")
                .WithImpact(ActionImpact.Bad).ForRoulette().WithCooldown(30);
            actions.Client<NoArgs>("boar-herd", BoarHerd)
                .WithTitle("Стадо кабанов").WithDescription("15 разъярённых кабанов.")
                .WithImpact(ActionImpact.Bad).ForRoulette().WithCooldown(30);
            actions.Client<NoArgs>("berserker-squad", BerserkerSquad)
                .WithTitle("Отряд берсерков").WithDescription("Три агрессивных врага по прогрессу мира.")
                .WithImpact(ActionImpact.Bad).ForRoulette().WithCooldown(30);
            actions.Client<NoArgs>("moder-visit", ModerVisit)
                .WithTitle("Визит Модер").WithDescription("Модер атакует 20 секунд, затем улетает. Добычи нет.")
                .WithImpact(ActionImpact.Bad).ForRoulette().WithCooldown(120);

            actions.Client<NoArgs>("follower", Follower)
                .WithTitle("Последователь").WithDescription("Викинг-спутник Ульф с инвентарём, следует за игроком.")
                .WithImpact(ActionImpact.Good).ForRoulette();
            actions.Client<NoArgs>("dragon-companion", DragonCompanion)
                .WithTitle("Дракон-спутник").WithDescription("Дружественный дракончик на 5 минут.")
                .WithImpact(ActionImpact.Good).ForRoulette().WithCooldown(60);
            actions.Client<NoArgs>("viking-festival", VikingFestivalAction).WithTimeout(10)
                .WithTitle("Праздник викингов").WithDescription(
                    "Площадка с костром, столом с едой и танцующими викингами (NPC уходят через минуту, " +
                    "постройки остаются). Если рядом нет свободного места — no_space. Экспериментально.")
                .WithImpact(ActionImpact.Chaos).ForRoulette().WithCooldown(120);
        }

        // ── Произвольный спавн ──────────────────────────────────────────────

        private static object SpawnPrefab(ActionContext ctx, PrefabArgs args)
        {
            if (!ctx.Config.DeveloperMode.Value)
                throw new ApiException(ErrorCodes.Forbidden, "spawn/prefab доступен только в режиме разработчика ([Developer] DeveloperMode)");

            var prefab = ZNetScene.instance.GetPrefab(args.Prefab);
            if (prefab == null)
                throw new ApiException(ErrorCodes.BadRequest, $"Префаб {args.Prefab} не найден");

            var player = ctx.Player;
            var drop = prefab.GetComponent<ItemDrop>();
            if (drop != null)
            {
                int maxQuality = Mathf.Max(1, drop.m_itemData.m_shared.m_maxQuality);
                if (args.Level > maxQuality)
                    throw new ApiException(ErrorCodes.LimitExceeded, $"Максимальное качество {args.Prefab}: {maxQuality}");
                Spawner.RequireStackCount(ctx, Spawner.CountStacks(prefab, args.Amount));
                var r = Spawner.Give(player, prefab, args.Amount, args.Level, args.Pickup);
                return new { kind = "item", stacks = r.Stacks, toInventory = r.ToInventory, dropped = r.Dropped };
            }

            Spawner.RequireCreatureCount(ctx, args.Amount);
            if (prefab.GetComponent<Character>() != null)
            {
                Spawner.SpawnCreatures(player, prefab, args.Amount, args.Level, 2f, 2f + args.Amount * 0.3f, aggro: false);
                return new { kind = "creature", count = args.Amount, level = args.Level };
            }

            var t = player.transform;
            for (int i = 0; i < args.Amount; i++)
                Object.Instantiate(prefab, t.position + t.forward * 2f + Vector3.up, Quaternion.identity);
            return new { kind = "object", count = args.Amount };
        }

        // ── Постройки (остаются навсегда) ───────────────────────────────────

        private static object WoodenPrison(ActionContext ctx, NoArgs _)
        {
            var prefab = PrefabRegistry.Require("Beech1");
            var center = ctx.Player.transform.position;
            const int count = 10;
            const float radius = 2.5f;
            for (int i = 0; i < count; i++)
            {
                float a = 2 * Mathf.PI * i / count;
                var pos = new Vector3(center.x + radius * Mathf.Cos(a), center.y, center.z + radius * Mathf.Sin(a));
                Object.Instantiate(prefab, pos, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            }
            return new { trees = count };
        }

        private static object StonePrison(ActionContext ctx, NoArgs _)
        {
            var prefab = PrefabRegistry.Require("stone_wall_2x1");
            var player = ctx.Player;
            var center = player.transform.position;
            const int wallCount = 10, layers = 3;
            const float wallWidth = 2f, wallHeight = 1f;
            float radius = wallCount * wallWidth / (2 * Mathf.PI);

            for (int layer = 0; layer < layers; layer++)
                for (int i = 0; i < wallCount; i++)
                {
                    float a = 2 * Mathf.PI * i / wallCount;
                    var pos = new Vector3(center.x + radius * Mathf.Cos(a), center.y + layer * wallHeight, center.z + radius * Mathf.Sin(a));
                    var go = Object.Instantiate(prefab, pos, Quaternion.Euler(0, a * Mathf.Rad2Deg + 90f, 0));
                    SetCreator(go, player);
                }
            return new { walls = wallCount * layers };
        }

        private static void SetCreator(GameObject go, Player player)
        {
            go.GetComponent<Piece>()?.SetCreator(player.GetPlayerID(),
                PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);
        }

        // ── Сундуки ─────────────────────────────────────────────────────────

        private static object PlaceChest(Player player, string chestPrefab, IEnumerable<(string name, int amount)> items)
        {
            var prefab = PrefabRegistry.Require(chestPrefab);
            var go = Object.Instantiate(prefab, player.transform.position + player.transform.forward * 2f, Quaternion.identity);
            SetCreator(go, player);

            var added = new List<object>();
            var inventory = go.GetComponent<Container>()?.GetInventory();
            if (inventory != null)
                foreach (var (name, amount) in items)
                {
                    var itemPrefab = ObjectDB.instance.GetItemPrefab(name);
                    if (itemPrefab == null) { Log.LogWarning($"[Spawn] нет предмета {name}"); continue; }
                    int left = amount;
                    while (left > 0)
                    {
                        int max = Mathf.Max(1, itemPrefab.GetComponent<ItemDrop>().m_itemData.m_shared.m_maxStackSize);
                        int stack = Mathf.Min(max, left);
                        left -= stack;
                        if (!inventory.AddItem(Spawner.MakeItem(itemPrefab, stack, 1))) break;
                    }
                    added.Add(new { name, amount });
                }
            return new { chest = chestPrefab, items = added };
        }

        private static object StarterKit(ActionContext ctx, NoArgs _)
        {
            var zs = ZoneSystem.instance;
            if (!zs.GetGlobalKey("defeated_eikthyr"))
                return PlaceChest(ctx.Player, "piece_chest_wood", new[]
                {
                    ("Wood", 100), ("Stone", 50), ("Flint", 25), ("LeatherScraps", 20),
                    ("Feathers", 15), ("Mushroom", 10), ("Raspberry", 20), ("Blueberries", 20),
                });
            if (!zs.GetGlobalKey("defeated_gdking"))
                return PlaceChest(ctx.Player, "piece_chest_wood", new[]
                {
                    ("RoundLog", 40), ("Resin", 30), ("Coal", 20), ("CopperOre", 40),
                    ("TinOre", 20), ("Honey", 10), ("Carrot", 15), ("CookedMeat", 10),
                });
            if (!zs.GetGlobalKey("defeated_bonemass"))
                return PlaceChest(ctx.Player, "piece_chest", new[]
                {
                    ("ElderBark", 30), ("IronScrap", 40), ("WitheredBone", 5),
                    ("Guck", 10), ("Turnip", 15), ("CookedDeerMeat", 10),
                });
            if (!zs.GetGlobalKey("defeated_dragon"))
                return PlaceChest(ctx.Player, "piece_chest", new[]
                {
                    ("Obsidian", 30), ("SilverOre", 40), ("WolfPelt", 15),
                    ("WolfFang", 10), ("Onion", 20), ("FreezeGland", 5),
                });
            return PlaceChest(ctx.Player, "piece_chest_blackmetal", new[]
            {
                ("BlackMetalScrap", 40), ("LinenThread", 20), ("Tar", 15), ("Resin", 20),
                ("Flax", 30), ("Barley", 30), ("CloudBerry", 20),
            });
        }

        private static readonly string[][] ArmorTiers =
        {
            new[] { "HelmetLeather",      "ArmorLeatherChest",      "ArmorLeatherLegs",      "CapeDeerHide"  }, // старт
            new[] { "HelmetTrollLeather", "ArmorTrollLeatherChest", "ArmorTrollLeatherLegs", "CapeTrollHide" }, // Эйктюр
            new[] { "HelmetBronze",       "ArmorBronzeChest",       "ArmorBronzeLegs",       "CapeDeerHide"  }, // Древний
            new[] { "HelmetIron",         "ArmorIronChest",         "ArmorIronLegs",         "CapeWolf"      }, // Болотник
            new[] { "HelmetDrake",        "ArmorWolfChest",         "ArmorWolfLegs",         "CapeWolf"      }, // Модер
            new[] { "HelmetPadded",       "ArmorPaddedCuirass",     "ArmorPaddedGreaves",    "CapeLinen"     }, // Яглут
            new[] { "HelmetCarapace",     "ArmorCarapaceChest",     "ArmorCarapaceLegs",     "CapeFeather"   }, // Королева
        };

        private static readonly string[] OdinChests =
        {
            "piece_chest_wood", "piece_chest_wood", "piece_chest", "piece_chest",
            "piece_chest_blackmetal", "piece_chest_blackmetal", "piece_chest_blackmetal",
        };

        private static object OdinGift(ActionContext ctx, NoArgs _)
        {
            int tier = Spawner.ProgressionTier(6);
            return PlaceChest(ctx.Player, OdinChests[tier], ArmorTiers[tier].Select(n => (n, 1)));
        }

        // ── Дожди и вихрь ───────────────────────────────────────────────────

        private static object GoldenRain(ActionContext ctx, NoArgs _)
        {
            var coins = Spawner.RequireItemPrefab("Coins");
            Coroutines.Start(CoinRainRoutine(ctx.Player, coins));
            return new { coins = 20 * 25 };
        }

        private static IEnumerator CoinRainRoutine(Player player, GameObject coins)
        {
            for (int i = 0; i < 20; i++)
            {
                if (player == null) yield break;
                var spread = Random.insideUnitCircle * 2.5f;
                var pos = player.transform.position + new Vector3(spread.x, 13f, spread.y);
                var drop = ItemDrop.DropItem(Spawner.MakeItem(coins, 25, 1), 25, pos, Quaternion.identity);
                var rb = drop.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    var impulse = Random.insideUnitCircle * 2f;
                    rb.linearVelocity = new Vector3(impulse.x, 0f, impulse.y);
                }
                yield return new WaitForSeconds(0.15f);
            }
        }

        private static readonly (string name, int amount)[][] TornadoPools =
        {
            new[] { ("Coins", 200), ("Amber", 10), ("Ruby", 4), ("Honey", 25), ("Mushroom", 30), ("Feathers", 50),
                    ("BoneFragments", 30), ("TrophyBoar", 5), ("SpearFlint", 1), ("AxeFlint", 1), ("ShieldWood", 1), ("HelmetLeather", 1) },
            new[] { ("Coins", 300), ("Ruby", 8), ("AmberPearl", 6), ("CopperOre", 60), ("FineWood", 40), ("HardAntler", 4),
                    ("TrophyEikthyr", 1), ("Resin", 40), ("SwordBronze", 1), ("AtgeirBronze", 1), ("ShieldBronzeBuckler", 1), ("ArmorBronzeChest", 1) },
            new[] { ("Coins", 400), ("Ruby", 12), ("Amber", 20), ("IronScrap", 60), ("ElderBark", 50), ("WitheredBone", 12),
                    ("AncientSeed", 4), ("Guck", 15), ("SwordIron", 2), ("AtgeirIron", 2), ("ShieldIronSquare", 2), ("ArmorIronChest", 2) },
            new[] { ("Coins", 500), ("Ruby", 15), ("AmberPearl", 12), ("SilverOre", 50), ("WolfPelt", 20), ("WolfFang", 12),
                    ("FreezeGland", 8), ("TrophyBonemass", 1), ("SwordSilver", 2), ("MaceSilver", 2), ("ArmorWolfChest", 2), ("CapeLox", 2) },
            new[] { ("Coins", 600), ("Ruby", 20), ("AmberPearl", 15), ("BlackMetalScrap", 50), ("LinenThread", 30), ("Flax", 50),
                    ("DragonTear", 4), ("TrophyDragonQueen", 1), ("SwordBlackmetal", 3), ("AtgeirBlackmetal", 3), ("ArmorWolfChest", 3), ("ShieldBlackmetalTower", 3) },
            new[] { ("Coins", 800), ("Ruby", 25), ("AmberPearl", 20), ("BlackMetalScrap", 70), ("LinenThread", 50), ("YmirRemains", 5),
                    ("TrophyGoblinKing", 1), ("JuteRed", 15), ("SwordMistwalker", 3), ("StaffFireball", 3), ("HelmetCarapace", 3), ("ShieldCarapace", 3) },
        };

        private static object TornadoResources(ActionContext ctx, NoArgs _)
        {
            var pool = TornadoPools[Spawner.ProgressionTier(5)];
            var picked = pool.OrderBy(_x => Random.value).Take(Random.Range(6, 9)).ToList();
            Coroutines.Start(TornadoRoutine(ctx.Player, picked));
            return new { items = picked.Select(p => new { p.name, p.amount }).ToList() };
        }

        /// <summary>Снаряжение: amount = число штук (по одной). Ресурсы: стаки по 15.</summary>
        private static IEnumerator TornadoRoutine(Player player, List<(string name, int amount)> items)
        {
            const int smallStack = 15;
            var jobs = new List<ItemDrop.ItemData>();
            foreach (var (name, amount) in items)
            {
                var prefab = ObjectDB.instance.GetItemPrefab(name);
                var drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                if (drop == null) continue;
                if (drop.m_itemData.IsEquipable())
                {
                    for (int i = 0; i < amount; i++) jobs.Add(Spawner.MakeItem(prefab, 1, 1));
                    continue;
                }
                int size = Mathf.Min(smallStack, Mathf.Max(1, drop.m_itemData.m_shared.m_maxStackSize));
                for (int left = amount; left > 0; left -= size)
                    jobs.Add(Spawner.MakeItem(prefab, Mathf.Min(size, left), 1));
            }
            if (jobs.Count == 0) yield break;

            const float orbitRadius = 3.5f, helixTurns = 3f, initialSpread = 4f;
            const float angularSpeed = 3f * Mathf.PI, riseSpeed = 1.8f, orbitDuration = 4f;

            var spawned = new List<(ItemDrop drop, Rigidbody rb, float phase, float h)>(jobs.Count);
            for (int i = 0; i < jobs.Count; i++)
            {
                if (player == null) yield break;
                float t = (float)i / jobs.Count;
                float phase = 2f * Mathf.PI * helixTurns * t;
                float h = initialSpread * t;
                var pos = player.transform.position + new Vector3(orbitRadius * Mathf.Cos(phase), h, orbitRadius * Mathf.Sin(phase));
                var drop = ItemDrop.DropItem(jobs[i], jobs[i].m_stack, pos, Quaternion.identity);
                var rb = drop.GetComponent<Rigidbody>();
                if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
                spawned.Add((drop, rb, phase, h));
                yield return new WaitForSeconds(0.025f);
            }

            float elapsed = 0f;
            while (elapsed < orbitDuration && player != null)
            {
                float angle = elapsed * angularSpeed;
                foreach (var e in spawned)
                {
                    if (e.drop == null) continue;
                    float phi = angle + e.phase;
                    e.drop.transform.position = player.transform.position +
                        new Vector3(orbitRadius * Mathf.Cos(phi), e.h + elapsed * riseSpeed, orbitRadius * Mathf.Sin(phi));
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            float final = elapsed * angularSpeed;
            foreach (var e in spawned)
            {
                if (e.drop == null || e.rb == null) continue;
                e.rb.isKinematic = false;
                e.rb.useGravity  = true;
                float phi = final + e.phase;
                var rad  = new Vector3(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
                var tang = new Vector3(-Mathf.Sin(phi), 0f, Mathf.Cos(phi));
                e.rb.linearVelocity = rad * 8f + tang * 4f + Vector3.up * 3f;
            }
        }

        private static object MeadRain(ActionContext ctx, NoArgs _)
        {
            var mead = Spawner.RequireItemPrefab("MeadStaminaMedium");
            Coroutines.Start(MeadRainRoutine(ctx.Player, mead));
            return new { meads = 20 };
        }

        private static IEnumerator MeadRainRoutine(Player player, GameObject mead)
        {
            const int count = 20;
            const float interval = 0.25f;
            var vfx = ZNetScene.instance.GetPrefab("vfx_Potion_stamina_medium");
            var trailMaterial = vfx != null ? vfx.GetComponentInChildren<Renderer>(true)?.sharedMaterial : null;
            float chunk = player.GetMaxStamina() / count;

            Coroutines.Start(MeadAuraRoutine(player, vfx, count * interval + 1f));
            for (int i = 0; i < count; i++)
            {
                if (player == null) yield break;
                var rnd = Random.insideUnitCircle * 3f;
                var ground = player.transform.position + new Vector3(rnd.x, 0f, rnd.y);
                var drop = ItemDrop.DropItem(Spawner.MakeItem(mead, 1, 1), 1, ground + Vector3.up * 20f, Quaternion.identity);

                var trail = drop.gameObject.AddComponent<TrailRenderer>();
                trail.time       = 1.5f;
                trail.startWidth = 0.08f;
                trail.endWidth   = 0f;
                trail.startColor = new Color(1f, 0.75f, 0.1f, 1f);
                trail.endColor   = new Color(1f, 0.5f, 0f, 0f);
                if (trailMaterial != null) trail.material = trailMaterial;

                Coroutines.Start(MeadLandingRoutine(player, drop, ground, chunk, vfx));
                yield return new WaitForSeconds(interval);
            }
        }

        private static IEnumerator MeadAuraRoutine(Player player, GameObject vfx, float duration)
        {
            for (float t = 0f; t < duration && player != null; t += 0.4f)
            {
                if (vfx != null) Object.Instantiate(vfx, player.transform.position + Vector3.up, Quaternion.identity);
                yield return new WaitForSeconds(0.4f);
            }
        }

        private static IEnumerator MeadLandingRoutine(Player player, ItemDrop mead, Vector3 ground, float chunk, GameObject vfx)
        {
            float targetY = ground.y + 0.5f;
            for (float t = 0f; mead != null && t < 6f && mead.transform.position.y > targetY; t += Time.deltaTime)
                yield return null;
            if (vfx != null) Object.Instantiate(vfx, ground, Quaternion.identity);
            if (player != null) player.AddStamina(chunk);
        }

        // ── Существа (остаются навсегда) ─────────────────────────────────────

        private static readonly string[][] InvisibleTiers =
        {
            new[] { "Greydwarf_Elite", "Greydwarf_Shaman" },
            new[] { "Troll", "Greydwarf_Elite" },
            new[] { "Draugr_Elite", "BlobElite", "Abomination" },
            new[] { "Fenring", "StoneGolem", "Drake" },
            new[] { "FulingBerserker", "Deathsquito", "Lox" },
        };

        private static object InvisibleEnemy(ActionContext ctx, NoArgs _)
        {
            var pool = InvisibleTiers[Spawner.ProgressionTier()];
            string name = pool[Random.Range(0, pool.Length)];
            var prefab = PrefabRegistry.Require(name);
            var t = ctx.Player.transform;
            var go = Object.Instantiate(prefab, Spawner.OnSurface(t.position + t.forward * 5f), Quaternion.identity);
            go.GetComponent<Character>()?.SetLevel(2);
            WorldObjects.SetKind(go, CustomPrefabs.InvisibleKind);
            return new { creature = name, level = 2 };
        }

        private static readonly (string prefab, int level, int min, int max)[] SkeletonTiers =
        {
            ("Skeleton", 1, 5, 6), ("Skeleton", 2, 5, 7), ("Skeleton_Poison", 2, 6, 8),
            ("Skeleton_Poison", 3, 7, 9), ("Skeleton_Poison", 3, 8, 10),
        };

        private static object SkeletonArmy(ActionContext ctx, NoArgs _)
        {
            var tier = SkeletonTiers[Spawner.ProgressionTier()];
            int count = Random.Range(tier.min, tier.max + 1);
            Spawner.RequireCreatureCount(ctx, count);
            Spawner.SpawnCreatures(ctx.Player, PrefabRegistry.Require(tier.prefab), count, tier.level, 4f, 4f, aggro: false);
            return new { creature = tier.prefab, count, level = tier.level };
        }

        private static readonly int[] BoarLevels = { 1, 1, 2, 2, 3 };

        private static object BoarHerd(ActionContext ctx, NoArgs _)
        {
            const int count = 15;
            int level = BoarLevels[Spawner.ProgressionTier()];
            Spawner.RequireCreatureCount(ctx, count);
            Spawner.SpawnCreatures(ctx.Player, PrefabRegistry.Require("Boar"), count, level, 6f, 12f, aggro: true);
            return new { creature = "Boar", count, level };
        }

        private static readonly (string prefab, int level)[] BerserkerTiers =
        {
            ("Greyling", 1), ("Greydwarf", 2), ("Greydwarf_Elite", 2),
            ("Greydwarf_Elite", 3), ("Fuling", 2), ("FulingBerserker", 3),
        };

        private static object BerserkerSquad(ActionContext ctx, NoArgs _)
        {
            const int count = 3;
            var tier = BerserkerTiers[Spawner.ProgressionTier(5)];
            Spawner.SpawnCreatures(ctx.Player, PrefabRegistry.Require(tier.prefab), count, tier.level, 8f, 12f, aggro: true);
            return new { creature = tier.prefab, count, level = tier.level };
        }

        private static object ModerVisit(ActionContext ctx, NoArgs _)
        {
            var prefab = PrefabRegistry.Require(CustomPrefabs.ModerVisit);
            var player = ctx.Player;
            var go = Object.Instantiate(prefab, player.transform.position + new Vector3(10f, 20f, 15f), Quaternion.identity);
            go.GetComponent<ModerVisitBehaviour>()?.Init(player);
            return new { attackSeconds = ModerVisitBehaviour.AttackSeconds };
        }

        private static object Follower(ActionContext ctx, NoArgs _)
        {
            var prefab = PrefabRegistry.Require(CustomPrefabs.Follower);
            var t = ctx.Player.transform;
            Object.Instantiate(prefab, Spawner.OnSurface(t.position + t.forward * 3f), Quaternion.identity);
            return new { name = "Ульф" };
        }

        private static object DragonCompanion(ActionContext ctx, NoArgs _)
        {
            var prefab = PrefabRegistry.Require(CustomPrefabs.DragonCompanion);
            var player = ctx.Player;
            var go = Object.Instantiate(prefab, Spawner.OnSurface(player.transform.position + player.transform.forward * 5f), Quaternion.identity);
            go.GetComponent<DragonCompanionBehaviour>()?.Init(player);
            return new { lifetimeSeconds = DragonCompanionBehaviour.Lifetime };
        }

        private static async System.Threading.Tasks.Task<object> VikingFestivalAction(ActionContext ctx, NoArgs _)
        {
            PrefabRegistry.Require(VikingFestival.NpcPrefab);
            var reasons = new Dictionary<string, int>();
            var plan = VikingFestival.FindSpot(ctx.Player, reasons);
            if (plan == null)
                throw new ApiException(ErrorCodes.NoSpace, "Рядом нет ровного свободного места для праздника",
                    new { reasons = reasons.OrderByDescending(kv => kv.Value).Take(8).ToDictionary(kv => kv.Key, kv => kv.Value) });
            var r = await VikingFestival.Build(ctx.Player, plan);
            return new
            {
                center = new { x = r.Center.x, y = r.Center.y, z = r.Center.z },
                clearedVegetation = r.Cleared,
                floorTiles = r.Floor,
                levelDeviation = System.Math.Round(r.LevelDeviation, 2),
                npcLifetimeSeconds = VikingFestival.NpcLifetime,
            };
        }
    }
}
