using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>
    /// Zero-dependency RFC 8259 JSON parser and pretty-printer shared identically across
    /// netstandard2.1 (Unturned/Mono) and net8.0 (portable unit tests).
    /// </summary>
    public static class UnderbarrelJsonCodec
    {
        /// <summary>Parses a JSON document into primitive objects, dictionaries, and lists.</summary>
        public static object Parse(string json)
        {
            if (json == null)
            {
                throw new FormatException("JSON input cannot be null.");
            }

            var parser = new Parser(json);
            object value = parser.ParseValue();
            parser.SkipWhitespace();
            if (!parser.IsAtEnd)
            {
                throw new FormatException($"Unexpected trailing character '{parser.Peek()}' at position {parser.Position}.");
            }

            return value;
        }

        /// <summary>Serializes a dictionary/list/primitive graph into deterministic pretty-printed JSON.</summary>
        public static string Serialize(object value)
        {
            var sb = new StringBuilder(512);
            WriteValue(sb, value, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        public static Dictionary<string, object> ExpectObject(object value, string context)
        {
            if (value is Dictionary<string, object> dict)
            {
                return dict;
            }

            throw new FormatException($"Expected JSON object for {context}.");
        }

        public static List<object> ExpectArray(object value, string context)
        {
            if (value is List<object> list)
            {
                return list;
            }

            throw new FormatException($"Expected JSON array for {context}.");
        }

        public static bool TryGetCaseInsensitive(Dictionary<string, object> dict, string key, out object value)
        {
            if (dict.TryGetValue(key, out value))
            {
                return true;
            }

            foreach (KeyValuePair<string, object> kv in dict)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = kv.Value;
                    return true;
                }
            }

            value = null;
            return false;
        }

        public static string GetString(Dictionary<string, object> dict, string key, string fallback = "")
        {
            if (TryGetCaseInsensitive(dict, key, out object raw) && raw is string s)
            {
                return s;
            }

            return fallback;
        }

        public static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            if (TryGetCaseInsensitive(dict, key, out object raw) && raw is bool b)
            {
                return b;
            }

            return fallback;
        }

        public static int GetInt32(Dictionary<string, object> dict, string key, int fallback)
        {
            if (!TryGetCaseInsensitive(dict, key, out object raw) || raw == null)
            {
                return fallback;
            }

            if (raw is long l && l >= int.MinValue && l <= int.MaxValue)
            {
                return (int)l;
            }

            if (raw is double d)
            {
                return (int)d;
            }

            return fallback;
        }

        public static ulong GetUInt64(Dictionary<string, object> dict, string key, ulong fallback)
        {
            if (!TryGetCaseInsensitive(dict, key, out object raw) || raw == null)
            {
                return fallback;
            }

            if (raw is ulong ul)
            {
                return ul;
            }

            if (raw is long l && l >= 0)
            {
                return (ulong)l;
            }

            if (raw is string s && ulong.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsed))
            {
                return parsed;
            }

            return fallback;
        }

        public static ushort GetUInt16(Dictionary<string, object> dict, string key, ushort fallback)
        {
            int val = GetInt32(dict, key, fallback);
            if (val < 0 || val > ushort.MaxValue)
            {
                return fallback;
            }

            return (ushort)val;
        }

        public static byte GetByte(Dictionary<string, object> dict, string key, byte fallback)
        {
            int val = GetInt32(dict, key, fallback);
            if (val < 0 || val > byte.MaxValue)
            {
                return fallback;
            }

            return (byte)val;
        }

        private static void WriteValue(StringBuilder sb, object value, int indent)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }

            if (value is bool b)
            {
                sb.Append(b ? "true" : "false");
                return;
            }

            if (value is string s)
            {
                WriteString(sb, s);
                return;
            }

            if (value is byte || value is sbyte || value is short || value is ushort || value is int || value is uint || value is long || value is ulong)
            {
                sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }

            if (value is float f)
            {
                sb.Append(f.ToString("R", CultureInfo.InvariantCulture));
                return;
            }

            if (value is double d)
            {
                sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }

            if (value is IDictionary<string, object> dict)
            {
                if (dict.Count == 0)
                {
                    sb.Append("{}");
                    return;
                }

                sb.Append("{\n");
                int i = 0;
                foreach (KeyValuePair<string, object> kv in dict)
                {
                    if (i++ > 0)
                    {
                        sb.Append(",\n");
                    }

                    AppendIndent(sb, indent + 2);
                    WriteString(sb, kv.Key);
                    sb.Append(": ");
                    WriteValue(sb, kv.Value, indent + 2);
                }

                sb.Append('\n');
                AppendIndent(sb, indent);
                sb.Append('}');
                return;
            }

            if (value is IList<object> list)
            {
                if (list.Count == 0)
                {
                    sb.Append("[]");
                    return;
                }

                sb.Append("[\n");
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0)
                    {
                        sb.Append(",\n");
                    }

                    AppendIndent(sb, indent + 2);
                    WriteValue(sb, list[i], indent + 2);
                }

                sb.Append('\n');
                AppendIndent(sb, indent);
                sb.Append(']');
                return;
            }

            throw new NotSupportedException($"Unsupported JSON value type: {value.GetType().FullName}");
        }

        private static void AppendIndent(StringBuilder sb, int count)
        {
            for (int i = 0; i < count; i++)
            {
                sb.Append(' ');
            }
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }

            sb.Append('"');
        }

        private sealed class Parser
        {
            private readonly string _src;
            private int _pos;

            public Parser(string src)
            {
                _src = src;
                _pos = 0;
            }

            public int Position => _pos;
            public bool IsAtEnd => _pos >= _src.Length;

            public char Peek() => _pos < _src.Length ? _src[_pos] : '\0';

            public void SkipWhitespace()
            {
                while (_pos < _src.Length)
                {
                    char c = _src[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\uFEFF')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            public object ParseValue()
            {
                SkipWhitespace();
                if (IsAtEnd)
                {
                    throw new FormatException("Unexpected end of JSON input.");
                }

                char c = _src[_pos];
                switch (c)
                {
                    case '{': return ParseObject();
                    case '[': return ParseArray();
                    case '"': return ParseString();
                    case 't': return ParseLiteral("true", true);
                    case 'f': return ParseLiteral("false", false);
                    case 'n': return ParseLiteral("null", null);
                    default:
                        if (c == '-' || (c >= '0' && c <= '9'))
                        {
                            return ParseNumber();
                        }

                        throw new FormatException($"Unexpected character '{c}' at position {_pos}.");
                }
            }

            private Dictionary<string, object> ParseObject()
            {
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                _pos++; // '{'
                SkipWhitespace();
                if (!IsAtEnd && _src[_pos] == '}')
                {
                    _pos++;
                    return dict;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (IsAtEnd || _src[_pos] != '"')
                    {
                        throw new FormatException($"Expected object property name at position {_pos}.");
                    }

                    string key = ParseString();
                    SkipWhitespace();
                    if (IsAtEnd || _src[_pos] != ':')
                    {
                        throw new FormatException($"Expected ':' after property '{key}' at position {_pos}.");
                    }

                    _pos++;
                    dict[key] = ParseValue();
                    SkipWhitespace();
                    if (IsAtEnd)
                    {
                        throw new FormatException("Unterminated JSON object.");
                    }

                    if (_src[_pos] == '}')
                    {
                        _pos++;
                        return dict;
                    }

                    if (_src[_pos] != ',')
                    {
                        throw new FormatException($"Expected ',' or '}}' in JSON object at position {_pos}.");
                    }

                    _pos++;
                }
            }

            private List<object> ParseArray()
            {
                var list = new List<object>();
                _pos++; // '['
                SkipWhitespace();
                if (!IsAtEnd && _src[_pos] == ']')
                {
                    _pos++;
                    return list;
                }

                while (true)
                {
                    list.Add(ParseValue());
                    SkipWhitespace();
                    if (IsAtEnd)
                    {
                        throw new FormatException("Unterminated JSON array.");
                    }

                    if (_src[_pos] == ']')
                    {
                        _pos++;
                        return list;
                    }

                    if (_src[_pos] != ',')
                    {
                        throw new FormatException($"Expected ',' or ']' in JSON array at position {_pos}.");
                    }

                    _pos++;
                }
            }

            private string ParseString()
            {
                _pos++; // '"'
                var sb = new StringBuilder();
                while (_pos < _src.Length)
                {
                    char c = _src[_pos++];
                    if (c == '"')
                    {
                        return sb.ToString();
                    }

                    if (c == '\\')
                    {
                        if (_pos >= _src.Length)
                        {
                            throw new FormatException("Unterminated string escape.");
                        }

                        char esc = _src[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 > _src.Length)
                                {
                                    throw new FormatException("Incomplete unicode escape.");
                                }

                                string hex = _src.Substring(_pos, 4);
                                _pos += 4;
                                if (!ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code))
                                {
                                    throw new FormatException($"Invalid unicode escape '\\u{hex}'.");
                                }

                                sb.Append((char)code);
                                break;
                            default:
                                throw new FormatException($"Invalid string escape '\\{esc}'.");
                        }
                    }
                    else if (c < 0x20)
                    {
                        throw new FormatException($"Unescaped control character in JSON string at position {_pos - 1}.");
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                throw new FormatException("Unterminated JSON string.");
            }

            private object ParseLiteral(string literal, object value)
            {
                if (_pos + literal.Length > _src.Length || string.CompareOrdinal(_src, _pos, literal, 0, literal.Length) != 0)
                {
                    throw new FormatException($"Expected '{literal}' at position {_pos}.");
                }

                _pos += literal.Length;
                return value;
            }

            private object ParseNumber()
            {
                int start = _pos;
                if (_src[_pos] == '-')
                {
                    _pos++;
                }

                while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9')
                {
                    _pos++;
                }

                bool isFloat = false;
                if (_pos < _src.Length && _src[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                if (_pos < _src.Length && (_src[_pos] == 'e' || _src[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _src.Length && (_src[_pos] == '+' || _src[_pos] == '-'))
                    {
                        _pos++;
                    }

                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                string token = _src.Substring(start, _pos - start);
                if (!isFloat)
                {
                    if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
                    {
                        return l;
                    }

                    if (ulong.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong ul))
                    {
                        return ul;
                    }
                }

                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                {
                    return d;
                }

                throw new FormatException($"Invalid JSON number '{token}' at position {start}.");
            }
        }
    }
}
