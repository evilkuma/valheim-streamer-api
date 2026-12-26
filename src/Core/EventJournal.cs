using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using BepInEx;
using Newtonsoft.Json;

namespace ValheimStreamerApi.Core
{
    /// <summary>Запись журнала: выполненное действие или смерть игрока.</summary>
    public sealed class JournalEntry
    {
        [JsonProperty("seq")]        public long       Seq;
        [JsonProperty("ts")]         public long       Ts;          // unix, мс
        [JsonProperty("kind")]       public string     Kind;        // action | death
        [JsonProperty("id")]         public string     RequestId;
        [JsonProperty("action")]     public string     Action;
        [JsonProperty("title")]      public string     Title;
        [JsonProperty("impact")]     public string     Impact;
        [JsonProperty("origin")]     public string     Origin;      // http | remote | roulette
        [JsonProperty("target")]     public string     Target;
        [JsonProperty("source")]     public SourceInfo Source;
        [JsonProperty("ok")]         public bool       Ok;
        [JsonProperty("error")]      public string     Error;
        [JsonProperty("message")]    public string     Message;
        [JsonProperty("durationMs")] public long?      DurationMs;
        [JsonProperty("roulette")]   public string     Roulette;
    }

    /// <summary>
    /// Журнал событий узла: последние записи в памяти (для UI, оверлея, polling/SSE)
    /// и постоянная история в BepInEx/config/ValheimStreamerApi/events-YYYY-MM.jsonl.
    /// Потокобезопасен; запись на диск — в фоновом потоке.
    /// </summary>
    public static class EventJournal
    {
        public const int Capacity = 500;

        private static readonly object Sync = new object();
        private static readonly LinkedList<JournalEntry> Recent = new LinkedList<JournalEntry>();
        private static readonly List<Action<JournalEntry>> Subscribers = new List<Action<JournalEntry>>();
        private static readonly BlockingCollection<JournalEntry> WriteQueue = new BlockingCollection<JournalEntry>();
        private static long _seq;
        private static Thread _writer;

        public static string Directory => Path.Combine(Paths.ConfigPath, "ValheimStreamerApi");

        /// <summary>Происходит после каждой записи (в потоке, который записал).</summary>
        public static event Action<JournalEntry> Recorded;

        public static void Initialize()
        {
            if (_writer != null) return;
            System.IO.Directory.CreateDirectory(Directory);
            _seq = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 10; // уникально между перезапусками
            _writer = new Thread(WriteLoop) { IsBackground = true, Name = "StreamerApi.Journal" };
            _writer.Start();
        }

        public static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public static JournalEntry Record(JournalEntry e)
        {
            Action<JournalEntry>[] subscribers;
            lock (Sync)
            {
                e.Seq = ++_seq;
                if (e.Ts == 0) e.Ts = NowMs;
                Recent.AddLast(e);
                while (Recent.Count > Capacity) Recent.RemoveFirst();
                subscribers = Subscribers.ToArray();
            }
            if (!WriteQueue.IsAddingCompleted) WriteQueue.Add(e);

            try { Recorded?.Invoke(e); } catch (Exception ex) { Log.LogError($"[Journal] обработчик: {ex}"); }
            foreach (var s in subscribers)
            {
                try { s(e); } catch { /* подписчик отключился */ }
            }
            return e;
        }

        /// <summary>Записи с seq больше since (по возрастанию), не больше limit последних.</summary>
        public static List<JournalEntry> Since(long since, int limit)
        {
            lock (Sync)
            {
                var list = Recent.Where(e => e.Seq > since).ToList();
                return list.Count > limit ? list.GetRange(list.Count - limit, limit) : list;
            }
        }

        public static void Subscribe(Action<JournalEntry> handler)   { lock (Sync) Subscribers.Add(handler); }
        public static void Unsubscribe(Action<JournalEntry> handler) { lock (Sync) Subscribers.Remove(handler); }

        /// <summary>Вся история с диска (для статистики). Битые строки пропускаются.</summary>
        public static IEnumerable<JournalEntry> ReadHistory()
        {
            if (!System.IO.Directory.Exists(Directory)) yield break;
            foreach (var file in System.IO.Directory.GetFiles(Directory, "events-*.jsonl").OrderBy(f => f))
            {
                string[] lines;
                try { lines = File.ReadAllLines(file, Encoding.UTF8); }
                catch (IOException) { continue; }
                foreach (var line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    JournalEntry e = null;
                    try { e = JsonConvert.DeserializeObject<JournalEntry>(line); } catch (JsonException) { }
                    if (e != null) yield return e;
                }
            }
        }

        private static void WriteLoop()
        {
            foreach (var e in WriteQueue.GetConsumingEnumerable())
            {
                try
                {
                    var month = DateTimeOffset.FromUnixTimeMilliseconds(e.Ts).ToLocalTime().ToString("yyyy-MM");
                    var path = Path.Combine(Directory, $"events-{month}.jsonl");
                    File.AppendAllText(path, JsonConvert.SerializeObject(e, JsonParser.Settings) + "\n", Encoding.UTF8);
                }
                catch (Exception ex)
                {
                    Log.LogWarning($"[Journal] не удалось записать событие: {ex.Message}");
                }
            }
        }

        public static void Shutdown()
        {
            WriteQueue.CompleteAdding();
            _writer?.Join(1000);
        }
    }
}
