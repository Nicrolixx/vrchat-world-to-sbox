using System.Collections.Generic;

namespace VRC2Sbox.Extensions.AudioLink
{
	/// <summary>
	/// C# access to the running AudioLink (SPEC §9.4), for other extensions and native components.
	/// All values come from the CPU copy of the AudioLink texture, i.e. exactly what shaders read.
	/// </summary>
	public static class AudioLinkRuntime
	{
		static readonly List<AudioLinkComponent> s_instances = new();

		/// <summary>The AudioLink instance that drives <c>_AudioTexture</c> (the last enabled one).</summary>
		public static AudioLinkComponent Active
		{
			get
			{
				for ( int i = s_instances.Count - 1; i >= 0; i-- )
				{
					var a = s_instances[i];
					if ( SboxApi.Alive( a ) ) return a;
					s_instances.RemoveAt( i );
				}
				return null;
			}
		}

		internal static void Register( AudioLinkComponent c )
		{
			s_instances.Remove( c );
			s_instances.Add( c );
		}

		internal static void Unregister( AudioLinkComponent c ) => s_instances.Remove( c );

		/// <summary>An AudioLink instance is running and has an audio source.</summary>
		public static bool Available
		{
			get
			{
				var a = Active;
				return a != null && a.AudioLinkEnabled && (SboxApi.Alive( a.Source ) || a.ExternalInput != null);
			}
		}

		/// <summary>Raw texel (x 0..127, y 0..63), like <c>AudioLinkData(uint2(x, y))</c>. Zero when no AudioLink runs.</summary>
		public static ALFloat4 Data( int x, int y )
		{
			var a = Active;
			return a != null ? a.Crt.Get( x, y ) : default;
		}

		/// <summary>Band 0..3 (bass, low-mid, high-mid, treble), history 0..127, value 0..1 (ALPASS_AUDIOLINK + (delay, band)).</summary>
		public static float Band( int band, int delay = 0 ) => Data( Clamp( delay, 0, 127 ), Clamp( band, 0, 3 ) ).x;

		/// <summary>Filtered level, filter 0..15 (ALPASS_FILTEREDAUDIOLINK + (filter, band)).</summary>
		public static float FilteredBand( int band, int filter ) => Data( Clamp( filter, 0, 15 ), 28 + Clamp( band, 0, 3 ) ).x;

		/// <summary>AudioLink's GetBandAsSmooth: smooth = false → history (delay 0..127), true → filtered (delay 0..15, 0 = least smoothed).</summary>
		public static float BandAsSmooth( int band, int delay, bool smooth )
			=> smooth ? FilteredBand( band, 15 - Clamp( delay, 0, 15 ) ) : Band( band, delay );

		/// <summary>Theme colour 0..3 (ALPASS_THEME_COLOR0..3).</summary>
		public static UnityEngine.Color ThemeColor( int index )
		{
			var p = Data( Clamp( index, 0, 3 ), 23 );
			return new UnityEngine.Color( p.x, p.y, p.z, p.w );
		}

		/// <summary>Chronotensity time (AudioLinkGetChronoTime(mode, band)): seconds-like value that advances with the band.</summary>
		public static float Chronotensity( int band, int mode )
			=> AudioLinkCrt.DecodeUInt( Data( 16 + Clamp( mode, 0, 7 ), 28 + Clamp( band, 0, 3 ) ) ) / 100000f;

		/// <summary>RMS level 0..1 (ALPASS_GENERALVU + (8,0), mean of left/right RMS).</summary>
		public static float Volume
		{
			get
			{
				var p = Data( 8, 22 );
				float v = (p.x + p.z) * 0.5f;
				return v < 0f ? 0f : v > 1f ? 1f : v;
			}
		}

		/// <summary>Amplitude of a frequency (13.75 .. 14080 Hz) in the DFT (AudioLinkGetAmplitudeAtFrequency, .x).</summary>
		public static float AmplitudeAtFrequency( float hertz )
		{
			if ( hertz <= 0f ) return 0f;
			float note = 24f * System.MathF.Log2( hertz / 13.75f );
			if ( note < 0f ) note = 0f;
			int n0 = (int)note;
			float f = note - n0;
			float a = Data( n0 % 128, 4 + n0 / 128 ).x, b = Data( (n0 + 1) % 128, 4 + (n0 + 1) / 128 ).x;
			return a + (b - a) * f;
		}

		/// <summary>The current AudioLink texture (null if none).</summary>
		public static Sandbox.Texture Texture => Active?.Texture;

		static int Clamp( int v, int a, int b ) => v < a ? a : v > b ? b : v;
	}
}
