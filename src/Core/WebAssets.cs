using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;

namespace ValheimStreamerApi.Core
{
    /// <summary>
    /// Встроенные в DLL файлы веб-интерфейса (src/Web/*): «/» — интерфейс, «/overlay» — оверлей OBS,
    /// «/web/имя» — прочие файлы. Страницы не содержат секретов: ключ вводится в интерфейсе
    /// или передаётся в адресе оверлея (?key=).
    /// </summary>
    public static class WebAssets
    {
        private static Dictionary<string, byte[]> _files;

        private static readonly Dictionary<string, string> Routes = new Dictionary<string, string>
        {
            [""]         = "index.html",
            ["/ui"]      = "index.html",
            ["/overlay"] = "overlay.html",
        };

        public static bool TryServe(string path, HttpListenerResponse response, out int status)
        {
            status = 404;
            Load();
            string name = Routes.TryGetValue(path, out var routed) ? routed
                        : path.StartsWith("/web/") ? path.Substring("/web/".Length) : null;
            if (name == null || !_files.TryGetValue(name, out var bytes)) return false;

            response.StatusCode = status = 200;
            response.ContentType = ContentType(name);
            response.Headers["Cache-Control"] = "no-cache";
            response.ContentLength64 = bytes.Length;
            response.OutputStream.Write(bytes, 0, bytes.Length);
            return true;
        }

        private static void Load()
        {
            if (_files != null) return;
            var files = new Dictionary<string, byte[]>();
            var asm = Assembly.GetExecutingAssembly();
            foreach (var res in asm.GetManifestResourceNames())
            {
                if (!res.StartsWith("Web/")) continue;
                using (var s = asm.GetManifestResourceStream(res))
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    files[res.Substring("Web/".Length).ToLowerInvariant()] = ms.ToArray();
                }
            }
            _files = files;
        }

        private static string ContentType(string name)
        {
            switch (Path.GetExtension(name))
            {
                case ".html": return "text/html; charset=utf-8";
                case ".js":   return "application/javascript; charset=utf-8";
                case ".css":  return "text/css; charset=utf-8";
                case ".svg":  return "image/svg+xml";
                case ".png":  return "image/png";
                case ".mp3":  return "audio/mpeg";
                case ".ogg":  return "audio/ogg";
                case ".wav":  return "audio/wav";
                default:      return "application/octet-stream";
            }
        }
    }
}
