using Newtonsoft.Json;

namespace ValheimStreamerApi
{
    public static class JsonParser
    {
        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            NullValueHandling     = NullValueHandling.Ignore,
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
        };

        public static readonly JsonSerializer Serializer = JsonSerializer.Create(Settings);

        public static TResult Parse<TResult>(string value)
        {
            return JsonConvert.DeserializeObject<TResult>(value, Settings);
        }

        public static TResult Parse<TResult>(ZPackage pkg)
        {
            string jsonData = pkg.ReadString();
            return JsonConvert.DeserializeObject<TResult>(jsonData, Settings);
        }

        public static string Serialize(object data)
        {
            return JsonConvert.SerializeObject(data, Formatting.None, Settings);
        }
    }
}
