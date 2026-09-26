using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimStreamerApi
{
    public class VikingPartyBehaviour : MonoBehaviour
    {
        private const int   NpcCount      = 5;
        private const float OrbitRadius   = 4f;
        private const float OrbitSpeed    = 22f;
        private const float Lifetime      = 60f;
        private const float BarrierRadius = 9f;
        private const float BobAmplitude  = 0.12f;
        private const float BobFrequency  = 2.5f;

        private Vector3 _center;
        private Vector3 _tableCenter;
        private readonly List<GameObject> _npcs  = new List<GameObject>();
        private readonly List<GameObject> _props = new List<GameObject>();
        private float _orbitAngle = 0f;

        private static readonly string[] HairItems  =
            { "Hair1", "Hair2", "Hair4", "Hair6", "Hair9", "Hair10", "Hair12" };
        private static readonly string[] BeardItems =
            { "Beard1", "Beard2", "Beard3", "Beard5", "Beard7", "Beard10" };
        private static readonly string[][] Outfits =
        {
            new[] { "HelmetIron",   "ArmorIronChest",    "ArmorIronLegs",      "CapeWolf"  },
            new[] { "HelmetDrake",  "ArmorWolfChest",    "ArmorWolfLegs",      "CapeWolf"  },
            new[] { "HelmetPadded", "ArmorPaddedCuirass","ArmorPaddedGreaves", "CapeLinen" },
        };

        public void Init(Vector3 center, Player owner)
        {
            _center = center;
            StartCoroutine(InitRoutine());
        }

        private IEnumerator InitRoutine()
        {
            ClearVegetation();
            yield return new WaitForSeconds(1f);

            int terrainMask = LayerMask.GetMask("terrain");
            if (terrainMask == 0) terrainMask = ~0;
            if (Physics.Raycast(_center + Vector3.up * 100f, Vector3.down, out RaycastHit groundHit, 300f, terrainMask))
                _center = new Vector3(_center.x, groundHit.point.y, _center.z);

            yield return StartCoroutine(LevelTerrain());

            if (Physics.Raycast(_center + Vector3.up * 10f, Vector3.down, out RaycastHit centerHit, 50f, terrainMask))
                _center = new Vector3(_center.x, centerHit.point.y, _center.z);

            SpawnFloor();
            SpawnCampfire();
            SpawnTable();
            SpawnBarrierTorches();
            SpawnNpcs();
            StartCoroutine(OrbitRoutine());
            StartCoroutine(LifetimeRoutine());
        }

        private void ClearVegetation()
        {
            var cols      = Physics.OverlapSphere(_center, 15f);
            var processed = new HashSet<int>();
            foreach (var col in cols)
            {
                var root = col.transform.root.gameObject;
                if (!processed.Add(root.GetInstanceID())) continue;
                if (root == gameObject) continue;
                if (root.GetComponent<Player>() != null) continue;
                if (root.GetComponent<IDestructible>() == null) continue;

                var zview = root.GetComponent<ZNetView>();
                if (zview != null && zview.IsValid())
                    ZNetScene.instance.Destroy(root);
                else
                    UnityEngine.Object.Destroy(root);
            }
        }

        private IEnumerator LevelTerrain()
        {
            var hmap        = Heightmap.FindHeightmap(_center);
            var terrainComp = hmap?.GetComponent<TerrainComp>();
            var nview       = terrainComp?.GetComponent<ZNetView>();

            if (nview != null && !nview.IsOwner())
            {
                nview.ClaimOwnership();
                yield return new WaitForSeconds(0.5f);
            }

            bool permanent = terrainComp != null && TryBakeTerrainPermanent(terrainComp);
            Log.LogInfo($"[VikingParty] Terrain bake: {(permanent ? "permanent (TerrainComp.m_operations)" : "session-only fallback (TerrainModifier)")}");

            if (!permanent)
            {
                var goOuter = new GameObject("VikingTerrainMod_Outer");
                UnityEngine.Object.DontDestroyOnLoad(goOuter);
                goOuter.transform.position = _center;
                var outer            = goOuter.AddComponent<TerrainModifier>();
                outer.m_level        = true;
                outer.m_levelOffset  = 0f;
                outer.m_levelRadius  = 15f;
                outer.m_smooth       = true;
                outer.m_smoothRadius = 10f;
                outer.m_square       = false;

                var goInner = new GameObject("VikingTerrainMod_Inner");
                UnityEngine.Object.DontDestroyOnLoad(goInner);
                goInner.transform.position = _center;
                var inner            = goInner.AddComponent<TerrainModifier>();
                inner.m_level        = true;
                inner.m_levelOffset  = 0f;
                inner.m_levelRadius  = 9f;
                inner.m_smooth       = true;
                inner.m_smoothRadius = 1f;
                inner.m_square       = false;

                var paintCliff = typeof(TerrainModifier).GetField("m_paintCliff");
                paintCliff?.SetValue(inner, true);
            }

            yield return null;
        }

        private bool TryBakeTerrainPermanent(TerrainComp comp)
        {
            var opsField = AccessTools.Field(typeof(TerrainComp), "m_operations");
            if (opsField == null)
            {
                Log.LogWarning("[VikingParty] TerrainComp.m_operations not found");
                return false;
            }

            var opType = typeof(TerrainComp).GetNestedType("Operation",
                BindingFlags.Public | BindingFlags.NonPublic);
            if (opType == null)
            {
                Log.LogWarning("[VikingParty] TerrainComp.Operation nested type not found");
                return false;
            }

            var opOuter = Activator.CreateInstance(opType);
            TrySetEnumField(opType, opOuter, "m_type", "Level");
            SetOpField(opType, opOuter, "m_pos",          _center);
            SetOpField(opType, opOuter, "m_level",        true);
            SetOpField(opType, opOuter, "m_levelOffset",  0f);
            SetOpField(opType, opOuter, "m_radius",       15f);
            SetOpField(opType, opOuter, "m_square",       false);
            SetOpField(opType, opOuter, "m_smooth",       true);
            SetOpField(opType, opOuter, "m_smoothRadius", 10f);

            var opInner = Activator.CreateInstance(opType);
            TrySetEnumField(opType, opInner, "m_type", "Level");
            SetOpField(opType, opInner, "m_pos",          _center);
            SetOpField(opType, opInner, "m_level",        true);
            SetOpField(opType, opInner, "m_levelOffset",  0f);
            SetOpField(opType, opInner, "m_radius",       9f);
            SetOpField(opType, opInner, "m_square",       false);
            SetOpField(opType, opInner, "m_smooth",       true);
            SetOpField(opType, opInner, "m_smoothRadius", 1f);

            var opsList = opsField.GetValue(comp);
            var addMethod = opsList?.GetType().GetMethod("Add");
            addMethod?.Invoke(opsList, new[] { opOuter });
            addMethod?.Invoke(opsList, new[] { opInner });

            var saveMethod = AccessTools.Method(typeof(TerrainComp), "Save");
            if (saveMethod == null)
            {
                Log.LogWarning("[VikingParty] TerrainComp.Save not found");
                return false;
            }
            saveMethod.Invoke(comp, null);

            comp.GetComponent<Heightmap>()?.Poke();
            return true;
        }

        private static void TrySetEnumField(Type opType, object op, string fieldName, string valueName)
        {
            var field = opType.GetField(fieldName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return;
            try { field.SetValue(op, Enum.Parse(field.FieldType, valueName)); }
            catch (Exception e) { Log.LogWarning($"[VikingParty] m_type set failed: {e.Message}"); }
        }

        private static void SetOpField(Type type, object obj, string name, object value)
        {
            var field = type.GetField(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field != null)
                field.SetValue(obj, value);
            else
                Log.LogWarning($"[VikingParty] Operation field not found: {name}");
        }

        private void SpawnCampfire()
        {
            var prefab = ZNetScene.instance?.GetPrefab("piece_bonfire")
                      ?? ZNetScene.instance?.GetPrefab("Campfire");
            if (prefab == null) return;
            _props.Add(GameObject.Instantiate(prefab, _center, Quaternion.identity));
        }

        private void SpawnTable()
        {
            Vector3 tablePos = _center + new Vector3(2.8f, 0f, 0f);

            int terrainMask = LayerMask.GetMask("terrain");
            if (terrainMask == 0) terrainMask = ~0;
            if (Physics.Raycast(tablePos + Vector3.up * 20f, Vector3.down, out RaycastHit th, 50f, terrainMask))
                tablePos.y = th.point.y;

            _tableCenter = tablePos;

            var tablePrefab = ZNetScene.instance?.GetPrefab("piece_table_oak")
                           ?? ZNetScene.instance?.GetPrefab("piece_table");
            if (tablePrefab != null)
                _props.Add(GameObject.Instantiate(tablePrefab, tablePos, Quaternion.identity));
            else
                Log.LogWarning("[VikingParty] No table prefab found");

            StartCoroutine(SpawnFoodDirectly(tablePos));
        }

        private void SpawnFloor()
        {
            var prefab = ZNetScene.instance?.GetPrefab("wood_floor");
            if (prefab == null)
            {
                Log.LogWarning("[VikingParty] Prefab 'wood_floor' not found — floor skipped");
                return;
            }

            const float tileSize = 2f;
            float floorRadius = BarrierRadius;
            float inclRadius  = floorRadius + tileSize * 0.5f;
            int   steps       = Mathf.CeilToInt(inclRadius / tileSize);

            int terrainMask = LayerMask.GetMask("terrain");
            if (terrainMask == 0) terrainMask = ~0;

            for (int ix = -steps; ix <= steps; ix++)
            {
                for (int iz = -steps; iz <= steps; iz++)
                {
                    float x = ix * tileSize;
                    float z = iz * tileSize;
                    if (x * x + z * z > inclRadius * inclRadius) continue;

                    Vector3 pos = _center + new Vector3(x, 0f, z);
                    if (Physics.Raycast(pos + Vector3.up * 10f, Vector3.down, out RaycastHit hit, 30f, terrainMask))
                        pos.y = hit.point.y;
                    else if (Physics.Raycast(pos + Vector3.up * 10f, Vector3.down, out hit, 30f))
                        pos.y = hit.point.y;

                    var go = GameObject.Instantiate(prefab, pos, Quaternion.identity);

                    var wearNTear = go.GetComponent<WearNTear>();
                    if (wearNTear != null)
                    {
                        wearNTear.m_health        = 1e9f;
                        wearNTear.m_noRoofWear    = true;
                        wearNTear.m_noSupportWear = true;
                    }

                    _props.Add(go);
                }
            }

            var clutter = ClutterSystem.instance;
            if (clutter != null)
            {
                var clearAll = typeof(ClutterSystem).GetMethod("ClearAll",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                clearAll?.Invoke(clutter, null);
            }
        }

        private void SpawnBarrierTorches()
        {
            var torchPrefab = ZNetScene.instance?.GetPrefab("piece_groundtorch");
            if (torchPrefab == null) return;

            int terrainMask = LayerMask.GetMask("terrain");
            if (terrainMask == 0) terrainMask = ~0;

            const int count = 8;
            for (int i = 0; i < count; i++)
            {
                float   angle = i * (Mathf.PI * 2f / count);
                Vector3 pos   = _center + new Vector3(
                    Mathf.Cos(angle) * BarrierRadius, 0f, Mathf.Sin(angle) * BarrierRadius);

                if (Physics.Raycast(pos + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, terrainMask))
                    pos = hit.point;
                else if (Physics.Raycast(pos + Vector3.up * 50f, Vector3.down, out hit, 200f))
                    pos = hit.point;

                var go = GameObject.Instantiate(torchPrefab, pos, Quaternion.identity);

                var wearNTear = go.GetComponent<WearNTear>();
                if (wearNTear != null)
                {
                    wearNTear.m_health        = 1e9f;
                    wearNTear.m_noRoofWear    = true;
                    wearNTear.m_noSupportWear = true;
                }

                _props.Add(go);
            }
        }

        private void SpawnNpcs()
        {
            var prefab = ZNetScene.instance?.GetPrefab("StreamerApi.VikingPartyNPC");
            if (prefab == null) { Log.LogWarning("[VikingParty] VikingPartyNPC prefab not found"); return; }

            int terrainMask = LayerMask.GetMask("terrain");
            if (terrainMask == 0) terrainMask = ~0;

            for (int i = 0; i < NpcCount; i++)
            {
                float phase = i * (Mathf.PI * 2f / NpcCount);
                Vector3 pos = new Vector3(
                    _tableCenter.x + Mathf.Cos(phase) * OrbitRadius,
                    _tableCenter.y,
                    _tableCenter.z + Mathf.Sin(phase) * OrbitRadius);

                if (Physics.Raycast(pos + Vector3.up * 20f, Vector3.down, out RaycastHit th, 60f, terrainMask))
                    pos.y = th.point.y;

                var go = GameObject.Instantiate(prefab, pos, Quaternion.identity);

                var character = go.GetComponent<Character>();
                if (character != null)
                {
                    character.m_faction  = Character.Faction.Players;
                    character.m_hideHud  = true;
                    character.enabled    = false;
                }

                var animator = go.GetComponent<Animator>();
                if (animator != null) animator.applyRootMotion = false;

                ApplyRandomAppearance(go);
                TryStartDance(go);
                _npcs.Add(go);
            }
        }

        private static readonly System.Reflection.MethodInfo VisUpdateVisuals =
            typeof(VisEquipment).GetMethod("UpdateVisuals",
                BindingFlags.Instance | BindingFlags.NonPublic);

        private static void ApplyRandomAppearance(GameObject npc)
        {
            var vis = npc.GetComponent<VisEquipment>();
            if (vis == null) { Log.LogWarning("[VikingParty] VisEquipment missing on NPC"); return; }

            vis.SetHairItem(HairItems[UnityEngine.Random.Range(0, HairItems.Length)].GetStableHashCode());
            vis.SetBeardItem(BeardItems[UnityEngine.Random.Range(0, BeardItems.Length)].GetStableHashCode());

            vis.SetHairColor(new Vector3(
                UnityEngine.Random.Range(0.3f, 1.0f),
                UnityEngine.Random.Range(0.15f, 0.65f),
                UnityEngine.Random.Range(0.0f, 0.25f)));

            vis.SetSkinColor(new Vector3(
                UnityEngine.Random.Range(0.8f, 1.0f),
                UnityEngine.Random.Range(0.65f, 0.85f),
                UnityEngine.Random.Range(0.5f, 0.75f)));

            var outfit    = Outfits[UnityEngine.Random.Range(0, Outfits.Length)];
            vis.SetHelmetItem(outfit[0].GetStableHashCode());
            vis.SetChestItem(outfit[1].GetStableHashCode());
            vis.SetLegItem(outfit[2].GetStableHashCode());
            vis.SetShoulderItem(outfit[3].GetStableHashCode(), 0, 1);

            try { VisUpdateVisuals?.Invoke(vis, null); }
            catch (System.Exception ex) { Log.LogError($"[VikingParty] UpdateVisuals threw: {ex.InnerException?.Message ?? ex.Message}"); }
        }

        private static void TryStartDance(GameObject npc)
        {
            npc.SendMessage("SetTrigger", "emote_dance", SendMessageOptions.DontRequireReceiver);
        }

        private IEnumerator OrbitRoutine()
        {
            while (this != null)
            {
                _orbitAngle += OrbitSpeed * Time.deltaTime;
                float t = Time.time;

                for (int i = 0; i < _npcs.Count; i++)
                {
                    var npc = _npcs[i];
                    if (npc == null) continue;

                    float phase   = (_orbitAngle + i * (360f / NpcCount)) * Mathf.Deg2Rad;
                    float wobble  = Mathf.Sin(t * 1.5f + i * 1.2f) * 0.1f;
                    float radDist = OrbitRadius + Mathf.Sin(t * 0.8f + i) * 0.35f;

                    Vector3 pos = new Vector3(
                        _tableCenter.x + Mathf.Cos(phase + wobble) * radDist,
                        _tableCenter.y + Mathf.Sin(t * BobFrequency + i) * BobAmplitude,
                        _tableCenter.z + Mathf.Sin(phase + wobble) * radDist);

                    npc.transform.position = pos;

                    Vector3 dir = new Vector3(_tableCenter.x - pos.x, 0f, _tableCenter.z - pos.z);
                    if (dir != Vector3.zero)
                        npc.transform.rotation = Quaternion.LookRotation(dir.normalized) *
                            Quaternion.Euler(0f, Mathf.Sin(t * 2f + i) * 12f, 0f);
                }

                yield return null;
            }
        }

        private IEnumerator LifetimeRoutine()
        {
            yield return new WaitForSeconds(Lifetime);

            Log.LogInfo("[VikingParty] Тусовка завершилась — викинги расходятся.");

            foreach (var npc in _npcs)
                if (npc != null) UnityEngine.Object.Destroy(npc);

            UnityEngine.Object.Destroy(gameObject);
        }

        private IEnumerator SpawnFoodDirectly(Vector3 tablePos)
        {
            yield return new WaitForSeconds(0.6f);

            float topY = tablePos.y + 0.9f;
            int pieceMask = LayerMask.GetMask("piece");
            if (pieceMask != 0 && Physics.Raycast(tablePos + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 10f, pieceMask))
                topY = hit.point.y + 0.02f;

            string[] items =
            {
                // Meats
                "CookedMeat",       "CookedLoxMeat",    "NeckTailGrilled",  "CookedWolfMeat",   "CookedMeat",
                "CookedLoxMeat",    "NeckTailGrilled",  "CookedMeat",       "CookedLoxMeat",    "NeckTailGrilled",
                // Stews & pies
                "CarrotSoup",       "TurnipStew",       "SerpentStew",      "LoxPie",           "FishWraps",
                "BloodPudding",     "CarrotSoup",       "TurnipStew",       "LoxPie",           "FishWraps",
                // Drinks, honey, berries
                "Honey",            "MeadHealthMedium", "MeadStaminaMedium","Raspberry",        "Blueberries",
                "Mushroom",         "Honey",            "MeadHealthMedium", "Blueberries",      "MeadStaminaMedium",
            };
            // 3 rows (Z = -0.4, 0, +0.4) × 10 cols (X = -2.7..+2.7 step 0.6)
            float[] xCols = { -2.7f, -2.1f, -1.5f, -0.9f, -0.3f, 0.3f, 0.9f, 1.5f, 2.1f, 2.7f };
            float[] zRows = { -0.4f, 0f, 0.4f };
            var spotList = new System.Collections.Generic.List<Vector3>();
            foreach (float z in zRows)
                foreach (float x in xCols)
                    spotList.Add(new Vector3(x, 0f, z));
            Vector3[] spots = spotList.ToArray();

            for (int i = 0; i < items.Length; i++)
            {
                var prefab = ZNetScene.instance?.GetPrefab(items[i]);
                if (prefab == null) { Log.LogWarning($"[VikingParty] Food prefab missing: {items[i]}"); continue; }

                Vector3 pos = new Vector3(tablePos.x + spots[i].x, topY, tablePos.z + spots[i].z);
                var go = GameObject.Instantiate(prefab, pos, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));

                // Kinematic so it stays on the table; m_autoPickup=false so it won't fly into inventory
                var rb = go.GetComponent<Rigidbody>();
                if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }

                var drop = go.GetComponent<ItemDrop>();
                if (drop != null) drop.m_autoPickup = false;

                _props.Add(go);
            }
        }
    }
}
