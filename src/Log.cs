using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimStreamerApi
{
    /// <summary>Строка лога в кольцевом буфере (для веб-интерфейса).</summary>
    public sealed class LogLine
    {
        [JsonProperty("seq")]     public long   Seq;
        [JsonProperty("ts")]      public long   Ts;
        [JsonProperty("level")]   public string Level;
        [JsonProperty("message")] public string Message;
    }

    /// <summary>
    /// Лог мода: пишет в BepInEx и в кольцевой буфер последних строк. Дополнительно ловит
    /// исключения Unity, в стеке которых есть код мода. Потокобезопасен.
    /// </summary>
    public static class Log
    {
        public const int Capacity = 500;

        private static ManualLogSource _logger;
        private static readonly object Sync = new object();
        private static readonly LinkedList<LogLine> Lines = new LinkedList<LogLine>();
        private static readonly List<Action<LogLine>> Subscribers = new List<Action<LogLine>>();
        private static long _seq;

        public static void Initialize(ManualLogSource logger)
        {
            _logger = logger;
            Application.logMessageReceivedThreaded += OnUnityLog;
        }

        public static void LogInfo(string message)    { _logger?.LogInfo(message);    Add("info", message); }
        public static void LogWarning(string message) { _logger?.LogWarning(message); Add("warning", message); }
        public static void LogError(string message)   { _logger?.LogError(message);   Add("error", message); }

        public static List<LogLine> Since(long since, int limit)
        {
            lock (Sync)
            {
                var list = Lines.Where(l => l.Seq > since).ToList();
                return list.Count > limit ? list.GetRange(list.Count - limit, limit) : list;
            }
        }

        public static void Subscribe(Action<LogLine> handler)   { lock (Sync) Subscribers.Add(handler); }
        public static void Unsubscribe(Action<LogLine> handler) { lock (Sync) Subscribers.Remove(handler); }

        private static void Add(string level, string message)
        {
            Action<LogLine>[] subscribers;
            LogLine line;
            lock (Sync)
            {
                line = new LogLine
                {
                    Seq = ++_seq, Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Level = level, Message = message,
                };
                Lines.AddLast(line);
                while (Lines.Count > Capacity) Lines.RemoveFirst();
                subscribers = Subscribers.ToArray();
            }
            foreach (var s in subscribers)
            {
                try { s(line); } catch { /* подписчик отключился */ }
            }
        }

        private static void OnUnityLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error) return;
            if (stackTrace == null || stackTrace.IndexOf("ValheimStreamerApi", StringComparison.Ordinal) < 0) return;
            string firstFrame = stackTrace.Split('\n').FirstOrDefault()?.Trim();
            Add("error", $"{condition} @ {firstFrame}");
        }
    }
}
