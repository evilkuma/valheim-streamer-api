using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimStreamerApi.Services
{
    /// <summary>
    /// Метки объектов мира, сохраняемые в ZDO (переживают перезаход и рестарт):
    ///  • ExpireAt — время мира (мс), после которого владелец удаляет объект (временные объекты);
    ///  • Kind — вид объекта мода; при каждом появлении объекта у любого клиента
    ///    вызывается зарегистрированный обработчик (например, вешает поведение невидимки).
    /// Обработка — в постфиксе ZNetView.Awake, то есть для каждого клиента и для объектов,
    /// загруженных из сохранения.
    /// </summary>
    public static class WorldObjects
    {
        public static readonly int ExpireAtKey = "StreamerApi.ExpireAt".GetStableHashCode();
        public static readonly int KindKey     = "StreamerApi.Kind".GetStableHashCode();

        private static readonly Dictionary<int, Action<ZNetView>> KindHandlers = new Dictionary<int, Action<ZNetView>>();

        public static long NowMs => ZNet.instance != null ? (long)(ZNet.instance.GetTimeSeconds() * 1000.0) : 0L;

        /// <summary>Регистрирует обработчик появления объектов вида kind.</summary>
        public static void OnKind(string kind, Action<ZNetView> handler) => KindHandlers[kind.GetStableHashCode()] = handler;

        /// <summary>Помечает объект видом и сразу вызывает обработчик (на этом клиенте объект уже прошёл Awake).</summary>
        public static void SetKind(GameObject go, string kind)
        {
            var nview = go.GetComponent<ZNetView>();
            if (nview == null || !nview.IsValid()) return;
            int hash = kind.GetStableHashCode();
            nview.GetZDO().Set(KindKey, hash);
            if (KindHandlers.TryGetValue(hash, out var handler)) handler(nview);
        }

        /// <summary>Делает объект временным: через seconds владелец удалит его.</summary>
        public static void MakeTemporary(GameObject go, float seconds)
        {
            var nview = go.GetComponent<ZNetView>();
            if (nview == null || !nview.IsValid()) return;
            nview.GetZDO().Set(ExpireAtKey, NowMs + (long)(seconds * 1000f));
            if (go.GetComponent<TimedDespawn>() == null) go.AddComponent<TimedDespawn>();
        }

        /// <summary>
        /// Есть ли у объекта владелец, который сейчас в игре. После выхода игрока его ZDO вне
        /// активной зоны остальных сохраняют старый id сессии — такой владелец «мёртвый».
        /// </summary>
        public static bool HasLiveOwner(ZNetView nview)
        {
            long owner = nview.GetZDO().GetOwner();
            if (owner == 0) return false;
            if (owner == ZDOMan.GetSessionID()) return true;
            var server = ZNet.instance.GetServerPeer();
            if (server != null && server.m_uid == owner) return true;
            foreach (var p in ZNet.instance.GetPlayerList())
                if (p.m_characterID.UserID == owner) return true;
            return false;
        }

        /// <summary>Сколько секунд осталось жить объекту; null — объект не временный.</summary>
        public static float? Remaining(ZNetView nview)
        {
            if (nview == null || !nview.IsValid()) return null;
            long expireAt = nview.GetZDO().GetLong(ExpireAtKey, 0L);
            if (expireAt <= 0) return null;
            return Mathf.Max(0f, (expireAt - NowMs) / 1000f);
        }

        [HarmonyPatch(typeof(ZNetView), "Awake")]
        private static class ZNetViewAwakePatch
        {
            [HarmonyPostfix]
            private static void Postfix(ZNetView __instance)
            {
                if (__instance == null) return;
                var zdo = __instance.GetZDO();
                if (zdo == null) return;

                if (zdo.GetLong(ExpireAtKey, 0L) > 0 && __instance.GetComponent<TimedDespawn>() == null)
                    __instance.gameObject.AddComponent<TimedDespawn>();

                int kind = zdo.GetInt(KindKey, 0);
                if (kind != 0 && KindHandlers.TryGetValue(kind, out var handler))
                {
                    try { handler(__instance); }
                    catch (Exception e) { Log.LogError($"[WorldObjects] обработчик вида {kind}: {e}"); }
                }
            }
        }
    }

    /// <summary>
    /// Компонент, который может перехватить истечение срока жизни объекта
    /// (например, модер улетает вместо мгновенного исчезновения).
    /// Возвращает true, если удаление берёт на себя.
    /// </summary>
    public interface IExpireHandler
    {
        bool OnExpired();
    }

    /// <summary>Удаляет временный объект, когда наступает ExpireAt. Удаляет владелец ZDO; истёкший объект без владельца забирает любой клиент.</summary>
    public sealed class TimedDespawn : MonoBehaviour
    {
        private ZNetView _nview;
        private bool     _handled;

        private void Awake()
        {
            _nview = GetComponent<ZNetView>();
            InvokeRepeating(nameof(Check), UnityEngine.Random.Range(0.2f, 1f), 1f);
        }

        private void Check()
        {
            if (_handled || _nview == null || !_nview.IsValid()) return;
            long expireAt = _nview.GetZDO().GetLong(WorldObjects.ExpireAtKey, 0L);
            if (expireAt <= 0 || WorldObjects.NowMs < expireAt) return;
            if (!_nview.IsOwner())
            {
                // Владелец ушёл или объект вне его зоны: истёкший объект забирает любой, у кого он загружен
                if (!WorldObjects.HasLiveOwner(_nview)) _nview.ClaimOwnership();
                return;
            }

            _handled = true;
            foreach (var handler in GetComponents<IExpireHandler>())
                if (handler.OnExpired()) return;
            ZNetScene.instance.Destroy(gameObject);
        }
    }
}
