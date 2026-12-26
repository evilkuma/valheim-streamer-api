using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimStreamerApi.Services
{
    /// <summary>
    /// Погодные эффекты событий (п. 5 ревью).
    /// Стек эффектов: показывается последний запущенный из активных; когда он заканчивается,
    /// возвращается предыдущий. Повтор того же эффекта перезапускает таймер.
    /// Живёт на объекте плагина, поэтому смерть игрока эффект не прерывает.
    /// Погода подменяется патчем EnvMan.GetEnvironmentOverride, а не через отладочное m_debugEnv.
    /// </summary>
    public static class WeatherService
    {
        public sealed class Effect
        {
            public string Key;
            public string Environment;
            public float  EndsAt;
            /// <summary>Вызывается при появлении нового тела игрока (после смерти), чтобы заново наложить статусы.</summary>
            public Action<Player, float> OnRespawn;

            public float Remaining => Mathf.Max(0f, EndsAt - Time.time);
        }

        private static readonly List<Effect> Stack = new List<Effect>();
        private static EnvMan _envMan;
        private static Player _lastPlayer;

        public static IReadOnlyList<Effect> Active => Stack;

        public static string CurrentEnvironment => Stack.Count > 0 ? Stack[Stack.Count - 1].Environment : null;

        /// <summary>Запустить (или перезапустить) погодный эффект.</summary>
        public static Effect Push(string key, string environment, float seconds, Action<Player, float> onRespawn = null)
        {
            Stack.RemoveAll(e => e.Key == key);
            var effect = new Effect
            {
                Key = key, Environment = environment, EndsAt = Time.time + seconds, OnRespawn = onRespawn,
            };
            Stack.Add(effect);
            return effect;
        }

        public static bool IsActive(string key) => Stack.Exists(e => e.Key == key);

        public static void Remove(string key) => Stack.RemoveAll(e => e.Key == key);

        /// <summary>Снять все погодные эффекты мода.</summary>
        public static List<string> Clear()
        {
            var keys = Stack.ConvertAll(e => e.Key);
            Stack.Clear();
            return keys;
        }

        /// <summary>Каждый кадр с главного потока.</summary>
        internal static void Tick()
        {
            // Новый мир — новый EnvMan: старые эффекты не переносим.
            if (EnvMan.instance != _envMan)
            {
                _envMan = EnvMan.instance;
                Stack.Clear();
            }
            if (Stack.Count == 0) { _lastPlayer = Player.m_localPlayer; return; }

            Stack.RemoveAll(e => Time.time >= e.EndsAt);

            var player = Player.m_localPlayer;
            if (player != null && player != _lastPlayer && _lastPlayer != null)
            {
                foreach (var e in Stack)
                {
                    try { e.OnRespawn?.Invoke(player, e.Remaining); }
                    catch (Exception ex) { Log.LogError($"Weather respawn hook {e.Key}: {ex}"); }
                }
            }
            _lastPlayer = player;
        }

        /// <summary>
        /// Регистрирует своё окружение копией ванильного: все поля (включая градиент северного сияния,
        /// из-за которого падало AppendEnvironment) остаются заполнены. Вызывать перед Push.
        /// </summary>
        public static void EnsureEnvironment(string name, string baseEnvironment, Action<EnvSetup> configure)
        {
            var env = EnvMan.instance;
            if (env == null) throw new InvalidOperationException("EnvMan ещё не создан");
            if (env.m_environments.Exists(e => e.m_name == name)) return;

            var source = env.m_environments.Find(e => e.m_name == baseEnvironment)
                         ?? env.m_environments.Find(e => e.m_name == "Clear")
                         ?? env.m_environments[0];
            var copy = source.Clone();
            copy.m_name = name;
            copy.m_default = false;
            configure?.Invoke(copy);
            env.AppendEnvironment(copy);
        }

        public static bool EnvironmentExists(string name) =>
            EnvMan.instance != null && EnvMan.instance.m_environments.Exists(e => e.m_name == name);

        [HarmonyPatch(typeof(EnvMan), "GetEnvironmentOverride")]
        private static class OverridePatch
        {
            private static bool Prefix(EnvMan __instance, ref string __result)
            {
                // Консольная команда env имеет приоритет.
                if (!string.IsNullOrEmpty(__instance.m_debugEnv)) return true;

                string env = CurrentEnvironment;
                if (env == null) return true;

                var player = Player.m_localPlayer;
                if (player == null || player.InIntro() || player.InInterior()) return true;

                __result = env;
                return false;
            }
        }
    }
}
