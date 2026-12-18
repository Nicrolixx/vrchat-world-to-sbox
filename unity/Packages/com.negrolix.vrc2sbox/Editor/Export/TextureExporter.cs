using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// Exports textures to &lt;world&gt;/textures/.
    /// Copies the source file when possible (png/jpg/tga), otherwise renders the texture into a
    /// RenderTexture and encodes it as PNG. Also generates textures (roughness, metalness, solid colors).
    /// </summary>
    internal sealed class TextureExporter
    {
        readonly ExportContext ctx;
        readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        readonly HashSet<string> usedNames = new HashSet<string>();

        static readonly HashSet<string> CopyableExt = new HashSet<string> { ".png", ".jpg", ".jpeg", ".tga" };

        public TextureExporter(ExportContext ctx)
        {
            this.ctx = ctx;
        }

        /// <summary>
        /// Exports a texture and returns its resource path (relative to Assets/), or null.
        /// isNormal: the texture is used as a normal map (unpacking + optional green flip).
        /// </summary>
        public string Export(Texture tex, bool isNormal)
        {
            if (tex == null) return null;
            string key = NameUtil.ObjectKey(tex) + (isNormal ? "|n" : "|c");
            string cached;
            if (cache.TryGetValue(key, out cached)) return cached;

            string result = null;
            try
            {
                result = ExportInternal(tex, isNormal);
            }
            catch (Exception e)
            {
                ctx.Report.Warn("Texture '" + tex.name + "': export failed (" + e.Message + ").");
            }
            cache[key] = result;
            return result;
        }

        string ExportInternal(Texture tex, bool isNormal)
        {
            if (tex is RenderTexture)
            {
                ctx.Report.WarnOnce("rt:" + tex.name, "Texture '" + tex.name + "': RenderTexture (mirror/camera) cannot be exported, skipped.");
                return null;
            }
            if (tex.dimension != TextureDimension.Tex2D)
            {
                ctx.Report.WarnOnce("dim:" + tex.name, "Texture '" + tex.name + "': dimension " + tex.dimension + " is not supported (only 2D textures are).");
                return null;
            }

            string assetPath = AssetDatabase.GetAssetPath(tex);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            string physical = NameUtil.PhysicalPath(assetPath);
            string ext = physical != null ? Path.GetExtension(physical).ToLowerInvariant() : "";

            bool importerNormal = importer != null && importer.textureType == TextureImporterType.NormalMap;
            bool heightToNormal = importer != null && importerNormal && importer.convertToNormalmap;

            int srcW = tex.width, srcH = tex.height;
            int sw, sh;
            if (importer != null && TryGetSourceSize(importer, out sw, out sh))
            {
                srcW = sw;
                srcH = sh;
            }

            bool tooBig = Math.Max(srcW, srcH) > ctx.Settings.maxTextureSize;
            bool needsProcessing = isNormal && (ctx.Settings.flipNormalGreen || heightToNormal);
            // The source file holds the original texture. A Unity import that heavily modifies it
            // (sprite atlas, height->normal conversion) requires going through the GPU.
            bool canCopy = physical != null && CopyableExt.Contains(ext) && !tooBig && !needsProcessing;

            string baseName = NameUtil.Unique(usedNames, NameUtil.Sanitize(tex.name) + (isNormal ? "_n" : ""));

            if (canCopy)
            {
                string file = baseName + (ext == ".jpeg" ? ".jpg" : ext);
                ctx.CopyFile(physical, ctx.Abs("textures", file));
                ctx.Report.Textures++;
                return ctx.Res("textures", file);
            }

            // GPU render -> PNG
            bool linear = !IsSRGB(tex, importer) || isNormal;
            Color32[] px;
            int w, h;
            if (!TryRead(tex, linear, out px, out w, out h))
            {
                ctx.Report.Warn("Texture '" + tex.name + "': GPU readback failed.");
                return null;
            }

            if (isNormal)
            {
                bool packed = importerNormal || (importer == null && (tex.graphicsFormat == GraphicsFormat.RGBA_DXT5_UNorm || tex.graphicsFormat == GraphicsFormat.RG_BC5_UNorm));
                ProcessNormal(px, packed, ctx.Settings.flipNormalGreen);
            }

            string fileName = baseName + ".png";
            WritePng(ctx.Abs("textures", fileName), px, w, h);
            ctx.Report.Textures++;
            if (tooBig) ctx.Report.Info("Texture '" + tex.name + "' downscaled to " + w + "x" + h + ".");
            return ctx.Res("textures", fileName);
        }

        static bool TryGetSourceSize(TextureImporter importer, out int w, out int h)
        {
            w = h = 0;
            try
            {
                // Public API since 2021.2; called via reflection to stay tolerant.
                var m = typeof(TextureImporter).GetMethod("GetSourceTextureWidthAndHeight",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                    null, new[] { typeof(int).MakeByRefType(), typeof(int).MakeByRefType() }, null);
                if (m == null) return false;
                var args = new object[] { 0, 0 };
                m.Invoke(importer, args);
                w = (int)args[0];
                h = (int)args[1];
                return w > 0 && h > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        static bool IsSRGB(Texture tex, TextureImporter importer)
        {
            if (importer != null) return importer.sRGBTexture;
            try
            {
                return GraphicsFormatUtility.IsSRGBFormat(tex.graphicsFormat);
            }
            catch (Exception)
            {
                return true;
            }
        }

        /// <summary>Normal map: unpacking (RG or AG, like UnpackNormalmapRGorAG) and RGB re-encoding.</summary>
        static void ProcessNormal(Color32[] px, bool packed, bool flipGreen)
        {
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                float x, y, z;
                if (packed)
                {
                    x = (c.r / 255f) * (c.a / 255f) * 2f - 1f;
                    y = c.g / 255f * 2f - 1f;
                    z = Mathf.Sqrt(Mathf.Max(0f, 1f - x * x - y * y));
                }
                else
                {
                    x = c.r / 255f * 2f - 1f;
                    y = c.g / 255f * 2f - 1f;
                    z = c.b / 255f * 2f - 1f;
                }
                if (flipGreen) y = -y;
                px[i] = new Color32(ToByte(x * 0.5f + 0.5f), ToByte(y * 0.5f + 0.5f), ToByte(z * 0.5f + 0.5f), 255);
            }
        }

        public static byte ToByte(float v)
        {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
        }

        void ComputeSize(int w, int h, out int ow, out int oh)
        {
            int max = Math.Max(16, ctx.Settings.maxTextureSize);
            ow = Math.Max(1, w);
            oh = Math.Max(1, h);
            while (ow > max || oh > max)
            {
                ow = Math.Max(1, ow / 2);
                oh = Math.Max(1, oh / 2);
            }
        }

        /// <summary>
        /// Reads the pixels of any 2D texture (even non-readable / compressed) through a Blit.
        /// linear=true: reads raw values of a linear texture; false: sRGB texture (stored values).
        /// </summary>
        public bool TryRead(Texture tex, bool linear, out Color32[] px, out int w, out int h)
        {
            px = null;
            w = h = 0;
            if (tex == null || tex.dimension != TextureDimension.Tex2D) return false;
            ComputeSize(tex.width, tex.height, out w, out h);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Texture2D tmp = null;
            try
            {
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                tmp = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
                tmp.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                tmp.Apply(false, false);
                px = tmp.GetPixels32();
                return px != null && px.Length == w * h;
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                if (tmp != null) UnityEngine.Object.DestroyImmediate(tmp);
            }
        }

        /// <summary>Reads a texture as raw values (as stored).</summary>
        public bool TryReadRaw(Texture tex, out Color32[] px, out int w, out int h)
        {
            string assetPath = AssetDatabase.GetAssetPath(tex);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            return TryRead(tex, !IsSRGB(tex, importer), out px, out w, out h);
        }

        void WritePng(string absPath, Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                t.SetPixels32(px);
                t.Apply(false, false);
                ctx.WriteBytes(absPath, t.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(t);
            }
        }

        /// <summary>Writes a generated texture (_gen suffix) and returns its resource path.</summary>
        public string WriteGenerated(string name, Color32[] px, int w, int h)
        {
            string key = "gen|" + name;
            string cached;
            if (cache.TryGetValue(key, out cached)) return cached;
            string baseName = NameUtil.Unique(usedNames, NameUtil.Sanitize(name) + "_gen");
            string file = baseName + ".png";
            WritePng(ctx.Abs("textures", file), px, w, h);
            ctx.Report.Textures++;
            ctx.Report.GeneratedTextures++;
            string res = ctx.Res("textures", file);
            cache[key] = res;
            return res;
        }

        /// <summary>4x4 solid-color texture (shared by value).</summary>
        public string Solid(string name, Color32 c)
        {
            string key = name + "_" + c.r.ToString("x2") + c.g.ToString("x2") + c.b.ToString("x2") + c.a.ToString("x2");
            var px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            return WriteGenerated(key, px, 4, 4);
        }

        public string White()
        {
            return Solid("white", new Color32(255, 255, 255, 255));
        }

        /// <summary>Exports a source image file as-is (e.g. a skybox cubemap imported from an equirectangular image).</summary>
        public string CopySourceFile(Texture tex)
        {
            if (tex == null) return null;
            string physical = NameUtil.PhysicalPath(AssetDatabase.GetAssetPath(tex));
            if (physical == null) return null;
            string ext = Path.GetExtension(physical).ToLowerInvariant();
            if (!CopyableExt.Contains(ext)) return null;
            string key = "src|" + NameUtil.ObjectKey(tex);
            string cached;
            if (cache.TryGetValue(key, out cached)) return cached;
            string file = NameUtil.Unique(usedNames, NameUtil.Sanitize(tex.name)) + (ext == ".jpeg" ? ".jpg" : ext);
            ctx.CopyFile(physical, ctx.Abs("textures", file));
            ctx.Report.Textures++;
            string res = ctx.Res("textures", file);
            cache[key] = res;
            return res;
        }
    }
}
