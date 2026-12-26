using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimStreamerApi.Services
{
    /// <summary>
    /// Наложение статус-эффектов событий (Y4). Один экземпляр-шаблон на эффект (без утечки
    /// ScriptableObject на каждый вызов) и повторное наложение перезапускает таймер.
    /// </summary>
    public static class StatusEffects
    {
        private static readonly Dictionary<string, StatusEffect> Templates = new Dictionary<string, StatusEffect>();

        /// <summary>Наложить свой эффект типа <typeparamref name="T"/>; повтор перезапускает таймер.</summary>
        public static StatusEffect ApplyCustom<T>(Player player, string id, string displayName, float seconds,
            string iconFrom = null, Action<T> configure = null) where T : StatusEffect
        {
            if (!Templates.TryGetValue(id, out var template) || template == null)
            {
                var se = ScriptableObject.CreateInstance<T>();
                se.name   = id;
                se.m_name = displayName;
                configure?.Invoke(se);
                Templates[id] = template = se;
            }

            template.m_ttl = seconds;
            if (template.m_icon == null && iconFrom != null)
                template.m_icon = ObjectDB.instance?.GetStatusEffect(iconFrom.GetStableHashCode())?.m_icon;

            return Apply(player, template);
        }

        /// <summary>Наложить ванильный эффект по имени (Poison, Freezing...); повтор перезапускает таймер.</summary>
        public static StatusEffect ApplyVanilla(Player player, string name, float? seconds = null)
        {
            var template = ObjectDB.instance?.GetStatusEffect(name.GetStableHashCode());
            if (template == null) return null;

            var seman = player.GetSEMan();
            var existing = seman.GetStatusEffect(template.NameHash());
            if (existing != null)
            {
                existing.ResetTime();
                if (seconds.HasValue) existing.m_ttl = seconds.Value;
                return existing;
            }

            var added = seman.AddStatusEffect(template);
            if (added != null && seconds.HasValue) added.m_ttl = seconds.Value;
            return added;
        }

        public static void Remove(Player player, string name)
        {
            player?.GetSEMan().RemoveStatusEffect(name.GetStableHashCode());
        }

        public static bool Has(Player player, string name) =>
            player != null && player.GetSEMan().HaveStatusEffect(name.GetStableHashCode());

        private static StatusEffect Apply(Player player, StatusEffect template)
        {
            var seman = player.GetSEMan();
            var existing = seman.GetStatusEffect(template.NameHash());
            if (existing != null)
            {
                existing.m_ttl = template.m_ttl;
                existing.ResetTime();
                return existing;
            }
            return seman.AddStatusEffect(template);
        }
    }
}
