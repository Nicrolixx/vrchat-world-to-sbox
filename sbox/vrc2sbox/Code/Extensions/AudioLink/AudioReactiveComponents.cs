using System;

// Native ports of AudioLink's small helper behaviours: AudioLinkController (settings only, no UI),
// AudioReactiveLight, AudioReactiveObject, AudioReactiveSurface. They read the CPU AudioLink texture directly
// (no readback needed) and drive objects through the Unity shim, so values stay in Unity units.

namespace VRC2Sbox.Extensions.AudioLink
{
	/// <summary>Base of the AudioReactive* components.</summary>
	public abstract class AudioReactiveBase : Sandbox.Component, IUnityWrappable
	{
		/// <summary>AudioLink to read; null = the active one.</summary>
		[Property] public AudioLinkComponent AudioLink { get; set; }
		/// <summary>0 bass, 1 low-mid, 2 high-mid, 3 treble.</summary>
		[Property, Range( 0, 3 )] public int Band { get; set; }
		[Property] public bool Smooth { get; set; }
		[Property, Range( 0, 127 )] public int Delay { get; set; }

		public abstract UnityEngine.Component CreateUnityWrapper();

		protected AudioLinkComponent Source => SboxApi.Alive( AudioLink ) ? AudioLink : AudioLinkRuntime.Active;

		/// <summary>AudioLink.ToGrayscale(GetBandAsSmooth(band, delay, smooth)) — bands are grey, so this is the band value.</summary>
		protected float Amplitude()
		{
			var src = Source;
			if ( src == null ) return 0f;
			int band = Math.Clamp( Band, 0, 3 );
			ALFloat4 p = Smooth
				? src.Crt.Get( 15 - Math.Clamp( Delay, 0, 15 ), 28 + band )
				: src.Crt.Get( Math.Clamp( Delay, 0, 127 ), band );
			return p.x * 0.299f + p.y * 0.587f + p.z * 0.114f;
		}

		protected UnityEngine.Color ThemeColor( int i )
		{
			var src = Source;
			if ( src == null ) return UnityEngine.Color.black;
			var p = src.Crt.Get( i, 23 );
			return new UnityEngine.Color( p.x, p.y, p.z, p.w );
		}

		protected static UnityEngine.Color HueShift( UnityEngine.Color color, float amount )
		{
			UnityEngine.Color.RGBToHSV( color, out float h, out float s, out float v );
			return UnityEngine.Color.HSVToRGB( h + amount - MathF.Floor( h + amount ), s, v );
		}
	}

	/// <summary>AudioReactiveLight: light intensity and colour follow a band.</summary>
	[Title( "AudioReactive Light (VRC2Sbox)" ), Category( "VRC2Sbox" ), Icon( "lightbulb" )]
	public sealed class AudioReactiveLightComponent : AudioReactiveBase
	{
		/// <summary>0 static, 1..4 theme colour 0..3.</summary>
		[Property] public int ColorMode { get; set; }
		[Property] public bool AffectIntensity { get; set; } = true;
		[Property] public float IntensityMultiplier { get; set; } = 1f;
		[Property] public float HueShiftAmount { get; set; }

		UnityEngine.Light m_Light;
		UnityEngine.Color m_InitialColor;

		public override UnityEngine.Component CreateUnityWrapper() => new global::AudioLink.AudioReactiveLight( this );

		protected override void OnStart()
		{
			var native = SboxApi.GetComponent<Sandbox.Light>( GameObject );
			m_Light = native != null ? UnityEngine.Component.WrapNative( native ) as UnityEngine.Light : null;
			if ( m_Light is null ) return;
			// The s&box light colour carries the intensity: keep only the hue (Unity's light.color is in 0..1).
			var c = m_Light.color;
			float m = MathF.Max( c.r, MathF.Max( c.g, c.b ) );
			m_InitialColor = m > 1f ? new UnityEngine.Color( c.r / m, c.g / m, c.b / m, 1f ) : c;
		}

		protected override void OnUpdate()
		{
			if ( m_Light is null || Source == null ) return;
			float amplitude = Amplitude();
			if ( AffectIntensity ) m_Light.intensity = amplitude * IntensityMultiplier;
			var baseColor = ColorMode <= 0 ? m_InitialColor : ThemeColor( Math.Clamp( ColorMode - 1, 0, 3 ) );
			m_Light.color = HueShift( baseColor, amplitude * HueShiftAmount );
		}
	}

	/// <summary>AudioReactiveObject: local position / rotation / scale follow a band (Unity units).</summary>
	[Title( "AudioReactive Object (VRC2Sbox)" ), Category( "VRC2Sbox" ), Icon( "open_with" )]
	public sealed class AudioReactiveObjectComponent : AudioReactiveBase
	{
		/// <summary>Offsets in Unity space (metres, degrees) scaled by the amplitude.</summary>
		[Property] public global::Vector3 Position { get; set; }
		[Property] public global::Vector3 Rotation { get; set; }
		[Property] public global::Vector3 Scale { get; set; } = new global::Vector3( 1, 1, 1 );

		UnityEngine.Transform m_T;
		UnityEngine.Vector3 m_Pos, m_Rot, m_Scale;

		public override UnityEngine.Component CreateUnityWrapper() => new global::AudioLink.AudioReactiveObject( this );

		protected override void OnStart()
		{
			m_T = UnityEngine.GameObject.Wrap( GameObject )?.transform;
			if ( m_T is null ) return;
			m_Pos = m_T.localPosition;
			m_Rot = m_T.localEulerAngles;
			m_Scale = m_T.localScale;
		}

		protected override void OnUpdate()
		{
			if ( m_T is null || Source == null ) return;
			float a = Amplitude();
			var p = Position; var r = Rotation; var s = Scale;
			m_T.localPosition = new UnityEngine.Vector3( m_Pos.x + p.x * a, m_Pos.y + p.y * a, m_Pos.z + p.z * a );
			m_T.localEulerAngles = new UnityEngine.Vector3( m_Rot.x + r.x * a, m_Rot.y + r.y * a, m_Rot.z + r.z * a );
			m_T.localScale = new UnityEngine.Vector3(
				m_Scale.x * (1f + (s.x - 1f) * a ),
				m_Scale.y * (1f + (s.y - 1f) * a ),
				m_Scale.z * (1f + (s.z - 1f) * a ) );
		}
	}

	/// <summary>
	/// AudioReactiveSurface: the original uses a dedicated shader fed by a MaterialPropertyBlock. Here the same values
	/// are pushed as per-object attributes (_Band, _Delay, _HueShift, _EmissionColor, _Emission, _Pulse, _PulseRotation)
	/// for a ported shader, and as a fallback the amplitude drives the self-illumination of the converted material
	/// (only visible if that material has F_SELF_ILLUM).
	/// </summary>
	[Title( "AudioReactive Surface (VRC2Sbox)" ), Category( "VRC2Sbox" ), Icon( "texture" )]
	public sealed class AudioReactiveSurfaceComponent : AudioReactiveBase
	{
		/// <summary>Emission colour (linear, HDR).</summary>
		[Property] public global::Color EmissionColor { get; set; } = global::Color.White;
		[Property] public float Intensity { get; set; } = 1f;
		[Property] public float HueShiftAmount { get; set; }
		[Property] public float PulseLength { get; set; }
		[Property] public float PulseRotation { get; set; }

		Sandbox.ModelRenderer m_Renderer;

		public override UnityEngine.Component CreateUnityWrapper() => new global::AudioLink.AudioReactiveSurface( this );

		protected override void OnStart()
		{
			m_Renderer = SboxApi.GetComponent<Sandbox.ModelRenderer>( GameObject );
			UpdateMaterial();
		}

		/// <summary>AudioReactiveSurface.UpdateMaterial: pushes the static parameters.</summary>
		public void UpdateMaterial()
		{
			var so = SboxApi.Alive( m_Renderer ) ? m_Renderer.SceneObject : null;
			if ( so == null ) return;
			int band = Math.Clamp( Band, 0, 3 );
			int delay = Delay;
			if ( Smooth ) { band += 28; delay = 15 - delay; }
			try
			{
				// s&box API: verify — SceneObject.Attributes.Set(string, float / Color)
				so.Attributes.Set( "_Delay", delay / 128f );
				so.Attributes.Set( "_Band", (float)band );
				so.Attributes.Set( "_HueShift", HueShiftAmount );
				so.Attributes.Set( "_EmissionColor", EmissionColor );
				so.Attributes.Set( "_Emission", Intensity );
				so.Attributes.Set( "_Pulse", PulseLength );
				so.Attributes.Set( "_PulseRotation", PulseRotation );
			}
			catch ( Exception e ) { SboxApi.WarnOnce( "ars-attr", "[VRC2Sbox] AudioReactiveSurface: " + e.Message ); }
		}

		protected override void OnUpdate()
		{
			var so = SboxApi.Alive( m_Renderer ) ? m_Renderer.SceneObject : null;
			if ( so == null || Source == null ) return;
			float a = Amplitude();
			var c = HueShift( new UnityEngine.Color( EmissionColor.r, EmissionColor.g, EmissionColor.b, 1f ), a * HueShiftAmount );
			try
			{
				// s&box API: verify — complex.shader self-illum attribute names
				so.Attributes.Set( "g_vSelfIllumTint", new global::Vector3( c.r, c.g, c.b ) );
				so.Attributes.Set( "g_flSelfIllumScale", a * Intensity );
			}
			catch ( Exception e ) { SboxApi.WarnOnce( "ars-attr2", "[VRC2Sbox] AudioReactiveSurface: " + e.Message ); }
		}
	}

	/// <summary>
	/// AudioLinkController without its world-space UI (UI is not converted): keeps the reference and the slider values,
	/// and applies them to its AudioLink at start, like the original does through its sliders.
	/// </summary>
	[Title( "AudioLink Controller (VRC2Sbox)" ), Category( "VRC2Sbox" ), Icon( "tune" )]
	public sealed class AudioLinkControllerComponent : Sandbox.Component, IUnityWrappable
	{
		[Property] public AudioLinkComponent AudioLink { get; set; }
		/// <summary>0 All, 1 ExcludePower, 2 ExcludePowerAndGain, 3 None.</summary>
		[Property] public int ControllerSyncMode { get; set; } = 3;
		/// <summary>Apply the exported slider values at start (they normally equal the AudioLink settings).</summary>
		[Property] public bool ApplyOnStart { get; set; } = true;

		[Property, Group( "Sliders" )] public float Gain { get; set; } = 1f;
		[Property, Group( "Sliders" )] public float FadeLength { get; set; } = 0.25f;
		[Property, Group( "Sliders" )] public float FadeExpFalloff { get; set; } = 0.75f;
		[Property, Group( "Sliders" )] public bool Autogain { get; set; } = true;
		[Property, Group( "Sliders" )] public float X0 { get; set; } = 0f;
		[Property, Group( "Sliders" )] public float X1 { get; set; } = 0.25f;
		[Property, Group( "Sliders" )] public float X2 { get; set; } = 0.5f;
		[Property, Group( "Sliders" )] public float X3 { get; set; } = 0.75f;
		[Property, Group( "Sliders" )] public float Threshold0 { get; set; } = 0.45f;
		[Property, Group( "Sliders" )] public float Threshold1 { get; set; } = 0.45f;
		[Property, Group( "Sliders" )] public float Threshold2 { get; set; } = 0.45f;
		[Property, Group( "Sliders" )] public float Threshold3 { get; set; } = 0.45f;
		[Property, Group( "Sliders" )] public bool Power { get; set; } = true;

		/// <summary>True when slider values were exported (otherwise the AudioLink settings are kept).</summary>
		public bool HasSliderValues { get; set; }

		float m_Gain0, m_Fade0, m_Exp0, m_X00, m_X10, m_X20, m_X30, m_T00, m_T10, m_T20, m_T30;
		bool m_Auto0;

		public UnityEngine.Component CreateUnityWrapper() => new global::AudioLink.AudioLinkController( this );

		AudioLinkComponent Target => SboxApi.Alive( AudioLink ) ? AudioLink : AudioLinkRuntime.Active;

		protected override void OnStart()
		{
			var al = Target;
			if ( al == null ) { Log.Warning( "[VRC2Sbox] AudioLinkController not connected to AudioLink" ); return; }
			if ( !HasSliderValues ) GetSettings( al );
			m_Gain0 = Gain; m_Fade0 = FadeLength; m_Exp0 = FadeExpFalloff; m_Auto0 = Autogain;
			m_X00 = X0; m_X10 = X1; m_X20 = X2; m_X30 = X3;
			m_T00 = Threshold0; m_T10 = Threshold1; m_T20 = Threshold2; m_T30 = Threshold3;
			if ( ApplyOnStart ) UpdateSettings();
		}

		void GetSettings( AudioLinkComponent al )
		{
			Gain = al.Gain; FadeLength = al.FadeLength; FadeExpFalloff = al.FadeExpFalloff; Autogain = al.Autogain;
			X0 = al.X0; X1 = al.X1; X2 = al.X2; X3 = al.X3;
			Threshold0 = al.Threshold0; Threshold1 = al.Threshold1; Threshold2 = al.Threshold2; Threshold3 = al.Threshold3;
			Power = al.AudioLinkEnabled;
		}

		/// <summary>AudioLinkController.UpdateSettings: pushes the slider values to the AudioLink.</summary>
		public void UpdateSettings()
		{
			var al = Target;
			if ( al == null ) return;
			al.Gain = Gain; al.FadeLength = FadeLength; al.FadeExpFalloff = FadeExpFalloff; al.Autogain = Autogain;
			al.X0 = X0; al.X1 = X1; al.X2 = X2; al.X3 = X3;
			al.Threshold0 = Threshold0; al.Threshold1 = Threshold1; al.Threshold2 = Threshold2; al.Threshold3 = Threshold3;
			al.SetAudioLinkState( Power );
		}

		/// <summary>AudioLinkController.ResetSettings.</summary>
		public void ResetSettings()
		{
			Gain = m_Gain0; FadeLength = m_Fade0; FadeExpFalloff = m_Exp0; Autogain = m_Auto0;
			X0 = m_X00; X1 = m_X10; X2 = m_X20; X3 = m_X30;
			Threshold0 = m_T00; Threshold1 = m_T10; Threshold2 = m_T20; Threshold3 = m_T30;
			UpdateSettings();
		}
	}
}
