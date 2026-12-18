using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace VRC2Sbox.Exporter.Poiyomi
{
    /// <summary>
    /// IPoiMaterial over a Unity Material. Works on locked (optimized) Poiyomi shaders too: Thry's locker keeps the
    /// property block, and the values stay on the Material. No compile dependency on Poiyomi.
    /// </summary>
    internal sealed class UnityPoiMaterial : IPoiMaterial
    {
        readonly Material m;

        public UnityPoiMaterial(Material m)
        {
            this.m = m;
        }

        public string Name => m != null ? m.name : "";
        public string ShaderName => m != null && m.shader != null ? m.shader.name : "";
        public int RenderQueue => m != null ? m.renderQueue : 2000;

        public string RenderType
        {
            get
            {
                try { return m.GetTag("RenderType", true, ""); }
                catch (Exception) { return ""; }
            }
        }

        int Index(string prop)
        {
            if (m == null || m.shader == null) return -1;
            try
            {
                if (!m.HasProperty(prop)) return -1;
                return m.shader.FindPropertyIndex(prop);
            }
            catch (Exception)
            {
                return -1;
            }
        }

        public bool Has(string prop) => Index(prop) >= 0;

        public float Float(string prop, float def)
        {
            int i = Index(prop);
            if (i < 0) return def;
            try
            {
                var t = m.shader.GetPropertyType(i);
                if (t == ShaderPropertyType.Float || t == ShaderPropertyType.Range) return m.GetFloat(prop);
                if (t.ToString() == "Int") return m.GetInteger(prop);
            }
            catch (Exception)
            {
                // ignore
            }
            return def;
        }

        public float[] Vector(string prop)
        {
            int i = Index(prop);
            if (i < 0) return null;
            try
            {
                var t = m.shader.GetPropertyType(i);
                if (t != ShaderPropertyType.Color && t != ShaderPropertyType.Vector) return null;
                // GetColor also reads vector properties (same storage), raw values (no color-space conversion).
                Color c = m.GetColor(prop);
                return new[] { c.r, c.g, c.b, c.a };
            }
            catch (Exception)
            {
                return null;
            }
        }

        public object Texture(string prop)
        {
            int i = Index(prop);
            if (i < 0) return null;
            try
            {
                if (m.shader.GetPropertyType(i) != ShaderPropertyType.Texture) return null;
                var t = m.GetTexture(prop);
                return t != null ? t : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public float[] TextureST(string prop)
        {
            if (Index(prop) < 0) return null;
            try
            {
                Vector2 s = m.GetTextureScale(prop), o = m.GetTextureOffset(prop);
                return new[] { s.x, s.y, o.x, o.y };
            }
            catch (Exception)
            {
                return null;
            }
        }

        public bool Keyword(string keyword)
        {
            try { return m != null && m.IsKeywordEnabled(keyword); }
            catch (Exception) { return false; }
        }
    }

    /// <summary>IPoiTextures over the export context's TextureExporter.</summary>
    internal sealed class UnityPoiTextures : IPoiTextures
    {
        readonly ExportContext ctx;

        public UnityPoiTextures(ExportContext ctx)
        {
            this.ctx = ctx;
        }

        public string Color(object tex) => tex is Texture t ? ctx.Textures.Export(t, false) : null;

        public string Normal(object tex) => tex is Texture t ? ctx.Textures.Export(t, true) : null;

        public string Gray(float v)
        {
            byte b = TextureExporter.ToByte(v < 0f ? 0f : (v > 1f ? 1f : v));
            return ctx.Textures.Solid("gray", new Color32(b, b, b, 255));
        }

        public string Channel(object tex, int channel, float scale, bool invert, string name)
        {
            var t = tex as Texture;
            if (t == null) return null;
            Color32[] px;
            int w, h;
            if (!ctx.Textures.TryReadRaw(t, out px, out w, out h)) return null;
            var outPx = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                byte b = channel == 0 ? c.r : channel == 1 ? c.g : channel == 2 ? c.b : c.a;
                float v = b / 255f * scale;
                v = v < 0f ? 0f : (v > 1f ? 1f : v);
                if (invert) v = 1f - v;
                byte o = TextureExporter.ToByte(v);
                outPx[i] = new Color32(o, o, o, 255);
            }
            return ctx.Textures.WriteGenerated(name, outPx, w, h);
        }
    }

    /// <summary>Entry point used by MaterialExporter.</summary>
    internal static class PoiyomiExport
    {
        /// <summary>Maps a Poiyomi material; returns the vmat body lines and reports what is not converted.</summary>
        public static PoiyomiResult Map(ExportContext ctx, Material m, string baseName)
        {
            var res = PoiyomiMapper.Map(new UnityPoiMaterial(m), new UnityPoiTextures(ctx), baseName);
            string label = "Poiyomi material '" + m.name + "'";
            if (res.Unsupported.Count > 0)
                ctx.Report.Warn(label + ": not converted: " + string.Join(", ", res.Unsupported) + ".");
            if (res.Notes.Count > 0)
                ctx.Report.Info(label + ": " + string.Join("; ", res.Notes) + ".");
            if (res.UsesAudioLink)
                ctx.Report.InfoOnce("poi:audiolink", "Poiyomi AudioLink features need an AudioLink instance in the world (AudioLink extension).");
            return res;
        }
    }
}
