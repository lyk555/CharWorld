using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AgentFramework.Model
{
    /// <summary>
    /// JSON as the protocols need it: strings stay strings (no dates read into them), numbers as they are, the order of fields
    /// kept, written compact.
    /// </summary>
    public static class Json
    {
        static JToken Read(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(text)))
                {
                    reader.DateParseHandling = DateParseHandling.None;
                    reader.FloatParseHandling = FloatParseHandling.Double;
                    var token = JToken.ReadFrom(reader);
                    // Anything after the value makes the text something else.
                    while (reader.Read())
                        if (reader.TokenType != JsonToken.Comment)
                            return null;
                    return token;
                }
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>The text as a JSON object; null when it is not one.</summary>
        public static JObject ParseObject(string text) => Read(text) as JObject;

        /// <summary>The text as a JSON array; null when it is not one.</summary>
        public static JArray ParseArray(string text) => Read(text) as JArray;

        public static JToken Parse(string text) => Read(text);

        /// <summary>The parser's reason a text is not valid JSON, with where; empty when it parses (it may still not be an object).</summary>
        public static string ParseError(string text, out int line, out int column)
        {
            line = column = 0;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(text ?? "")))
                {
                    reader.DateParseHandling = DateParseHandling.None;
                    JToken.ReadFrom(reader);
                    return "";
                }
            }
            catch (JsonReaderException e)
            {
                line = e.LineNumber;
                column = e.LinePosition;
                return e.Message;
            }
        }

        public static string Write(JToken token) => token == null ? "" : token.ToString(Formatting.None);

        public static string Str(this JObject o, string name)
        {
            return o != null && o.TryGetValue(name, out var v) && v.Type == JTokenType.String ? (string)v : null;
        }

        public static bool TryStr(this JObject o, string name, out string value)
        {
            value = Str(o, name);
            return value != null;
        }

        public static JObject Obj(this JObject o, string name)
        {
            return o != null && o.TryGetValue(name, out var v) ? v as JObject : null;
        }

        public static JArray Arr(this JObject o, string name)
        {
            return o != null && o.TryGetValue(name, out var v) ? v as JArray : null;
        }

        public static bool TryLong(this JObject o, string name, out long value)
        {
            value = 0;
            if (o == null || !o.TryGetValue(name, out var v) || (v.Type != JTokenType.Integer && v.Type != JTokenType.Float))
                return false;
            value = (long)(double)v;
            return true;
        }

        public static bool TryInt(this JObject o, string name, out int value)
        {
            value = 0;
            if (!TryLong(o, name, out long l))
                return false;
            value = (int)l;
            return true;
        }

        public static JObject Typed(string type) => new JObject { ["type"] = type };
    }
}
