using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ScheduleI.Core
{
    /// <summary>
    /// Lightweight, zero-dependency JSON parser for Unity (handles Dictionaries/nested objects that JsonUtility cannot).
    /// </summary>
    public static class SimpleJson
    {
        public static object Deserialize(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            using (var parser = new Parser(json))
            {
                return parser.ParseValue();
            }
        }

        public static Dictionary<string, object> DeserializeObject(string json)
        {
            return Deserialize(json) as Dictionary<string, object>;
        }

        public static string GetString(Dictionary<string, object> dict, string key, string fallback = "")
        {
            if (dict == null || !dict.TryGetValue(key, out var val) || val == null) return fallback;
            return val.ToString();
        }

        public static int GetInt(Dictionary<string, object> dict, string key, int fallback = 0)
        {
            if (dict == null || !dict.TryGetValue(key, out var val) || val == null) return fallback;
            if (val is long l) return (int)l;
            if (val is double d) return (int)d;
            if (int.TryParse(val.ToString(), out var parsed)) return parsed;
            return fallback;
        }

        public static float GetFloat(Dictionary<string, object> dict, string key, float fallback = 0f)
        {
            if (dict == null || !dict.TryGetValue(key, out var val) || val == null) return fallback;
            if (val is double d) return (float)d;
            if (val is long l) return l;
            if (float.TryParse(val.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)) return parsed;
            return fallback;
        }

        public static bool GetBool(Dictionary<string, object> dict, string key, bool fallback = false)
        {
            if (dict == null || !dict.TryGetValue(key, out var val) || val == null) return fallback;
            if (val is bool b) return b;
            if (bool.TryParse(val.ToString(), out var parsed)) return parsed;
            return fallback;
        }

        private sealed class Parser : IDisposable
        {
            private const string WordBreak = "{}[],:\"";
            private StringReader _json;

            public Parser(string jsonString)
            {
                _json = new StringReader(jsonString);
            }

            public void Dispose()
            {
                _json?.Dispose();
                _json = null;
            }

            private enum Token
            {
                None, CurlyOpen, CurlyClose, SquaredOpen, SquaredClose,
                Colon, Comma, String, Number, True, False, Null
            }

            private char PeekChar => Convert.ToChar(_json.Peek());
            private char NextChar => Convert.ToChar(_json.Read());

            private string NextWord
            {
                get
                {
                    var sb = new StringBuilder();
                    while (_json.Peek() != -1 && WordBreak.IndexOf(PeekChar) == -1 && !char.IsWhiteSpace(PeekChar))
                    {
                        sb.Append(NextChar);
                    }
                    return sb.ToString();
                }
            }

            private void EatWhitespace()
            {
                while (_json.Peek() != -1 && char.IsWhiteSpace(PeekChar))
                {
                    _json.Read();
                }
            }

            private Token NextToken
            {
                get
                {
                    EatWhitespace();
                    if (_json.Peek() == -1) return Token.None;

                    switch (PeekChar)
                    {
                        case '{': return Token.CurlyOpen;
                        case '}': _json.Read(); return Token.CurlyClose;
                        case '[': return Token.SquaredOpen;
                        case ']': _json.Read(); return Token.SquaredClose;
                        case ',': _json.Read(); return Token.Comma;
                        case '"': return Token.String;
                        case ':': return Token.Colon;
                        case '0': case '1': case '2': case '3': case '4':
                        case '5': case '6': case '7': case '8': case '9':
                        case '-': return Token.Number;
                    }

                    switch (NextWord)
                    {
                        case "false": return Token.False;
                        case "true": return Token.True;
                        case "null": return Token.Null;
                    }
                    return Token.None;
                }
            }

            public object ParseValue()
            {
                return ParseByToken(NextToken);
            }

            private object ParseByToken(Token token)
            {
                switch (token)
                {
                    case Token.String: return ParseString();
                    case Token.Number: return ParseNumber();
                    case Token.CurlyOpen: return ParseObject();
                    case Token.SquaredOpen: return ParseArray();
                    case Token.True: return true;
                    case Token.False: return false;
                    case Token.Null: return null;
                    default: return null;
                }
            }

            private Dictionary<string, object> ParseObject()
            {
                var table = new Dictionary<string, object>();
                _json.Read(); // {

                while (true)
                {
                    switch (NextToken)
                    {
                        case Token.None: return null;
                        case Token.Comma: continue;
                        case Token.CurlyClose: return table;
                        default:
                            var name = ParseString();
                            if (name == null) return null;
                            if (NextToken != Token.Colon) return null;
                            _json.Read(); // :
                            table[name] = ParseValue();
                            break;
                    }
                }
            }

            private List<object> ParseArray()
            {
                var array = new List<object>();
                _json.Read(); // [

                var parsing = true;
                while (parsing)
                {
                    var token = NextToken;
                    switch (token)
                    {
                        case Token.None: return null;
                        case Token.Comma: continue;
                        case Token.SquaredClose: parsing = false; break;
                        default:
                            array.Add(ParseByToken(token));
                            break;
                    }
                }
                return array;
            }

            private string ParseString()
            {
                var sb = new StringBuilder();
                _json.Read(); // "

                var parsing = true;
                while (parsing)
                {
                    if (_json.Peek() == -1) break;
                    var c = NextChar;
                    switch (c)
                    {
                        case '"': parsing = false; break;
                        case '\\':
                            if (_json.Peek() == -1) { parsing = false; break; }
                            c = NextChar;
                            switch (c)
                            {
                                case '"': case '\\': case '/': sb.Append(c); break;
                                case 'b': sb.Append('\b'); break;
                                case 'f': sb.Append('\f'); break;
                                case 'n': sb.Append('\n'); break;
                                case 'r': sb.Append('\r'); break;
                                case 't': sb.Append('\t'); break;
                                case 'u':
                                    var hex = new char[4];
                                    for (int i = 0; i < 4; i++) hex[i] = NextChar;
                                    sb.Append((char)Convert.ToInt32(new string(hex), 16));
                                    break;
                            }
                            break;
                        default:
                            sb.Append(c);
                            break;
                    }
                }
                return sb.ToString();
            }

            private object ParseNumber()
            {
                var number = NextWord;
                if (number.IndexOf('.') == -1 && number.IndexOf('e') == -1 && number.IndexOf('E') == -1)
                {
                    if (long.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedInt))
                        return parsedInt;
                }
                if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedDouble))
                    return parsedDouble;
                return 0.0;
            }
        }
    }
}
