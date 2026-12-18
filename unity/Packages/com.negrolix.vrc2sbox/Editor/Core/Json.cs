using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VRC2Sbox.Exporter
{
    /// <summary>Ordered JSON object (insertion order is preserved when writing).</summary>
    internal sealed class JObj
    {
        public readonly List<KeyValuePair<string, object>> Items = new List<KeyValuePair<string, object>>();

        public JObj Add(string key, object value)
        {
            Items.Add(new KeyValuePair<string, object>(key, value));
            return this;
        }

        public JObj Set(string key, object value)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i].Key == key)
                {
                    Items[i] = new KeyValuePair<string, object>(key, value);
                    return this;
                }
            }
            return Add(key, value);
        }

        public bool Has(string key)
        {
            for (int i = 0; i < Items.Count; i++)
                if (Items[i].Key == key) return true;
            return false;
        }

        public int Count { get { return Items.Count; } }
    }

    /// <summary>JSON array.</summary>
    internal sealed class JArr : List<object>
    {
        public JArr() { }
        public JArr(IEnumerable<object> items) : base(items) { }
    }

    /// <summary>Minimal dependency-free JSON serializer (invariant culture).</summary>
    internal static class JsonWriter
    {
        public static string Write(object value, bool pretty = true)
        {
            var sb = new StringBuilder(4096);
            WriteValue(sb, value, pretty, 0);
            if (pretty) sb.Append('\n');
            return sb.ToString();
        }

        static bool IsPrimitive(object v)
        {
            return v == null || v is string || v is bool || v is char || IsNumber(v) || v is Enum;
        }

        static bool IsNumber(object v)
        {
            return v is int || v is uint || v is long || v is ulong || v is short || v is ushort || v is byte ||
                   v is sbyte || v is float || v is double || v is decimal;
        }

        /// <summary>A "simple" value can be written on a single line.</summary>
        static bool IsInline(object v, int depth)
        {
            if (IsPrimitive(v)) return true;
            if (depth > 2) return false;
            if (v is JObj o)
            {
                if (o.Count > 5) return false;
                foreach (var kv in o.Items)
                    if (!IsInline(kv.Value, depth + 1)) return false;
                return true;
            }
            if (v is IEnumerable e)
            {
                int n = 0;
                foreach (var item in e)
                {
                    if (!IsPrimitive(item)) return false;
                    if (++n > 16) return false;
                }
                return true;
            }
            return false;
        }

        static void Indent(StringBuilder sb, int level)
        {
            for (int i = 0; i < level; i++) sb.Append("  ");
        }

        static void WriteValue(StringBuilder sb, object v, bool pretty, int level)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is string s) { WriteString(sb, s); return; }
            if (v is bool b) { sb.Append(b ? "true" : "false"); return; }
            if (v is char c) { WriteString(sb, c.ToString()); return; }
            if (v is Enum en) { WriteString(sb, en.ToString()); return; }
            if (v is float f) { sb.Append(Num(f)); return; }
            if (v is double d) { sb.Append(Num(d)); return; }
            if (v is decimal m) { sb.Append(m.ToString(CultureInfo.InvariantCulture)); return; }
            if (IsNumber(v)) { sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); return; }

            if (v is JObj o)
            {
                bool inline = !pretty || IsInline(o, 0);
                sb.Append('{');
                bool first = true;
                foreach (var kv in o.Items)
                {
                    if (!first) sb.Append(inline && pretty ? ", " : ",");
                    first = false;
                    if (!inline) { sb.Append('\n'); Indent(sb, level + 1); }
                    WriteString(sb, kv.Key);
                    sb.Append(pretty ? ": " : ":");
                    WriteValue(sb, kv.Value, pretty, level + 1);
                }
                if (!inline && o.Count > 0) { sb.Append('\n'); Indent(sb, level); }
                sb.Append('}');
                return;
            }

            if (v is IEnumerable e)
            {
                bool inline = !pretty || IsInline(v, 0);
                sb.Append('[');
                bool first = true;
                int count = 0;
                foreach (var item in e)
                {
                    if (!first) sb.Append(inline && pretty ? ", " : ",");
                    first = false;
                    if (!inline) { sb.Append('\n'); Indent(sb, level + 1); }
                    WriteValue(sb, item, pretty, level + 1);
                    count++;
                }
                if (!inline && count > 0) { sb.Append('\n'); Indent(sb, level); }
                sb.Append(']');
                return;
            }

            // Unknown type: written as a string so the JSON is never invalid.
            WriteString(sb, v.ToString());
        }

        public static string Num(float f)
        {
            if (float.IsNaN(f)) return "0";
            if (float.IsPositiveInfinity(f)) f = float.MaxValue;
            if (float.IsNegativeInfinity(f)) f = float.MinValue;
            return f.ToString("R", CultureInfo.InvariantCulture);
        }

        public static string Num(double d)
        {
            if (double.IsNaN(d)) return "0";
            if (double.IsPositiveInfinity(d)) d = double.MaxValue;
            if (double.IsNegativeInfinity(d)) d = double.MinValue;
            return d.ToString("R", CultureInfo.InvariantCulture);
        }

        public static void WriteString(StringBuilder sb, string s)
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
                        if (c < 0x20 || c == '\u2028' || c == '\u2029')
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
