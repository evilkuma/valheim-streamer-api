using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using ValheimStreamerApi.Core;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi.Actions
{
    public sealed class TrapActions : ActionModule
    {
        public override string Category => "trap";

        private const string FxGeysers = "trap/geysers";
        private const string FxRunes   = "trap/runes";

        private static Coroutine _thunderRoutine;

        private static readonly AccessTools.FieldRef<MonsterAI, Character> TargetCreature =
            AccessTools.FieldRefAccess<MonsterAI, Character>("m_targetCreature");

        public sealed class MeteorArgs
        {
            [JsonProperty("count")]  [Param("Количество метеоритов", Min = 1, Max = 30)]  public int   Count  { get; set; } = 8;
            [JsonProperty("radius")] [Param("Радиус вокруг игрока, м", Min = 2, Max = 40)] public float Radius { get; set; } = 8f;
        }

        public override void Register(ActionRegistry.Builder actions)
        {
            actions.Client<MeteorArgs>("meteor-shower", MeteorShower)
                .WithTitle("Метеоритный дождь")
                .WithDescription("Метеориты падают вокруг игрока и бьют всё в радиусе 5 м от точки падения, включая постройки.")
                .WithImpact(ActionImpact.Bad).ForRoulette().WithCooldown(15);

            actions.Client<NoArgs>("thunderstorm", Thunderstorm)
                .WithTitle("Гроза")
                .WithDescription("Гроза: 15 секунд нагнетания, затем 7 ударов молнии рядом с игроком (20 урона молнией в радиусе 4.5 м, прямое попадание — 400). Повтор перезапускает грозу.")
                .WithImpact(ActionImpact.Bad).ForRoulette().WithCooldown(30);

            actions.Client<NoArgs>("freeze", Freeze)
                .WithTitle("Заморозка")
                .WithDescription("90 секунд метели и замерзания. Смерть не прерывает эффект: замерзание накладывается заново.")
                .WithImpact(ActionImpact.Bad).ForRoulette();

            actions.Client<NoArgs>("noise-curse", NoiseCurse)
                .WithTitle("Проклятие шума")
                .WithDescription("Все враждебные мобы в радиусе 100 м замечают игрока и идут к нему.")
                .WithImpact(ActionImpact.Bad).ForRoulette();

            actions.Client<NoArgs>("fire-geysers", FireGeysers)
                .WithTitle("Огненные гейзеры")
                .WithDescription("25 гейзеров в радиусе 40 м на 30 секунд. Видны всем игрокам; огонь бьёт всех и постройки.")
                .WithImpact(ActionImpact.Chaos).ForRoulette().WithCooldown(60);

            actions.Client<NoArgs>("runic-bomb", RunicBomb)
                .WithTitle("Руническая бомба")
                .WithDescription("30 рун в радиусе 30 м на 90 секунд. Руны слабо светятся, взрываются, когда рядом любое существо, " +
                                 "и бьют всех вокруг, включая постройки. Видны всем игрокам.")
                .WithImpact(ActionImpact.Chaos).ForRoulette().WithCooldown(90);

            Broadcast.On(FxGeysers, (_, p) => SpawnGeysers(p, dealsDamage: false));
            Broadcast.On(FxRunes,   (_, p) => SpawnRunes(p, dealsDamage: false));
        }

        // ------------------------------------------------------------------ meteor shower

        private static object MeteorShower(ActionContext ctx, MeteorArgs args)
        {
            if (!ZNetScene.instance.GetPrefab("projectile_meteor"))
                throw new ApiException(ErrorCodes.Unavailable, "Префаб projectile_meteor не найден");
            Coroutines.Start(MeteorShowerRoutine(args.Count, args.Radius));
            return new { count = args.Count, radius = args.Radius };
        }

        private static IEnumerator MeteorShowerRoutine(int count, float radius)
        {
            var meteorPrefab = ZNetScene.instance.GetPrefab("projectile_meteor");
            for (int i = 0; i < count; i++)
            {
                var player = Player.m_localPlayer;
                if (player == null) yield break;

                float angle = Random.Range(0f, 2f * Mathf.PI);
                float r = Random.Range(0f, radius);
                Vector3 groundPos = player.transform.position + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
                Vector3 spawnPos = groundPos + Vector3.up * 35f;
                Vector3 velocity = Vector3.down * 28f;

                ZNetView.StartGhostInit();
                GameObject meteor = Object.Instantiate(meteorPrefab, spawnPos, Quaternion.LookRotation(Vector3.down));
                ZNetView.FinishGhostInit();

                var proj = meteor.GetComponent<Projectile>();
                if (proj != null)
                    proj.Setup(player, velocity, 0f, new HitData(), null, null);
                else if (meteor.GetComponent<Rigidbody>() is Rigidbody rb)
                {
                    rb.isKinematic = false; rb.useGravity = true; rb.linearVelocity = velocity;
                }

                Coroutines.Start(MonitorMeteor(meteor, groundPos));
                yield return new WaitForSeconds(Random.Range(0.4f, 1.1f));
            }
        }

        private static IEnumerator MonitorMeteor(GameObject meteor, Vector3 groundPos)
        {
            float impactY = groundPos.y + 0.5f, elapsed = 0f;
            while (meteor != null && elapsed < 6f)
            {
                if (meteor.transform.position.y <= impactY) break;
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (meteor != null) Object.Destroy(meteor); // ghost-объект: сетевой ZDO у него нет

            var hitFx = ZNetScene.instance.GetPrefab("fx_goblinking_meteor_hit");
            if (hitFx) Object.Instantiate(hitFx, groundPos, Quaternion.identity);

            var damaged = new HashSet<IDestructible>();
            foreach (var col in Physics.OverlapSphere(groundPos, 5f))
            {
                var dest = col.GetComponentInParent<IDestructible>();
                if (dest == null || !damaged.Add(dest)) continue;
                var hit = new HitData();
                hit.m_damage.m_fire = 60f; hit.m_damage.m_blunt = 35f;
                hit.m_damage.m_chop = 60f; hit.m_damage.m_pickaxe = 50f;
                hit.m_toolTier = 3; hit.m_dir = Vector3.down; hit.m_point = groundPos;
                dest.Damage(hit);
            }
        }

        // ------------------------------------------------------------------ weather traps

        private static object Thunderstorm(ActionContext ctx, NoArgs _)
        {
            if (!ZNetScene.instance.GetPrefab("lightningAOE"))
                throw new ApiException(ErrorCodes.Unavailable, "Префаб lightningAOE не найден");

            // 15 с нагнетания + 7 ударов по 2.5–5 с ≈ 50 с.
            WeatherService.Push(ctx.Action.Id, "ThunderStorm", 50f);
            Coroutines.Stop(_thunderRoutine);
            _thunderRoutine = Coroutines.Start(ThunderstormRoutine());
            return new { duration = 50 };
        }

        private const float StrikeRadius = 4.5f;
        private const float StrikeDamage = 20f;

        private static IEnumerator ThunderstormRoutine()
        {
            yield return new WaitForSeconds(15f);
            var prefab = ZNetScene.instance.GetPrefab("lightningAOE");
            for (int i = 0; i < 7; i++)
            {
                var player = Player.m_localPlayer;
                if (player != null && !player.IsDead())
                {
                    float angle = Random.Range(0f, 2f * Mathf.PI);
                    float r = Random.Range(1.5f, 5f);
                    var strike = Object.Instantiate(prefab,
                        player.transform.position + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r),
                        Quaternion.identity);
                    // В ванильном lightningAOE урон есть, но почти недостижим: столб молнии (AOE_ROD, 400)
                    // бьёт только узкой коробкой, а площадь (AOE_AREA) — 2.4 м и 10 урона.
                    // Расширяем площадь на нашем экземпляре; урон считается один раз при появлении.
                    foreach (var aoe in strike.GetComponentsInChildren<Aoe>())
                    {
                        if (aoe.name != "AOE_AREA") continue;
                        aoe.m_radius = StrikeRadius;
                        aoe.m_damage.m_lightning = StrikeDamage;
                    }
                }
                yield return new WaitForSeconds(Random.Range(2.5f, 5f));
            }
            _thunderRoutine = null;
        }

        private static object Freeze(ActionContext ctx, NoArgs _)
        {
            const float duration = 90f;
            bool restarted = WeatherService.IsActive(ctx.Action.Id);
            WeatherService.Push(ctx.Action.Id, "SnowStorm", duration,
                onRespawn: (player, remaining) => StatusEffects.ApplyVanilla(player, "Freezing", remaining));
            StatusEffects.ApplyVanilla(ctx.Player, "Freezing", duration);
            if (!restarted) Coroutines.Start(RemoveWhenWeatherOver(ctx.Action.Id, "Freezing"));
            return new { duration };
        }

        private static IEnumerator RemoveWhenWeatherOver(string key, string statusEffect)
        {
            while (WeatherService.IsActive(key))
                yield return new WaitForSeconds(0.5f);
            StatusEffects.Remove(Player.m_localPlayer, statusEffect);
        }

        // ------------------------------------------------------------------ noise curse

        private static object NoiseCurse(ActionContext ctx, NoArgs _)
        {
            var player = ctx.Player;
            Vector3 pos = player.transform.position;
            int alerted = 0;

            foreach (var character in Character.GetAllCharacters())
            {
                if (character is Player || character.m_faction == Character.Faction.Players) continue;
                if (Vector3.Distance(character.transform.position, pos) > 100f) continue;
                var ai = character.GetComponent<BaseAI>();
                if (ai == null) continue;

                ai.Alert();
                if (ai is MonsterAI monster) TargetCreature(monster) = player;
                alerted++;
            }
            return new { alerted };
        }

        // ------------------------------------------------------------------ geysers & runes

        private static object FireGeysers(ActionContext ctx, NoArgs _)
        {
            var payload = new JObject
            {
                ["seed"] = Random.Range(int.MinValue, int.MaxValue),
                ["points"] = ScatterPoints(ctx.Player.transform.position, 25, 40f, 0.1f),
            };
            SpawnGeysers(payload, dealsDamage: true);
            Broadcast.ToOthers(FxGeysers, payload);
            return new { count = 25 };
        }

        private static object RunicBomb(ActionContext ctx, NoArgs _)
        {
            var payload = new JObject { ["points"] = ScatterPoints(ctx.Player.transform.position, 30, 30f, 0.05f) };
            SpawnRunes(payload, dealsDamage: true);
            Broadcast.ToOthers(FxRunes, payload);
            return new { count = 30 };
        }

        /// <summary>Случайные точки на земле (по рельефу, а не по кронам и крышам).</summary>
        private static JArray ScatterPoints(Vector3 center, int count, float radius, float lift)
        {
            var points = new JArray();
            for (int i = 0; i < count; i++)
            {
                Vector2 rnd = Random.insideUnitCircle * radius;
                var p = new Vector3(center.x + rnd.x, 0f, center.z + rnd.y);
                p.y = ZoneSystem.instance.GetGroundHeight(p) + lift;
                points.Add(new JArray(p.x, p.y, p.z));
            }
            return points;
        }

        private static IEnumerable<Vector3> ReadPoints(JObject payload)
        {
            foreach (JArray a in (JArray)payload["points"])
                yield return new Vector3((float)a[0], (float)a[1], (float)a[2]);
        }

        private static void SpawnGeysers(JObject payload, bool dealsDamage)
        {
            int seed = (int)payload["seed"], i = 0;
            foreach (var pos in ReadPoints(payload))
            {
                var geyser = new GameObject("FireGeyser");
                geyser.transform.position = pos;
                var light = geyser.AddComponent<Light>();
                light.type = LightType.Point; light.color = new Color(1f, 0.35f, 0.05f);
                light.intensity = 2f; light.range = 4f;
                var b = geyser.AddComponent<GeyserBehaviour>();
                b.DealsDamage = dealsDamage;
                b.Seed = seed + i++;
            }
        }

        private static void SpawnRunes(JObject payload, bool dealsDamage)
        {
            foreach (var pos in ReadPoints(payload))
            {
                var mine = new GameObject("RunicMine");
                mine.transform.position = pos;
                var light = mine.AddComponent<Light>();
                light.type = LightType.Point; light.color = new Color(0.3f, 0.6f, 1f);
                light.intensity = 1.5f; light.range = 6f;
                mine.AddComponent<RunicMineBehaviour>().DealsDamage = dealsDamage;
            }
        }
    }
}
