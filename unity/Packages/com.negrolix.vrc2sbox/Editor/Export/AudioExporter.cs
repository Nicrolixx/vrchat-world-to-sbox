using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// Exports AudioClips to &lt;world&gt;/sounds/. Copies wav/mp3/ogg as-is, otherwise decodes to 16-bit PCM WAV.
    /// The returned path points to the .vsnd (s&amp;box compiles the resource from the source file).
    /// </summary>
    internal sealed class AudioExporter
    {
        readonly ExportContext ctx;
        readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        readonly HashSet<string> usedNames = new HashSet<string>();
        static readonly HashSet<string> Copyable = new HashSet<string> { ".wav", ".mp3", ".ogg" };

        public AudioExporter(ExportContext ctx)
        {
            this.ctx = ctx;
        }

        public string Export(AudioClip clip)
        {
            if (clip == null) return null;
            string key = NameUtil.ObjectKey(clip);
            string cached;
            if (cache.TryGetValue(key, out cached)) return cached;
            string res = null;
            try
            {
                res = ExportInternal(clip);
            }
            catch (Exception e)
            {
                ctx.Report.Warn("Sound '" + clip.name + "': export failed (" + e.Message + ").");
            }
            cache[key] = res;
            return res;
        }

        string ExportInternal(AudioClip clip)
        {
            string baseName = NameUtil.Unique(usedNames, NameUtil.Sanitize(clip.name));
            string physical = NameUtil.PhysicalPath(AssetDatabase.GetAssetPath(clip));
            string ext = physical != null ? Path.GetExtension(physical).ToLowerInvariant() : "";

            if (physical != null && Copyable.Contains(ext))
            {
                ctx.CopyFile(physical, ctx.Abs("sounds", baseName + ext));
                ctx.Report.Sounds++;
                return ctx.Res("sounds", baseName + ".vsnd");
            }

            // Decode through the AudioClip API (source format not supported by s&box: aiff, flac, mod, it...)
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            int channels = Math.Max(1, clip.channels);
            int frames = clip.samples;
            var data = new float[frames * channels];
            if (frames <= 0 || !clip.GetData(data, 0))
            {
                ctx.Report.Warn("Sound '" + clip.name + "': cannot be decoded (set Load Type to 'Decompress On Load' or provide a wav/mp3/ogg).");
                return null;
            }
            ctx.WriteBytes(ctx.Abs("sounds", baseName + ".wav"), EncodeWav(data, channels, clip.frequency));
            ctx.Report.Sounds++;
            ctx.Report.Info("Sound '" + clip.name + "' converted to WAV (source " + (ext.Length > 0 ? ext : "unknown") + ").");
            return ctx.Res("sounds", baseName + ".vsnd");
        }

        static byte[] EncodeWav(float[] samples, int channels, int frequency)
        {
            using (var ms = new MemoryStream(44 + samples.Length * 2))
            using (var w = new BinaryWriter(ms))
            {
                int dataLen = samples.Length * 2;
                w.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                w.Write(36 + dataLen);
                w.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });
                w.Write(new[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                w.Write(16);
                w.Write((short)1); // PCM
                w.Write((short)channels);
                w.Write(frequency);
                w.Write(frequency * channels * 2);
                w.Write((short)(channels * 2));
                w.Write((short)16);
                w.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                w.Write(dataLen);
                foreach (var s in samples)
                    w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767f), -32768, 32767));
                w.Flush();
                return ms.ToArray();
            }
        }
    }
}
