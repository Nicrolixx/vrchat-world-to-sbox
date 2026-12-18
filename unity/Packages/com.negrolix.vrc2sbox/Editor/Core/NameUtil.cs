using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    internal static class NameUtil
    {
        static readonly HashSet<string> CSharpKeywords = new HashSet<string>
        {
            "abstract","as","base","bool","break","byte","case","catch","char","checked","class","const","continue",
            "decimal","default","delegate","do","double","else","enum","event","explicit","extern","false","finally",
            "fixed","float","for","foreach","goto","if","implicit","in","int","interface","internal","is","lock","long",
            "namespace","new","null","object","operator","out","override","params","private","protected","public",
            "readonly","ref","return","sbyte","sealed","short","sizeof","stackalloc","static","string","struct","switch",
            "this","throw","true","try","typeof","uint","ulong","unchecked","unsafe","ushort","using","virtual","void",
            "volatile","while"
        };

        public static bool IsKeyword(string s)
        {
            return CSharpKeywords.Contains(s);
        }

        /// <summary>Safe file name: [a-z0-9_] (lowercase by default).</summary>
        public static string Sanitize(string s, bool lower = true)
        {
            if (string.IsNullOrEmpty(s)) return "unnamed";
            var sb = new StringBuilder(s.Length);
            bool lastUnderscore = false;
            foreach (char ch in s)
            {
                char c = lower ? char.ToLowerInvariant(ch) : ch;
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || (!lower && c >= 'A' && c <= 'Z');
                if (ok)
                {
                    sb.Append(c);
                    lastUnderscore = false;
                }
                else if (!lastUnderscore)
                {
                    sb.Append('_');
                    lastUnderscore = true;
                }
            }
            string r = sb.ToString().Trim('_');
            if (r.Length == 0) r = "unnamed";
            if (r.Length > 64) r = r.Substring(0, 64).TrimEnd('_');
            return r;
        }

        /// <summary>
        /// World name: [a-z0-9_], and a valid C# identifier (it is used as a namespace segment in
        /// VrcConverted.&lt;world&gt;): prefixed with "w_" if it starts with a digit or is a keyword.
        /// </summary>
        public static string WorldName(string s)
        {
            string r = Sanitize(s, true);
            if (r == "unnamed" && string.IsNullOrEmpty(s)) r = "world";
            if (char.IsDigit(r[0]) || IsKeyword(r)) r = "w_" + r;
            return r;
        }

        /// <summary>32-bit FNV-1a hash, 8 hex characters.</summary>
        public static string Hash8(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char c in s ?? "")
                {
                    h ^= c;
                    h *= 16777619;
                }
                return h.ToString("x8");
            }
        }

        public static string Hash8(byte[] data)
        {
            unchecked
            {
                uint h = 2166136261;
                if (data != null)
                    foreach (byte b in data)
                    {
                        h ^= b;
                        h *= 16777619;
                    }
                return h.ToString("x8");
            }
        }

        /// <summary>Returns baseName, or baseName_2, _3... if already taken (case-insensitive comparison).</summary>
        public static string Unique(HashSet<string> used, string baseName)
        {
            string n = baseName;
            int i = 2;
            while (used.Contains(n.ToLowerInvariant()))
                n = baseName + "_" + (i++).ToString(CultureInfo.InvariantCulture);
            used.Add(n.ToLowerInvariant());
            return n;
        }

        /// <summary>Stable key for a Unity object: GUID+localId for an asset, instanceID otherwise.</summary>
        public static string ObjectKey(UnityEngine.Object o)
        {
            if (o == null) return "null";
            string guid;
            long localId;
            if (EditorUtility.IsPersistent(o) && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out guid, out localId))
                return guid + ":" + localId.ToString(CultureInfo.InvariantCulture);
            return "inst:" + o.GetInstanceID().ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Hierarchy path of a GameObject (for the report).</summary>
        public static string PathOf(GameObject go)
        {
            if (go == null) return "<null>";
            var parts = new List<string>();
            Transform t = go.transform;
            while (t != null)
            {
                parts.Add(t.name);
                t = t.parent;
            }
            parts.Reverse();
            string p = string.Join("/", parts);
            if (EditorUtility.IsPersistent(go)) p = "[prefab] " + p;
            return p;
        }

        /// <summary>Compact number format (OBJ).</summary>
        public static string F(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) v = 0f;
            return v.ToString("0.######", CultureInfo.InvariantCulture);
        }

        /// <summary>Fixed number format (vmat).</summary>
        public static string F6(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) v = 0f;
            return v.ToString("0.000000", CultureInfo.InvariantCulture);
        }

        public static string F3(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) v = 0f;
            return v.ToString("0.000", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Physical path of an asset ("Assets/..." or "Packages/..."), including packages from the cache.
        /// Returns null if not found.
        /// </summary>
        public static string PhysicalPath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return null;
            try
            {
                if (assetPath.StartsWith("Packages/", StringComparison.Ordinal))
                {
                    var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(assetPath);
                    if (info != null && !string.IsNullOrEmpty(info.resolvedPath))
                    {
                        string prefix = "Packages/" + info.name;
                        string rest = assetPath.Length > prefix.Length ? assetPath.Substring(prefix.Length).TrimStart('/') : "";
                        string p = Path.Combine(info.resolvedPath, rest);
                        if (File.Exists(p)) return p;
                    }
                }
                string full = Path.GetFullPath(assetPath);
                return File.Exists(full) ? full : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string Lcfirst(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            return char.ToLowerInvariant(s[0]) + s.Substring(1);
        }
    }
}
