using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// Перенос работы на главный поток Unity. Почти всё API игры (и UnityEngine.Random)
    /// можно вызывать только с главного потока, а HTTP-запросы приходят из фонового.
    /// </summary>
    public static class MainThread
    {
        private static readonly ConcurrentQueue<Action> Queue = new ConcurrentQueue<Action>();
        private static int _mainThreadId = -1;

        public static bool IsMainThread => Thread.CurrentThread.ManagedThreadId == _mainThreadId;

        /// <summary>Вызывается из Awake плагина (на главном потоке).</summary>
        internal static void Initialize() => _mainThreadId = Thread.CurrentThread.ManagedThreadId;

        /// <summary>Вызывается из Update плагина: выполняет накопившиеся задачи.</summary>
        internal static void Pump()
        {
            // Ограничиваем количество задач за кадр, чтобы всплеск запросов не подвесил кадр.
            for (int i = 0; i < 64 && Queue.TryDequeue(out var action); i++)
            {
                try { action(); }
                catch (Exception ex) { Log.LogError($"Ошибка в задаче главного потока: {ex}"); }
            }
        }

        public static void Post(Action action) => Queue.Enqueue(action);

        /// <summary>
        /// Выполняет асинхронную функцию на главном потоке. Продолжения ожидающего кода
        /// запускаются асинхронно, чтобы фоновый HTTP-поток не выполнялся на главном.
        /// </summary>
        public static Task<T> Run<T>(Func<Task<T>> func)
        {
            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            Post(() =>
            {
                Task<T> task;
                try { task = func(); }
                catch (Exception ex) { tcs.TrySetException(ex); return; }

                task.ContinueWith(t =>
                {
                    if (t.IsFaulted) tcs.TrySetException(t.Exception.InnerExceptions);
                    else if (t.IsCanceled) tcs.TrySetCanceled();
                    else tcs.TrySetResult(t.Result);
                }, TaskContinuationOptions.ExecuteSynchronously);
            });
            return tcs.Task;
        }
    }
}
