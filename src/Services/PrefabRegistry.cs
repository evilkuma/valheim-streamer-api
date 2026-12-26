using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimStreamerApi.Core;

namespace ValheimStreamerApi.Services
{
    /// <summary>
    /// Собственные префабы мода — клоны ванильных. Клон создаётся один раз за запуск игры
    /// и регистрируется в ZNetScene при каждой загрузке мира. Если исходного префаба нет
    /// (обновление игры), префаб помечается недоступным: действия отвечают unavailable,
    /// а _meta/status показывает причину.
    /// </summary>
    public static class PrefabRegistry
    {
        private sealed class Entry
        {
            public string             Name;
            public string             Source;
            public Action<GameObject> Configure;
            public GameObject         Clone;
        }

        private sealed class TerrainOpEntry
        {
            public string                    Name;
            public Action<TerrainOp.Settings> Configure;
            public TerrainOp                 Prefab;
        }

        private static readonly List<Entry>          Entries    = new List<Entry>();
        private static readonly List<TerrainOpEntry> TerrainOps = new List<TerrainOpEntry>();
        private static readonly Dictionary<string, string> Missing = new Dictionary<string, string>();
        private static GameObject _parent;

        private static readonly AccessTools.FieldRef<ZNetScene, Dictionary<int, GameObject>> NamedPrefabs =
            AccessTools.FieldRefAccess<ZNetScene, Dictionary<int, GameObject>>("m_namedPrefabs");

        /// <summary>Недоступные префабы: имя → причина.</summary>
        public static IReadOnlyDictionary<string, string> Unavailable => Missing;

        private static Transform Parent
        {
            get
            {
                if (_parent == null)
                {
                    _parent = new GameObject("StreamerApi_Prefabs");
                    UnityEngine.Object.DontDestroyOnLoad(_parent);
                    _parent.SetActive(false);
                }
                return _parent.transform;
            }
        }

        /// <summary>Объявляет клон: name — имя нового префаба, source — ванильный исходник.</summary>
        public static void RegisterClone(string name, string source, Action<GameObject> configure)
        {
            Entries.Add(new Entry { Name = name, Source = source, Configure = configure });
        }

        /// <summary>Объявляет операцию над рельефом (синхронизируется по хэшу имени через ObjectDB).</summary>
        public static void RegisterTerrainOp(string name, Action<TerrainOp.Settings> configure)
        {
            TerrainOps.Add(new TerrainOpEntry { Name = name, Configure = configure });
        }

        /// <summary>Префаб из ZNetScene или ApiException(unavailable).</summary>
        public static GameObject Require(string name)
        {
            if (Missing.TryGetValue(name, out var reason))
                throw new ApiException(ErrorCodes.Unavailable, $"Префаб {name} недоступен: {reason}");
            var prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(name) : null;
            if (prefab == null)
                throw new ApiException(ErrorCodes.Unavailable, $"Префаб {name} не найден");
            return prefab;
        }

        public static TerrainOp RequireTerrainOp(string name)
        {
            foreach (var e in TerrainOps)
                if (e.Name == name && e.Prefab != null) return e.Prefab;
            throw new ApiException(ErrorCodes.Unavailable, $"Операция рельефа {name} недоступна");
        }

        [HarmonyPatch(typeof(ZNetScene), "Awake")]
        private static class ZNetSceneAwakePatch
        {
            [HarmonyPostfix]
            private static void Postfix(ZNetScene __instance)
            {
                var named = NamedPrefabs(__instance);
                foreach (var e in Entries)
                {
                    if (e.Clone == null && !Missing.ContainsKey(e.Name))
                        e.Clone = CreateClone(__instance, e);
                    if (e.Clone == null) continue;

                    named[e.Name.GetStableHashCode()] = e.Clone;
                    if (!__instance.m_prefabs.Contains(e.Clone)) __instance.m_prefabs.Add(e.Clone);
                }
            }
        }

        private static GameObject CreateClone(ZNetScene scene, Entry e)
        {
            var source = scene.GetPrefab(e.Source);
            if (source == null)
            {
                Missing[e.Name] = $"нет исходного префаба {e.Source}";
                Log.LogError($"[Prefabs] {e.Name}: исходный префаб {e.Source} не найден — функция отключена");
                return null;
            }

            var clone = UnityEngine.Object.Instantiate(source, Parent);
            clone.name = e.Name;
            try
            {
                e.Configure?.Invoke(clone);
            }
            catch (Exception ex)
            {
                Missing[e.Name] = $"ошибка настройки: {ex.Message}";
                Log.LogError($"[Prefabs] {e.Name}: ошибка настройки клона: {ex}");
                UnityEngine.Object.Destroy(clone);
                return null;
            }
            Log.LogInfo($"[Prefabs] {e.Name} создан из {e.Source}");
            return clone;
        }

        [HarmonyPatch(typeof(ObjectDB), "Awake")]
        private static class ObjectDBAwakePatch
        {
            [HarmonyPostfix] private static void Postfix(ObjectDB __instance) => RegisterTerrainOps(__instance);
        }

        [HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
        private static class ObjectDBCopyPatch
        {
            [HarmonyPostfix] private static void Postfix(ObjectDB __instance) => RegisterTerrainOps(__instance);
        }

        private static void RegisterTerrainOps(ObjectDB db)
        {
            foreach (var e in TerrainOps)
            {
                if (e.Prefab == null)
                {
                    var go = new GameObject(e.Name);
                    go.transform.SetParent(Parent, false);
                    var op = go.AddComponent<TerrainOp>();
                    op.m_settings = new TerrainOp.Settings();
                    e.Configure(op.m_settings);
                    e.Prefab = op;
                }
                if (!db.m_terrainOps.Contains(e.Prefab)) db.m_terrainOps.Add(e.Prefab);
                db.m_terrainOpsByHash[e.Name.GetStableHashCode()] = e.Prefab;
            }
        }
    }
}
