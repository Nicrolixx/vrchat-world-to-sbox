using System;
using System.Text.Json.Nodes;

// world.json component types produced by the Unity AudioLink extension (Editor/Extensions/AudioLink, SPEC §9.6):
//   "AudioLink", "AudioLinkController", "AudioReactiveLight", "AudioReactiveObject", "AudioReactiveSurface",
//   "AudioLinkInert" (package helpers that are not converted: UI, theme colour picker, mini player...).

namespace VRC2Sbox.Extensions.AudioLink
{
	static class AlJson
	{
		public static float F( JsonObject j, string k, float def )
		{
			try
			{
				if ( j?[k] is JsonValue v )
				{
					if ( v.TryGetValue<double>( out var d ) ) return (float)d;
					if ( v.TryGetValue<bool>( out var b ) ) return b ? 1f : 0f;
				}
			}
			catch ( Exception ) { }
			return def;
		}

		public static int I( JsonObject j, string k, int def ) => (int)MathF.Round( F( j, k, def ) );

		public static bool B( JsonObject j, string k, bool def )
		{
			try
			{
				if ( j?[k] is JsonValue v )
				{
					if ( v.TryGetValue<bool>( out var b ) ) return b;
					if ( v.TryGetValue<double>( out var d ) ) return d != 0;
				}
			}
			catch ( Exception ) { }
			return def;
		}

		public static string S( JsonObject j, string k, string def )
		{
			try { if ( j?[k] is JsonValue v && v.TryGetValue<string>( out var s ) ) return s; }
			catch ( Exception ) { }
			return def;
		}

		/// <summary>[r,g,b(,a)] array.</summary>
		public static global::Color C( JsonObject j, string k, global::Color def )
		{
			try
			{
				if ( j?[k] is JsonArray a && a.Count >= 3 )
					return new global::Color( (float)a[0].GetValue<double>(), (float)a[1].GetValue<double>(), (float)a[2].GetValue<double>(),
						a.Count > 3 ? (float)a[3].GetValue<double>() : 1f );
			}
			catch ( Exception ) { }
			return def;
		}

		public static global::Vector3 V( JsonObject j, string k, global::Vector3 def )
		{
			try
			{
				if ( j?[k] is JsonArray a && a.Count >= 3 )
					return new global::Vector3( (float)a[0].GetValue<double>(), (float)a[1].GetValue<double>(), (float)a[2].GetValue<double>() );
			}
			catch ( Exception ) { }
			return def;
		}

		/// <summary>Decodes a §4 reference and returns the native component of type T behind it.</summary>
		public static T Ref<T>( JsonObject j, string k, VrcLoadContext ctx ) where T : Sandbox.Component
		{
			var node = j?[k];
			if ( node == null || ctx?.DecodeValue == null ) return null;
			object v;
			try { v = ctx.DecodeValue( node ); }
			catch ( Exception ) { return null; }
			switch ( v )
			{
				case T t: return t;
				case UnityEngine.Component c: return c.NativeComponent as T;
				case UnityEngine.GameObject go: return go.Native != null ? SboxApi.GetComponent<T>( go.Native ) : null;
			}
			return null;
		}

		public static bool Enabled( JsonObject j ) => B( j, "enabled", true );
	}

	public sealed class AudioLinkFactory : IVrcComponentFactory
	{
		public string Type => "AudioLink";

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject j, VrcLoadContext ctx )
		{
			var c = go.Components.Create<AudioLinkComponent>();
			c.Gain = AlJson.F( j, "gain", 1f );
			c.Bass = AlJson.F( j, "bass", 1f );
			c.Treble = AlJson.F( j, "treble", 1f );
			c.X0 = AlJson.F( j, "x0", 0f );
			c.X1 = AlJson.F( j, "x1", 0.25f );
			c.X2 = AlJson.F( j, "x2", 0.5f );
			c.X3 = AlJson.F( j, "x3", 0.75f );
			c.Threshold0 = AlJson.F( j, "threshold0", 0.45f );
			c.Threshold1 = AlJson.F( j, "threshold1", 0.45f );
			c.Threshold2 = AlJson.F( j, "threshold2", 0.45f );
			c.Threshold3 = AlJson.F( j, "threshold3", 0.45f );
			c.FadeLength = AlJson.F( j, "fadeLength", 0.25f );
			c.FadeExpFalloff = AlJson.F( j, "fadeExpFalloff", 0.75f );
			c.Autogain = AlJson.B( j, "autogain", true );
			c.AutogainDerate = AlJson.F( j, "autogainDerate", 0.1f );
			c.ThemeColorMode = AlJson.I( j, "themeColorMode", 0 );
			c.CustomThemeColor0 = AlJson.C( j, "customThemeColor0", new global::Color( 1, 1, 0, 1 ) );
			c.CustomThemeColor1 = AlJson.C( j, "customThemeColor1", new global::Color( 0, 0, 1, 1 ) );
			c.CustomThemeColor2 = AlJson.C( j, "customThemeColor2", new global::Color( 1, 0, 0, 1 ) );
			c.CustomThemeColor3 = AlJson.C( j, "customThemeColor3", new global::Color( 0, 1, 0, 1 ) );
			c.CustomString1 = AlJson.S( j, "customString1", "" );
			c.CustomString2 = AlJson.S( j, "customString2", "" );
			c.AutoSetMediaState = AlJson.B( j, "autoSetMediaState", true );
			c.Readback = AlJson.B( j, "audioDataToggle", false );
			c.Enabled = AlJson.Enabled( j );
			return c;
		}

		public void Resolve( Sandbox.Component created, JsonObject j, VrcLoadContext ctx )
		{
			if ( created is not AudioLinkComponent c ) return;
			c.Source = AlJson.Ref<VrcAudioSource>( j, "audioSource", ctx );
			c.RightSource = AlJson.Ref<VrcAudioSource>( j, "optionalRightAudioSource", ctx );
			if ( c.Source == null )
				Log.Warning( $"[VRC2Sbox] AudioLink on '{c.GameObject?.Name}': no audio source, AudioLink stays silent until one is assigned." );
		}
	}

	public sealed class AudioLinkControllerFactory : IVrcComponentFactory
	{
		public string Type => "AudioLinkController";

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject j, VrcLoadContext ctx )
		{
			var c = go.Components.Create<AudioLinkControllerComponent>();
			c.ControllerSyncMode = AlJson.I( j, "controllerSyncMode", 3 );
			c.HasSliderValues = j?["gain"] != null;
			c.Gain = AlJson.F( j, "gain", 1f );
			c.FadeLength = AlJson.F( j, "fadeLength", 0.25f );
			c.FadeExpFalloff = AlJson.F( j, "fadeExpFalloff", 0.75f );
			c.Autogain = AlJson.B( j, "autogain", true );
			c.X0 = AlJson.F( j, "x0", 0f );
			c.X1 = AlJson.F( j, "x1", 0.25f );
			c.X2 = AlJson.F( j, "x2", 0.5f );
			c.X3 = AlJson.F( j, "x3", 0.75f );
			c.Threshold0 = AlJson.F( j, "threshold0", 0.45f );
			c.Threshold1 = AlJson.F( j, "threshold1", 0.45f );
			c.Threshold2 = AlJson.F( j, "threshold2", 0.45f );
			c.Threshold3 = AlJson.F( j, "threshold3", 0.45f );
			c.Power = AlJson.B( j, "power", true );
			c.Enabled = AlJson.Enabled( j );
			return c;
		}

		public void Resolve( Sandbox.Component created, JsonObject j, VrcLoadContext ctx )
		{
			if ( created is AudioLinkControllerComponent c ) c.AudioLink = AlJson.Ref<AudioLinkComponent>( j, "audioLink", ctx );
		}
	}

	public abstract class AudioReactiveFactoryBase<T> : IVrcComponentFactory where T : AudioReactiveBase, new()
	{
		public abstract string Type { get; }

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject j, VrcLoadContext ctx )
		{
			var c = go.Components.Create<T>();
			c.Band = Math.Clamp( AlJson.I( j, "band", 0 ), 0, 3 );
			c.Smooth = AlJson.B( j, "smooth", false );
			c.Delay = Math.Clamp( AlJson.I( j, "delay", 0 ), 0, 127 );
			Configure( c, j );
			c.Enabled = AlJson.Enabled( j );
			return c;
		}

		protected abstract void Configure( T c, JsonObject j );

		public void Resolve( Sandbox.Component created, JsonObject j, VrcLoadContext ctx )
		{
			if ( created is T c ) c.AudioLink = AlJson.Ref<AudioLinkComponent>( j, "audioLink", ctx );
		}
	}

	public sealed class AudioReactiveLightFactory : AudioReactiveFactoryBase<AudioReactiveLightComponent>
	{
		public override string Type => "AudioReactiveLight";
		protected override void Configure( AudioReactiveLightComponent c, JsonObject j )
		{
			c.ColorMode = AlJson.I( j, "colorMode", 0 );
			c.AffectIntensity = AlJson.B( j, "affectIntensity", true );
			c.IntensityMultiplier = AlJson.F( j, "intensityMultiplier", 1f );
			c.HueShiftAmount = AlJson.F( j, "hueShift", 0f );
		}
	}

	public sealed class AudioReactiveObjectFactory : AudioReactiveFactoryBase<AudioReactiveObjectComponent>
	{
		public override string Type => "AudioReactiveObject";
		protected override void Configure( AudioReactiveObjectComponent c, JsonObject j )
		{
			c.Position = AlJson.V( j, "position", default );
			c.Rotation = AlJson.V( j, "rotation", default );
			c.Scale = AlJson.V( j, "scale", new global::Vector3( 1, 1, 1 ) );
		}
	}

	public sealed class AudioReactiveSurfaceFactory : AudioReactiveFactoryBase<AudioReactiveSurfaceComponent>
	{
		public override string Type => "AudioReactiveSurface";
		protected override void Configure( AudioReactiveSurfaceComponent c, JsonObject j )
		{
			c.EmissionColor = AlJson.C( j, "color", global::Color.White );
			c.Intensity = AlJson.F( j, "intensity", 1f );
			c.HueShiftAmount = AlJson.F( j, "hueShift", 0f );
			c.PulseLength = AlJson.F( j, "pulseLength", 0f );
			c.PulseRotation = AlJson.F( j, "pulseRotation", 0f );
		}
	}

	/// <summary>AudioLink package helpers that are claimed (so they are not transpiled) but have no s&amp;box equivalent.</summary>
	public sealed class AudioLinkInertFactory : IVrcComponentFactory
	{
		public string Type => "AudioLinkInert";

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject j, VrcLoadContext ctx )
		{
			SboxApi.WarnOnce( "al-inert-" + AlJson.S( j, "class", "" ),
				$"[VRC2Sbox] AudioLink: '{AlJson.S( j, "class", "?" )}' is not converted (UI / video helper)." );
			return null;
		}

		public void Resolve( Sandbox.Component created, JsonObject j, VrcLoadContext ctx ) { }
	}
}
