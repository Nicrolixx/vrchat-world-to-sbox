using System;
using System.Collections.Generic;
using UnityEngine;

namespace VRC2Sbox.Exporter
{
    /// <summary>
    /// AudioLink extension (llealloo/AudioLink, SPEC §9.6). Claims the AudioLink behaviour, AudioLinkController and the
    /// AudioReactive* scripts so they are replaced by native s&amp;box components (Code/Extensions/AudioLink) instead of
    /// being transpiled or run by the Udon VM. AudioLink is not a compile dependency: everything goes through reflection.
    /// Works with UdonSharp builds (UdonBehaviour + proxy) and plain MonoBehaviour builds of AudioLink.
    /// </summary>
    internal sealed class AudioLinkExporter : ExtensionExporter
    {
        public override string Key { get { return "audioLink"; } }

        /// <summary>Namespaces used by AudioLink versions (2.x+: "AudioLink", 0.2.x: "VRCAudioLink").</summary>
        static readonly string[] Namespaces = { "AudioLink", "VRCAudioLink" };

        /// <summary>class name -> world.json type.</summary>
        static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "AudioLink", "AudioLink" },
            { "AudioLinkController", "AudioLinkController" },
            { "AudioReactiveLight", "AudioReactiveLight" },
            { "AudioReactiveObject", "AudioReactiveObject" },
            { "AudioReactiveSurface", "AudioReactiveSurface" },
            // Package helpers without an s&box equivalent: claimed so they are not transpiled (they need UI / video APIs).
            { "ThemeColorController", "AudioLinkInert" },
            { "ThemeColorControllerV0", "AudioLinkInert" },
            { "AudioLinkControllerV0", "AudioLinkInert" },
            { "AudioLinkControllerHandle", "AudioLinkInert" },
            { "GlobalSlider", "AudioLinkInert" },
            { "GlobalToggle", "AudioLinkInert" },
            { "AudioReactiveBlendshapes", "AudioLinkInert" },
            { "AudioReactiveSurfaceArray", "AudioLinkInert" },
            { "AudioLinkZone", "AudioLinkInert" },
            { "AudioLinkMiniPlayer", "AudioLinkInert" },
            { "AudioLinkMiniPlayerController", "AudioLinkInert" },
        };

        int audioLinks, reactives, inert;

        public override void BeginScene(ExportContext ctx)
        {
            audioLinks = reactives = inert = 0;
        }

        static Type ClassOf(Component c, Type udonSharpClass)
        {
            if (udonSharpClass != null) return udonSharpClass;
            return c != null ? c.GetType() : null;
        }

        static bool IsAudioLinkType(Type t, out string kind)
        {
            kind = null;
            if (t == null) return false;
            for (var cur = t; cur != null && cur != typeof(object); cur = cur.BaseType)
            {
                if (Array.IndexOf(Namespaces, cur.Namespace ?? "") < 0) continue;
                if (Kinds.TryGetValue(cur.Name, out kind)) return true;
            }
            return false;
        }

        public override string Claim(Component c, Type udonSharpClass, out string ctype)
        {
            ctype = null;
            string kind;
            var t = ClassOf(c, udonSharpClass);
            if (!IsAudioLinkType(t, out kind)) return null;
            // Scripts always see the s&box shim types, which live in namespace "AudioLink".
            ctype = kind == "AudioLinkInert" ? "AudioLink." + t.Name : "AudioLink." + kind;
            return kind;
        }

        // ------------------------------------------------------------------ value access

        /// <summary>Reads fields from the UdonSharp proxy (or the MonoBehaviour), falling back to the Udon public variables.</summary>
        sealed class Reader
        {
            readonly object primary;
            readonly Dictionary<string, object> vars;

            public Reader(Component c, Type udonSharpClass, ExportContext ctx)
            {
                if (udonSharpClass != null && UdonBridge.IsUdonBehaviour(c))
                {
                    primary = UdonBridge.FindProxy(c);
                    vars = new Dictionary<string, object>(StringComparer.Ordinal);
                    try
                    {
                        foreach (var kv in UdonBridge.GetPublicVariables(c, ctx.Report)) vars[kv.Key] = kv.Value;
                    }
                    catch (Exception)
                    {
                        // proxy values only
                    }
                }
                else primary = c;
            }

            public bool TryGet(string name, out object value)
            {
                if (primary != null && Refl.TryGet(primary, out value, name)) return true;
                if (vars != null && vars.TryGetValue(name, out value)) return true;
                value = null;
                return false;
            }

            public object Get(string name)
            {
                object v;
                return TryGet(name, out v) ? v : null;
            }

            public float F(string name, float def)
            {
                object v;
                if (!TryGet(name, out v) || v == null) return def;
                try { return Convert.ToSingle(v, System.Globalization.CultureInfo.InvariantCulture); }
                catch (Exception) { return def; }
            }

            public int I(string name, int def)
            {
                object v;
                if (!TryGet(name, out v) || v == null) return def;
                try
                {
                    if (v is Enum) return Convert.ToInt32(v);
                    return Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture);
                }
                catch (Exception) { return def; }
            }

            public bool B(string name, bool def)
            {
                object v;
                if (!TryGet(name, out v) || v == null) return def;
                if (v is bool b) return b;
                try { return Convert.ToSingle(v, System.Globalization.CultureInfo.InvariantCulture) != 0f; }
                catch (Exception) { return def; }
            }

            public string S(string name, string def)
            {
                object v;
                return TryGet(name, out v) && v is string s ? s : def;
            }

            public float[] Col(string name, float r, float g, float b, float a)
            {
                object v;
                if (TryGet(name, out v) && v is Color c) return new[] { c.r, c.g, c.b, c.a };
                return new[] { r, g, b, a };
            }

            public float[] Vec(string name, float x, float y, float z)
            {
                object v;
                if (TryGet(name, out v) && v is Vector3 p) return new[] { p.x, p.y, p.z };
                return new[] { x, y, z };
            }
        }

        static bool IsEnabled(Component c)
        {
            var b = c as Behaviour;
            return b == null || b.enabled;
        }

        JObj Ref(Reader r, string name, Type declared, Component c, ExportContext ctx)
        {
            object v = r.Get(name);
            return ctx.Values.Encode(v, declared, c.gameObject, c.gameObject.name + "." + name);
        }

        /// <summary>Slider value (UnityEngine.UI.Slider.value) / toggle state (Toggle.isOn) referenced by a controller field.</summary>
        static bool TryUi(Reader r, string field, string member, out object value)
        {
            value = null;
            var ui = r.Get(field) as UnityEngine.Object;
            if (ui == null) return false;
            return Refl.TryGet(ui, out value, member);
        }

        // ------------------------------------------------------------------ export

        public override JObj Export(Component c, Type udonSharpClass, ExportContext ctx)
        {
            string kind;
            var t = ClassOf(c, udonSharpClass);
            if (!IsAudioLinkType(t, out kind)) return null;
            var r = new Reader(c, udonSharpClass, ctx);
            var go = c.gameObject;

            switch (kind)
            {
                case "AudioLink":
                {
                    audioLinks++;
                    var j = new JObj().Add("type", "AudioLink")
                        .Add("audioSource", Ref(r, "audioSource", typeof(AudioSource), c, ctx))
                        .Add("optionalRightAudioSource", Ref(r, "optionalRightAudioSource", typeof(AudioSource), c, ctx))
                        .Add("gain", r.F("gain", 1f))
                        .Add("bass", r.F("bass", 1f))
                        .Add("treble", r.F("treble", 1f))
                        .Add("x0", r.F("x0", 0f))
                        .Add("x1", r.F("x1", 0.25f))
                        .Add("x2", r.F("x2", 0.5f))
                        .Add("x3", r.F("x3", 0.75f))
                        .Add("threshold0", r.F("threshold0", 0.45f))
                        .Add("threshold1", r.F("threshold1", 0.45f))
                        .Add("threshold2", r.F("threshold2", 0.45f))
                        .Add("threshold3", r.F("threshold3", 0.45f))
                        .Add("fadeLength", r.F("fadeLength", 0.25f))
                        .Add("fadeExpFalloff", r.F("fadeExpFalloff", 0.75f))
                        .Add("autogain", r.B("autogain", true))
                        .Add("autogainDerate", r.F("autogainDerate", 0.1f))
                        .Add("themeColorMode", r.I("themeColorMode", 0))
                        .Add("customThemeColor0", r.Col("customThemeColor0", 1, 1, 0, 1))
                        .Add("customThemeColor1", r.Col("customThemeColor1", 0, 0, 1, 1))
                        .Add("customThemeColor2", r.Col("customThemeColor2", 1, 0, 0, 1))
                        .Add("customThemeColor3", r.Col("customThemeColor3", 0, 1, 0, 1))
                        .Add("customString1", r.S("customString1", ""))
                        .Add("customString2", r.S("customString2", ""))
                        .Add("autoSetMediaState", r.B("autoSetMediaState", true))
                        .Add("audioDataToggle", r.B("audioDataToggle", false))
                        .Add("enabled", IsEnabled(c));
                    if (r.Get("audioSource") as UnityEngine.Object == null)
                        ctx.Report.Obj(go, "AudioLink: no audio source assigned (AudioLink stays silent).");
                    else
                    {
                        var src = r.Get("audioSource") as AudioSource;
                        if (src != null && src.clip == null)
                            ctx.Report.Obj(go, "AudioLink: the audio source has no clip (video player?). Only AudioClips are analysed in s&box; feed other sources through IAudioLinkInput.");
                    }
                    ctx.Report.Obj(go, "AudioLink: replaced by the native s&box AudioLink (CPU analysis, global _AudioTexture).");
                    return j;
                }
                case "AudioLinkController":
                {
                    var j = new JObj().Add("type", "AudioLinkController")
                        .Add("audioLink", Ref(r, "audioLink", null, c, ctx))
                        .Add("controllerSyncMode", r.I("controllerSyncMode", 3));
                    object v;
                    if (TryUi(r, "gainSlider", "value", out v))
                    {
                        Func<string, float, float> slider = (f, d) =>
                        {
                            object sv;
                            if (!TryUi(r, f, "value", out sv) || sv == null) return d;
                            try { return Convert.ToSingle(sv, System.Globalization.CultureInfo.InvariantCulture); } catch (Exception) { return d; }
                        };
                        Func<string, bool, bool> toggle = (f, d) =>
                        {
                            object tv;
                            return TryUi(r, f, "isOn", out tv) && tv is bool b ? b : d;
                        };
                        j.Add("gain", slider("gainSlider", 1f))
                         .Add("fadeLength", slider("fadeLengthSlider", 0.25f))
                         .Add("fadeExpFalloff", slider("fadeExpFalloffSlider", 0.75f))
                         .Add("autogain", toggle("autoGainToggle", true))
                         .Add("x0", slider("x0Slider", 0f))
                         .Add("x1", slider("x1Slider", 0.25f))
                         .Add("x2", slider("x2Slider", 0.5f))
                         .Add("x3", slider("x3Slider", 0.75f))
                         .Add("threshold0", slider("threshold0Slider", 0.45f))
                         .Add("threshold1", slider("threshold1Slider", 0.45f))
                         .Add("threshold2", slider("threshold2Slider", 0.45f))
                         .Add("threshold3", slider("threshold3Slider", 0.45f))
                         .Add("power", toggle("powerToggle", true));
                    }
                    j.Add("enabled", IsEnabled(c));
                    ctx.Report.Obj(go, "AudioLinkController: settings kept, its UI is not converted.");
                    return j;
                }
                case "AudioReactiveLight":
                case "AudioReactiveObject":
                case "AudioReactiveSurface":
                {
                    reactives++;
                    var j = new JObj().Add("type", kind);
                    if (kind != "AudioReactiveSurface") j.Add("audioLink", Ref(r, "audioLink", null, c, ctx));
                    j.Add("band", r.I("band", 0)).Add("smooth", r.B("smooth", false)).Add("delay", r.I("delay", 0));
                    if (kind == "AudioReactiveLight")
                    {
                        j.Add("colorMode", r.I("colorMode", 0))
                         .Add("affectIntensity", r.B("affectIntensity", true))
                         .Add("intensityMultiplier", r.F("intensityMultiplier", 1f))
                         .Add("hueShift", r.F("hueShift", 0f));
                    }
                    else if (kind == "AudioReactiveObject")
                    {
                        // Unity space on purpose: the s&box component applies them through the Unity Transform shim.
                        j.Add("position", r.Vec("position", 0, 0, 0))
                         .Add("rotation", r.Vec("rotation", 0, 0, 0))
                         .Add("scale", r.Vec("scale", 1, 1, 1));
                    }
                    else
                    {
                        object cv;
                        float[] col = r.TryGet("color", out cv) && cv is Color cc ? new[] { cc.linear.r, cc.linear.g, cc.linear.b, cc.a } : new[] { 1f, 1f, 1f, 1f };
                        j.Add("color", col)
                         .Add("intensity", r.F("intensity", 1f))
                         .Add("hueShift", r.F("hueShift", 0f))
                         .Add("pulseLength", r.F("pulseLength", 0f))
                         .Add("pulseRotation", r.F("pulseRotation", 0f));
                        ctx.Report.Obj(go, "AudioReactiveSurface: the AudioReactiveSurface shader is not ported; the amplitude drives the material's self-illumination.");
                    }
                    j.Add("enabled", IsEnabled(c));
                    return j;
                }
                default:
                    inert++;
                    ctx.Report.Obj(go, "AudioLink: '" + t.Name + "' is not converted (UI / video helper).");
                    return new JObj().Add("type", "AudioLinkInert").Add("class", t.FullName).Add("enabled", IsEnabled(c));
            }
        }

        public override JObj EndScene(ExportContext ctx)
        {
            if (audioLinks + reactives + inert == 0) return null;
            if (audioLinks > 1)
                ctx.Report.Warn("AudioLink: " + audioLinks + " AudioLink instances; only the last enabled one drives _AudioTexture in s&box.");
            return new JObj().Add("audioLinks", audioLinks).Add("reactives", reactives).Add("notConverted", inert);
        }
    }
}
