using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VRC2Sbox.Exporter
{
    /// <summary>Exported object: stable id (traversal order, parents before children).</summary>
    internal sealed class ObjRecord
    {
        public int Id;
        public int Parent = -1;
        public GameObject Go; // null for the prefab container
        public string Name;
        public bool Active;
        public bool IsPrefabAsset;
        public readonly List<CompPlan> Comps = new List<CompPlan>();
    }

    /// <summary>
    /// Walks the active scene, assigns object ids, plans components (Component -> (id, index) table)
    /// BEFORE encoding values, then builds world.json. Prefabs referenced by variables
    /// (e.g. objects to instantiate) are added under an inactive "__VRC2Sbox_Prefabs" container.
    /// </summary>
    internal sealed class SceneExporter
    {
        readonly ExportContext ctx;
        readonly Dictionary<GameObject, ObjRecord> goMap = new Dictionary<GameObject, ObjRecord>();
        readonly Dictionary<Component, CompPlan> compMap = new Dictionary<Component, CompPlan>();
        readonly List<ObjRecord> records = new List<ObjRecord>();
        readonly HashSet<Renderer> lodSkip = new HashSet<Renderer>();
        readonly HashSet<GameObject> excluded = new HashSet<GameObject>();
        ObjRecord prefabContainer;
        Component descriptor;

        public SceneExporter(ExportContext ctx)
        {
            this.ctx = ctx;
        }

        public void SetDescriptor(Component c)
        {
            if (descriptor == null && !EditorUtility.IsPersistent(c)) descriptor = c;
        }

        public bool IsLodSkipped(Renderer r)
        {
            return lodSkip.Contains(r);
        }

        // ------------------------------------------------------------------ Registration

        void PrepareLods(GameObject root)
        {
            if (!ctx.Settings.onlyLod0) return;
            foreach (var g in root.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = g.GetLODs();
                if (lods == null || lods.Length < 2) continue;
                var keep = new HashSet<Renderer>();
                if (lods[0].renderers != null)
                    foreach (var r in lods[0].renderers)
                        if (r != null) keep.Add(r);
                for (int i = 1; i < lods.Length; i++)
                {
                    if (lods[i].renderers == null) continue;
                    foreach (var r in lods[i].renderers)
                        if (r != null && !keep.Contains(r)) lodSkip.Add(r);
                }
            }
        }

        void Register(GameObject go, int parentId, bool prefabAsset)
        {
            if (go == null || goMap.ContainsKey(go)) return;
            if (!prefabAsset)
            {
                if ((go.hideFlags & HideFlags.DontSaveInBuild) != 0)
                {
                    excluded.Add(go);
                    return;
                }
                if (go.CompareTag("EditorOnly"))
                {
                    ctx.Report.Obj(go, "EditorOnly tag: object (and children) excluded, as in a VRChat build.");
                    excluded.Add(go);
                    return;
                }
                if (!go.activeSelf && !ctx.Settings.includeInactive)
                {
                    excluded.Add(go);
                    return;
                }
            }

            var rec = new ObjRecord
            {
                Id = records.Count,
                Parent = parentId,
                Go = go,
                Name = go.name,
                Active = go.activeSelf,
                IsPrefabAsset = prefabAsset
            };
            records.Add(rec);
            goMap[go] = rec;
            ctx.Report.Objects++;
            if (prefabAsset) ctx.Report.PrefabObjects++;

            var s = go.transform.localScale;
            if (s.x < 0 || s.y < 0 || s.z < 0)
                ctx.Report.Obj(go, "negative scale: faces may appear flipped in s&box.");

            foreach (var c in go.GetComponents<Component>())
            {
                if (c == null)
                {
                    ctx.Report.Obj(go, "missing script skipped.");
                    continue;
                }
                Component alias;
                CompPlan plan;
                try
                {
                    plan = ctx.Components.Plan(c, rec, out alias);
                }
                catch (Exception e)
                {
                    ctx.Report.Obj(go, c.GetType().Name + ": analysis error (" + e.Message + ").");
                    continue;
                }
                if (plan == null) continue;
                plan.Index = rec.Comps.Count;
                rec.Comps.Add(plan);
                compMap[c] = plan;
                if (alias != null && !compMap.ContainsKey(alias)) compMap[alias] = plan;
            }

            foreach (Transform child in go.transform)
                Register(child.gameObject, rec.Id, prefabAsset);
        }

        /// <summary>Adds a prefab (asset) referenced by a value, under the inactive container.</summary>
        void RegisterPrefab(GameObject anyInPrefab)
        {
            var root = anyInPrefab.transform.root.gameObject;
            if (goMap.ContainsKey(root)) return;
            if (prefabContainer == null)
            {
                prefabContainer = new ObjRecord
                {
                    Id = records.Count,
                    Parent = -1,
                    Go = null,
                    Name = "__VRC2Sbox_Prefabs",
                    Active = false
                };
                records.Add(prefabContainer);
                ctx.Report.Info("Prefabs referenced by scripts are exported under the inactive '__VRC2Sbox_Prefabs' object.");
            }
            PrepareLods(root);
            Register(root, prefabContainer.Id, true);
            ctx.Report.Info("Referenced prefab exported: " + AssetDatabase.GetAssetPath(root));
        }

        // ------------------------------------------------------------------ Reference resolution

        public bool TryGetObjectId(GameObject go, out int id)
        {
            id = -1;
            if (go == null) return false;
            ObjRecord rec;
            if (!goMap.TryGetValue(go, out rec) && EditorUtility.IsPersistent(go))
            {
                RegisterPrefab(go);
                goMap.TryGetValue(go, out rec);
            }
            if (rec == null) return false;
            id = rec.Id;
            return true;
        }

        public bool TryGetComponentRef(Component c, out int id, out int index, out string ctype)
        {
            id = -1;
            index = -1;
            ctype = null;
            if (c == null) return false;
            CompPlan plan;
            if (!compMap.TryGetValue(c, out plan))
            {
                // UdonSharp proxy not bound during planning: resolve through its UdonBehaviour.
                if (UdonBridge.IsUdonSharpProxy(c))
                {
                    var backing = UdonBridge.GetBacking(c);
                    if (backing != null && compMap.TryGetValue(backing, out plan)) compMap[c] = plan;
                }
                if (plan == null && EditorUtility.IsPersistent(c))
                {
                    RegisterPrefab(c.gameObject);
                    if (!compMap.TryGetValue(c, out plan) && UdonBridge.IsUdonSharpProxy(c))
                    {
                        var backing = UdonBridge.GetBacking(c);
                        if (backing != null) compMap.TryGetValue(backing, out plan);
                    }
                }
            }
            if (plan == null) return false;
            id = plan.Owner.Id;
            index = plan.Index;
            ctype = plan.CType;
            return true;
        }

        // ------------------------------------------------------------------ Export

        public void Run()
        {
            var scene = SceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects();

            foreach (var ext in ctx.Extensions)
            {
                try { ext.BeginScene(ctx); }
                catch (Exception e) { ctx.Report.Warn(ext.Key + ": BeginScene error (" + e.Message + ")."); }
            }

            ctx.Stage("Analyzing scene", 0.02f, 0.13f);
            foreach (var r in roots) PrepareLods(r);
            for (int i = 0; i < roots.Length; i++)
            {
                ctx.Progress(roots[i].name, (float)i / Math.Max(1, roots.Length));
                Register(roots[i], -1, false);
            }

            ctx.Stage("Exporting objects", 0.15f, 0.7f);
            var objects = new JArr();
            for (int i = 0; i < records.Count; i++) // records may grow (referenced prefabs)
            {
                if ((i & 15) == 0) ctx.Progress(records[i].Name + " (" + i + "/" + records.Count + ")", (float)i / records.Count);
                objects.Add(BuildObject(records[i]));
            }

            ctx.Stage("Scene settings", 0.85f, 0.05f);
            var world = new JObj()
                .Add("format", "vrc2sbox/1")
                .Add("name", string.IsNullOrEmpty(ctx.Settings.worldName) ? scene.name : ctx.Settings.worldName)
                .Add("units", new JObj().Add("meter", SboxSpace.METER))
                .Add("scene", BuildSceneSettings())
                .Add("descriptor", BuildDescriptor())
                .Add("objects", objects);

            var extensions = new JObj();
            foreach (var ext in ctx.Extensions)
            {
                try
                {
                    var section = ext.EndScene(ctx);
                    if (section != null) extensions.Add(ext.Key, section);
                }
                catch (Exception e) { ctx.Report.Warn(ext.Key + ": EndScene error (" + e.Message + ")."); }
            }
            world.Add("extensions", extensions);

            if (LightmapSettings.lightmaps != null && LightmapSettings.lightmaps.Length > 0)
                ctx.Report.Warn("The scene uses " + LightmapSettings.lightmaps.Length + " lightmap(s): baked lighting is not transferred, plan to light the scene in s&box.");
            if (descriptor == null)
                ctx.Report.Warn("No VRC Scene Descriptor found: descriptor = null.");

            ctx.WriteText(System.IO.Path.Combine(ctx.WorldDir, "world.json"), JsonWriter.Write(world, true));
        }

        JObj BuildObject(ObjRecord rec)
        {
            var o = new JObj()
                .Add("id", rec.Id)
                .Add("parent", rec.Parent)
                .Add("name", rec.Name)
                .Add("active", rec.Active);

            if (rec.Go == null)
            {
                o.Add("layer", 0).Add("tag", "Untagged")
                    .Add("pos", new[] { 0f, 0f, 0f })
                    .Add("rot", new[] { 0f, 0f, 0f, 1f })
                    .Add("scale", new[] { 1f, 1f, 1f })
                    .Add("components", new JArr());
                return o;
            }

            var go = rec.Go;
            var t = go.transform;
            string tag;
            try
            {
                tag = go.tag;
            }
            catch (Exception)
            {
                tag = "Untagged";
            }
            o.Add("layer", go.layer)
                .Add("tag", tag)
                .Add("pos", SboxSpace.Arr(SboxSpace.Pos(t.localPosition)))
                .Add("rot", SboxSpace.Arr(SboxSpace.Rot(t.localRotation)))
                .Add("scale", SboxSpace.Arr(SboxSpace.Scale(t.localScale)));

            var comps = new JArr();
            foreach (var p in rec.Comps) comps.Add(ctx.Components.Build(p));
            o.Add("components", comps);
            return o;
        }

        JObj BuildSceneSettings()
        {
            Color ambient = RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Flat
                ? RenderSettings.ambientLight
                : RenderSettings.ambientSkyColor;
            var al = ambient.linear;
            var fc = RenderSettings.fogColor.linear;

            float start = 0f, end = 0f;
            switch (RenderSettings.fogMode)
            {
                case FogMode.Linear:
                    start = RenderSettings.fogStartDistance;
                    end = RenderSettings.fogEndDistance;
                    break;
                case FogMode.Exponential:
                    end = RenderSettings.fogDensity > 0f ? 2.3026f / RenderSettings.fogDensity : 0f; // ~90% fog
                    break;
                default:
                    end = RenderSettings.fogDensity > 0f ? 1.5174f / RenderSettings.fogDensity : 0f;
                    break;
            }
            if (RenderSettings.fog && RenderSettings.fogMode != FogMode.Linear)
                ctx.Report.Info("Exponential fog converted to approximate linear fog (0 -> " + end.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m).");

            string sky = null;
            if (RenderSettings.skybox != null) sky = ctx.Materials.ExportSky(RenderSettings.skybox);

            return new JObj()
                .Add("ambientColor", new[] { al.r, al.g, al.b })
                .Add("ambientIntensity", RenderSettings.ambientIntensity)
                .Add("fog", new JObj()
                    .Add("enabled", RenderSettings.fog)
                    .Add("color", new[] { fc.r, fc.g, fc.b })
                    .Add("start", SboxSpace.Length(start))
                    .Add("end", SboxSpace.Length(end)))
                .Add("skyboxMaterial", sky);
        }

        object BuildDescriptor()
        {
            if (descriptor == null) return null;
            var spawns = new JArr();
            foreach (var o in Refl.ToList(Refl.Get(descriptor, "spawns")))
            {
                var t = o as Transform;
                if (t == null) continue;
                int id;
                if (TryGetObjectId(t.gameObject, out id)) spawns.Add(id);
                else ctx.Report.Warn("Spawn point '" + t.name + "' not exported (object excluded).");
            }
            if (spawns.Count == 0)
            {
                int id;
                if (TryGetObjectId(descriptor.gameObject, out id)) spawns.Add(id);
            }

            object orderObj = Refl.Get(descriptor, "spawnOrder", "SpawnOrder");
            string order = orderObj != null ? orderObj.ToString() : "Sequential";
            if (order == "First")
            {
                // "First" does not exist in the contract: a single spawn point in Sequential mode is equivalent.
                if (spawns.Count > 1) spawns.RemoveRange(1, spawns.Count - 1);
                order = "Sequential";
            }
            if (order != "Sequential" && order != "Random" && order != "Demo") order = "Sequential";

            return new JObj()
                .Add("spawns", spawns)
                .Add("respawnHeight", Refl.GetAs<float>(descriptor, -100f, "RespawnHeightY", "respawnHeightY"))
                .Add("spawnOrder", order);
        }
    }
}
