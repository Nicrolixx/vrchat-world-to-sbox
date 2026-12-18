using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// Plug-in point for third-party world systems (VRC Light Volumes, AudioLink, ...). See docs/SPEC.md §9.
    /// Every non-abstract subclass is discovered automatically (TypeCache) and instantiated once per export.
    /// An extension can:
    ///  - claim components (checked before the generic Udon/UdonSharp handling, so an UdonSharp system such as
    ///    AudioLink can be replaced by a native s&amp;box implementation instead of being transpiled / run by the VM);
    ///  - write a world-level section under world.json "extensions"[Key].
    /// </summary>
    internal abstract class ExtensionExporter
    {
        /// <summary>Key of the world-level section in world.json "extensions" (also used in logs).</summary>
        public abstract string Key { get; }

        /// <summary>Called once before the scene is walked.</summary>
        public virtual void BeginScene(ExportContext ctx) { }

        /// <summary>
        /// Return a component "type" (world.json) to claim this component, or null to let the default exporter handle it.
        /// udonSharpClass is the UdonSharp class when c is an UdonBehaviour backing an UdonSharp script (else null).
        /// ctype: full name of the s&amp;box-side UnityEngine.Component wrapper class used when scripts reference this
        /// component (e.g. "AudioLink.AudioLink"); null = the component's Unity full type name.
        /// </summary>
        public virtual string Claim(Component c, Type udonSharpClass, out string ctype)
        {
            ctype = null;
            return null;
        }

        /// <summary>Builds the JSON of a claimed component (must contain "type" = the claimed type). Values that reference
        /// objects/components/assets must be encoded with ctx.Values (SPEC §4) so the loader can resolve them.</summary>
        public virtual JObj Export(Component c, Type udonSharpClass, ExportContext ctx) => null;

        /// <summary>World-level section written to world.json "extensions"[Key]; null = nothing.</summary>
        public virtual JObj EndScene(ExportContext ctx) => null;
    }

    internal static class ExtensionExporters
    {
        public static List<ExtensionExporter> Create()
        {
            var list = new List<ExtensionExporter>();
            foreach (var t in TypeCache.GetTypesDerivedFrom(typeof(ExtensionExporter)))
            {
                if (t.IsAbstract) continue;
                try { list.Add((ExtensionExporter)Activator.CreateInstance(t)); }
                catch (Exception e) { Debug.LogWarning("[VRC2Sbox] extension " + t.Name + " not created: " + e.Message); }
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return list;
        }
    }
}
