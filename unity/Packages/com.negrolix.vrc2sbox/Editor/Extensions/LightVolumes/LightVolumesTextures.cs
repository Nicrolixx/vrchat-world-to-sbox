using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VRC2Sbox.Exporter.Extensions.LightVolumes
{
    /// <summary>
    /// Texture side of the Light Volumes export (SPEC §9.5):
    ///  - the baked 3D atlas → raw RGBA16F binary (x fastest, then y, then z; texel (0,0,0) = uvw 0), which s&amp;box uploads
    ///    with Texture.CreateVolume(...).WithData(bytes);
    ///  - cookies / LUTs / cubemaps → one raw RGBA16F 2D-array binary (slice-major), same layout as the manager's
    ///    _UdonPointLightVolumeTexture: 6 face slices per cubemap first, then one slice per 2D texture;
    ///  - Unity's ambient probe as L0/L1 SH (unity_SHAr/g/b layout) for the constant probe fallback.
    /// Rows are written in Unity uv order (row 0 = v 0), so a given uv addresses the same texel in both engines.
    /// </summary>
    internal sealed class LightVolumesTextures
    {
        sealed class Source
        {
            public Texture Texture;
            public bool Cube;
            public int ResolvedId;   // manager "custom id": cubemaps first, then 2D textures
            public int FirstSlice;
        }

        readonly List<Source> sources = new List<Source>();
        readonly Dictionary<Texture, int> index = new Dictionary<Texture, int>();

        public void Reset()
        {
            sources.Clear();
            index.Clear();
        }

        /// <summary>Registers a cookie / LUT / cubemap and returns its source index.</summary>
        public int Register(Texture tex, bool cube)
        {
            int i;
            if (index.TryGetValue(tex, out i)) return i;
            i = sources.Count;
            sources.Add(new Source { Texture = tex, Cube = cube });
            index[tex] = i;
            return i;
        }

        // ------------------------------------------------------------------ 3D atlas

        public JObj WriteAtlas(Texture tex, ExportContext ctx)
        {
            float[] rgba;
            int w, h, d;
            string err;
            if (!TryRead3D(tex, out rgba, out w, out h, out d, out err))
            {
                ctx.Report.Warn("Light Volumes: atlas '" + tex.name + "' could not be read (" + err + "): volumes disabled.");
                return null;
            }
            const string file = "atlas.rgba16f";
            ctx.WriteBytes(ctx.Abs(LightVolumesExporter.SubDir, file), ToHalf(rgba));
            ctx.Report.Info("Light Volumes: atlas " + w + "x" + h + "x" + d + " exported (" + (w * h * d * 8 / 1024) + " KiB).");
            return new JObj()
                .Add("path", ctx.Res(LightVolumesExporter.SubDir, file))
                .Add("size", new[] { w, h, d })
                .Add("format", "RGBA16F");
        }

        static bool TryRead3D(Texture tex, out float[] rgba, out int w, out int h, out int d, out string err)
        {
            rgba = null;
            w = tex.width;
            h = tex.height;
            d = 0;
            err = null;
            var t3 = tex as Texture3D;
            if (t3 != null) d = t3.depth;
            else if (tex is RenderTexture rt && rt.dimension == TextureDimension.Tex3D) d = rt.volumeDepth;
            else
            {
                err = "not a 3D texture";
                return false;
            }
            if (w <= 0 || h <= 0 || d <= 0)
            {
                err = "empty texture";
                return false;
            }

            // 1) CPU copy
            if (t3 != null && t3.isReadable)
            {
                try
                {
                    var px = t3.GetPixels(0);
                    if (px != null && px.Length == w * h * d)
                    {
                        rgba = new float[px.Length * 4];
                        for (int i = 0; i < px.Length; i++)
                        {
                            rgba[i * 4] = px[i].r;
                            rgba[i * 4 + 1] = px[i].g;
                            rgba[i * 4 + 2] = px[i].b;
                            rgba[i * 4 + 3] = px[i].a;
                        }
                        return true;
                    }
                }
                catch (Exception e) { err = e.Message; }
            }

            // 2) GPU readback (non-readable asset or 3D RenderTexture)
            try
            {
                var req = AsyncGPUReadback.Request(tex, 0, TextureFormat.RGBAFloat);
                req.WaitForCompletion();
                if (req.hasError)
                {
                    err = "GPU readback failed";
                    return false;
                }
                int slice = w * h * 4;
                rgba = new float[slice * d];
                int layers = Math.Min(req.layerCount, d);
                for (int z = 0; z < layers; z++)
                {
                    var data = req.GetData<float>(z).ToArray();
                    Array.Copy(data, 0, rgba, z * slice, Math.Min(slice, data.Length));
                }
                return true;
            }
            catch (Exception e)
            {
                err = e.Message;
                return false;
            }
        }

        // ------------------------------------------------------------------ custom texture array

        public JObj WriteCustom(int width, int height, ExportContext ctx)
        {
            if (sources.Count == 0) return null;
            width = Mathf.Clamp(width, 16, 1024);
            height = Mathf.Clamp(height, 16, 1024);

            // Manager layout: cubemaps first (6 slices each), then single textures
            int cubes = 0;
            foreach (var s in sources) if (s.Cube) cubes++;
            // v2 shader ABI: a point LUT with custom id 0 reads as parametric, so without cubemaps the manager shifts the
            // single-texture ids by one (one unused slice). Done unconditionally here when there is no cubemap.
            int offset = cubes == 0 ? 1 : 0;
            int nextCube = 0, nextSingle = 0;
            foreach (var s in sources)
            {
                if (s.Cube)
                {
                    s.ResolvedId = nextCube;
                    s.FirstSlice = nextCube * 6;
                    nextCube++;
                }
                else
                {
                    s.ResolvedId = cubes + offset + nextSingle;
                    s.FirstSlice = cubes * 6 + offset + nextSingle;
                    nextSingle++;
                }
            }
            int slices = cubes * 6 + offset + nextSingle;
            int sliceFloats = width * height * 4;
            var all = new float[sliceFloats * slices];
            var list = new JArr();
            foreach (var s in sources)
            {
                var avg = new float[] { 1, 1, 1, 1 };
                int faces = s.Cube ? 6 : 1;
                for (int f = 0; f < faces; f++)
                {
                    float[] px;
                    string err;
                    bool ok = s.Cube ? TryReadCubeFace(s.Texture, f, width, height, out px, out err)
                                     : TryRead2D(s.Texture, width, height, out px, out err);
                    if (!ok)
                    {
                        ctx.Report.Warn("Light Volumes: texture '" + s.Texture.name + "' could not be read (" + err + "): white used.");
                        px = new float[sliceFloats];
                        for (int i = 0; i < px.Length; i++) px[i] = 1f;
                    }
                    Array.Copy(px, 0, all, (s.FirstSlice + f) * sliceFloats, Math.Min(sliceFloats, px.Length));
                    if (!s.Cube) avg = Average(px);
                }
                list.Add(new JObj()
                    .Add("name", s.Texture.name)
                    .Add("kind", s.Cube ? "cube" : "2d")
                    .Add("resolvedId", s.ResolvedId)
                    .Add("firstSlice", s.FirstSlice)
                    .Add("average", avg));
            }

            const string file = "custom.rgba16f";
            ctx.WriteBytes(ctx.Abs(LightVolumesExporter.SubDir, file), ToHalf(all));
            return new JObj()
                .Add("path", ctx.Res(LightVolumesExporter.SubDir, file))
                .Add("size", new[] { width, height })
                .Add("slices", slices)
                .Add("cubemaps", cubes)
                .Add("format", "RGBA16F")
                .Add("mips", 1)
                .Add("sources", list);
        }

        static float[] Average(float[] px)
        {
            double r = 0, g = 0, b = 0, a = 0;
            int n = px.Length / 4;
            for (int i = 0; i < n; i++)
            {
                r += px[i * 4];
                g += px[i * 4 + 1];
                b += px[i * 4 + 2];
                a += px[i * 4 + 3];
            }
            if (n == 0) n = 1;
            return new[] { (float)(r / n), (float)(g / n), (float)(b / n), (float)(a / n) };
        }

        /// <summary>Blits a 2D texture into a linear float target of the array size (GPU resample + sRGB decode, like the manager's blit).</summary>
        static bool TryRead2D(Texture src, int w, int h, out float[] rgba, out string err)
        {
            rgba = null;
            err = null;
            RenderTexture rt = null;
            var prev = RenderTexture.active;
            try
            {
                rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                Graphics.Blit(src, rt);
                return ReadTarget(rt, w, h, out rgba, out err);
            }
            catch (Exception e)
            {
                err = e.Message;
                return false;
            }
            finally
            {
                RenderTexture.active = prev;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>
        /// One cubemap face as the manager stores it: rendered with the package's own "Hidden/CubeFace" shader
        /// (face direction table + mirrored lookup), so the shader-side LV_CubemapUvFace mapping stays exact.
        /// </summary>
        static bool TryReadCubeFace(Texture cube, int face, int w, int h, out float[] rgba, out string err)
        {
            rgba = null;
            err = null;
            var shader = Shader.Find("Hidden/CubeFace");
            if (shader == null)
            {
                err = "shader Hidden/CubeFace (Light Volumes package) not found";
                return false;
            }
            Material mat = null;
            RenderTexture rt = null;
            var prev = RenderTexture.active;
            try
            {
                mat = new Material(shader);
                mat.hideFlags = HideFlags.HideAndDontSave;
                mat.SetTexture("_CubeTex", cube);
                mat.SetInt("_FaceIndex", face);
                rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                Graphics.Blit(null, rt, mat);
                return ReadTarget(rt, w, h, out rgba, out err);
            }
            catch (Exception e)
            {
                err = e.Message;
                return false;
            }
            finally
            {
                RenderTexture.active = prev;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (mat != null) UnityEngine.Object.DestroyImmediate(mat);
            }
        }

        static bool ReadTarget(RenderTexture rt, int w, int h, out float[] rgba, out string err)
        {
            rgba = null;
            err = null;
            Texture2D tmp = null;
            try
            {
                RenderTexture.active = rt;
                tmp = new Texture2D(w, h, TextureFormat.RGBAFloat, false, true);
                tmp.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                tmp.Apply(false, false);
                var px = tmp.GetPixels();
                rgba = new float[w * h * 4];
                for (int i = 0; i < px.Length && i < w * h; i++)
                {
                    rgba[i * 4] = px[i].r;
                    rgba[i * 4 + 1] = px[i].g;
                    rgba[i * 4 + 2] = px[i].b;
                    rgba[i * 4 + 3] = px[i].a;
                }
                return true;
            }
            catch (Exception e)
            {
                err = e.Message;
                return false;
            }
            finally
            {
                if (tmp != null) UnityEngine.Object.DestroyImmediate(tmp);
            }
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>float RGBA → little-endian IEEE half RGBA.</summary>
        static byte[] ToHalf(float[] v)
        {
            var bytes = new byte[v.Length * 2];
            for (int i = 0; i < v.Length; i++)
            {
                float f = v[i];
                if (float.IsNaN(f)) f = 0f;
                ushort hv = Mathf.FloatToHalf(f);
                bytes[i * 2] = (byte)(hv & 0xFF);
                bytes[i * 2 + 1] = (byte)(hv >> 8);
            }
            return bytes;
        }

        /// <summary>
        /// Unity's ambient probe reduced to L0 + L1 in the unity_SHAr/g/b layout (xyz = L1, w = L0), Unity space. Obtained by
        /// evaluating the probe (SphericalHarmonicsL2.Evaluate, which matches ShadeSH9) along ±X, ±Y, ±Z.
        /// </summary>
        public static JObj AmbientSH(ExportContext ctx)
        {
            try
            {
                SphericalHarmonicsL2 sh = RenderSettings.ambientProbe;
                var dirs = new[]
                {
                    new Vector3(1, 0, 0), new Vector3(-1, 0, 0),
                    new Vector3(0, 1, 0), new Vector3(0, -1, 0),
                    new Vector3(0, 0, 1), new Vector3(0, 0, -1),
                };
                var res = new Color[6];
                sh.Evaluate(dirs, res);
                var o = new JObj();
                for (int c = 0; c < 3; c++)
                {
                    float px = Ch(res[0], c), nx = Ch(res[1], c), py = Ch(res[2], c), ny = Ch(res[3], c), pz = Ch(res[4], c), nz = Ch(res[5], c);
                    float l0 = (px + nx + py + ny + pz + nz) / 6f;
                    o.Add(c == 0 ? "r" : c == 1 ? "g" : "b", new[] { (px - nx) * 0.5f, (py - ny) * 0.5f, (pz - nz) * 0.5f, l0 });
                }
                return o;
            }
            catch (Exception e)
            {
                ctx.Report.Warn("Light Volumes: ambient probe not exported (" + e.Message + ").");
                return null;
            }
        }

        static float Ch(Color c, int i)
        {
            return i == 0 ? c.r : i == 1 ? c.g : c.b;
        }
    }
}
