using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimStreamerApi.Services
{
    /// <summary>Описания собственных префабов мода (клоны ванильных).</summary>
    public static class CustomPrefabs
    {
        public const string Follower        = "StreamerApi.Follower";
        public const string DragonCompanion = "StreamerApi.DragonCompanion";
        public const string ModerVisit      = "StreamerApi.ModerVisit";
        public const string InvisibleKind   = "invisible_enemy";

        private static readonly AccessTools.FieldRef<ZNetView, bool> Persistent =
            AccessTools.FieldRefAccess<ZNetView, bool>("m_persistent");

        public static void Define()
        {
            PrefabRegistry.RegisterClone(Follower, "Player", ConfigureFollower);
            PrefabRegistry.RegisterClone(DragonCompanion, "Hatchling", clone =>
            {
                clone.AddComponent<Tameable>();
                clone.AddComponent<DragonCompanionBehaviour>();
                SetPersistent(clone);
            });
            PrefabRegistry.RegisterClone(ModerVisit, "Dragon", clone =>
            {
                clone.GetComponent<CharacterDrop>()?.m_drops.Clear();
                clone.AddComponent<ModerVisitBehaviour>();
                SetPersistent(clone);
            });
            PrefabRegistry.RegisterClone(VikingFestival.NpcPrefab, "Player", ConfigureFestivalNpc);
            VikingFestival.Define();

            WorldObjects.OnKind(InvisibleKind, nview =>
            {
                if (nview.GetComponent<InvisibleEnemyBehaviour>() == null)
                    nview.gameObject.AddComponent<InvisibleEnemyBehaviour>();
            });
        }

        private static void SetPersistent(GameObject clone)
        {
            var nview = clone.GetComponent<ZNetView>();
            if (nview != null) Persistent(nview) = true;
        }

        private static void ConfigureFollower(GameObject clone)
        {
            ReplacePlayerWithHumanoid(clone, keepSyncTransform: true);

            clone.AddComponent<MonsterAI>();
            clone.AddComponent<FollowerTameable>();

            // Размер задаётся на префабе до спавна, чтобы Container.Awake() создал
            // Inventory нужного размера (иначе дефолт 3×2).
            var container = clone.AddComponent<Container>();
            container.m_name            = "Ульф";
            container.m_width           = 8;
            container.m_height          = 4;
            container.m_checkGuardStone = false;

            clone.AddComponent<CharacterDrop>();
            clone.AddComponent<FollowerBehaviour>();
            SetPersistent(clone);
        }

        private static void ConfigureFestivalNpc(GameObject clone)
        {
            ReplacePlayerWithHumanoid(clone, keepSyncTransform: false);
            var rb = clone.GetComponent<Rigidbody>();
            if (rb != null) rb.isKinematic = true;
            foreach (var zsync in clone.GetComponentsInChildren<ZSyncTransform>(true))
                Object.DestroyImmediate(zsync);
            clone.AddComponent<FestivalNpcBehaviour>();
        }

        /// <summary>Заменяет компонент Player на Humanoid с теми же полями и убирает лишнее.</summary>
        private static void ReplacePlayerWithHumanoid(GameObject clone, bool keepSyncTransform)
        {
            var oldPlayer   = clone.GetComponent<Player>();
            var newHumanoid = clone.AddComponent<Humanoid>();
            if (oldPlayer != null) CopyFields(oldPlayer, newHumanoid);

            foreach (var comp in clone.GetComponents<Component>())
            {
                if (comp == newHumanoid) continue;
                switch (comp.GetType().Name)
                {
                    case "Transform":
                    case "Rigidbody":
                    case "CapsuleCollider":
                    case "Animator":
                    case "VisEquipment":
                    case "ZNetView":
                    case "ZSyncAnimation":
                    case "FootStep":
                        continue;
                    case "ZSyncTransform":
                        if (keepSyncTransform) continue;
                        break;
                }
                Object.DestroyImmediate(comp);
            }
        }

        private static void CopyFields(Component source, Component destination)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var sourceType = source.GetType();
            for (var type = destination.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
            {
                foreach (var field in type.GetFields(flags))
                {
                    if (field.IsLiteral || field.IsInitOnly) continue;
                    var sourceField = sourceType.GetField(field.Name, flags);
                    if (sourceField == null || sourceField.FieldType != field.FieldType) continue;
                    field.SetValue(destination, sourceField.GetValue(source));
                }
            }
        }
    }
}
