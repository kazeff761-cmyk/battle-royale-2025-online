using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// BATTLE ROYALE 2025 ONLINE — MiniJson: tiny JSON parser (no dependencies).
/// Used to read the "type" field of WebSocket messages and to pull simple
/// values out of a JSON object. Full object mapping is done with
/// JsonUtility + [Serializable] DTOs (see OnlineGameClient / ApiClient).
/// Supports objects, arrays, strings (with escapes), numbers, bool, null.
/// </summary>
public static class MiniJson
{
    /// <summary>Parses a JSON document. Returns Dictionary&lt;string, object&gt;,
    /// List&lt;object&gt;, string, double, bool or null.</summary>
    public static object Parse(string json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        var parser = new Parser(json);
        return parser.ParseValue();
    }

    /// <summary>Reads a top-level string field, or null if absent / not a string.</summary>
    public static string GetString(string json, string key)
    {
        var obj = Parse(json) as Dictionary<string, object>;
        if (obj == null || !obj.TryGetValue(key, out object value))
        {
            return null;
        }

        return value as string;
    }

    /// <summary>Reads a top-level numeric field, or defaultValue if absent.</summary>
    public static float GetFloat(string json, string key, float defaultValue = 0f)
    {
        var obj = Parse(json) as Dictionary<string, object>;
        if (obj == null || !obj.TryGetValue(key, out object value))
        {
            return defaultValue;
        }

        if (value is double d) return (float)d;
        if (value is string s && float.TryParse(s, out float f)) return f;
        return defaultValue;
    }

    /// <summary>Reads a top-level integer field, or defaultValue if absent.</summary>
    public static int GetInt(string json, string key, int defaultValue = 0)
    {
        return (int)GetFloat(json, key, defaultValue);
    }

    /// <summary>Reads a top-level boolean field, or defaultValue if absent.</summary>
    public static bool GetBool(string json, string key, bool defaultValue = false)
    {
        var obj = Parse(json) as Dictionary<string, object>;
        if (obj == null || !obj.TryGetValue(key, out object value))
        {
            return defaultValue;
        }

        if (value is bool b) return b;
        return defaultValue;
    }

    /// <summary>Reads a nested string field: obj[key][subKey].</summary>
    public static string GetNestedString(string json, string key, string subKey)
    {
        var obj = Parse(json) as Dictionary<string, object>;
        if (obj == null || !obj.TryGetValue(key, out object value)) return null;
        var inner = value as Dictionary<string, object>;
        if (inner == null || !inner.TryGetValue(subKey, out object innerValue)) return null;
        return innerValue as string;
    }

    /// <summary>Serializes a flat Dictionary&lt;string, object&gt; to JSON.
    /// Values may be string, bool, int, float, double, Vector3-like
    /// Dictionary, or null. Nested dictionaries are serialized recursively.
    /// Used to build outgoing WebSocket messages without JsonUtility
    /// (whose field names cannot contain the ':' in message "type").</summary>
    public static string Serialize(Dictionary<string, object> dict)
    {
        var sb = new StringBuilder();
        WriteValue(sb, dict);
        return sb.ToString();
    }

    private static void WriteValue(StringBuilder sb, object value)
    {
        if (value == null)
        {
            sb.Append("null");
        }
        else if (value is string s)
        {
            sb.Append('"');
            sb.Append(Escape(s));
            sb.Append('"');
        }
        else if (value is bool b)
        {
            sb.Append(b ? "true" : "false");
        }
        else if (value is int i)
        {
            sb.Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else if (value is float f)
        {
            sb.Append(f.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else if (value is double d)
        {
            sb.Append(d.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else if (value is Dictionary<string, object> dict)
        {
            sb.Append('{');
            bool first = true;
            foreach (var kv in dict)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"');
                sb.Append(Escape(kv.Key));
                sb.Append("\":");
                WriteValue(sb, kv.Value);
            }
            sb.Append('}');
        }
        else
        {
            sb.Append('"');
            sb.Append(Escape(value.ToString()));
            sb.Append('"');
        }
    }

    private static string Escape(string s)
    {
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"")
            .Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
    }

    // --- Recursive-descent parser -------------------------------------------------

    private sealed class Parser
    {
        private readonly string json;
        private int index;

        public Parser(string json)
        {
            this.json = json;
        }

        public object ParseValue()
        {
            SkipWhitespace();
            if (index >= json.Length) return null;

            char c = json[index];
            if (c == '{') return ParseObject();
            if (c == '[') return ParseArray();
            if (c == '"') return ParseString();
            if (c == 't' || c == 'f') return ParseBool();
            if (c == 'n') { Expect("null"); return null; }
            return ParseNumber();
        }

        private Dictionary<string, object> ParseObject()
        {
            var dict = new Dictionary<string, object>();
            index++; // '{'
            SkipWhitespace();
            if (index < json.Length && json[index] == '}')
            {
                index++;
                return dict;
            }

            while (index < json.Length)
            {
                SkipWhitespace();
                string key = ParseString();
                SkipWhitespace();
                if (index < json.Length && json[index] == ':') index++;
                object value = ParseValue();
                dict[key] = value;
                SkipWhitespace();
                if (index < json.Length && json[index] == ',') { index++; continue; }
                if (index < json.Length && json[index] == '}') { index++; break; }
                break;
            }
            return dict;
        }

        private List<object> ParseArray()
        {
            var list = new List<object>();
            index++; // '['
            SkipWhitespace();
            if (index < json.Length && json[index] == ']')
            {
                index++;
                return list;
            }

            while (index < json.Length)
            {
                list.Add(ParseValue());
                SkipWhitespace();
                if (index < json.Length && json[index] == ',') { index++; continue; }
                if (index < json.Length && json[index] == ']') { index++; break; }
                break;
            }
            return list;
        }

        private string ParseString()
        {
            index++; // opening '"'
            var sb = new StringBuilder();
            while (index < json.Length)
            {
                char c = json[index++];
                if (c == '"') break;
                if (c == '\\' && index < json.Length)
                {
                    char e = json[index++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (index + 4 <= json.Length)
                            {
                                string hex = json.Substring(index, 4);
                                index += 4;
                                sb.Append((char)Convert.ToInt32(hex, 16));
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private bool ParseBool()
        {
            if (json.Substring(index).StartsWith("true"))
            {
                index += 4;
                return true;
            }
            Expect("false");
            return false;
        }

        private double ParseNumber()
        {
            int start = index;
            while (index < json.Length && "-+0123456789.eE".IndexOf(json[index]) >= 0)
            {
                index++;
            }
            string num = json.Substring(start, index - start);
            double.TryParse(num, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double value);
            return value;
        }

        private void Expect(string literal)
        {
            if (json.Substring(index).StartsWith(literal))
            {
                index += literal.Length;
            }
        }

        private void SkipWhitespace()
        {
            while (index < json.Length && char.IsWhiteSpace(json[index]))
            {
                index++;
            }
        }
    }
}
