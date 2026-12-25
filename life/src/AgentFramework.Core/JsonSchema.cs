using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Core
{
    /// <summary>
    /// A small JSON Schema check for tool arguments and output formats: the keywords tool schemas use, and messages a model can act
    /// on. Each message names the path first: "$.file_path expected string."
    /// </summary>
    public static class JsonSchema
    {
        static string TypeOf(JToken value)
        {
            switch (value?.Type)
            {
                case null:
                case JTokenType.Null:
                case JTokenType.Undefined:
                    return "null";
                case JTokenType.Object:
                    return "object";
                case JTokenType.Array:
                    return "array";
                case JTokenType.Integer:
                    return "integer";
                case JTokenType.Float:
                    double d = (double)value;
                    return d == System.Math.Floor(d) && !double.IsInfinity(d) ? "integer" : "number";
                case JTokenType.Boolean:
                    return "boolean";
                default:
                    return "string";
            }
        }

        static bool MatchesType(JToken value, string type)
        {
            string actual = TypeOf(value);
            return actual == type || (type == "number" && actual == "integer");
        }

        static bool Same(JToken a, JToken b) => JToken.DeepEquals(a ?? JValue.CreateNull(), b ?? JValue.CreateNull());

        static bool IsNumber(JToken token) => token != null && (token.Type == JTokenType.Integer || token.Type == JTokenType.Float);

        /// <summary>Null when the value fits the schema; otherwise the first thing that is wrong.</summary>
        public static string Validate(JToken value, JToken schemaToken, string path = "$")
        {
            if (!(schemaToken is JObject schema))
                return null;

            if (schema["anyOf"] is JArray anyOf && !anyOf.Any(option => Validate(value, option, path) == null))
                return $"{path} did not match anyOf schemas.";
            if (schema["oneOf"] is JArray oneOf)
            {
                int matches = oneOf.Count(option => Validate(value, option, path) == null);
                if (matches != 1)
                    return $"{path} matched {matches} oneOf schemas.";
            }

            var type = schema["type"];
            if (type != null && type.Type == JTokenType.String && !MatchesType(value, (string)type))
                return $"{path} expected {(string)type}.";
            if (type is JArray types && !types.Any(t => t.Type == JTokenType.String && MatchesType(value, (string)t)))
                return $"{path} did not match any allowed type.";

            if (schema.TryGetValue("const", out var constant) && !Same(value, constant))
                return $"{path} did not match const value.";
            if (schema["enum"] is JArray values && !values.Any(option => Same(value, option)))
                return $"{path} did not match enum values.";

            if (value is JObject obj)
            {
                if (schema["required"] is JArray required)
                    foreach (var name in required)
                        if (name.Type == JTokenType.String && !obj.ContainsKey((string)name))
                            return $"{path} missing required field '{(string)name}'.";
                var properties = schema["properties"] as JObject;
                if (properties != null)
                    foreach (var property in properties.Properties())
                    {
                        if (!obj.TryGetValue(property.Name, out var field))
                            continue;
                        string error = Validate(field, property.Value, $"{path}.{property.Name}");
                        if (error != null)
                            return error;
                    }
                if (properties != null && schema["additionalProperties"] is JValue additional && additional.Type == JTokenType.Boolean &&
                    !(bool)additional)
                    foreach (var field in obj.Properties())
                        if (!properties.ContainsKey(field.Name))
                            return $"{path} has disallowed additional field '{field.Name}'.";
            }

            if (value is JArray array)
            {
                if (IsNumber(schema["minItems"]) && array.Count < (double)schema["minItems"])
                    return $"{path} has fewer items than minItems.";
                if (IsNumber(schema["maxItems"]) && array.Count > (double)schema["maxItems"])
                    return $"{path} has more items than maxItems.";
                if (schema["items"] is JObject items)
                    for (int i = 0; i < array.Count; ++i)
                    {
                        string error = Validate(array[i], items, $"{path}[{i}]");
                        if (error != null)
                            return error;
                    }
            }

            if (IsNumber(value))
            {
                double number = (double)value;
                if (IsNumber(schema["minimum"]) && number < (double)schema["minimum"])
                    return $"{path} is below minimum.";
                if (IsNumber(schema["maximum"]) && number > (double)schema["maximum"])
                    return $"{path} is above maximum.";
            }

            if (value != null && value.Type == JTokenType.String)
            {
                int length = ((string)value).Length;
                if (IsNumber(schema["minLength"]) && length < (double)schema["minLength"])
                    return $"{path} length is {length}, below minLength {schema["minLength"]}.";
                if (IsNumber(schema["maxLength"]) && length > (double)schema["maxLength"])
                    return $"{path} length is {length}, exceeding maxLength {schema["maxLength"]}. Shorten this field before retrying.";
            }
            return null;
        }

        static readonly Regex Fence = new Regex(@"^```[a-zA-Z]*\s*\n([\s\S]*?)\n?```$");

        /// <summary>A reply that wraps its JSON in a ``` fence, without the fence.</summary>
        public static string StripJsonFence(string text)
        {
            string trimmed = (text ?? "").Trim();
            var match = Fence.Match(trimmed);
            return match.Success ? match.Groups[1].Value.Trim() : trimmed;
        }
    }
}
