using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Qashqai {
    internal sealed class JObj : List<KeyValuePair<string, object>> {
        public JObj Add(string key, object value) { Add(new KeyValuePair<string, object>(key, value)); return this; }
        public object this[string key] {
            get { foreach (var kv in this) if (kv.Key == key) return kv.Value; return null; }
        }
        public string Str(string key) { object v = this[key]; return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture); }
    }

    internal static class Json {
        public static string Write(object value) { var b = new StringBuilder(); Write(b, value); return b.ToString(); }
        static void Write(StringBuilder b, object v) {
            if (v == null) { b.Append("null"); return; }
            if (v is string) { Quote(b, (string)v); return; }
            if (v is bool) { b.Append((bool)v ? "true" : "false"); return; }
            if (v is int || v is long || v is short || v is byte || v is uint || v is ulong) { b.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); return; }
            if (v is double || v is float || v is decimal) {
                double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                if (d == Math.Floor(d) && Math.Abs(d) < 1e15) b.Append(((long)d).ToString(CultureInfo.InvariantCulture));
                else b.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            var obj = v as JObj;
            if (obj != null) {
                b.Append('{');
                for (int i = 0; i < obj.Count; i++) {
                    if (i > 0) b.Append(", ");
                    Quote(b, obj[i].Key); b.Append(": "); Write(b, obj[i].Value);
                }
                b.Append('}');
                return;
            }
            var list = v as IEnumerable;
            if (list != null) {
                b.Append('[');
                bool first = true;
                foreach (object item in list) { if (!first) b.Append(", "); first = false; Write(b, item); }
                b.Append(']');
                return;
            }
            Quote(b, v.ToString());
        }
        static void Quote(StringBuilder b, string s) {
            b.Append('"');
            foreach (char c in s) {
                switch (c) {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': b.Append("\\r"); break;
                    case '\t': b.Append("\\t"); break;
                    default:
                        if (c < 0x20 || c > 0x7E) b.Append("\\u").Append(((int)c).ToString("x4"));
                        else b.Append(c);
                        break;
                }
            }
            b.Append('"');
        }

        public static object Parse(string text) {
            int i = 0;
            if (text.Length > 0 && text[0] == '﻿') i = 1;
            object v = Value(text, ref i);
            Space(text, ref i);
            if (i != text.Length) throw new FormatException("Лишние символы после JSON на позиции " + i);
            return v;
        }
        static void Space(string s, ref int i) { while (i < s.Length && Char.IsWhiteSpace(s[i])) i++; }
        static object Value(string s, ref int i) {
            Space(s, ref i);
            if (i >= s.Length) throw new FormatException("JSON обрывается");
            char c = s[i];
            if (c == '{') {
                var o = new JObj(); i++;
                Space(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return o; }
                while (true) {
                    Space(s, ref i);
                    if (i >= s.Length || s[i] != '"') throw new FormatException("Ожидался ключ на позиции " + i);
                    string key = Str(s, ref i);
                    Space(s, ref i);
                    if (i >= s.Length || s[i] != ':') throw new FormatException("Ожидалось «:» на позиции " + i);
                    i++;
                    o.Add(key, Value(s, ref i));
                    Space(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; return o; }
                    throw new FormatException("Ожидалось «,» или «}» на позиции " + i);
                }
            }
            if (c == '[') {
                var a = new List<object>(); i++;
                Space(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (true) {
                    a.Add(Value(s, ref i));
                    Space(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; return a; }
                    throw new FormatException("Ожидалось «,» или «]» на позиции " + i);
                }
            }
            if (c == '"') return Str(s, ref i);
            if (String.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (String.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (String.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (start == i) throw new FormatException("Непонятный символ «" + c + "» на позиции " + i);
            string num = s.Substring(start, i - start);
            long l;
            if (Int64.TryParse(num, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out l)) return l;
            return Double.Parse(num, CultureInfo.InvariantCulture);
        }
        static string Str(string s, ref int i) {
            var b = new StringBuilder();
            i++;
            while (i < s.Length) {
                char c = s[i++];
                if (c == '"') return b.ToString();
                if (c != '\\') { b.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e) {
                    case 'n': b.Append('\n'); break;
                    case 'r': b.Append('\r'); break;
                    case 't': b.Append('\t'); break;
                    case 'b': b.Append('\b'); break;
                    case 'f': b.Append('\f'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("Обрыв \\u");
                        b.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                    default: b.Append(e); break;
                }
            }
            throw new FormatException("Незакрытая строка");
        }
    }
}
