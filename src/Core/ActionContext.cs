using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimStreamerApi.Core
{
    /// <summary>Кто инициировал событие: зритель, сумма, платформа. Необязательное поле запроса <c>source</c>.</summary>
    public sealed class SourceInfo
    {
        [JsonProperty("user")]     public string User     { get; set; }
        [JsonProperty("amount")]   public double? Amount  { get; set; }
        [JsonProperty("currency")] public string Currency { get; set; }
        [JsonProperty("platform")] public string Platform { get; set; }
        [JsonProperty("message")]  public string Message  { get; set; }
    }

    /// <summary>Целевой игрок, как его видит сервер.</summary>
    public sealed class TargetInfo
    {
        public string  Name;
        /// <summary>UID пира; 0 — локальный игрок этого узла (хост или одиночная игра).</summary>
        public long    PeerUid;
        public Vector3 Position;

        public bool IsLocal => PeerUid == 0;
    }

    /// <summary>Контекст выполнения действия. Всегда используется только на главном потоке.</summary>
    public sealed class ActionContext
    {
        public string           RequestId { get; internal set; }
        public ActionDefinition Action    { get; internal set; }
        public SourceInfo       Source    { get; internal set; }
        /// <summary>Имя игрока из запроса; null — «сам» (локальный игрок узла, принявшего HTTP).</summary>
        public string           TargetName { get; internal set; }
        /// <summary>Для серверных действий: найденный целевой игрок (может быть null, если игрок не указан).</summary>
        public TargetInfo       Target    { get; internal set; }

        internal ActionRouter Router { get; set; }

        /// <summary>Настройки мода на этом узле.</summary>
        public ApiConfig Config => ValheimStreamerApiPlugin.Instance.ApiConfig;

        /// <summary>Локальный игрок (для клиентских действий). Проверен роутером: жив и существует.</summary>
        public Player Player => Player.m_localPlayer;

        /// <summary>
        /// Из серверного действия выполнить клиентское действие у целевого игрока
        /// (например, найти локацию на сервере и телепортировать игрока на клиенте).
        /// </summary>
        public Task<ActionResult> CallClient(string actionId, object args) =>
            Router.CallClientFromServer(this, actionId, args);

        /// <summary>Требует, чтобы был указан целевой игрок; иначе ошибка player_required.</summary>
        public TargetInfo RequireTarget()
        {
            if (Target == null)
                throw new ApiException(ErrorCodes.PlayerRequired, "Не указан игрок (playerName)");
            return Target;
        }
    }
}
