using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// Сообщения для оверлея и интерфейса, которые не являются записями журнала:
    /// прокрутки рулеток и тестовые уведомления. Доставляются в SSE-поток.
    /// </summary>
    public static class OverlayBus
    {
        private static readonly object Sync = new object();
        private static readonly List<Action<string, object>> Subscribers = new List<Action<string, object>>();

        public static void Subscribe(Action<string, object> handler)   { lock (Sync) Subscribers.Add(handler); }
        public static void Unsubscribe(Action<string, object> handler) { lock (Sync) Subscribers.Remove(handler); }

        public static void Publish(string type, object payload)
        {
            Action<string, object>[] list;
            lock (Sync) list = Subscribers.ToArray();
            foreach (var s in list)
            {
                try { s(type, payload); } catch { /* подписчик отключился */ }
            }
        }
    }

    /// <summary>Настройки оверлея OBS (overlay.json).</summary>
    public sealed class OverlaySettings
    {
        public const string File = "overlay.json";

        [JsonProperty("position")]     public string   Position     { get; set; } = "top-right";
        [JsonProperty("scale")]        public double   Scale        { get; set; } = 1.0;
        [JsonProperty("duration")]     public double   Duration     { get; set; } = 7;
        [JsonProperty("maxVisible")]   public int      MaxVisible   { get; set; } = 4;
        [JsonProperty("showFailed")]   public bool     ShowFailed   { get; set; }
        [JsonProperty("showDeaths")]   public bool     ShowDeaths   { get; set; } = true;
        [JsonProperty("showMessage")]  public bool     ShowMessage  { get; set; } = true;
        [JsonProperty("impacts")]      public string[] Impacts      { get; set; } = { "good", "bad", "chaos" };
        [JsonProperty("exclude")]      public string[] Exclude      { get; set; } = new string[0];
        [JsonProperty("sound")]        public bool     Sound        { get; set; } = true;
        [JsonProperty("volume")]       public double   Volume       { get; set; } = 0.5;
        [JsonProperty("roulette")]     public bool     Roulette     { get; set; } = true;
        [JsonProperty("roulettePosition")] public string RoulettePosition { get; set; } = "center";

        private static readonly string[] Positions =
            { "top-left", "top-center", "top-right", "bottom-left", "bottom-center", "bottom-right", "center" };

        public void Validate()
        {
            if (Array.IndexOf(Positions, Position) < 0) Position = "top-right";
            if (Array.IndexOf(Positions, RoulettePosition) < 0) RoulettePosition = "center";
            Scale      = Math.Max(0.4, Math.Min(3, Scale));
            Duration   = Math.Max(2, Math.Min(60, Duration));
            MaxVisible = Math.Max(1, Math.Min(10, MaxVisible));
            Volume     = Math.Max(0, Math.Min(1, Volume));
            Impacts  ??= new string[0];
            Exclude  ??= new string[0];
        }
    }
}
