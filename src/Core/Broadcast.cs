using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// Рассылка визуальных эффектов всем остальным игрокам (Y6): например, гейзеры и руны,
    /// которые раньше видел только вызвавший игрок. Урон считает только инициатор.
    /// Игроки без мода сообщение просто игнорируют.
    /// </summary>
    public static class Broadcast
    {
        private const string Rpc = "StreamerApi.Broadcast";

        private static readonly Dictionary<string, Action<long, JObject>> Handlers =
            new Dictionary<string, Action<long, JObject>>();

        private static ZRoutedRpc _registeredOn;

        /// <summary>Подписка на тип сообщения (регистрируется один раз при старте плагина).</summary>
        public static void On(string kind, Action<long, JObject> handler) => Handlers[kind] = handler;

        internal static void RegisterRpc()
        {
            var rpc = ZRoutedRpc.instance;
            if (rpc == null || rpc == _registeredOn) return;
            rpc.Register<ZPackage>(Rpc, Handle);
            _registeredOn = rpc;
        }

        /// <summary>Отправить всем, кроме себя.</summary>
        public static void ToOthers(string kind, object payload)
        {
            if (ZRoutedRpc.instance == null || _registeredOn != ZRoutedRpc.instance) return;
            var p = new ZPackage();
            p.Write(NetTransport.Protocol);
            p.Write(kind);
            p.Write(JsonParser.Serialize(payload));
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, p);
        }

        private static void Handle(long sender, ZPackage p)
        {
            if (sender == ZDOMan.GetSessionID()) return; // своё сообщение уже обработано локально
            if (ZNet.instance != null && ZNet.instance.IsDedicated()) return; // серверу визуал не нужен

            try
            {
                if (p.ReadInt() != NetTransport.Protocol) return;
                string kind = p.ReadString();
                var payload = JObject.Parse(p.ReadString());
                if (Handlers.TryGetValue(kind, out var handler))
                    handler(sender, payload);
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Broadcast от {sender}: {ex.Message}");
            }
        }
    }
}
