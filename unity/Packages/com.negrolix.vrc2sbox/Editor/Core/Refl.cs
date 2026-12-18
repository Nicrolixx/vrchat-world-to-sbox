using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// Defensive reflection access to VRChat / UdonSharp APIs whose exact shape varies between SDK versions.
    /// No method throws: on failure, a default value is returned.
    /// </summary>
    internal static class Refl
    {
        const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Stat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Dictionary<string, Type> typeCache = new Dictionary<string, Type>();

        /// <summary>Finds a type by full name across all loaded assemblies.</summary>
        public static Type FindType(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return null;
            Type t;
            if (typeCache.TryGetValue(fullName, out t)) return t;
            t = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    t = asm.GetType(fullName, false);
                }
                catch (Exception)
                {
                    t = null;
                }
                if (t != null) break;
            }
            typeCache[fullName] = t;
            return t;
        }

        /// <summary>True if t is (or derives from) the type named fullName (compared by name, no reference needed).</summary>
        public static bool IsOrSubclassOf(Type t, string fullName)
        {
            while (t != null)
            {
                if (t.FullName == fullName) return true;
                t = t.BaseType;
            }
            return false;
        }

        static MemberInfo FindMember(Type t, string name, bool ignoreCase)
        {
            var cmp = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            for (var cur = t; cur != null; cur = cur.BaseType)
            {
                foreach (var f in cur.GetFields(Inst | BindingFlags.DeclaredOnly))
                    if (string.Equals(f.Name, name, cmp)) return f;
                foreach (var p in cur.GetProperties(Inst | BindingFlags.DeclaredOnly))
                    if (string.Equals(p.Name, name, cmp) && p.GetIndexParameters().Length == 0 && p.CanRead) return p;
            }
            // Interface properties (explicit implementations)
            foreach (var itf in t.GetInterfaces())
                foreach (var p in itf.GetProperties())
                    if (string.Equals(p.Name, name, cmp) && p.GetIndexParameters().Length == 0 && p.CanRead) return p;
            return null;
        }

        /// <summary>Reads the first existing member (field or property) among names. found=false if none.</summary>
        public static bool TryGet(object o, out object value, params string[] names)
        {
            value = null;
            if (o == null) return false;
            var t = o.GetType();
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var n in names)
                {
                    var m = FindMember(t, n, pass == 1);
                    if (m == null) continue;
                    try
                    {
                        if (m is FieldInfo f) value = f.GetValue(o);
                        else value = ((PropertyInfo)m).GetValue(o, null);
                        return true;
                    }
                    catch (Exception)
                    {
                        // try the next one
                    }
                }
            }
            return false;
        }

        public static object Get(object o, params string[] names)
        {
            object v;
            return TryGet(o, out v, names) ? v : null;
        }

        public static T GetAs<T>(object o, T def, params string[] names)
        {
            object v;
            if (!TryGet(o, out v, names) || v == null) return def;
            if (v is T tv) return tv;
            try
            {
                if (typeof(T).IsEnum) return (T)Enum.ToObject(typeof(T), v);
                return (T)Convert.ChangeType(v, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                return def;
            }
        }

        static IEnumerable<MethodInfo> CandidateMethods(Type t, string name, BindingFlags flags)
        {
            for (var cur = t; cur != null; cur = cur.BaseType)
                foreach (var m in cur.GetMethods(flags | BindingFlags.DeclaredOnly))
                    if (m.Name == name && !m.IsGenericMethodDefinition) yield return m;
            if ((flags & BindingFlags.Instance) != 0)
                foreach (var itf in t.GetInterfaces())
                    foreach (var m in itf.GetMethods())
                        if (m.Name == name && !m.IsGenericMethodDefinition) yield return m;
        }

        static bool ArgsMatch(ParameterInfo[] ps, object[] args)
        {
            if (ps.Length < args.Length) return false;
            for (int i = 0; i < ps.Length; i++)
            {
                if (i >= args.Length)
                {
                    if (!ps[i].IsOptional) return false;
                    continue;
                }
                var pt = ps[i].ParameterType;
                if (pt.IsByRef) return false;
                if (args[i] == null)
                {
                    if (pt.IsValueType && Nullable.GetUnderlyingType(pt) == null) return false;
                }
                else if (!pt.IsInstanceOfType(args[i])) return false;
            }
            return true;
        }

        static object[] Fill(ParameterInfo[] ps, object[] args)
        {
            if (ps.Length == args.Length) return args;
            var full = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++)
                full[i] = i < args.Length ? args[i] : (ps[i].HasDefaultValue ? ps[i].DefaultValue : Type.Missing);
            return full;
        }

        /// <summary>Calls an instance method (class or interface). ok=false if not found or on error.</summary>
        public static bool TryInvoke(object o, string method, out object result, params object[] args)
        {
            result = null;
            if (o == null) return false;
            args = args ?? new object[0];
            foreach (var m in CandidateMethods(o.GetType(), method, Inst))
            {
                var ps = m.GetParameters();
                if (!ArgsMatch(ps, args)) continue;
                try
                {
                    result = m.Invoke(o, Fill(ps, args));
                    return true;
                }
                catch (Exception)
                {
                    return false;
                }
            }
            return false;
        }

        public static object Invoke(object o, string method, params object[] args)
        {
            object r;
            return TryInvoke(o, method, out r, args) ? r : null;
        }

        /// <summary>Calls a static method of a named type.</summary>
        public static bool TryInvokeStatic(string typeName, string method, out object result, params object[] args)
        {
            result = null;
            var t = FindType(typeName);
            if (t == null) return false;
            args = args ?? new object[0];
            foreach (var m in CandidateMethods(t, method, Stat))
            {
                var ps = m.GetParameters();
                if (!ArgsMatch(ps, args)) continue;
                try
                {
                    result = m.Invoke(null, Fill(ps, args));
                    return true;
                }
                catch (Exception)
                {
                    return false;
                }
            }
            return false;
        }

        /// <summary>Enumerates an IEnumerable (ImmutableArray, List, array...) as objects.</summary>
        public static List<object> ToList(object o)
        {
            var list = new List<object>();
            if (o == null || o is string) return list;
            if (o is IEnumerable e)
            {
                try
                {
                    foreach (var x in e) list.Add(x);
                }
                catch (Exception)
                {
                    // ignore
                }
            }
            return list;
        }

        public static List<string> ToStringList(object o)
        {
            return ToList(o).Where(x => x != null).Select(x => x.ToString()).ToList();
        }

        /// <summary>Attribute on a member, identified by the full name of its type.</summary>
        public static object GetAttribute(MemberInfo m, string attrFullName)
        {
            try
            {
                foreach (var a in m.GetCustomAttributes(true))
                    if (a != null && IsOrSubclassOf(a.GetType(), attrFullName)) return a;
            }
            catch (Exception)
            {
                // ignore
            }
            return null;
        }
    }
}
