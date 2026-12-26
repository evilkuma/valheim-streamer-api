using HarmonyLib;
using ValheimStreamerApi.Core;

namespace ValheimStreamerApi.Patches
{
    /// <summary>Смерть локального игрока — в журнал (для летальности событий в статистике).</summary>
    [HarmonyPatch(typeof(Player), "OnDeath")]
    internal static class DeathPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Player __instance)
        {
            if (__instance != Player.m_localPlayer) return;
            EventJournal.Record(new JournalEntry
            {
                Kind   = "death",
                Title  = "Смерть",
                Target = __instance.GetPlayerName(),
                Ok     = true,
            });
        }
    }
}
