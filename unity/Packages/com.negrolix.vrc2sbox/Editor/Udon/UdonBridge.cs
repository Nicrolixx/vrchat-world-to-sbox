using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>Contents of an IUdonProgram, read through reflection.</summary>
    internal sealed class UdonProgramData
    {
        public string Name;
        public byte[] ByteCode;
        public uint HeapCapacity;
        public readonly List<UdonHeapEntry> Heap = new List<UdonHeapEntry>();
        public readonly List<KeyValuePair<string, uint>> Symbols = new List<KeyValuePair<string, uint>>();
        public readonly List<string> Exported = new List<string>();
        public readonly List<KeyValuePair<string, uint>> EntryPoints = new List<KeyValuePair<string, uint>>();
        public readonly List<KeyValuePair<string, string>> Synced = new List<KeyValuePair<string, string>>();
    }

    internal struct UdonHeapEntry
    {
        public uint Address;
        public Type Type;
        public object Value;
    }

    /// <summary>
    /// Single access point to the VRChat / Udon / UdonSharp SDK.
    /// Typed code lives under #if VRC2SBOX_UDON (set by versionDefines on com.vrchat.worlds); anything whose
    /// signature varies between SDK versions goes through reflection (Refl) with a fallback.
    /// </summary>
    internal static class UdonBridge
    {
#if VRC2SBOX_UDON
        public static readonly bool SdkPresent = true;
#else
        public static readonly bool SdkPresent = false;
#endif

#if VRC2SBOX_UDONSHARP
        public static readonly bool UdonSharpDefine = true;
#else
        public static readonly bool UdonSharpDefine = false;
#endif

        static Type usbType;
        static bool usbSearched;

        /// <summary>UdonSharp.UdonSharpBehaviour type (null if UdonSharp is missing).</summary>
        public static Type UdonSharpBehaviourType
        {
            get
            {
                if (!usbSearched)
                {
                    usbType = Refl.FindType("UdonSharp.UdonSharpBehaviour");
                    usbSearched = true;
                }
                return usbType;
            }
        }

        public static bool UdonSharpAvailable { get { return UdonSharpBehaviourType != null; } }

        public static bool IsUdonSharpBehaviourType(Type t)
        {
            var usb = UdonSharpBehaviourType;
            return usb != null && t != null && t != usb && usb.IsAssignableFrom(t);
        }

        // ------------------------------------------------------------------ UdonBehaviour

        public static bool IsUdonBehaviour(Component c)
        {
#if VRC2SBOX_UDON
            return c is VRC.Udon.UdonBehaviour;
#else
            return c != null && Refl.IsOrSubclassOf(c.GetType(), "VRC.Udon.UdonBehaviour");
#endif
        }

        /// <summary>The component is an UdonSharp proxy (hidden MonoBehaviour backed by an UdonBehaviour).</summary>
        public static bool IsUdonSharpProxy(Component c)
        {
            return c != null && IsUdonSharpBehaviourType(c.GetType());
        }

        public static UnityEngine.Object GetProgramSource(Component ub)
        {
            if (ub == null) return null;
#if VRC2SBOX_UDON
            var b = ub as VRC.Udon.UdonBehaviour;
            if (b == null) return null;
            UnityEngine.Object src = b.programSource;
            return src;
#else
            return Refl.Get(ub, "programSource") as UnityEngine.Object;
#endif
        }

        public static string GetInteractText(Component ub)
        {
#if VRC2SBOX_UDON
            var b = ub as VRC.Udon.UdonBehaviour;
            if (b != null) return b.interactText ?? "Use";
#endif
            return Refl.GetAs<string>(ub, "Use", "interactText");
        }

        public static float GetProximity(Component ub)
        {
#if VRC2SBOX_UDON
            var b = ub as VRC.Udon.UdonBehaviour;
            if (b != null) return b.proximity;
#endif
            return Refl.GetAs<float>(ub, 2f, "proximity");
        }

        /// <summary>Sync mode: None | Continuous | Manual.</summary>
        public static string GetSyncMode(Component ub)
        {
            object v;
            if (Refl.TryGet(ub, out v, "SyncMethod", "syncMethod") && v != null)
            {
                string s = v.ToString();
                if (s == "None" || s == "Continuous" || s == "Manual") return s;
                if (s == "Unknown") return "Continuous"; // legacy behavior
            }
            object b;
            if (Refl.TryGet(ub, out b, "SyncIsManual") && b is bool bm && bm) return "Manual";
            if (Refl.TryGet(ub, out b, "SyncIsContinuous") && b is bool bc && bc) return "Continuous";
            return "None";
        }

        /// <summary>Public variables (UdonBehaviour.publicVariables): name -> value.</summary>
        public static List<KeyValuePair<string, object>> GetPublicVariables(Component ub, ExportReport report)
        {
            var list = new List<KeyValuePair<string, object>>();
            object table = Refl.Get(ub, "publicVariables");
            if (table == null) return list;
            var symbols = Refl.ToStringList(Refl.Get(table, "VariableSymbols"));
            if (symbols.Count == 0)
            {
                object r;
                if (Refl.TryInvoke(table, "GetVariableSymbols", out r)) symbols = Refl.ToStringList(r);
            }
            foreach (var s in symbols)
            {
                object value;
                if (TryGetVariableValue(table, s, out value))
                    list.Add(new KeyValuePair<string, object>(s, value));
                else
                    report.Obj(ub.gameObject, "Udon public variable '" + s + "' is unreadable.");
            }
            return list;
        }

        static bool TryGetVariableValue(object table, string symbol, out object value)
        {
            value = null;
            foreach (var m in AllMethods(table.GetType(), "TryGetVariableValue"))
            {
                if (m.IsGenericMethodDefinition) continue;
                var ps = m.GetParameters();
                if (ps.Length != 2 || ps[0].ParameterType != typeof(string) || ps[1].ParameterType != typeof(object).MakeByRefType()) continue;
                try
                {
                    var args = new object[] { symbol, null };
                    if ((bool)m.Invoke(table, args))
                    {
                        value = args[1];
                        return true;
                    }
                }
                catch (Exception)
                {
                    // try the next one
                }
            }
            // Fallback: TryGetVariable(string, out IUdonVariable) -> .Value
            foreach (var m in AllMethods(table.GetType(), "TryGetVariable"))
            {
                if (m.IsGenericMethodDefinition) continue;
                var ps = m.GetParameters();
                if (ps.Length != 2 || ps[0].ParameterType != typeof(string) || !ps[1].ParameterType.IsByRef) continue;
                try
                {
                    var args = new object[] { symbol, null };
                    if ((bool)m.Invoke(table, args))
                    {
                        value = Refl.Get(args[1], "Value");
                        return true;
                    }
                }
                catch (Exception)
                {
                    // ignore
                }
            }
            return false;
        }

        static IEnumerable<MethodInfo> AllMethods(Type t, string name)
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var m in t.GetMethods(f))
                if (m.Name == name) yield return m;
            foreach (var itf in t.GetInterfaces())
                foreach (var m in itf.GetMethods())
                    if (m.Name == name) yield return m;
        }

        static MethodInfo FindMethod(Type t, string name, params Type[] paramTypes)
        {
            foreach (var m in AllMethods(t, name))
            {
                if (m.IsGenericMethodDefinition) continue;
                var ps = m.GetParameters();
                if (ps.Length != paramTypes.Length) continue;
                bool ok = true;
                for (int i = 0; i < ps.Length; i++)
                    if (ps[i].ParameterType != paramTypes[i]) { ok = false; break; }
                if (ok) return m;
            }
            return null;
        }

        // ------------------------------------------------------------------ UdonSharp

        /// <summary>UdonSharp source script (UdonSharpProgramAsset.sourceCsScript) of an UdonBehaviour.</summary>
        public static MonoScript GetUdonSharpScript(Component ub)
        {
            var src = GetProgramSource(ub);
            if (src == null) return null;
            return Refl.Get(src, "sourceCsScript") as MonoScript;
        }

        /// <summary>UdonSharp class of an UdonBehaviour (null if the program is not UdonSharp).</summary>
        public static Type GetUdonSharpClass(Component ub)
        {
            var script = GetUdonSharpScript(ub);
            if (script == null) return null;
            Type t = null;
            try
            {
                t = script.GetClass();
            }
            catch (Exception)
            {
                t = null;
            }
            return IsUdonSharpBehaviourType(t) ? t : null;
        }

        /// <summary>Backing UdonBehaviour of an UdonSharp proxy.</summary>
        public static Component GetBacking(Component proxy)
        {
            if (proxy == null) return null;
            var f = Refl.Get(proxy, "_udonSharpBackingUdonBehaviour") as Component;
            if (f != null) return f;
            object r;
            if (Refl.TryInvokeStatic("UdonSharpEditor.UdonSharpEditorUtility", "GetBackingUdonBehaviour", out r, proxy))
            {
                var rc = r as Component;
                if (rc != null) return rc;
            }
            return null;
        }

        /// <summary>UdonSharp proxy of an UdonBehaviour (searched on the same GameObject, without creating a proxy).</summary>
        public static Component FindProxy(Component ub)
        {
            if (ub == null || !UdonSharpAvailable) return null;
            foreach (var c in ub.GetComponents<Component>())
            {
                if (!IsUdonSharpProxy(c)) continue;
                if (GetBacking(c) == ub) return c;
            }
            return null;
        }

        // ------------------------------------------------------------------ Program

        /// <summary>Retrieves the IUdonProgram of an UdonBehaviour (programSource.SerializedProgramAsset.RetrieveProgram()).</summary>
        public static object RetrieveProgram(Component ub, out string name, out UnityEngine.Object keyObject, out string error)
        {
            name = null;
            error = null;
            keyObject = null;
            var src = GetProgramSource(ub);
            object serialized = null;
            if (src != null)
            {
                serialized = Refl.Get(src, "SerializedProgramAsset");
                name = src.name;
                keyObject = src;
            }
            if (serialized == null)
            {
                serialized = Refl.Get(ub, "serializedProgramAsset");
                var so = serialized as UnityEngine.Object;
                if (so != null)
                {
                    if (name == null) name = so.name;
                    if (keyObject == null) keyObject = so;
                }
            }
            if (serialized == null)
            {
                error = src == null ? "no programSource" : "program not compiled (SerializedProgramAsset missing)";
                return null;
            }
            object program;
            if (!Refl.TryInvoke(serialized, "RetrieveProgram", out program) || program == null)
            {
                error = "RetrieveProgram() failed (program not compiled?)";
                return null;
            }
            if (string.IsNullOrEmpty(name)) name = "program";
            return program;
        }

        /// <summary>Reads bytecode, heap, symbols, entry points and sync metadata of an IUdonProgram.</summary>
        public static UdonProgramData ReadProgram(object program, string name, ExportReport report)
        {
            var d = new UdonProgramData { Name = name };
            d.ByteCode = Refl.Get(program, "ByteCode") as byte[] ?? new byte[0];

            // Heap
            object heap = Refl.Get(program, "Heap");
            if (heap != null)
            {
                var mCap = FindMethod(heap.GetType(), "GetHeapCapacity");
                var mType = FindMethod(heap.GetType(), "GetHeapVariableType", typeof(uint));
                var mVal = FindMethod(heap.GetType(), "GetHeapVariable", typeof(uint));
                try
                {
                    if (mCap != null) d.HeapCapacity = Convert.ToUInt32(mCap.Invoke(heap, null), CultureInfo.InvariantCulture);
                }
                catch (Exception)
                {
                    d.HeapCapacity = 0;
                }
                if (mVal == null) report.Warn("Program '" + name + "': IUdonHeap.GetHeapVariable not found (incompatible SDK?).");
                for (uint a = 0; a < d.HeapCapacity && mVal != null; a++)
                {
                    Type type = null;
                    object value = null;
                    bool hasValue = false;
                    try
                    {
                        if (mType != null) type = mType.Invoke(heap, new object[] { a }) as Type;
                    }
                    catch (Exception)
                    {
                        type = null;
                    }
                    try
                    {
                        value = mVal.Invoke(heap, new object[] { a });
                        hasValue = true;
                    }
                    catch (Exception)
                    {
                        hasValue = false;
                    }
                    if (type == null && value != null) type = value.GetType();
                    if (type == null && !hasValue) continue;
                    if (type == null && value == null) continue;
                    d.Heap.Add(new UdonHeapEntry { Address = a, Type = type, Value = value });
                }
            }
            else report.Warn("Program '" + name + "': heap missing.");

            // Symbols
            object st = Refl.Get(program, "SymbolTable");
            if (st != null)
            {
                foreach (var s in Refl.ToStringList(Refl.Invoke(st, "GetSymbols")))
                {
                    object addr;
                    if (Refl.TryInvoke(st, "GetAddressFromSymbol", out addr, s) && addr != null)
                        d.Symbols.Add(new KeyValuePair<string, uint>(s, Convert.ToUInt32(addr, CultureInfo.InvariantCulture)));
                }
                d.Exported.AddRange(Refl.ToStringList(Refl.Invoke(st, "GetExportedSymbols")));
            }

            // Entry points
            object ep = Refl.Get(program, "EntryPoints");
            if (ep != null)
            {
                var names = Refl.ToStringList(Refl.Invoke(ep, "GetExportedSymbols"));
                if (names.Count == 0) names = Refl.ToStringList(Refl.Invoke(ep, "GetSymbols"));
                foreach (var s in names)
                {
                    object addr;
                    if (Refl.TryInvoke(ep, "GetAddressFromSymbol", out addr, s) && addr != null)
                        d.EntryPoints.Add(new KeyValuePair<string, uint>(s, Convert.ToUInt32(addr, CultureInfo.InvariantCulture)));
                }
            }

            // Synced variables
            object smt = Refl.Get(program, "SyncMetadataTable");
            if (smt != null)
            {
                foreach (var md in Refl.ToList(Refl.Invoke(smt, "GetAllSyncMetadata")))
                {
                    string n = Refl.Get(md, "Name") as string;
                    if (string.IsNullOrEmpty(n)) continue;
                    string interp = "None";
                    var props = Refl.ToList(Refl.Get(md, "Properties"));
                    if (props.Count > 0)
                    {
                        object algo = Refl.Get(props[0], "InterpolationAlgorithm");
                        if (algo != null)
                        {
                            string a = algo.ToString();
                            if (a == "Linear" || a == "Smooth") interp = a;
                        }
                    }
                    d.Synced.Add(new KeyValuePair<string, string>(n, interp));
                }
            }
            return d;
        }

        /// <summary>
        /// "self" reference in the heap (VRC.Udon.Common.UdonGameObjectComponentHeapReference):
        /// kind = GameObject | Transform | UdonBehaviour.
        /// </summary>
        public static bool TryGetSelfReference(object v, out string kind)
        {
            kind = null;
            if (v == null) return false;
            var t = v.GetType();
            if (t.FullName != "VRC.Udon.Common.UdonGameObjectComponentHeapReference" && t.Name != "UdonGameObjectComponentHeapReference")
                return false;
            var type = Refl.Get(v, "type", "Type") as Type;
            if (type == typeof(GameObject)) kind = "GameObject";
            else if (type == typeof(Transform)) kind = "Transform";
            else kind = "UdonBehaviour";
            return true;
        }
    }
}
