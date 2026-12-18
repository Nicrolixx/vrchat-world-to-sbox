using System;
using UnityEditor;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    [Serializable]
    public class ExportSettings
    {
        /// <summary>s&amp;box project root (folder containing the .sbproj).</summary>
        public string sboxProjectPath = "";
        /// <summary>World name (empty = scene name).</summary>
        public string worldName = "";

        public bool includeInactive = true;
        public bool includeBakedLights = true;
        public bool terrainToMesh = true;
        public int terrainMaxResolution = 257;
        public bool transpileUdonSharp = true;
        public bool flipNormalGreen = false;
        public int maxTextureSize = 4096;
        public bool onlyLod0 = true;
        public bool cleanOutput = true;

        /// <summary>
        /// Writes materials for the VRC2Sbox shaders (shaders/vrc2sbox/: vrc2sbox_lit with VRC Light Volumes, vrc2sbox_poiyomi
        /// with toon shading / AudioLink). Off = every material uses s&amp;box's complex.shader.
        /// </summary>
        public bool useVrc2SboxShaders = true;

        /// <summary>Adds import_rotation to the .vmdl files if models appear lying on their side in s&amp;box.</summary>
        public bool compensateObjAxis = false;
        public float objAxisAngle = 90f;

        const string PrefsKey = "VRC2Sbox.ExportSettings";

        public static ExportSettings Load()
        {
            var s = new ExportSettings();
            try
            {
                string json = EditorPrefs.GetString(PrefsKey, "");
                if (!string.IsNullOrEmpty(json)) JsonUtility.FromJsonOverwrite(json, s);
            }
            catch (Exception)
            {
                // corrupted preferences: use defaults
            }
            return s;
        }

        public void Save()
        {
            EditorPrefs.SetString(PrefsKey, JsonUtility.ToJson(this));
        }
    }
}
