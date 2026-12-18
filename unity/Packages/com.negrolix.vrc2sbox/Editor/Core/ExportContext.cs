using System;
using System.IO;
using System.Text;
using UnityEditor;

namespace VRC2Sbox.Exporter
{
    /// <summary>Shared export state: paths, settings, report and modules.</summary>
    internal sealed class ExportContext
    {
        public readonly ExportSettings Settings;
        public readonly ExportReport Report = new ExportReport();

        /// <summary>World name ([a-z0-9_]).</summary>
        public readonly string World;
        /// <summary>s&amp;box project root.</summary>
        public readonly string SboxRoot;
        /// <summary>&lt;sbox&gt;/Assets</summary>
        public readonly string AssetsDir;
        /// <summary>&lt;sbox&gt;/Assets/vrcworld/&lt;world&gt;</summary>
        public readonly string WorldDir;
        /// <summary>Resource path relative to Assets/: "vrcworld/&lt;world&gt;"</summary>
        public readonly string WorldRes;
        /// <summary>&lt;sbox&gt;/Code/VrcConverted/&lt;world&gt;</summary>
        public readonly string CodeDir;
        /// <summary>Root namespace of the transpiled code: "VrcConverted.&lt;world&gt;"</summary>
        public readonly string CodeNamespace;

        public TextureExporter Textures;
        public MaterialExporter Materials;
        public MeshExporter Meshes;
        public AudioExporter Audio;
        public ValueEncoder Values;
        public ComponentExporter Components;
        public UdonProgramExporter Udon;
        public UdonSharpTranspiler Transpiler;
        public SceneExporter Scene;
        /// <summary>Third-party system exporters (Light Volumes, AudioLink...), SPEC §9.</summary>
        public System.Collections.Generic.List<ExtensionExporter> Extensions;

        static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        string progressTitle = "VRC2Sbox";
        float progressBase, progressSpan = 1f;

        public ExportContext(ExportSettings settings, string world)
        {
            Settings = settings;
            World = world;
            SboxRoot = Path.GetFullPath(settings.sboxProjectPath);
            AssetsDir = Path.Combine(SboxRoot, "Assets");
            WorldRes = "vrcworld/" + world;
            WorldDir = Path.Combine(AssetsDir, "vrcworld", world);
            CodeDir = Path.Combine(SboxRoot, "Code", "VrcConverted", world);
            CodeNamespace = "VrcConverted." + world;
            Report.WorldName = world;
            Report.OutputDir = WorldDir;

            Textures = new TextureExporter(this);
            Materials = new MaterialExporter(this);
            Meshes = new MeshExporter(this);
            Audio = new AudioExporter(this);
            Values = new ValueEncoder(this);
            Components = new ComponentExporter(this);
            Udon = new UdonProgramExporter(this);
            Transpiler = new UdonSharpTranspiler(this);
            Scene = new SceneExporter(this);
            Extensions = ExtensionExporters.Create();
        }

        /// <summary>s&amp;box resource path (relative to Assets/, '/' separators).</summary>
        public string Res(string sub, string file)
        {
            return WorldRes + "/" + sub + "/" + file;
        }

        /// <summary>Absolute path inside the world folder.</summary>
        public string Abs(string sub, string file)
        {
            return Path.Combine(WorldDir, sub, file);
        }

        string Rel(string abs)
        {
            string root = SboxRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (abs.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return abs.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Replace('\\', '/');
            return abs;
        }

        public void WriteText(string absPath, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(absPath));
            File.WriteAllText(absPath, text, Utf8NoBom);
            Report.File(Rel(absPath));
        }

        public void WriteBytes(string absPath, byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(absPath));
            File.WriteAllBytes(absPath, data);
            Report.File(Rel(absPath));
        }

        public void CopyFile(string src, string absPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(absPath));
            File.Copy(src, absPath, true);
            Report.File(Rel(absPath));
        }

        /// <summary>Defines a progress stage: [start, start+span] of the global bar.</summary>
        public void Stage(string title, float start, float span)
        {
            progressTitle = "VRC2Sbox - " + title;
            progressBase = start;
            progressSpan = span;
            Progress(title, 0f);
        }

        /// <summary>Updates the bar (t in [0,1] within the current stage). Throws OperationCanceledException if cancelled.</summary>
        public void Progress(string info, float t)
        {
            float p = progressBase + progressSpan * Math.Max(0f, Math.Min(1f, t));
            if (EditorUtility.DisplayCancelableProgressBar(progressTitle, info ?? "", p))
                throw new OperationCanceledException();
        }
    }
}
