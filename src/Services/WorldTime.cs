namespace ValheimStreamerApi.Services
{
    /// <summary>Время суток мира (п. 9): только вперёд и плавно, как во сне.</summary>
    public static class WorldTime
    {
        /// <summary>Доля суток 0..1 по времени сервера.</summary>
        public static float DayFraction
        {
            get
            {
                double len = EnvMan.instance.m_dayLengthSec;
                double t = ZNet.instance.GetTimeSeconds();
                return (float)(t % len / len);
            }
        }

        /// <summary>
        /// Ночь с точки зрения перемотки: от вечера (0.75) до начала утра (0.15).
        /// В рассвет (0.15–0.25) перематывать не нужно: SkipToMorning перескочил бы на сутки вперёд.
        /// </summary>
        public static bool IsNightForSkip
        {
            get
            {
                float f = DayFraction;
                return f >= 0.75f || f < 0.15f;
            }
        }

        public enum SkipResult { Skipped, AlreadySkipping, NotNight, Forbidden }

        /// <summary>Перемотать к ближайшему утру (только на сервере).</summary>
        public static SkipResult SkipToMorning(bool allowed, bool onlyAtNight)
        {
            if (!allowed) return SkipResult.Forbidden;
            var env = EnvMan.instance;
            if (env.IsTimeSkipping()) return SkipResult.AlreadySkipping;
            if (onlyAtNight && !IsNightForSkip) return SkipResult.NotNight;

            // SkipToMorning сам выбирает ближайшее утро: ночью после полуночи — текущего дня,
            // днём и вечером — следующего. Время всегда идёт вперёд.
            env.SkipToMorning();
            return SkipResult.Skipped;
        }
    }
}
