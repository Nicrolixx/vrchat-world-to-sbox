using System.IO;
using UnityEditor;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>Tools/VRC2Sbox/Export World window.</summary>
    public class VRC2SboxWindow : EditorWindow
    {
        ExportSettings settings;
        Vector2 scroll;

        static readonly int[] TextureSizes = { 256, 512, 1024, 2048, 4096, 8192 };
        static readonly string[] TextureSizeLabels = { "256", "512", "1024", "2048", "4096", "8192" };

        [MenuItem("Tools/VRC2Sbox/Export World", false, 0)]
        public static void Open()
        {
            var w = GetWindow<VRC2SboxWindow>("VRC2Sbox");
            w.minSize = new Vector2(420, 520);
            w.Show();
        }

        void OnEnable()
        {
            settings = ExportSettings.Load();
        }

        void OnDisable()
        {
            if (settings != null) settings.Save();
        }

        void OnGUI()
        {
            if (settings == null) settings = ExportSettings.Load();
            scroll = EditorGUILayout.BeginScrollView(scroll);

            EditorGUILayout.LabelField("VRChat World -> s&box", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Exports the active scene (geometry, materials, sounds, components, Udon / UdonSharp).", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space();

            // SDK status
            if (!UdonBridge.SdkPresent)
                EditorGUILayout.HelpBox("VRChat Worlds SDK not detected: only geometry, materials, lights and sounds will be exported.", MessageType.Warning);
            else if (!UdonBridge.UdonSharpAvailable)
                EditorGUILayout.HelpBox("VRChat SDK detected, UdonSharp missing: UdonBehaviours will be exported for the Udon VM.", MessageType.Info);
            else
                EditorGUILayout.HelpBox("VRChat SDK + UdonSharp detected.", MessageType.None);

            EditorGUI.BeginChangeCheck();

            // s&box project
            EditorGUILayout.LabelField("Destination", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            settings.sboxProjectPath = EditorGUILayout.TextField("s&box project", settings.sboxProjectPath);
            if (GUILayout.Button("...", GUILayout.Width(28)))
            {
                string start = Directory.Exists(settings.sboxProjectPath) ? settings.sboxProjectPath : "";
                string picked = EditorUtility.OpenFolderPanel("s&box project folder (containing the .sbproj)", start, "");
                if (!string.IsNullOrEmpty(picked))
                {
                    settings.sboxProjectPath = picked;
                    GUI.FocusControl(null);
                }
            }
            EditorGUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(settings.sboxProjectPath) && Directory.Exists(settings.sboxProjectPath) && !VRC2SboxExport.HasSbproj(settings.sboxProjectPath))
                EditorGUILayout.HelpBox("No .sbproj file in this folder: make sure it is the root of the s&box project.", MessageType.Warning);

            settings.worldName = EditorGUILayout.TextField(new GUIContent("World name", "Empty = scene name"), settings.worldName);
            string world = VRC2SboxExport.ResolveWorldName(settings);
            EditorGUILayout.LabelField(" ", "Assets/vrcworld/" + world + "/   Code/VrcConverted/" + world + "/", EditorStyles.miniLabel);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Scene", EditorStyles.boldLabel);
            settings.includeInactive = EditorGUILayout.Toggle(new GUIContent("Include inactive objects", "Recommended: scripts often enable disabled objects."), settings.includeInactive);
            settings.includeBakedLights = EditorGUILayout.Toggle(new GUIContent("Baked lights", "Also exports baked-only lights (lightmaps are not transferred)."), settings.includeBakedLights);
            settings.onlyLod0 = EditorGUILayout.Toggle(new GUIContent("LOD0 only", "Skips renderers of LOD levels > 0."), settings.onlyLod0);
            settings.terrainToMesh = EditorGUILayout.Toggle(new GUIContent("Terrain to mesh", "Converts Unity Terrains to a mesh + collision."), settings.terrainToMesh);
            using (new EditorGUI.DisabledScope(!settings.terrainToMesh))
                settings.terrainMaxResolution = EditorGUILayout.IntSlider(new GUIContent("Max terrain resolution", "Number of vertices per side."), settings.terrainMaxResolution, 33, 1025);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Scripts", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!UdonBridge.SdkPresent))
                settings.transpileUdonSharp = EditorGUILayout.Toggle(new GUIContent("Transpile UdonSharp", "If the UdonSharp source is available, converts it to s&box C#. Otherwise the compiled program is run by the Udon VM."), settings.transpileUdonSharp);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Textures / models", EditorStyles.boldLabel);
            settings.maxTextureSize = EditorGUILayout.IntPopup("Max texture size", settings.maxTextureSize, TextureSizeLabels, TextureSizes);
            settings.useVrc2SboxShaders = EditorGUILayout.Toggle(new GUIContent("Use VRC2Sbox shaders (Light Volumes, AudioLink, Poiyomi)",
                "Materials use the shaders shipped in the vrc2sbox library (shaders/vrc2sbox/): PBR with VRC Light Volumes, and Poiyomi toon shading with matcap, rim, emission and AudioLink. " +
                "Off: every material falls back to s&box's complex.shader (Poiyomi approximated as plain PBR)."), settings.useVrc2SboxShaders);
            settings.flipNormalGreen = EditorGUILayout.Toggle(new GUIContent("Flip normal map green channel", "Unity = OpenGL (Y+). Enable if bumps look inverted in s&box."), settings.flipNormalGreen);
            settings.compensateObjAxis = EditorGUILayout.Toggle(new GUIContent("Compensate OBJ axis", "Enable if models appear lying on their side in s&box: adds import_rotation to the .vmdl files."), settings.compensateObjAxis);
            using (new EditorGUI.DisabledScope(!settings.compensateObjAxis))
                settings.objAxisAngle = EditorGUILayout.FloatField(new GUIContent("X rotation (degrees)", "90 or -90 depending on the observed orientation."), settings.objAxisAngle);

            EditorGUILayout.Space();
            settings.cleanOutput = EditorGUILayout.Toggle(new GUIContent("Clean output folder", "Deletes Assets/vrcworld/<world>/ and Code/VrcConverted/<world>/ from the s&box project before exporting."), settings.cleanOutput);

            if (EditorGUI.EndChangeCheck()) settings.Save();

            EditorGUILayout.Space();
            string error = VRC2SboxExport.Validate(settings);
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
            using (new EditorGUI.DisabledScope(error != null))
            {
                if (GUILayout.Button("Export world", GUILayout.Height(36)))
                {
                    settings.Save();
                    // Run outside OnGUI to avoid layout errors while the progress bar is shown.
                    var s = settings;
                    EditorApplication.delayCall += () => VRC2SboxExport.Run(s, true);
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                "On the s&box side: add the vrc2sbox library to the project, then a GameObject with the VrcWorldLoader component " +
                "(WorldJson = vrcworld/" + world + "/world.json). Details and limitations: export_report.txt and the package README.",
                MessageType.None);

            EditorGUILayout.EndScrollView();
        }
    }
}
