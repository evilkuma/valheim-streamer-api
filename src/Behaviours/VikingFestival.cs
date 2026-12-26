using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using UnityEngine;
using ValheimStreamerApi.Core;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi
{
    /// <summary>
    /// Праздник викингов: площадка с полом, костром, столом с едой и факелами (остаются навсегда)
    /// и танцующие NPC (временные). Место ищется свободным от построек и камней; растительность
    /// из белого списка вырубается, земля выравнивается синхронизируемой операцией рельефа.
    /// </summary>
    public static class VikingFestival
    {
        public const string NpcPrefab     = "StreamerApi.VikingPartyNPC";
        public const string LevelOp       = "StreamerApi.FestivalLevel";
        public const string LevelInnerOp  = "StreamerApi.FestivalLevelInner";
        public const string FoodKind      = "festival_food";
        public const float  NpcLifetime   = 60f;
        public const float  BarrierRadius = 9f;
        private const float ClearRadius   = 12f;
        private const float MaxHeightDiff = 6f;
        private const float MaxClearableRock = 6f;

        private static readonly float[] Distances = { 15f, 20f, 12f, 25f, 30f, 40f };

        public sealed class Plan
        {
            public Vector3 Center;
            public List<ZNetView> Vegetation = new List<ZNetView>();
        }

        public sealed class Result
        {
            public Vector3 Center;
            public int     Cleared;
            public float   LevelDeviation;   // макс. отклонение рельефа площадки от центра после выравнивания
            public int     Floor;
        }

        public static void Define()
        {
            // Внешняя: выравнивание с плавным переходом к окружающему рельефу
            PrefabRegistry.RegisterTerrainOp(LevelOp, s =>
            {
                s.m_level        = true;
                s.m_levelRadius  = BarrierRadius + 3f;
                s.m_square       = false;
                s.m_smooth       = true;
                s.m_smoothRadius = BarrierRadius + 8f;
                s.m_smoothPower  = 3f;
                s.m_paintCleared = false;
            });
            // Внутренняя: ровная площадка (сглаживание внешней подъедает край) и вытоптанная земля
            PrefabRegistry.RegisterTerrainOp(LevelInnerOp, s =>
            {
                s.m_level         = true;
                s.m_levelRadius   = BarrierRadius + 1.5f;
                s.m_square        = false;
                s.m_smooth        = false;
                s.m_paintCleared  = true;
                s.m_paintType     = TerrainModifier.PaintType.Dirt;
                s.m_paintRadius   = BarrierRadius + 1f;
                s.m_paintStrength = 1f;
            });

            WorldObjects.OnKind(FoodKind, nview =>
            {
                var drop = nview.GetComponent<ItemDrop>();
                if (drop != null) drop.m_autoPickup = false;
            });
        }

        /// <summary>Ищет место для праздника перед игроком; null — места нет (причины в reasons).</summary>
        public static Plan FindSpot(Player player, Dictionary<string, int> reasons)
        {
            var forward = Vector3.Scale(player.transform.forward, new Vector3(1f, 0f, 1f));
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            forward.Normalize();

            foreach (float dist in Distances)
            {
                // 0°, ±45°, ±90°, ±135°, 180° — сначала перед игроком
                for (int k = 0; k < 8; k++)
                {
                    float angle = (k + 1) / 2 * 45f * (k % 2 == 0 ? 1f : -1f);
                    var dir = Quaternion.Euler(0f, angle, 0f) * forward;
                    var plan = TryPlan(player.transform.position + dir * dist, out string reason);
                    if (plan != null) return plan;
                    reasons[reason] = reasons.TryGetValue(reason, out int c) ? c + 1 : 1;
                }
            }
            return null;
        }

        private static Plan TryPlan(Vector3 pos, out string reason)
        {
            var zs = ZoneSystem.instance;
            reason = null;
            if (Location.IsInsideNoBuildLocation(pos)) { reason = "no_build_location"; return null; }

            // Перепад высот и вода по кольцу точек
            float min = float.MaxValue, max = float.MinValue, sum = 0f;
            int n = 0;
            foreach (var p in SamplePoints(pos))
            {
                if (!zs.GetGroundHeight(p, out float h)) { reason = "not_loaded"; return null; }
                if (h < zs.m_waterLevel + 0.6f) { reason = "water"; return null; }
                min = Mathf.Min(min, h);
                max = Mathf.Max(max, h);
                sum += h;
                n++;
            }
            if (max - min > MaxHeightDiff) { reason = "slope"; return null; }

            var plan = new Plan { Center = new Vector3(pos.x, sum / n, pos.z) };
            var seen = new HashSet<ZNetView>();
            foreach (var col in Physics.OverlapSphere(plan.Center, ClearRadius))
            {
                var nview = col.GetComponentInParent<ZNetView>();
                if (nview == null || !nview.IsValid()) continue;
                var go = nview.gameObject;
                if (go.GetComponent<Character>() != null || go.GetComponent<ItemDrop>() != null) continue;
                if (IsVegetation(go) || IsSmallRock(go, col)) { if (seen.Add(nview)) plan.Vegetation.Add(nview); continue; }

                // Постройки держим на расстоянии ClearRadius, камни и руду — только вне площадки
                float limit = IsBuilding(go) ? ClearRadius : (IsObstacle(go) ? BarrierRadius + 0.5f : -1f);
                if (limit > 0f && Mathf.Sqrt(col.bounds.SqrDistance(plan.Center)) < limit)
                {
                    reason = "blocked:" + Utils.GetPrefabName(go);
                    return null;
                }
            }
            return plan;
        }

        private static IEnumerable<Vector3> SamplePoints(Vector3 center)
        {
            yield return center;
            for (int i = 0; i < 12; i++)
            {
                float a = Mathf.PI * 2f * i / 12;
                yield return center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (BarrierRadius + 1f);
            }
        }

        /// <summary>Белый список: деревья, пни, брёвна, кусты, собираемое.</summary>
        private static bool IsVegetation(GameObject go)
        {
            if (go.GetComponent<Piece>() != null) return false;
            if (go.GetComponent<TreeBase>() != null || go.GetComponent<TreeLog>() != null) return true;
            if (go.GetComponent<Pickable>() != null || go.GetComponent<PickableItem>() != null) return true;
            var d = go.GetComponent<Destructible>();
            return d != null && d.m_destructibleType == DestructibleType.Tree;
        }

        /// <summary>Мелкий природный камень (не жила руды, не постройка) — убираем вместе с растительностью.</summary>
        private static bool IsSmallRock(GameObject go, Collider col)
        {
            if (IsBuilding(go) || go.GetComponent<MineRock>() != null || go.GetComponent<MineRock5>() != null) return false;
            var d = go.GetComponent<Destructible>();
            if (d == null) return false;
            var size = col.bounds.size;
            return Mathf.Max(size.x, size.z) <= MaxClearableRock;
        }

        /// <summary>Постройки, сундуки, корабли — рядом с ними праздник не ставим.</summary>
        private static bool IsBuilding(GameObject go)
        {
            return go.GetComponent<Piece>() != null
                || go.GetComponent<WearNTear>() != null
                || go.GetComponent<Container>() != null
                || go.GetComponent<Ship>() != null;
        }

        /// <summary>Камни, руда и прочее разрушаемое — не ломаем; на площадке быть не должно.</summary>
        private static bool IsObstacle(GameObject go)
        {
            return go.GetComponent<MineRock>() != null
                || go.GetComponent<MineRock5>() != null
                || go.GetComponent<Destructible>() != null;
        }

        /// <summary>Строит праздник (~1,5 с). Завершается, когда всё поставлено.</summary>
        public static Task<Result> Build(Player player, Plan plan)
        {
            PrefabRegistry.Require(NpcPrefab);
            var levelOps = new[] { PrefabRegistry.RequireTerrainOp(LevelOp), PrefabRegistry.RequireTerrainOp(LevelInnerOp) };

            var result = new Result { Center = plan.Center };
            foreach (var nview in plan.Vegetation)
            {
                if (nview == null || !nview.IsValid()) continue;
                if (!nview.IsOwner()) nview.ClaimOwnership();
                ZNetScene.instance.Destroy(nview.gameObject);
                result.Cleared++;
            }

            var tcs = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
            Coroutines.Start(BuildRoutine(plan.Center, levelOps, result, tcs));
            return tcs.Task;
        }

        private static IEnumerator BuildRoutine(Vector3 center, TerrainOp[] levelOps, Result result, TaskCompletionSource<Result> tcs)
        {
            // Операции — в разных кадрах: следующая читает высоты карты, а та пересобирается
            // только после предыдущей (иначе дельты складываются неверно).
            foreach (var op in levelOps)
            {
                Object.Instantiate(op.gameObject, center, Quaternion.identity);
                yield return new WaitForSeconds(0.3f);
            }
            ClutterSystem.instance?.ResetGrass(center, BarrierRadius + 2f);

            result.LevelDeviation = SamplePoints(center)
                .Select(p => Mathf.Abs(ZoneSystem.instance.GetGroundHeight(p) - center.y)).Max();

            result.Floor = SpawnFloor(center);
            Spawn(new[] { "bonfire", "fire_pit" }, Ground(center), Quaternion.identity);
            var tableCenter = Ground(center + new Vector3(2.8f, 0f, 0f));
            Spawn(new[] { "piece_table_oak", "piece_table" }, tableCenter, Quaternion.identity);
            SpawnTorches(center);
            SpawnNpcs(tableCenter);

            yield return new WaitForSeconds(0.6f);
            SpawnFood(tableCenter);
            tcs.TrySetResult(result);
        }

        /// <summary>Точка на рельефе (без деревьев и камней).</summary>
        private static Vector3 Ground(Vector3 p) => new Vector3(p.x, ZoneSystem.instance.GetGroundHeight(p), p.z);

        private static GameObject Spawn(string[] names, Vector3 pos, Quaternion rot)
        {
            foreach (var name in names)
                if (ZNetScene.instance.GetPrefab(name) != null) return Spawn(name, pos, rot);
            return Spawn(names[0], pos, rot);
        }

        private static GameObject Spawn(string prefabName, Vector3 pos, Quaternion rot)
        {
            var prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (prefab == null) { Log.LogWarning($"[Festival] нет префаба {prefabName}"); return null; }
            return Object.Instantiate(prefab, pos, rot);
        }

        private static int SpawnFloor(Vector3 center)
        {
            int placed = 0;
            const float tile = 2f;
            float r = BarrierRadius + tile * 0.5f;
            int steps = Mathf.CeilToInt(r / tile);
            for (int ix = -steps; ix <= steps; ix++)
                for (int iz = -steps; iz <= steps; iz++)
                {
                    float x = ix * tile, z = iz * tile;
                    if (x * x + z * z > r * r) continue;
                    if (Spawn("wood_floor", Ground(center + new Vector3(x, 0f, z)), Quaternion.identity) != null) placed++;
                }
            return placed;
        }

        private static void SpawnTorches(Vector3 center)
        {
            const int count = 8;
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.PI * 2f * i / count;
                Spawn("piece_groundtorch", Ground(center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * BarrierRadius), Quaternion.identity);
            }
        }

        private static void SpawnNpcs(Vector3 tableCenter)
        {
            var prefab = ZNetScene.instance.GetPrefab(NpcPrefab);
            for (int i = 0; i < FestivalNpcBehaviour.Count; i++)
            {
                var go = Object.Instantiate(prefab, tableCenter, Quaternion.identity);
                go.GetComponent<FestivalNpcBehaviour>()?.Init(tableCenter, i);
                WorldObjects.MakeTemporary(go, NpcLifetime);
            }
        }

        private static readonly string[] Food =
        {
            "CookedMeat",  "CookedLoxMeat",    "NeckTailGrilled",   "CookedWolfMeat", "CookedMeat",
            "CookedLoxMeat","NeckTailGrilled", "CookedMeat",        "CookedLoxMeat",  "NeckTailGrilled",
            "CarrotSoup",  "TurnipStew",       "SerpentStew",       "LoxPie",         "FishWraps",
            "BloodPudding","CarrotSoup",       "TurnipStew",        "LoxPie",         "FishWraps",
            "Honey",       "MeadHealthMedium", "MeadStaminaMedium", "Raspberry",      "Blueberries",
            "Mushroom",    "Honey",            "MeadHealthMedium",  "Blueberries",    "MeadStaminaMedium",
        };

        private static void SpawnFood(Vector3 tablePos)
        {
            float topY = tablePos.y + 0.9f;
            int pieceMask = LayerMask.GetMask("piece");
            if (pieceMask != 0 && Physics.Raycast(tablePos + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 10f, pieceMask))
                topY = hit.point.y + 0.02f;

            float[] xCols = { -2.7f, -2.1f, -1.5f, -0.9f, -0.3f, 0.3f, 0.9f, 1.5f, 2.1f, 2.7f };
            float[] zRows = { -0.4f, 0f, 0.4f };
            for (int i = 0; i < Food.Length; i++)
            {
                var prefab = ObjectDB.instance.GetItemPrefab(Food[i]);
                if (prefab == null) continue;
                var pos = new Vector3(tablePos.x + xCols[i % 10], topY, tablePos.z + zRows[i / 10]);
                var drop = ItemDrop.DropItem(Spawner.MakeItem(prefab, 1, 1), 1, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                var rb = drop.GetComponent<Rigidbody>();
                if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
                WorldObjects.SetKind(drop.gameObject, FoodKind);
            }
        }
    }

    /// <summary>
    /// Танцующий NPC праздника. Позиция считается из времени мира и параметров в ZDO,
    /// поэтому все клиенты видят одинаковый хоровод без синхронизации трансформа.
    /// </summary>
    public class FestivalNpcBehaviour : MonoBehaviour
    {
        public const int Count = 5;
        private const float OrbitRadius  = 4f;
        private const float OrbitSpeed   = 22f;   // градусов в секунду
        private const float BobAmplitude = 0.12f;
        private const float BobFrequency = 2.5f;

        private static readonly int CenterKey = "StreamerApi.FestivalCenter".GetStableHashCode();
        private static readonly int IndexKey  = "StreamerApi.FestivalIndex".GetStableHashCode();
        private static readonly int StartKey  = "StreamerApi.FestivalStart".GetStableHashCode();

        private static readonly string[] HairItems  = { "Hair1", "Hair2", "Hair4", "Hair6", "Hair9", "Hair10", "Hair12" };
        private static readonly string[] BeardItems = { "Beard1", "Beard2", "Beard3", "Beard5", "Beard7", "Beard10" };
        private static readonly string[][] Outfits =
        {
            new[] { "HelmetIron",   "ArmorIronChest",     "ArmorIronLegs",      "CapeWolf"  },
            new[] { "HelmetDrake",  "ArmorWolfChest",     "ArmorWolfLegs",      "CapeWolf"  },
            new[] { "HelmetPadded", "ArmorPaddedCuirass", "ArmorPaddedGreaves", "CapeLinen" },
        };

        private ZNetView _nview;
        private bool     _ready;
        private Vector3  _center;
        private int      _index;
        private long     _startMs;

        private void Awake()
        {
            _nview = GetComponent<ZNetView>();
            var character = GetComponent<Character>();
            if (character != null)
            {
                character.m_faction = Character.Faction.Players;
                character.m_hideHud = true;
                character.enabled   = false;
            }
            var animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
        }

        public void Init(Vector3 tableCenter, int index)
        {
            var zdo = _nview.GetZDO();
            zdo.Set(CenterKey, tableCenter);
            zdo.Set(IndexKey, index);
            zdo.Set(StartKey, WorldObjects.NowMs);
            ApplyRandomAppearance();
            LoadState();
            GetComponent<ZSyncAnimation>()?.SetTrigger("emote_dance");
        }

        private bool LoadState()
        {
            var zdo = _nview.GetZDO();
            _startMs = zdo.GetLong(StartKey, 0L);
            if (_startMs == 0) return false;
            _center = zdo.GetVec3(CenterKey, transform.position);
            _index  = zdo.GetInt(IndexKey, 0);
            _ready  = true;
            return true;
        }

        private void Update()
        {
            if (_nview == null || !_nview.IsValid()) return;
            if (!_ready)
            {
                if (LoadState())
                    GetComponentInChildren<Animator>()?.SetTrigger("emote_dance");
                else
                {
                    // NPC старой версии мода — без параметров хоровода; владелец удаляет
                    if (_nview.IsOwner()) ZNetScene.instance.Destroy(gameObject);
                    return;
                }
            }

            float t = (WorldObjects.NowMs - _startMs) / 1000f;
            float phase   = (OrbitSpeed * t + _index * (360f / Count)) * Mathf.Deg2Rad;
            float wobble  = Mathf.Sin(t * 1.5f + _index * 1.2f) * 0.1f;
            float radDist = OrbitRadius + Mathf.Sin(t * 0.8f + _index) * 0.35f;

            var pos = new Vector3(
                _center.x + Mathf.Cos(phase + wobble) * radDist,
                _center.y + Mathf.Sin(t * BobFrequency + _index) * BobAmplitude,
                _center.z + Mathf.Sin(phase + wobble) * radDist);
            transform.position = pos;

            var dir = new Vector3(_center.x - pos.x, 0f, _center.z - pos.z);
            if (dir.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(dir.normalized) *
                                     Quaternion.Euler(0f, Mathf.Sin(t * 2f + _index) * 12f, 0f);
        }

        private void ApplyRandomAppearance()
        {
            var vis = GetComponent<VisEquipment>();
            if (vis == null) return;
            vis.SetHairItem(HairItems[Random.Range(0, HairItems.Length)].GetStableHashCode());
            vis.SetBeardItem(BeardItems[Random.Range(0, BeardItems.Length)].GetStableHashCode());
            vis.SetHairColor(new Vector3(Random.Range(0.3f, 1f), Random.Range(0.15f, 0.65f), Random.Range(0f, 0.25f)));
            vis.SetSkinColor(new Vector3(Random.Range(0.8f, 1f), Random.Range(0.65f, 0.85f), Random.Range(0.5f, 0.75f)));
            var outfit = Outfits[Random.Range(0, Outfits.Length)];
            vis.SetHelmetItem(outfit[0].GetStableHashCode());
            vis.SetChestItem(outfit[1].GetStableHashCode());
            vis.SetLegItem(outfit[2].GetStableHashCode());
            vis.SetShoulderItem(outfit[3].GetStableHashCode(), 0, 1);
        }
    }
}
