using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace ValheimStreamerApi
{
    /// <summary>Аргументы старых HTTP-обработчиков (контроллеры до переноса на новое ядро).</summary>
    public class HttpEventArgs : EventArgs
    {
        public string Body   { get; }
        public string Action { get; }

        public HttpEventArgs(string body, string action = null)
        {
            Body   = body;
            Action = action;
        }
    }
}

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// Временный мост к старым контроллерам, пока события переносятся на новое ядро.
    /// Работает только на узле-сервере (старые контроллеры рассчитаны на серверный HTTP).
    /// Обработчики теперь вызываются на главном потоке. Удаляется после переноса всех событий.
    /// </summary>
    public sealed class LegacyBridge
    {
        private volatile EventManager _events;

        /// <summary>Вызывается при старте мира (Game.Start), регистрирует старые RPC.</summary>
        internal void OnWorldStart()
        {
            _events = ApiController.Init();
        }

        public bool CanHandle(string path)
        {
            var events = _events;
            return events != null && Resolve(events, path).eventName != null;
        }

        /// <summary>Выполнить старый обработчик (главный поток).</summary>
        public async Task<ActionResult> Handle(string path, string body)
        {
            var events = _events;
            if (events == null || ZNet.instance == null || !ZNet.instance.IsServer())
                return ActionResult.Error(ErrorCodes.Unavailable,
                    "Это событие ещё не перенесено на новое ядро и работает только через HTTP сервера");

            var (eventName, action) = Resolve(events, path);
            object result;
            try
            {
                result = await events.Dispatch<object>(eventName, this, new HttpEventArgs(body, action));
            }
            catch (TimeoutException ex)
            {
                return ActionResult.Error(ErrorCodes.Timeout, ex.Message);
            }

            // Старые обработчики возвращают { error = "..." } при ошибке.
            if (result != null)
            {
                var json = JToken.FromObject(result, JsonParser.Serializer);
                if (json is JObject obj && obj.TryGetValue("error", out var error))
                    return ActionResult.Error(ErrorCodes.Failed, error.ToString(), obj);
                return ActionResult.Success(json);
            }
            return ActionResult.Success();
        }

        private static (string eventName, string action) Resolve(EventManager events, string path)
        {
            if (events.HasEvent(path)) return (path, null);

            int lastSlash = path.LastIndexOf('/');
            if (lastSlash > 0)
            {
                string basePath = path.Substring(0, lastSlash);
                if (events.HasEvent(basePath)) return (basePath, path.Substring(lastSlash + 1));
            }
            return (null, null);
        }
    }
}
