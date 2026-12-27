using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CardPayoffPlanner
{
    /// <summary>
    /// A small JSON reader, so the program needs no extra libraries. Objects become dictionaries,
    /// lists become arrays and numbers become doubles. Anything malformed throws FormatException.
    /// </summary>
    public sealed class Json
    {
        private const int DeepestLevel = 50;
        private readonly string text;
        private int at;

        private Json(string text) => this.text = text;

        public static object? Parse(string text)
        {
            var reader = new Json(text);
            object? value = reader.ReadValue(0);
            reader.SkipSpace();
            if (reader.at < text.Length) throw reader.Problem();
            return value;
        }

        /// <summary>Reads text that has to be an object, such as { "cards": [] }.</summary>
        public static Dictionary<string, object?> ParseObject(string text) => Object(Parse(text));

        public static Dictionary<string, object?> Object(object? value) =>
            value as Dictionary<string, object?> ?? throw new FormatException("expected an object");

        public static object?[] List(object? value) =>
            value as object?[] ?? throw new FormatException("expected a list");

        /// <summary>The named value, or FormatException if it's missing.</summary>
        public static object? Get(Dictionary<string, object?> from, string key) =>
            from.TryGetValue(key, out object? value) ? value : throw new FormatException("missing " + key);

        public static string Quote(string value)
        {
            var quoted = new StringBuilder("\"");
            foreach (char c in value)
            {
                if (c == '"' || c == '\\') quoted.Append('\\').Append(c);
                else if (c < ' ') quoted.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else quoted.Append(c);
            }
            return quoted.Append('"').ToString();
        }

        private FormatException Problem() => new FormatException("bad JSON near character " + at);

        private void SkipSpace()
        {
            while (at < text.Length && " \t\r\n\uFEFF".IndexOf(text[at]) >= 0) at++;
        }

        /// <summary>Skips spaces, then steps over this character if it's next.</summary>
        private bool Take(char wanted)
        {
            SkipSpace();
            if (at >= text.Length || text[at] != wanted) return false;
            at++;
            return true;
        }

        private object? ReadValue(int level)
        {
            if (level > DeepestLevel) throw Problem();
            if (Take('{')) return ReadObject(level);
            if (Take('[')) return ReadList(level);
            if (Take('"')) return ReadText();
            if (TakeWord("true")) return true;
            if (TakeWord("false")) return false;
            if (TakeWord("null")) return null;
            return ReadNumber();
        }

        private bool TakeWord(string word)
        {
            if (string.CompareOrdinal(text, at, word, 0, word.Length) != 0) return false;
            at += word.Length;
            return true;
        }

        private Dictionary<string, object?> ReadObject(int level)
        {
            var result = new Dictionary<string, object?>();
            if (Take('}')) return result;
            do
            {
                if (!Take('"')) throw Problem();
                string key = ReadText();
                if (!Take(':')) throw Problem();
                result[key] = ReadValue(level + 1);
            }
            while (Take(','));
            if (!Take('}')) throw Problem();
            return result;
        }

        private object?[] ReadList(int level)
        {
            var result = new List<object?>();
            if (Take(']')) return result.ToArray();
            do result.Add(ReadValue(level + 1));
            while (Take(','));
            if (!Take(']')) throw Problem();
            return result.ToArray();
        }

        private string ReadText()
        {
            var result = new StringBuilder();
            while (at < text.Length)
            {
                char c = text[at++];
                if (c == '"') return result.ToString();
                if (c < ' ') throw Problem();
                if (c != '\\')
                {
                    result.Append(c);
                    continue;
                }
                if (at >= text.Length) break;
                c = text[at++];
                int plain = "\"\\/bfnrt".IndexOf(c);
                if (plain >= 0)
                {
                    result.Append("\"\\/\b\f\n\r\t"[plain]);
                }
                else if (c == 'u' && at + 4 <= text.Length &&
                         ushort.TryParse(text.Substring(at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort code))
                {
                    result.Append((char)code);
                    at += 4;
                }
                else
                {
                    throw Problem();
                }
            }
            throw Problem();
        }

        private double ReadNumber()
        {
            int start = at;
            while (at < text.Length && "+-.eE0123456789".IndexOf(text[at]) >= 0) at++;
            const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
            try
            {
                double number = double.Parse(text.Substring(start, at - start), style, CultureInfo.InvariantCulture);
                if (double.IsInfinity(number) || double.IsNaN(number)) throw Problem();
                return number;
            }
            catch (OverflowException)
            {
                throw Problem();
            }
        }
    }
}
