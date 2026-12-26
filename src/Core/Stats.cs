using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// Статистика по журналу: технические метрики (ошибки, задержки) и стримерские
    /// (популярность, летальность, топ зрителей). Периоды: session (с запуска игры),
    /// month (текущий месяц), all (вся история из JSONL).
    /// </summary>
    public static class Stats
    {
        /// <summary>Смерть в течение этого времени после события засчитывается событию.</summary>
        public const int LethalWindowMs = 30000;

        private sealed class ActionAgg
        {
            public string Title;
            public string Impact;
            public int    Count, Ok, Failed, Lethal;
            public long   TotalMs, MaxMs, LastTs;
            public readonly Dictionary<string, int> Errors = new Dictionary<string, int>();
        }

        private sealed class ViewerAgg
        {
            public string Name;
            public int    Count;
            public long   LastTs;
            public readonly Dictionary<string, double> Amounts = new Dictionary<string, double>();
        }

        private sealed class Bucket
        {
            public readonly Dictionary<string, ActionAgg> Actions = new Dictionary<string, ActionAgg>();
            public readonly Dictionary<string, ViewerAgg> Viewers = new Dictionary<string, ViewerAgg>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, int> Errors = new Dictionary<string, int>();
            public int  Total, Ok, Failed, Deaths, LethalDeaths;
            public long FirstTs, LastTs;
        }

        private static readonly object Sync = new object();
        private static readonly Bucket Session = new Bucket();
        private static readonly Bucket All = new Bucket();
        private static readonly Dictionary<string, Bucket> Months = new Dictionary<string, Bucket>();
        // Недавние успешные действия по игроку — для летальности
        private static readonly Dictionary<string, List<JournalEntry>> RecentByTarget =
            new Dictionary<string, List<JournalEntry>>(StringComparer.OrdinalIgnoreCase);
        private static volatile bool _historyLoaded;
        private static readonly List<JournalEntry> Pending = new List<JournalEntry>();

        public static bool HistoryLoaded => _historyLoaded;

        public static void Initialize()
        {
            EventJournal.Recorded += OnRecorded;
            new Thread(LoadHistory) { IsBackground = true, Name = "StreamerApi.StatsLoad" }.Start();
        }

        private static void LoadHistory()
        {
            try
            {
                var history = EventJournal.ReadHistory().ToList();
                lock (Sync)
                {
                    var recent = new Dictionary<string, List<JournalEntry>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var e in history) ApplyHistory(e, LethalAttribution(e, recent));
                    foreach (var e in Pending) ApplyHistory(e, LethalAttribution(e, recent));
                    Pending.Clear();
                    _historyLoaded = true;
                }
                Log.LogInfo($"[Stats] история загружена: {history.Count} записей");
            }
            catch (Exception ex)
            {
                Log.LogError($"[Stats] ошибка загрузки истории: {ex}");
                _historyLoaded = true;
            }
        }

        private static void OnRecorded(JournalEntry e)
        {
            lock (Sync)
            {
                var lethal = LethalAttribution(e, RecentByTarget);
                ApplyTo(Session, e, lethal);
                // Пока история не загружена, текущие записи откладываем, чтобы не посчитать дважды
                if (_historyLoaded) ApplyHistory(e, lethal);
                else Pending.Add(e);
            }
        }

        /// <summary>Учёт в «всё время» и в месяце записи.</summary>
        private static void ApplyHistory(JournalEntry e, List<string> lethal)
        {
            ApplyTo(All, e, lethal);
            var month = DateTimeOffset.FromUnixTimeMilliseconds(e.Ts).ToLocalTime().ToString("yyyy-MM");
            if (!Months.TryGetValue(month, out var bucket)) Months[month] = bucket = new Bucket();
            ApplyTo(bucket, e, lethal);
        }

        /// <summary>Для смерти — действия, вызванные по этому игроку за последние LethalWindowMs.</summary>
        private static List<string> LethalAttribution(JournalEntry e, Dictionary<string, List<JournalEntry>> recent)
        {
            string target = e.Target ?? "";
            if (!recent.TryGetValue(target, out var list)) recent[target] = list = new List<JournalEntry>();
            list.RemoveAll(x => e.Ts - x.Ts > LethalWindowMs);

            List<string> result = null;
            if (e.Kind == "death")
                result = list.Select(x => x.Action).Distinct().ToList();
            else if (e.Kind == "action" && e.Ok)
                list.Add(e);
            return result;
        }

        private static void ApplyTo(Bucket b, JournalEntry e, List<string> lethal)
        {
            if (b.FirstTs == 0) b.FirstTs = e.Ts;
            b.LastTs = e.Ts;

            if (e.Kind == "death")
            {
                b.Deaths++;
                if (lethal != null && lethal.Count > 0)
                {
                    b.LethalDeaths++;
                    foreach (var a in lethal)
                        if (b.Actions.TryGetValue(a, out var agg)) agg.Lethal++;
                }
                return;
            }

            b.Total++;
            if (!b.Actions.TryGetValue(e.Action ?? "?", out var act))
                b.Actions[e.Action ?? "?"] = act = new ActionAgg();
            act.Title  = e.Title ?? act.Title;
            act.Impact = e.Impact ?? act.Impact;
            act.Count++;
            act.LastTs = e.Ts;
            if (e.DurationMs.HasValue)
            {
                act.TotalMs += e.DurationMs.Value;
                act.MaxMs = Math.Max(act.MaxMs, e.DurationMs.Value);
            }

            if (e.Ok) { b.Ok++; act.Ok++; }
            else
            {
                b.Failed++; act.Failed++;
                string code = e.Error ?? "failed";
                b.Errors[code] = b.Errors.TryGetValue(code, out int c) ? c + 1 : 1;
                act.Errors[code] = act.Errors.TryGetValue(code, out int c2) ? c2 + 1 : 1;
            }

            var user = e.Source?.User;
            if (e.Ok && !string.IsNullOrWhiteSpace(user))
            {
                if (!b.Viewers.TryGetValue(user, out var v)) b.Viewers[user] = v = new ViewerAgg { Name = user };
                v.Count++;
                v.LastTs = e.Ts;
                if (e.Source.Amount.HasValue)
                {
                    string cur = string.IsNullOrWhiteSpace(e.Source.Currency) ? "?" : e.Source.Currency;
                    v.Amounts[cur] = (v.Amounts.TryGetValue(cur, out double a) ? a : 0) + e.Source.Amount.Value;
                }
            }
        }

        /// <summary>Снимок статистики за период: session | month | all.</summary>
        public static object Snapshot(string period, int top)
        {
            lock (Sync)
            {
                Bucket b;
                switch (period)
                {
                    case "all":   b = All; break;
                    case "month":
                        var month = DateTimeOffset.UtcNow.ToLocalTime().ToString("yyyy-MM");
                        b = Months.TryGetValue(month, out var m) ? m : new Bucket();
                        break;
                    default:      b = Session; period = "session"; break;
                }

                return new
                {
                    period,
                    historyLoaded = _historyLoaded,
                    from = b.FirstTs == 0 ? (long?)null : b.FirstTs,
                    to   = b.LastTs  == 0 ? (long?)null : b.LastTs,
                    total = b.Total, ok = b.Ok, failed = b.Failed,
                    deaths = b.Deaths, lethalDeaths = b.LethalDeaths,
                    lethalWindowSeconds = LethalWindowMs / 1000,
                    errors = b.Errors.OrderByDescending(kv => kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value),
                    actions = b.Actions.OrderByDescending(kv => kv.Value.Count).Select(kv => new
                    {
                        action = kv.Key, title = kv.Value.Title, impact = kv.Value.Impact,
                        count = kv.Value.Count, ok = kv.Value.Ok, failed = kv.Value.Failed,
                        avgMs = kv.Value.Count > 0 ? kv.Value.TotalMs / kv.Value.Count : 0, maxMs = kv.Value.MaxMs,
                        lethal = kv.Value.Lethal,
                        lethality = kv.Value.Ok > 0 ? Math.Round((double)kv.Value.Lethal / kv.Value.Ok, 3) : 0,
                        lastTs = kv.Value.LastTs,
                        errors = kv.Value.Errors,
                    }).ToList(),
                    viewers = b.Viewers.Values.OrderByDescending(v => v.Count).Take(top).Select(v => new
                    {
                        user = v.Name, count = v.Count, amounts = v.Amounts, lastTs = v.LastTs,
                    }).ToList(),
                    months = period == "all" ? Months.Keys.OrderBy(k => k).ToList() : null,
                };
            }
        }
    }
}
