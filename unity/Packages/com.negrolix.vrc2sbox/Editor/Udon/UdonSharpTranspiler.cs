using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// UdonSharp -> s&amp;box transpilation (SPEC §7, agent 1).
    /// 1. Textual rewrite of each script: the whole file is wrapped in namespace VrcConverted.&lt;world&gt; { … }
    ///    (so the leading usings end up INSIDE the namespace, which shadows the s&amp;box global usings),
    ///    file-scoped namespace -> block, "partial" added to UdonSharpBehaviour classes, external qualified names
    ///    prefixed with global:: (avoids collisions with the relocated user namespaces), #define moved to the top,
    ///    [assembly:] attributes removed.
    /// 2. Generates a partial &lt;Class&gt;.vrc2sbox.g.cs by reflecting over the compiled type on the Unity side
    ///    (__HasEvent/__RunEvent, __SetField/__GetField, __HasSynced/__GetSynced/__SetSynced).
    /// Scripts are selected by closure: requested classes + the UdonSharp scripts / enums they reference.
    /// </summary>
    internal sealed class UdonSharpTranspiler
    {
        // ------------------------------------------------------------------ Model

        struct Decl
        {
            public string Namespace;
            public string Name;
            public string Kind;
            public bool TopLevel;
        }

        sealed class ScriptInfo
        {
            public MonoScript Script;
            public string AssetPath;
            public string Text;
            public List<Tok> Toks;
            public readonly HashSet<string> Idents = new HashSet<string>(StringComparer.Ordinal);
            public readonly List<Decl> Decls = new List<Decl>();
            public readonly HashSet<string> Namespaces = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> Usings = new HashSet<string>(StringComparer.Ordinal);
            public bool IsUdonSharp;
            public bool Selected;
        }

        sealed class Edit
        {
            public int Start;
            public int Length;
            public string Text;
        }

        static readonly string[] ExternalRoots = { "System", "UnityEngine", "UnityEditor", "VRC", "UdonSharp", "UdonSharpEditor", "TMPro", "Sandbox", "VRC2Sbox" };

        static readonly HashSet<string> ShimNamespaces = new HashSet<string>(StringComparer.Ordinal)
        {
            "System", "System.Collections", "System.Collections.Generic", "System.Linq", "System.Text", "System.Globalization",
            "UnityEngine", "VRC.SDKBase", "VRC.Udon", "VRC.Udon.Common", "VRC.Udon.Common.Interfaces", "VRC.Udon.Common.Enums",
            "VRC.SDK3.Components", "UdonSharp", "VRC2Sbox",
            // Provided natively by s&box extensions (SPEC §9): never transpiled from the package sources.
            "AudioLink", "VRCAudioLink", "VRCLightVolumes"
        };

        /// <summary>Namespaces whose scripts are implemented by s&amp;box extensions (SPEC §9) instead of being transpiled.</summary>
        static readonly string[] ExtensionNamespaces = { "AudioLink", "VRCAudioLink", "VRCLightVolumes" };

        static bool IsExtensionNamespace(string ns)
        {
            if (string.IsNullOrEmpty(ns)) return false;
            foreach (var e in ExtensionNamespaces)
                if (ns == e || ns.StartsWith(e + ".", StringComparison.Ordinal)) return true;
            return false;
        }

        static readonly HashSet<string> ShimUnityTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "Object", "GameObject", "Component", "Behaviour", "MonoBehaviour", "Transform", "Vector2", "Vector3", "Vector4",
            "Quaternion", "Color", "Color32", "Mathf", "Random", "Time", "Debug", "LayerMask", "Ray", "RaycastHit", "Physics",
            "Collider", "BoxCollider", "SphereCollider", "CapsuleCollider", "MeshCollider", "Collision", "Rigidbody", "Renderer",
            "MeshRenderer", "Material", "Texture", "Texture2D", "Mesh", "AudioClip", "AudioSource", "Light", "Animator", "Camera",
            "Bounds", "KeyCode", "Input", "Application", "Screen", "ForceMode", "Space", "SendMessageOptions", "HideInInspector",
            "SerializeField", "HeaderAttribute", "TooltipAttribute", "RangeAttribute", "SpaceAttribute", "TextAreaAttribute",
            "RequireComponent", "AddComponentMenu", "DefaultExecutionOrder", "HideInInspectorAttribute"
        };

        /// <summary>Unity messages and VRChat events (named by Udon as "_" + lcfirst).</summary>
        static readonly HashSet<string> KnownEvents = new HashSet<string>(StringComparer.Ordinal)
        {
            "Start", "Update", "LateUpdate", "FixedUpdate", "PostLateUpdate", "OnEnable", "OnDisable", "OnDestroy",
            "OnTriggerEnter", "OnTriggerExit", "OnTriggerStay", "OnCollisionEnter", "OnCollisionExit", "OnCollisionStay",
            "OnAnimatorMove", "OnAnimatorIK", "OnBecameVisible", "OnBecameInvisible", "OnParticleCollision",
            "OnRenderObject", "OnWillRenderObject",
            "Interact", "OnPickup", "OnDrop", "OnPickupUseDown", "OnPickupUseUp",
            "OnPlayerJoined", "OnPlayerLeft", "OnPlayerTriggerEnter", "OnPlayerTriggerExit", "OnPlayerTriggerStay",
            "OnPlayerCollisionEnter", "OnPlayerCollisionExit", "OnPlayerCollisionStay", "OnPlayerParticleCollision",
            "OnDeserialization", "OnPreSerialization", "OnPostSerialization", "OnOwnershipTransferred", "OnOwnershipRequest",
            "OnPlayerRespawn", "OnStationEntered", "OnStationExited",
            "OnVideoStart", "OnVideoEnd", "OnVideoError", "OnVideoLoop", "OnVideoPause", "OnVideoPlay", "OnVideoReady",
            "OnStringLoadSuccess", "OnStringLoadError", "OnImageLoadSuccess", "OnImageLoadError",
            "InputJump", "InputUse", "InputGrab", "InputDrop", "InputMoveHorizontal", "InputMoveVertical",
            "InputLookHorizontal", "InputLookVertical", "OnAvatarChanged", "OnAvatarEyeHeightChanged", "OnPlayerDataUpdated"
        };

        /// <summary>Single-parameter events (§6), used to pick the right overload.</summary>
        static readonly HashSet<string> OneParamEvents = new HashSet<string>(StringComparer.Ordinal)
        {
            "_onPlayerJoined", "_onPlayerLeft", "_onPlayerTriggerEnter", "_onPlayerTriggerExit", "_onPlayerTriggerStay",
            "_onPlayerCollisionEnter", "_onPlayerCollisionExit", "_onPlayerCollisionStay", "_onTriggerEnter", "_onTriggerExit",
            "_onTriggerStay", "_onCollisionEnter", "_onCollisionExit", "_onCollisionStay", "_onPostSerialization",
            "_onOwnershipTransferred", "_onPlayerRespawn", "_onStationEntered", "_onStationExited"
        };

        readonly ExportContext ctx;
        bool indexed;
        readonly List<ScriptInfo> scripts = new List<ScriptInfo>();
        readonly Dictionary<Type, ScriptInfo> byType = new Dictionary<Type, ScriptInfo>();
        readonly Dictionary<string, List<ScriptInfo>> byDeclName = new Dictionary<string, List<ScriptInfo>>(StringComparer.Ordinal);
        readonly Dictionary<string, Type> usbTypesByKey = new Dictionary<string, Type>(StringComparer.Ordinal);
        readonly List<ScriptInfo> selected = new List<ScriptInfo>();
        readonly HashSet<string> convertedTopLevel = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<Type, string> convertedNames = new Dictionary<Type, string>();

        public UdonSharpTranspiler(ExportContext ctx)
        {
            this.ctx = ctx;
        }

        static string Key(string ns, string name)
        {
            return (ns ?? "") + "|" + name;
        }

        // ------------------------------------------------------------------ Script index

        void EnsureIndex()
        {
            if (indexed) return;
            indexed = true;
            var usb = UdonBridge.UdonSharpBehaviourType;
            if (usb == null) return;

            foreach (var t in TypeCache.GetTypesDerivedFrom(usb))
                if (!t.IsNested) usbTypesByKey[Key(t.Namespace, t.Name)] = t;

            MonoScript[] all;
            try
            {
                all = MonoImporter.GetAllRuntimeMonoScripts();
            }
            catch (Exception)
            {
                all = new MonoScript[0];
            }

            foreach (var ms in all)
            {
                if (ms == null) continue;
                string path = AssetDatabase.GetAssetPath(ms);
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;
                Type cls = null;
                try
                {
                    cls = ms.GetClass();
                }
                catch (Exception)
                {
                    cls = null;
                }
                bool isUsb = UdonBridge.IsUdonSharpBehaviourType(cls);
                string text = null;
                if (isUsb)
                {
                    text = SafeText(ms);
                }
                else if (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal))
                {
                    // Support script candidate: enums (UdonSharp supports user enums), and — also inside VPM packages such as
                    // ProTV (SPEC §9.11) — the other parts of partial UdonSharp classes and static helper classes.
                    text = SafeText(ms);
                    if (text == null) continue;
                    if (text.IndexOf("enum", StringComparison.Ordinal) < 0 && text.IndexOf("partial", StringComparison.Ordinal) < 0
                        && text.IndexOf("static", StringComparison.Ordinal) < 0) continue;
                }
                else continue;
                if (text == null) continue;

                var info = new ScriptInfo { Script = ms, AssetPath = path, Text = text, IsUdonSharp = isUsb };
                Parse(info);
                if (!isUsb && !IsSupportScript(info, path.StartsWith("Packages/", StringComparison.Ordinal))) continue;
                scripts.Add(info);
                if (isUsb) byType[cls] = info;
                foreach (var d in info.Decls)
                {
                    if (!d.TopLevel) continue;
                    List<ScriptInfo> list;
                    if (!byDeclName.TryGetValue(d.Name, out list))
                    {
                        list = new List<ScriptInfo>();
                        byDeclName[d.Name] = list;
                    }
                    if (!list.Contains(info)) list.Add(info);
                }
            }
        }

        static string SafeText(MonoScript ms)
        {
            try
            {
                string t = ms.text;
                return t != null ? t.TrimStart('\uFEFF') : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Non-UdonSharp script that may be transpiled when a selected script references it: every top-level declaration
        /// is an enum, a static class, or another part of a partial UdonSharp class (UdonSharp 1.x supports partial classes).
        /// Scripts from Packages/ must not declare anything in a shim namespace (the shim already provides those).
        /// </summary>
        bool IsSupportScript(ScriptInfo s, bool fromPackage)
        {
            var top = s.Decls.Where(d => d.TopLevel).ToList();
            if (top.Count == 0) return false;
            foreach (var d in top)
            {
                if (fromPackage)
                {
                    string ns = d.Namespace ?? "";
                    int dot = ns.IndexOf('.');
                    string root = dot < 0 ? ns : ns.Substring(0, dot);
                    if (ns.Length == 0 || Array.IndexOf(ExternalRoots, root) >= 0 || IsShimNamespace(ns) || IsExtensionNamespace(ns)) return false;
                }
                if (d.Kind == "enum") continue;
                if (d.Kind != "class") return false;
                var mods = ClassModifiers(s.Toks, d.Name);
                if (mods.Contains("partial") && usbTypesByKey.ContainsKey(Key(d.Namespace, d.Name))) continue;
                if (mods.Contains("static")) continue;
                return false;
            }
            return true;
        }

        /// <summary>Modifiers written before the first "class name" declaration (public, static, partial…).</summary>
        static HashSet<string> ClassModifiers(List<Tok> toks, string name)
        {
            var mods = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 1; i + 1 < toks.Count; i++)
            {
                if (!toks[i].Is("class") || toks[i + 1].Text.TrimStart('@') != name || toks[i - 1].Is(".")) continue;
                for (int k = i - 1; k >= 0 && toks[k].Kind == TokKind.Ident; k--) mods.Add(toks[k].Text);
                break;
            }
            return mods;
        }

        /// <summary>Lightweight analysis: identifiers, type declarations (with namespace), namespaces, usings.</summary>
        static void Parse(ScriptInfo s)
        {
            s.Toks = CSharpLexer.Lex(s.Text);
            var toks = s.Toks;
            // frame stack: null = any brace, "ns:<name>" = namespace, "type" = type body
            var frames = new List<string>();
            string fileNs = null;
            string pendingFrame = null;

            for (int i = 0; i < toks.Count; i++)
            {
                var t = toks[i];
                if (t.Kind == TokKind.Ident) s.Idents.Add(t.Text.TrimStart('@'));
                if (t.Kind == TokKind.Punct)
                {
                    if (t.Text == "{")
                    {
                        frames.Add(pendingFrame);
                        pendingFrame = null;
                    }
                    else if (t.Text == "}")
                    {
                        if (frames.Count > 0) frames.RemoveAt(frames.Count - 1);
                    }
                    continue;
                }
                if (t.Kind != TokKind.Ident) continue;

                if (t.Text == "namespace")
                {
                    int j;
                    string name = ReadDotted(toks, i + 1, out j);
                    if (name == null) continue;
                    string full = CombineNs(CurrentNs(frames, fileNs), name);
                    s.Namespaces.Add(full);
                    if (j < toks.Count && toks[j].Is(";")) fileNs = full;
                    else pendingFrame = "ns:" + full;
                    i = j - 1;
                    continue;
                }

                if (t.Text == "using" && AtDirectiveLevel(frames))
                {
                    int j = i + 1;
                    if (j < toks.Count && toks[j].Is("(")) continue;
                    bool isStatic = j < toks.Count && toks[j].Is("static");
                    bool alias = j + 1 < toks.Count && toks[j].Kind == TokKind.Ident && toks[j + 1].Is("=");
                    if (!isStatic && !alias)
                    {
                        int k;
                        string name = ReadDotted(toks, j, out k);
                        if (name != null) s.Usings.Add(name);
                    }
                    continue;
                }

                if ((t.Text == "class" || t.Text == "struct" || t.Text == "enum" || t.Text == "interface") && i + 1 < toks.Count)
                {
                    var n = toks[i + 1];
                    if (n.Kind != TokKind.Ident || n.Text == "where") continue;
                    if (i > 0 && toks[i - 1].Is(".")) continue;
                    bool topLevel = !frames.Any(f => f == "type");
                    s.Decls.Add(new Decl { Namespace = CurrentNs(frames, fileNs), Name = n.Text.TrimStart('@'), Kind = t.Text, TopLevel = topLevel });
                    pendingFrame = "type";
                }
            }
        }

        static bool AtDirectiveLevel(List<string> frames)
        {
            foreach (var f in frames)
                if (f == null || !f.StartsWith("ns:", StringComparison.Ordinal)) return false;
            return true;
        }

        static string CurrentNs(List<string> frames, string fileNs)
        {
            for (int k = frames.Count - 1; k >= 0; k--)
                if (frames[k] != null && frames[k].StartsWith("ns:", StringComparison.Ordinal)) return frames[k].Substring(3);
            return fileNs ?? "";
        }

        static string CombineNs(string outer, string inner)
        {
            return string.IsNullOrEmpty(outer) ? inner : outer + "." + inner;
        }

        /// <summary>Reads Ident(.Ident)* starting at i. end = index of the first token after the name.</summary>
        static string ReadDotted(List<Tok> toks, int i, out int end)
        {
            end = i;
            if (i >= toks.Count || toks[i].Kind != TokKind.Ident) return null;
            var sb = new StringBuilder(toks[i].Text.TrimStart('@'));
            int j = i + 1;
            while (j + 1 < toks.Count && toks[j].Is(".") && toks[j + 1].Kind == TokKind.Ident)
            {
                sb.Append('.').Append(toks[j + 1].Text.TrimStart('@'));
                j += 2;
            }
            end = j;
            return sb.ToString();
        }

        // ------------------------------------------------------------------ Selection

        /// <summary>
        /// Requests transpilation of an UdonSharp class. Returns the converted full name
        /// ("VrcConverted.&lt;world&gt;.&lt;Namespace?&gt;.&lt;Class&gt;") or null if not possible (VM fallback).
        /// </summary>
        public string Request(Type usbClass, GameObject requester)
        {
            if (usbClass == null || !UdonBridge.UdonSharpAvailable) return null;
            string conv;
            if (convertedNames.TryGetValue(usbClass, out conv)) return conv;
            EnsureIndex();

            conv = null;
            if (usbClass.IsNested || usbClass.IsGenericType)
            {
                ctx.Report.Warn("UdonSharp class '" + usbClass.FullName + "' is nested or generic: not transpiled.");
            }
            else
            {
                ScriptInfo s;
                if (!byType.TryGetValue(usbClass, out s))
                    s = scripts.FirstOrDefault(x => x.IsUdonSharp && x.Decls.Any(d => d.TopLevel && d.Name == usbClass.Name && d.Namespace == (usbClass.Namespace ?? "")));
                if (s == null)
                    ctx.Report.Warn("UdonSharp source of '" + usbClass.FullName + "' not found: running it on the VM.");
                else
                {
                    Select(s);
                    conv = ctx.CodeNamespace + "." + (string.IsNullOrEmpty(usbClass.Namespace) ? "" : usbClass.Namespace + ".") + usbClass.Name;
                }
            }
            convertedNames[usbClass] = conv;
            return conv;
        }

        void Select(ScriptInfo root)
        {
            var queue = new Queue<ScriptInfo>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                var s = queue.Dequeue();
                if (s.Selected) continue;
                s.Selected = true;
                selected.Add(s);
                foreach (var d in s.Decls)
                    if (d.TopLevel) convertedTopLevel.Add(Key(d.Namespace, d.Name));

                foreach (var ident in s.Idents)
                {
                    List<ScriptInfo> cands;
                    if (!byDeclName.TryGetValue(ident, out cands)) continue;
                    foreach (var c in cands)
                        if (!c.Selected && c != s && Plausible(s, c, ident)) queue.Enqueue(c);
                }
            }
        }

        /// <summary>Is the "name" declaration of script cand visible from script from?</summary>
        static bool Plausible(ScriptInfo from, ScriptInfo cand, string name)
        {
            foreach (var d in cand.Decls)
            {
                if (!d.TopLevel || d.Name != name) continue;
                string ns = d.Namespace;
                if (IsExtensionNamespace(ns)) continue; // provided by an s&box extension
                if (string.IsNullOrEmpty(ns)) return true;
                if (from.Usings.Contains(ns)) return true;
                foreach (var fns in from.Namespaces)
                    if (fns == ns || fns.StartsWith(ns + ".", StringComparison.Ordinal)) return true;
                if (from.Text.Contains(ns + "." + name)) return true;
            }
            return false;
        }

        /// <summary>The type (or its enclosing type) is declared in a transpiled script.</summary>
        public bool IsConvertedType(Type t)
        {
            if (t == null) return false;
            while (t.DeclaringType != null) t = t.DeclaringType;
            if (t.IsGenericType && !t.IsGenericTypeDefinition) t = t.GetGenericTypeDefinition();
            string name = t.Name;
            int tick = name.IndexOf('`');
            if (tick >= 0) name = name.Substring(0, tick);
            if (IsExtensionNamespace(t.Namespace)) return false;
            return convertedTopLevel.Contains(Key(t.Namespace, name));
        }

        // ------------------------------------------------------------------ Writing

        public void WriteAll()
        {
            if (selected.Count == 0) return;
            var userNamespaces = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in selected)
                foreach (var ns in s.Namespaces) userNamespaces.Add(ns);
            var usbNames = new HashSet<string>(usbTypesByKey.Values.Select(t => t.Name), StringComparer.Ordinal);
            var usedFiles = new HashSet<string>();

            for (int i = 0; i < selected.Count; i++)
            {
                var s = selected[i];
                ctx.Progress("Transpilation " + s.Script.name, (float)i / selected.Count);
                try
                {
                    string code = Rewrite(s.Text, s.Toks, s.AssetPath, ctx.CodeNamespace, userNamespaces, usbNames);
                    string file = NameUtil.Unique(usedFiles, NameUtil.Sanitize(s.Script.name, false)) + ".cs";
                    ctx.WriteText(Path.Combine(ctx.CodeDir, file), code);
                    ctx.Report.TranspiledScripts++;
                    foreach (var u in s.Usings)
                        if (!IsShimNamespace(u))
                            ctx.Report.WarnOnce("using:" + u + ":" + s.AssetPath, s.AssetPath + ": 'using " + u + "' is not provided by the s&box shim (compile errors likely).");
                }
                catch (Exception e)
                {
                    ctx.Report.Error("Transpiling " + s.AssetPath + ": " + e.Message);
                }

                if (!s.IsUdonSharp) continue;
                foreach (var d in s.Decls)
                {
                    if (!d.TopLevel || d.Kind != "class") continue;
                    Type t;
                    if (!usbTypesByKey.TryGetValue(Key(d.Namespace, d.Name), out t)) continue;
                    try
                    {
                        string gen = GeneratePartial(t, s.AssetPath);
                        string file = NameUtil.Unique(usedFiles, NameUtil.Sanitize(t.Name, false) + ".vrc2sbox.g") + ".cs";
                        ctx.WriteText(Path.Combine(ctx.CodeDir, file), gen);
                        ctx.Report.GeneratedPartials++;
                    }
                    catch (Exception e)
                    {
                        ctx.Report.Error("Generating partial for " + t.FullName + ": " + e.Message);
                    }
                }
            }
            ctx.Report.Info("UdonSharp code transpiled into " + ctx.CodeDir + " (namespace " + ctx.CodeNamespace + ").");
        }

        static bool IsShimNamespace(string ns)
        {
            return ShimNamespaces.Contains(ns) || ns.StartsWith("System.", StringComparison.Ordinal) && !ns.StartsWith("System.IO", StringComparison.Ordinal) && !ns.StartsWith("System.Reflection", StringComparison.Ordinal) && !ns.StartsWith("System.Threading", StringComparison.Ordinal);
        }

        // ------------------------------------------------------------------ Source rewriting

        /// <summary>
        /// Transpiles a standalone source (no project index): useful for tests or manual use.
        /// usbClassNames: simple names of the UdonSharpBehaviour classes (they get "partial").
        /// </summary>
        internal static string TranspileSource(string text, string sourcePath, string codeNamespace, IEnumerable<string> usbClassNames)
        {
            var info = new ScriptInfo { Text = (text ?? "").TrimStart('\uFEFF'), AssetPath = sourcePath };
            Parse(info);
            return Rewrite(info.Text, info.Toks, sourcePath, codeNamespace, new HashSet<string>(info.Namespaces, StringComparer.Ordinal),
                new HashSet<string>(usbClassNames ?? Enumerable.Empty<string>(), StringComparer.Ordinal));
        }

        static string Rewrite(string src, List<Tok> toks, string assetPath, string codeNamespace, HashSet<string> userNamespaces, HashSet<string> usbNames)
        {
            var edits = new List<Edit>();
            var defines = new List<string>();
            var frames = new List<bool>(); // true = namespace brace
            bool pendingNs = false;
            bool fileScoped = false;

            for (int i = 0; i < toks.Count; i++)
            {
                var t = toks[i];
                if (t.Kind == TokKind.Directive)
                {
                    string d = t.Text.TrimStart('#', ' ', '\t');
                    if (d.StartsWith("define", StringComparison.Ordinal) || d.StartsWith("undef", StringComparison.Ordinal))
                    {
                        defines.Add(t.Text.Trim());
                        edits.Add(new Edit { Start = t.Start, Length = t.Length, Text = "// (VRC2Sbox) directive moved to the top: " + d });
                    }
                    continue;
                }
                if (t.Kind == TokKind.Punct)
                {
                    if (t.Text == "{")
                    {
                        frames.Add(pendingNs);
                        pendingNs = false;
                    }
                    else if (t.Text == "}")
                    {
                        if (frames.Count > 0) frames.RemoveAt(frames.Count - 1);
                    }
                    else if (t.Text == "[" && i + 2 < toks.Count && (toks[i + 1].Is("assembly") || toks[i + 1].Is("module")) && toks[i + 2].Is(":"))
                    {
                        int close = MatchBracket(toks, i);
                        if (close > i)
                        {
                            edits.Add(new Edit { Start = t.Start, Length = toks[close].End - t.Start, Text = "/* (VRC2Sbox) assembly attribute removed */" });
                            i = close;
                        }
                    }
                    continue;
                }
                if (t.Kind != TokKind.Ident) continue;

                if (t.Text == "namespace")
                {
                    int j;
                    string name = ReadDotted(toks, i + 1, out j);
                    if (name == null) continue;
                    if (j < toks.Count && toks[j].Is(";"))
                    {
                        // file-scoped namespace -> block
                        edits.Add(new Edit { Start = toks[j].Start, Length = 1, Text = "\n{" });
                        fileScoped = true;
                        i = j;
                    }
                    else
                    {
                        pendingNs = true;
                        i = j - 1;
                    }
                    continue;
                }

                if (t.Text == "using" && frames.All(f => f))
                {
                    int j = i + 1;
                    if (j < toks.Count && toks[j].Is("(")) continue;
                    if (j < toks.Count && toks[j].Is("static")) j++;
                    if (j + 1 < toks.Count && toks[j].Kind == TokKind.Ident && toks[j + 1].Is("=")) j += 2;
                    int end;
                    QualifyChain(toks, j, codeNamespace, userNamespaces, edits, out end);
                    // advance to the ';'
                    while (end < toks.Count && !toks[end].Is(";")) end++;
                    i = end;
                    continue;
                }

                if (t.Text == "class" && i + 1 < toks.Count && toks[i + 1].Kind == TokKind.Ident && usbNames.Contains(toks[i + 1].Text.TrimStart('@')))
                {
                    if (!(i > 0 && toks[i - 1].Is("partial")) && !(i > 0 && toks[i - 1].Is(".")))
                        edits.Add(new Edit { Start = t.Start, Length = 0, Text = "partial " });
                    continue;
                }

                // U# idiom "(UdonBehaviour)(Component)usb" (and the reverse): in s&box an UdonSharpBehaviour is not an
                // UdonBehaviour, so the inner cast goes through VRC2Sbox.UdonBehaviourCast (user-defined conversions).
                if (t.Text == "Component" && i >= 3 && i + 1 < toks.Count && toks[i - 1].Is("(") && toks[i + 1].Is(")") && toks[i - 2].Is(")")
                    && (toks[i - 3].Is("UdonBehaviour") || toks[i - 3].Is("UdonSharpBehaviour")))
                {
                    edits.Add(new Edit { Start = t.Start, Length = t.Length, Text = "global::VRC2Sbox.UdonBehaviourCast" });
                    continue;
                }

                // Qualified name at the start of an expression: System.X, UnityEngine.X, VRC.X, <user namespace>.X
                if (i + 1 < toks.Count && toks[i + 1].Is(".") && !IsQualifiedContinuation(toks, i))
                {
                    int end;
                    if (QualifyChain(toks, i, codeNamespace, userNamespaces, edits, out end)) i = end - 1;
                }
            }

            // Apply the edits (from end to start)
            var sb = new StringBuilder(src);
            foreach (var e in edits.OrderByDescending(x => x.Start).ThenByDescending(x => x.Length))
            {
                sb.Remove(e.Start, e.Length);
                sb.Insert(e.Start, e.Text);
            }

            var outSb = new StringBuilder();
            outSb.AppendLine("// <auto-generated>");
            outSb.AppendLine("// VRC2Sbox: UdonSharp script transpiled from " + assetPath);
            outSb.AppendLine("// The whole file is wrapped in namespace " + codeNamespace + "; external names are qualified with global::.");
            outSb.AppendLine("// </auto-generated>");
            outSb.AppendLine("#define COMPILER_UDONSHARP");
            outSb.AppendLine("#define UDONSHARP");
            outSb.AppendLine("#define UDON");
            outSb.AppendLine("#define VRC_SDK_VRCSDK3");
            foreach (var d in defines) outSb.AppendLine(d);
            outSb.AppendLine("namespace " + codeNamespace);
            outSb.AppendLine("{");
            outSb.Append(sb);
            outSb.AppendLine();
            if (fileScoped) outSb.AppendLine("}");
            outSb.AppendLine("}");
            return outSb.ToString();
        }

        /// <summary>Is token i part of an already qualified name (preceded by '.', '::' or 'namespace')?</summary>
        static bool IsQualifiedContinuation(List<Tok> toks, int i)
        {
            if (i == 0) return false;
            var p = toks[i - 1];
            if (p.Is(".")) return true;
            if (p.Is(":") && i >= 2 && toks[i - 2].Is(":")) return true;
            if (p.Is("namespace")) return true;
            return false;
        }

        /// <summary>
        /// Prefixes the qualified chain starting at i: global::VrcConverted.&lt;w&gt;. if it refers to a transpiled user
        /// namespace, global:: if its root is a known external namespace. end = token after the chain.
        /// </summary>
        static bool QualifyChain(List<Tok> toks, int i, string codeNamespace, HashSet<string> userNamespaces, List<Edit> edits, out int end)
        {
            end = i;
            if (i >= toks.Count || toks[i].Kind != TokKind.Ident) return false;
            if (toks[i].Is("global")) return false;
            string chain = ReadDotted(toks, i, out end);
            if (chain == null) return false;

            string bestUser = null;
            foreach (var ns in userNamespaces)
                if ((chain == ns || chain.StartsWith(ns + ".", StringComparison.Ordinal)) && (bestUser == null || ns.Length > bestUser.Length))
                    bestUser = ns;

            if (bestUser != null)
            {
                edits.Add(new Edit { Start = toks[i].Start, Length = 0, Text = "global::" + codeNamespace + "." });
                return true;
            }
            string root = toks[i].Text;
            if (Array.IndexOf(ExternalRoots, root) >= 0)
            {
                edits.Add(new Edit { Start = toks[i].Start, Length = 0, Text = "global::" });
                return true;
            }
            return false;
        }

        static int MatchBracket(List<Tok> toks, int open)
        {
            int depth = 0;
            for (int k = open; k < toks.Count; k++)
            {
                if (toks[k].Is("[")) depth++;
                else if (toks[k].Is("]"))
                {
                    depth--;
                    if (depth == 0) return k;
                }
            }
            return -1;
        }

        // ------------------------------------------------------------------ Partial generation

        string GeneratePartial(Type t, string sourcePath)
        {
            const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var usb = UdonBridge.UdonSharpBehaviourType;

            // ---- Fields
            var fields = t.GetFields(Declared)
                .Where(f => !f.IsStatic && !f.IsLiteral && !f.IsInitOnly && f.Name.IndexOf('<') < 0 && !f.Name.StartsWith("__", StringComparison.Ordinal))
                .Where(f => !f.FieldType.IsPointer && !f.FieldType.IsByRef)
                .OrderBy(f => f.MetadataToken)
                .ToList();
            var synced = fields.Where(f => Refl.GetAttribute(f, "UdonSharp.UdonSyncedAttribute") != null).ToList();

            foreach (var f in fields) CheckShimType(f.FieldType, t.Name + "." + f.Name);

            // ---- Methods / events
            var events = new Dictionary<string, MethodInfo>(StringComparer.Ordinal);
            foreach (var m in t.GetMethods(Declared))
            {
                if (m.IsSpecialName || m.IsGenericMethodDefinition || m.Name.IndexOf('<') >= 0 || m.Name.StartsWith("__", StringComparison.Ordinal)) continue;
                var ps = m.GetParameters();
                string udon = null;
                bool sdkOverride = false;
                try
                {
                    var b = m.GetBaseDefinition();
                    sdkOverride = b != null && b.DeclaringType == usb;
                }
                catch (Exception)
                {
                    sdkOverride = false;
                }
                if (KnownEvents.Contains(m.Name) || sdkOverride) udon = ToUdonName(m.Name);
                else if (m.IsPublic && ps.Length == 0) udon = m.Name;
                if (udon == null) continue;
                if (ps.Any(p => p.ParameterType.IsByRef || p.ParameterType.IsPointer || p.IsOut))
                {
                    ctx.Report.WarnOnce("ev:" + t.FullName + "." + m.Name, t.FullName + "." + m.Name + ": ref/out parameters are not supported, event skipped.");
                    continue;
                }
                MethodInfo existing;
                if (!events.TryGetValue(udon, out existing))
                {
                    events[udon] = m;
                }
                else
                {
                    int want = OneParamEvents.Contains(udon) ? 1 : 0;
                    if (existing.GetParameters().Length != want && ps.Length == want) events[udon] = m;
                }
            }

            // ---- Writing
            string ns = ctx.CodeNamespace + (string.IsNullOrEmpty(t.Namespace) ? "" : "." + t.Namespace);
            var sb = new StringBuilder();
            sb.AppendLine("// <auto-generated>");
            sb.AppendLine("// VRC2Sbox: generated code for " + t.FullName + " (source: " + sourcePath + ").");
            sb.AppendLine("// Do not edit: regenerated on every export.");
            sb.AppendLine("// </auto-generated>");
            sb.AppendLine("#pragma warning disable");
            sb.AppendLine("namespace " + ns);
            sb.AppendLine("{");
            sb.AppendLine("    partial class " + Id(t.Name));
            sb.AppendLine("    {");
            sb.AppendLine("        private static object __vrc2sbox_Arg(object[] args, int index)");
            sb.AppendLine("        {");
            sb.AppendLine("            return args != null && index >= 0 && index < args.Length ? args[index] : null;");
            sb.AppendLine("        }");
            sb.AppendLine();

            // __HasEvent
            sb.AppendLine("        public override bool __HasEvent(string udonEvent)");
            sb.AppendLine("        {");
            if (events.Count > 0)
            {
                sb.AppendLine("            switch (udonEvent)");
                sb.AppendLine("            {");
                foreach (var kv in events) sb.AppendLine("                case " + Str(kv.Key) + ":");
                sb.AppendLine("                    return true;");
                sb.AppendLine("            }");
            }
            sb.AppendLine("            return base.__HasEvent(udonEvent);");
            sb.AppendLine("        }");
            sb.AppendLine();

            // __RunEvent
            sb.AppendLine("        public override bool __RunEvent(string udonEvent, object[] args)");
            sb.AppendLine("        {");
            if (events.Count > 0)
            {
                sb.AppendLine("            switch (udonEvent)");
                sb.AppendLine("            {");
                foreach (var kv in events)
                {
                    var ps = kv.Value.GetParameters();
                    var call = new StringBuilder();
                    call.Append("this.").Append(Id(kv.Value.Name)).Append('(');
                    for (int k = 0; k < ps.Length; k++)
                    {
                        if (k > 0) call.Append(", ");
                        call.Append("global::VRC2Sbox.VrcConvert.To<").Append(CsType(ps[k].ParameterType)).Append(">(__vrc2sbox_Arg(args, ").Append(k).Append("))");
                        CheckShimType(ps[k].ParameterType, t.Name + "." + kv.Value.Name + "()");
                    }
                    call.Append(')');
                    sb.AppendLine("                case " + Str(kv.Key) + ": " + call + "; return true;");
                }
                sb.AppendLine("            }");
            }
            sb.AppendLine("            return base.__RunEvent(udonEvent, args);");
            sb.AppendLine("        }");
            sb.AppendLine();

            // __SetField
            sb.AppendLine("        public override bool __SetField(string name, object value)");
            sb.AppendLine("        {");
            if (fields.Count > 0)
            {
                sb.AppendLine("            switch (name)");
                sb.AppendLine("            {");
                foreach (var f in fields)
                    sb.AppendLine("                case " + Str(f.Name) + ": this." + Id(f.Name) + " = global::VRC2Sbox.VrcConvert.To<" + CsType(f.FieldType) + ">(value); return true;");
                sb.AppendLine("            }");
            }
            sb.AppendLine("            return base.__SetField(name, value);");
            sb.AppendLine("        }");
            sb.AppendLine();

            // __GetField
            sb.AppendLine("        public override object __GetField(string name)");
            sb.AppendLine("        {");
            if (fields.Count > 0)
            {
                sb.AppendLine("            switch (name)");
                sb.AppendLine("            {");
                foreach (var f in fields)
                    sb.AppendLine("                case " + Str(f.Name) + ": return this." + Id(f.Name) + ";");
                sb.AppendLine("            }");
            }
            sb.AppendLine("            return base.__GetField(name);");
            sb.AppendLine("        }");

            // Sync
            if (synced.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("        public override bool __HasSynced => true;");
                sb.AppendLine();
                sb.AppendLine("        public override object[] __GetSynced()");
                sb.AppendLine("        {");
                sb.AppendLine("            var __b = base.__GetSynced();");
                sb.AppendLine("            int __o = __b != null ? __b.Length : 0;");
                sb.AppendLine("            var __r = new object[__o + " + synced.Count + "];");
                sb.AppendLine("            if (__b != null) global::System.Array.Copy(__b, __r, __o);");
                for (int k = 0; k < synced.Count; k++)
                    sb.AppendLine("            __r[__o + " + k + "] = this." + Id(synced[k].Name) + ";");
                sb.AppendLine("            return __r;");
                sb.AppendLine("        }");
                sb.AppendLine();
                sb.AppendLine("        public override void __SetSynced(object[] values)");
                sb.AppendLine("        {");
                sb.AppendLine("            if (values == null) return;");
                sb.AppendLine("            base.__SetSynced(values);");
                sb.AppendLine("            var __b = base.__GetSynced();");
                sb.AppendLine("            int __o = __b != null ? __b.Length : 0;");
                for (int k = 0; k < synced.Count; k++)
                {
                    var f = synced[k];
                    string type = CsType(f.FieldType);
                    string prop = CallbackProperty(t, f);
                    sb.AppendLine("            if (values.Length > __o + " + k + ")");
                    sb.AppendLine("            {");
                    sb.AppendLine("                var __v = global::VRC2Sbox.VrcConvert.To<" + type + ">(values[__o + " + k + "]);");
                    if (prop != null)
                    {
                        // [FieldChangeCallback]: like UdonSharp, the setter is called while the field still holds the old value.
                        sb.AppendLine("                if (!global::System.Object.Equals(this." + Id(f.Name) + ", __v)) this." + Id(prop) + " = __v;");
                    }
                    else
                    {
                        sb.AppendLine("                this." + Id(f.Name) + " = __v;");
                    }
                    sb.AppendLine("            }");
                }
                sb.AppendLine("        }");
            }

            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        static string CallbackProperty(Type t, FieldInfo f)
        {
            var attr = Refl.GetAttribute(f, "UdonSharp.FieldChangeCallbackAttribute");
            if (attr == null) return null;
            string name = Refl.Get(attr, "CallbackPropertyName", "callbackPropertyName", "PropertyName") as string;
            if (string.IsNullOrEmpty(name)) return null;
            var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (p == null || !p.CanWrite || p.PropertyType != f.FieldType) return null;
            return name;
        }

        void CheckShimType(Type t, string where)
        {
            while (t.IsArray) t = t.GetElementType();
            if (t.IsPrimitive || t == typeof(string) || t == typeof(object) || t.IsGenericParameter) return;
            if (IsConvertedType(t)) return;
            string ns = t.Namespace ?? "";
            bool ok;
            if (ns == "UnityEngine") ok = ShimUnityTypes.Contains(t.Name);
            else ok = IsShimNamespace(ns);
            if (!ok)
                ctx.Report.WarnOnce("type:" + t.FullName, "Type '" + t.FullName + "' (used by " + where + ") is probably missing from the s&box shim: the transpiled code may not compile.");
        }

        static string ToUdonName(string methodName)
        {
            return "_" + NameUtil.Lcfirst(methodName);
        }

        static string Id(string name)
        {
            return NameUtil.IsKeyword(name) ? "@" + name : name;
        }

        static string Str(string s)
        {
            var sb = new StringBuilder();
            JsonWriter.WriteString(sb, s); // C#-compatible escaping for identifier names
            return sb.ToString();
        }

        static readonly Dictionary<Type, string> Keywords = new Dictionary<Type, string>
        {
            { typeof(bool), "bool" }, { typeof(byte), "byte" }, { typeof(sbyte), "sbyte" }, { typeof(short), "short" },
            { typeof(ushort), "ushort" }, { typeof(int), "int" }, { typeof(uint), "uint" }, { typeof(long), "long" },
            { typeof(ulong), "ulong" }, { typeof(float), "float" }, { typeof(double), "double" }, { typeof(decimal), "decimal" },
            { typeof(char), "char" }, { typeof(string), "string" }, { typeof(object), "object" }, { typeof(void), "void" }
        };

        /// <summary>Valid C# type name: global::Ns.Outer.Inner&lt;A, B&gt;[], keywords for primitives.</summary>
        string CsType(Type t)
        {
            if (t.IsByRef || t.IsPointer) return "object";
            if (t.IsArray)
            {
                var ranks = new List<int>();
                var cur = t;
                while (cur.IsArray)
                {
                    ranks.Add(cur.GetArrayRank());
                    cur = cur.GetElementType();
                }
                var sb = new StringBuilder(CsType(cur));
                foreach (var r in ranks) sb.Append('[').Append(new string(',', r - 1)).Append(']');
                return sb.ToString();
            }
            if (t.IsGenericParameter) return t.Name;
            string kw;
            if (Keywords.TryGetValue(t, out kw)) return kw;

            // Chain of enclosing types (outermost to innermost)
            var chain = new List<Type>();
            for (var cur = t; cur != null; cur = cur.DeclaringType) chain.Add(cur);
            chain.Reverse();
            var args = t.IsGenericType ? t.GetGenericArguments() : Type.EmptyTypes;
            int used = 0;
            var parts = new List<string>();
            foreach (var c in chain)
            {
                string n = c.Name;
                int tick = n.IndexOf('`');
                if (tick >= 0) n = n.Substring(0, tick);
                int total = c.IsGenericType ? c.GetGenericArguments().Length : 0;
                int own = Math.Max(0, total - used);
                if (own > 0 && used + own <= args.Length)
                {
                    n += "<" + string.Join(", ", args.Skip(used).Take(own).Select(CsType)) + ">";
                    used += own;
                }
                parts.Add(n);
            }
            string outerNs = chain[0].Namespace;
            string prefix = "global::";
            if (IsConvertedType(chain[0])) prefix += ctx.CodeNamespace + ".";
            if (!string.IsNullOrEmpty(outerNs)) prefix += outerNs + ".";
            return prefix + string.Join(".", parts);
        }
    }
}
