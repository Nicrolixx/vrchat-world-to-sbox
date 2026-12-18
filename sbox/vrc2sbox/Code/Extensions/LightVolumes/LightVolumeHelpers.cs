using System;
using System.Collections.Generic;
using VRC2Sbox.Extensions.AudioLink;

namespace VRC2Sbox.Extensions.LightVolumes
{
	/// <summary>
	/// Native port of VRCLightVolumes.LightVolumeAudioLink: drives volume / point light colours (and renderer colours)
	/// from the running AudioLink (<see cref="AudioLinkRuntime"/>, SPEC §9.4).
	/// </summary>
	[Title( "VRC Light Volume AudioLink" ), Category( "VRC2Sbox" ), Icon( "graphic_eq" )]
	public sealed class LightVolumeAudioLinkComponent : Sandbox.Component, IUnityWrappable
	{
		[Property] public int AudioBand { get; set; }              // 0..3 bands, 4 = volume
		[Property] public int Delay { get; set; }
		[Property] public bool SmoothingEnabled { get; set; } = true;
		[Property] public float Smoothing { get; set; } = 0.25f;
		[Property] public bool Invert { get; set; }
		[Property] public float MinimumAdd { get; set; }
		[Property] public float MaximumAdd { get; set; }
		[Property] public float MinimumMultiply { get; set; } = 1f;
		[Property] public float MaximumMultiply { get; set; } = 1f;
		[Property] public int ColorMode { get; set; } = -1;        // -1 auto, 0..3 theme, 4 override, 5 no change
		[Property] public bool NormalizeColors { get; set; } = true;
		public UnityEngine.Color Color { get; set; } = UnityEngine.Color.white;
		[Property] public bool SetBaseColor { get; set; }
		[Property] public float MaterialsIntensity { get; set; } = 2f;

		public readonly List<LightVolumeComponent> TargetLightVolumes = new();
		public readonly List<PointLightVolumeComponent> TargetPointLightVolumes = new();
		public readonly List<UnityEngine.Renderer> TargetMeshRenderers = new();

		float m_Prev;
		UnityEngine.MaterialPropertyBlock m_Block;

		public UnityEngine.Component CreateUnityWrapper() => new VRCLightVolumes.LightVolumeAudioLink( this );

		protected override void OnUpdate()
		{
			if ( !AudioLinkRuntime.Available ) return;

			int band = AudioBand;
			var color = UnityEngine.Color.black;
			switch ( ColorMode )
			{
				case 5: break;                                                         // NoChange
				case -1: color = Normalize( AudioLinkRuntime.ThemeColor( band % 4 ) ); break; // Auto
				case 4: color = Color; break;                                          // OverrideColor
				default: color = Normalize( AudioLinkRuntime.ThemeColor( Math.Clamp( ColorMode, 0, 3 ) ) ); break;
			}

			float al = Sample( Delay, band );
			if ( ColorMode == 5 ) return;
			float factors = (Invert ? (1 - al) : al) * Lerp( MinimumMultiply, MaximumMultiply, al ) + Lerp( MinimumAdd, MaximumAdd, al );
			var lightColor = color * factors;

			foreach ( var v in TargetLightVolumes ) if ( SboxApi.Alive( v ) ) v.Color = lightColor;
			foreach ( var p in TargetPointLightVolumes ) if ( SboxApi.Alive( p ) ) p.Color = lightColor;

			if ( TargetMeshRenderers.Count == 0 ) return;
			var materialColor = lightColor * MaterialsIntensity;
			m_Block ??= new UnityEngine.MaterialPropertyBlock();
			m_Block.SetColor( "_EmissionColor", materialColor );
			if ( SetBaseColor ) m_Block.SetColor( "_Color", materialColor );
			foreach ( var r in TargetMeshRenderers )
			{
				if ( r is null ) continue;
				r.SetPropertyBlock( m_Block );
				// Emission: the VRC2Sbox materials read their self-illumination tint from g_vSelfIllumTint.
				// s&box API: verify — per-object attribute overrides on ModelRenderer.SceneObject.Attributes.
				if ( r.NativeComponent is Sandbox.ModelRenderer mr && mr.SceneObject != null )
					mr.SceneObject.Attributes.Set( "g_vSelfIllumTint", new global::Vector3( materialColor.r, materialColor.g, materialColor.b ) );
			}
		}

		UnityEngine.Color Normalize( UnityEngine.Color c )
		{
			if ( !NormalizeColors ) return c;
			UnityEngine.Color.RGBToHSV( c, out float h, out float s, out float v );
			return UnityEngine.Color.HSVToRGB( h, 1f, 1f );
		}

		static float Lerp( float a, float b, float t ) => a + (b - a) * Math.Clamp( t, 0f, 1f );

		float Sample( int delay, int band )
		{
			float al = band == 4 ? AudioLinkRuntime.Volume : AudioLinkRuntime.Band( band, delay );
			if ( !SmoothingEnabled )
			{
				m_Prev = al;
				return al;
			}
			float diff = MathF.Abs( MathF.Abs( al ) - MathF.Abs( m_Prev ) );
			float smoothing = Sandbox.Time.Delta / Lerp( Lerp( 0.25f, 1f, Smoothing ), Lerp( 1e-05f, 0.1f, Smoothing ), MathF.Pow( diff * 1.5f, 0.1f ) );
			m_Prev = m_Prev + (al - m_Prev) * Math.Clamp( smoothing, 0f, 1f );
			return m_Prev;
		}
	}

	/// <summary>
	/// Native port of VRCLightVolumes.LightVolumeTVGI: tints volumes / point lights with the average colour of a texture
	/// (a video screen). The texture is the exported static image, or one set at runtime (<see cref="Texture"/> /
	/// <see cref="RegisterTexture"/> for a video player's render target).
	/// </summary>
	[Title( "VRC Light Volume TV GI" ), Category( "VRC2Sbox" ), Icon( "tv" )]
	public sealed class LightVolumeTVGIComponent : Sandbox.Component, IUnityWrappable
	{
		[Property] public Sandbox.Texture Texture { get; set; }
		/// <summary>Name of the Unity render texture this component was reading (see <see cref="RegisterTexture"/>).</summary>
		[Property] public string RenderTextureName { get; set; }
		[Property] public bool AntiFlickering { get; set; } = true;
		[Property] public bool ClampSampleLightness { get; set; }
		public UnityEngine.Vector2 SampleLightnessRange = new( 0.003f, 0.3f );

		public readonly List<LightVolumeComponent> TargetLightVolumes = new();
		public readonly List<PointLightVolumeComponent> TargetPointLightVolumes = new();

		UnityEngine.Color m_Prev = UnityEngine.Color.black;
		float m_TimePrev;
		bool m_Pending;

		static readonly Dictionary<string, Sandbox.Texture> s_named = new();

		/// <summary>Provides the runtime texture that replaces a Unity render texture (e.g. from a video player extension).</summary>
		public static void RegisterTexture( string renderTextureName, Sandbox.Texture texture )
		{
			if ( string.IsNullOrEmpty( renderTextureName ) ) return;
			s_named[renderTextureName] = texture;
		}

		public UnityEngine.Component CreateUnityWrapper() => new VRCLightVolumes.LightVolumeTVGI( this );

		protected override void OnStart() => m_TimePrev = Sandbox.Time.Now;

		protected override void OnUpdate()
		{
			if ( Texture == null && !string.IsNullOrEmpty( RenderTextureName ) && s_named.TryGetValue( RenderTextureName, out var t ) ) Texture = t;
			if ( m_Pending || Texture == null || !Texture.IsValid ) return;
			m_Pending = true;
			try
			{
				// Smallest mip = the average colour, read back asynchronously like the original (VRCAsyncGPUReadback)
				// s&box API: verify — Texture.GetPixelsAsync( Action<ReadOnlySpan<Color32>>, int mip ), Texture.Mips
				Texture.GetPixelsAsync( OnPixels, Math.Max( 0, Texture.Mips - 1 ) );
			}
			catch ( Exception e )
			{
				SboxApi.WarnOnce( "lv-tvgi", "[VRC2Sbox] Light Volumes TV GI: texture readback failed (" + e.Message + ")." );
			}
		}

		void OnPixels( ReadOnlySpan<global::Color32> pixels )
		{
			m_Pending = false;
			if ( pixels.Length == 0 || !SboxApi.Alive( this ) ) return;
			float r = 0, g = 0, b = 0;
			foreach ( var p in pixels ) { r += p.r; g += p.g; b += p.b; }
			float n = pixels.Length * 255f;
			ApplyColor( new UnityEngine.Color( r / n, g / n, b / n, 1f ) );
		}

		void ApplyColor( UnityEngine.Color color )
		{
			float time = Sandbox.Time.Now;
			float dTime = time - m_TimePrev;
			m_TimePrev = time;

			if ( ClampSampleLightness )
			{
				UnityEngine.Color.RGBToHSV( color, out float h, out float s, out float v );
				if ( v > SampleLightnessRange.x && v < SampleLightnessRange.y ) color = UnityEngine.Color.HSVToRGB( h, s, SampleLightnessRange.y );
			}

			if ( AntiFlickering )
			{
				float rmean = (color.r + m_Prev.r) * 0.5f;
				float dr = color.r - m_Prev.r;
				float dg = color.g - m_Prev.g;
				float db = color.b - m_Prev.b;
				float diff = MathF.Sqrt( (2f + rmean) * dr * dr + 4f * dg * dg + (3f - rmean) * db * db ) / 3;
				float k = MathF.Pow( diff * 1.5f, 0.1f );
				float smoothing = dTime / (0.25f + (1e-05f - 0.25f) * Math.Clamp( k, 0f, 1f ));
				m_Prev = UnityEngine.Color.Lerp( m_Prev, color, smoothing );
			}
			else m_Prev = color;

			foreach ( var v in TargetLightVolumes ) if ( SboxApi.Alive( v ) ) v.Color = m_Prev;
			foreach ( var p in TargetPointLightVolumes ) if ( SboxApi.Alive( p ) ) p.Color = m_Prev;
		}
	}

	/// <summary>Ticks <see cref="LightVolumeRuntime"/> at the end of the update, before VrcFrameSystem applies the shader globals.</summary>
	public sealed class LightVolumeFrameSystem : Sandbox.GameObjectSystem
	{
		// s&box API: verify — GameObjectSystem(Scene), Listen(Stage, int order, Action, string)
		public LightVolumeFrameSystem( Sandbox.Scene scene ) : base( scene )
		{
			Listen( Stage.FinishUpdate, 900, Tick, "VRC2Sbox.LightVolumes" );
		}

		void Tick()
		{
			try { LightVolumeRuntime.Tick(); }
			catch ( Exception e ) { SboxApi.WarnOnce( "lv-tick", "[VRC2Sbox] Light Volumes: " + e.Message ); }
		}
	}
}
