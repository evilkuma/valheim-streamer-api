using System;
using System.Collections.Generic;

namespace ValheimStreamerApi.Core
{
    /// <summary>Коды ошибок API и соответствующие им HTTP-статусы.</summary>
    public static class ErrorCodes
    {
        public const string BadRequest       = "bad_request";
        public const string Unauthorized     = "unauthorized";
        public const string Forbidden        = "forbidden";
        public const string UnknownAction    = "unknown_action";
        public const string PlayerNotFound   = "player_not_found";
        public const string PlayerRequired   = "player_required";
        public const string PlayerDead       = "player_dead";
        public const string NotInGame        = "not_in_game";
        public const string ServerModMissing = "server_mod_missing";
        public const string TargetModMissing = "target_mod_missing";
        public const string VersionMismatch  = "version_mismatch";
        public const string Busy             = "busy";
        public const string Cooldown         = "cooldown";
        public const string RateLimited      = "rate_limited";
        public const string LimitExceeded    = "limit_exceeded";
        public const string NoSpace          = "no_space";
        public const string Unavailable      = "unavailable";
        public const string Timeout          = "timeout";
        public const string Failed           = "failed";
        public const string Internal         = "internal";

        private static readonly Dictionary<string, int> Statuses = new Dictionary<string, int>
        {
            [BadRequest]       = 400,
            [Unauthorized]     = 401,
            [Forbidden]        = 403,
            [UnknownAction]    = 404,
            [PlayerNotFound]   = 404,
            [PlayerRequired]   = 400,
            [PlayerDead]       = 409,
            [NotInGame]        = 503,
            [ServerModMissing] = 503,
            [TargetModMissing] = 503,
            [VersionMismatch]  = 409,
            [Busy]             = 409,
            [Cooldown]         = 429,
            [RateLimited]      = 429,
            [LimitExceeded]    = 400,
            [NoSpace]          = 409,
            [Unavailable]      = 503,
            [Timeout]          = 504,
            [Failed]           = 422,
            [Internal]         = 500,
        };

        public static int HttpStatus(string code) =>
            code != null && Statuses.TryGetValue(code, out var s) ? s : 500;
    }

    /// <summary>Исключение, которое обработчик действия бросает, чтобы вернуть ошибку API.</summary>
    public class ApiException : Exception
    {
        public string Code { get; }
        public object Details { get; }

        public ApiException(string code, string message, object details = null) : base(message)
        {
            Code    = code;
            Details = details;
        }
    }

    /// <summary>Результат выполнения действия: либо данные, либо ошибка.</summary>
    public sealed class ActionResult
    {
        public bool   Ok      { get; private set; }
        public object Data    { get; private set; }
        public string Code    { get; private set; }
        public string Message { get; private set; }
        public object Details { get; private set; }

        public static ActionResult Success(object data = null) =>
            new ActionResult { Ok = true, Data = data };

        public static ActionResult Error(string code, string message, object details = null) =>
            new ActionResult { Ok = false, Code = code, Message = message, Details = details };

        public static ActionResult From(ApiException ex) => Error(ex.Code, ex.Message, ex.Details);

        public int HttpStatus => Ok ? 200 : ErrorCodes.HttpStatus(Code);

        /// <summary>Тело HTTP-ответа: <c>{ok,data}</c> или <c>{ok:false,error}</c>.</summary>
        public object ToBody(string requestId)
        {
            if (Ok) return new { ok = true, id = requestId, data = Data };
            return new { ok = false, id = requestId, error = new { code = Code, message = Message, details = Details } };
        }
    }
}
