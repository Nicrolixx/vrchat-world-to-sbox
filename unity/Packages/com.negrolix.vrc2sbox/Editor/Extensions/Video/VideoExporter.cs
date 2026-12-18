using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// VRChat video players (SPEC §9.10). Claims VRCUnityVideoPlayer, VRCAVProVideoPlayer, VRCAVProVideoScreen and
    /// VRCAVProVideoSpeaker (VRChat SDK3, read through reflection: the SDK is not a compile dependency) and exports their
    /// settings for Code/Extensions/Video. The world section lists every material that samples a Unity RenderTexture, by
    /// RenderTexture asset name, so the s&amp;box runtime can put the live video (or any registered texture) on it.
    /// </summary>
    internal sealed class VideoExporter : ExtensionExporter
    {
        public override string Key { get { return "video"; } }

        const string UnityPlayer = "VRC.SDK3.Video.Components.VRCUnityVideoPlayer";
        const string AVProPlayer = "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer";
        const string AVProScreen = "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoScreen";
        const string AVProSpeaker = "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoSpeaker";

        /// <summary>Unity full name → world.json type (= the s&amp;box shim class short name).</summary>
        static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { UnityPlayer, "VRCUnityVideoPlayer" },
            { AVProPlayer, "VRCAVProVideoPlayer" },
            { AVProScreen, "VRCAVProVideoScreen" },
            { AVProSpeaker, "VRCAVProVideoSpeaker" },
        };

        int players, screens, speakers;
        readonly HashSet<string> videoTargets = new HashSet<string>(StringComparer.Ordinal);

        public override void BeginScene(ExportContext ctx)
        {
            players = screens = speakers = 0;
            videoTargets.Clear();
        }

        static bool TryKind(Type t, out string fullName, out string kind)
        {
            fullName = null;
            kind = null;
            for (var cur = t; cur != null && cur != typeof(object); cur = cur.BaseType)
            {
                if (cur.FullName != null && Kinds.TryGetValue(cur.FullName, out kind))
                {
                    fullName = cur.FullName;
                    return true;
                }
            }
            return false;
        }

        public override string Claim(Component c, Type udonSharpClass, out string ctype)
        {
            ctype = null;
            if (c == null || udonSharpClass != null) return null;
            string full, kind;
            if (!TryKind(c.GetType(), out full, out kind)) return null;
            ctype = full; // the s&box shims keep the VRChat names
            return kind;
        }

        // ------------------------------------------------------------------ value access

        static object Get(object o, params string[] names)
        {
            object v;
            return Refl.TryGet(o, out v, names) ? v : null;
        }

        static bool B(object o, bool def, params string[] names)
        {
            object v;
            if (!Refl.TryGet(o, out v, names) || v == null) return def;
            if (v is bool b) return b;
            try { return Convert.ToSingle(v, System.Globalization.CultureInfo.InvariantCulture) != 0f; }
            catch (Exception) { return def; }
        }

        static int I(object o, int def, params string[] names)
        {
            object v;
            if (!Refl.TryGet(o, out v, names) || v == null) return def;
            try
            {
                if (v is Enum) return Convert.ToInt32(v);
                return Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception) { return def; }
        }

        static string S(object o, string def, params string[] names)
        {
            object v;
            return Refl.TryGet(o, out v, names) && v is string s && s.Length > 0 ? s : def;
        }

        /// <summary>VRCUrl (or string) → string.</summary>
        static string Url(object v)
        {
            if (v == null) return "";
            if (v is string s) return s;
            var g = Refl.Invoke(v, "Get") as string;
            if (g != null) return g;
            return Refl.Get(v, "url", "_url") as string ?? "";
        }

        static bool IsEnabled(Component c)
        {
            var b = c as Behaviour;
            return b == null || b.enabled;
        }

        /// <summary>Shader family the MaterialExporter picks: "poiyomi" (vrc2sbox_poiyomi.shader) or "lit" (complex parameters).</summary>
        static string ShaderFamily(Material m, ExportContext ctx)
        {
            if (m == null || m.shader == null) return "lit";
            bool poi = (m.shader.name ?? "").ToLowerInvariant().Contains("poiyomi");
            return poi && ctx.Settings != null && ctx.Settings.useVrc2SboxShaders ? "poiyomi" : "lit";
        }

        JObj Ref(object value, Type declared, Component owner, string field, ExportContext ctx)
        {
            return ctx.Values.Encode(value, declared, owner.gameObject, owner.gameObject.name + "." + field);
        }

        static string RenderModeName(object mode, bool hasTexture, bool hasRenderer)
        {
            if (mode is Enum)
            {
                string n = mode.ToString();
                if (n.IndexOf("Material", StringComparison.OrdinalIgnoreCase) >= 0) return "MaterialOverride";
                if (n.IndexOf("RenderTexture", StringComparison.OrdinalIgnoreCase) >= 0) return "RenderTexture";
                return n;
            }
            if (mode != null)
            {
                int i;
                try { i = Convert.ToInt32(mode, System.Globalization.CultureInfo.InvariantCulture); }
                catch (Exception) { i = -1; }
                // VRChat inspector popup (0 Render Texture, 1 Material Override) or UnityEngine.Video.VideoRenderMode (2, 3).
                if (i == 1 || i == 3) return "MaterialOverride";
                if (i == 0 || i == 2) return "RenderTexture";
            }
            return !hasTexture && hasRenderer ? "MaterialOverride" : "RenderTexture";
        }

        // ------------------------------------------------------------------ export

        public override JObj Export(Component c, Type udonSharpClass, ExportContext ctx)
        {
            string full, kind;
            if (c == null || !TryKind(c.GetType(), out full, out kind)) return null;
            switch (full)
            {
                case UnityPlayer: return ExportUnityPlayer(c, ctx);
                case AVProPlayer: return ExportAVProPlayer(c, ctx);
                case AVProScreen: return ExportScreen(c, ctx);
                case AVProSpeaker: return ExportSpeaker(c, ctx);
            }
            return null;
        }

        JObj CommonPlayer(string type, Component c)
        {
            players++;
            return new JObj()
                .Add("type", type)
                .Add("enabled", IsEnabled(c))
                .Add("url", Url(Get(c, "videoURL", "VideoURL", "url")))
                .Add("autoPlay", B(c, false, "autoPlay", "AutoPlay"))
                .Add("loop", B(c, false, "loop", "Loop"))
                .Add("maxResolution", I(c, 720, "maximumResolution", "MaximumResolution", "maxResolution"))
                .Add("enableAutomaticResync", B(c, true, "enableAutomaticResync", "EnableAutomaticResync"));
        }

        JObj ExportUnityPlayer(Component c, ExportContext ctx)
        {
            var j = CommonPlayer("VRCUnityVideoPlayer", c);
            var go = c.gameObject;

            var rt = Get(c, "targetTexture", "TargetTexture") as RenderTexture;
            var renderer = Get(c, "targetMaterialRenderer", "TargetMaterialRenderer") as Renderer;
            string mode = RenderModeName(Get(c, "renderMode", "RenderMode"), rt != null, renderer != null);
            string prop = S(c, "_MainTex", "targetMaterialProperty", "TargetMaterialProperty");

            j.Add("renderMode", mode);
            if (rt != null)
            {
                videoTargets.Add(rt.name);
                j.Add("targetTexture", rt.name).Add("targetTextureSize", new[] { rt.width, rt.height });
            }
            else j.Add("targetTexture", null);
            j.Add("targetRenderer", renderer != null ? Ref(renderer, typeof(Renderer), c, "targetMaterialRenderer", ctx) : new JObj().Add("t", "null"));
            j.Add("targetMaterialProperty", prop);

            var slots = new JArr();
            if (renderer != null && renderer.sharedMaterials != null)
            {
                var mats = renderer.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || !m.HasProperty(prop)) continue;
                    slots.Add(new JObj().Add("index", i).Add("shader", ShaderFamily(m, ctx)));
                }
                if (slots.Count == 0) ctx.Report.Obj(go, "VRCUnityVideoPlayer: no material of the target renderer has '" + prop + "'.");
            }
            j.Add("targetSlots", slots);
            if (mode == "MaterialOverride" && renderer == null) ctx.Report.Obj(go, "VRCUnityVideoPlayer: Material Override without target renderer.");
            if (mode == "RenderTexture" && rt == null) ctx.Report.Obj(go, "VRCUnityVideoPlayer: no target RenderTexture (the video won't be visible).");

            object aspect = Get(c, "aspectRatio", "AspectRatio");
            j.Add("aspectRatio", aspect != null ? aspect.ToString() : "FitInside");

            var sources = new JArr();
            foreach (var o in Refl.ToList(Get(c, "targetAudioSources", "TargetAudioSources")))
            {
                var a = o as AudioSource;
                if (a == null) continue;
                sources.Add(Ref(a, typeof(AudioSource), c, "targetAudioSources", ctx));
            }
            j.Add("audioSources", sources);
            return j;
        }

        JObj ExportAVProPlayer(Component c, ExportContext ctx)
        {
            return CommonPlayer("VRCAVProVideoPlayer", c)
                .Add("lowLatency", B(c, false, "useLowLatency", "UseLowLatency", "lowLatency"));
        }

        JObj ExportScreen(Component c, ExportContext ctx)
        {
            screens++;
            var go = c.gameObject;
            var player = Get(c, "videoPlayer", "VideoPlayer") as Component;
            var renderer = go.GetComponent<Renderer>(); // VRCAVProVideoScreen drives the renderer of its own object
            int index = I(c, 0, "materialIndex", "MaterialIndex");
            string prop = S(c, "_MainTex", "textureProperty", "TextureProperty");
            bool shared = B(c, false, "useSharedMaterial", "UseSharedMaterial");

            Material mat = null;
            if (renderer != null && renderer.sharedMaterials != null && index >= 0 && index < renderer.sharedMaterials.Length)
                mat = renderer.sharedMaterials[index];
            if (player == null) ctx.Report.Obj(go, "VRCAVProVideoScreen: no video player.");
            if (renderer == null) ctx.Report.Obj(go, "VRCAVProVideoScreen: no renderer.");

            return new JObj()
                .Add("type", "VRCAVProVideoScreen")
                .Add("enabled", IsEnabled(c))
                .Add("videoPlayer", player != null ? Ref(player, typeof(Component), c, "videoPlayer", ctx) : new JObj().Add("t", "null"))
                .Add("renderer", renderer != null ? Ref(renderer, typeof(Renderer), c, "renderer", ctx) : new JObj().Add("t", "null"))
                .Add("materialIndex", index)
                .Add("textureProperty", prop)
                .Add("useSharedMaterial", shared)
                .Add("shader", ShaderFamily(mat, ctx))
                .Add("materialPath", mat != null ? ctx.Materials.Export(mat) : null);
        }

        JObj ExportSpeaker(Component c, ExportContext ctx)
        {
            speakers++;
            var go = c.gameObject;
            var player = Get(c, "videoPlayer", "VideoPlayer") as Component;
            object mode = Get(c, "mode", "Mode");
            int modeValue = -1;
            if (mode is Enum) modeValue = Convert.ToInt32(mode);
            var source = go.GetComponent<AudioSource>();
            if (source == null) ctx.Report.Obj(go, "VRCAVProVideoSpeaker: no AudioSource on the object.");
            return new JObj()
                .Add("type", "VRCAVProVideoSpeaker")
                .Add("enabled", IsEnabled(c))
                .Add("videoPlayer", player != null ? Ref(player, typeof(Component), c, "videoPlayer", ctx) : new JObj().Add("t", "null"))
                .Add("mode", mode != null ? mode.ToString() : "StereoMix")
                .Add("modeValue", modeValue)
                .Add("audioSource", source != null ? Ref(source, typeof(AudioSource), c, "audioSource", ctx) : new JObj().Add("t", "null"));
        }

        // ------------------------------------------------------------------ world section

        sealed class RtUse
        {
            public string Path, Shader;
            public readonly List<string> Props = new List<string>();
        }

        public override JObj EndScene(ExportContext ctx)
        {
            // RenderTexture name → materials (vmat paths) sampling it, from every exported renderer.
            var byRt = new Dictionary<string, Dictionary<string, RtUse>>(StringComparer.Ordinal);
            var sizes = new Dictionary<string, int[]>(StringComparer.Ordinal);
            var rtAssets = new Dictionary<string, RenderTexture>(StringComparer.Ordinal);
            var seenMats = new HashSet<Material>();
            try
            {
                var scene = SceneManager.GetActiveScene();
                var roots = scene.GetRootGameObjects() ?? new GameObject[0];
                foreach (var root in roots)
                {
                    var renderers = root.GetComponentsInChildren<Renderer>(true);
                    if (renderers == null) continue;
                    foreach (var r in renderers)
                    {
                        int id;
                        if (r == null || ctx.Scene == null || !ctx.Scene.TryGetObjectId(r.gameObject, out id)) continue;
                        if (r.sharedMaterials == null) continue;
                        foreach (var m in r.sharedMaterials)
                        {
                            if (m == null || !seenMats.Add(m)) continue;
                            string[] props;
                            try { props = m.GetTexturePropertyNames(); }
                            catch (Exception) { continue; }
                            if (props == null) continue;
                            foreach (var p in props)
                            {
                                RenderTexture rt;
                                try { rt = m.GetTexture(p) as RenderTexture; }
                                catch (Exception) { continue; }
                                if (rt == null) continue;
                                RenderTexture known;
                                if (rtAssets.TryGetValue(rt.name, out known) && known != rt)
                                    ctx.Report.WarnOnce("video-rtname:" + rt.name, "Two RenderTextures are named '" + rt.name + "': rename one, the s&box runtime binds them by name.");
                                rtAssets[rt.name] = rt;
                                Dictionary<string, RtUse> uses;
                                if (!byRt.TryGetValue(rt.name, out uses)) byRt[rt.name] = uses = new Dictionary<string, RtUse>(StringComparer.Ordinal);
                                string path = ctx.Materials.Export(m);
                                RtUse use;
                                if (!uses.TryGetValue(path, out use)) uses[path] = use = new RtUse { Path = path, Shader = ShaderFamily(m, ctx) };
                                if (!use.Props.Contains(p)) use.Props.Add(p);
                                sizes[rt.name] = new[] { rt.width, rt.height };
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                ctx.Report.Warn("video: RenderTexture scan failed (" + e.Message + ").");
            }

            var list = new JArr();
            foreach (var kv in byRt)
            {
                var mats = new JArr();
                foreach (var u in kv.Value.Values)
                    mats.Add(new JObj().Add("path", u.Path).Add("shader", u.Shader).Add("properties", new JArr(u.Props.ConvertAll(x => (object)x))));
                int[] size;
                sizes.TryGetValue(kv.Key, out size);
                list.Add(new JObj()
                    .Add("name", kv.Key)
                    .Add("size", size ?? new[] { 0, 0 })
                    .Add("videoTarget", videoTargets.Contains(kv.Key))
                    .Add("materials", mats));
            }
            foreach (var t in videoTargets)
                if (!byRt.ContainsKey(t)) ctx.Report.Info("video: RenderTexture '" + t + "' is a video target but no exported material samples it.");

            if (players + screens + speakers == 0 && byRt.Count == 0) return null;
            if (players > 0)
                ctx.Report.Info("video: " + players + " player(s), " + screens + " AVPro screen(s), " + speakers + " speaker(s). Page URLs (YouTube, Twitch...) need a resolver endpoint in s&box (VrcVideoSettings).");
            return new JObj()
                .Add("version", 1)
                .Add("players", players)
                .Add("screens", screens)
                .Add("speakers", speakers)
                .Add("renderTextures", list);
        }
    }
}
