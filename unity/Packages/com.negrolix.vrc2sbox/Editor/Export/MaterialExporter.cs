using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VRC2Sbox.Exporter.Poiyomi;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// Converts Unity materials to s&amp;box .vmat files.
    /// Mapping per shader family: Standard, Standard (Specular setup), Autodesk Interactive, Unlit,
    /// Legacy, Mobile, VRChat/Mobile, Poiyomi, lilToon, UTS, Silent, URP, REDSIM Light Volume PBR, plus a generic
    /// fallback mapping. Target shader: shaders/vrc2sbox/vrc2sbox_lit.shader (same parameters as complex.shader, plus
    /// Light Volumes) when ExportSettings.useVrc2SboxShaders is on, else shaders/complex.shader. Poiyomi materials use
    /// shaders/vrc2sbox/vrc2sbox_poiyomi.shader (Extensions/Poiyomi) when that setting is on.
    /// </summary>
    internal sealed class MaterialExporter
    {
        enum Profile { Standard, StandardSpecular, Autodesk, Unlit, Legacy, Mobile, VrcMobile, Poiyomi, LilToon, Uts, Silent, Urp, LightVolumesPbr, Generic }

        const string ComplexShader = "shaders/complex.shader";
        const string Vrc2SboxLitShader = "shaders/vrc2sbox/vrc2sbox_lit.shader";

        enum Blend { Opaque, Cutout, Translucent }

        static readonly string[] AlbedoProps = { "_MainTex", "_BaseMap", "_BaseColorMap", "_MainTexture", "_Albedo", "_AlbedoMap", "_Diffuse", "_DiffuseMap", "_BaseTexture", "_Tex" };
        static readonly string[] ColorProps = { "_Color", "_BaseColor", "_MainColor", "_TintColor", "_Tint", "_AlbedoColor" };
        static readonly string[] NormalProps = { "_BumpMap", "_NormalMap", "_Normal", "_NormalTex", "_BumpTex" };
        static readonly string[] EmissionTexProps = { "_EmissionMap", "_Emissive_Tex", "_EmissiveMap", "_EmissionTex", "_EmissiveTex" };
        static readonly string[] EmissionColorProps = { "_EmissionColor", "_Emissive_Color", "_EmissiveColor" };
        static readonly string[] OcclusionProps = { "_OcclusionMap", "_AOMap", "_OcclusionTex" };
        static readonly string[] MetalTexProps = { "_MetallicGlossMap", "_MetallicMap", "_MetallicTex" };
        static readonly string[] CutoffProps = { "_Cutoff", "_AlphaCutoff", "_Clip" };

        readonly ExportContext ctx;
        readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        readonly HashSet<string> usedNames = new HashSet<string>();
        string defaultPath;

        public MaterialExporter(ExportContext ctx)
        {
            this.ctx = ctx;
        }

        bool UseVrc2SboxShaders => ctx.Settings != null && ctx.Settings.useVrc2SboxShaders;

        /// <summary>PBR shader of the mapped (non-Poiyomi) materials: vrc2sbox_lit (Light Volumes) or complex.</summary>
        string LitShader => UseVrc2SboxShaders ? Vrc2SboxLitShader : ComplexShader;

        // ------------------------------------------------------------------ API

        /// <summary>Exports a material and returns the .vmat resource path (never null: falls back to the default).</summary>
        public string Export(Material m)
        {
            if (m == null) return Default();
            string key = NameUtil.ObjectKey(m);
            string cached;
            if (cache.TryGetValue(key, out cached)) return cached;
            string res;
            try
            {
                res = ExportInternal(m);
            }
            catch (Exception e)
            {
                ctx.Report.Warn("Material '" + m.name + "': failed (" + e.Message + "), using the default material.");
                res = Default();
            }
            cache[key] = res;
            return res;
        }

        /// <summary>Default white material (empty slots).</summary>
        public string Default()
        {
            if (defaultPath != null) return defaultPath;
            string name = NameUtil.Unique(usedNames, "vrc2sbox_default");
            var sb = Begin("(default)", "-", LitShader);
            Line(sb, "TextureColor", ctx.Textures.White());
            Line(sb, "g_vColorTint", Vec(1, 1, 1, 0));
            Line(sb, "TextureRoughness", ctx.Textures.Solid("rough", Gray(0.8f)));
            sb.AppendLine("}");
            defaultPath = Write(name, sb);
            return defaultPath;
        }

        /// <summary>Base name of the .vmat (used as the "usemtl" name in OBJ files).</summary>
        public static string BaseName(string vmatRes)
        {
            if (string.IsNullOrEmpty(vmatRes)) return "default";
            int slash = vmatRes.LastIndexOf('/');
            string f = slash >= 0 ? vmatRes.Substring(slash + 1) : vmatRes;
            return f.EndsWith(".vmat", StringComparison.OrdinalIgnoreCase) ? f.Substring(0, f.Length - 5) : f;
        }

        // ------------------------------------------------------------------ Detection

        static Profile Detect(string shaderName)
        {
            string n = (shaderName ?? "").ToLowerInvariant();
            if (n.Contains("autodesk interactive")) return Profile.Autodesk;
            if (n == "standard (specular setup)") return Profile.StandardSpecular;
            if (n == "standard" || n == "standard (roughness setup)") return Profile.Standard;
            // REDSIM VRC Light Volumes ASE samples: "Light Volume Samples/Light Volume PBR[ Cutout| Transparent]"
            if ((n.StartsWith("light volume samples/") || n.StartsWith("light volumes/")) && n.Contains("pbr")) return Profile.LightVolumesPbr;
            if (n.Contains("poiyomi")) return Profile.Poiyomi;
            if (n.Contains("liltoon") || n.StartsWith("_lil/") || n.Contains("/lil")) return Profile.LilToon;
            if (n.Contains("unitychantoonshader") || n.Contains("toon_doubleshade") || n.Contains("uts2")) return Profile.Uts;
            if (n.Contains("silent")) return Profile.Silent;
            if (n.StartsWith("vrchat/mobile")) return n.Contains("toon") ? Profile.Silent : (n.Contains("unlit") ? Profile.Unlit : Profile.VrcMobile);
            if (n.StartsWith("mobile/")) return n.Contains("unlit") ? Profile.Unlit : Profile.Mobile;
            if (n.StartsWith("legacy shaders/")) return Profile.Legacy;
            if (n.StartsWith("universal render pipeline/") || n.StartsWith("hdrp/")) return n.Contains("unlit") ? Profile.Unlit : Profile.Urp;
            if (n.StartsWith("unlit/") || n.Contains("/unlit") || n.Contains("unlit")) return Profile.Unlit;
            return Profile.Generic;
        }

        static bool IsToon(Profile p)
        {
            return p == Profile.Poiyomi || p == Profile.LilToon || p == Profile.Uts || p == Profile.Silent;
        }

        static Blend DetectBlend(Material m, Profile p)
        {
            string shaderName = m.shader != null ? m.shader.name.ToLowerInvariant() : "";

            if ((p == Profile.Standard || p == Profile.StandardSpecular || p == Profile.Autodesk || p == Profile.VrcMobile) && HasNumber(m, "_Mode"))
            {
                int mode = Mathf.RoundToInt(GetNumber(m, "_Mode", 0));
                if (mode == 1) return Blend.Cutout;
                if (mode >= 2) return Blend.Translucent;
                return Blend.Opaque;
            }

            if (m.IsKeywordEnabled("_ALPHATEST_ON")) return Blend.Cutout;
            if (m.IsKeywordEnabled("_ALPHABLEND_ON") || m.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON")) return Blend.Translucent;

            string rt = m.GetTag("RenderType", true, "");
            if (rt == "TransparentCutout") return Blend.Cutout;
            if (rt == "Transparent" || rt == "Fade") return Blend.Translucent;

            int q = m.renderQueue;
            if (q >= 2900) return Blend.Translucent;
            if (q >= 2450) return Blend.Cutout;

            if (shaderName.Contains("cutout")) return Blend.Cutout;
            if (shaderName.Contains("transparent") || shaderName.Contains("fade")) return Blend.Translucent;
            return Blend.Opaque;
        }

        // ------------------------------------------------------------------ Property access (tolerant)

        static int PropIndex(Material m, string name)
        {
            if (m == null || m.shader == null || !m.HasProperty(name)) return -1;
            try
            {
                return m.shader.FindPropertyIndex(name);
            }
            catch (Exception)
            {
                return -1;
            }
        }

        static Texture GetTex(Material m, string name)
        {
            int i = PropIndex(m, name);
            if (i < 0) return null;
            if (m.shader.GetPropertyType(i) != ShaderPropertyType.Texture) return null;
            try
            {
                return m.GetTexture(name);
            }
            catch (Exception)
            {
                return null;
            }
        }

        static Texture FirstTex(Material m, string[] props, out string usedProp)
        {
            usedProp = null;
            foreach (var p in props)
            {
                var t = GetTex(m, p);
                if (t != null)
                {
                    usedProp = p;
                    return t;
                }
            }
            return null;
        }

        static bool TryColor(Material m, string[] props, out Color c)
        {
            c = Color.white;
            foreach (var p in props)
            {
                int i = PropIndex(m, p);
                if (i < 0) continue;
                var t = m.shader.GetPropertyType(i);
                if (t == ShaderPropertyType.Color || t == ShaderPropertyType.Vector)
                {
                    c = m.GetColor(p);
                    return true;
                }
            }
            return false;
        }

        static bool HasNumber(Material m, string name)
        {
            int i = PropIndex(m, name);
            if (i < 0) return false;
            var t = m.shader.GetPropertyType(i);
            return t == ShaderPropertyType.Float || t == ShaderPropertyType.Range || t.ToString() == "Int";
        }

        static float GetNumber(Material m, string name, float def)
        {
            int i = PropIndex(m, name);
            if (i < 0) return def;
            var t = m.shader.GetPropertyType(i);
            try
            {
                if (t == ShaderPropertyType.Float || t == ShaderPropertyType.Range) return m.GetFloat(name);
                if (t.ToString() == "Int") return m.GetInteger(name);
            }
            catch (Exception)
            {
                // ignore
            }
            return def;
        }

        static float FirstNumber(Material m, float def, params string[] names)
        {
            foreach (var n in names)
                if (HasNumber(m, n)) return GetNumber(m, n, def);
            return def;
        }

        /// <summary>Generic fallback: first 2D texture whose name suggests the base color.</summary>
        static Texture GuessAlbedo(Material m, out string usedProp)
        {
            usedProp = null;
            if (m.shader == null) return null;
            Texture best = null;
            int bestScore = -1;
            int count = m.shader.GetPropertyCount();
            for (int i = 0; i < count; i++)
            {
                if (m.shader.GetPropertyType(i) != ShaderPropertyType.Texture) continue;
                if (m.shader.GetPropertyTextureDimension(i) != TextureDimension.Tex2D) continue;
                string n = m.shader.GetPropertyName(i);
                Texture t;
                try
                {
                    t = m.GetTexture(n);
                }
                catch (Exception)
                {
                    continue;
                }
                if (t == null) continue;
                string l = n.ToLowerInvariant();
                if (l.Contains("bump") || l.Contains("normal") || l.Contains("mask") || l.Contains("emiss") || l.Contains("noise") ||
                    l.Contains("ramp") || l.Contains("matcap") || l.Contains("detail") || l.Contains("occlusion") || l.Contains("metal") || l.Contains("gloss"))
                    continue;
                int score = 1;
                if (l.Contains("main") || l.Contains("albedo") || l.Contains("base") || l.Contains("diffuse") || l.Contains("color")) score = 2;
                if (score > bestScore)
                {
                    best = t;
                    bestScore = score;
                    usedProp = n;
                }
            }
            return best;
        }

        // ------------------------------------------------------------------ Export

        string ExportInternal(Material m)
        {
            string shaderName = m.shader != null ? m.shader.name : "<none>";
            var profile = Detect(shaderName);
            var blend = DetectBlend(m, profile);
            string name = NameUtil.Unique(usedNames, NameUtil.Sanitize(m.name));

            if (profile == Profile.Poiyomi && UseVrc2SboxShaders)
                return ExportPoiyomi(m, shaderName, name);

            if (profile == Profile.Generic)
                ctx.Report.InfoOnce("shader:" + shaderName, "Shader '" + shaderName + "': generic mapping (main texture + color).");
            if (IsToon(profile))
                ctx.Report.InfoOnce("toon:" + shaderName, "Toon shader '" + shaderName + "': approximated as PBR in s&box (no toon shading).");

            // Base color
            string albedoProp;
            Texture albedo = FirstTex(m, AlbedoProps, out albedoProp);
            if (albedo == null && profile == Profile.Generic) albedo = GuessAlbedo(m, out albedoProp);
            Color color;
            if (!TryColor(m, ColorProps, out color)) color = Color.white;
            if (profile == Profile.Poiyomi || profile == Profile.LilToon || profile == Profile.Uts)
            {
                Color c2;
                if (color == Color.white && TryColor(m, new[] { "_BaseColor", "_MainColor" }, out c2)) color = c2;
            }

            string albedoPath = albedo != null ? ctx.Textures.Export(albedo, false) : null;
            if (albedoPath == null) albedoPath = ctx.Textures.White();

            var sb = Begin(m.name, shaderName, LitShader);
            sb.AppendLine("\t//---- Color ----");
            Line(sb, "TextureColor", albedoPath);
            Line(sb, "g_vColorTint", Vec(color.r, color.g, color.b, 0f));

            // UV: tiling / offset of the main texture, with v' = 1 - v
            if (albedoProp != null)
            {
                Vector2 st = Vector2.one, off = Vector2.zero;
                try
                {
                    st = m.GetTextureScale(albedoProp);
                    off = m.GetTextureOffset(albedoProp);
                }
                catch (Exception)
                {
                    // no _ST
                }
                if (st != Vector2.one || off != Vector2.zero)
                {
                    Line(sb, "g_vTexCoordScale", "[" + NameUtil.F3(st.x) + " " + NameUtil.F3(st.y) + "]");
                    Line(sb, "g_vTexCoordOffset", "[" + NameUtil.F3(off.x) + " " + NameUtil.F3(1f - st.y - off.y) + "]");
                }
            }

            // Transparency
            if (blend == Blend.Cutout)
            {
                sb.AppendLine();
                sb.AppendLine("\t//---- Alpha test ----");
                Line(sb, "F_ALPHA_TEST", 1);
                Line(sb, "g_flAlphaTestReference", NameUtil.F3(FirstNumber(m, 0.5f, CutoffProps)));
            }
            else if (blend == Blend.Translucent)
            {
                sb.AppendLine();
                sb.AppendLine("\t//---- Translucent ----");
                Line(sb, "F_TRANSLUCENT", 1);
                Line(sb, "g_flOpacityScale", NameUtil.F3(color.a));
            }

            // Double-sided
            float cull = FirstNumber(m, 2f, "_Cull", "_CullMode", "_Culling");
            if (Mathf.RoundToInt(cull) == 0) Line(sb, "F_RENDER_BACKFACES", 1);

            // Normal map
            string normalProp;
            Texture normal = profile == Profile.Unlit ? null : FirstTex(m, NormalProps, out normalProp);
            if (normal != null)
            {
                string np = ctx.Textures.Export(normal, true);
                if (np != null)
                {
                    sb.AppendLine();
                    sb.AppendLine("\t//---- Normal ----");
                    Line(sb, "TextureNormal", np);
                }
            }

            // Metalness / roughness
            WritePbr(sb, m, profile, albedo, name);

            // Occlusion
            string aoProp;
            Texture ao = FirstTex(m, OcclusionProps, out aoProp);
            if (profile == Profile.LightVolumesPbr)
            {
                // "Metal AO Smoothness" map: AO = lerp(1, G, _OcclusionStrength)
                ao = null;
                Texture packed = GetTex(m, "_MetallicGlossMap");
                if (packed != null)
                {
                    string aop = ChannelMap(packed, 1, 1f, false, name + "_ao", FirstNumber(m, 1f, "_OcclusionStrength"));
                    if (aop != null) Line(sb, "TextureAmbientOcclusion", aop);
                }
            }
            if (ao != null && profile != Profile.Unlit)
            {
                string aop = ctx.Textures.Export(ao, false);
                if (aop != null) Line(sb, "TextureAmbientOcclusion", aop);
            }

            // Emission
            WriteEmission(sb, m, profile, albedoPath, color);

            sb.AppendLine("}");
            if (profile == Profile.Unlit)
                ctx.Report.InfoOnce("unlit", "Unlit materials are approximated with the lit shader + self-illumination (F_SELF_ILLUM).");
            return Write(name, sb);
        }

        void WritePbr(StringBuilder sb, Material m, Profile p, Texture albedo, string matName)
        {
            Texture metalTex = null;
            float metalConst = 0f;
            Texture smoothTex = null;
            int smoothChannel = 3;
            float smoothScale = 1f;
            float smoothConst = 0.2f;
            bool roughDirect = false; // the source is already a roughness value (Autodesk Interactive)
            string dummy;

            switch (p)
            {
                case Profile.Standard:
                case Profile.VrcMobile:
                {
                    metalTex = FirstTex(m, MetalTexProps, out dummy);
                    metalConst = FirstNumber(m, 0f, "_Metallic");
                    int channel = Mathf.RoundToInt(FirstNumber(m, 0f, "_SmoothnessTextureChannel"));
                    float glossScale = FirstNumber(m, 1f, "_GlossMapScale");
                    if (channel == 1 && albedo != null)
                    {
                        smoothTex = albedo;
                        smoothScale = glossScale;
                    }
                    else if (metalTex != null)
                    {
                        smoothTex = metalTex;
                        smoothScale = glossScale;
                    }
                    smoothConst = FirstNumber(m, 0.5f, "_Glossiness", "_Smoothness");
                    break;
                }
                case Profile.StandardSpecular:
                {
                    var spec = GetTex(m, "_SpecGlossMap");
                    int channel = Mathf.RoundToInt(FirstNumber(m, 0f, "_SmoothnessTextureChannel"));
                    float glossScale = FirstNumber(m, 1f, "_GlossMapScale");
                    if (channel == 1 && albedo != null)
                    {
                        smoothTex = albedo;
                        smoothScale = glossScale;
                    }
                    else if (spec != null)
                    {
                        smoothTex = spec;
                        smoothScale = glossScale;
                    }
                    smoothConst = FirstNumber(m, 0.5f, "_Glossiness");
                    ctx.Report.InfoOnce("specsetup", "Standard (Specular setup): the specular color is ignored (s&box uses a metalness workflow).");
                    break;
                }
                case Profile.Autodesk:
                {
                    metalTex = FirstTex(m, MetalTexProps, out dummy);
                    metalConst = FirstNumber(m, 0f, "_Metallic");
                    smoothTex = GetTex(m, "_SpecGlossMap");
                    smoothChannel = 0;
                    roughDirect = true;
                    smoothConst = FirstNumber(m, 0.5f, "_Glossiness"); // "Roughness" in this shader
                    break;
                }
                case Profile.Urp:
                case Profile.Generic:
                case Profile.Legacy:
                case Profile.Mobile:
                {
                    metalTex = FirstTex(m, MetalTexProps, out dummy);
                    metalConst = FirstNumber(m, 0f, "_Metallic");
                    bool hasSmooth = HasNumber(m, "_Smoothness") || HasNumber(m, "_Glossiness");
                    smoothConst = hasSmooth ? FirstNumber(m, 0.2f, "_Smoothness", "_Glossiness") : 0.2f;
                    if (metalTex != null)
                    {
                        smoothTex = metalTex;
                        smoothScale = hasSmooth ? smoothConst : FirstNumber(m, 1f, "_GlossMapScale");
                    }
                    break;
                }
                case Profile.LightVolumesPbr:
                {
                    // R = metallic * _Metallic, A = smoothness * _Glossiness (G = AO, handled with the occlusion)
                    metalTex = GetTex(m, "_MetallicGlossMap");
                    metalConst = FirstNumber(m, 0f, "_Metallic");
                    smoothConst = FirstNumber(m, 1f, "_Glossiness");
                    if (metalTex != null)
                    {
                        smoothTex = metalTex;
                        smoothScale = smoothConst;
                    }
                    break;
                }
                case Profile.Unlit:
                    smoothConst = 0f;
                    break;
                default: // toon
                    smoothConst = 0.1f;
                    break;
            }

            sb.AppendLine();
            sb.AppendLine("\t//---- Roughness / metalness ----");

            string roughPath = null;
            if (smoothTex != null)
                roughPath = ChannelMap(smoothTex, smoothChannel, smoothScale, !roughDirect, matName + "_rough");
            if (roughPath == null)
            {
                float rough = roughDirect ? smoothConst : 1f - smoothConst;
                roughPath = ctx.Textures.Solid("rough", Gray(rough));
            }
            Line(sb, "TextureRoughness", roughPath);

            string metalPath = null;
            if (metalTex != null)
                metalPath = ChannelMap(metalTex, 0, p == Profile.LightVolumesPbr ? metalConst : 1f, false, matName + "_metal");
            else if (metalConst > 0.001f)
                metalPath = ctx.Textures.Solid("metal", Gray(metalConst));
            if (metalPath != null)
            {
                Line(sb, "F_METALNESS_TEXTURE", 1);
                Line(sb, "TextureMetalness", metalPath);
            }
        }

        void WriteEmission(StringBuilder sb, Material m, Profile p, string albedoPath, Color baseColor)
        {
            if (p == Profile.Unlit)
            {
                sb.AppendLine();
                sb.AppendLine("\t//---- Self-illumination (Unlit approximation) ----");
                Line(sb, "F_SELF_ILLUM", 1);
                Line(sb, "TextureSelfIllumMask", albedoPath);
                Line(sb, "g_vSelfIllumTint", Vec(baseColor.r, baseColor.g, baseColor.b, 0f));
                Line(sb, "g_flSelfIllumScale", NameUtil.F3(1f));
                return;
            }

            bool enabled;
            switch (p)
            {
                case Profile.Standard:
                case Profile.StandardSpecular:
                case Profile.Autodesk:
                case Profile.VrcMobile:
                    enabled = m.IsKeywordEnabled("_EMISSION");
                    break;
                case Profile.Poiyomi:
                    enabled = !HasNumber(m, "_EnableEmission") || GetNumber(m, "_EnableEmission", 0f) > 0.5f;
                    break;
                case Profile.LilToon:
                    enabled = !HasNumber(m, "_UseEmission") || GetNumber(m, "_UseEmission", 0f) > 0.5f;
                    break;
                default:
                    enabled = true;
                    break;
            }
            if (!enabled) return;

            Color ec;
            if (!TryColor(m, EmissionColorProps, out ec)) return;
            float strength = FirstNumber(m, 1f, "_EmissionStrength");
            ec *= strength;
            float maxc = Mathf.Max(ec.r, Mathf.Max(ec.g, ec.b));
            if (maxc <= 0.001f) return;

            string texProp;
            Texture et = FirstTex(m, EmissionTexProps, out texProp);
            string maskPath = et != null ? ctx.Textures.Export(et, false) : null;
            if (maskPath == null) maskPath = ctx.Textures.White();

            float scale = 1f;
            if (maxc > 1f)
            {
                scale = maxc;
                ec /= maxc;
            }

            sb.AppendLine();
            sb.AppendLine("\t//---- Self-illumination ----");
            Line(sb, "F_SELF_ILLUM", 1);
            Line(sb, "TextureSelfIllumMask", maskPath);
            Line(sb, "g_vSelfIllumTint", Vec(ec.r, ec.g, ec.b, 0f));
            Line(sb, "g_flSelfIllumScale", NameUtil.F3(scale));
        }

        /// <summary>
        /// Extracts one texture channel as grayscale (optional 1-v inversion) and writes it as PNG.
        /// lerpFromWhite &lt; 1 blends the result towards white (AO strength): v = lerp(1, v, lerpFromWhite).
        /// </summary>
        string ChannelMap(Texture tex, int channel, float scale, bool invert, string name, float lerpFromWhite = 1f)
        {
            Color32[] px;
            int w, h;
            if (!ctx.Textures.TryReadRaw(tex, out px, out w, out h)) return null;
            var outPx = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                byte b = channel == 0 ? c.r : channel == 1 ? c.g : channel == 2 ? c.b : c.a;
                float v = Mathf.Clamp01(b / 255f * scale);
                if (invert) v = 1f - v;
                if (lerpFromWhite < 1f) v = 1f + (v - 1f) * lerpFromWhite;
                byte o = TextureExporter.ToByte(v);
                outPx[i] = new Color32(o, o, o, 255);
            }
            return ctx.Textures.WriteGenerated(name, outPx, w, h);
        }

        // ------------------------------------------------------------------ Poiyomi

        /// <summary>Poiyomi Toon / Pro -> shaders/vrc2sbox/vrc2sbox_poiyomi.shader (Extensions/Poiyomi, SPEC §9.7).</summary>
        string ExportPoiyomi(Material m, string shaderName, string name)
        {
            var res = PoiyomiExport.Map(ctx, m, name);
            var sb = Begin(m.name, shaderName, PoiyomiMapper.ShaderPath);
            if (res.Locked) sb.AppendLine("\t// Locked Poiyomi shader: values read from the material properties.");
            foreach (var line in res.Lines) sb.AppendLine(line);
            sb.AppendLine("}");
            ctx.Report.InfoOnce("poiyomi", "Poiyomi materials use shaders/vrc2sbox/vrc2sbox_poiyomi.shader (toon lighting, matcap, rim, emission, AudioLink, Light Volumes).");
            return Write(name, sb);
        }

        // ------------------------------------------------------------------ Terrain

        /// <summary>Terrain material: first layer (TerrainLayer) only, tiling preserved.</summary>
        public string ExportTerrain(Terrain terrain)
        {
            var td = terrain != null ? terrain.terrainData : null;
            if (td == null) return Default();
            string key = "terrain:" + NameUtil.ObjectKey(td);
            string cached;
            if (cache.TryGetValue(key, out cached)) return cached;

            string res;
            var layers = td.terrainLayers;
            if (layers == null || layers.Length == 0 || layers[0] == null)
            {
                res = terrain.materialTemplate != null ? Export(terrain.materialTemplate) : Default();
            }
            else
            {
                var layer = layers[0];
                if (layers.Length > 1)
                    ctx.Report.Obj(terrain.gameObject, "terrain: only the first layer (" + layer.name + ") of " + layers.Length + " is exported.");
                string name = NameUtil.Unique(usedNames, NameUtil.Sanitize("terrain_" + td.name));
                var sb = Begin(td.name + " (terrain)", "TerrainLayer", LitShader);
                string albedo = layer.diffuseTexture != null ? ctx.Textures.Export(layer.diffuseTexture, false) : null;
                Line(sb, "TextureColor", albedo ?? ctx.Textures.White());
                Line(sb, "g_vColorTint", Vec(1, 1, 1, 0));
                Vector3 size = td.size;
                Vector2 tile = layer.tileSize;
                float sx = tile.x > 0.0001f ? size.x / tile.x : 1f;
                float sy = tile.y > 0.0001f ? size.z / tile.y : 1f;
                float ox = tile.x > 0.0001f ? layer.tileOffset.x / tile.x : 0f;
                float oy = tile.y > 0.0001f ? layer.tileOffset.y / tile.y : 0f;
                Line(sb, "g_vTexCoordScale", "[" + NameUtil.F3(sx) + " " + NameUtil.F3(sy) + "]");
                Line(sb, "g_vTexCoordOffset", "[" + NameUtil.F3(ox) + " " + NameUtil.F3(1f - sy - oy) + "]");
                if (layer.normalMapTexture != null)
                {
                    string n = ctx.Textures.Export(layer.normalMapTexture, true);
                    if (n != null) Line(sb, "TextureNormal", n);
                }
                Line(sb, "TextureRoughness", ctx.Textures.Solid("rough", Gray(1f - layer.smoothness)));
                if (layer.metallic > 0.001f)
                {
                    Line(sb, "F_METALNESS_TEXTURE", 1);
                    Line(sb, "TextureMetalness", ctx.Textures.Solid("metal", Gray(layer.metallic)));
                }
                sb.AppendLine("}");
                res = Write(name, sb);
            }
            cache[key] = res;
            return res;
        }

        // ------------------------------------------------------------------ Skybox

        /// <summary>Best-effort skybox (shaders/sky.shader). Returns null if it cannot be converted.</summary>
        public string ExportSky(Material sky)
        {
            if (sky == null) return null;
            string shaderName = sky.shader != null ? sky.shader.name : "";
            string n = shaderName.ToLowerInvariant();
            string texPath = null;
            try
            {
                if (n.Contains("procedural"))
                {
                    ctx.Report.Info("Procedural skybox '" + sky.name + "': not converted, use the default s&box sky.");
                    return null;
                }
                if (n.Contains("6 sided"))
                {
                    ctx.Report.Warn("6-sided skybox '" + sky.name + "': not supported (convert it to Panoramic/Cubemap).");
                    return null;
                }
                Texture t = GetTex(sky, "_MainTex") ?? GetTex(sky, "_Tex") ?? GetTex(sky, "_Cubemap");
                if (t == null)
                {
                    ctx.Report.Warn("Skybox '" + sky.name + "' (" + shaderName + "): no texture found.");
                    return null;
                }
                if (t.dimension == TextureDimension.Tex2D) texPath = ctx.Textures.Export(t, false);
                else texPath = ctx.Textures.CopySourceFile(t);
                if (texPath == null)
                {
                    ctx.Report.Warn("Skybox '" + sky.name + "': texture '" + t.name + "' cannot be exported (cubemap whose source is not png/jpg/tga).");
                    return null;
                }
            }
            catch (Exception e)
            {
                ctx.Report.Warn("Skybox '" + sky.name + "': failed (" + e.Message + ").");
                return null;
            }

            string name = NameUtil.Unique(usedNames, NameUtil.Sanitize("sky_" + sky.name));
            var sb = Begin(sky.name, shaderName, "shaders/sky.shader");
            sb.AppendLine("\t// Best effort: equirectangular texture. If the sky looks wrong, convert the image");
            sb.AppendLine("\t// to a cubemap (.vtex) in the s&box editor and reassign it here.");
            Line(sb, "SkyTexture", texPath);
            Color tint;
            if (TryColor(sky, new[] { "_Tint", "_SkyTint" }, out tint))
                sb.AppendLine("\t// Unity tint: " + Vec(tint.r, tint.g, tint.b, 0f) + "  Exposure: " + NameUtil.F3(FirstNumber(sky, 1f, "_Exposure")));
            sb.AppendLine("}");
            ctx.Report.Info("Skybox '" + sky.name + "' converted (best effort): " + texPath);
            return Write(name, sb);
        }

        // ------------------------------------------------------------------ vmat writing

        static StringBuilder Begin(string matName, string shaderName, string sboxShader)
        {
            var sb = new StringBuilder();
            sb.AppendLine("// Generated by VRC2Sbox from Unity material \"" + Clean(matName) + "\" (shader \"" + Clean(shaderName) + "\")");
            sb.AppendLine();
            sb.AppendLine("Layer0");
            sb.AppendLine("{");
            sb.AppendLine("\tshader \"" + sboxShader + "\"");
            sb.AppendLine();
            return sb;
        }

        static string Clean(string s)
        {
            return (s ?? "").Replace("\"", "'").Replace("\n", " ").Replace("\r", " ");
        }

        static void Line(StringBuilder sb, string key, string value)
        {
            sb.Append('\t').Append(key).Append(" \"").Append(value).AppendLine("\"");
        }

        static void Line(StringBuilder sb, string key, int value)
        {
            sb.Append('\t').Append(key).Append(' ').AppendLine(value.ToString(CultureInfo.InvariantCulture));
        }

        static string Vec(float r, float g, float b, float a)
        {
            return "[" + NameUtil.F6(r) + " " + NameUtil.F6(g) + " " + NameUtil.F6(b) + " " + NameUtil.F6(a) + "]";
        }

        static Color32 Gray(float v)
        {
            byte b = TextureExporter.ToByte(Mathf.Clamp01(v));
            return new Color32(b, b, b, 255);
        }

        string Write(string name, StringBuilder sb)
        {
            string file = name + ".vmat";
            ctx.WriteText(ctx.Abs("materials", file), sb.ToString());
            ctx.Report.Materials++;
            return ctx.Res("materials", file);
        }
    }
}
