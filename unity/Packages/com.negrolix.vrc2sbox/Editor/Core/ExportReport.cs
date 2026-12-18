using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>Export report: everything that was approximated, skipped or unsupported, grouped by object.</summary>
    internal sealed class ExportReport
    {
        readonly List<string> infos = new List<string>();
        readonly List<string> warnings = new List<string>();
        readonly List<string> errors = new List<string>();
        readonly SortedDictionary<string, List<string>> perObject = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        readonly SortedDictionary<string, int> unsupportedCounts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly List<string> files = new List<string>();
        readonly HashSet<string> once = new HashSet<string>();

        public int Objects, PrefabObjects, Components, Meshes, Materials, Textures, GeneratedTextures, Sounds;
        public int UdonPrograms, UdonBehavioursVm, UdonSharpTranspiled, TranspiledScripts, GeneratedPartials;
        public DateTime Start = DateTime.Now;
        public string WorldName = "";
        public string OutputDir = "";
        public bool Cancelled;

        public int WarningCount { get { return warnings.Count + perObject.Values.Sum(l => l.Count); } }
        public int ErrorCount { get { return errors.Count; } }

        public void Info(string msg)
        {
            infos.Add(msg);
        }

        /// <summary>Info shown only once per key.</summary>
        public void InfoOnce(string key, string msg)
        {
            if (once.Add("i:" + key)) infos.Add(msg);
        }

        public void Warn(string msg)
        {
            warnings.Add(msg);
        }

        public void WarnOnce(string key, string msg)
        {
            if (once.Add("w:" + key)) warnings.Add(msg);
        }

        public void Error(string msg)
        {
            errors.Add(msg);
            Debug.LogError("[VRC2Sbox] " + msg);
        }

        public void Obj(GameObject go, string msg)
        {
            string key = NameUtil.PathOf(go);
            List<string> list;
            if (!perObject.TryGetValue(key, out list))
            {
                list = new List<string>();
                perObject[key] = list;
            }
            if (!list.Contains(msg)) list.Add(msg);
        }

        public void Unsupported(GameObject go, string what)
        {
            int n;
            unsupportedCounts.TryGetValue(what, out n);
            unsupportedCounts[what] = n + 1;
            Obj(go, "unsupported: " + what);
        }

        public void File(string relPath)
        {
            files.Add(relPath);
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("VRC2Sbox - export report");
            sb.AppendLine("========================");
            sb.AppendLine("World      : " + WorldName);
            sb.AppendLine("Output     : " + OutputDir);
            sb.AppendLine("Date       : " + Start.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            sb.AppendLine("Duration   : " + (DateTime.Now - Start).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
            if (Cancelled) sb.AppendLine("*** EXPORT CANCELLED BY USER (incomplete output) ***");
            sb.AppendLine();
            sb.AppendLine("Statistics");
            sb.AppendLine("----------");
            sb.AppendLine("Objects                  : " + Objects + " (" + PrefabObjects + " from referenced prefabs)");
            sb.AppendLine("Exported components      : " + Components);
            sb.AppendLine("Models (.vmdl)           : " + Meshes);
            sb.AppendLine("Materials (.vmat)        : " + Materials);
            sb.AppendLine("Textures                 : " + Textures + " (" + GeneratedTextures + " generated)");
            sb.AppendLine("Sounds                   : " + Sounds);
            sb.AppendLine("Udon programs (VM)       : " + UdonPrograms + " (" + UdonBehavioursVm + " UdonBehaviour)");
            sb.AppendLine("Transpiled UdonSharp     : " + UdonSharpTranspiled + " components, " + TranspiledScripts + " scripts, " + GeneratedPartials + " generated partials");
            sb.AppendLine("Warnings / errors        : " + WarningCount + " / " + ErrorCount);
            sb.AppendLine();

            if (errors.Count > 0)
            {
                sb.AppendLine("ERRORS");
                sb.AppendLine("------");
                foreach (var e in errors) sb.AppendLine("  ! " + e);
                sb.AppendLine();
            }

            if (unsupportedCounts.Count > 0)
            {
                sb.AppendLine("Unsupported items (occurrence count)");
                sb.AppendLine("------------------------------------");
                foreach (var kv in unsupportedCounts) sb.AppendLine("  " + kv.Value.ToString(CultureInfo.InvariantCulture).PadLeft(5) + "  " + kv.Key);
                sb.AppendLine();
            }

            if (warnings.Count > 0)
            {
                sb.AppendLine("General warnings");
                sb.AppendLine("----------------");
                foreach (var w in warnings) sb.AppendLine("  - " + w);
                sb.AppendLine();
            }

            if (perObject.Count > 0)
            {
                sb.AppendLine("Details per object");
                sb.AppendLine("------------------");
                foreach (var kv in perObject)
                {
                    sb.AppendLine("  " + kv.Key);
                    foreach (var m in kv.Value) sb.AppendLine("      - " + m);
                }
                sb.AppendLine();
            }

            if (infos.Count > 0)
            {
                sb.AppendLine("Information");
                sb.AppendLine("-----------");
                foreach (var i in infos) sb.AppendLine("  * " + i);
                sb.AppendLine();
            }

            sb.AppendLine("Files written (" + files.Count + ")");
            sb.AppendLine("---------------");
            foreach (var f in files) sb.AppendLine("  " + f);
            return sb.ToString();
        }

        public string Summary()
        {
            var sb = new StringBuilder();
            if (Cancelled) sb.AppendLine("Export CANCELLED (incomplete output).\n");
            else if (errors.Count > 0) sb.AppendLine("Export finished with " + errors.Count + " error(s).\n");
            else sb.AppendLine("Export finished.\n");
            sb.AppendLine("World : " + WorldName);
            sb.AppendLine(Objects + " objects, " + Components + " components");
            sb.AppendLine(Meshes + " models, " + Materials + " materials, " + Textures + " textures, " + Sounds + " sounds");
            sb.AppendLine(UdonPrograms + " Udon programs (VM), " + UdonSharpTranspiled + " transpiled UdonSharp components");
            sb.AppendLine(WarningCount + " warning(s)");
            if (unsupportedCounts.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Unsupported (top items):");
                foreach (var kv in unsupportedCounts.OrderByDescending(k => k.Value).Take(6))
                    sb.AppendLine("  " + kv.Key + " x" + kv.Value);
            }
            sb.AppendLine();
            sb.AppendLine("Details: export_report.txt");
            return sb.ToString();
        }
    }
}
