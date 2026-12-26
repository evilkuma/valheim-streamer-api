using System.Collections;
using UnityEngine;

namespace ValheimStreamerApi.Services
{
    /// <summary>
    /// Запуск корутин на объекте плагина. Раньше корутины запускались на игроке и обрывались
    /// при его смерти, оставляя эффекты незавершёнными.
    /// </summary>
    public static class Coroutines
    {
        public static Coroutine Start(IEnumerator routine) =>
            ValheimStreamerApiPlugin.Instance.StartCoroutine(routine);

        public static void Stop(Coroutine coroutine)
        {
            if (coroutine != null) ValheimStreamerApiPlugin.Instance.StopCoroutine(coroutine);
        }
    }
}
