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

            actions.Client<GodArgs>("god-mode", (ctx, a) =>
            {
                ctx.Player.SetGodMode(a.Enabled);
                return new { godMode = ctx.Player.InGodMode() };
            })
            .WithTitle("Режим бога").WithDescription("Неуязвимость игрока (для тестов событий).").AsHidden();

            actions.Client<GroundArgs>("ground", (ctx, a) =>
            {
                var zs = ZoneSystem.instance;
                var c = new UnityEngine.Vector3(a.X, 0f, a.Z);
                var ring = Enumerable.Range(0, 12).Select(i =>
                {
                    float ang = UnityEngine.Mathf.PI * 2f * i / 12;
                    var p = c + new UnityEngine.Vector3(UnityEngine.Mathf.Cos(ang), 0f, UnityEngine.Mathf.Sin(ang)) * a.Radius;
                    return System.Math.Round(zs.GetGroundHeight(p), 2);
                }).ToList();
                var tc = TerrainComp.FindTerrainCompiler(c);
                var hm = Heightmap.FindHeightmap(c);
                var hmRing = Enumerable.Range(0, 12).Select(i =>
                {
                    float ang = UnityEngine.Mathf.PI * 2f * i / 12;
                    var p = c + new UnityEngine.Vector3(UnityEngine.Mathf.Cos(ang), 0f, UnityEngine.Mathf.Sin(ang)) * a.Radius;
                    var h = Heightmap.FindHeightmap(p);
                    return h != null && h.GetWorldHeight(p, out float hh) ? System.Math.Round(hh, 2) : -1;
                }).ToList();
                return new
                {
                    center = System.Math.Round(zs.GetGroundHeight(c), 2), ring, hmRing,
                    terrainCompPos = tc != null ? tc.transform.position.ToString() : null,
                    heightmapPos = hm != null ? hm.transform.position.ToString() : null,
                    terrainComp = tc != null,
                    operations = tc != null ? (int?)HarmonyLib.Traverse.Create(tc).Field("m_operations").GetValue<int>() : null,
                    owner = tc != null ? (bool?)tc.GetComponent<ZNetView>().IsOwner() : null,
                };
            })
            .WithTitle("Высоты рельефа").WithDescription("Высота рельефа в точке и по кольцу, операции над рельефом.").AsHidden();

            actions.Client<TerrainLevelArgs>("terrain-level", (ctx, a) =>
            {
                var op = PrefabRegistry.RequireTerrainOp(a.Op == "inner" ? VikingFestival.LevelInnerOp : VikingFestival.LevelOp);
                var p = new UnityEngine.Vector3(a.X, 0f, a.Z);
                p.y = a.Y ?? ZoneSystem.instance.GetGroundHeight(p);
                UnityEngine.Object.Instantiate(op.gameObject, p, UnityEngine.Quaternion.identity);
                return new { applied = op.name, y = p.y };
            })
            .WithTitle("Выравнивание рельефа").WithDescription("Применяет операцию рельефа праздника в точке (отладка).").AsHidden();

            actions.Client<NearbyArgs>("nearby-objects", NearbyObjects)
                .WithTitle("Объекты рядом")
                .WithDescription("Сетевые объекты вокруг игрока: количество по префабам и подробности по объектам мода (временные, с видом).")
                .AsHidden();
        }

        public sealed class GroundArgs
        {
            [JsonProperty("x")] [Param("X", Required = true)] public float X { get; set; }
            [JsonProperty("z")] [Param("Z", Required = true)] public float Z { get; set; }
            [JsonProperty("radius")] [Param("Радиус кольца", Min = 0, Max = 100)] public float Radius { get; set; } = 10f;
        }

        public sealed class TerrainLevelArgs
        {
            [JsonProperty("x")] [Param("X", Required = true)] public float X { get; set; }
            [JsonProperty("z")] [Param("Z", Required = true)] public float Z { get; set; }
            [JsonProperty("y")] [Param("Высота уровня")] public float? Y { get; set; }
            [JsonProperty("op")] [Param("outer или inner", Allowed = new[] { "outer", "inner" })] public string Op { get; set; } = "inner";
        }

        public sealed class GodArgs
        {
            [JsonProperty("enabled")] [Param("Включить")] public bool Enabled { get; set; } = true;
        }

        public sealed class NearbyArgs
        {
            [JsonProperty("radius")] [Param("Радиус, м", Min = 1, Max = 200)] public float Radius { get; set; } = 40f;
            [JsonProperty("filter")] [Param("Подстрока имени префаба для подсчёта")] public string Filter { get; set; }
        }

        private static object NearbyObjects(ActionContext ctx, NearbyArgs a)
        {
            var center = ctx.Player.transform.position;
            var counts = new System.Collections.Generic.Dictionary<string, int>();
            var mod = new System.Collections.Generic.List<object>();
            foreach (var nview in UnityEngine.Object.FindObjectsByType<ZNetView>(UnityEngine.FindObjectsSortMode.None))
            {
                if (!nview.IsValid()) continue;
                float dist = UnityEngine.Vector3.Distance(center, nview.transform.position);
                if (dist > a.Radius) continue;
                string name = Utils.GetPrefabName(nview.gameObject);
                if (string.IsNullOrEmpty(a.Filter) || name.IndexOf(a.Filter, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    counts[name] = counts.TryGetValue(name, out int c) ? c + 1 : 1;

                var zdo = nview.GetZDO();
                var remaining = WorldObjects.Remaining(nview);
                int kind = zdo.GetInt(WorldObjects.KindKey, 0);
                if (remaining == null && kind == 0 && !name.StartsWith("StreamerApi.")) continue;
                var moder = nview.GetComponent<ModerVisitBehaviour>();
                mod.Add(new
                {
                    name, distance = System.Math.Round(dist, 1), remaining, kind = kind != 0 ? (int?)kind : null,
                    owner = nview.IsOwner(), leaving = moder != null ? (bool?)moder.IsLeaving : null,
                    invisible = nview.GetComponent<InvisibleEnemyBehaviour>() != null ? (bool?)true : null,
                    y = System.Math.Round(nview.transform.position.y, 2),
                });
            }
            return new { counts = counts.OrderByDescending(kv => kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value), mod };
        }
    }
}
