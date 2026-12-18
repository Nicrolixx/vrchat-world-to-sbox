using System;
using System.Collections.Generic;
using UnityEngine;

namespace VRC2Sbox.Exporter.Extensions.LightVolumes
{
    /// <summary>
    /// VRC Light Volumes (REDSIM, package red.sim.lightvolumes) → VRC2Sbox. See docs/SPEC.md §9.5.
    ///
    /// The package is NOT a compile dependency: every type is matched by name and every field is read through
    /// guarded reflection (<see cref="Refl"/>). Its UdonSharp behaviours (manager, volumes, point lights, AudioLink and
    /// TV GI helpers) are claimed so they are neither transpiled nor run by the Udon VM: the s&amp;box side re-implements
    /// them natively (Code/Extensions/LightVolumes).
    ///
    /// Output:
    ///  - per component JSON (types LightVolumeManager, LightVolumeInstance, PointLightVolumeInstance,
    ///    LightVolumeAudioLink, LightVolumeTVGI, LightVolumesLegacy);
    ///  - world.json "extensions"["lightVolumes"]: atlas + custom texture descriptors and global settings;
    ///  - Assets/vrcworld/&lt;world&gt;/lightvolumes/atlas.rgba16f (3D atlas) and custom.rgba16f (cookies, LUTs, cubemaps).
    /// </summary>
    internal sealed class LightVolumesExporter : ExtensionExporter
    {
        public override string Key => "lightVolumes";

        internal const string Ns = "VRCLightVolumes.";
        internal const string SubDir = "lightvolumes";

        // Unity class name → world.json component type
        static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "LightVolumeManager", "LightVolumeManager" },
            { "LightVolumeInstance", "LightVolumeInstance" },
            { "PointLightVolumeInstance", "PointLightVolumeInstance" },
            { "LightVolumeAudioLink", "LightVolumeAudioLink" },
            { "LightVolumeTVGI", "LightVolumeTVGI" },
            // Editor-only migration payloads of 2.x / early 3.x (no runtime behaviour in VRChat either)
            { "LightVolumeSetup", "LightVolumesLegacy" },
            { "LightVolume", "LightVolumesLegacy" },
            { "PointLightVolume", "LightVolumesLegacy" },
        };

        // Export state (one instance per export)
        Component manager;
        int managerCount;
        int volumeCount, pointCount;
        readonly LightVolumesTextures textures = new LightVolumesTextures();

        public override void BeginScene(ExportContext ctx)
        {
            manager = null;
            managerCount = volumeCount = pointCount = 0;
            textures.Reset();
        }

        // ------------------------------------------------------------------ Claim

        /// <summary>
        /// True for the Light Volumes behaviour classes this extension replaces. The UdonSharp transpiler must not pull
        /// their sources in as dependencies of user scripts (see the shared-file note in SPEC §9.5).
        /// </summary>
        internal static bool HandlesClass(Type t) { return t != null && MatchClass(t) != null; }

        /// <summary>Light Volumes class name of t ("LightVolumeInstance"...), or null.</summary>
        internal static string MatchClass(Type t)
        {
            for (var cur = t; cur != null; cur = cur.BaseType)
            {
                string full = cur.FullName ?? "";
                if (full.StartsWith(Ns, StringComparison.Ordinal))
                {
                    string n = full.Substring(Ns.Length);
                    if (Kinds.ContainsKey(n)) return n;
                }
                // Namespace-less copies / renamed namespaces: only the unambiguous names
                if (cur.Name != "LightVolume" && Kinds.ContainsKey(cur.Name) && (cur.Namespace == null || cur.Namespace.EndsWith("LightVolumes", StringComparison.Ordinal)))
                    return cur.Name;
            }
            return null;
        }

        public override string Claim(Component c, Type udonSharpClass, out string ctype)
        {
            ctype = null;
            if (c == null) return null;
            string cls = MatchClass(udonSharpClass ?? c.GetType());
            if (cls == null) return null;
            string kind = Kinds[cls];
            // s&box-side wrapper classes live in the namespace used by the original scripts (SPEC §9.5)
            ctype = kind == "LightVolumesLegacy" ? null : "VRCLightVolumes." + cls;
            return kind;
        }

        // ------------------------------------------------------------------ Export

        public override JObj Export(Component c, Type udonSharpClass, ExportContext ctx)
        {
            string cls = MatchClass(udonSharpClass ?? c.GetType());
            if (cls == null) return null;
            var src = new FieldSource(c, udonSharpClass, ctx.Report);
            switch (Kinds[cls])
            {
                case "LightVolumeManager": return ExportManager(c, src, ctx);
                case "LightVolumeInstance": return ExportVolume(c, src, ctx);
                case "PointLightVolumeInstance": return ExportPoint(c, src, ctx);
                case "LightVolumeAudioLink": return ExportAudioLink(c, src, ctx);
                case "LightVolumeTVGI": return ExportTvgi(c, src, ctx);
                default:
                    ctx.Report.Obj(c.gameObject, "Light Volumes: legacy editor-only component '" + cls +
                        "' ignored (open the scene with the current Light Volumes package so it migrates its data first).");
                    return new JObj().Add("type", "LightVolumesLegacy").Add("unityType", (udonSharpClass ?? c.GetType()).FullName);
            }
        }

        static bool Enabled(Component c)
        {
            var b = c as Behaviour;
            return b == null || b.enabled;
        }

        JObj ExportManager(Component c, FieldSource f, ExportContext ctx)
        {
            managerCount++;
            if (manager == null || manager.gameObject == c.gameObject) manager = c;
            else ctx.Report.Obj(c.gameObject, "Light Volumes: more than one LightVolumeManager in the scene; only the first one provides the atlas.");

            var go = c.gameObject;
            if (f.Bool("ShadowCulling", false)) ctx.Report.Obj(go, "Light Volumes: Shadow Culling is not supported (ignored).");
            if (f.Bool("ForceSceneLighting", false)) ctx.Report.Obj(go, "Light Volumes: Force Scene Lighting (avatar shaders) has no s&box equivalent (ignored).");
            ctx.Report.InfoOnce("lv:clustering", "Light Volumes: froxel clustering is not ported; s&box shaders iterate the point light list sequentially (same result, more cost with many lights).");

            return new JObj()
                .Add("type", "LightVolumeManager")
                .Add("enabled", Enabled(c))
                .Add("lightProbesBlending", f.Bool("LightProbesBlending", true))
                .Add("sharpBounds", f.Bool("SharpBounds", true))
                .Add("autoUpdateVolumes", f.Bool("AutoUpdateVolumes", true))
                .Add("additiveMaxOverdraw", f.Int("AdditiveMaxOverdraw", 4))
                .Add("lightsBrightnessCutoff", f.Float("LightsBrightnessCutoff", 0.35f));
        }

        JObj ExportVolume(Component c, FieldSource f, ExportContext ctx)
        {
            volumeCount++;
            var go = c.gameObject;
            var b0 = f.Vec4("BoundsUvwMin0");
            var b1 = f.Vec4("BoundsUvwMin1");
            var b2 = f.Vec4("BoundsUvwMin2");
            if (b0.w == 0f && b1.w == 0f && b2.w == 0f)
                ctx.Report.Obj(go, "Light Volumes: volume has no atlas region (not baked / atlas not packed): it will be black.");
            if (volumeCount == 33)
                ctx.Report.Warn("Light Volumes: more than 32 volumes; like in VRChat only the 32 highest-priority active ones are used.");

            var col = f.Col("Color", Color.white);
            var invBaked = f.Quat("InvBakedRotation");
            return new JObj()
                .Add("type", "LightVolumeInstance")
                .Add("enabled", Enabled(c))
                .Add("isDynamic", f.Bool("IsDynamic", false))
                .Add("isAdditive", f.Bool("IsAdditive", false))
                .Add("color", new[] { col.r, col.g, col.b })                 // as authored (gamma), like Unity's Color field
                .Add("intensity", f.Float("Intensity", 1f))
                .Add("smoothBlending", f.Float("SmoothBlending", 0.25f))
                .Add("uvw", new object[] { Arr(b0), Arr(b1), Arr(b2) })      // xyz = atlas min, w = scale on x / y / z
                .Add("invBakedRotation", new[] { invBaked.x, invBaked.y, invBaked.z, invBaked.w }) // Unity space
                .Add("weight", f.Float("RegistryWeight", 0f))
                .Add("order", f.Int("RegistryOrder", int.MaxValue))
                .Add("registryIndex", RegistryIndex(c, f, "LightVolumeInstances"));
        }

        JObj ExportPoint(Component c, FieldSource f, ExportContext ctx)
        {
            pointCount++;
            var go = c.gameObject;
            if (pointCount == 129)
                ctx.Report.Warn("Light Volumes: more than 128 point light volumes; only the first 128 active ones are used (as in VRChat).");

            int lightType = f.Int("LightType", 0);
            int projection = f.Int("ProjectionMode", 0);
            int customSource = -1;
            if (projection != 0)
            {
                var tex = f.Get("CustomTexture") as Texture;
                var mat = f.Get("CustomTextureMaterial") as Material;
                if (tex != null)
                {
                    bool cube = tex.dimension == UnityEngine.Rendering.TextureDimension.Cube;
                    if (projection == 2 && lightType == 0 && !cube)
                    {
                        ctx.Report.Obj(go, "Light Volumes: point light cookie '" + tex.name + "' is not a cubemap: parametric fallback.");
                        projection = 0;
                    }
                    else if (cube && (lightType != 0 || projection == 1))
                    {
                        ctx.Report.Obj(go, "Light Volumes: cubemap '" + tex.name + "' used as a spot/area cookie or LUT: parametric fallback.");
                        projection = 0;
                    }
                    else customSource = textures.Register(tex, cube);
                }
                else if (mat != null)
                {
                    ctx.Report.Obj(go, "Light Volumes: material-driven cookie/LUT ('" + mat.name + "') is not supported: parametric fallback.");
                    projection = 0;
                }
                else projection = 0;
                if (f.Bool("AutoUpdateCustomTexture", false))
                    ctx.Report.Obj(go, "Light Volumes: auto-updated custom texture exported as a static snapshot.");
            }
            if (f.Bool("Shadows", false) || f.Get("ShadowMapTexture") is Texture || f.Get("ShadowMapMaterial") is Material || f.Float("ShadowMapID", -1f) >= 0f || f.Bool("BakeInGame", false))
                ctx.Report.Obj(go, "Light Volumes: point light shadows are not supported (surface-normal shading is kept).");

            var col = f.Col("Color", Color.white);
            return new JObj()
                .Add("type", "PointLightVolumeInstance")
                .Add("enabled", Enabled(c))
                .Add("isDynamic", f.Bool("IsDynamic", false))
                .Add("lightType", lightType)                                  // 0 point, 1 spot, 2 area
                .Add("color", new[] { col.r, col.g, col.b })
                .Add("intensity", f.Float("Intensity", 100f))
                .Add("shadingStrength", f.Float("ShadingStrength", 1f))
                .Add("lightSourceSize", f.Float("LightSourceSize", 0.025f))
                .Add("inverseSquaredRange", f.Float("InverseSquaredRange", 1f))
                .Add("angle", f.Float("Angle", 0.5235988f))                    // half angle, radians
                .Add("coneFalloff", f.Float("ConeFalloff", 1f))
                .Add("spotCookieAspect", f.Float("SpotCookieAspect", 1f))
                .Add("projectionMode", projection)                            // 0 parametric, 1 LUT, 2 cookie/cubemap
                .Add("customSource", customSource)                            // index in extensions.lightVolumes.customTextures.sources
                .Add("weight", f.Float("RegistryWeight", 0f))
                .Add("order", f.Int("RegistryOrder", int.MaxValue))
                .Add("registryIndex", RegistryIndex(c, f, "PointLightVolumeInstances"));
        }

        JObj ExportAudioLink(Component c, FieldSource f, ExportContext ctx)
        {
            var go = c.gameObject;
            var j = new JObj()
                .Add("type", "LightVolumeAudioLink")
                .Add("enabled", Enabled(c))
                .Add("audioBand", f.Int("AudioBand", 0))
                .Add("delay", f.Int("Delay", 0))
                .Add("smoothingEnabled", f.Bool("SmoothingEnabled", true))
                .Add("smoothing", f.Float("Smoothing", 0.25f))
                .Add("invert", f.Bool("Invert", false))
                .Add("minimumAdd", f.Float("MinimumAdd", 0f))
                .Add("maximumAdd", f.Float("MaximumAdd", 0f))
                .Add("minimumMultiply", f.Float("MinimumMultiply", 1f))
                .Add("maximumMultiply", f.Float("MaximumMultiply", 1f))
                .Add("colorMode", f.Int("ColorMode", -1))
                .Add("normalizeColors", f.Bool("NormalizeColors", true))
                .Add("color", ColorArr(f.Col("Color", Color.white)))
                .Add("setBaseColor", f.Bool("SetBaseColor", false))
                .Add("materialsIntensity", f.Float("MaterialsIntensity", 2f));
            j.Add("targetLightVolumes", EncodeRef(ctx, go, f, "TargetLightVolumes"));
            j.Add("targetPointLightVolumes", EncodeRef(ctx, go, f, "TargetPointLightVolumes"));
            j.Add("targetMeshRenderers", EncodeRef(ctx, go, f, "TargetMeshRenderers"));
            if (f.Get("AudioLink") == null)
                ctx.Report.Obj(go, "Light Volumes AudioLink: no AudioLink assigned (the s&box side uses the global AudioLink runtime anyway).");
            return j;
        }

        JObj ExportTvgi(Component c, FieldSource f, ExportContext ctx)
        {
            var go = c.gameObject;
            var range = f.Vec2("SampleLightnessRange", new Vector2(0.003f, 0.3f));
            var j = new JObj()
                .Add("type", "LightVolumeTVGI")
                .Add("enabled", Enabled(c))
                .Add("antiFlickering", f.Bool("AntiFlickering", true))
                .Add("clampSampleLightness", f.Bool("ClampSampleLightness", false))
                .Add("sampleLightnessRange", new[] { range.x, range.y });
            var tex = f.Get("TargetRenderTexture") as Texture;
            string texPath = null, rtName = null;
            if (tex is RenderTexture) rtName = tex.name;
            else if (tex != null) texPath = ctx.Textures.Export(tex, false);
            j.Add("texture", texPath);            // static image (source image path), or null
            j.Add("renderTexture", rtName);       // name of a runtime render target (video player), or null
            if (rtName != null)
                ctx.Report.Obj(go, "Light Volumes TV GI: render texture '" + rtName + "' must be provided at runtime (LightVolumeTVGIComponent.Texture or LightVolumeTVGIComponent.RegisterTexture).");
            j.Add("targetLightVolumes", EncodeRef(ctx, go, f, "TargetLightVolumes"));
            j.Add("targetPointLightVolumes", EncodeRef(ctx, go, f, "TargetPointLightVolumes"));
            return j;
        }

        // ------------------------------------------------------------------ World section

        public override JObj EndScene(ExportContext ctx)
        {
            if (manager == null && volumeCount == 0 && pointCount == 0) return null;
            if (manager == null)
                ctx.Report.Warn("Light Volumes: volumes found but no LightVolumeManager: nothing will be lit by them.");

            var section = new JObj().Add("version", 3);

            int managerId = -1;
            if (manager != null) ctx.Scene.TryGetObjectId(manager.gameObject, out managerId);
            section.Add("manager", managerId >= 0 ? (object)managerId : null);

            // 3D atlas
            JObj atlas = null;
            if (manager != null)
            {
                var src = new FieldSource(manager, null, ctx.Report);
                var tex = src.Get("LightVolumeAtlas") as Texture;
                if (tex == null) tex = src.Get("LightVolumeAtlasBase") as Texture;
                if (tex == null && volumeCount > 0)
                    ctx.Report.Warn("Light Volumes: the manager has no atlas (bake the volumes first): regular/additive volumes disabled.");
                if (tex != null) atlas = textures.WriteAtlas(tex, ctx);
            }
            section.Add("atlas", atlas);

            // Custom texture array (cookies, LUTs, cubemaps)
            int w = 512, h = 512;
            if (manager != null)
            {
                var src = new FieldSource(manager, null, ctx.Report);
                w = src.Int("CustomTexturesWidth", 512);
                h = src.Int("CustomTexturesHeight", 512);
            }
            section.Add("customTextures", textures.WriteCustom(w, h, ctx));

            // Ambient SH used outside every volume when light probe blending is on (constant fallback: Unity's ambient probe)
            section.Add("ambientSH", LightVolumesTextures.AmbientSH(ctx));

            if (managerCount > 0 || volumeCount > 0 || pointCount > 0)
                ctx.Report.Info("Light Volumes: " + volumeCount + " volume(s), " + pointCount + " point light volume(s) exported. Use shaders/vrc2sbox/vrc2sbox_lit.shader materials to see them.");
            return section;
        }

        // ------------------------------------------------------------------ helpers

        static float[] Arr(Vector4 v) { return new[] { v.x, v.y, v.z, v.w }; }
        static float[] ColorArr(Color c) { return new[] { c.r, c.g, c.b, c.a }; }

        static JObj EncodeRef(ExportContext ctx, GameObject go, FieldSource f, string field)
        {
            object v = f.Get(field);
            if (v == null) return new JObj().Add("t", "null");
            return ctx.Values.Encode(v, v.GetType(), go, field);
        }

        /// <summary>Index of this component in the manager registry array (the manager's own ordering), or -1.</summary>
        int RegistryIndex(Component c, FieldSource f, string arrayField)
        {
            if (manager == null)
            {
                // The manager may come later in the walk: look it up once
                var t = Refl.FindType(Ns + "LightVolumeManager");
                if (t != null)
                {
                    var found = UnityEngine.Object.FindObjectOfType(t) as Component;
                    if (found != null) manager = found;
                }
                if (manager == null) return -1;
            }
            var src = new FieldSource(manager, null, null);
            var list = Refl.ToList(src.Get(arrayField));
            var proxy = f.Proxy;
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i] as UnityEngine.Object;
                if (o == null) continue;
                if (ReferenceEquals(o, c) || (proxy != null && ReferenceEquals(o, proxy))) return i;
                if (o is Component oc && UdonBridge.IsUdonSharpProxy(oc) && ReferenceEquals(UdonBridge.GetBacking(oc), c)) return i;
            }
            return -1;
        }
    }

    /// <summary>
    /// Reads the fields of a Light Volumes behaviour: from the component itself (MonoBehaviour build), from its UdonSharp
    /// proxy, or from the UdonBehaviour public variables when the proxy is missing. Never throws.
    /// </summary>
    internal sealed class FieldSource
    {
        readonly object obj;
        readonly Dictionary<string, object> vars;
        public readonly Component Proxy;

        public FieldSource(Component c, Type udonSharpClass, ExportReport report)
        {
            obj = c;
            if (c == null) return;
            bool isUdon = UdonBridge.IsUdonBehaviour(c);
            if (isUdon)
            {
                Proxy = UdonBridge.FindProxy(c);
                obj = Proxy;
                if (Proxy == null && report != null)
                {
                    vars = new Dictionary<string, object>(StringComparer.Ordinal);
                    try
                    {
                        foreach (var kv in UdonBridge.GetPublicVariables(c, report)) vars[kv.Key] = kv.Value;
                    }
                    catch (Exception) { /* leave empty */ }
                }
            }
        }

        public object Get(string name)
        {
            object v;
            if (obj != null && Refl.TryGet(obj, out v, name)) return v is UnityEngine.Object uo && uo == null ? null : v;
            if (vars != null && vars.TryGetValue(name, out v)) return v is UnityEngine.Object uo2 && uo2 == null ? null : v;
            return null;
        }

        public bool Has(string name)
        {
            object v;
            return (obj != null && Refl.TryGet(obj, out v, name)) || (vars != null && vars.ContainsKey(name));
        }

        public float Float(string n, float def)
        {
            var v = Get(n);
            if (v == null) return def;
            try { return Convert.ToSingle(v, System.Globalization.CultureInfo.InvariantCulture); }
            catch (Exception) { return def; }
        }

        public int Int(string n, int def)
        {
            var v = Get(n);
            if (v == null) return def;
            try { return v is Enum ? Convert.ToInt32(v) : Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture); }
            catch (Exception) { return def; }
        }

        public bool Bool(string n, bool def)
        {
            var v = Get(n);
            return v is bool b ? b : def;
        }

        public Color Col(string n, Color def)
        {
            var v = Get(n);
            return v is Color c ? c : def;
        }

        public Vector4 Vec4(string n)
        {
            var v = Get(n);
            return v is Vector4 x ? x : new Vector4(0, 0, 0, 0);
        }

        public Vector2 Vec2(string n, Vector2 def)
        {
            var v = Get(n);
            return v is Vector2 x ? x : def;
        }

        public Quaternion Quat(string n)
        {
            var v = Get(n);
            return v is Quaternion q ? q : new Quaternion(0, 0, 0, 1);
        }
    }
}
