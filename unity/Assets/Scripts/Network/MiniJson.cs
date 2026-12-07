// MiniJson — serializacao JSON minima, escrita do zero para o FF 25.
// Suporta objetos (Dictionary<string, object>), arrays (List<object>),
// string, numero (double), bool e null. Sem dependencias externas.
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public static class MiniJson
{
    public static string Serialize(object obj)
    {
        var sb = new StringBuilder();
        WriteValue(sb, obj);
        return sb.ToString();
    }

    static void WriteValue(StringBuilder sb, object obj)
    {
        if (obj == null) { sb.Append("null"); return; }
        if (obj is string) { WriteString(sb, (string)obj); return; }
        if (obj is bool) { sb.Append((bool)obj ? "true" : "false"); return; }
        if (obj is int) { sb.Append(((int)obj).ToString(CultureInfo.InvariantCulture)); return; }
        if (obj is long) { sb.Append(((long)obj).ToString(CultureInfo.InvariantCulture)); return; }
        if (obj is float) { sb.Append(((float)obj).ToString(CultureInfo.InvariantCulture)); return; }
        if (obj is double) { sb.Append(((double)obj).ToString(CultureInfo.InvariantCulture)); return; }
        if (obj is Dictionary<string, object>)
        {
            var dict = (Dictionary<string, object>)obj;
            sb.Append('{');
            bool first = true;
            foreach (var kv in dict)
            {
                if (!first) sb.Append(',');
                first = false;
                WriteString(sb, kv.Key);
                sb.Append(':');
                WriteValue(sb, kv.Value);
            }
            sb.Append('}');
            return;
        }
        if (obj is List<object>)
        {
            var list = (List<object>)obj;
            sb.Append('[');
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(',');
                WriteValue(sb, list[i]);
            }
            sb.Append(']');
            return;
        }
        WriteString(sb, obj.ToString());
    }

    static void WriteString(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                default:
                    if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }

    public static object Parse(string json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        int i = 0;
        SkipWs(json, ref i);
        object v = ReadValue(json, ref i);
        return v;
    }

    public static Dictionary<string, object> ParseObject(string json)
    {
        return Parse(json) as Dictionary<string, object>;
    }

    static void SkipWs(string s, ref int i)
    {
        while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
    }

    static object ReadValue(string s, ref int i)
    {
        SkipWs(s, ref i);
        if (i >= s.Length) return null;
        char c = s[i];
        if (c == '{') return ReadObject(s, ref i);
        if (c == '[') return ReadArray(s, ref i);
        if (c == '"') return ReadString(s, ref i);
        if (c == 't') { i += 4; return true; }
        if (c == 'f') { i += 5; return false; }
        if (c == 'n') { i += 4; return null; }
        return ReadNumber(s, ref i);
    }

    static Dictionary<string, object> ReadObject(string s, ref int i)
    {
        var dict = new Dictionary<string, object>();
        i++; // {
        SkipWs(s, ref i);
        if (i < s.Length && s[i] == '}') { i++; return dict; }
        while (i < s.Length)
        {
            SkipWs(s, ref i);
            string key = ReadString(s, ref i);
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ':') i++;
            object val = ReadValue(s, ref i);
            dict[key] = val;
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ',') { i++; continue; }
            if (i < s.Length && s[i] == '}') { i++; break; }
            break;
        }
        return dict;
    }

    static List<object> ReadArray(string s, ref int i)
    {
        var list = new List<object>();
        i++; // [
        SkipWs(s, ref i);
        if (i < s.Length && s[i] == ']') { i++; return list; }
        while (i < s.Length)
        {
            list.Add(ReadValue(s, ref i));
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ',') { i++; continue; }
            if (i < s.Length && s[i] == ']') { i++; break; }
            break;
        }
        return list;
    }

    static string ReadString(string s, ref int i)
    {
        var sb = new StringBuilder();
        i++; // "
        while (i < s.Length)
        {
            char c = s[i++];
            if (c == '"') break;
            if (c == '\\' && i < s.Length)
            {
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case '/': sb.Append('/'); break;
                    case '\\': sb.Append('\\'); break;
                    case '"': sb.Append('"'); break;
                    case 'u':
                        if (i + 4 <= s.Length)
                        {
                            int code;
                            if (int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                sb.Append((char)code);
                            i += 4;
                        }
                        break;
                    default: sb.Append(e); break;
                }
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    static object ReadNumber(string s, ref int i)
    {
        int start = i;
        while (i < s.Length && "-+0123456789.eE".IndexOf(s[i]) >= 0) i++;
        string num = s.Substring(start, i - start);
        double d;
        if (double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
        return 0d;
    }

    // ---- Acessores seguros (nunca lancam excecao) ----

    public static string GetString(Dictionary<string, object> dict, string key, string fallback)
    {
        if (dict == null) return fallback;
        object v;
        if (!dict.TryGetValue(key, out v) || v == null) return fallback;
        if (v is string) return (string)v;
        return v.ToString();
    }

    public static string GetString(Dictionary<string, object> dict, string key)
    {
        return GetString(dict, key, null);
    }

    public static int GetInt(Dictionary<string, object> dict, string key, int fallback)
    {
        if (dict == null) return fallback;
        object v;
        if (!dict.TryGetValue(key, out v) || v == null) return fallback;
        if (v is double) return (int)(double)v;
        int n;
        if (int.TryParse(v.ToString(), out n)) return n;
        return fallback;
    }

    public static int GetInt(Dictionary<string, object> dict, string key)
    {
        return GetInt(dict, key, 0);
    }

    public static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
    {
        if (dict == null) return fallback;
        object v;
        if (!dict.TryGetValue(key, out v) || v == null) return fallback;
        if (v is bool) return (bool)v;
        return fallback;
    }

    public static Dictionary<string, object> GetObject(Dictionary<string, object> dict, string key)
    {
        if (dict == null) return null;
        object v;
        if (!dict.TryGetValue(key, out v)) return null;
        return v as Dictionary<string, object>;
    }

    public static List<object> GetArray(Dictionary<string, object> dict, string key)
    {
        if (dict == null) return null;
        object v;
        if (!dict.TryGetValue(key, out v)) return null;
        return v as List<object>;
    }
}
