using HarmonyLib;
using UnityEngine;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi
{
    /// <summary>
    /// Визит модер: атакует игрока AttackSeconds, затем перестаёт атаковать, улетает
    /// (неуязвима) и удаляется. Компонент стоит на префабе StreamerApi.ModerVisit, поэтому
    /// работает у любого владельца и после перезахода; состояние хранится в ZDO.
    /// </summary>
    public class ModerVisitBehaviour : MonoBehaviour, IExpireHandler
    {
        public const float AttackSeconds = 20f;
        private const float LeaveSeconds = 6f;
        // Удаляем, пока модер ещё в активной зоне владельца: дальше владение снимается
        // и удалять объект становится некому.
        private const float DespawnDistance = 80f;

        private static readonly int LeaveAtKey = "StreamerApi.ModerLeaveAt".GetStableHashCode();

        private static readonly AccessTools.FieldRef<MonsterAI, Character> TargetCreature =
            AccessTools.FieldRefAccess<MonsterAI, Character>("m_targetCreature");

        private ZNetView  _nview;
        private Character _character;
        private MonsterAI _ai;
        private Vector3   _leaveDir;

        public bool IsLeaving => _nview != null && _nview.IsValid() && _nview.GetZDO().GetLong(LeaveAtKey, 0L) > 0;

        private void Awake()
        {
            _nview     = GetComponent<ZNetView>();
            _character = GetComponent<Character>();
            _ai        = GetComponent<MonsterAI>();
        }

        /// <summary>Вызывается при спавне: нацелить на игрока и запустить таймер.</summary>
        public void Init(Player target)
        {
            if (_ai != null)
            {
                _ai.m_attackPlayerObjects = true;
                _ai.m_enableHuntPlayer    = true;
                _ai.Alert();
                TargetCreature(_ai) = target;
            }
            WorldObjects.MakeTemporary(gameObject, AttackSeconds);
        }

        public bool OnExpired()
        {
            StartLeaving();
            return true;
        }

        private void StartLeaving()
        {
            if (IsLeaving) return;
            _nview.GetZDO().Set(LeaveAtKey, WorldObjects.NowMs);
        }

        private void Update()
        {
            if (_nview == null || !_nview.IsValid()) return;
            if (!_nview.IsOwner())
            {
                // Улетевшая без владельца (вышла из зоны прежнего владельца) — забираем и удаляем
                if (IsLeaving && !WorldObjects.HasLiveOwner(_nview)) _nview.ClaimOwnership();
                return;
            }
            if (!IsLeaving)
            {
                // Модер из старых версий мода (без срока жизни) — сразу улетает
                if (WorldObjects.Remaining(_nview) == null) StartLeaving();
                return;
            }

            if (_ai != null && _ai.enabled)
            {
                TargetCreature(_ai) = null;
                _ai.enabled = false;
            }

            long leaveAt = _nview.GetZDO().GetLong(LeaveAtKey, 0L);
            var closest = Player.GetClosestPlayer(transform.position, DespawnDistance);
            if (WorldObjects.NowMs - leaveAt > LeaveSeconds * 1000f || closest == null)
            {
                ZNetScene.instance.Destroy(gameObject);
                return;
            }

            if (_character == null) return;
            if (_leaveDir == Vector3.zero) _leaveDir = ChooseLeaveDirection();
            if (!_character.IsFlying()) _character.TakeOff();
            _character.SetRun(true);
            _character.SetMoveDir(_leaveDir);
        }

        private Vector3 ChooseLeaveDirection()
        {
            Vector3 away = Vector3.zero;
            var player = Player.GetClosestPlayer(transform.position, 200f);
            if (player != null) away = transform.position - player.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 1f)
            {
                var r = Random.insideUnitCircle.normalized;
                away = new Vector3(r.x, 0f, r.y);
            }
            return (away.normalized + Vector3.up * 0.7f).normalized;
        }

        /// <summary>Улетающая модер неуязвима (урон применяется у владельца в RPC_Damage).</summary>
        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class InvulnerableWhileLeaving
        {
            [HarmonyPrefix]
            private static bool Prefix(Character __instance)
            {
                var moder = __instance.GetComponent<ModerVisitBehaviour>();
                return moder == null || !moder.IsLeaving;
            }
        }
    }
}
