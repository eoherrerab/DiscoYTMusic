using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DiscoYTMusicHost
{
    /// <summary>
    /// Just enough JSON for the commands from the mod: objects become Dictionary&lt;string, object&gt;, arrays
    /// List&lt;object&gt;, numbers double. CDP parameters are passed through unchanged with <see cref="Write"/>.
    /// </summary>
    internal static class MiniJson
    {
        /// <summary>Parses <paramref name="s"/>; null if it is not valid JSON.</summary>
        public static object Parse(string s)
        {
            int i = 0;
            try { return Value(s, ref i); }
            catch { return null; }
        }

        private static void SkipWhitespace(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static bool Literal(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) return false;
            i += word.Length;
            return true;
        }

        private static object Value(string s, ref int i)
        {
            SkipWhitespace(s, ref i);
            switch (s[i])
            {
                case '{':
                {
                    var obj = new Dictionary<string, object>();
                    i++;
                    SkipWhitespace(s, ref i);
                    if (s[i] == '}')
                    {
                        i++;
                        return obj;
                    }
                    do
                    {
                        SkipWhitespace(s, ref i);
                        var key = (string)Value(s, ref i);
                        SkipWhitespace(s, ref i);
                        i++; // ':'
                        obj[key] = Value(s, ref i);
                        SkipWhitespace(s, ref i);
                    }
                    while (s[i++] != '}');
                    return obj;
                }
                case '[':
                {
                    var list = new List<object>();
                    i++;
                    SkipWhitespace(s, ref i);
                    if (s[i] == ']')
                    {
                        i++;
                        return list;
                    }
                    do
                    {
                        list.Add(Value(s, ref i));
                        SkipWhitespace(s, ref i);
                    }
                    while (s[i++] != ']');
                    return list;
                }
                case '"':
                {
                    var sb = new StringBuilder();
                    i++;
                    while (s[i] != '"')
                    {
                        if (s[i] != '\\')
                        {
                            sb.Append(s[i++]);
                            continue;
                        }
                        i++;
                        char escaped = s[i++];
                        switch (escaped)
                        {
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'u':
                                sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                                i += 4;
                                break;
                            default: sb.Append(escaped); break; // " \ /
                        }
                    }
                    i++;
                    return sb.ToString();
                }
            }
            if (Literal(s, ref i, "true")) return true;
            if (Literal(s, ref i, "false")) return false;
            if (Literal(s, ref i, "null")) return null;
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
        }

        public static string Write(object o)
        {
            var sb = new StringBuilder();
            Write(o, sb);
            return sb.ToString();
        }

        private static void Write(object o, StringBuilder sb)
        {
            switch (o)
            {
                case null:
                    sb.Append("null");
                    break;
                case string text:
                    sb.Append('"');
                    foreach (char c in text)
                    {
                        if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                        else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                    }
                    sb.Append('"');
                    break;
                case bool flag:
                    sb.Append(flag ? "true" : "false");
                    break;
                case double number:
                    sb.Append(number.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case Dictionary<string, object> obj:
                    sb.Append('{');
                    bool first = true;
                    foreach (var pair in obj)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Write(pair.Key, sb);
                        sb.Append(':');
                        Write(pair.Value, sb);
                    }
                    sb.Append('}');
                    break;
                case List<object> list:
                    sb.Append('[');
                    for (int j = 0; j < list.Count; j++)
                    {
                        if (j > 0) sb.Append(',');
                        Write(list[j], sb);
                    }
                    sb.Append(']');
                    break;
            }
        }
    }
}
