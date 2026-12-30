using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CertUi.Core
{
    /// <summary>Минимальный JSON-парсер/сериализатор без внешних зависимостей.</summary>
    internal static class Json
    {
        private const int MaxDepth = 64;

        public static object Parse(string text)
        {
            if (text == null)
            {
                throw new FormatException("Пустой JSON.");
            }
            var parser = new Parser(text);
            object value = parser.ParseValue(0);
            parser.SkipWhitespace();
            if (!parser.AtEnd)
            {
                throw new FormatException("Лишние данные после JSON.");
            }
            return value;
        }

        public static string Serialize(object value)
        {
            var builder = new StringBuilder();
            WriteValue(builder, value);
            return builder.ToString();
        }

        private static void WriteValue(StringBuilder builder, object value)
        {
            if (value == null)
            {
                builder.Append("null");
                return;
            }
            if (value is string text)
            {
                WriteString(builder, text);
                return;
            }
            if (value is bool flag)
            {
                builder.Append(flag ? "true" : "false");
                return;
            }
            if (value is int || value is long)
            {
                builder.Append(Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
                return;
            }
            if (value is double number)
            {
                if (double.IsNaN(number) || double.IsInfinity(number))
                {
                    builder.Append("null");
                }
                else
                {
                    builder.Append(number.ToString("R", CultureInfo.InvariantCulture));
                }
                return;
            }
            if (value is IDictionary<string, object> dictionary)
            {
                builder.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> pair in dictionary)
                {
                    if (!first)
                    {
                        builder.Append(',');
                    }
                    first = false;
                    WriteString(builder, pair.Key);
                    builder.Append(':');
                    WriteValue(builder, pair.Value);
                }
                builder.Append('}');
                return;
            }
            if (value is IEnumerable sequence)
            {
                builder.Append('[');
                bool first = true;
                foreach (object item in sequence)
                {
                    if (!first)
                    {
                        builder.Append(',');
                    }
                    first = false;
                    WriteValue(builder, item);
                }
                builder.Append(']');
                return;
            }
            throw new NotSupportedException("Неподдерживаемый тип JSON: " + value.GetType().Name);
        }

        private static void WriteString(StringBuilder builder, string text)
        {
            builder.Append('"');
            foreach (char ch in text)
            {
                switch (ch)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (ch < 0x20)
                        {
                            builder.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(ch);
                        }
                        break;
                }
            }
            builder.Append('"');
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _pos;

            public Parser(string text)
            {
                _text = text;
                _pos = 0;
            }

            public bool AtEnd
            {
                get { return _pos >= _text.Length; }
            }

            public void SkipWhitespace()
            {
                while (_pos < _text.Length && char.IsWhiteSpace(_text[_pos]))
                {
                    _pos++;
                }
            }

            public object ParseValue(int depth)
            {
                if (depth > MaxDepth)
                {
                    throw new FormatException("Слишком глубокая вложенность JSON.");
                }
                SkipWhitespace();
                if (AtEnd)
                {
                    throw new FormatException("Неожиданный конец JSON.");
                }
                char ch = _text[_pos];
                switch (ch)
                {
                    case '{': return ParseObject(depth);
                    case '[': return ParseArray(depth);
                    case '"': return ParseString();
                    case 't': ExpectLiteral("true"); return true;
                    case 'f': ExpectLiteral("false"); return false;
                    case 'n': ExpectLiteral("null"); return null;
                    default:
                        if (ch == '-' || (ch >= '0' && ch <= '9'))
                        {
                            return ParseNumber();
                        }
                        throw new FormatException("Неожиданный символ JSON: " + ch);
                }
            }

            private void ExpectLiteral(string literal)
            {
                if (_pos + literal.Length > _text.Length
                    || string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0)
                {
                    throw new FormatException("Некорректный литерал JSON.");
                }
                _pos += literal.Length;
            }

            private Dictionary<string, object> ParseObject(int depth)
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                _pos++; // {
                SkipWhitespace();
                if (!AtEnd && _text[_pos] == '}')
                {
                    _pos++;
                    return result;
                }
                while (true)
                {
                    SkipWhitespace();
                    if (AtEnd || _text[_pos] != '"')
                    {
                        throw new FormatException("Ожидался ключ объекта JSON.");
                    }
                    string key = ParseString();
                    SkipWhitespace();
                    if (AtEnd || _text[_pos] != ':')
                    {
                        throw new FormatException("Ожидалось ':' в JSON.");
                    }
                    _pos++;
                    result[key] = ParseValue(depth + 1);
                    SkipWhitespace();
                    if (AtEnd)
                    {
                        throw new FormatException("Неожиданный конец объекта JSON.");
                    }
                    if (_text[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }
                    if (_text[_pos] == '}')
                    {
                        _pos++;
                        return result;
                    }
                    throw new FormatException("Ожидалось ',' или '}' в JSON.");
                }
            }

            private List<object> ParseArray(int depth)
            {
                var result = new List<object>();
                _pos++; // [
                SkipWhitespace();
                if (!AtEnd && _text[_pos] == ']')
                {
                    _pos++;
                    return result;
                }
                while (true)
                {
                    result.Add(ParseValue(depth + 1));
                    SkipWhitespace();
                    if (AtEnd)
                    {
                        throw new FormatException("Неожиданный конец массива JSON.");
                    }
                    if (_text[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }
                    if (_text[_pos] == ']')
                    {
                        _pos++;
                        return result;
                    }
                    throw new FormatException("Ожидалось ',' или ']' в JSON.");
                }
            }

            private string ParseString()
            {
                _pos++; // "
                var builder = new StringBuilder();
                while (_pos < _text.Length)
                {
                    char ch = _text[_pos++];
                    if (ch == '"')
                    {
                        return builder.ToString();
                    }
                    if (ch == '\\')
                    {
                        if (AtEnd)
                        {
                            throw new FormatException("Обрыв escape-последовательности JSON.");
                        }
                        char esc = _text[_pos++];
                        switch (esc)
                        {
                            case '"': builder.Append('"'); break;
                            case '\\': builder.Append('\\'); break;
                            case '/': builder.Append('/'); break;
                            case 'b': builder.Append('\b'); break;
                            case 'f': builder.Append('\f'); break;
                            case 'n': builder.Append('\n'); break;
                            case 'r': builder.Append('\r'); break;
                            case 't': builder.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 > _text.Length)
                                {
                                    throw new FormatException("Некорректный \\u-escape JSON.");
                                }
                                string hex = _text.Substring(_pos, 4);
                                int code;
                                if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                {
                                    throw new FormatException("Некорректный \\u-escape JSON.");
                                }
                                builder.Append((char)code);
                                _pos += 4;
                                break;
                            default:
                                throw new FormatException("Неизвестная escape-последовательность JSON.");
                        }
                    }
                    else if (ch < 0x20)
                    {
                        throw new FormatException("Управляющий символ в строке JSON.");
                    }
                    else
                    {
                        builder.Append(ch);
                    }
                }
                throw new FormatException("Незакрытая строка JSON.");
            }

            private object ParseNumber()
            {
                int start = _pos;
                if (_text[_pos] == '-')
                {
                    _pos++;
                }
                while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                {
                    _pos++;
                }
                bool isFloat = false;
                if (_pos < _text.Length && _text[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }
                if (_pos < _text.Length && (_text[_pos] == 'e' || _text[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _text.Length && (_text[_pos] == '+' || _text[_pos] == '-'))
                    {
                        _pos++;
                    }
                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }
                string token = _text.Substring(start, _pos - start);
                if (token.Length == 0 || token == "-")
                {
                    throw new FormatException("Некорректное число JSON.");
                }
                if (isFloat)
                {
                    double d;
                    if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    {
                        throw new FormatException("Некорректное число JSON.");
                    }
                    return d;
                }
                long l;
                if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out l))
                {
                    return l;
                }
                double fallback;
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out fallback))
                {
                    throw new FormatException("Некорректное число JSON.");
                }
                return fallback;
            }
        }
    }
}
