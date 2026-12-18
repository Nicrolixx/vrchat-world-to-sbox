using System;
using System.Collections.Generic;
using System.Globalization;

namespace VRC2Sbox.Exporter.Poiyomi
{
    /// <summary>Read access to a material's properties (Unity material, or a dictionary in tests).</summary>
    internal interface IPoiMaterial
    {
        string Name { get; }
        string ShaderName { get; }
        int RenderQueue { get; }
        /// <summary>"RenderType" tag ("" if none).</summary>
        string RenderType { get; }
        /// <summary>True if the material has this property (float, color, vector or texture).</summary>
        bool Has(string prop);
        float Float(string prop, float def);
        /// <summary>Color / vector property as 4 floats (colors as stored by Unity, i.e. gamma), or null.</summary>
        float[] Vector(string prop);
        /// <summary>Opaque texture handle, or null when unset.</summary>
        object Texture(string prop);
        /// <summary>Tiling / offset of a texture property: [scaleX, scaleY, offsetX, offsetY].</summary>
        float[] TextureST(string prop);
        bool Keyword(string keyword);
    }

    /// <summary>Texture export used by the mapper. Every method returns an s&amp;box resource path, or null on failure.</summary>
    internal interface IPoiTextures
    {
        /// <summary>Color image (sRGB), alpha kept.</summary>
        string Color(object tex);
        /// <summary>Normal map (unpacked to a regular RGB normal map).</summary>
        string Normal(object tex);
        /// <summary>Grayscale map from one channel (0..3): v = clamp(c * scale), then 1 - v if invert.</summary>
        string Channel(object tex, int channel, float scale, bool invert, string name);
        /// <summary>4x4 solid gray texture.</summary>
        string Gray(float v);
    }

    internal sealed class PoiyomiResult
    {
        /// <summary>vmat body lines (inside Layer0, after the shader line).</summary>
        public readonly List<string> Lines = new List<string>();
        /// <summary>Enabled Poiyomi features that are not converted.</summary>
        public readonly List<string> Unsupported = new List<string>();
        /// <summary>Approximations worth reporting.</summary>
        public readonly List<string> Notes = new List<string>();
        public bool Locked;
        public bool UsesAudioLink;
    }

    /// <summary>
    /// Maps Poiyomi Toon / Pro material properties (7.x - 10.x, locked or not) to shaders/vrc2sbox/vrc2sbox_poiyomi.shader
    /// parameters. See SPEC §9.7 for the table. Pure logic: no Unity dependency (unit-testable).
    /// </summary>
    internal static class PoiyomiMapper
    {
        public const string ShaderPath = "shaders/vrc2sbox/vrc2sbox_poiyomi.shader";

        public static bool IsPoiyomi(string shaderName)
        {
            return (shaderName ?? "").IndexOf("poiyomi", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Thry's locked (optimized) shaders: "Hidden/Locked/.poiyomi/Poiyomi Toon/&lt;guid&gt;".</summary>
        public static bool IsLocked(string shaderName)
        {
            string n = (shaderName ?? "").ToLowerInvariant();
            return n.StartsWith("hidden/locked/") || n.Contains("/locked/");
        }

        // Unsupported feature toggles: property -> label.
        static readonly string[][] UnsupportedToggles =
        {
            new[] { "_EnableDissolve", "dissolve" },
            new[] { "_GlitterEnable", "glitter" },
            new[] { "_EnableFlipbook", "flipbook" },
            new[] { "_PoiParallax", "parallax" },
            new[] { "_PoiInternalParallax", "internal parallax" },
            new[] { "_SubsurfaceScattering", "subsurface scattering" },
            new[] { "_BacklightEnabled", "backlight" },
            new[] { "_EnableEnvironmentalRim", "environmental rim" },
            new[] { "_CubeMapEnabled", "cubemap" },
            new[] { "_EnableRim2Lighting", "rim lighting 1" },
            new[] { "_Matcap2Enable", "matcap 1" },
            new[] { "_Matcap3Enable", "matcap 2" },
            new[] { "_Matcap4Enable", "matcap 3" },
            new[] { "_DecalEnabled1", "decal 1" },
            new[] { "_DecalEnabled2", "decal 2" },
            new[] { "_DecalEnabled3", "decal 3" },
            new[] { "_VertexManipulationsEnabled", "vertex options" },
            new[] { "_VertexGlitchingEnabled", "vertex glitching" },
            new[] { "_VertexLookAtEnabled", "vertex look-at" },
            new[] { "_EnableTouchGlow", "depth / touch glow" },
            new[] { "_EnableDepthRimLighting", "depth rim lighting" },
            new[] { "_LTCGIEnabled", "LTCGI" },
            new[] { "_VideoEffectsEnable", "video effects" },
            new[] { "_EnablePathing", "pathing" },
            new[] { "_EnableTruchet", "truchet" },
            new[] { "_VoronoiEnabled", "voronoi" },
            new[] { "_EnableAniso", "anisotropic specular" },
            new[] { "_GGXAnisotropics", "GGX anisotropics" },
            new[] { "_ClearCoatBRDF", "clear coat" },
            new[] { "_StylizedSpecular", "stylized specular" },
            new[] { "_BackFaceEnabled", "back face texture" },
            new[] { "_EnableMirrorOptions", "mirror options" },
            new[] { "_BlackLightMaskingEnabled", "black light masking" },
            new[] { "_EnableDepthBulge", "depth bulge" },
            new[] { "_EnableBentNormal", "bent normals" },
            new[] { "_UseBump2ndMap", "second normal map" },
            new[] { "_PostProcess", "post-processing (color grading)" },
            new[] { "_EnableDistortion", "UV distortion" },
            new[] { "_RGBMaskEnabled", "RGBA masking" },
            new[] { "_GlobalMaskTexturesEnable", "global masks" },
            new[] { "_EnableUDIMDiscardOptions", "UDIM discard" },
            new[] { "_EnableALDecal", "AudioLink decal" },
            new[] { "_EnableVolumeColor", "AudioLink volume color" },
            new[] { "_PoiSkinEnabled", "skin shading" },
            new[] { "_MainHueShiftToggle", "main hue shift" },
        };

        // Textures whose UV channel / mode is checked (only UV0 is converted).
        static readonly string[][] UvChecks =
        {
            new[] { "_MainTex", "_MainTexUV" },
            new[] { "_BumpMap", "_BumpMapUV" },
            new[] { "_DetailNormalMap", "_DetailNormalMapUV" },
            new[] { "_AlphaMask", "_AlphaMaskUV" },
            new[] { "_MochieMetallicMaps", "_MochieMetallicMapsUV" },
            new[] { "_EmissionMap", "_EmissionMapUV" },
            new[] { "_EmissionMask", "_EmissionMaskUV" },
            new[] { "_EmissionMap1", "_EmissionMap1UV" },
            new[] { "_MatcapMask", "_MatcapMaskUV" },
            new[] { "_DecalTexture", "_DecalTextureUV" },
        };

        sealed class Ctx
        {
            public IPoiMaterial M;
            public IPoiTextures T;
            public PoiyomiResult R;
            public string BaseName;

            public bool Has(string p) => M.Has(p);
            public float F(string p, float def) => M.Has(p) ? M.Float(p, def) : def;
            public bool On(string p) => M.Has(p) && M.Float(p, 0f) > 0.5f;
            public int I(string p, int def) => (int)Math.Round(F(p, def));

            public float[] V(string p, float x, float y, float z, float w)
            {
                var v = M.Has(p) ? M.Vector(p) : null;
                return v != null && v.Length >= 4 ? v : new[] { x, y, z, w };
            }

            public float[] ST(string p)
            {
                var st = M.Has(p) ? M.TextureST(p) : null;
                return st != null && st.Length >= 4 ? st : new[] { 1f, 1f, 0f, 0f };
            }

            public object Tex(string p) => M.Has(p) ? M.Texture(p) : null;

            // ---- vmat output
            public void Section(string title)
            {
                R.Lines.Add("");
                R.Lines.Add("\t//---- " + title + " ----");
            }

            public void Comment(string text) => R.Lines.Add("\t// " + text);
            public void Str(string key, string value) => R.Lines.Add("\t" + key + " \"" + value + "\"");
            public void Feature(string key, int value) => R.Lines.Add("\t" + key + " " + value.ToString(CultureInfo.InvariantCulture));
            public void Num(string key, float v) => Str(key, N(v));
            public void Vec2(string key, float a, float b) => Str(key, "[" + N(a) + " " + N(b) + "]");
            public void Vec4(string key, float a, float b, float c, float d) => Str(key, "[" + N(a) + " " + N(b) + " " + N(c) + " " + N(d) + "]");
            public void Vec4(string key, float[] v) => Vec4(key, v[0], v[1], v[2], v[3]);

            public void Texture(string key, string path)
            {
                if (!string.IsNullOrEmpty(path)) Str(key, path);
            }

            public void Unsupported(string what)
            {
                if (!R.Unsupported.Contains(what)) R.Unsupported.Add(what);
            }

            /// <summary>Grayscale mask from a channel (Poiyomi "Channel" + "Invert" properties).</summary>
            public string Mask(string texProp, string channelProp, int defChannel, string invertProp, string suffix)
            {
                var t = Tex(texProp);
                if (t == null) return null;
                int ch = channelProp != null ? Clamp(I(channelProp, defChannel), 0, 3) : defChannel;
                bool inv = invertProp != null && On(invertProp);
                return T.Channel(t, ch, 1f, inv, BaseName + suffix);
            }
        }

        public static string N(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) v = 0f;
            return v.ToString("0.0#####", CultureInfo.InvariantCulture);
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);

        static float Saturate(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

        public static PoiyomiResult Map(IPoiMaterial m, IPoiTextures t, string baseName)
        {
            var c = new Ctx { M = m, T = t, R = new PoiyomiResult(), BaseName = baseName };
            string shaderLower = (m.ShaderName ?? "").ToLowerInvariant();
            c.R.Locked = IsLocked(m.ShaderName);
            if (c.R.Locked) c.R.Notes.Add("locked shader: values read from the material properties");
            if (shaderLower.Contains("outline")) c.Unsupported("outlines");
            if (shaderLower.Contains("grab pass") || shaderLower.Contains("grabpass")) c.Unsupported("grab pass (refraction / blur)");
            if (shaderLower.Contains("fur")) c.Unsupported("fur");
            if (shaderLower.Contains("two pass")) c.R.Notes.Add("two pass shader: first pass only");

            bool audioLink = c.On("_EnableAudioLink") || m.Keyword("POI_AUDIOLINK");
            bool usesAL = false;

            WriteBlend(c);
            WriteMain(c);
            WriteNormal(c);
            WritePbr(c);
            WriteLighting(c);
            WriteDecal(c);
            usesAL |= WriteMatcap(c, audioLink);
            usesAL |= WriteRim(c, audioLink);
            usesAL |= WriteEmission(c, audioLink);

            if (usesAL)
            {
                c.Section("AudioLink");
                c.Feature("F_AUDIOLINK", 1);
                c.Comment("Smoothing per band (bass, low mid, high mid, treble): filtered AudioLink when > 0");
                c.Vec4("g_vALSmoothing", c.F("_AudioLinkSmoothingBass", 0f), c.F("_AudioLinkSmoothingLowMid", 0f),
                    c.F("_AudioLinkSmoothingHighMid", 0f), c.F("_AudioLinkSmoothingTreble", 0f));
            }
            c.R.UsesAudioLink = usesAL;

            foreach (var u in UnsupportedToggles)
                if (c.On(u[0])) c.Unsupported(u[1]);
            foreach (var u in UvChecks)
                if (c.Tex(u[0]) != null && c.I(u[1], 0) != 0) c.Unsupported("UV mode " + c.I(u[1], 0) + " on " + u[0] + " (UV0 used)");

            return c.R;
        }

        // ------------------------------------------------------------------ Rendering preset / cull

        static void WriteBlend(Ctx c)
        {
            // 0 opaque, 1 cutout, 2 alpha blend, 3 additive
            int blend;
            float cutoff = c.F("_Cutoff", 0.5f);
            if (c.Has("_Mode"))
            {
                int mode = c.I("_Mode", 0);
                switch (mode)
                {
                    case 0: blend = 0; break;
                    case 1: blend = 1; break;
                    case 2: blend = 2; break;
                    case 3: blend = 2; c.R.Notes.Add("Transparent (premultiplied) rendered as alpha blend"); break;
                    case 4:
                    case 5: blend = 3; break;
                    case 6:
                    case 7: blend = 2; c.Unsupported("multiplicative blending (rendered as alpha blend)"); break;
                    case 9: blend = 2; c.R.Notes.Add("TransClipping rendered as alpha blend (no clip)"); break;
                    default: blend = 0; break;
                }
            }
            else
            {
                int src = c.I("_SrcBlend", 1), dst = c.I("_DstBlend", 0);
                int q = c.M.RenderQueue;
                string rt = c.M.RenderType ?? "";
                if (dst == 1) blend = 3;
                else if (dst == 10 || rt == "Transparent" || q >= 2900) blend = 2;
                else if (rt == "TransparentCutout" || (q >= 2450 && q < 2900)) blend = 1;
                else blend = 0;
                if (src == 2 || src == 4) c.Unsupported("custom blend factors");
            }

            c.Comment("Rendering preset: " + (blend == 0 ? "opaque" : blend == 1 ? "cutout" : blend == 2 ? "transparent" : "additive"));
            if (blend == 1)
            {
                c.Feature("F_ALPHA_TEST", 1);
                c.Num("g_flAlphaTestReference", Math.Max(0.01f, Math.Min(0.99f, cutoff)));
            }
            else if (blend >= 2)
            {
                c.Feature("F_TRANSLUCENT", 1);
                if (blend == 3) c.Feature("F_ADDITIVE_BLEND", 1);
                c.Num("g_flOpacityScale", 1f);
            }

            int cull = c.I("_Cull", 2);
            if (cull == 0) c.Feature("F_RENDER_BACKFACES", 1);
            else if (cull == 1)
            {
                c.Feature("F_RENDER_BACKFACES", 1);
                c.Unsupported("front-face culling (rendered double-sided)");
            }
            if (c.On("_AlphaToCoverage") && blend != 1) c.R.Notes.Add("alpha to coverage only with the cutout preset");
        }

        // ------------------------------------------------------------------ Main color / alpha

        static void WriteMain(Ctx c)
        {
            c.Section("Main");
            var main = c.Tex("_MainTex");
            if (main != null) c.Texture("TextureColor", c.T.Color(main));
            var col = c.V("_Color", 1, 1, 1, 1);
            c.Vec4("g_vMainColor", col);
            c.Vec4("g_vMainTex_ST", c.ST("_MainTex"));
            var pan = c.V("_MainTexPan", 0, 0, 0, 0);
            if (pan[0] != 0f || pan[1] != 0f) c.Vec2("g_vMainTexPan", pan[0], pan[1]);
            if (c.Has("_ColorThemeIndex") && c.I("_ColorThemeIndex", 0) != 0) c.Unsupported("main color theme");

            float vc = c.F("_MainVertexColoring", 0f), vca = c.F("_MainUseVertexColorAlpha", 0f);
            if (vc > 0f || vca > 0f)
            {
                c.Num("g_flVertexColor", vc);
                c.Num("g_flVertexColorAlpha", vca);
                c.R.Notes.Add("vertex colors need a mesh color stream (meshes without one count as white)");
            }

            bool adjust = c.On("_MainColorAdjustToggle");
            if (adjust)
            {
                c.Num("g_flSaturation", c.F("_Saturation", 0f));
                c.Num("g_flBrightness", c.F("_MainBrightness", 0f));
                if (c.F("_MainHueShift", 0f) != 0f && c.On("_MainHueShiftToggle")) c.Unsupported("main hue shift");
            }

            // Alpha (only relevant for cutout / transparent; harmless otherwise)
            int maskMode = c.Has("_MainAlphaMaskMode") ? c.I("_MainAlphaMaskMode", 2) : c.I("_AlphaMaskMode", 2);
            var alphaMask = c.Tex("_AlphaMask") ?? c.Tex("_AlphaMap");
            float alphaMod = c.F("_AlphaMod", 0f);
            if ((alphaMask != null && maskMode > 0) || alphaMod != 0f)
            {
                c.Section("Alpha");
                if (alphaMask != null && maskMode > 0)
                {
                    // Poiyomi: mask = saturate(R * strength + offset), inverted after (strength 1 / offset 0 assumed when generated)
                    float strength = c.F("_AlphaMaskBlendStrength", 1f), offset = c.F("_AlphaMaskValue", 0f);
                    if (strength != 1f || offset != 0f) c.R.Notes.Add("alpha mask strength/offset ignored");
                    string path = c.T.Channel(alphaMask, 0, 1f, c.On("_AlphaMaskInvert"), c.BaseName + "_alphamask");
                    if (path != null)
                    {
                        c.Texture("TextureAlphaMask", path);
                        c.Num("g_flAlphaMaskMode", maskMode);
                        c.Vec4("g_vAlphaMask_ST", c.ST(c.Tex("_AlphaMask") != null ? "_AlphaMask" : "_AlphaMap"));
                    }
                }
                if (alphaMod != 0f) c.Num("g_flAlphaMod", alphaMod);
            }
        }

        // ------------------------------------------------------------------ Normals

        static void WriteNormal(Ctx c)
        {
            var bump = c.Tex("_BumpMap");
            bool detailOn = c.Has("_DetailEnabled") ? c.On("_DetailEnabled") : true;
            var detail = detailOn ? c.Tex("_DetailNormalMap") : null;
            if (bump == null && detail == null) return;

            c.Section("Normal");
            if (bump != null)
            {
                c.Texture("TextureNormal", c.T.Normal(bump));
                c.Num("g_flNormalStrength", c.F("_BumpScale", 1f));
                c.Vec4("g_vNormal_ST", c.ST("_BumpMap"));
            }
            if (detail != null)
            {
                string dp = c.T.Normal(detail);
                if (dp != null)
                {
                    c.Texture("TextureDetailNormal", dp);
                    c.Num("g_flDetailNormalStrength", c.F("_DetailNormalMapScale", 1f));
                    c.Vec4("g_vDetailNormal_ST", c.ST("_DetailNormalMap"));
                    // _DetailMask: R = texture mask, G = normal mask
                    string mask = c.Mask("_DetailMask", null, 1, null, "_detailmask");
                    if (mask != null)
                    {
                        c.Texture("TextureDetailMask", mask);
                        c.Vec4("g_vDetailMask_ST", c.ST("_DetailMask"));
                    }
                }
            }
            if (detailOn && c.Tex("_DetailTex") != null) c.Unsupported("detail texture");
        }

        // ------------------------------------------------------------------ Metallic / smoothness

        static void WritePbr(Ctx c)
        {
            c.Section("Roughness / metalness");
            bool pbr = c.On("_MochieBRDF") || c.M.Keyword("MOCHIE_PBR");
            if (!pbr && !c.Has("_MochieBRDF") && (c.Has("_Smoothness") || c.Has("_Glossiness")) && c.Has("_Metallic") && c.On("_EnableMetallic"))
            {
                // Older Poiyomi (7.x) "Metallics" section
                float smooth = c.F("_Smoothness", c.F("_Glossiness", 0f));
                c.Texture("TextureRoughness", c.T.Gray(1f - Saturate(smooth)));
                c.Texture("TextureMetalness", c.T.Gray(Saturate(c.F("_Metallic", 0f))));
                c.Num("g_flReflectionStrength", 1f);
                c.Num("g_flSpecularStrength", 1f);
                return;
            }
            if (!pbr)
            {
                c.Comment("Reflections & Specular disabled in Poiyomi: matte, no specular");
                c.Texture("TextureRoughness", c.T.Gray(1f));
                c.Num("g_flReflectionStrength", 0f);
                c.Num("g_flSpecularStrength", 0f);
                WriteAo(c);
                return;
            }

            var packed = c.Tex("_MochieMetallicMaps");
            float metalMul = c.F("_MochieMetallicMultiplier", 0f);
            float smoothMul = c.F("_MochieRoughnessMultiplier", 1f); // "Smoothness" slider
            int metalCh = c.I("_MochieMetallicMapsMetallicChannel", 0);
            int smoothCh = c.I("_MochieMetallicMapsRoughnessChannel", 1);
            bool invMetal = c.On("_MochieMetallicMapInvert");
            bool invSmooth = c.On("_MochieRoughnessMapInvert"); // the map / slider is a roughness

            // roughness = 1 - smoothness; smoothness = mult * map (or 1 - that when inverted)
            string rough = null;
            if (packed != null && smoothCh < 4)
                rough = c.T.Channel(packed, Clamp(smoothCh, 0, 3), smoothMul, !invSmooth, c.BaseName + "_rough");
            if (rough == null)
                rough = c.T.Gray(invSmooth ? Saturate(smoothMul) : 1f - Saturate(smoothMul));
            c.Texture("TextureRoughness", rough);

            string metal = null;
            if (packed != null && metalCh < 4)
                metal = c.T.Channel(packed, Clamp(metalCh, 0, 3), metalMul, invMetal, c.BaseName + "_metal");
            if (metal == null)
                metal = c.T.Gray(invMetal ? 1f - Saturate(metalMul) : Saturate(metalMul));
            c.Texture("TextureMetalness", metal);
            if (packed != null) c.Vec4("g_vRm_ST", c.ST("_MochieMetallicMaps"));

            c.Num("g_flReflectionStrength", c.F("_MochieReflectionStrength", 1f));
            c.Num("g_flSpecularStrength", c.F("_MochieSpecularStrength", 1f));
            if (packed != null && (c.I("_MochieMetallicMapsReflectionMaskChannel", 2) < 4 || c.I("_MochieMetallicMapsSpecularMaskChannel", 3) < 4))
                c.R.Notes.Add("reflection / specular mask channels ignored (strengths kept)");
            if (c.Tex("_MochieReflCube") != null) c.Unsupported("fallback reflection cubemap");
            WriteAo(c);
        }

        static void WriteAo(Ctx c)
        {
            var aoMaps = c.Tex("_LightingAOMaps");
            if (aoMaps == null) return;
            string ao = c.T.Channel(aoMaps, 0, 1f, false, c.BaseName + "_ao");
            if (ao == null) return;
            c.Texture("TextureAmbientOcclusion", ao);
            c.Vec4("g_vAmbientOcclusion_ST", c.ST("_LightingAOMaps"));
            c.Num("g_flAmbientOcclusion", c.F("_LightDataAOStrengthR", 1f));
        }

        // ------------------------------------------------------------------ Lighting

        static void WriteLighting(Ctx c)
        {
            c.Section("Lighting");
            // Light Volumes: Poiyomi 9.2+ toggle (default on); older versions had none -> enabled (replaces baked light)
            float lv = c.Has("_LightingEnableLightVolumes") ? (c.On("_LightingEnableLightVolumes") ? 1f : 0f)
                     : c.Has("_LightingVRCLightVolumes") ? (c.On("_LightingVRCLightVolumes") ? 1f : 0f) : 1f;
            c.Num("g_flLightVolumes", lv);
            float lvSpec = c.F("_LightingLightVolumesSpecular", 0f);
            if (lv > 0f && lvSpec > 0f) c.Num("g_flLightVolumesSpecular", lvSpec);

            bool unlit = c.Has("_ShadingEnabled") && !c.On("_ShadingEnabled");
            float minB = c.F("_LightingMinLightBrightness", 0f);
            float maxB = c.F("_LightingCapEnabled", 1f) > 0.5f ? c.F("_LightingCap", 1f) : 0f;
            float mono = c.F("_LightingMonochromatic", 0f);
            c.Comment("min brightness, max brightness (0 = off, toon only), monochromatic, unlit");
            c.Vec4("g_vLightingLimits", minB, maxB, mono, unlit ? 1f : 0f);
            if (unlit) return;

            // _LightingMode: 0 TextureRamp, 1 Multilayer Math, 2 Wrapped, 3 Skin, 4 ShadeMap, 5 Flat, 6 Realistic, 7 Cloth, 8 SDF
            int mode = c.I("_LightingMode", 5);
            if (mode == 6)
            {
                c.Comment("Realistic lighting: s&box PBR");
                return;
            }

            c.Feature("F_TOON", 1);
            float border = 0.5f, blur = 0.1f, offset = 0f;
            float[] shadowColor = c.V("_LightingShadowColor", 1, 1, 1, 1);
            int toonMode;
            switch (mode)
            {
                case 0:
                {
                    var ramp = c.Tex("_ToonRamp");
                    string rp = ramp != null ? c.T.Color(ramp) : null;
                    if (rp != null)
                    {
                        c.Texture("TextureToonRamp", rp);
                        toonMode = 0;
                    }
                    else toonMode = 2; // white default ramp = no shading
                    offset = c.F("_ShadowOffset", 0f);
                    break;
                }
                case 1:
                    toonMode = 1;
                    border = c.F("_ShadowBorder", 0.5f);
                    blur = c.F("_ShadowBlur", 0.1f);
                    shadowColor = c.V("_ShadowColor", 0.82f, 0.76f, 0.85f, 1f);
                    if (c.Tex("_ShadowColorTex") != null) c.Unsupported("multilayer shadow color texture");
                    break;
                case 2:
                {
                    toonMode = 1;
                    float s = c.F("_LightingGradientStart", 0f), e = c.F("_LightingGradientEnd", 0.5f);
                    border = (s + e) * 0.5f;
                    blur = Math.Max(0.001f, (e - s) * 0.5f);
                    break;
                }
                case 5:
                    toonMode = 2;
                    break;
                default:
                    toonMode = 1;
                    c.R.Notes.Add("lighting type " + mode + " approximated with a smooth shadow border");
                    break;
            }
            c.Comment("Toon mode: 0 ramp texture, 1 smooth border, 2 flat");
            c.Num("g_flToonMode", toonMode);
            c.Comment("border, blur, ramp offset, shadow strength");
            c.Vec4("g_vToonParams", border, blur, offset, c.F("_ShadowStrength", 1f));
            c.Vec4("g_vShadowColor", shadowColor[0], shadowColor[1], shadowColor[2], 1f);
            if (c.Tex("_ShadowStrengthMask") != null) c.Unsupported("shadow strength mask");
        }

        // ------------------------------------------------------------------ Decal 0

        static void WriteDecal(Ctx c)
        {
            if (!c.On("_DecalEnabled")) return;
            var tex = c.Tex("_DecalTexture");
            c.Section("Decal 0");
            c.Num("g_flDecal", 1f);
            if (tex != null) c.Texture("TextureDecal", c.T.Color(tex));
            c.Vec4("g_vDecalColor", c.V("_DecalColor", 1, 1, 1, 1));
            var pos = c.V("_DecalPosition", 0.5f, 0.5f, 0, 0);
            c.Comment("position xy, rotation (deg), rotation speed; scale xy, tiled; side offset L R D U; blend type, alpha, emission");
            c.Vec4("g_vDecalTransform", pos[0], pos[1], c.F("_DecalRotation", 0f), c.F("_DecalRotationSpeed", 0f));
            var scale = c.V("_DecalScale", 1, 1, 1, 0);
            c.Vec4("g_vDecalScale", scale[0], scale[1], c.On("_DecalTiled") ? 1f : 0f, 0f);
            c.Vec4("g_vDecalSideOffset", c.V("_DecalSideOffset", 0, 0, 0, 0));
            c.Vec4("g_vDecalBlend", c.F("_DecalBlendType", 0f), c.F("_DecalBlendAlpha", 1f), c.F("_DecalEmissionStrength", 0f), 0f);
            if (c.Tex("_DecalMask") != null) c.Unsupported("decal mask");
            int blendType = c.I("_DecalBlendType", 0);
            if (blendType == 9 || blendType == 20) c.R.Notes.Add("decal blend overlay/mixed rendered as replace");
        }

        // ------------------------------------------------------------------ Matcap 0

        static bool WriteMatcap(Ctx c, bool audioLink)
        {
            bool on = c.Has("_MatcapEnable") ? c.On("_MatcapEnable") : c.M.Keyword("POI_MATCAP0");
            if (!on) return false;
            c.Section("Matcap");
            c.Feature("F_MATCAP", 1);
            var tex = c.Tex("_Matcap");
            if (tex != null) c.Texture("TextureMatcap", c.T.Color(tex));
            c.Vec4("g_vMatcapColor", c.V("_MatcapColor", 1, 1, 1, 1));
            int uvMode = c.I("_MatcapUVMode", 1);
            if (uvMode != 1 && uvMode != 2) c.R.Notes.Add("matcap UV mode " + uvMode + " rendered as top pinch");
            c.Comment("intensity, border, UV mode, normal strength");
            c.Vec4("g_vMatcapParams", c.F("_MatcapIntensity", 1f), c.F("_MatcapBorder", 0.43f), uvMode, c.F("_MatcapNormal", 1f));
            c.Comment("replace, multiply, add, screen / mixed, unlit add, emission, hide in shadow");
            c.Vec4("g_vMatcapBlend", c.F("_MatcapReplace", 1f), c.F("_MatcapMultiply", 0f), c.F("_MatcapAdd", 0f), c.F("_MatcapScreen", 0f));
            c.Vec4("g_vMatcapBlend2", c.F("_MatcapMixed", 0f), c.F("_MatcapAddToLight", 0f), c.F("_MatcapEmissionStrength", 0f), c.F("_MatcapLightMask", 0f));
            float mix = c.F("_MatcapBaseColorMix", 0f);
            if (mix != 0f) c.Num("g_flMatcapBaseColorMix", mix);
            string mask = c.Mask("_MatcapMask", "_MatcapMaskChannel", 0, "_MatcapMaskInvert", "_matcapmask");
            if (mask != null)
            {
                c.Texture("TextureMatcapMask", mask);
                c.Vec4("g_vMatcapMask_ST", c.ST("_MatcapMask"));
            }
            var tst = c.ST("_Matcap");
            if (tst[0] != 1f || tst[1] != 1f || tst[2] != 0f || tst[3] != 0f) c.R.Notes.Add("matcap tiling ignored");
            if (c.F("_MatcapSmoothness", 1f) < 1f) c.Unsupported("matcap blur");
            if (c.Has("_MatcapColorThemeIndex") && c.I("_MatcapColorThemeIndex", 0) != 0) c.Unsupported("matcap color theme");

            bool al = audioLink && c.On("_Matcap0ALEnabled");
            if (al)
            {
                var a = c.V("_Matcap0ALAlphaAdd", 0, 0, 0, 0);
                var e = c.V("_Matcap0ALEmissionAdd", 0, 0, 0, 0);
                var i = c.V("_Matcap0ALIntensityAdd", 0, 0, 0, 0);
                c.Comment("AudioLink: min, max, band (alpha row: + enabled)");
                c.Vec4("g_vMatcapALAlpha", a[0], a[1], c.F("_Matcap0ALAlphaAddBand", 0f), 1f);
                c.Vec4("g_vMatcapALEmission", e[0], e[1], c.F("_Matcap0ALEmissionAddBand", 0f), 0f);
                c.Vec4("g_vMatcapALIntensity", i[0], i[1], c.F("_Matcap0ALIntensityAddBand", 0f), 0f);
                if (c.On("_Matcap0ALColorOverrideEnabled")) c.Unsupported("matcap AudioLink color override");
            }
            return al;
        }

        // ------------------------------------------------------------------ Rim lighting

        static bool WriteRim(Ctx c, bool audioLink)
        {
            if (!c.On("_EnableRimLighting")) return false;
            c.Section("Rim lighting");
            c.Feature("F_RIM", 1);
            int style = c.I("_RimStyle", 0);
            if (style != 0) c.R.Notes.Add("rim style " + (style == 1 ? "UTS2" : "lilToon") + " rendered as Poiyomi rim");
            var tex = c.Tex("_RimTex");
            if (tex != null) c.Texture("TextureRim", c.T.Color(tex));
            c.Vec4("g_vRimColor", c.V("_RimLightColor", 1, 1, 1, 1));
            float blur = c.Has("_RimBlur") ? c.F("_RimBlur", 0.65f) : (c.Has("_RimSharpness") ? 1f - c.F("_RimSharpness", 0.25f) : 0.65f);
            c.Comment("width, blur, power, normal strength / blend mode, blend strength, base color mix, brightness / emission, invert, linear, hide in shadow");
            c.Vec4("g_vRimShape", c.F("_RimWidth", 0.8f), blur, c.F("_RimPower", 1f), c.F("_Is_NormalMapToRimLight", 1f));
            c.Vec4("g_vRimBlend", c.F("_RimPoiBlendMode", 0f), c.F("_RimBlendStrength", 1f), c.F("_RimBaseColorMix", 0f), c.F("_RimBrightness", 1f));
            float shadow = c.On("_RimShadowToggle") ? c.F("_RimShadowMaskStrength", 1f) : 0f;
            c.Vec4("g_vRimOptions", c.F("_RimStrength", 0f), c.On("_RimLightingInvert") ? 1f : 0f, c.On("_RimLinear") ? 1f : 0f, shadow);
            string mask = c.Mask("_RimMask", "_RimMaskChannel", 0, "_RimMaskInvert", "_rimmask");
            if (mask != null) c.Texture("TextureRimMask", mask);
            if (c.Has("_RimLightColorThemeIndex") && c.I("_RimLightColorThemeIndex", 0) != 0) c.Unsupported("rim color theme");

            if (!audioLink) return false;
            var w = c.V("_AudioLinkRimWidthAdd", 0, 0, 0, 0);
            var e = c.V("_AudioLinkRimEmissionAdd", 0, 0, 0, 0);
            var b = c.V("_AudioLinkRimBrightnessAdd", 0, 0, 0, 0);
            bool used = w[0] != 0f || w[1] != 0f || e[0] != 0f || e[1] != 0f || b[0] != 0f || b[1] != 0f;
            if (!used) return false;
            c.Comment("AudioLink: min, max, band");
            c.Vec4("g_vRimALWidth", w[0], w[1], c.F("_AudioLinkRimWidthBand", 0f), 0f);
            c.Vec4("g_vRimALEmission", e[0], e[1], c.F("_AudioLinkRimEmissionBand", 0f), 0f);
            c.Vec4("g_vRimALBrightness", b[0], b[1], c.F("_AudioLinkRimBrightnessBand", 0f), 0f);
            if (c.On("_AudioLinkRimColorOverrideEnabled")) c.Unsupported("rim AudioLink color override");
            return true;
        }

        // ------------------------------------------------------------------ Emission 0 / 1

        static bool WriteEmission(Ctx c, bool audioLink)
        {
            bool any = false, usesAL = false;
            for (int slot = 0; slot < 2; slot++)
            {
                string s = slot == 0 ? "" : "1";        // Unity property suffix
                string n = slot.ToString(CultureInfo.InvariantCulture); // AudioLink index / vmat slot
                string k = "g_vEmission" + n;

                bool enabled = c.Has("_EnableEmission" + s) ? c.On("_EnableEmission" + s)
                             : (slot == 0 && c.M.Keyword("_EMISSION"));
                if (!enabled) continue;

                bool al = audioLink && c.On("_EmissionAL" + n + "Enabled");
                float strength = c.F("_EmissionStrength" + s, slot == 0 && !c.Has("_EmissionStrength") ? 1f : 0f);
                int theme = c.I("_EmissionColor" + s + "ThemeIndex", 0);
                var color = c.V("_EmissionColor" + s, 1, 1, 1, 1);
                if (strength <= 0f && !al) continue;

                if (!any)
                {
                    c.Section("Emission");
                    c.Feature("F_EMISSION", 1);
                    any = true;
                }
                c.Comment("Emission " + n);

                // Color themes: 1-4 = material theme colors (resolved here), 5-8 ColorChord, 9-12 AudioLink theme -> AL theme
                float alTheme = 0f;
                if (theme >= 1 && theme <= 4 && c.Has("_GlobalThemeColor" + (theme - 1)))
                {
                    var tc = c.V("_GlobalThemeColor" + (theme - 1), 1, 1, 1, 1);
                    color = new[] { tc[0], tc[1], tc[2], color[3] };
                }
                else if (theme >= 5)
                {
                    if (audioLink)
                    {
                        alTheme = ((theme - 5) % 4) + 1;
                        usesAL = true;
                        if (theme <= 8) c.R.Notes.Add("emission ColorChord color rendered with the AudioLink theme color");
                    }
                    else c.Unsupported("emission color theme without AudioLink");
                }

                var map = c.Tex("_EmissionMap" + s);
                if (map != null) c.Texture("TextureEmission" + n, c.T.Color(map));
                string maskChannel = slot == 0 ? "_EmissionMaskChannel" : "_EmissionMask1Channel";
                string maskInvert = slot == 0 ? "_EmissionMaskInvert" : "_EmissionMaskInvert1";
                string mask = c.Mask("_EmissionMask" + s, maskChannel, 0, maskInvert, "_emissionmask" + n);
                if (mask != null) c.Texture("TextureEmissionMask" + n, mask);

                c.Vec4(k + "Color", color);
                float replace = c.F(slot == 0 ? (c.Has("_EmissionReplace0") ? "_EmissionReplace0" : "_EmissionReplace") : "_EmissionReplace1", 0f);
                c.Comment("strength, base color as map, replace base color, AudioLink theme (0 off, 1-4)");
                c.Vec4(k + "Params", strength, c.F("_EmissionBaseColorAsMap" + s, 0f), replace, alTheme);
                c.Vec4(k + "Map_ST", c.ST("_EmissionMap" + s));
                if (mask != null) c.Vec4(k + "Mask_ST", c.ST("_EmissionMask" + s));
                var mapPan = c.V("_EmissionMap" + s + "Pan", 0, 0, 0, 0);
                var maskPan = c.V(slot == 0 ? "_EmissionMaskPan" : "_EmissionMask1Pan", 0, 0, 0, 0);
                if (mapPan[0] != 0f || mapPan[1] != 0f || maskPan[0] != 0f || maskPan[1] != 0f)
                    c.Vec4(k + "Pan", mapPan[0], mapPan[1], maskPan[0], maskPan[1]);

                bool scroll = c.On("_ScrollingEmission" + s) || c.On("_EmissionScrollingEnabled" + s);
                bool blink = c.On("_EmissionBlinkingEnabled" + s);
                bool vcolor = c.On("_EmissionScrollingVertexColor" + s);
                if (scroll)
                {
                    var dir = c.V("_EmissiveScroll_Direction" + s, 0, -10, 0, 0);
                    c.Comment("scroll: enabled, width, velocity, interval / direction xyz (Unity object space), offset");
                    c.Vec4(k + "Scroll", 1f, c.F("_EmissiveScroll_Width" + s, 10f), c.F("_EmissiveScroll_Velocity" + s, 10f), c.F("_EmissiveScroll_Interval" + s, 20f));
                    c.Vec4(k + "ScrollDir", dir[0], dir[1], dir[2], c.F("_EmissionScrollingOffset" + s, 0f));
                    if (c.On("_EmissionScrollingUseCurve" + s)) c.Unsupported("emission scroll curve");
                }
                if (blink)
                {
                    c.Comment("blink: enabled, min, max, velocity / mode, offset, duty, scroll uses vertex color");
                    c.Vec4(k + "Blink", 1f, c.F("_EmissiveBlink_Min" + s, 0f), c.F("_EmissiveBlink_Max" + s, 1f), c.F("_EmissiveBlink_Velocity" + s, 4f));
                }
                if (blink || (scroll && vcolor))
                    c.Vec4(k + "Blink2", c.F("_EmissiveBlink_Mode" + s, 0f), c.F("_EmissionBlinkingOffset" + s, 0f), c.F("_EmissiveBlink_Duty" + s, 0.5f), scroll && vcolor ? 1f : 0f);

                if (al)
                {
                    usesAL = true;
                    var add = c.V("_EmissionAL" + n + "StrengthMod", 0, 0, 0, 0);
                    var mult = c.V("_EmissionAL" + n + "Multipliers", 1, 1, 0, 0);
                    var center = c.V("_AudioLinkEmission" + n + "CenterOut", 0, 0, 0, 0);
                    c.Comment("AudioLink: enabled, band, add min, add max / mult min, mult max, band / center-out min, max, band");
                    c.Vec4(k + "ALStrength", 1f, c.F("_EmissionAL" + n + "StrengthBand", 0f), add[0], add[1]);
                    c.Vec4(k + "ALMult", mult[0], mult[1], c.F("_EmissionAL" + n + "MultipliersBand", 0f), 0f);
                    if (center[0] != 0f || center[1] != 0f)
                    {
                        c.Vec4(k + "ALCenterOut", center[0], center[1], c.F("_AudioLinkEmission" + n + "CenterOutBand", 0f), 0f);
                        c.R.Notes.Add("AudioLink center-out emission approximated by the current band level");
                    }
                    if (c.On("_EmissionAL" + n + "ColorOverrideEnabled")) c.Unsupported("emission AudioLink color override");
                }
                if (c.On("_EmissionHueShiftEnabled" + s)) c.Unsupported("emission hue shift");
                if (c.On("_EmissionCenterOutEnabled" + s)) c.Unsupported("emission center out");
                if (c.On("_EnableGITDEmission" + s)) c.Unsupported("light-based emission");
                if (c.F("_EmissionFluorescence" + s, 0f) > 0f) c.Unsupported("emission fluorescence");
            }
            return usesAL;
        }
    }
}
