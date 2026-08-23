using Newtonsoft.Json.Linq;

namespace JsonTableTransformerService.Helpers
{
    public static class JsonFlattener
    {

        public static List<Dictionary<string, object>> FlattenJson(string json)
        {
            var result = new List<Dictionary<string, object>>();
            var token = JToken.Parse(json);

            if (token is JArray array)
            {
                foreach (var item in array)
                {
                    if (item is JObject obj)
                    {
                        result.Add(FlattenObject(obj));
                    }
                }
            }
            else if (token is JObject obj)
            {
                result.Add(FlattenObject(obj));
            }

            return result;
        }

        private static Dictionary<string, object> FlattenObject(JObject obj, string prefix = "")
        {
            var dict = new Dictionary<string, object>();

            foreach (var property in obj.Properties())
            {
                string key = string.IsNullOrEmpty(prefix) ? property.Name : $"{prefix}_{property.Name}";

                if (property.Value is JObject nestedObj)
                {
                    var nestedDict = FlattenObject(nestedObj, key);
                    foreach (var kvp in nestedDict)
                        dict[kvp.Key] = kvp.Value;
                }
                else if (property.Value is JArray array)
                {
                    for (int i = 0; i < array.Count; i++)
                    {
                        if (array[i] is JObject itemObj)
                        {
                            var nestedDict = FlattenObject(itemObj, $"{key}_{i}");
                            foreach (var kvp in nestedDict)
                                dict[kvp.Key] = kvp.Value;
                        }
                        else
                        {
                            dict[$"{key}_{i}"] = array[i].ToString();
                        }
                    }
                }
                else
                {
                    dict[key] = property.Value?.ToString() ?? "NULL";
                }
            }

            return dict;
        }
    }
}