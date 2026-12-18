using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace VRC2Sbox.Exporter
{
    /// <summary>Raw mesh data in Unity space (Unity winding).</summary>
    internal sealed class MeshArrays
    {
        public string Name;
        public Vector3[] Vertices;
        public Vector3[] Normals;
        public Vector2[] Uvs;
        /// <summary>One triangle list per submesh (null = submesh that cannot be triangulated).</summary>
        public readonly List<int[]> SubTriangles = new List<int[]>();

        public bool HasNormals { get { return Normals != null && Vertices != null && Normals.Length == Vertices.Length; } }
        public bool HasUvs { get { return Uvs != null && Vertices != null && Uvs.Length == Vertices.Length; } }
    }

    /// <summary>
    /// OBJ export (already in s&amp;box space: inches, Z up, reversed winding, v' = 1 - v) + .vmdl (KeyValues3 modeldoc).
    /// Deduplicated by mesh + materials.
    /// </summary>
    internal sealed class MeshExporter
    {
        readonly ExportContext ctx;
        readonly Dictionary<string, string> modelCache = new Dictionary<string, string>();
        readonly Dictionary<string, MeshArrays> arraysCache = new Dictionary<string, MeshArrays>();
        readonly Dictionary<string, MeshArrays> terrainCache = new Dictionary<string, MeshArrays>();
        readonly HashSet<string> usedNames = new HashSet<string>();

        const string Kv3Header = "<!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} format:modeldoc29:version{3cec427c-1b0e-4d48-a90a-0436f33a6041} -->";

        public MeshExporter(ExportContext ctx)
        {
            this.ctx = ctx;
        }

        // ------------------------------------------------------------------ Mesh reading

        /// <summary>Reads a mesh (including non-readable ones, via MeshData). Returns null on failure.</summary>
        public MeshArrays Read(Mesh mesh, string cacheKey = null)
        {
            if (mesh == null) return null;
            string key = cacheKey ?? NameUtil.ObjectKey(mesh);
            MeshArrays a;
            if (arraysCache.TryGetValue(key, out a)) return a;
            a = ReadInternal(mesh);
            arraysCache[key] = a;
            return a;
        }

        MeshArrays ReadInternal(Mesh mesh)
        {
            var a = new MeshArrays { Name = mesh.name };
            int vc = mesh.vertexCount;
            if (vc == 0) return null;
            bool ok = false;
            try
            {
                a.Vertices = mesh.vertices;
                if (a.Vertices != null && a.Vertices.Length == vc)
                {
                    a.Normals = mesh.normals;
                    a.Uvs = mesh.uv;
                    for (int s = 0; s < mesh.subMeshCount; s++)
                        a.SubTriangles.Add(ToTriangles(mesh.GetIndices(s), mesh.GetTopology(s)));
                    ok = true;
                }
            }
            catch (Exception)
            {
                ok = false;
            }
            if (ok) return a;

            // Non-readable mesh: go through the MeshData API
            try
            {
                a = new MeshArrays { Name = mesh.name };
                using (var arr = Mesh.AcquireReadOnlyMeshData(mesh))
                {
                    var d = arr[0];
                    int n = d.vertexCount;
                    var v = new NativeArray<Vector3>(n, Allocator.Temp);
                    d.GetVertices(v);
                    a.Vertices = v.ToArray();
                    v.Dispose();
                    if (d.HasVertexAttribute(VertexAttribute.Normal))
                    {
                        var nn = new NativeArray<Vector3>(n, Allocator.Temp);
                        d.GetNormals(nn);
                        a.Normals = nn.ToArray();
                        nn.Dispose();
                    }
                    if (d.HasVertexAttribute(VertexAttribute.TexCoord0))
                    {
                        var uv = new NativeArray<Vector2>(n, Allocator.Temp);
                        d.GetUVs(0, uv);
                        a.Uvs = uv.ToArray();
                        uv.Dispose();
                    }
                    for (int s = 0; s < d.subMeshCount; s++)
                    {
                        var desc = d.GetSubMesh(s);
                        var ind = new NativeArray<int>(desc.indexCount, Allocator.Temp);
                        d.GetIndices(ind, s, true);
                        a.SubTriangles.Add(ToTriangles(ind.ToArray(), desc.topology));
                        ind.Dispose();
                    }
                }
                return a;
            }
            catch (Exception e)
            {
                ctx.Report.Warn("Mesh '" + mesh.name + "' is unreadable (" + e.Message + "). Enable Read/Write in the import settings if needed.");
                return null;
            }
        }

        static int[] ToTriangles(int[] idx, MeshTopology topo)
        {
            if (idx == null) return null;
            if (topo == MeshTopology.Triangles) return idx;
            if (topo == MeshTopology.Quads)
            {
                var t = new int[idx.Length / 4 * 6];
                int k = 0;
                for (int i = 0; i + 3 < idx.Length; i += 4)
                {
                    t[k++] = idx[i]; t[k++] = idx[i + 1]; t[k++] = idx[i + 2];
                    t[k++] = idx[i]; t[k++] = idx[i + 2]; t[k++] = idx[i + 3];
                }
                return t;
            }
            return null; // lines / points: skipped
        }

        /// <summary>Current-pose mesh of a SkinnedMeshRenderer (BakeMesh, without the transform scale).</summary>
        public MeshArrays ReadSkinned(SkinnedMeshRenderer smr)
        {
            string key = "skinned:" + NameUtil.ObjectKey(smr);
            MeshArrays a;
            if (arraysCache.TryGetValue(key, out a)) return a;
            var baked = new Mesh();
            try
            {
                smr.BakeMesh(baked);
                baked.name = smr.sharedMesh != null ? smr.sharedMesh.name + "_skinned" : smr.name + "_skinned";
                a = ReadInternal(baked);
            }
            catch (Exception e)
            {
                ctx.Report.Obj(smr.gameObject, "SkinnedMeshRenderer: BakeMesh failed (" + e.Message + "), using the rest-pose mesh.");
                a = Read(smr.sharedMesh);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(baked);
            }
            arraysCache[key] = a;
            return a;
        }

        /// <summary>Terrain -> mesh (heightmap resampled to at most maxRes x maxRes).</summary>
        public MeshArrays ReadTerrain(TerrainData td)
        {
            if (td == null) return null;
            string key = "terrain:" + NameUtil.ObjectKey(td);
            MeshArrays a;
            if (terrainCache.TryGetValue(key, out a)) return a;

            int res = td.heightmapResolution;
            int cols = Mathf.Clamp(ctx.Settings.terrainMaxResolution, 2, res);
            float[,] heights = td.GetHeights(0, 0, res, res);
            Vector3 size = td.size;

            a = new MeshArrays { Name = td.name + "_terrain" };
            a.Vertices = new Vector3[cols * cols];
            a.Normals = new Vector3[cols * cols];
            a.Uvs = new Vector2[cols * cols];
            for (int z = 0; z < cols; z++)
            {
                int iz = Mathf.RoundToInt(z * (res - 1f) / (cols - 1));
                float fz = iz / (res - 1f);
                for (int x = 0; x < cols; x++)
                {
                    int ix = Mathf.RoundToInt(x * (res - 1f) / (cols - 1));
                    float fx = ix / (res - 1f);
                    int i = z * cols + x;
                    a.Vertices[i] = new Vector3(fx * size.x, heights[iz, ix] * size.y, fz * size.z);
                    a.Normals[i] = td.GetInterpolatedNormal(fx, fz);
                    a.Uvs[i] = new Vector2(fx, fz);
                }
            }
            var tris = new int[(cols - 1) * (cols - 1) * 6];
            int k = 0;
            for (int z = 0; z < cols - 1; z++)
            {
                for (int x = 0; x < cols - 1; x++)
                {
                    int ia = z * cols + x, ib = ia + 1, ic = ia + cols, id = ic + 1;
                    // Unity winding (face visible from +Y)
                    tris[k++] = ia; tris[k++] = ic; tris[k++] = ib;
                    tris[k++] = ib; tris[k++] = ic; tris[k++] = id;
                }
            }
            a.SubTriangles.Add(tris);
            terrainCache[key] = a;
            return a;
        }

        // ------------------------------------------------------------------ Model export

        /// <summary>
        /// Render model: one usemtl per submesh. vmats = already exported .vmat paths, one per material slot
        /// (null/empty = default material). Returns the .vmdl path, or null.
        /// </summary>
        public string ExportRender(MeshArrays a, string[] vmats, string nameHint, string meshKey, GameObject owner)
        {
            if (a == null || a.Vertices == null || a.Vertices.Length == 0) return null;
            int subCount = a.SubTriangles.Count;
            var subMat = new string[subCount];
            var remaps = new List<KeyValuePair<string, string>>();
            var seen = new HashSet<string>();
            bool noMats = vmats == null || vmats.Length == 0;
            for (int i = 0; i < subCount; i++)
            {
                string vmat;
                if (noMats) vmat = ctx.Materials.Default();
                else if (i < vmats.Length) vmat = vmats[i] ?? ctx.Materials.Default();
                else
                {
                    if (owner != null) ctx.Report.Obj(owner, "submesh " + i + " has no material: not rendered (same as in Unity).");
                    continue;
                }
                string mtl = MaterialExporter.BaseName(vmat);
                subMat[i] = mtl;
                if (seen.Add(mtl)) remaps.Add(new KeyValuePair<string, string>(mtl + ".vmat", vmat));
            }
            if (vmats != null && vmats.Length > subCount && owner != null)
                ctx.Report.Obj(owner, "more materials (" + vmats.Length + ") than submeshes (" + subCount + "): extra passes skipped.");

            string key = "r|" + meshKey + "|" + string.Join(",", subMat);
            string cached;
            if (modelCache.TryGetValue(key, out cached)) return cached;

            string baseName = NameUtil.Unique(usedNames, NameUtil.Sanitize(string.IsNullOrEmpty(nameHint) ? a.Name : nameHint) + "_" + NameUtil.Hash8(key));
            string objFile = baseName + ".obj";
            ctx.WriteText(ctx.Abs("models", objFile), BuildObj(a, subMat, baseName));
            string vmdl = BuildVmdl(ctx.Res("models", objFile), remaps, true, null);
            ctx.WriteText(ctx.Abs("models", baseName + ".vmdl"), vmdl);
            ctx.Report.Meshes++;
            string res = ctx.Res("models", baseName + ".vmdl");
            modelCache[key] = res;
            return res;
        }

        /// <summary>Collision model (PhysicsMeshFile, or PhysicsHullFile if convex).</summary>
        public string ExportCollider(MeshArrays a, bool convex, string nameHint, string meshKey)
        {
            if (a == null || a.Vertices == null || a.Vertices.Length == 0) return null;
            string key = "c|" + meshKey + "|" + (convex ? "hull" : "mesh");
            string cached;
            if (modelCache.TryGetValue(key, out cached)) return cached;

            var subMat = new string[a.SubTriangles.Count];
            for (int i = 0; i < subMat.Length; i++) subMat[i] = "default";
            string baseName = NameUtil.Unique(usedNames, NameUtil.Sanitize(string.IsNullOrEmpty(nameHint) ? a.Name : nameHint) + "_col_" + NameUtil.Hash8(key));
            string objFile = baseName + ".obj";
            ctx.WriteText(ctx.Abs("models", objFile), BuildObj(a, subMat, baseName));
            string vmdl = BuildVmdl(ctx.Res("models", objFile), null, false, convex ? "PhysicsHullFile" : "PhysicsMeshFile");
            ctx.WriteText(ctx.Abs("models", baseName + ".vmdl"), vmdl);
            ctx.Report.Meshes++;
            string res = ctx.Res("models", baseName + ".vmdl");
            modelCache[key] = res;
            return res;
        }

        /// <summary>Mesh referenced as a value (asset): render model with the default material.</summary>
        public string ExportStandalone(Mesh mesh)
        {
            var a = Read(mesh);
            if (a == null) return null;
            return ExportRender(a, null, mesh.name, NameUtil.ObjectKey(mesh), null);
        }

        // ------------------------------------------------------------------ OBJ

        static string BuildObj(MeshArrays a, string[] subMat, string objectName)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(a.Vertices.Length * 96 + 256);
            sb.Append("# VRC2Sbox - mesh \"").Append(a.Name).AppendLine("\"");
            sb.AppendLine("# s&box space: Z up, X forward, Y left, units = inches (1 m = 39.3701).");
            sb.Append("o ").AppendLine(objectName);

            foreach (var v in a.Vertices)
            {
                var p = SboxSpace.Pos(v);
                sb.Append("v ").Append(NameUtil.F(p.x)).Append(' ').Append(NameUtil.F(p.y)).Append(' ').Append(NameUtil.F(p.z)).Append('\n');
            }
            bool hasUv = a.HasUvs, hasN = a.HasNormals;
            if (hasUv)
                foreach (var uv in a.Uvs)
                {
                    var t = SboxSpace.Uv(uv);
                    sb.Append("vt ").Append(NameUtil.F(t.x)).Append(' ').Append(NameUtil.F(t.y)).Append('\n');
                }
            if (hasN)
                foreach (var n in a.Normals)
                {
                    var d = SboxSpace.Dir(n);
                    sb.Append("vn ").Append(NameUtil.F(d.x)).Append(' ').Append(NameUtil.F(d.y)).Append(' ').Append(NameUtil.F(d.z)).Append('\n');
                }

            for (int s = 0; s < a.SubTriangles.Count; s++)
            {
                var tris = a.SubTriangles[s];
                if (tris == null || subMat[s] == null) continue;
                sb.Append("usemtl ").Append(subMat[s]).Append('\n');
                int vc = a.Vertices.Length;
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                    if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= vc || i1 >= vc || i2 >= vc) continue;
                    // reversed order (a, c, b): left-handed -> right-handed
                    sb.Append("f ");
                    Face(sb, i0 + 1, hasUv, hasN, inv);
                    sb.Append(' ');
                    Face(sb, i2 + 1, hasUv, hasN, inv);
                    sb.Append(' ');
                    Face(sb, i1 + 1, hasUv, hasN, inv);
                    sb.Append('\n');
                }
            }
            return sb.ToString();
        }

        static void Face(StringBuilder sb, int i, bool uv, bool n, IFormatProvider inv)
        {
            string s = i.ToString(inv);
            sb.Append(s);
            if (uv && n) sb.Append('/').Append(s).Append('/').Append(s);
            else if (uv) sb.Append('/').Append(s);
            else if (n) sb.Append("//").Append(s);
        }

        // ------------------------------------------------------------------ VMDL (KeyValues3, modeldoc)

        string BuildVmdl(string objRes, List<KeyValuePair<string, string>> remaps, bool render, string physicsClass)
        {
            string rot = ctx.Settings.compensateObjAxis
                ? "[ " + NameUtil.F6(ctx.Settings.objAxisAngle) + ", 0.0, 0.0 ]"
                : "[ 0.0, 0.0, 0.0 ]";

            var sb = new StringBuilder();
            sb.AppendLine(Kv3Header);
            sb.AppendLine("// Generated by VRC2Sbox. The OBJ is already in s&box space (inches, Z up).");
            sb.AppendLine("// If models appear lying on their side in s&box, enable the \"Compensate OBJ axis\" option");
            sb.AppendLine("// in the Unity exporter (adds import_rotation) and export again.");
            sb.AppendLine("{");
            sb.AppendLine("\trootNode = ");
            sb.AppendLine("\t{");
            sb.AppendLine("\t\t_class = \"RootNode\"");
            sb.AppendLine("\t\tchildren = ");
            sb.AppendLine("\t\t[");

            if (render)
            {
                // MaterialGroupList
                sb.AppendLine("\t\t\t{");
                sb.AppendLine("\t\t\t\t_class = \"MaterialGroupList\"");
                sb.AppendLine("\t\t\t\tchildren = ");
                sb.AppendLine("\t\t\t\t[");
                sb.AppendLine("\t\t\t\t\t{");
                sb.AppendLine("\t\t\t\t\t\t_class = \"DefaultMaterialGroup\"");
                sb.AppendLine("\t\t\t\t\t\tremaps = ");
                sb.AppendLine("\t\t\t\t\t\t[");
                if (remaps != null)
                    foreach (var r in remaps)
                    {
                        sb.AppendLine("\t\t\t\t\t\t\t{");
                        sb.AppendLine("\t\t\t\t\t\t\t\tfrom = \"" + r.Key + "\"");
                        sb.AppendLine("\t\t\t\t\t\t\t\tto = \"" + r.Value + "\"");
                        sb.AppendLine("\t\t\t\t\t\t\t},");
                    }
                sb.AppendLine("\t\t\t\t\t\t]");
                sb.AppendLine("\t\t\t\t\t\tuse_global_default = false");
                sb.AppendLine("\t\t\t\t\t\tglobal_default_material = \"\"");
                sb.AppendLine("\t\t\t\t\t},");
                sb.AppendLine("\t\t\t\t]");
                sb.AppendLine("\t\t\t},");

                // RenderMeshList
                sb.AppendLine("\t\t\t{");
                sb.AppendLine("\t\t\t\t_class = \"RenderMeshList\"");
                sb.AppendLine("\t\t\t\tchildren = ");
                sb.AppendLine("\t\t\t\t[");
                sb.AppendLine("\t\t\t\t\t{");
                sb.AppendLine("\t\t\t\t\t\t_class = \"RenderMeshFile\"");
                sb.AppendLine("\t\t\t\t\t\tfilename = \"" + objRes + "\"");
                sb.AppendLine("\t\t\t\t\t\timport_translation = [ 0.0, 0.0, 0.0 ]");
                sb.AppendLine("\t\t\t\t\t\timport_rotation = " + rot);
                sb.AppendLine("\t\t\t\t\t\timport_scale = 1.0");
                sb.AppendLine("\t\t\t\t\t\talign_origin_x_type = \"None\"");
                sb.AppendLine("\t\t\t\t\t\talign_origin_y_type = \"None\"");
                sb.AppendLine("\t\t\t\t\t\talign_origin_z_type = \"None\"");
                sb.AppendLine("\t\t\t\t\t\tparent_bone = \"\"");
                sb.AppendLine("\t\t\t\t\t\timport_filter = ");
                sb.AppendLine("\t\t\t\t\t\t{");
                sb.AppendLine("\t\t\t\t\t\t\texclude_by_default = false");
                sb.AppendLine("\t\t\t\t\t\t\texception_list = [  ]");
                sb.AppendLine("\t\t\t\t\t\t}");
                sb.AppendLine("\t\t\t\t\t},");
                sb.AppendLine("\t\t\t\t]");
                sb.AppendLine("\t\t\t},");
            }

            if (physicsClass != null)
            {
                sb.AppendLine("\t\t\t{");
                sb.AppendLine("\t\t\t\t_class = \"PhysicsShapeList\"");
                sb.AppendLine("\t\t\t\tchildren = ");
                sb.AppendLine("\t\t\t\t[");
                sb.AppendLine("\t\t\t\t\t{");
                sb.AppendLine("\t\t\t\t\t\t_class = \"" + physicsClass + "\"");
                sb.AppendLine("\t\t\t\t\t\tfilename = \"" + objRes + "\"");
                sb.AppendLine("\t\t\t\t\t\timport_translation = [ 0.0, 0.0, 0.0 ]");
                sb.AppendLine("\t\t\t\t\t\timport_rotation = " + rot);
                sb.AppendLine("\t\t\t\t\t\timport_scale = 1.0");
                sb.AppendLine("\t\t\t\t\t\tsurface_prop = \"default\"");
                sb.AppendLine("\t\t\t\t\t\tcollision_tags = \"solid\"");
                if (physicsClass == "PhysicsHullFile")
                {
                    sb.AppendLine("\t\t\t\t\t\tfaceMergeAngle = 10.0");
                    sb.AppendLine("\t\t\t\t\t\tmaxHullVertices = 0");
                }
                else
                {
                    sb.AppendLine("\t\t\t\t\t\tmaxMeshVertices = 0");
                    sb.AppendLine("\t\t\t\t\t\tqem_weight = 0.0");
                }
                sb.AppendLine("\t\t\t\t\t\timport_filter = ");
                sb.AppendLine("\t\t\t\t\t\t{");
                sb.AppendLine("\t\t\t\t\t\t\texclude_by_default = false");
                sb.AppendLine("\t\t\t\t\t\t\texception_list = [  ]");
                sb.AppendLine("\t\t\t\t\t\t}");
                sb.AppendLine("\t\t\t\t\t},");
                sb.AppendLine("\t\t\t\t]");
                sb.AppendLine("\t\t\t},");
            }

            sb.AppendLine("\t\t]");
            sb.AppendLine("\t\tmodel_archetype = \"\"");
            sb.AppendLine("\t\tprimary_associated_entity = \"\"");
            sb.AppendLine("\t\tanim_graph_name = \"\"");
            sb.AppendLine("\t\tbase_model_name = \"\"");
            sb.AppendLine("\t}");
            sb.AppendLine("}");
            return sb.ToString();
        }
    }
}
