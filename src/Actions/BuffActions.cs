using System.Collections;
using HarmonyLib;
using UnityEngine;
using ValheimStreamerApi.Core;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi.Actions
{
    public sealed class BuffActions : ActionModule
    {
        public override string Category => "buff";

        internal const string BerserkerId    = "ValheimStreamerApi_BerserkerBuff";
        internal const string WeaknessId     = "ValheimStreamerApi_WeaknessCurse";
        internal const string InvisibilityId = "ValheimStreamerApi_Invisibility";
        private  const string MushroomEnv    = "ValheimStreamerApi_Mushroom";
        private  const string MushroomKey    = "buff/mushroom-happiness";

        public override void Register(ActionRegistry.Builder actions)
        {
            actions.Client<NoArgs>("berserker", Berserker)
                .WithTitle("Берсерк")
                .WithDescription("30 секунд: урон ×2, расход выносливости на атаки ÷1.5. Повтор перезапускает таймер.")
                .WithImpact(ActionImpact.Good).ForRoulette();

            actions.Client<NoArgs>("weakness-curse", WeaknessCurse)
                .WithTitle("Проклятие слабости")
                .WithDescription("45 секунд: урон игрока ×0.25. Повтор перезапускает таймер.")
                .WithImpact(ActionImpact.Bad).ForRoulette();

            actions.Client<NoArgs>("invisibility", Invisibility)
                .WithTitle("Невидимость")
                .WithDescription("30 секунд: мобы не видят и не слышат игрока, текущие преследователи теряют цель.")
                .WithImpact(ActionImpact.Good).ForRoulette();

            actions.Client<NoArgs>("mushroom-happiness", MushroomHappiness)
                .WithTitle("Грибное счастье")
                .WithDescription("30 секунд: отравление, проклятие слабости и зелёный туман.")
                .WithImpact(ActionImpact.Bad).ForRoulette();
        }

        private static object Berserker(ActionContext ctx, NoArgs _)
        {
            StatusEffects.ApplyCustom<BerserkerBuffSE>(ctx.Player, BerserkerId, "Берсерк", 30f, "AdrenalineRush");
            return new { duration = 30 };
        }

        private static object WeaknessCurse(ActionContext ctx, NoArgs _)
        {
            StatusEffects.ApplyCustom<WeaknessCurseSE>(ctx.Player, WeaknessId, "Проклятие слабости", 45f, "Poison");
            return new { duration = 45 };
        }

        private static object Invisibility(ActionContext ctx, NoArgs _)
        {
            var player = ctx.Player;
            StatusEffects.ApplyCustom<InvisibilitySE>(player, InvisibilityId, "Невидимость", 30f, "Smoked");
            int lost = InvisibilityPatch.DropPursuers(player);
            return new { duration = 30, pursuersLost = lost };
        }

        private static object MushroomHappiness(ActionContext ctx, NoArgs _)
        {
            const float duration = 30f;
            var player = ctx.Player;

            StatusEffects.ApplyVanilla(player, "Poison");
            StatusEffects.ApplyCustom<WeaknessCurseSE>(player, WeaknessId, "Проклятие слабости", duration, "Poison");

            WeatherService.EnsureEnvironment(MushroomEnv, "Misty", env =>
            {
                var fog = new Color(0.25f, 0.45f, 0.20f, 1f);
                env.m_fogDensityDay = 0.09f; env.m_fogDensityNight = 0.12f;
                env.m_fogDensityEvening = 0.10f; env.m_fogDensityMorning = 0.10f;
                env.m_fogColorDay = env.m_fogColorNight = env.m_fogColorEvening = env.m_fogColorMorning = fog;
                env.m_fogColorSunDay = env.m_fogColorSunNight = env.m_fogColorSunEvening = env.m_fogColorSunMorning = fog;
                env.m_lightIntensityDay = 0.45f; env.m_lightIntensityNight = 0f;
                env.m_ambColorDay = new Color(0.15f, 0.30f, 0.10f);
                env.m_ambColorNight = new Color(0.05f, 0.10f, 0.05f);
                env.m_rainCloudAlpha = 0f;
                env.m_psystems = new GameObject[0];
            });

            bool restarted = WeatherService.IsActive(MushroomKey);
            WeatherService.Push(MushroomKey, MushroomEnv, duration);
            if (!restarted) Coroutines.Start(RemovePoisonWhenOver());
            return new { duration };
        }

        /// <summary>Снимает яд, когда грибной туман закончился (с учётом перезапусков и «солнечного дня»).</summary>
        private static IEnumerator RemovePoisonWhenOver()
        {
            while (WeatherService.IsActive(MushroomKey))
                yield return new WaitForSeconds(0.5f);
            StatusEffects.Remove(Player.m_localPlayer, "Poison");
        }
    }

    public class InvisibilitySE : StatusEffect
    {
        public override void ModifyNoise(float baseNoise, ref float noise) => noise = 0f;
        public override void ModifyStealth(float baseStealth, ref float stealth) => stealth = 0f;
        public override string GetIconText() => $"{Mathf.CeilToInt(m_ttl - m_time)}s";
    }

    public class WeaknessCurseSE : StatusEffect
    {
        public override void ModifyAttack(Skills.SkillType skill, ref HitData hitData) => hitData.m_damage.Modify(0.25f);
        public override string GetIconText() => $"{Mathf.CeilToInt(m_ttl - m_time)}s";
    }

    public class BerserkerBuffSE : StatusEffect
    {
        public override void ModifyAttack(Skills.SkillType skill, ref HitData hitData) => hitData.m_damage.Modify(2f);
        public override void ModifyAttackStaminaUsage(float baseStaminaUse, ref float staminaUse) => staminaUse /= 1.5f;
        public override string GetIconText() => $"{Mathf.CeilToInt(m_ttl - m_time)}s";
    }

    /// <summary>
    /// Игра применяет ModifyStealth только в приседе — стоя скрытность всегда 1 и мобы видят игрока.
    /// Пока висит невидимость, принудительно держим скрытность 0 (и в ZDO — для мобов других клиентов).
    /// </summary>
    [HarmonyPatch(typeof(Player), "UpdateStealth")]
    internal static class InvisibilityPatch
    {
        private static readonly AccessTools.FieldRef<Player, float> StealthFactor =
            AccessTools.FieldRefAccess<Player, float>("m_stealthFactor");
        private static readonly AccessTools.FieldRef<Player, float> StealthTarget =
            AccessTools.FieldRefAccess<Player, float>("m_stealthFactorTarget");
        private static readonly AccessTools.FieldRef<MonsterAI, Character> TargetCreature =
            AccessTools.FieldRefAccess<MonsterAI, Character>("m_targetCreature");

        private static void Postfix(Player __instance, ZNetView ___m_nview)
        {
            if (__instance != Player.m_localPlayer) return;
            if (!StatusEffects.Has(__instance, BuffActions.InvisibilityId)) return;

            StealthFactor(__instance) = 0f;
            StealthTarget(__instance) = 0f;
            var zdo = ___m_nview != null && ___m_nview.IsValid() ? ___m_nview.GetZDO() : null;
            if (zdo != null && zdo.GetFloat(ZDOVars.s_stealth) != 0f)
                zdo.Set(ZDOVars.s_stealth, 0f);
        }

        /// <summary>Сбросить цель у мобов, которые сейчас преследуют игрока.</summary>
        internal static int DropPursuers(Player player)
        {
            int count = 0;
            foreach (var ai in BaseAI.BaseAIInstances)
            {
                if (ai is MonsterAI monster && TargetCreature(monster) == player)
                {
                    TargetCreature(monster) = null;
                    count++;
                }
            }
            return count;
        }
    }
}
