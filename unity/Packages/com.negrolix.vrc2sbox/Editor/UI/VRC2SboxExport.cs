using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VRC2Sbox.Exporter
{
    /// <summary>Export entry point (can also be called from a script: VRC2SboxExport.Run(settings)).</summary>
    public static class VRC2SboxExport
    {
        /// <summary>Validates the settings. Returns an error message, or null if everything is fine.</summary>
        public static string Validate(ExportSettings s)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Exit Play mode before exporting.";
            if (string.IsNullOrEmpty(s.sboxProjectPath)) return "Choose the s&box project folder.";
            string root;
            try
            {
                root = Path.GetFullPath(s.sboxProjectPath);
            }
            catch (Exception)
            {
                return "Invalid s&box project path.";
            }
            if (!Directory.Exists(root)) return "The s&box project folder does not exist:\n" + root;

            // Unity would compile the generated .cs files if they ended up in the Unity project's Assets/ or Packages/.
            string assets = Path.GetFullPath(Application.dataPath);
            string packages = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages"));
            if (IsUnder(root, assets) || IsUnder(root, packages))
                return "The s&box project must not be inside the Unity project's Assets/ or Packages/ (Unity would compile the generated code).";
            if (SceneManager.GetActiveScene().rootCount == 0) return "The active scene is empty.";
            return null;
        }

        static bool IsUnder(string path, string dir)
        {
            string p = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string d = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return p.StartsWith(d, StringComparison.OrdinalIgnoreCase);
        }

        public static bool HasSbproj(string root)
        {
            try
            {
                return Directory.Exists(root) && Directory.GetFiles(root, "*.sbproj", SearchOption.TopDirectoryOnly).Length > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static string ResolveWorldName(ExportSettings s)
        {
            string n = string.IsNullOrEmpty(s.worldName) ? SceneManager.GetActiveScene().name : s.worldName;
            return NameUtil.WorldName(n);
        }

        /// <summary>Runs the full export of the active scene. Returns true if there were no errors.</summary>
        public static bool Run(ExportSettings s, bool interactive = true)
        {
            string error = Validate(s);
            if (error != null)
            {
                if (interactive) EditorUtility.DisplayDialog("VRC2Sbox", error, "OK");
                else Debug.LogError("[VRC2Sbox] " + error);
                return false;
            }

            string world = ResolveWorldName(s);
            var ctx = new ExportContext(s, world);
            bool ok = false;
            try
            {
                ctx.Stage("Preparing", 0f, 0.02f);
                if (s.cleanOutput)
                {
                    SafeDelete(ctx.WorldDir, ctx.SboxRoot);
                    SafeDelete(ctx.CodeDir, ctx.SboxRoot);
                }
                Directory.CreateDirectory(ctx.WorldDir);

                if (!UdonBridge.SdkPresent)
                    ctx.Report.Info("VRChat Worlds SDK not detected (VRC2SBOX_UDON define missing): exporting geometry, materials, lights and sounds only.");
                else if (!UdonBridge.UdonSharpAvailable)
                    ctx.Report.Info("UdonSharp not detected: all UdonBehaviours go through the Udon VM.");
                if (!s.transpileUdonSharp)
                    ctx.Report.Info("UdonSharp transpilation disabled: UdonSharp scripts go through the Udon VM.");

                ctx.Scene.Run();

                ctx.Stage("Transpiling UdonSharp", 0.9f, 0.08f);
                ctx.Transpiler.WriteAll();
                ok = ctx.Report.ErrorCount == 0;
            }
            catch (OperationCanceledException)
            {
                ctx.Report.Cancelled = true;
            }
            catch (Exception e)
            {
                ctx.Report.Error("Unhandled exception: " + e.Message);
                Debug.LogException(e);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            string reportPath = Path.Combine(ctx.WorldDir, "export_report.txt");
            try
            {
                Directory.CreateDirectory(ctx.WorldDir);
                File.WriteAllText(reportPath, ctx.Report.ToText(), new System.Text.UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogError("[VRC2Sbox] Could not write the report: " + e.Message);
            }

            Debug.Log("[VRC2Sbox] " + ctx.Report.Summary().Replace("\n", " | ") + "\nReport: " + reportPath);
            if (interactive)
            {
                if (EditorUtility.DisplayDialog("VRC2Sbox", ctx.Report.Summary(), "Open report", "Close"))
                    EditorUtility.OpenWithDefaultApp(reportPath);
            }
            return ok && !ctx.Report.Cancelled;
        }

        /// <summary>Deletes an output folder, only if it is under the s&amp;box project root.</summary>
        static void SafeDelete(string dir, string root)
        {
            if (!Directory.Exists(dir)) return;
            if (!IsUnder(Path.GetFullPath(dir), Path.GetFullPath(root))) return;
            Directory.Delete(dir, true);
        }
    }
}
