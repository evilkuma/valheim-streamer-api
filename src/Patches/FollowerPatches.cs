using HarmonyLib;

namespace ValheimStreamerApi.Patches
{
    [HarmonyPatch(typeof(Character), "OnDeath")]
    internal static class FollowerDeathPatch
    {
        [HarmonyPrefix]
        private static void Prefix(Character __instance)
        {
            var follower = __instance.GetComponent<FollowerBehaviour>();
            if (follower == null) return;
            follower.OnFollowerDeath();
        }
    }

    [HarmonyPatch(typeof(MonsterAI), "SetTarget")]
    internal static class FollowerSetTargetPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(MonsterAI __instance, Character attacker)
        {
            var follower = __instance.GetComponent<FollowerBehaviour>();
            if (follower == null) return true;
            return follower.IsValidTarget(attacker);
        }
    }

    [HarmonyPatch(typeof(Tameable), nameof(Tameable.GetHoverText))]
    internal static class FollowerHoverTextPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Tameable __instance, ref string __result)
        {
            if (__instance.GetComponent<FollowerBehaviour>() == null) return;
            __result = __result
                .Replace("Переименовать", "Открыть инвентарь")
                .Replace("Rename", "Open inventory");
        }
    }

}
