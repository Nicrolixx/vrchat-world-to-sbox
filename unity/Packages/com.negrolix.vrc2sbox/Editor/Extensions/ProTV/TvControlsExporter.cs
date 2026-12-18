using System;
using System.Collections.Generic;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// TV controls extension (SPEC §9.11). Lists every TV of the scene — ProTV 3.x (ArchiTech.ProTV.TVManager), ProTV 2.x
    /// (TVManagerV2), USharpVideo (USharpVideoPlayer) and bare VRCUnityVideoPlayer / VRCAVProVideoPlayer — with the renderers
    /// that show its picture, so the s&amp;box TV control panel opens exactly when a screen is looked at.
    /// It never claims anything: the packages' UdonSharp behaviours are still transpiled (or run by the VM) and the
    /// players are still exported by the video extension. ProTV / USharpVideo are not compile dependencies (names only).
    /// </summary>
    internal sealed class TvControlsExporter : ExtensionExporter
    {
        public override string Key { get { return "tvControls"; } }

        const string UnityPlayer = "VRC.SDK3.Video.Components.VRCUnityVideoPlayer";
        const string AVProPlayer = "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer";
        const string AVProScreen = "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoScreen";

        sealed class Tv
        {
            public GameObject Go;
            public string Kind;
            public Component Controller; // UdonBehaviour or proxy
        }

        readonly List<Tv> tvs = new List<Tv>();
        readonly List<Component> players = new List<Component>();

        public override void BeginScene(ExportContext ctx)
        {
            tvs.Clear();
            players.Clear();
        }

        /// <summary>"ProTV3", "ProTV2", "USharpVideo" or null.</summary>
        static string KindOf(Type t)
        {
            if (t == null) return null;
            string ns = t.Namespace ?? "";
            switch (t.Name)
            {
                case "TVManager": return ns.IndexOf("ProTV", StringComparison.Ordinal) >= 0 ? "ProTV3" : null;
                case "TVManagerV2": return "ProTV2";
                case "USharpVideoPlayer": return "USharpVideo";
            }
            return null;
        }

        public override string Claim(Component c, Type udonSharpClass, out string ctype)
        {
            ctype = null;
            if (c == null) return null;
            // UdonBehaviour backing an UdonSharp class, or the UdonSharp proxy itself
            string kind = KindOf(udonSharpClass) ?? KindOf(c.GetType());
            if (kind != null)
            {
                if (!tvs.Exists(x => x.Go == c.gameObject)) tvs.Add(new Tv { Go = c.gameObject, Kind = kind, Controller = c });
                return null;
            }
            if (udonSharpClass == null && (Refl.IsOrSubclassOf(c.GetType(), UnityPlayer) || Refl.IsOrSubclassOf(c.GetType(), AVProPlayer)))
                players.Add(c);
            return null;
        }

        public override JObj EndScene(ExportContext ctx)
        {
            if (tvs.Count == 0 && players.Count == 0) return null;
            var all = SceneRenderers();
            var claimed = new HashSet<Renderer>();
            var list = new JArr();

            foreach (var tv in tvs)
            {
                if (tv.Go == null) continue;
                int ctrlId;
                if (!ctx.Scene.TryGetObjectId(tv.Go, out ctrlId)) continue;
                var root = TvRoot(tv.Go);
                var screens = new JArr();
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!IsScreen(r) || claimed.Contains(r)) continue;
                    int id;
                    if (!ctx.Scene.TryGetObjectId(r.gameObject, out id)) continue;
                    claimed.Add(r);
                    screens.Add(id);
                }
                // ProTV 3 output texture: every renderer sampling TVManager.customTexture is a screen too
                var custom = ReadField(tv.Controller, "customTexture", ctx.Report) as Texture;
                if (custom != null) AddUsers(all, custom, claimed, screens, ctx);
                if (screens.Count == 0) ctx.Report.Obj(tv.Go, "tvControls: no screen renderer found (the TV panel opens from objects named like a screen).");
                list.Add(new JObj().Add("controller", ctrlId).Add("kind", tv.Kind).Add("screens", screens));
            }

            foreach (var p in players)
            {
                if (p == null || InsideTv(p.gameObject)) continue;
                int ctrlId;
                if (!ctx.Scene.TryGetObjectId(p.gameObject, out ctrlId)) continue;
                var screens = new JArr();
                var target = Refl.Get(p, "targetTexture", "TargetTexture") as Texture;
                if (target != null) AddUsers(all, target, claimed, screens, ctx);
                var mr = Refl.Get(p, "targetMaterialRenderer", "TargetMaterialRenderer") as Renderer;
                if (mr != null) AddScreen(mr, claimed, screens, ctx);
                foreach (var r in all)
                {
                    if (r == null) continue;
                    var scr = FindComponent(r.gameObject, AVProScreen);
                    if (scr != null && ReferenceEquals(Refl.Get(scr, "VideoPlayer", "videoPlayer"), p)) AddScreen(r, claimed, screens, ctx);
                }
                list.Add(new JObj().Add("controller", ctrlId).Add("kind", "VideoPlayer").Add("screens", screens));
            }

            if (list.Count == 0) return null;
            ctx.Report.Info("tvControls: " + list.Count + " TV(s) get the s&box TV control panel (look at the screen, press E).");
            return new JObj().Add("version", 1).Add("tvs", list);
        }

        bool InsideTv(GameObject go)
        {
            foreach (var tv in tvs)
                if (tv.Go != null && go.transform.IsChildOf(TvRoot(tv.Go).transform)) return true;
            return false;
        }

        /// <summary>Prefab root of a TV: the controller object when it holds renderers, else its parent.</summary>
        static GameObject TvRoot(GameObject controller)
        {
            if (controller.GetComponentsInChildren<Renderer>(true).Length > 0 || controller.transform.parent == null) return controller;
            return controller.transform.parent.gameObject;
        }

        /// <summary>Looks like a video surface: samples a RenderTexture, uses a video/screen shader, or is an AVPro screen /
        /// USharpVideo screen handler.</summary>
        static bool IsScreen(Renderer r)
        {
            if (r == null || !(r is MeshRenderer || r is SkinnedMeshRenderer)) return false;
            if (FindComponent(r.gameObject, AVProScreen) != null || FindComponent(r.gameObject, "VideoScreenHandler") != null) return true;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                string sh = m.shader != null ? m.shader.name.ToLowerInvariant() : "";
                if (sh.Contains("video") || sh.Contains("protv") || sh.Contains("screen")) return true;
                foreach (var p in SafeTextureProperties(m))
                    if (m.GetTexture(p) is RenderTexture) return true;
            }
            return false;
        }

        static void AddUsers(List<Renderer> all, Texture tex, HashSet<Renderer> claimed, JArr screens, ExportContext ctx)
        {
            foreach (var r in all)
            {
                if (r == null || claimed.Contains(r)) continue;
                bool uses = false;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    foreach (var p in SafeTextureProperties(m))
                        if (ReferenceEquals(m.GetTexture(p), tex)) { uses = true; break; }
                    if (uses) break;
                }
                if (uses) AddScreen(r, claimed, screens, ctx);
            }
        }

        static void AddScreen(Renderer r, HashSet<Renderer> claimed, JArr screens, ExportContext ctx)
        {
            int id;
            if (r == null || claimed.Contains(r) || !ctx.Scene.TryGetObjectId(r.gameObject, out id)) return;
            claimed.Add(r);
            screens.Add(id);
        }

        static string[] SafeTextureProperties(Material m)
        {
            try { return m.GetTexturePropertyNames() ?? new string[0]; }
            catch (Exception) { return new string[0]; }
        }

        /// <summary>Component whose type (or UdonSharp class) has this full or simple name.</summary>
        static Component FindComponent(GameObject go, string name)
        {
            foreach (var c in go.GetComponents<Component>())
            {
                if (c == null) continue;
                var t = c.GetType();
                if (t.FullName == name || t.Name == name) return c;
                if (UdonBridge.IsUdonBehaviour(c))
                {
                    var us = UdonBridge.GetUdonSharpClass(c);
                    if (us != null && (us.FullName == name || us.Name == name)) return c;
                }
            }
            return null;
        }

        /// <summary>Field of an UdonSharp behaviour (proxy field, or Udon public variable).</summary>
        static object ReadField(Component c, string field, ExportReport report)
        {
            if (c == null) return null;
            var proxy = UdonBridge.IsUdonBehaviour(c) ? UdonBridge.FindProxy(c) : c;
            object v;
            if (proxy != null && Refl.TryGet(proxy, out v, field)) return v;
            if (UdonBridge.IsUdonBehaviour(c))
                foreach (var kv in UdonBridge.GetPublicVariables(c, report))
                    if (kv.Key == field) return kv.Value;
            return null;
        }

        static List<Renderer> SceneRenderers()
        {
            var list = new List<Renderer>();
            var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
            if (roots == null) return list;
            foreach (var root in roots)
                if (root != null) list.AddRange(root.GetComponentsInChildren<Renderer>(true));
            return list;
        }
    }
}
