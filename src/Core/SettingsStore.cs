using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// JSON-файлы настроек веб-интерфейса в BepInEx/config/ValheimStreamerApi/
    /// (кулдауны, оверлей, рулетки). Запись атомарная: через временный файл.
    /// </summary>
    public static class SettingsStore
    {
        private static readonly object Sync = new object();

        public static T Load<T>(string file) where T : class, new()
        {
            lock (Sync)
            {
                var path = Path.Combine(EventJournal.Directory, file);
                try
                {
                    if (File.Exists(path))
                        return JsonConvert.DeserializeObject<T>(File.ReadAllText(path, Encoding.UTF8), JsonParser.Settings) ?? new T();
                }
                catch (Exception ex)
                {
                    Log.LogWarning($"[Settings] {file} не прочитан ({ex.Message}) — используются значения по умолчанию");
                    try { File.Copy(path, path + ".broken", true); } catch { /* не критично */ }
                }
                return new T();
            }
        }

        public static void Save<T>(string file, T value)
        {
            lock (Sync)
            {
                Directory.CreateDirectory(EventJournal.Directory);
                var path = Path.Combine(EventJournal.Directory, file);
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(value, Formatting.Indented, JsonParser.Settings), Encoding.UTF8);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
        }
    }
}
