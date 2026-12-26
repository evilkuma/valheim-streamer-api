using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// Модуль действий одной категории (<c>/api/&lt;category&gt;/...</c>).
    /// Наследники находятся по рефлексии и регистрируются при старте плагина.
    /// </summary>
    public abstract class ActionModule
    {
        public abstract string Category { get; }

        public abstract void Register(ActionRegistry.Builder actions);
    }

    /// <summary>Реестр всех действий. Заполняется один раз при старте плагина и дальше только читается.</summary>
    public sealed class ActionRegistry
    {
        private readonly Dictionary<string, ActionDefinition> _actions =
            new Dictionary<string, ActionDefinition>(StringComparer.OrdinalIgnoreCase);

        public IEnumerable<ActionDefinition> All => _actions.Values;

        public bool TryGet(string id, out ActionDefinition action) => _actions.TryGetValue(id, out action);

        public static ActionRegistry Discover()
        {
            var registry = new ActionRegistry();
            var types = Assembly.GetExecutingAssembly().GetTypes()
                .Where(t => !t.IsAbstract && typeof(ActionModule).IsAssignableFrom(t))
                .OrderBy(t => t.Name);

            foreach (var type in types)
            {
                try
                {
                    var module = (ActionModule)Activator.CreateInstance(type);
                    module.Register(new Builder(registry, module.Category));
                }
                catch (Exception ex)
                {
                    Log.LogError($"Не удалось зарегистрировать модуль {type.Name}: {ex}");
                }
            }

            Log.LogInfo($"Зарегистрировано действий: {registry._actions.Count}");
            return registry;
        }

        private ActionDefinition Add(ActionDefinition def)
        {
            if (_actions.ContainsKey(def.Id))
                throw new InvalidOperationException($"Действие {def.Id} зарегистрировано дважды");
            _actions[def.Id] = def;
            return def;
        }

        /// <summary>Регистрация действий внутри модуля.</summary>
        public sealed class Builder
        {
            private readonly ActionRegistry _registry;
            private readonly string _category;

            internal Builder(ActionRegistry registry, string category)
            {
                _registry = registry;
                _category = category;
            }

            /// <summary>Действие на клиенте целевого игрока; асинхронный обработчик.</summary>
            public ActionDefinition Client<TArgs>(string name, Func<ActionContext, TArgs, Task<object>> handler) =>
                Add<TArgs>(name, ActionSide.Client, handler);

            /// <summary>Действие на клиенте целевого игрока; синхронный обработчик.</summary>
            public ActionDefinition Client<TArgs>(string name, Func<ActionContext, TArgs, object> handler) =>
                Add<TArgs>(name, ActionSide.Client, (c, a) => Task.FromResult(handler(c, a)));

            /// <summary>Действие на сервере; асинхронный обработчик.</summary>
            public ActionDefinition Server<TArgs>(string name, Func<ActionContext, TArgs, Task<object>> handler) =>
                Add<TArgs>(name, ActionSide.Server, handler);

            /// <summary>Действие на сервере; синхронный обработчик.</summary>
            public ActionDefinition Server<TArgs>(string name, Func<ActionContext, TArgs, object> handler) =>
                Add<TArgs>(name, ActionSide.Server, (c, a) => Task.FromResult(handler(c, a)));

            private ActionDefinition Add<TArgs>(string name, ActionSide side, Func<ActionContext, TArgs, Task<object>> handler) =>
                _registry.Add(new ActionDefinition(_category, name, side, typeof(TArgs),
                    (ctx, args) => handler(ctx, (TArgs)args)));
        }
    }
}
