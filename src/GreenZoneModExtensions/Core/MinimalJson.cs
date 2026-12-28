using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace GreenZone.ModExtensions.Core
{
    internal enum JsonValueKind
    {
        Null,
        Boolean,
        Number,
        String,
        Array,
        Object
    }

    internal sealed class JsonValue
    {
        public static readonly JsonValue NullValue = new JsonValue(JsonValueKind.Null);

        private readonly bool boolValue;
        private readonly long integerValue;
        private readonly bool isInteger;
        private readonly double numberValue;
        private readonly string stringValue;
        private readonly JsonArray arrayValue;
        private readonly JsonObject objectValue;

        private JsonValue(JsonValueKind kind)
        {
            Kind = kind;
        }

        private JsonValue(bool value)
        {
            Kind = JsonValueKind.Boolean;
            boolValue = value;
        }

        private JsonValue(long value)
        {
            Kind = JsonValueKind.Number;
            isInteger = true;
            integerValue = value;
            numberValue = value;
        }

        private JsonValue(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new FormatException("JSON does not support NaN or Infinity numbers.");
            }

            Kind = JsonValueKind.Number;
            isInteger = false;
            numberValue = value;
        }

        private JsonValue(string value)
        {
            Kind = JsonValueKind.String;
            stringValue = value ?? string.Empty;
        }

        private JsonValue(JsonArray value)
        {
            Kind = JsonValueKind.Array;
            arrayValue = value ?? new JsonArray();
        }

        private JsonValue(JsonObject value)
        {
            Kind = JsonValueKind.Object;
            objectValue = value ?? new JsonObject();
        }

        public JsonValueKind Kind { get; }

        public bool IsIntegerNumber => Kind == JsonValueKind.Number && isInteger;

        public bool AsBoolean() => Kind == JsonValueKind.Boolean && boolValue;

        public long AsInt64() => isInteger ? integerValue : Convert.ToInt64(numberValue, CultureInfo.InvariantCulture);

        public double AsDouble() => isInteger ? integerValue : numberValue;

        public string AsString() => Kind == JsonValueKind.String ? stringValue : null;

        public JsonArray AsArray() => Kind == JsonValueKind.Array ? arrayValue : null;

        public JsonObject AsObject() => Kind == JsonValueKind.Object ? objectValue : null;

        public bool TryGetBoolean(out bool value)
        {
            if (Kind == JsonValueKind.Boolean)
            {
                value = boolValue;
                return true;
            }

            value = false;
            return false;
        }

        public bool TryGetInt32(out int value)
        {
            if (Kind == JsonValueKind.Number)
            {
                if (isInteger && integerValue >= int.MinValue && integerValue <= int.MaxValue)
                {
                    value = (int)integerValue;
                    return true;
                }

                if (!isInteger && numberValue >= int.MinValue && numberValue <= int.MaxValue &&
                    Math.Abs(numberValue - Math.Truncate(numberValue)) < 1e-9)
                {
                    value = (int)Math.Truncate(numberValue);
                    return true;
                }
            }

            value = 0;
            return false;
        }

        public bool TryGetUInt32(out uint value)
        {
            if (Kind == JsonValueKind.Number)
            {
                if (isInteger && integerValue >= 0 && integerValue <= uint.MaxValue)
                {
                    value = (uint)integerValue;
                    return true;
                }

                if (!isInteger && numberValue >= 0 && numberValue <= uint.MaxValue &&
                    Math.Abs(numberValue - Math.Truncate(numberValue)) < 1e-9)
                {
                    value = (uint)Math.Truncate(numberValue);
                    return true;
                }
            }

            value = 0;
            return false;
        }

        public bool TryGetUInt16(out ushort value)
        {
            if (TryGetInt32(out var intVal) && intVal >= 0 && intVal <= ushort.MaxValue)
            {
                value = (ushort)intVal;
                return true;
            }

            value = 0;
            return false;
        }

        public bool TryGetByte(out byte value)
        {
            if (TryGetInt32(out var intVal) && intVal >= 0 && intVal <= byte.MaxValue)
            {
                value = (byte)intVal;
                return true;
            }

            value = 0;
            return false;
        }

        public bool TryGetDouble(out double value)
        {
            if (Kind == JsonValueKind.Number)
            {
                value = AsDouble();
                return true;
            }

            value = 0;
            return false;
        }

        public static JsonValue FromBoolean(bool value) => new JsonValue(value);

        public static JsonValue FromInteger(long value) => new JsonValue(value);

        public static JsonValue FromDouble(double value) => new JsonValue(value);

        public static JsonValue FromString(string value) => value == null ? NullValue : new JsonValue(value);

        public static JsonValue FromArray(JsonArray value) => new JsonValue(value);

        public static JsonValue FromObject(JsonObject value) => new JsonValue(value);
    }

    internal sealed class JsonArray
    {
        private readonly List<JsonValue> items = new List<JsonValue>();

        public int Count => items.Count;

        public JsonValue this[int index] => items[index];

        public void Add(JsonValue value) => items.Add(value ?? JsonValue.NullValue);
    }

    internal sealed class JsonObject
    {
        private readonly List<KeyValuePair<string, JsonValue>> entries = new List<KeyValuePair<string, JsonValue>>();
        private readonly Dictionary<string, int> indexByKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public int Count => entries.Count;

        public IReadOnlyList<KeyValuePair<string, JsonValue>> Entries => entries;

        public void Set(string key, JsonValue value)
        {
            if (key == null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            var effectiveValue = value ?? JsonValue.NullValue;
            if (indexByKey.TryGetValue(key, out var existingIndex))
            {
                entries[existingIndex] = new KeyValuePair<string, JsonValue>(key, effectiveValue);
            }
            else
            {
                indexByKey[key] = entries.Count;
                entries.Add(new KeyValuePair<string, JsonValue>(key, effectiveValue));
            }
        }

        public bool TryGetValue(string key, out JsonValue value)
        {
            if (key != null && indexByKey.TryGetValue(key, out var index))
            {
                value = entries[index].Value;
                return true;
            }

            value = null;
            return false;
        }
    }

    /// <summary>
    /// Zero-dependency, reflection-free RFC-8259 JSON parser and pretty-printer shared across modules.
    /// </summary>
    internal static class MinimalJson
    {
        private const int MaxDepth = 64;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static JsonValue Parse(string json)
        {
            if (json == null)
            {
                throw new FormatException("JSON input is null.");
            }

            var parser = new Parser(json);
            var value = parser.ParseRoot();
            return value;
        }

        public static string Serialize(JsonValue value, bool indented = true)
        {
            var sb = new StringBuilder(256);
            WriteValue(sb, value ?? JsonValue.NullValue, indented, 0);
            if (indented)
            {
                sb.Append('\n');
            }

            return sb.ToString();
        }

        public static void AtomicWriteUtf8(string filePath, string content)
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(tempPath, content ?? string.Empty, Utf8NoBom);
                if (File.Exists(filePath))
                {
                    File.Replace(tempPath, filePath, destinationBackupFileName: null);
                }
                else
                {
                    File.Move(tempPath, filePath);
                }
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch { /* best-effort cleanup */ }
                }
            }
        }

        private static void WriteValue(StringBuilder sb, JsonValue value, bool indented, int depth)
        {
            switch (value.Kind)
            {
                case JsonValueKind.Null:
                    sb.Append("null");
                    break;
                case JsonValueKind.Boolean:
                    sb.Append(value.AsBoolean() ? "true" : "false");
                    break;
                case JsonValueKind.Number:
                    if (value.IsIntegerNumber)
                    {
                        sb.Append(value.AsInt64().ToString(CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        var dbl = value.AsDouble();
                        sb.Append(dbl.ToString("G17", CultureInfo.InvariantCulture));
                    }
                    break;
                case JsonValueKind.String:
                    WriteEscapedString(sb, value.AsString());
                    break;
                case JsonValueKind.Array:
                    WriteArray(sb, value.AsArray(), indented, depth);
                    break;
                case JsonValueKind.Object:
                    WriteObject(sb, value.AsObject(), indented, depth);
                    break;
                default:
                    throw new FormatException("Unsupported JSON value kind.");
            }
        }

        private static void WriteArray(StringBuilder sb, JsonArray array, bool indented, int depth)
        {
            if (array.Count == 0)
            {
                sb.Append("[]");
                return;
            }

            sb.Append('[');
            for (var i = 0; i < array.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                if (indented)
                {
                    sb.Append('\n');
                    AppendIndent(sb, depth + 1);
                }

                WriteValue(sb, array[i], indented, depth + 1);
            }

            if (indented)
            {
                sb.Append('\n');
                AppendIndent(sb, depth);
            }

            sb.Append(']');
        }

        private static void WriteObject(StringBuilder sb, JsonObject obj, bool indented, int depth)
        {
            if (obj.Count == 0)
            {
                sb.Append("{}");
                return;
            }

            sb.Append('{');
            var entries = obj.Entries;
            for (var i = 0; i < entries.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                if (indented)
                {
                    sb.Append('\n');
                    AppendIndent(sb, depth + 1);
                }

                WriteEscapedString(sb, entries[i].Key);
                sb.Append(indented ? ": " : ":");
                WriteValue(sb, entries[i].Value, indented, depth + 1);
            }

            if (indented)
            {
                sb.Append('\n');
                AppendIndent(sb, depth);
            }

            sb.Append('}');
        }

        private static void AppendIndent(StringBuilder sb, int depth)
        {
            for (var i = 0; i < depth; i++)
            {
                sb.Append("  ");
            }
        }

        private static void WriteEscapedString(StringBuilder sb, string text)
        {
            sb.Append('"');
            if (!string.IsNullOrEmpty(text))
            {
                for (var i = 0; i < text.Length; i++)
                {
                    var ch = text[i];
                    switch (ch)
                    {
                        case '"':
                            sb.Append("\\\"");
                            break;
                        case '\\':
                            sb.Append("\\\\");
                            break;
                        case '\b':
                            sb.Append("\\b");
                            break;
                        case '\f':
                            sb.Append("\\f");
                            break;
                        case '\n':
                            sb.Append("\\n");
                            break;
                        case '\r':
                            sb.Append("\\r");
                            break;
                        case '\t':
                            sb.Append("\\t");
                            break;
                        default:
                            if (ch < 0x20)
                            {
                                sb.Append("\\u");
                                sb.Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(ch);
                            }
                            break;
                    }
                }
            }

            sb.Append('"');
        }

        private struct Parser
        {
            private readonly string text;
            private int pos;

            public Parser(string json)
            {
                text = json;
                pos = 0;
                if (text.Length > 0 && text[0] == '\uFEFF')
                {
                    pos = 1;
                }
            }

            public JsonValue ParseRoot()
            {
                SkipWhitespace();
                var value = ParseValue(0);
                SkipWhitespace();
                if (pos < text.Length)
                {
                    throw new FormatException($"Unexpected trailing character '{text[pos]}' at position {pos}.");
                }

                return value;
            }

            private JsonValue ParseValue(int depth)
            {
                if (depth > MaxDepth)
                {
                    throw new FormatException($"JSON nesting depth exceeded maximum limit ({MaxDepth}).");
                }

                SkipWhitespace();
                if (pos >= text.Length)
                {
                    throw new FormatException($"Unexpected end of JSON input at position {pos}.");
                }

                var ch = text[pos];
                switch (ch)
                {
                    case '{':
                        return ParseObject(depth + 1);
                    case '[':
                        return ParseArray(depth + 1);
                    case '"':
                        return JsonValue.FromString(ParseString());
                    case 't':
                        ConsumeLiteral("true");
                        return JsonValue.FromBoolean(true);
                    case 'f':
                        ConsumeLiteral("false");
                        return JsonValue.FromBoolean(false);
                    case 'n':
                        ConsumeLiteral("null");
                        return JsonValue.NullValue;
                    default:
                        if (ch == '-' || (ch >= '0' && ch <= '9'))
                        {
                            return ParseNumber();
                        }

                        throw new FormatException($"Unexpected character '{ch}' at position {pos}.");
                }
            }

            private JsonValue ParseObject(int depth)
            {
                pos++; // '{'
                SkipWhitespace();
                var obj = new JsonObject();
                if (pos < text.Length && text[pos] == '}')
                {
                    pos++;
                    return JsonValue.FromObject(obj);
                }

                while (true)
                {
                    SkipWhitespace();
                    if (pos >= text.Length || text[pos] != '"')
                    {
                        throw new FormatException($"Expected property name string at position {pos}.");
                    }

                    var key = ParseString();
                    SkipWhitespace();
                    if (pos >= text.Length || text[pos] != ':')
                    {
                        throw new FormatException($"Expected ':' after property '{key}' at position {pos}.");
                    }

                    pos++;
                    var val = ParseValue(depth);
                    obj.Set(key, val);

                    SkipWhitespace();
                    if (pos >= text.Length)
                    {
                        throw new FormatException($"Unterminated JSON object at position {pos}.");
                    }

                    if (text[pos] == ',')
                    {
                        pos++;
                        continue;
                    }

                    if (text[pos] == '}')
                    {
                        pos++;
                        return JsonValue.FromObject(obj);
                    }

                    throw new FormatException($"Expected ',' or '}}' in JSON object at position {pos}.");
                }
            }

            private JsonValue ParseArray(int depth)
            {
                pos++; // '['
                SkipWhitespace();
                var array = new JsonArray();
                if (pos < text.Length && text[pos] == ']')
                {
                    pos++;
                    return JsonValue.FromArray(array);
                }

                while (true)
                {
                    var val = ParseValue(depth);
                    array.Add(val);

                    SkipWhitespace();
                    if (pos >= text.Length)
                    {
                        throw new FormatException($"Unterminated JSON array at position {pos}.");
                    }

                    if (text[pos] == ',')
                    {
                        pos++;
                        continue;
                    }

                    if (text[pos] == ']')
                    {
                        pos++;
                        return JsonValue.FromArray(array);
                    }

                    throw new FormatException($"Expected ',' or ']' in JSON array at position {pos}.");
                }
            }

            private string ParseString()
            {
                pos++; // opening '"'
                var sb = new StringBuilder();
                while (pos < text.Length)
                {
                    var ch = text[pos++];
                    if (ch == '"')
                    {
                        return sb.ToString();
                    }

                    if (ch < 0x20)
                    {
                        throw new FormatException($"Unescaped control character in JSON string at position {pos - 1}.");
                    }

                    if (ch != '\\')
                    {
                        sb.Append(ch);
                        continue;
                    }

                    if (pos >= text.Length)
                    {
                        throw new FormatException($"Unterminated escape sequence at position {pos}.");
                    }

                    var esc = text[pos++];
                    switch (esc)
                    {
                        case '"':
                            sb.Append('"');
                            break;
                        case '\\':
                            sb.Append('\\');
                            break;
                        case '/':
                            sb.Append('/');
                            break;
                        case 'b':
                            sb.Append('\b');
                            break;
                        case 'f':
                            sb.Append('\f');
                            break;
                        case 'n':
                            sb.Append('\n');
                            break;
                        case 'r':
                            sb.Append('\r');
                            break;
                        case 't':
                            sb.Append('\t');
                            break;
                        case 'u':
                            if (pos + 4 > text.Length)
                            {
                                throw new FormatException($"Incomplete \\u escape sequence at position {pos}.");
                            }

                            var hex = text.Substring(pos, 4);
                            if (!ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var codeUnit))
                            {
                                throw new FormatException($"Invalid hex escape '\\u{hex}' at position {pos}.");
                            }

                            pos += 4;
                            sb.Append((char)codeUnit);
                            break;
                        default:
                            throw new FormatException($"Invalid escape character '\\{esc}' at position {pos - 1}.");
                    }
                }

                throw new FormatException("Unterminated JSON string.");
            }

            private JsonValue ParseNumber()
            {
                var start = pos;
                var hasFractionOrExponent = false;

                if (text[pos] == '-')
                {
                    pos++;
                }

                if (pos >= text.Length)
                {
                    throw new FormatException($"Invalid number at position {start}.");
                }

                if (text[pos] == '0')
                {
                    pos++;
                }
                else if (text[pos] >= '1' && text[pos] <= '9')
                {
                    while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9')
                    {
                        pos++;
                    }
                }
                else
                {
                    throw new FormatException($"Invalid number at position {start}.");
                }

                if (pos < text.Length && text[pos] == '.')
                {
                    hasFractionOrExponent = true;
                    pos++;
                    if (pos >= text.Length || text[pos] < '0' || text[pos] > '9')
                    {
                        throw new FormatException($"Expected digit after decimal point at position {pos}.");
                    }

                    while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9')
                    {
                        pos++;
                    }
                }

                if (pos < text.Length && (text[pos] == 'e' || text[pos] == 'E'))
                {
                    hasFractionOrExponent = true;
                    pos++;
                    if (pos < text.Length && (text[pos] == '+' || text[pos] == '-'))
                    {
                        pos++;
                    }

                    if (pos >= text.Length || text[pos] < '0' || text[pos] > '9')
                    {
                        throw new FormatException($"Expected digit in exponent at position {pos}.");
                    }

                    while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9')
                    {
                        pos++;
                    }
                }

                var token = text.Substring(start, pos - start);
                if (!hasFractionOrExponent &&
                    long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal))
                {
                    return JsonValue.FromInteger(intVal);
                }

                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var dblVal) &&
                    !double.IsNaN(dblVal) && !double.IsInfinity(dblVal))
                {
                    return JsonValue.FromDouble(dblVal);
                }

                throw new FormatException($"Invalid JSON number '{token}' at position {start}.");
            }

            private void ConsumeLiteral(string expected)
            {
                if (pos + expected.Length > text.Length ||
                    string.Compare(text, pos, expected, 0, expected.Length, StringComparison.Ordinal) != 0)
                {
                    throw new FormatException($"Expected '{expected}' at position {pos}.");
                }

                pos += expected.Length;
            }

            private void SkipWhitespace()
            {
                while (pos < text.Length)
                {
                    var ch = text[pos];
                    if (ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n')
                    {
                        pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }
    }
}
