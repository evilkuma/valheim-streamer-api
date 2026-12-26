using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ValheimStreamerApi.Core
{
    /// <summary>Где выполняется действие.</summary>
    public enum ActionSide
    {
        /// <summary>На клиенте целевого игрока (эффекты вокруг игрока, инвентарь, погода).</summary>
        Client,
        /// <summary>На сервере мира (время, поиск локаций, общие для мира вещи).</summary>
        Server,
    }

    /// <summary>Влияние события на игрока — для UI, оверлея и статистики.</summary>
    public enum ActionImpact
    {
        Neutral,
        Good,
        Bad,
        Chaos,
    }

    /// <summary>Действие без параметров.</summary>
    public sealed class NoArgs { }

    /// <summary>Описание параметра действия: для валидации, UI, OpenAPI и инструкции.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class ParamAttribute : Attribute
    {
        public string   Description { get; }
        public bool     Required    { get; set; }
        public double   Min         { get; set; } = double.NaN;
        public double   Max         { get; set; } = double.NaN;
        public string[] Allowed     { get; set; }

        public ParamAttribute(string description)
        {
            Description = description;
        }
    }

    /// <summary>Метаданные параметра, собранные из класса аргументов.</summary>
    public sealed class ParamInfo
    {
        public string   Name;
        public string   Type;
        public string   Description;
        public bool     Required;
        public object   Default;
        public double?  Min;
        public double?  Max;
        public string[] Allowed;
    }

    /// <summary>Зарегистрированное действие API: <c>POST /api/&lt;category&gt;/&lt;name&gt;</c>.</summary>
    public sealed class ActionDefinition
    {
        public string       Category     { get; }
        public string       Name         { get; }
        public string       Id           => Category + "/" + Name;
        public ActionSide   Side         { get; }
        public Type         ArgsType     { get; }
        public string       Title        { get; private set; }
        public string       Description  { get; private set; } = "";
        public ActionImpact Impact       { get; private set; } = ActionImpact.Neutral;
        public bool         RouletteSafe { get; private set; }
        public int          TimeoutMs    { get; private set; } = 10000;
        public float        DefaultCooldownSec { get; private set; }
        public bool         Hidden       { get; private set; }
        public IReadOnlyList<ParamInfo> Params { get; }

        private readonly Func<ActionContext, object, Task<object>> _handler;

        internal ActionDefinition(string category, string name, ActionSide side, Type argsType,
            Func<ActionContext, object, Task<object>> handler)
        {
            Category = category.ToLowerInvariant();
            Name     = name.ToLowerInvariant();
            Side     = side;
            ArgsType = argsType;
            Title    = name;
            Params   = ReadParams(argsType);
            _handler = handler;
        }

        // --- fluent-настройка при регистрации ---

        public ActionDefinition WithTitle(string title)            { Title = title; return this; }
        public ActionDefinition WithDescription(string text)       { Description = text; return this; }
        public ActionDefinition WithImpact(ActionImpact impact)    { Impact = impact; return this; }
        public ActionDefinition ForRoulette(bool safe = true)      { RouletteSafe = safe; return this; }
        public ActionDefinition WithTimeout(int seconds)           { TimeoutMs = seconds * 1000; return this; }
        public ActionDefinition WithCooldown(float seconds)        { DefaultCooldownSec = seconds; return this; }
        public ActionDefinition AsHidden()                         { Hidden = true; return this; }

        // --- выполнение ---

        internal Task<object> Invoke(ActionContext ctx, object args) => _handler(ctx, args);

        /// <summary>Разбирает и проверяет аргументы. Бросает <see cref="ApiException"/> с bad_request.</summary>
        internal object ParseArgs(JObject json)
        {
            json ??= new JObject();

            foreach (var p in Params)
            {
                var token = json.GetValue(p.Name, StringComparison.OrdinalIgnoreCase);
                bool missing = token == null || token.Type == JTokenType.Null ||
                               (token.Type == JTokenType.String && string.IsNullOrWhiteSpace((string)token));

                if (missing)
                {
                    if (p.Required)
                        throw new ApiException(ErrorCodes.BadRequest, $"Не указан обязательный параметр '{p.Name}'");
                    continue;
                }

                if ((p.Min.HasValue || p.Max.HasValue) &&
                    (token.Type == JTokenType.Integer || token.Type == JTokenType.Float))
                {
                    double v = token.Value<double>();
                    if (p.Min.HasValue && v < p.Min.Value || p.Max.HasValue && v > p.Max.Value)
                        throw new ApiException(ErrorCodes.LimitExceeded,
                            $"Параметр '{p.Name}' вне диапазона [{p.Min?.ToString() ?? "-∞"}; {p.Max?.ToString() ?? "∞"}]");
                }

                if (p.Allowed != null && token.Type == JTokenType.String)
                {
                    string s = (string)token;
                    if (!p.Allowed.Any(a => string.Equals(a, s, StringComparison.OrdinalIgnoreCase)))
                        throw new ApiException(ErrorCodes.BadRequest,
                            $"Недопустимое значение '{s}' параметра '{p.Name}'. Допустимо: {string.Join(", ", p.Allowed)}");
                }
            }

            try
            {
                return json.ToObject(ArgsType, JsonParser.Serializer);
            }
            catch (JsonException ex)
            {
                throw new ApiException(ErrorCodes.BadRequest, "Неверный формат параметров: " + ex.Message);
            }
        }

        private static IReadOnlyList<ParamInfo> ReadParams(Type argsType)
        {
            var result   = new List<ParamInfo>();
            object probe = null;
            try { probe = Activator.CreateInstance(argsType); } catch { /* без значений по умолчанию */ }

            foreach (var prop in argsType.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (!prop.CanWrite) continue;
                var attr = prop.GetCustomAttribute<ParamAttribute>();
                var json = prop.GetCustomAttribute<JsonPropertyAttribute>();

                result.Add(new ParamInfo
                {
                    Name        = json?.PropertyName ?? prop.Name,
                    Type        = TypeName(prop.PropertyType),
                    Description = attr?.Description ?? "",
                    Required    = attr?.Required ?? false,
                    Default     = probe != null ? prop.GetValue(probe) : null,
                    Min         = attr == null || double.IsNaN(attr.Min) ? (double?)null : attr.Min,
                    Max         = attr == null || double.IsNaN(attr.Max) ? (double?)null : attr.Max,
                    Allowed     = attr?.Allowed,
                });
            }
            return result;
        }

        private static string TypeName(Type t)
        {
            t = Nullable.GetUnderlyingType(t) ?? t;
            if (t == typeof(string)) return "string";
            if (t == typeof(bool)) return "boolean";
            if (t == typeof(int) || t == typeof(long) || t == typeof(short)) return "integer";
            if (t == typeof(float) || t == typeof(double) || t == typeof(decimal)) return "number";
            if (t.IsArray || typeof(System.Collections.IEnumerable).IsAssignableFrom(t)) return "array";
            return "object";
        }
    }
}
