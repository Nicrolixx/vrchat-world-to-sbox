using System;
using System.Collections.Generic;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// Exports a compiled Udon program (SPEC §5) to &lt;world&gt;/udon/&lt;programName&gt;_&lt;hash&gt;.udonprog.json.
    /// One file per source program (deduplicated).
    /// </summary>
    internal sealed class UdonProgramExporter
    {
        readonly ExportContext ctx;
        readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        readonly HashSet<string> usedNames = new HashSet<string>();

        public UdonProgramExporter(ExportContext ctx)
        {
            this.ctx = ctx;
        }

        /// <summary>Exports the program of an UdonBehaviour. Returns the resource path, or null.</summary>
        public string Export(Component ub)
        {
            if (!UdonBridge.IsUdonBehaviour(ub)) return null;
            string name, error;
            UnityEngine.Object keyObj;
            object program = UdonBridge.RetrieveProgram(ub, out name, out keyObj, out error);
            if (program == null)
            {
                ctx.Report.Obj(ub.gameObject, "Udon program cannot be exported: " + error);
                return null;
            }
            string key = keyObj != null ? NameUtil.ObjectKey(keyObj) : "prog:" + name;
            string cached;
            if (cache.TryGetValue(key, out cached)) return cached;

            string res = null;
            try
            {
                var data = UdonBridge.ReadProgram(program, name, ctx.Report);
                res = Write(data, ub.gameObject);
            }
            catch (Exception e)
            {
                ctx.Report.Error("Udon program '" + name + "': " + e.Message);
            }
            cache[key] = res;
            return res;
        }

        string Write(UdonProgramData d, GameObject owner)
        {
            var heap = new JArr();
            foreach (var h in d.Heap)
            {
                heap.Add(new JObj()
                    .Add("addr", h.Address)
                    .Add("type", ctx.Values.DotNetName(h.Type))
                    .Add("value", ctx.Values.Encode(h.Value, h.Type, null, "udon:" + d.Name + "@" + h.Address)));
            }

            var symbols = new JObj();
            foreach (var kv in d.Symbols)
                if (!symbols.Has(kv.Key)) symbols.Add(kv.Key, kv.Value);

            var entry = new JObj();
            foreach (var kv in d.EntryPoints)
                if (!entry.Has(kv.Key)) entry.Add(kv.Key, kv.Value);

            var synced = new JArr();
            foreach (var kv in d.Synced)
                synced.Add(new JObj().Add("name", kv.Key).Add("interp", kv.Value));

            var json = new JObj()
                .Add("format", "udonprog/1")
                .Add("name", d.Name)
                .Add("bytecode", Convert.ToBase64String(d.ByteCode ?? new byte[0]))
                .Add("heapCapacity", d.HeapCapacity)
                .Add("heap", heap)
                .Add("symbols", symbols)
                .Add("exported", new JArr(d.Exported.ConvertAll(x => (object)x)))
                .Add("entryPoints", entry)
                .Add("synced", synced);

            string baseName = NameUtil.Unique(usedNames, NameUtil.Sanitize(d.Name) + "_" + NameUtil.Hash8(d.ByteCode));
            string file = baseName + ".udonprog.json";
            ctx.WriteText(ctx.Abs("udon", file), JsonWriter.Write(json, true));
            ctx.Report.UdonPrograms++;
            if (d.ByteCode == null || d.ByteCode.Length == 0)
                ctx.Report.Obj(owner, "Udon program '" + d.Name + "': empty bytecode.");
            return ctx.Res("udon", file);
        }
    }
}
