using UnityEngine;
using ValheimStreamerApi.Services;

namespace ValheimStreamerApi
{
    /// <summary>
    /// Дракон-спутник: дружественный, следует за игроком, живёт Lifetime секунд
    /// (общий механизм временных объектов). В имени — обратный отсчёт.
    /// </summary>
    public class DragonCompanionBehaviour : MonoBehaviour
    {
        public const  float  Lifetime = 300f;
        private const string BaseName = "Дракон";

        // Ключ срока жизни из старых версий мода (секунды мира, float)
        private static readonly int LegacyExpireKey = "StreamerApi.DragonExpireAt".GetStableHashCode();

        private Character _character;
        private ZNetView  _nview;

        private void Awake()
        {
            _character = GetComponent<Character>();
            _nview     = GetComponent<ZNetView>();

            if (_character != null)
            {
                _character.m_faction = Character.Faction.Players;
                _character.SetTamed(true);
                _character.SetMaxHealth(1000f);
                _character.m_health = 1000f;
                _character.m_name   = BaseName;
            }

            var monsterAI = GetComponent<MonsterAI>();
            if (monsterAI != null)
            {
                monsterAI.m_attackPlayerObjects               = false;
                monsterAI.m_enableHuntPlayer                  = false;
                monsterAI.m_fleeIfHurtWhenTargetCantBeReached = true;
            }

            var drop = GetComponent<CharacterDrop>();
            if (drop != null) drop.m_drops.Clear();

            var tameable = GetComponent<Tameable>();
            if (tameable != null) tameable.m_commandable = true;
        }

        /// <summary>Вызывается только при первом спавне.</summary>
        public void Init(Player owner)
        {
            WorldObjects.MakeTemporary(gameObject, Lifetime);
            GetComponent<Tameable>()?.Command(owner);
        }

        private void Start()
        {
            if (_nview == null || !_nview.IsValid()) return;
            InvokeRepeating(nameof(UpdateName), 0f, 1f);
        }

        private void UpdateName()
        {
            if (_nview == null || !_nview.IsValid()) return;
            var left = WorldObjects.Remaining(_nview);
            if (left == null && _nview.IsOwner()) left = MigrateLegacy();
            if (_character != null && left != null)
                _character.m_name = $"{BaseName} [{Mathf.CeilToInt(left.Value)}с]";
        }

        /// <summary>Дракон из старой версии мода: переносим срок на общий механизм.</summary>
        private float MigrateLegacy()
        {
            float legacy = _nview.GetZDO().GetFloat(LegacyExpireKey, 0f);
            float remaining = Mathf.Max(0f, legacy - (float)ZNet.instance.GetTimeSeconds());
            WorldObjects.MakeTemporary(gameObject, remaining);
            return remaining;
        }
    }
}
