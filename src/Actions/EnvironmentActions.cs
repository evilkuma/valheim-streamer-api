using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using ValheimStreamerApi.Core;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi.Actions
{
    public sealed class EnvironmentActions : ActionModule
    {
        public override string Category => "environment";

        private const string FogEnv        = "ValheimStreamerApi_FogOfWar";
        private const string PolarNightEnv = "ValheimStreamerApi_PolarNight";
        internal const string ClearKey     = "environment/clear-weather";

        public sealed class ClearArgs
        {
            [JsonProperty("duration")]
            [Param("Сколько секунд держать ясную погоду", Min = 10, Max = 1800)]
            public int Duration { get; set; } = 300;
        }

        public override void Register(ActionRegistry.Builder actions)
        {
            actions.Client<NoArgs>("fog-of-war", FogOfWar)
                .WithTitle("Туман войны")
                .WithDescription("60 секунд: густой серый туман, видимость почти нулевая.")
                .WithImpact(ActionImpact.Bad).ForRoulette();

            actions.Client<NoArgs>("polar-night", PolarNight)
                .WithTitle("Полярная ночь")
                .WithDescription("120 секунд: полная темнота независимо от времени суток.")
                .WithImpact(ActionImpact.Bad).ForRoulette();

            actions.Client<ClearArgs>("clear-weather", ClearWeather)
                .WithTitle("Ясная погода")
                .WithDescription("Снимает погодные эффекты событий (туман, ночь, метель, гроза) вместе с их статусами " +
                                 "и включает ясную погоду на заданное время. Время суток не меняет.")
                .WithImpact(ActionImpact.Good);

            actions.Server<NoArgs>("sunny-day", SunnyDay)
                .WithTitle("Солнечный день")
                .WithDescription("Ясная погода на 5 минут у игрока и, если сейчас ночь, плавная перемотка к утру " +
                                 "для всего мира (если сервер разрешает: Server.AllowTimeChange). " +
                                 "Без playerName на выделенном сервере — только перемотка времени.")
                .WithImpact(ActionImpact.Good).ForRoulette();
        }

        private static object FogOfWar(ActionContext ctx, NoArgs _)
        {
            WeatherService.EnsureEnvironment(FogEnv, "Misty", env =>
            {
                var fog    = new Color(0.45f, 0.48f, 0.52f, 1f);
                var fogSun = new Color(0.50f, 0.50f, 0.55f, 1f);
                env.m_fogDensityDay = 0.12f; env.m_fogDensityNight = 0.15f;
                env.m_fogDensityEvening = 0.13f; env.m_fogDensityMorning = 0.13f;
                env.m_fogColorDay = env.m_fogColorNight = env.m_fogColorEvening = env.m_fogColorMorning = fog;
                env.m_fogColorSunDay = env.m_fogColorSunNight = env.m_fogColorSunEvening = env.m_fogColorSunMorning = fogSun;
                env.m_lightIntensityDay = 0.4f; env.m_lightIntensityNight = 0f;
                env.m_rainCloudAlpha = 0f;
                env.m_ambColorDay = new Color(0.35f, 0.35f, 0.40f);
                env.m_ambColorNight = new Color(0.05f, 0.05f, 0.08f);
                env.m_psystems = new GameObject[0];
            });
            WeatherService.Push(ctx.Action.Id, FogEnv, 60f);
            return new { duration = 60 };
        }

        private static object PolarNight(ActionContext ctx, NoArgs _)
        {
            WeatherService.EnsureEnvironment(PolarNightEnv, "Clear", env =>
            {
                var dark = new Color(0f, 0f, 0.02f, 1f);
                env.m_lightIntensityDay = 0f; env.m_lightIntensityNight = 0f;
                env.m_ambColorDay = Color.black; env.m_ambColorNight = Color.black;
                env.m_fogDensityDay = env.m_fogDensityNight = env.m_fogDensityEvening = env.m_fogDensityMorning = 0.05f;
                env.m_fogColorDay = env.m_fogColorNight = env.m_fogColorEvening = env.m_fogColorMorning = dark;
                env.m_fogColorSunDay = env.m_fogColorSunNight = env.m_fogColorSunEvening = env.m_fogColorSunMorning = dark;
                env.m_rainCloudAlpha = 0.9f;
                env.m_alwaysDark = true;
                env.m_psystems = new GameObject[0];
            });
            WeatherService.Push(ctx.Action.Id, PolarNightEnv, 120f);
            return new { duration = 120 };
        }

        private static object ClearWeather(ActionContext ctx, ClearArgs args)
        {
            var removed = WeatherService.Clear();
            var player = ctx.Player;
            foreach (var se in new[] { "Freezing", "Poison" })
                StatusEffects.Remove(player, se);

            WeatherService.Push(ClearKey, "Clear", args.Duration);
            return new { removed, duration = args.Duration };
        }

        private static async Task<object> SunnyDay(ActionContext ctx, NoArgs _)
        {
            var skip = WorldTime.SkipToMorning(ctx.Config.AllowTimeChange.Value, onlyAtNight: true);

            object weather = null;
            if (ctx.Target != null)
            {
                var result = await ctx.CallClient(ClearKey, new { duration = 300 });
                if (!result.Ok) return result;
                weather = result.Data;
            }

            return new
            {
                time = skip switch
                {
                    WorldTime.SkipResult.Skipped         => "skipped_to_morning",
                    WorldTime.SkipResult.AlreadySkipping => "already_skipping",
                    WorldTime.SkipResult.NotNight        => "already_day",
                    _                                    => "forbidden_by_server",
                },
                weather,
            };
        }
    }
}
