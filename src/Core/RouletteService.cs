using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ValheimStreamerApi.Core
{
    public sealed class RouletteItem
    {
        [JsonProperty("action")] public string  Action { get; set; }
        [JsonProperty("weight")] public double  Weight { get; set; } = 1;
        [JsonProperty("label")]  public string  Label  { get; set; }
        [JsonProperty("args")]   public JObject Args   { get; set; }
    }

    public sealed class Roulette
    {
        [JsonProperty("id")]        public string Id        { get; set; }
        [JsonProperty("title")]     public string Title     { get; set; }
        [JsonProperty("animation")] public string Animation { get; set; } = "wheel";   // wheel | slot | cards
        [JsonProperty("spinSeconds")] public double SpinSeconds { get; set; } = 6;     // 0 — сразу
        [JsonProperty("cooldown")]  public double Cooldown  { get; set; }
        [JsonProperty("noRepeat")]  public int    NoRepeat  { get; set; } = 1;         // не повторять N последних
        [JsonProperty("items")]     public List<RouletteItem> Items { get; set; } = new List<RouletteItem>();
    }

    public sealed class RouletteFile
    {
        [JsonProperty("roulettes")] public List<Roulette> Roulettes { get; set; } = new List<Roulette>();
    }

    /// <summary>
    /// Рулетки: взвешенный выбор с защитой от повторов, кулдаун, очередь прокруток.
    /// Прокрутка сразу отвечает победителем и рассылает событие «spin» оверлею;
    /// действие выполняется после анимации (spinSeconds).
    /// </summary>
    public static class RouletteService
    {
        public const string File = "roulettes.json";
        public const int MaxQueue = 10;
        private static readonly string[] Animations = { "wheel", "slot", "cards" };

        private sealed class State
        {
            public readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
            public readonly List<int> Recent = new List<int>();
            public int Queued;
            public DateTime LastSpin = DateTime.MinValue;
        }

        private static readonly object Sync = new object();
        private static readonly Dictionary<string, State> States = new Dictionary<string, State>(StringComparer.OrdinalIgnoreCase);
        private static readonly System.Random Rng = new System.Random();
        private static ActionRegistry _registry;
        private static ActionRouter _router;
        private static RouletteFile _file;
        private static int _spinCounter;

        public static void Initialize(ActionRegistry registry, ActionRouter router)
        {
            _registry = registry;
            _router = router;
            _file = SettingsStore.Load<RouletteFile>(File);
            if (_file.Roulettes.Count == 0)
            {
                _file.Roulettes.Add(DefaultRoulette());
                SettingsStore.Save(File, _file);
            }
        }

        private static Roulette DefaultRoulette() => new Roulette
        {
            Id = "default",
            Title = "Рулетка событий",
            Items = _registry.All.Where(a => a.RouletteSafe && !a.Hidden).OrderBy(a => a.Id)
                .Select(a => new RouletteItem { Action = a.Id, Weight = 1 }).ToList(),
        };

        public static object List()
        {
            lock (Sync) return new { roulettes = _file.Roulettes.Select(Describe).ToList() };
        }

        private static object Describe(Roulette r)
        {
            double total = r.Items.Where(i => i.Weight > 0).Sum(i => i.Weight);
            return new
            {
                id = r.Id, title = r.Title, animation = r.Animation, spinSeconds = r.SpinSeconds,
                cooldown = r.Cooldown, noRepeat = r.NoRepeat,
                items = r.Items.Select(i => new
                {
                    action = i.Action, weight = i.Weight, label = i.Label, args = i.Args,
                    title = LabelOf(i),
                    impact = _registry.TryGet(i.Action, out var d) ? d.Impact.ToString().ToLowerInvariant() : null,
                    missing = !_registry.TryGet(i.Action, out _),
                    percent = total > 0 && i.Weight > 0 ? Math.Round(100 * i.Weight / total, 1) : 0,
                }).ToList(),
            };
        }

        private static string LabelOf(RouletteItem i) =>
            !string.IsNullOrWhiteSpace(i.Label) ? i.Label
            : _registry.TryGet(i.Action, out var d) ? d.Title ?? d.Id : i.Action;

        /// <summary>Сохранить все рулетки (из интерфейса). Проверяет и нормализует.</summary>
        public static object Save(JObject body)
        {
            var file = body.ToObject<RouletteFile>(JsonParser.Serializer) ?? new RouletteFile();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in file.Roulettes)
            {
                r.Id = (r.Id ?? "").Trim().ToLowerInvariant();
                if (!System.Text.RegularExpressions.Regex.IsMatch(r.Id, "^[a-z0-9][a-z0-9_-]{0,39}$"))
                    throw new ApiException(ErrorCodes.BadRequest, $"Id рулетки '{r.Id}': латиница, цифры, - и _, до 40 символов");
                if (!ids.Add(r.Id))
                    throw new ApiException(ErrorCodes.BadRequest, $"Две рулетки с id '{r.Id}'");
                if (string.IsNullOrWhiteSpace(r.Title)) r.Title = r.Id;
                if (Array.IndexOf(Animations, r.Animation) < 0) r.Animation = "wheel";
                r.SpinSeconds = Math.Max(0, Math.Min(30, r.SpinSeconds));
                r.Cooldown = Math.Max(0, Math.Min(86400, r.Cooldown));
                r.NoRepeat = Math.Max(0, Math.Min(20, r.NoRepeat));
                r.Items ??= new List<RouletteItem>();
                foreach (var i in r.Items)
                {
                    if (!_registry.TryGet(i.Action ?? "", out var def))
                        throw new ApiException(ErrorCodes.BadRequest, $"Рулетка '{r.Id}': события '{i.Action}' нет");
                    if (def.Hidden)
                        throw new ApiException(ErrorCodes.BadRequest, $"Рулетка '{r.Id}': отладочное событие '{i.Action}' нельзя добавить");
                    i.Weight = Math.Max(0, Math.Min(1000, i.Weight));
                }
            }
            lock (Sync)
            {
                _file = file;
                SettingsStore.Save(File, _file);
                foreach (var stale in States.Keys.Where(k => file.Roulettes.All(r => !r.Id.Equals(k, StringComparison.OrdinalIgnoreCase))).ToList())
                    States.Remove(stale);
            }
            return List();
        }

        /// <summary>
        /// Прокрутка: победитель выбирается сразу и возвращается в ответе (бот может написать его в чат),
        /// анимация и выполнение идут по очереди. execute=false — только анимация (проверка оверлея).
        /// wait=true — ответ после выполнения события.
        /// </summary>
        public static async Task<ActionResult> Spin(string id, JObject body, string requestId, bool execute)
        {
            Roulette r;
            State st;
            int winner, position;
            lock (Sync)
            {
                r = _file.Roulettes.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                if (r == null) return ActionResult.Error(ErrorCodes.UnknownAction, $"Рулетки '{id}' нет");
                if (!States.TryGetValue(r.Id, out st)) States[r.Id] = st = new State();

                if (execute && r.Cooldown > 0)
                {
                    double left = (st.LastSpin.AddSeconds(r.Cooldown) - DateTime.UtcNow).TotalSeconds;
                    if (left > 0)
                        return ActionResult.Error(ErrorCodes.Cooldown, $"Рулетка '{r.Title}' на перезарядке",
                            new { retryAfter = Math.Round(left, 1) });
                }
                if (st.Queued >= MaxQueue)
                    return ActionResult.Error(ErrorCodes.Busy, $"В очереди рулетки уже {MaxQueue} прокруток");

                // Кандидаты: известные события с весом > 0, не на перезарядке
                var candidates = r.Items.Select((item, index) => (item, index))
                    .Where(x => x.item.Weight > 0 && _registry.TryGet(x.item.Action, out var d)
                                && (!execute || _router.Limiter.CooldownLeft(d) <= 0))
                    .ToList();
                if (candidates.Count == 0)
                    return ActionResult.Error(ErrorCodes.Unavailable, $"В рулетке '{r.Title}' сейчас нет доступных событий");

                winner = Pick(r, st, candidates);
                if (execute) st.LastSpin = DateTime.UtcNow;
                position = ++st.Queued;
            }

            bool wait = body.Value<bool?>("wait") ?? false;
            var item = r.Items[winner];
            var task = RunQueued(r, st, winner, body["source"] as JObject, (string)body["playerName"], requestId, execute);
            if (wait) return await task;

            return ActionResult.Success(new
            {
                roulette = r.Id, winner = item.Action, title = LabelOf(item),
                queued = position, spinSeconds = r.SpinSeconds, execute,
            });
        }

        private static async Task<ActionResult> RunQueued(Roulette r, State st, int winner,
            JObject source, string playerName, string requestId, bool execute)
        {
            await st.Gate.WaitAsync();
            var item = r.Items[winner];
            try
            {
                _registry.TryGet(item.Action, out var def);
                int spinId = Interlocked.Increment(ref _spinCounter);

                OverlayBus.Publish("spin", new
                {
                    spinId, roulette = r.Id, title = r.Title, animation = r.Animation,
                    durationMs = (int)(r.SpinSeconds * 1000), execute,
                    items = r.Items.Select(i => new
                    {
                        title = LabelOf(i), weight = i.Weight,
                        impact = _registry.TryGet(i.Action, out var d) ? d.Impact.ToString().ToLowerInvariant() : "neutral",
                    }).ToList(),
                    winner, winnerTitle = LabelOf(item), winnerAction = item.Action,
                    source,
                });

                if (r.SpinSeconds > 0) await Task.Delay(TimeSpan.FromSeconds(r.SpinSeconds + 0.5));
                if (!execute)
                    return ActionResult.Success(new { roulette = r.Id, winner = item.Action, title = LabelOf(item), executed = false });

                var args = item.Args != null ? (JObject)item.Args.DeepClone() : new JObject();
                if (source != null) args["source"] = source.DeepClone();
                if (!string.IsNullOrEmpty(playerName)) args["playerName"] = playerName;

                var result = await MainThread.Run(() => _router.ExecuteHttp(def, args, requestId, "roulette", r.Id));
                return result.Ok
                    ? ActionResult.Success(new { roulette = r.Id, winner = item.Action, title = LabelOf(item), executed = true, result = result.Data })
                    : ActionResult.Error(result.Code, $"Рулетка выбрала «{LabelOf(item)}»: {result.Message}",
                        new { roulette = r.Id, winner = item.Action, details = result.Details });
            }
            catch (Exception ex)
            {
                Log.LogError($"[Roulette] {r.Id}: {ex}");
                return ActionResult.Error(ErrorCodes.Internal, ex.Message);
            }
            finally
            {
                lock (Sync) st.Queued--;
                st.Gate.Release();
            }
        }

        private static int Pick(Roulette r, State st, List<(RouletteItem item, int index)> candidates)
        {
            // Вызывается под lock (Sync)
            var pool = candidates.Where(c => !st.Recent.Contains(c.index)).ToList();
            if (pool.Count == 0) pool = candidates;

            double total = pool.Sum(c => c.item.Weight);
            double roll = Rng.NextDouble() * total;
            int winner = pool[pool.Count - 1].index;
            foreach (var c in pool)
            {
                roll -= c.item.Weight;
                if (roll < 0) { winner = c.index; break; }
            }

            st.Recent.Add(winner);
            while (st.Recent.Count > r.NoRepeat) st.Recent.RemoveAt(0);
            return winner;
        }
    }
}
