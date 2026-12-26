using System.Linq;
using Newtonsoft.Json.Linq;

namespace ValheimStreamerApi.Core
{
    /// <summary>OpenAPI 3.0 по реестру действий (для Postman, Swagger UI, генераторов клиентов).</summary>
    public static class OpenApi
    {
        public static JObject Build(ActionRegistry registry, string version)
        {
            var paths = new JObject();
            foreach (var d in registry.All.Where(a => !a.Hidden).OrderBy(a => a.Id))
            {
                var props = new JObject
                {
                    ["playerName"] = new JObject { ["type"] = "string", ["description"] = "Целевой игрок (по умолчанию — свой персонаж)" },
                    ["source"] = new JObject { ["$ref"] = "#/components/schemas/Source" },
                };
                var required = new JArray();
                foreach (var p in d.Params)
                {
                    var schema = new JObject { ["type"] = p.Type, ["description"] = p.Description };
                    if (p.Default != null) schema["default"] = JToken.FromObject(p.Default);
                    if (p.Min.HasValue) schema["minimum"] = p.Min.Value;
                    if (p.Max.HasValue) schema["maximum"] = p.Max.Value;
                    if (p.Allowed != null) schema["enum"] = new JArray(p.Allowed.Cast<object>().ToArray());
                    props[p.Name] = schema;
                    if (p.Required) required.Add(p.Name);
                }

                var body = new JObject { ["type"] = "object", ["properties"] = props };
                if (required.Count > 0) body["required"] = required;

                paths["/api/" + d.Id] = new JObject
                {
                    ["post"] = new JObject
                    {
                        ["tags"] = new JArray(d.Category),
                        ["operationId"] = d.Id.Replace('/', '_').Replace('-', '_'),
                        ["summary"] = d.Title ?? d.Id,
                        ["description"] = $"{d.Description}\n\nВыполняется: {(d.Side == ActionSide.Client ? "у игрока" : "на сервере")}. " +
                                          $"Таймаут: {d.TimeoutMs / 1000} с.",
                        ["requestBody"] = new JObject
                        {
                            ["required"] = false,
                            ["content"] = new JObject { ["application/json"] = new JObject { ["schema"] = body } },
                        },
                        ["responses"] = new JObject
                        {
                            ["200"] = Ref("Успех", "Success"),
                            ["default"] = Ref("Ошибка (код в error.code)", "Error"),
                        },
                    },
                };
            }

            foreach (var (verb, summary, description) in new[]
            {
                ("spin", "Прокрутить рулетку",
                 "Выбирает событие (ответ сразу: winner, title, queued), показывает анимацию на оверлее и выполняет событие после неё. " +
                 "\"wait\": true — ответить после выполнения. Перезарядка рулетки — ошибка cooldown, очередь больше 10 — busy."),
                ("preview", "Проверить анимацию рулетки", "То же, что spin, но событие не выполняется и перезарядка не начинается."),
            })
            {
                paths["/api/roulette/{id}/" + verb] = new JObject
                {
                    ["post"] = new JObject
                    {
                        ["tags"] = new JArray("roulette"),
                        ["operationId"] = "roulette_" + verb,
                        ["summary"] = summary,
                        ["description"] = description,
                        ["parameters"] = new JArray(new JObject
                        {
                            ["name"] = "id", ["in"] = "path", ["required"] = true,
                            ["description"] = "Id рулетки из веб-интерфейса (раздел «Рулетки»)",
                            ["schema"] = new JObject { ["type"] = "string" },
                        }),
                        ["requestBody"] = new JObject
                        {
                            ["required"] = false,
                            ["content"] = new JObject
                            {
                                ["application/json"] = new JObject
                                {
                                    ["schema"] = new JObject
                                    {
                                        ["type"] = "object",
                                        ["properties"] = new JObject
                                        {
                                            ["playerName"] = new JObject { ["type"] = "string" },
                                            ["source"] = new JObject { ["$ref"] = "#/components/schemas/Source" },
                                            ["wait"] = new JObject { ["type"] = "boolean", ["default"] = false },
                                        },
                                    },
                                },
                            },
                        },
                        ["responses"] = new JObject
                        {
                            ["200"] = Ref("Успех", "Success"),
                            ["default"] = Ref("Ошибка (код в error.code)", "Error"),
                        },
                    },
                };
            }

            return new JObject
            {
                ["openapi"] = "3.0.3",
                ["info"] = new JObject
                {
                    ["title"] = "Valheim Streamer API",
                    ["version"] = version,
                    ["description"] = "События для стрима в Valheim. Ключ — заголовок X-Api-Key (или ?key=).",
                },
                ["security"] = new JArray(new JObject { ["apiKey"] = new JArray() }),
                ["paths"] = paths,
                ["components"] = new JObject
                {
                    ["securitySchemes"] = new JObject
                    {
                        ["apiKey"] = new JObject { ["type"] = "apiKey", ["in"] = "header", ["name"] = "X-Api-Key" },
                    },
                    ["schemas"] = new JObject
                    {
                        ["Source"] = new JObject
                        {
                            ["type"] = "object",
                            ["description"] = "Кто вызвал событие — для журнала, статистики и оверлея",
                            ["properties"] = new JObject
                            {
                                ["user"]     = new JObject { ["type"] = "string" },
                                ["amount"]   = new JObject { ["type"] = "number" },
                                ["currency"] = new JObject { ["type"] = "string" },
                                ["platform"] = new JObject { ["type"] = "string" },
                                ["message"]  = new JObject { ["type"] = "string" },
                            },
                        },
                        ["Success"] = new JObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JObject
                            {
                                ["ok"] = new JObject { ["type"] = "boolean", ["enum"] = new JArray(true) },
                                ["id"] = new JObject { ["type"] = "string" },
                                ["data"] = new JObject { ["type"] = "object" },
                            },
                        },
                        ["Error"] = new JObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JObject
                            {
                                ["ok"] = new JObject { ["type"] = "boolean", ["enum"] = new JArray(false) },
                                ["id"] = new JObject { ["type"] = "string" },
                                ["error"] = new JObject
                                {
                                    ["type"] = "object",
                                    ["properties"] = new JObject
                                    {
                                        ["code"] = new JObject { ["type"] = "string" },
                                        ["message"] = new JObject { ["type"] = "string" },
                                        ["details"] = new JObject { ["type"] = "object" },
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        private static JObject Ref(string description, string schema) => new JObject
        {
            ["description"] = description,
            ["content"] = new JObject
            {
                ["application/json"] = new JObject { ["schema"] = new JObject { ["$ref"] = "#/components/schemas/" + schema } },
            },
        };
    }
}
