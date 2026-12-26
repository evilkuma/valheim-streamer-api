using HarmonyLib;

namespace ValheimStreamerApi.Patches
{
    /// <summary>
    /// Aoe с выключенным уроном от триггеров (m_useTriggers = false) на каждый физический кадр пишет в лог
    /// «AOE got OnTriggerStay but trigger damage is disabled» и больше ничего не делает. У ванильной молнии
    /// (lightningAOE, коробка AOE_ROD) это десятки предупреждений за удар. Пропускаем вызов — поведение то же, без спама.
    /// </summary>
    [HarmonyPatch(typeof(Aoe), "CauseTriggerDamage")]
    internal static class AoeTriggerWarningPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Aoe __instance) => __instance.m_useTriggers;
    }
}
