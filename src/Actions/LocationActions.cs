using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using ValheimStreamerApi.Core;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi.Actions
{
    public sealed class LocationActions : ActionModule
    {
        public override string Category => "location";

        private const float MinLocationDistance = 100f;

        private static readonly string[] Biomes =
            { "Meadows", "BlackForest", "Swamp", "Mountain", "Plains", "Mistlands", "AshLands", "Ocean", "DeepNorth" };

        private static readonly AccessTools.FieldRef<MonsterAI, Character> TargetCreature =
            AccessTools.FieldRefAccess<MonsterAI, Character>("m_targetCreature");

        public sealed class TeleportArgs
        {
            [JsonProperty("x")] [Param("Координата X", Required = true)] public float  X { get; set; }
            [JsonProperty("y")] [Param("Высота; если не указана — по рельефу")] public float? Y { get; set; }
            [JsonProperty("z")] [Param("Координата Z", Required = true)] public float  Z { get; set; }
            [JsonProperty("fulings")] [Param("После прибытия рядом появятся два фулинга")] public bool Fulings { get; set; }
        }

        public sealed class BiomeArgs
        {
            [JsonProperty("biome")]
            [Param("Биом", Required = true, Allowed = new[] { "Meadows", "BlackForest", "Swamp", "Mountain", "Plains", "Mistlands", "AshLands", "Ocean", "DeepNorth" })]
            public string Biome { get; set; }
        }

        public override void Register(ActionRegistry.Builder actions)
        {
            actions.Client<TeleportArgs>("teleport-to", TeleportTo)
                .WithTitle("Телепорт по координатам")
                .WithDescription("Телепортирует игрока в точку. Ответ приходит после прибытия (до 30 с).")
                .WithTimeout(TeleportService.TimeoutSeconds);

            actions.Client<NoArgs>("to-home", ToHome)
                .WithTitle("Домой")
                .WithDescription("Телепорт к кровати; если кровати нет — к стартовым камням.")
                .WithImpact(ActionImpact.Good).ForRoulette()
                .WithTimeout(TeleportService.TimeoutSeconds);

            actions.Server<BiomeArgs>("teleport-to-biome", TeleportToBiome)
                .WithTitle("Телепорт в биом")
                .WithDescription("Телепорт к ближайшей локации указанного биома (не ближе 100 м).")
                .WithImpact(ActionImpact.Chaos)
                .WithTimeout(TeleportService.TimeoutSeconds + 2);

            actions.Server<NoArgs>("random-biome", RandomBiome)
                .WithTitle("Случайный биом")
                .WithDescription("Телепорт к случайной локации случайного биома в мире.")
                .WithImpact(ActionImpact.Chaos).ForRoulette()
                .WithTimeout(TeleportService.TimeoutSeconds + 2);

            actions.Server<NoArgs>("biome-danger-point", BiomeDangerPoint)
                .WithTitle("Опасное место")
                .WithDescription("Телепорт в опасное место рядом: луга → Чёрный лес, лес → склеп, болото → данж, " +
                                 "горы → гнездо дрейков, равнины → лагерь фулингов и т.д.")
                .WithImpact(ActionImpact.Bad).ForRoulette()
                .WithTimeout(TeleportService.TimeoutSeconds + 2);
        }

        // ------------------------------------------------------------------ client

        private static async Task<object> TeleportTo(ActionContext ctx, TeleportArgs a)
        {
            var target = new Vector3(a.X, a.Y ?? 0f, a.Z);
            var result = await TeleportService.TeleportAsync(ctx.Player, target, knownHeight: a.Y.HasValue);
            if (a.Fulings) Coroutines.Start(SpawnFulings());
            return result;
        }

        private static async Task<object> ToHome(ActionContext ctx, NoArgs _)
        {
            var profile = Game.instance.GetPlayerProfile();
            if (profile.HaveCustomSpawnPoint())
            {
                var bed = await TeleportService.TeleportAsync(ctx.Player, profile.GetCustomSpawnPoint(), knownHeight: true);
                return new { destination = "bed", position = bed };
            }

            if (!ZoneSystem.instance.GetLocationIcon(Game.instance.m_StartLocation, out var temple))
                throw new ApiException(ErrorCodes.Failed, "Нет ни кровати, ни известных стартовых камней");

            var result = await TeleportService.TeleportAsync(ctx.Player, temple, knownHeight: false);
            return new { destination = "start_temple", position = result };
        }

        private static IEnumerator SpawnFulings()
        {
            yield return new WaitForSeconds(1f);
            var player = Player.m_localPlayer;
            var prefab = ZNetScene.instance.GetPrefab("Fuling");
            if (player == null || prefab == null) yield break;

            for (int i = 0; i < 2; i++)
            {
                float angle = Mathf.PI * i;
                var pos = player.transform.position + new Vector3(Mathf.Cos(angle) * 4f, 0f, Mathf.Sin(angle) * 4f);
                pos.y = ZoneSystem.instance.GetSolidHeight(pos) + 0.2f;
                var go = Object.Instantiate(prefab, pos, Quaternion.identity);
                go.GetComponent<Character>()?.SetLevel(2);
                var ai = go.GetComponent<BaseAI>();
                ai?.Alert();
                if (ai is MonsterAI monster) TargetCreature(monster) = player;
            }
        }

        // ------------------------------------------------------------------ server

        private static Task<ActionResult> SendTeleport(ActionContext ctx, Vector3 target, bool knownHeight, bool fulings = false)
        {
            object args = knownHeight
                ? (object)new { x = target.x, y = target.y, z = target.z, fulings }
                : new { x = target.x, z = target.z, fulings };
            return ctx.CallClient("location/teleport-to", args);
        }

        private static async Task<object> TeleportToBiome(ActionContext ctx, BiomeArgs a)
        {
            var target = ctx.RequireTarget();
            var found = FindNearestLocation(target.Position, a.Biome)
                ?? throw new ApiException(ErrorCodes.Failed, $"Не найдено локаций биома {a.Biome} дальше {MinLocationDistance} м");
            return await SendTeleport(ctx, found, knownHeight: true);
        }

        private static async Task<object> RandomBiome(ActionContext ctx, NoArgs _)
        {
            var target = ctx.RequireTarget();
            var byBiome = AllLocations()
                .Where(l => FlatDistance(l.position, target.Position) >= MinLocationDistance)
                .GroupBy(l => l.biome).ToList();
            if (byBiome.Count == 0) throw new ApiException(ErrorCodes.Failed, "В мире нет подходящих локаций");

            var group = byBiome[Random.Range(0, byBiome.Count)].ToList();
            var pick = group[Random.Range(0, group.Count)];
            var result = await SendTeleport(ctx, pick.position, knownHeight: true);
            if (!result.Ok) return result;
            return new { biome = pick.biome, location = pick.prefab, teleport = result.Data };
        }

        private static async Task<object> BiomeDangerPoint(ActionContext ctx, NoArgs _)
        {
            var target = ctx.RequireTarget();
            var biome = WorldGenerator.instance.GetBiome(target.Position.x, target.Position.z);
            var point = FindDangerPoint(target.Position, biome)
                ?? throw new ApiException(ErrorCodes.Failed, $"Опасное место для биома {biome} не найдено");

            var result = await SendTeleport(ctx, point.position, point.knownHeight,
                fulings: biome == Heightmap.Biome.BlackForest);
            if (!result.Ok) return result;
            return new { fromBiome = biome.ToString(), teleport = result.Data };
        }

        // ------------------------------------------------------------------ поиск (только на сервере)

        private struct LocationEntry
        {
            public string  biome;
            public string  prefab;
            public Vector3 position;
        }

        private static IEnumerable<LocationEntry> AllLocations()
        {
            foreach (var entry in ZoneSystem.instance.m_locationInstances)
            {
                yield return new LocationEntry
                {
                    biome    = entry.Value.m_location.m_biome.ToString(),
                    prefab   = entry.Value.m_location.m_prefabName,
                    position = entry.Value.m_position,
                };
            }
        }

        private static float FlatDistance(Vector3 a, Vector3 b) =>
            new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static Vector3? FindNearestLocation(Vector3 origin, string biome, string nameFilter = null)
        {
            float best = float.MaxValue;
            Vector3? result = null;
            foreach (var l in AllLocations())
            {
                if (!l.biome.Contains(biome)) continue;
                if (nameFilter != null && l.prefab.IndexOf(nameFilter, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                float d = FlatDistance(l.position, origin);
                if (d < MinLocationDistance || d >= best) continue;
                best = d;
                result = l.position;
            }
            return result;
        }

        private static (Vector3 position, bool knownHeight)? FindDangerPoint(Vector3 origin, Heightmap.Biome biome)
        {
            Vector3? loc = null;
            switch (biome)
            {
                case Heightmap.Biome.Meadows:
                    return Point(FindNearestBiomePoint(origin, Heightmap.Biome.BlackForest), false);
                case Heightmap.Biome.BlackForest:
                    loc = FindNearestLocation(origin, "BlackForest", "Crypt") ?? FindNearestLocation(origin, "BlackForest");
                    break;
                case Heightmap.Biome.Swamp:
                    loc = FindNearestLocation(origin, "Swamp", "Draugr") ?? FindNearestLocation(origin, "Swamp", "SunkenCrypt")
                       ?? FindNearestLocation(origin, "Swamp");
                    break;
                case Heightmap.Biome.Mountain:
                    loc = FindNearestLocation(origin, "Mountain", "DrakeNest") ?? FindNearestLocation(origin, "Mountain");
                    break;
                case Heightmap.Biome.Plains:
                    loc = FindNearestLocation(origin, "Plains", "Goblin") ?? FindNearestLocation(origin, "Plains");
                    break;
                case Heightmap.Biome.Mistlands:
                    loc = FindNearestLocation(origin, "Mistlands");
                    break;
                case Heightmap.Biome.AshLands:
                    loc = FindNearestLocation(origin, "AshLands");
                    if (loc == null) return Point(FindNearestBiomePoint(origin, Heightmap.Biome.AshLands), false);
                    break;
                case Heightmap.Biome.DeepNorth:
                    loc = FindNearestLocation(origin, "DeepNorth");
                    if (loc == null) return Point(FindNearestBiomePoint(origin, Heightmap.Biome.DeepNorth), false);
                    break;
                case Heightmap.Biome.Ocean:
                    return Point(FindOceanPoint(origin), false);
            }
            return Point(loc, true);
        }

        private static (Vector3, bool)? Point(Vector3? p, bool knownHeight) =>
            p.HasValue ? (p.Value, knownHeight) : ((Vector3, bool)?)null;

        private static Vector3? FindNearestBiomePoint(Vector3 origin, Heightmap.Biome target, float maxRadius = 800f)
        {
            for (float r = 50f; r <= maxRadius; r += 50f)
                for (int i = 0; i < 8; i++)
                {
                    float angle = 2f * Mathf.PI * i / 8;
                    float x = origin.x + r * Mathf.Cos(angle), z = origin.z + r * Mathf.Sin(angle);
                    if (WorldGenerator.instance.GetBiome(x, z) == target)
                        return new Vector3(x, 0f, z);
                }
            return null;
        }

        private static Vector3? FindOceanPoint(Vector3 origin)
        {
            for (int i = 0; i < 8; i++)
            {
                float angle = 2f * Mathf.PI * i / 8;
                float dx = Mathf.Cos(angle), dz = Mathf.Sin(angle);
                for (float d = 20f; d <= 400f; d += 20f)
                {
                    if (WorldGenerator.instance.GetBiome(origin.x + dx * d, origin.z + dz * d) == Heightmap.Biome.Ocean)
                        return new Vector3(origin.x + dx * (d + 50f), 0f, origin.z + dz * (d + 50f));
                }
            }
            return null;
        }
    }
}
