using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>Planned component: its position ("index") in its object's "components" array is fixed before encoding.</summary>
    internal sealed class CompPlan
    {
        public Component Source;
        public string Kind;
        public string CType;
        public int Index;
        public ObjRecord Owner;
        public Type UdonSharpClass;
        public Component Proxy;
        /// <summary>Extension that claimed this component (Kind = claimed type), SPEC §9.</summary>
        public ExtensionExporter Extension;
    }

    /// <summary>Converts Unity / VRChat components into JSON entries (SPEC §3).</summary>
    internal sealed class ComponentExporter
    {
        readonly ExportContext ctx;

        public ComponentExporter(ExportContext ctx)
        {
            this.ctx = ctx;
        }

        static bool Is(Type t, params string[] fullNames)
        {
            foreach (var n in fullNames)
                if (Refl.IsOrSubclassOf(t, n)) return true;
            return false;
        }

        public static bool IsSceneDescriptor(Type t)
        {
            return Is(t, "VRC.SDKBase.VRC_SceneDescriptor", "VRC.SDK3.Components.VRCSceneDescriptor");
        }

        // ------------------------------------------------------------------ Planning

        /// <summary>
        /// Decides whether/how a component is exported. Returns null for a skipped component (Transform, MeshFilter,
        /// UdonSharp proxy...). alias: another component bound to the same entry (UdonSharp proxy of an UdonBehaviour).
        /// </summary>
        public CompPlan Plan(Component c, ObjRecord rec, out Component alias)
        {
            alias = null;
            var go = c.gameObject;
            var t = c.GetType();
            var s = ctx.Settings;

            if (c is Transform || c is MeshFilter) return null;
            if (UdonBridge.IsUdonSharpProxy(c)) return null; // represented by its UdonBehaviour
            if (Is(t, "VRC.Core.PipelineManager")) return null;
            if (c is LODGroup) return null; // only LOD0 is exported (see SceneExporter)
            if (IsSceneDescriptor(t))
            {
                ctx.Scene.SetDescriptor(c);
                return null;
            }

            if (c is MeshRenderer mr)
            {
                if (ctx.Scene.IsLodSkipped(mr))
                {
                    ctx.Report.Obj(go, "MeshRenderer of LOD > 0 skipped.");
                    return null;
                }
                if (HasTextMeshPro(go))
                {
                    ctx.Report.Unsupported(go, "TextMeshPro (3D text): text mesh not exported");
                    return null;
                }
                var mf = c.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null)
                {
                    ctx.Report.Obj(go, "MeshRenderer without MeshFilter/mesh: skipped.");
                    return null;
                }
                return Make(c, rec, "MeshRenderer");
            }
            if (c is SkinnedMeshRenderer smr)
            {
                if (ctx.Scene.IsLodSkipped(smr)) return null;
                if (smr.sharedMesh == null)
                {
                    ctx.Report.Obj(go, "SkinnedMeshRenderer without mesh: skipped.");
                    return null;
                }
                return Make(c, rec, "SkinnedMeshRenderer");
            }
            if (c is Terrain)
                return s.terrainToMesh ? Make(c, rec, "Terrain") : Unsupported(c, rec);
            if (c is TerrainCollider)
                return s.terrainToMesh ? Make(c, rec, "TerrainCollider") : Unsupported(c, rec);
            if (c is BoxCollider) return Make(c, rec, "BoxCollider");
            if (c is SphereCollider) return Make(c, rec, "SphereCollider");
            if (c is CapsuleCollider) return Make(c, rec, "CapsuleCollider");
            if (c is MeshCollider mc)
            {
                if (mc.sharedMesh == null)
                {
                    ctx.Report.Obj(go, "MeshCollider without mesh: skipped.");
                    return null;
                }
                return Make(c, rec, "MeshCollider");
            }
            if (c is Rigidbody) return Make(c, rec, "Rigidbody");
            if (c is Light light)
            {
                if (light.lightmapBakeType == LightmapBakeType.Baked && !s.includeBakedLights)
                {
                    ctx.Report.Obj(go, "baked light skipped (option).");
                    return null;
                }
                return Make(c, rec, "Light");
            }
            if (c is AudioSource) return Make(c, rec, "AudioSource");
            if (c is Camera) return Make(c, rec, "Camera");

            // Extensions (SPEC §9) are asked first, so they can replace UdonSharp systems with native implementations.
            if (ctx.Extensions != null && ctx.Extensions.Count > 0)
            {
                bool isUdon = UdonBridge.IsUdonBehaviour(c);
                Type extClass = isUdon ? UdonBridge.GetUdonSharpClass(c) : null;
                foreach (var ext in ctx.Extensions)
                {
                    string ctype;
                    string kind;
                    try { kind = ext.Claim(c, extClass, out ctype); }
                    catch (Exception e) { ctx.Report.Obj(go, ext.Key + ": claim error (" + e.Message + ")."); continue; }
                    if (string.IsNullOrEmpty(kind)) continue;
                    var ep = Make(c, rec, kind);
                    ep.Extension = ext;
                    ep.UdonSharpClass = extClass;
                    ep.CType = ctype ?? (extClass != null ? extClass.FullName : t.FullName);
                    if (extClass != null)
                    {
                        ep.Proxy = UdonBridge.FindProxy(c);
                        alias = ep.Proxy;
                    }
                    return ep;
                }
            }

            if (UdonBridge.IsUdonBehaviour(c))
            {
                var usClass = UdonBridge.GetUdonSharpClass(c);
                Component proxy = usClass != null ? UdonBridge.FindProxy(c) : null;
                alias = proxy;
                if (usClass != null && s.transpileUdonSharp)
                {
                    string converted = ctx.Transpiler.Request(usClass, go);
                    if (converted != null)
                    {
                        var p = Make(c, rec, "UdonSharp");
                        p.CType = converted;
                        p.UdonSharpClass = usClass;
                        p.Proxy = proxy;
                        return p;
                    }
                    ctx.Report.Obj(go, "UdonSharp '" + usClass.Name + "' not transpiled: run by the Udon VM.");
                }
                var u = Make(c, rec, "UdonBehaviour");
                u.CType = "VRC.Udon.UdonBehaviour";
                u.UdonSharpClass = usClass;
                u.Proxy = proxy;
                return u;
            }

            if (Is(t, "VRC.SDKBase.VRC_Pickup", "VRC.SDK3.Components.VRCPickup")) return Make(c, rec, "VRCPickup");
            if (Is(t, "VRC.SDK3.Components.VRCObjectSync", "VRC.SDKBase.VRC_ObjectSync")) return Make(c, rec, "VRCObjectSync");
            if (Is(t, "VRC.SDKBase.VRCStation", "VRC.SDKBase.VRC_Station", "VRC.SDK3.Components.VRCStation")) return Make(c, rec, "VRCStation");
            if (Is(t, "VRC.SDKBase.VRC_MirrorReflection", "VRC.SDK3.Components.VRCMirrorReflection")) return Make(c, rec, "VRCMirror");
            if (Is(t, "VRC.SDKBase.VRC_AvatarPedestal", "VRC.SDK3.Components.VRCAvatarPedestal")) return Make(c, rec, "VRCAvatarPedestal");
            if (Is(t, "VRC.SDKBase.VRC_PortalMarker", "VRC.SDK3.Components.VRCPortalMarker")) return Make(c, rec, "VRCPortal");

            return Unsupported(c, rec);
        }

        static bool HasTextMeshPro(GameObject go)
        {
            foreach (var c in go.GetComponents<Component>())
                if (c != null && c.GetType().FullName != null && c.GetType().FullName.StartsWith("TMPro.", StringComparison.Ordinal)) return true;
            return false;
        }

        static CompPlan Make(Component c, ObjRecord rec, string kind)
        {
            return new CompPlan { Source = c, Kind = kind, CType = c.GetType().FullName, Owner = rec };
        }

        CompPlan Unsupported(Component c, ObjRecord rec)
        {
            ctx.Report.Unsupported(c.gameObject, c.GetType().FullName);
            return Make(c, rec, "Unsupported");
        }

        // ------------------------------------------------------------------ JSON building

        public JObj Build(CompPlan p)
        {
            try
            {
                var j = BuildInternal(p);
                if (j != null)
                {
                    ctx.Report.Components++;
                    return j;
                }
            }
            catch (Exception e)
            {
                ctx.Report.Obj(p.Source.gameObject, p.Kind + ": export error (" + e.Message + ").");
                Debug.LogException(e);
            }
            // The index must stay stable: write an "Unsupported" entry instead.
            return UnsupportedJson(p.Source);
        }

        static JObj UnsupportedJson(Component c)
        {
            return new JObj().Add("type", "Unsupported").Add("unityType", c.GetType().FullName);
        }

        JObj BuildInternal(CompPlan p)
        {
            var c = p.Source;
            var go = c.gameObject;
            if (p.Extension != null)
            {
                var ej = p.Extension.Export(c, p.UdonSharpClass, ctx);
                if (ej == null) ctx.Report.Obj(go, p.Extension.Key + ": component not exported.");
                return ej;
            }
            switch (p.Kind)
            {
                case "MeshRenderer":
                {
                    var mr = (MeshRenderer)c;
                    var mesh = c.GetComponent<MeshFilter>().sharedMesh;
                    var vmats = ExportMaterials(mr.sharedMaterials);
                    var model = ctx.Meshes.ExportRender(ctx.Meshes.Read(mesh), vmats, mesh.name, NameUtil.ObjectKey(mesh), go);
                    if (model == null)
                    {
                        ctx.Report.Obj(go, "mesh '" + mesh.name + "' cannot be exported.");
                        return null;
                    }
                    return Renderer("MeshRenderer", model, vmats, mr);
                }
                case "SkinnedMeshRenderer":
                {
                    var smr = (SkinnedMeshRenderer)c;
                    var vmats = ExportMaterials(smr.sharedMaterials);
                    var model = ctx.Meshes.ExportRender(ctx.Meshes.ReadSkinned(smr), vmats, smr.sharedMesh.name + "_skinned", "skinned:" + NameUtil.ObjectKey(smr), go);
                    if (model == null) return null;
                    ctx.Report.Obj(go, "SkinnedMeshRenderer exported as a static mesh (current pose, no animation or blendshapes).");
                    return Renderer("MeshRenderer", model, vmats, smr);
                }
                case "Terrain":
                {
                    var terrain = (Terrain)c;
                    var td = terrain.terrainData;
                    if (td == null) return null;
                    string vmat = ctx.Materials.ExportTerrain(terrain);
                    var vmats = new[] { vmat };
                    var model = ctx.Meshes.ExportRender(ctx.Meshes.ReadTerrain(td), vmats, td.name + "_terrain", "terrain:" + NameUtil.ObjectKey(td), go);
                    if (model == null) return null;
                    if (td.treeInstanceCount > 0 || td.detailPrototypes.Length > 0)
                        ctx.Report.Obj(go, "terrain: trees and details (grass) not exported.");
                    return new JObj().Add("type", "MeshRenderer").Add("model", model).Add("materials", new JArr(vmats))
                        .Add("castShadows", true)
                        .Add("enabled", terrain.enabled && terrain.drawHeightmap);
                }
                case "TerrainCollider":
                {
                    var tc = (TerrainCollider)c;
                    var td = tc.terrainData;
                    if (td == null) return null;
                    var model = ctx.Meshes.ExportCollider(ctx.Meshes.ReadTerrain(td), false, td.name + "_terrain", "terrain:" + NameUtil.ObjectKey(td));
                    if (model == null) return null;
                    return new JObj().Add("type", "MeshCollider").Add("model", model).Add("convex", false)
                        .Add("isTrigger", tc.isTrigger).Add("enabled", tc.enabled);
                }
                case "BoxCollider":
                {
                    var b = (BoxCollider)c;
                    return new JObj().Add("type", "BoxCollider")
                        .Add("center", SboxSpace.Arr(SboxSpace.Pos(b.center)))
                        .Add("size", SboxSpace.Arr(SboxSpace.Size(b.size)))
                        .Add("isTrigger", b.isTrigger).Add("enabled", b.enabled);
                }
                case "SphereCollider":
                {
                    var sc = (SphereCollider)c;
                    return new JObj().Add("type", "SphereCollider")
                        .Add("center", SboxSpace.Arr(SboxSpace.Pos(sc.center)))
                        .Add("radius", SboxSpace.Length(sc.radius))
                        .Add("isTrigger", sc.isTrigger).Add("enabled", sc.enabled);
                }
                case "CapsuleCollider":
                {
                    var cc = (CapsuleCollider)c;
                    return new JObj().Add("type", "CapsuleCollider")
                        .Add("center", SboxSpace.Arr(SboxSpace.Pos(cc.center)))
                        .Add("radius", SboxSpace.Length(cc.radius))
                        .Add("height", SboxSpace.Length(cc.height))
                        .Add("direction", SboxSpace.CapsuleAxis(cc.direction))
                        .Add("isTrigger", cc.isTrigger).Add("enabled", cc.enabled);
                }
                case "MeshCollider":
                {
                    var mc = (MeshCollider)c;
                    var mesh = mc.sharedMesh;
                    var model = ctx.Meshes.ExportCollider(ctx.Meshes.Read(mesh), mc.convex, mesh.name, NameUtil.ObjectKey(mesh));
                    if (model == null) return null;
                    return new JObj().Add("type", "MeshCollider").Add("model", model).Add("convex", mc.convex)
                        .Add("isTrigger", mc.isTrigger).Add("enabled", mc.enabled);
                }
                case "Rigidbody":
                {
                    var rb = (Rigidbody)c;
                    return new JObj().Add("type", "Rigidbody").Add("mass", rb.mass).Add("useGravity", rb.useGravity)
                        .Add("isKinematic", rb.isKinematic).Add("drag", rb.drag).Add("angularDrag", rb.angularDrag);
                }
                case "Light":
                    return BuildLight((Light)c);
                case "AudioSource":
                {
                    var a = (AudioSource)c;
                    string clip = a.clip != null ? ctx.Audio.Export(a.clip) : null;
                    return new JObj().Add("type", "AudioSource").Add("clip", clip).Add("volume", a.volume).Add("pitch", a.pitch)
                        .Add("loop", a.loop).Add("playOnAwake", a.playOnAwake).Add("spatialBlend", a.spatialBlend)
                        .Add("minDistance", SboxSpace.Length(a.minDistance)).Add("maxDistance", SboxSpace.Length(a.maxDistance))
                        .Add("enabled", a.enabled);
                }
                case "Camera":
                    return new JObj().Add("type", "Camera").Add("enabled", false);
                case "UdonBehaviour":
                    return BuildUdonBehaviour(p);
                case "UdonSharp":
                    return BuildUdonSharp(p);
                case "VRCPickup":
                {
                    string autoHold = "AutoDetect";
                    object ah = Refl.Get(c, "AutoHold", "autoHold");
                    if (ah != null && (ah.ToString() == "Yes" || ah.ToString() == "No")) autoHold = ah.ToString();
                    return new JObj().Add("type", "VRCPickup").Add("autoHold", autoHold)
                        .Add("pickupable", Refl.GetAs<bool>(c, true, "pickupable"))
                        .Add("interactionText", Refl.GetAs<string>(c, "", "InteractionText", "interactionText"))
                        .Add("useText", Refl.GetAs<string>(c, "", "UseText", "useText"))
                        .Add("disallowTheft", Refl.GetAs<bool>(c, false, "DisallowTheft", "disallowTheft"))
                        .Add("proximity", Refl.GetAs<float>(c, 2f, "proximity"));
                }
                case "VRCObjectSync":
                    return new JObj().Add("type", "VRCObjectSync")
                        .Add("allowCollisionOwnershipTransfer", Refl.GetAs<bool>(c, false, "AllowCollisionOwnershipTransfer"));
                case "VRCStation":
                    return new JObj().Add("type", "VRCStation")
                        .Add("seatedPose", Refl.GetAs<bool>(c, true, "seated"))
                        .Add("disableStationExit", Refl.GetAs<bool>(c, false, "disableStationExit"))
                        .Add("entryTransform", TransformId(Refl.Get(c, "stationEnterPlayerLocation") as Transform))
                        .Add("exitTransform", TransformId(Refl.Get(c, "stationExitPlayerLocation") as Transform))
                        .Add("canUseStationFromStation", Refl.GetAs<bool>(c, true, "canUseStationFromStation"));
                case "VRCMirror":
                    ctx.Report.Obj(go, "VRCMirrorReflection: exported as a stub (no mirrors in s&box).");
                    return new JObj().Add("type", "VRCMirror");
                case "VRCAvatarPedestal":
                    ctx.Report.Obj(go, "VRCAvatarPedestal: stub.");
                    return new JObj().Add("type", "VRCAvatarPedestal");
                case "VRCPortal":
                    ctx.Report.Obj(go, "VRCPortalMarker: stub.");
                    return new JObj().Add("type", "VRCPortal");
                default:
                    return UnsupportedJson(c);
            }
        }

        string[] ExportMaterials(Material[] mats)
        {
            if (mats == null) return new string[0];
            var r = new string[mats.Length];
            for (int i = 0; i < mats.Length; i++) r[i] = ctx.Materials.Export(mats[i]);
            return r;
        }

        static JObj Renderer(string type, string model, string[] vmats, Renderer r)
        {
            return new JObj().Add("type", type).Add("model", model).Add("materials", new JArr(vmats.Cast<object>()))
                .Add("castShadows", r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)
                .Add("enabled", r.enabled);
        }

        object TransformId(Transform t)
        {
            if (t == null) return null;
            int id;
            if (ctx.Scene.TryGetObjectId(t.gameObject, out id)) return id;
            return null;
        }

        JObj BuildLight(Light l)
        {
            string lt;
            switch (l.type)
            {
                case LightType.Directional: lt = "Directional"; break;
                case LightType.Point: lt = "Point"; break;
                case LightType.Spot: lt = "Spot"; break;
                default: lt = "Area"; break;
            }
            var col = l.color.linear;
            bool baked = l.lightmapBakeType == LightmapBakeType.Baked;
            if (baked) ctx.Report.Obj(l.gameObject, "baked light exported (bakedOnly=true): lightmaps are not transferred.");
            if (lt == "Area") ctx.Report.Obj(l.gameObject, "area light: approximated by the runtime.");
            return new JObj().Add("type", "Light").Add("lightType", lt)
                .Add("color", new[] { col.r, col.g, col.b })
                .Add("intensity", l.intensity)
                .Add("range", SboxSpace.Length(l.range))
                .Add("spotAngle", l.spotAngle)
                .Add("shadows", l.shadows != LightShadows.None)
                .Add("bakedOnly", baked)
                .Add("enabled", l.enabled);
        }

        // ------------------------------------------------------------------ Udon

        JObj BuildUdonBehaviour(CompPlan p)
        {
            var c = p.Source;
            var go = c.gameObject;
            string program = ctx.Udon.Export(c);
            if (program == null)
            {
                ctx.Report.Unsupported(go, "UdonBehaviour without an exportable program");
                return UnsupportedJson(c);
            }
            var vars = new JObj();
            foreach (var kv in UdonBridge.GetPublicVariables(c, ctx.Report))
                vars.Add(kv.Key, ctx.Values.Encode(kv.Value, null, go, go.name + "." + kv.Key));
            ctx.Report.UdonBehavioursVm++;
            return new JObj().Add("type", "UdonBehaviour").Add("program", program)
                .Add("syncMode", UdonBridge.GetSyncMode(c))
                .Add("interactText", UdonBridge.GetInteractText(c))
                .Add("proximity", UdonBridge.GetProximity(c))
                .Add("publicVars", vars)
                .Add("enabled", ((Behaviour)c).enabled);
        }

        JObj BuildUdonSharp(CompPlan p)
        {
            var c = p.Source;
            var go = c.gameObject;
            var fields = new JObj();
            Dictionary<string, object> publicVars = null;
            if (p.Proxy == null)
            {
                publicVars = new Dictionary<string, object>();
                foreach (var kv in UdonBridge.GetPublicVariables(c, ctx.Report)) publicVars[kv.Key] = kv.Value;
                ctx.Report.Obj(go, "UdonSharp proxy not found: values read from UdonBehaviour.publicVariables.");
            }

            foreach (var f in SerializedFields(p.UdonSharpClass))
            {
                if (fields.Has(f.Name)) continue;
                object value = null;
                bool found = false;
                if (p.Proxy != null)
                {
                    try
                    {
                        value = f.GetValue(p.Proxy);
                        found = true;
                    }
                    catch (Exception)
                    {
                        found = false;
                    }
                }
                else if (publicVars != null && publicVars.TryGetValue(f.Name, out value))
                {
                    found = true;
                }
                if (!found) continue;
                fields.Add(f.Name, ctx.Values.Encode(value, f.FieldType, go, p.UdonSharpClass.Name + "." + f.Name));
            }

            ctx.Report.UdonSharpTranspiled++;
            return new JObj().Add("type", "UdonSharp").Add("class", p.CType)
                .Add("syncMode", UdonBridge.GetSyncMode(c))
                .Add("interactText", UdonBridge.GetInteractText(c))
                .Add("proximity", UdonBridge.GetProximity(c))
                .Add("fields", fields)
                .Add("enabled", ((Behaviour)c).enabled);
        }

        /// <summary>Serialized fields of an UdonSharp class (from base to derived class, excluding UdonSharpBehaviour).</summary>
        public static List<FieldInfo> SerializedFields(Type t)
        {
            var chain = new List<Type>();
            for (var cur = t; cur != null && UdonBridge.IsUdonSharpBehaviourType(cur); cur = cur.BaseType) chain.Add(cur);
            chain.Reverse();
            var result = new List<FieldInfo>();
            foreach (var type in chain)
            {
                var fs = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .OrderBy(f => f.MetadataToken);
                foreach (var f in fs)
                {
                    if (f.IsStatic || f.IsLiteral || f.IsInitOnly || f.IsNotSerialized) continue;
                    if (f.Name.IndexOf('<') >= 0) continue;
                    bool serialized = f.IsPublic || f.IsDefined(typeof(SerializeField), true);
                    if (!serialized) continue;
                    result.Add(f);
                }
            }
            return result;
        }
    }
}
