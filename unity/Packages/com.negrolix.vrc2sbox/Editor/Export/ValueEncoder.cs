using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// Value encoding (SPEC §4): {"t": TAG, ...}. Shared by publicVars, UdonSharp fields and the Udon heap.
    /// Vectors/Quaternions stay in Unity space. Object references use the ids assigned by SceneExporter.
    /// </summary>
    internal sealed class ValueEncoder
    {
        readonly ExportContext ctx;

        public ValueEncoder(ExportContext ctx)
        {
            this.ctx = ctx;
        }

        /// <summary>
        /// Encodes a value. declaredType (optional) is used to type empty / null arrays.
        /// owner is only used for the report; where describes the origin (e.g. "Door.isOpen").
        /// </summary>
        public JObj Encode(object value, Type declaredType, GameObject owner, string where)
        {
            try
            {
                return EncodeInternal(value, declaredType, owner, where, 0);
            }
            catch (Exception e)
            {
                Note(owner, where + ": encoding error (" + e.Message + ")");
                return Unsupported(value != null ? value.GetType() : declaredType);
            }
        }

        void Note(GameObject owner, string msg)
        {
            if (owner != null) ctx.Report.Obj(owner, msg);
            else ctx.Report.Warn(msg);
        }

        static JObj Tag(string t)
        {
            return new JObj().Add("t", t);
        }

        static JObj Null()
        {
            return Tag("null");
        }

        JObj Unsupported(Type t)
        {
            return Tag("unsupported").Add("type", t != null ? DotNetName(t) : "unknown");
        }

        JObj EncodeInternal(object value, Type declared, GameObject owner, string where, int depth)
        {
            if (value == null) return Null();

            // Destroyed Unity objects / missing references ("fake null")
            var uo = value as UnityEngine.Object;
            if (!ReferenceEquals(uo, null) && uo == null) return Null();

            // "self" reference from the Udon heap
            string selfKind;
            if (UdonBridge.TryGetSelfReference(value, out selfKind))
                return Tag("self").Add("kind", selfKind);

            var t = value.GetType();

            // Primitives
            if (value is bool b) return Tag("bool").Add("v", b);
            if (value is int i32) return Tag("int").Add("v", i32);
            if (value is uint u32) return Tag("uint").Add("v", u32);
            if (value is long i64) return Tag("long").Add("v", i64);
            if (value is ulong u64) return Tag("ulong").Add("v", u64);
            if (value is short i16) return Tag("short").Add("v", i16);
            if (value is ushort u16) return Tag("ushort").Add("v", u16);
            if (value is byte u8) return Tag("byte").Add("v", u8);
            if (value is sbyte i8) return Tag("sbyte").Add("v", i8);
            if (value is float f) return Tag("float").Add("v", f);
            if (value is double d) return Tag("double").Add("v", d);
            if (value is char c) return Tag("char").Add("v", c.ToString());
            if (value is string s) return Tag("string").Add("v", s);

            // Unity structs (Unity space, no conversion)
            if (value is Vector2 v2) return Tag("Vector2").Add("v", new[] { v2.x, v2.y });
            if (value is Vector3 v3) return Tag("Vector3").Add("v", new[] { v3.x, v3.y, v3.z });
            if (value is Vector4 v4) return Tag("Vector4").Add("v", new[] { v4.x, v4.y, v4.z, v4.w });
            if (value is Quaternion q) return Tag("Quaternion").Add("v", new[] { q.x, q.y, q.z, q.w });
            if (value is Color col) return Tag("Color").Add("v", new[] { col.r, col.g, col.b, col.a });
            if (value is Color32 c32) return Tag("Color32").Add("v", new[] { (int)c32.r, (int)c32.g, (int)c32.b, (int)c32.a });
            if (value is LayerMask lm) return Tag("LayerMask").Add("v", lm.value);

            if (t.IsEnum)
            {
                long iv;
                try
                {
                    iv = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                }
                catch (Exception)
                {
                    iv = 0;
                }
                return Tag("enum").Add("type", DotNetName(t)).Add("v", iv);
            }

            if (value is Type typeValue) return Tag("Type").Add("v", DotNetName(typeValue));

            if (t.FullName == "VRC.SDKBase.VRCUrl")
            {
                string url = Refl.Invoke(value, "Get") as string;
                if (url == null) url = Refl.Get(value, "url", "_url") as string;
                return Tag("VRCUrl").Add("v", url ?? "");
            }

            // Unity references
            if (uo != null) return EncodeUnityObject(uo, owner, where);

            // Arrays
            if (t.IsArray)
            {
                if (t.GetArrayRank() != 1)
                {
                    Note(owner, where + ": multidimensional arrays are not supported");
                    return Unsupported(t);
                }
                if (depth > 8) return Unsupported(t);
                var elemType = t.GetElementType();
                var arr = (Array)value;
                var items = new JArr();
                for (int k = 0; k < arr.Length; k++)
                    items.Add(EncodeInternal(arr.GetValue(k), elemType, owner, where + "[" + k + "]", depth + 1));
                return Tag("array").Add("elem", DotNetName(elemType)).Add("v", items);
            }

            Note(owner, where + ": unsupported value type (" + t.FullName + ")");
            return Unsupported(t);
        }

        JObj EncodeUnityObject(UnityEngine.Object uo, GameObject owner, string where)
        {
            if (uo is GameObject go)
            {
                int id;
                if (ctx.Scene.TryGetObjectId(go, out id)) return Tag("GameObject").Add("id", id);
                Note(owner, where + ": GameObject '" + go.name + "' not exported (excluded inactive / EditorOnly) -> null");
                return Null();
            }

            if (uo is Transform tr)
            {
                int id;
                if (ctx.Scene.TryGetObjectId(tr.gameObject, out id)) return Tag("Transform").Add("id", id);
                Note(owner, where + ": Transform '" + tr.name + "' not exported -> null");
                return Null();
            }

            if (uo is Component comp)
            {
                int id, index;
                string ctype;
                if (ctx.Scene.TryGetComponentRef(comp, out id, out index, out ctype))
                    return Tag("Component").Add("id", id).Add("index", index).Add("ctype", ctype);
                Note(owner, where + ": reference to component " + comp.GetType().Name + " on '" + comp.name + "' cannot be exported -> null");
                return Null();
            }

            // Assets
            if (uo is AudioClip clip)
            {
                string p = ctx.Audio.Export(clip);
                return p != null ? Asset("AudioClip", p) : Null();
            }
            if (uo is Material mat) return Asset("Material", ctx.Materials.Export(mat));
            if (uo is Texture tex)
            {
                string p = ctx.Textures.Export(tex, false);
                return p != null ? Asset("Texture", p) : Null();
            }
            if (uo is Sprite sprite)
            {
                Note(owner, where + ": Sprite '" + sprite.name + "' exported as its full texture");
                string p = sprite.texture != null ? ctx.Textures.Export(sprite.texture, false) : null;
                return p != null ? Asset("Texture", p) : Null();
            }
            if (uo is Mesh mesh)
            {
                string p = ctx.Meshes.ExportStandalone(mesh);
                return p != null ? Asset("Mesh", p) : Null();
            }

            Note(owner, where + ": asset of type " + uo.GetType().Name + " ('" + uo.name + "') is not supported");
            return Unsupported(uo.GetType());
        }

        static JObj Asset(string kind, string path)
        {
            return Tag("asset").Add("kind", kind).Add("path", path);
        }

        // ------------------------------------------------------------------ Type names

        /// <summary>
        /// Full .NET name (System.Single, UnityEngine.Vector3[], Ns.Outer+Inner). Types declared in
        /// transpiled UdonSharp scripts are prefixed with the VrcConverted.&lt;world&gt; namespace.
        /// </summary>
        public string DotNetName(Type t)
        {
            if (t == null) return "System.Object";
            if (t.IsArray)
            {
                int rank = t.GetArrayRank();
                return DotNetName(t.GetElementType()) + (rank == 1 ? "[]" : "[" + new string(',', rank - 1) + "]");
            }
            if (t.IsGenericParameter) return t.Name;

            string name;
            if (t.IsGenericType)
            {
                var def = t.GetGenericTypeDefinition();
                var args = t.GetGenericArguments().Select(DotNetName);
                name = (def.FullName ?? def.Name) + "[" + string.Join(",", args) + "]";
            }
            else
            {
                name = t.FullName ?? t.Name;
            }

            if (ctx.Transpiler != null && ctx.Transpiler.IsConvertedType(t))
                name = ctx.CodeNamespace + "." + name;
            return name;
        }
    }
}
