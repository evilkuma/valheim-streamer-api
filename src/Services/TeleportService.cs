using System.Collections;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using ValheimStreamerApi.Core;

namespace ValheimStreamerApi.Services
{
    /// <summary>
    /// Телепорт игрока (п. 8 ревью): честный результат, расчёт высоты цели,
    /// distantTeleport (без отскока «портал заблокирован») и доводка до земли после прибытия.
    /// </summary>
    public static class TeleportService
    {
        public const int TimeoutSeconds = 30;

        private static readonly AccessTools.FieldRef<Character, float> MaxAirAltitude =
            AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");

        public sealed class Result
        {
            public float x, y, z;
            public float distance;
        }

        /// <param name="knownHeight">Высота цели известна точно (локация, кровать) — не пересчитывать.</param>
        public static Task<Result> TeleportAsync(Player player, Vector3 target, bool knownHeight)
        {
            if (player.IsTeleporting())
                throw new ApiException(ErrorCodes.Busy, "Игрок уже телепортируется");

            if (!knownHeight)
                target.y = EstimateHeight(target);

            var tcs = new TaskCompletionSource<Result>();
            Coroutines.Start(Run(player, target, knownHeight, tcs));
            return tcs.Task;
        }

        /// <summary>Высота по генератору мира (работает на клиенте до загрузки зоны), не ниже воды.</summary>
        public static float EstimateHeight(Vector3 p)
        {
            float h = WorldGenerator.instance.GetHeight(p.x, p.z);
            return Mathf.Max(h, ZoneSystem.instance.m_waterLevel) + 0.5f;
        }

        private static IEnumerator Run(Player player, Vector3 target, bool knownHeight, TaskCompletionSource<Result> tcs)
        {
            Vector3 from = player.transform.position;

            // Отцепить от руля корабля, седла, стула, кровати.
            if (player.GetDoodadController() != null) player.StopDoodadControl();
            if (player.IsAttached() || player.IsAttachedToShip()) player.AttachStop();

            // Перезарядка телепорта игры — 2 с: ждём до 3 с вместо отказа.
            float waitUntil = Time.time + 3f;
            while (!player.TeleportTo(target, player.transform.rotation, distantTeleport: true))
            {
                if (player == null || player.IsDead())
                {
                    tcs.TrySetException(new ApiException(ErrorCodes.PlayerDead, "Игрок погиб до телепорта"));
                    yield break;
                }
                if (player.IsTeleporting() || Time.time > waitUntil)
                {
                    tcs.TrySetException(new ApiException(ErrorCodes.Busy, "Телепорт сейчас невозможен (перезарядка или уже идёт)"));
                    yield break;
                }
                yield return new WaitForSeconds(0.25f);
            }

            float deadline = Time.time + TimeoutSeconds - 2f;
            while (player != null && player.IsTeleporting())
            {
                if (Time.time > deadline)
                {
                    tcs.TrySetException(new ApiException(ErrorCodes.Failed, "Телепорт не завершился вовремя"));
                    yield break;
                }
                yield return null;
            }
            if (player == null)
            {
                tcs.TrySetException(new ApiException(ErrorCodes.Failed, "Игрок исчез во время телепорта"));
                yield break;
            }

            // Доводка: если игрок под землёй или висит в воздухе — ставим на поверхность без урона от падения.
            yield return null;
            Vector3 pos = player.transform.position;
            if (TryFixHeight(pos, knownHeight, out float fixedY))
            {
                pos.y = fixedY;
                player.transform.position = pos;
                var body = player.GetComponent<Rigidbody>();
                if (body != null) body.linearVelocity = Vector3.zero;
            }
            MaxAirAltitude(player) = player.transform.position.y;

            pos = player.transform.position;
            tcs.TrySetResult(new Result { x = pos.x, y = pos.y, z = pos.z, distance = Vector3.Distance(from, pos) });
        }

        private static readonly int SolidMask =
            LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");

        /// <summary>
        /// Опора — рельеф, а не первый объект сверху: луч с большой высоты попадает в кроны деревьев.
        /// Под землёй → ставим на рельеф (с учётом низких камней и построек над ним).
        /// Высоко в воздухе (высота была оценкой) → ставим на то, что прямо под игроком.
        /// </summary>
        private static bool TryFixHeight(Vector3 pos, bool knownHeight, out float y)
        {
            var zs = ZoneSystem.instance;
            float terrain = zs.GetGroundHeight(pos);
            float water = zs.m_waterLevel;

            if (pos.y < terrain - 0.5f)
            {
                float top = terrain;
                var from = new Vector3(pos.x, terrain + 3f, pos.z);
                if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 6f, SolidMask)) top = Mathf.Max(top, hit.point.y);
                y = Mathf.Max(top, water) + 0.5f;
                return true;
            }

            if (!knownHeight)
            {
                float below = terrain;
                if (Physics.Raycast(pos + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 2000f, SolidMask))
                    below = Mathf.Max(hit.point.y, terrain);
                float surface = Mathf.Max(below, water);
                if (pos.y > surface + 3f)
                {
                    y = surface + 0.5f;
                    return true;
                }
            }

            y = pos.y;
            return false;
        }
    }
}
