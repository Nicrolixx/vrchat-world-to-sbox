using System;

// =====================================================================================
// CPU port of the AudioLink CustomRenderTexture (llealloo/AudioLink, MIT, AudioLink.shader + AudioLink.cginc).
// It produces the same 128x64 RGBA float texture, pixel for pixel layout-compatible with ALPASS_* (SPEC §9.6).
//
// The Unity CRT is double buffered and rendered in update zones; zones flagged "needSwap" make their output
// visible to the next zones. The same ordering is reproduced with 4 commit groups:
//   A: waveform                      -> commit
//   B: DFT                           -> commit
//   C: 4-band, general VU, ColorChord -> commit
//   D: autocorrelator, CC strip, CC lights, filtered 4-band + chronotensity, filtered VU, global strings -> commit
// Inside a group every pass reads the state committed before the group (like the GPU).
//
// No engine dependency here (pure C#), so the class can be unit-tested outside s&box. No per-frame allocation.
// =====================================================================================

namespace VRC2Sbox.Extensions.AudioLink
{
	/// <summary>Minimal float4 used by the CRT (HLSL semantics).</summary>
	public struct ALFloat4
	{
		public float x, y, z, w;
		public ALFloat4( float x, float y, float z, float w ) { this.x = x; this.y = y; this.z = z; this.w = w; }
		public ALFloat4( float s ) { x = y = z = w = s; }
		public static ALFloat4 operator +( ALFloat4 a, ALFloat4 b ) => new ALFloat4( a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w );
		public static ALFloat4 operator *( ALFloat4 a, float s ) => new ALFloat4( a.x * s, a.y * s, a.z * s, a.w * s );
		public static ALFloat4 Lerp( ALFloat4 a, ALFloat4 b, float t ) => new ALFloat4( a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t );
		public override string ToString() => $"({x:0.####}, {y:0.####}, {z:0.####}, {w:0.####})";
	}

	public sealed class AudioLinkCrt
	{
		// ---------------------------------------------------------------- layout (AudioLink.cginc)
		public const int Width = 128, Height = 64;
		public const int SampleCount = 4092;           // 4 x 1023 samples per channel at 48 kHz, oldest first
		public const float VersionMajor = 3.00f, VersionMinor = 1.02f;

		const int DftY = 4, WaveY = 6, VuX = 0, VuY = 22, CcX = 12, CcY = 22, CcColorsX = 25;
		const int CcStripY = 24, CcLightsY = 25, AutoCorrY = 27, FiltY = 28, ChronoX = 16, FvuX = 24, StringsX = 40;
		const int ExpBins = 24, ExpOct = 10, TotalBins = ExpBins * ExpOct, SampHist = 3069, Sps = 48000;
		const float BottomFreq = 13.75f, BaseAmplitude = 2.5f, DelayMin = 0.3f, DelayMax = 0.9f, DftQ = 4f;
		const float TrebleCorrection = 5f, FourBandRate = 90f, FreqFloor = 0.123f, FreqCeiling = 1f;
		const int CcMaxNotes = 10, CcEMaxBin = 192;
		const float CcNoteClosest = 3f, CcNewNoteGain = 8f;
		const float LogAttenuation = 0.68f, ContrastSlope = 0.63f, ContrastOffset = 0.62f, WaveInClamp = 2f;
		const float TwoPi = 6.28318530718f;

		static readonly float[] Lut = {
			0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f,
			0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f,
			0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.001f, 0.002f, 0.003f, 0.004f, 0.005f, 0.006f, 0.008f, 0.01f,
			0.012f, 0.014f, 0.017f, 0.02f, 0.022f, 0.025f, 0.029f, 0.032f, 0.036f, 0.04f, 0.044f, 0.048f, 0.053f, 0.057f, 0.062f, 0.067f, 0.072f, 0.078f, 0.083f, 0.089f,
			0.095f, 0.101f, 0.107f, 0.114f, 0.121f, 0.128f, 0.135f, 0.142f, 0.149f, 0.157f, 0.164f, 0.172f, 0.18f, 0.188f, 0.196f, 0.205f, 0.213f, 0.222f, 0.23f, 0.239f,
			0.248f, 0.257f, 0.266f, 0.276f, 0.285f, 0.294f, 0.304f, 0.313f, 0.323f, 0.333f, 0.342f, 0.352f, 0.362f, 0.372f, 0.381f, 0.391f, 0.401f, 0.411f, 0.421f, 0.431f,
			0.441f, 0.451f, 0.46f, 0.47f, 0.48f, 0.49f, 0.499f, 0.509f, 0.519f, 0.528f, 0.538f, 0.547f, 0.556f, 0.565f, 0.575f, 0.584f, 0.593f, 0.601f, 0.61f, 0.619f,
			0.627f, 0.636f, 0.644f, 0.652f, 0.66f, 0.668f, 0.676f, 0.684f, 0.691f, 0.699f, 0.706f, 0.713f, 0.72f, 0.727f, 0.734f, 0.741f, 0.747f, 0.754f, 0.76f, 0.766f,
			0.772f, 0.778f, 0.784f, 0.79f, 0.795f, 0.801f, 0.806f, 0.811f, 0.816f, 0.821f, 0.826f, 0.831f, 0.835f, 0.84f, 0.844f, 0.848f, 0.853f, 0.857f, 0.861f, 0.864f,
			0.868f, 0.872f, 0.875f, 0.879f, 0.882f, 0.885f, 0.888f, 0.891f, 0.894f, 0.897f, 0.899f, 0.902f, 0.904f, 0.906f, 0.909f, 0.911f, 0.913f, 0.914f, 0.916f, 0.918f,
			0.919f, 0.921f, 0.922f, 0.924f, 0.925f, 0.926f, 0.927f, 0.928f, 0.928f, 0.929f, 0.929f, 0.93f, 0.93f, 0.93f, 0.931f, 0.931f, 0.93f, 0.93f, 0.93f, 0.93f,
			0.929f, 0.929f, 0.928f, 0.927f, 0.926f, 0.925f, 0.924f, 0.923f, 0.922f, 0.92f, 0.919f, 0.917f, 0.915f, 0.913f, 0.911f, 0.909f, 0.907f, 0.905f, 0.903f, 0.9f,
		};

		// ---------------------------------------------------------------- state
		/// <summary>Committed texture (RGBA float, row-major, row 0 = AudioLink y 0). Upload this.</summary>
		public readonly float[] Data = new float[Width * Height * 4];
		readonly float[] m_Next = new float[Width * Height * 4];

		/// <summary>Input samples (48 kHz, oldest first, newest at index SampleCount-1) — fill before <see cref="Step"/>.</summary>
		public readonly float[] Left = new float[SampleCount];
		public readonly float[] Right = new float[SampleCount];

		// ---------------------------------------------------------------- uniforms (AudioLink.cs → audioMaterial)
		public float Gain = 1f, Bass = 1f, Treble = 1f;
		public float X0 = 0f, X1 = 0.25f, X2 = 0.5f, X3 = 0.75f;
		public float Threshold0 = 0.45f, Threshold1 = 0.45f, Threshold2 = 0.45f, Threshold3 = 0.45f;
		public float FadeLength = 0.25f, FadeExpFalloff = 0.75f;
		public bool Autogain = true;
		public float AutogainDerate = 0.1f;
		public float SourceVolume = 1f;
		/// <summary>Audio source position (Unity space, metres).</summary>
		public ALFloat4 SourcePosition;
		/// <summary>0 = ColorChord, 1 = custom, 2 = persistent ColorChord.</summary>
		public int ThemeColorMode;
		/// <summary>Custom theme colours (linear, as the shader receives them).</summary>
		public readonly ALFloat4[] CustomThemeColors = { new( 1, 1, 0, 1 ), new( 0, 0, 1, 1 ), new( 1, 0, 0, 1 ), new( 0, 1, 0, 1 ) };
		public float MediaVolume, MediaTime, MediaPlaying, MediaLoop;
		/// <summary>(instance time s, instance time MSW (x1024 s), local time of day s, debug).</summary>
		public ALFloat4 AdvancedTimeProps0;
		/// <summary>(network ms &amp; 65535, network ms &gt;&gt; 16, UTC days since 1970, UTC seconds of day).</summary>
		public ALFloat4 AdvancedTimeProps1;
		public ALFloat4 VersionNumberAndFps = new( 3.02f, VersionMajor, 0f, VersionMinor );
		/// <summary>(player count, is master, is instance owner, 0).</summary>
		public ALFloat4 PlayerCountAndData;
		/// <summary>Global strings: 4 strings x 8 float4 (32 float bit patterns each) — see <see cref="SetGlobalString"/>.</summary>
		readonly float[] m_Strings = new float[4 * 32];

		// scratch (ColorChord), allocated once
		readonly ALFloat4[] m_Notes = new ALFloat4[CcMaxNotes];
		readonly ALFloat4[] m_NotesB = new ALFloat4[CcMaxNotes];
		readonly float[] m_StripPlace = new float[CcMaxNotes];
		readonly ALFloat4[] m_StripColor = new ALFloat4[CcMaxNotes];
		readonly double[] m_AcR = new double[Width];
		readonly double[] m_AcG = new double[Width];

		float m_Dt = 1f / 60f;
		float m_Time;

		// ---------------------------------------------------------------- pixel access
		public ALFloat4 Get( int x, int y )
		{
			if ( (uint)x >= Width || (uint)y >= Height ) return default;
			int i = (y * Width + x) * 4;
			return new ALFloat4( Data[i], Data[i + 1], Data[i + 2], Data[i + 3] );
		}

		void Put( int x, int y, ALFloat4 v )
		{
			int i = (y * Width + x) * 4;
			m_Next[i] = v.x; m_Next[i + 1] = v.y; m_Next[i + 2] = v.z; m_Next[i + 3] = v.w;
		}

		void Commit() => Array.Copy( m_Next, Data, Data.Length );

		public void Clear()
		{
			Array.Clear( Data, 0, Data.Length );
			Array.Clear( m_Next, 0, m_Next.Length );
			Array.Clear( Left, 0, Left.Length );
			Array.Clear( Right, 0, Right.Length );
		}

		/// <summary>Stores a global string (index 0 = local player, 1 = master, 2/3 = custom), max 32 code points.</summary>
		public void SetGlobalString( int index, string s )
		{
			if ( (uint)index >= 4 ) return;
			int o = index * 32;
			Array.Clear( m_Strings, o, 32 );
			if ( string.IsNullOrEmpty( s ) ) return;
			int n = 0;
			for ( int i = 0; i < s.Length && n < 32; i++ )
			{
				int cp = s[i];
				if ( char.IsHighSurrogate( s[i] ) && i + 1 < s.Length && char.IsLowSurrogate( s[i + 1] ) )
				{
					cp = char.ConvertToUtf32( s[i], s[i + 1] );
					i++;
				}
				// Same as AudioLink.IntToFloatBits24Bit: the float's bit pattern is the code point (read with asuint).
				m_Strings[o + n++] = BitConverter.Int32BitsToSingle( cp & 0x007FFFFF );
			}
		}

		// ---------------------------------------------------------------- frame
		/// <summary>Runs one CRT update. dt = frame delta (s), time = shader _Time.y (s).</summary>
		public void Step( float dt, float time )
		{
			m_Dt = dt > 0f ? MathF.Min( dt, 0.25f ) : 1f / 60f;
			m_Time = time;
			Array.Copy( Data, m_Next, Data.Length );

			PassWaveform(); Commit();
			PassDft(); Commit();
			Pass4Band(); PassGeneralVu(); PassColorChord(); Commit();
			PassAutoCorrelator(); PassCcStrip(); PassCcLights(); PassFiltered(); PassFilteredVu(); PassStrings(); Commit();
		}

		// ---------------------------------------------------------------- helpers
		static float Saturate( float v ) => v < 0f ? 0f : v > 1f ? 1f : v;
		static float Lerp( float a, float b, float t ) => a + (b - a) * t;
		static float GlslMod( float x, float y ) => x - y * MathF.Floor( x / y );
		static float Frac( float x ) => x - MathF.Floor( x );
		static float Remap( float t, float a, float b, float u, float v ) => ((t - a) / (b - a)) * (v - u) + u;

		static uint ToUInt( float f )
		{
			if ( !(f > 0f) ) return 0u;
			if ( f >= 4294967295f ) return uint.MaxValue;
			return (uint)f;
		}

		static ALFloat4 EncodeUInt( uint v ) => new ALFloat4( v & 0x3ff, (v >> 10) & 0x3ff, (v >> 20) & 0x3ff, (v >> 30) & 0x3ff );

		public static uint DecodeUInt( ALFloat4 p ) => ToUInt( p.x ) + ToUInt( p.y ) * 1024u + ToUInt( p.z ) * 1048576u + ToUInt( p.w ) * 1073741824u;

		ALFloat4 Wave( int idx ) => Get( idx % Width, WaveY + idx / Width );
		ALFloat4 Dft( int bin ) => Get( bin % Width, DftY + bin / Width );

		float ReadL( int s ) => (uint)s < SampleCount ? Left[s] : 0f;
		float ReadR( int s ) => (uint)s < SampleCount ? Right[s] : 0f;

		public static ALFloat4 HsvToRgb( float h, float s, float v )
		{
			float r = 0, g = 0, b = 0;
			float c = v * s;
			float hh = h * 6f;
			float x = c * (1f - MathF.Abs( (hh % 2f) - 1f ));
			if ( s != 0f )
			{
				float i = MathF.Floor( hh );
				if ( i == 0 ) { r = c; g = x; }
				else if ( i == 1 ) { r = x; g = c; }
				else if ( i == 2 ) { g = c; b = x; }
				else if ( i == 3 ) { g = x; b = c; }
				else if ( i == 4 ) { r = x; b = c; }
				else { r = c; b = x; }
			}
			float m = v - c;
			return new ALFloat4( r + m, g + m, b + m, 0f );
		}

		/// <summary>AudioLinkCCtoRGB (rgb in xyz).</summary>
		public static ALFloat4 CcToRgb( float bin, float intensity, int rootNote )
		{
			float note = bin / ExpBins * 12f;
			note = GlslMod( 4f - note + rootNote, 12f );
			float hue;
			if ( note < 4f ) hue = note / 24f;
			else if ( note < 8f ) hue = (note - 2f) / 12f;
			else hue = (note - 4f) / 8f;
			float val = intensity - 0.1f;
			return HsvToRgb( hue % 1f, 1f, Math.Clamp( val, 0f, 1f ) );
		}

		// ---------------------------------------------------------------- Pass2: waveform (zone 0, swap)
		void PassWaveform()
		{
			float incomingGain = 1f / Math.Clamp( SourceVolume, 0.001f, 1f );
			if ( Autogain )
			{
				var lastAutoGain = Get( VuX + 11, VuY );
				incomingGain *= 1f / (lastAutoGain.x + AutogainDerate);
			}
			for ( int frame = 0; frame < 2048; frame++ )
			{
				float rx = 0, ry = 0, rz = 0, rw = 0;
				if ( frame < 2046 )
				{
					int s = frame * 2;
					rx = (ReadL( s ) + ReadR( s ) + ReadL( s + 1 ) + ReadR( s + 1 )) / 4f;
					rw = (ReadL( s ) - ReadR( s ) + ReadL( s + 1 ) - ReadR( s + 1 )) / 4f;
				}
				ry = (ReadL( frame ) + ReadR( frame )) / 2f;
				if ( frame < 1023 )
				{
					int s = frame * 4;
					rz = (ReadL( s ) + ReadR( s ) + ReadL( s + 1 ) + ReadR( s + 1 ) + ReadL( s + 2 ) + ReadR( s + 2 ) + ReadL( s + 3 ) + ReadR( s + 3 )) / 8f;
				}
				Put( frame % Width, WaveY + frame / Width, new ALFloat4(
					Math.Clamp( rx * incomingGain, -WaveInClamp, WaveInClamp ),
					Math.Clamp( ry * incomingGain, -WaveInClamp, WaveInClamp ),
					Math.Clamp( rz * incomingGain, -WaveInClamp, WaveInClamp ),
					Math.Clamp( rw * incomingGain, -WaveInClamp, WaveInClamp ) ) );
			}
		}

		// ---------------------------------------------------------------- Pass1: DFT (zone 1, swap)
		void PassDft()
		{
			const int half = SampHist / 2; // 1534
			float delayCoef = Lerp( DelayMin, DelayMax, FadeLength );
			for ( int note = 0; note < Width * 2; note++ )
			{
				int x = note % Width, y = DftY + note / Width;
				var last = Get( x, y );
				double phaseDelta = Math.Pow( 2.0, note / (double)ExpBins );
				phaseDelta = ((phaseDelta * BottomFreq) / Sps) * TwoPi * 2.0; // x2: 24 kSPS
				double phase0 = -phaseDelta * SampHist / 2.0;
				double halfWindow = DftQ / (phaseDelta / TwoPi);
				double center = half - halfWindow;

				// The triangular window is zero outside |idx - center| < halfWindow: only iterate there.
				int start = Math.Max( 0, (int)Math.Floor( center - halfWindow ) );
				double ax = 0, ay = 0, totalWindow = 0;
				double s = Math.Sin( phase0 + start * phaseDelta ), c = Math.Cos( phase0 + start * phaseDelta );
				double sd = Math.Sin( phaseDelta ), cd = Math.Cos( phaseDelta );
				for ( int idx = start; idx < half; idx++ )
				{
					double window = halfWindow - Math.Abs( idx - center );
					if ( window > 0 )
					{
						float af = Data[((WaveY + idx / Width) * Width + idx % Width) * 4];
						ax += s * af * window;
						ay += c * af * window;
						totalWindow += window;
					}
					double ns = s * cd + c * sd;
					c = c * cd - s * sd;
					s = ns;
				}
				float magPhase = (float)Math.Atan2( ay, ax );
				float mag = totalWindow > 0 ? (float)(Math.Sqrt( ax * ax + ay * ay ) / totalWindow) * BaseAmplitude * Gain : 0f;
				mag *= Lut[Math.Min( note, 239 )] * TrebleCorrection + 1f;
				float magFilt = Lerp( mag, last.z, delayCoef );
				float freqNormalized = note / (float)(ExpOct * ExpBins);
				float magEq = magFilt * (((1f - freqNormalized) * Bass) + (freqNormalized * Treble));
				Put( x, y, new ALFloat4( mag, magEq, magFilt, magPhase ) );
			}
		}

		// ---------------------------------------------------------------- Pass3: 4-band (zone 2)
		void Pass4Band()
		{
			float tanSlope = MathF.Tan( 1.57f * ContrastSlope );
			float logAtt4 = LogAttenuation * LogAttenuation * LogAttenuation * LogAttenuation;
			float fadeCube = (FadeLength - 1f) * (FadeLength - 1f) * (FadeLength - 1f); // pow(x,3) is expanded by fxc (negative base ok)
			float timing = Get( VuX + 4, VuY + 1 ).x + m_Dt * FourBandRate;
			int framesToRoll = (int)MathF.Floor( timing );

			for ( int band = 0; band < 4; band++ )
			{
				float xb = band == 0 ? X0 : band == 1 ? X1 : band == 2 ? X2 : X3;
				float threshold = band == 0 ? Threshold0 : band == 1 ? Threshold1 : band == 2 ? Threshold2 : Threshold3;
				int binStart = (int)ToUInt( Remap( xb, 0f, 1f, FreqFloor * TotalBins, FreqCeiling * TotalBins ) );
				int binEnd = band != 3
					? (int)ToUInt( Remap( band == 0 ? X1 : band == 1 ? X2 : X3, 0f, 1f, FreqFloor * TotalBins, FreqCeiling * TotalBins ) )
					: (int)(FreqCeiling * TotalBins);
				binEnd = Math.Min( binEnd, Width * 2 );
				float total = 0f;
				for ( int i = binStart; i < binEnd; i++ ) total += Dft( i ).y;
				float magnitude = binEnd > binStart ? total / (binEnd - binStart) : 0f;

				// Log attenuation, contrast
				magnitude = Saturate( magnitude * (MathF.Log( 1.1f ) / MathF.Log( 1.1f + logAtt4 * (1f - magnitude) )) ) / (threshold * threshold);
				magnitude = Saturate( magnitude * tanSlope + magnitude + ContrastOffset * tanSlope - tanSlope );

				// Fade
				float lastMagnitude = Get( 0, band ).y;
				lastMagnitude -= -1f * fadeCube;
				float lm1 = lastMagnitude - 1f;
				lastMagnitude = Saturate( lastMagnitude * (1f + (lm1 * lm1 * lm1 * lm1 * FadeExpFalloff) - FadeExpFalloff) );
				magnitude = MathF.Max( lastMagnitude, magnitude );
				if ( float.IsNaN( magnitude ) ) magnitude = 0f;
				Put( 0, band, new ALFloat4( magnitude, magnitude, magnitude, 1f ) );

				// History: slide at 90 Hz
				float first = Get( 0, band ).x, second = Get( 1, band ).x;
				for ( int x = 1; x < Width; x++ )
				{
					if ( framesToRoll <= 0 ) Put( x, band, Get( x, band ) );
					else if ( x > framesToRoll ) Put( x, band, Get( x - framesToRoll, band ) );
					else Put( x, band, new ALFloat4( Lerp( first, second, (x - 1) / (float)framesToRoll ) ) );
				}
			}
		}

		// ---------------------------------------------------------------- Pass5: general VU and info (zone 3)
		void PassGeneralVu()
		{
			float totL = 0, totR = 0, peakL = 0, peakR = 0;
			for ( int i = 0; i < 1024; i++ )
			{
				var f = Wave( i );
				float l = f.x + f.w, r = f.x - f.w;
				totL += l * l; totR += r * r;
				peakL = MathF.Max( peakL, MathF.Abs( l ) );
				peakR = MathF.Max( peakR, MathF.Abs( r ) );
			}
			var rmsPeak = new ALFloat4( MathF.Sqrt( totL / 1024f ), peakL, MathF.Sqrt( totR / 1024f ), peakR );

			var markerValue = Get( VuX + 9, VuY );
			var markerTimes = Get( VuX + 10, VuY );
			var lastAutogain = Get( VuX + 11, VuY );
			markerTimes = markerTimes + new ALFloat4( m_Dt );
			if ( markerValue.x < rmsPeak.x || markerTimes.x > 1f ) { markerValue.x = rmsPeak.x; markerTimes.x = 0; }
			if ( markerValue.y < rmsPeak.y || markerTimes.y > 1f ) { markerValue.y = rmsPeak.y; markerTimes.y = 0; }
			if ( markerValue.z < rmsPeak.z || markerTimes.z > 1f ) { markerValue.z = rmsPeak.z; markerTimes.z = 0; }
			if ( markerValue.w < rmsPeak.w || markerTimes.w > 1f ) { markerValue.w = rmsPeak.w; markerTimes.w = 0; }

			// Row 0
			Put( 0, VuY, VersionNumberAndFps );
			{
				var lastVal = Get( 1, VuY );
				float frameCount = lastVal.x + 1f, fpsCount = lastVal.y + 1f, lastFps = lastVal.z, lastTimeFps = lastVal.w;
				if ( frameCount >= 7776000f ) frameCount = 0;
				if ( lastTimeFps > m_Time ) lastTimeFps = 0;
				if ( m_Time > lastTimeFps + 1f ) { lastFps = fpsCount; fpsCount = 0; lastTimeFps = m_Time; }
				Put( 1, VuY, new ALFloat4( frameCount, fpsCount, lastFps, lastTimeFps ) );
			}
			{
				uint dtms = ToUInt( AdvancedTimeProps0.x * 1000f );
				uint dtms2 = ToUInt( AdvancedTimeProps0.y * 1000f + (dtms >> 10) );
				Put( 2, VuY, new ALFloat4( dtms & 0x3ff, dtms2 & 0x3ff, (dtms2 >> 10) & 0x3ff, (dtms2 >> 20) & 0x3ff ) );
			}
			{
				int ftpa = (int)(AdvancedTimeProps0.z * 1000f);
				Put( 3, VuY, new ALFloat4( ftpa & 0x3ff, (ftpa >> 10) & 0x3ff, (ftpa >> 20) & 0x3ff, 0 ) );
			}
			{
				float major = AdvancedTimeProps1.y;
				if ( major < 0 ) major = 65536 + major;
				uint net = ToUInt( AdvancedTimeProps1.x ) | (ToUInt( major ) << 16);
				Put( 4, VuY, EncodeUInt( net ) );
			}
			Put( 5, VuY, new ALFloat4( MediaVolume, MediaTime, MediaPlaying, MediaLoop ) );
			Put( 6, VuY, PlayerCountAndData );
			Put( 7, VuY, new ALFloat4( AdvancedTimeProps0.w, m_Dt, markerTimes.y, 1 ) );
			Put( 8, VuY, rmsPeak );
			Put( 9, VuY, markerValue );
			Put( 10, VuY, markerTimes );
			{
				float deratePeak = peakL * (lastAutogain.x + AutogainDerate);
				lastAutogain.x = deratePeak > lastAutogain.x ? Lerp( deratePeak, lastAutogain.x, 0.5f ) : Lerp( deratePeak, lastAutogain.x, 0.995f );
				lastAutogain.y = Lerp( peakL, lastAutogain.y, 0.95f );
				Put( 11, VuY, lastAutogain );
			}

			// Row 1
			for ( int i = 0; i < 4; i++ )
			{
				if ( ThemeColorMode == 1 ) { Put( i, VuY + 1, CustomThemeColors[i] ); continue; }
				var cc = Get( CcColorsX + i, CcY + (ThemeColorMode == 2 ? 1 : 0) );
				Put( i, VuY + 1, new ALFloat4( cc.x, cc.y, cc.z, 1f ) );
			}
			{
				var lastval = Get( 4, VuY + 1 );
				lastval.x += m_Dt * FourBandRate;
				lastval.x -= MathF.Floor( lastval.x );
				Put( 4, VuY + 1, lastval );
			}
			Put( 5, VuY + 1, EncodeUInt( ToUInt( AdvancedTimeProps1.z ) ) );
			Put( 6, VuY + 1, EncodeUInt( ToUInt( AdvancedTimeProps1.w * 1000f ) ) );
			Put( 7, VuY + 1, SourcePosition );
			for ( int i = 8; i < 12; i++ ) Put( i, VuY + 1, default );
		}

		// ---------------------------------------------------------------- Pass6: ColorChord notes (zone 4, swap)
		static float NoteWrap( float note1, float note2 )
		{
			float diff = GlslMod( note2 - note1, ExpBins );
			return diff > ExpBins / 2 ? diff - ExpBins : diff;
		}

		void PassColorChord()
		{
			float vuAmplitude = Get( VuX + 8, VuY ).y * Gain;
			float noteMinimum = 0.00f + 0.1f * vuAmplitude;
			var notes = m_Notes;
			var notesB = m_NotesB;
			for ( int i = 0; i < CcMaxNotes; i++ )
			{
				var n = Get( CcX + i + 1, CcY );
				notes[i] = new ALFloat4( n.x, 0, n.z, n.w );
				notesB[i] = Get( CcX + i + 1, CcY + 1 );
			}
			var noteSummaryB = Get( CcX, CcY + 1 );
			float lastAmplitude = Dft( ExpBins ).z;
			float thisAmplitude = Dft( 1 + ExpBins ).z;

			for ( int i = ExpBins + 2; i < CcEMaxBin; i++ )
			{
				float nextAmplitude = Dft( i ).z;
				if ( thisAmplitude > lastAmplitude && thisAmplitude > nextAmplitude && thisAmplitude > noteMinimum )
				{
					float diffA = thisAmplitude - nextAmplitude;
					float diffB = thisAmplitude - lastAmplitude;
					float noteFreq = GlslMod( i - 1, ExpBins );
					if ( diffA < diffB ) noteFreq -= 1f - diffA / diffB;
					else noteFreq += 1f - diffB / diffA;

					int closestNote = -1, freeNote = -1;
					float closestDist = CcNoteClosest;
					for ( int j = 0; j < CcMaxNotes; j++ )
					{
						float dist = MathF.Abs( NoteWrap( notes[j].x, noteFreq ) );
						if ( notes[j].z <= 0 ) { if ( freeNote == -1 ) freeNote = j; }
						else if ( dist < closestDist ) { closestDist = dist; closestNote = j; }
					}

					float thisIntensity = thisAmplitude * CcNewNoteGain;
					if ( closestNote != -1 )
					{
						var n = notes[closestNote];
						float drag = NoteWrap( n.x, noteFreq ) * 0.05f;
						float mn = MathF.Max( n.y, thisAmplitude * CcNewNoteGain ) + thisAmplitude * CcNewNoteGain * 0.3f;
						notes[closestNote] = new ALFloat4( n.x + drag, mn, n.z, n.w );
					}
					else if ( freeNote != -1 )
					{
						int jc = 0;
						for ( int ji = 0; ji < CcMaxNotes && jc != CcMaxNotes; ji++ )
						{
							noteSummaryB.x += 1;
							if ( noteSummaryB.x > 1023 ) noteSummaryB.x = 0;
							for ( jc = 0; jc < CcMaxNotes; jc++ )
								if ( notesB[jc].x == noteSummaryB.x ) break;
						}
						notes[freeNote] = new ALFloat4( noteFreq, thisIntensity, thisIntensity, thisIntensity );
						notesB[freeNote] = new ALFloat4( noteSummaryB.x, m_Dt, 0, 0 );
					}
				}
				lastAmplitude = thisAmplitude;
				thisAmplitude = nextAmplitude;
			}

			var newNoteSummary = default( ALFloat4 );
			var newNoteSummaryB = noteSummaryB;
			newNoteSummaryB.y = 0; // AUDIOLINK_ROOTNOTE
			float iir1 = MathF.Pow( 0.0018f, m_Dt ), iir2 = MathF.Pow( 5.822e-5f, m_Dt );
			float cdecay1 = (0.01f * 60f) * m_Dt, cdecay2 = 0f;

			for ( int i = 0; i < CcMaxNotes; i++ )
			{
				var n1 = notes[i];
				var n1B = notesB[i];
				for ( int j = 0; j < CcMaxNotes; j++ )
				{
					var n2 = notes[j];
					if ( n2.z > 0 && j > i && n1.z > 0 )
					{
						float dist = MathF.Abs( NoteWrap( n1.x, n2.x ) );
						if ( dist < CcNoteClosest )
						{
							float drag = NoteWrap( n1.x, n2.x ) * 0.5f;
							n1 = new ALFloat4( n1.x + drag, n1.y + thisAmplitude, n1.z, n1.w );
							notes[j] = default;
							notesB[j] = new ALFloat4( i, -1, 0, 0 );
						}
					}
				}
				if ( n1.z >= 0 )
				{
					n1.x = GlslMod( n1.x, ExpBins );
					n1.z = Lerp( n1.y, n1.z, iir1 ) - cdecay1;
					n1.w = Lerp( n1.y, n1.w, iir2 ) - cdecay2;
					n1B.y += m_Dt;
					if ( n1.z < noteMinimum ) { n1 = new ALFloat4( -1 ); n1B = default; }
				}
				if ( n1.z >= 0 )
				{
					n1.y = MathF.Pow( MathF.Max( n1.z - noteMinimum * 10f, 0f ), 1.5f );
					newNoteSummary = newNoteSummary + new ALFloat4( 1f, n1.y, n1.z, n1.w );
				}
				notes[i] = n1;
				notesB[i] = n1B;
			}

			float sortedNoteSlotValue = -1000f;
			newNoteSummaryB.z = 0;
			for ( int i = 0; i < CcMaxNotes; i++ )
			{
				newNoteSummaryB.z += notes[i].z > 0 ? 1 : 0;
				float closestToSlot = 100f;
				int sortId = -1;
				for ( int j = 0; j < CcMaxNotes; j++ )
				{
					var n2 = notes[j];
					float noteFreqB = GlslMod( -notes[0].x + 0.5f + n2.x, ExpBins );
					if ( n2.z > 0 && noteFreqB > sortedNoteSlotValue && noteFreqB < closestToSlot )
					{
						closestToSlot = noteFreqB;
						sortId = j;
					}
				}
				sortedNoteSlotValue = closestToSlot;
				notesB[i] = new ALFloat4( notesB[i].x, notesB[i].y, sortId, notesB[i].w );
			}

			// Output: summary / notes[10] / 0 / 0 / colors
			Put( CcX, CcY, newNoteSummary );
			Put( CcX, CcY + 1, newNoteSummaryB );
			for ( int i = 0; i < CcMaxNotes; i++ )
			{
				Put( CcX + 1 + i, CcY, notes[i] );
				Put( CcX + 1 + i, CcY + 1, notesB[i] );
			}
			Put( CcX + 11, CcY, default ); Put( CcX + 12, CcY, default );
			Put( CcX + 11, CcY + 1, default ); Put( CcX + 12, CcY + 1, default );
			for ( int lx = CcMaxNotes + 3; lx < CcMaxNotes * 2 + 4; lx++ )
			{
				int id = lx - (CcMaxNotes + 2);
				var thisNote = id < CcMaxNotes ? notes[id] : default;
				var c0 = CcToRgb( GlslMod( thisNote.x, ExpBins ), thisNote.z * 0.4f, 0 );
				Put( CcX + lx, CcY, new ALFloat4( c0.x, c0.y, c0.z, 1f ) );

				var prev = Get( CcX + lx, CcY + 1 );
				var c1 = CcToRgb( GlslMod( thisNote.x, ExpBins ), 1.1f, 0 );
				float t = Saturate( thisNote.z );
				Put( CcX + lx, CcY + 1, new ALFloat4( Lerp( prev.x, c1.x, t ), Lerp( prev.y, c1.y, t ), Lerp( prev.z, c1.z, t ), thisNote.z ) );
			}
		}

		// ---------------------------------------------------------------- Pass7: autocorrelator (zone 5)
		void PassAutoCorrelator()
		{
			const int maxBin = 120;
			const float fvr = 15f;
			// Accumulate per bin with an angle-addition recurrence (no per-pixel cos).
			var totR = m_AcR;
			var totG = m_AcG;
			Array.Clear( totR, 0, Width );
			Array.Clear( totG, 0, Width );
			for ( int i = 0; i < maxBin; i++ )
			{
				float bin = Dft( i ).z;
				double b2 = bin * bin;
				if ( b2 == 0 ) continue;
				double w = Math.Pow( 2, i / 24.0 ) * BottomFreq / Sps * TwoPi * fvr;
				double gMul = (i % 4) <= 1 ? 4.0 : 0.0;
				double cw = Math.Cos( w ), sw = Math.Sin( w );
				double c1 = 1, s1 = 0;                                   // angle w*x
				double c2 = Math.Cos( i * 0.32 ), s2 = Math.Sin( i * 0.32 ); // angle w*x + i*0.32
				for ( int x = 0; x < Width; x++ )
				{
					totR[x] += c1 * b2;
					totG[x] += c2 * gMul * b2;
					double nc1 = c1 * cw - s1 * sw; s1 = s1 * cw + c1 * sw; c1 = nc1;
					double nc2 = c2 * cw - s2 * sw; s2 = s2 * cw + c2 * sw; c2 = nc2;
				}
			}
			for ( int x = 0; x < Width; x++ ) Put( x, AutoCorrY, new ALFloat4( (float)totR[x], (float)totG[x], 0, 1 ) );
		}

		// ---------------------------------------------------------------- Pass8: ColorChord linear strip (zone 6)
		void PassCcStrip()
		{
			float totalPower = Get( CcX, CcY ).y;
			int count = 0;
			float place = 0f;
			for ( int p = 0; p < CcMaxNotes; p++ )
			{
				var nb = Get( CcX + 1 + p, CcY + 1 );
				int idx = 1 + (int)nb.z;
				var peak = Get( CcX + Math.Clamp( idx, 0, 11 ), CcY );
				if ( peak.y <= 0 ) continue;
				place += peak.y / totalPower;
				m_StripPlace[count] = place;
				var c = CcToRgb( peak.x, peak.w * 0.3f, 0 );
				m_StripColor[count] = new ALFloat4( c.x, c.y, c.z, 1f );
				count++;
			}
			for ( int x = 0; x < Width; x++ )
			{
				float u = (x + 0.5f) / Width;
				var col = new ALFloat4( 0, 0, 0, 1 );
				for ( int k = 0; k < count; k++ )
					if ( m_StripPlace[k] >= u ) { col = m_StripColor[k]; break; }
				Put( x, CcStripY, col );
			}
		}

		// ---------------------------------------------------------------- Pass9: ColorChord lights (zone 7)
		static float TinyRand( float u, float v, float w ) => Frac( MathF.Cos( u * 137.945f + v * 942.32f + w * 593.46f ) * 442.5662f );

		ALFloat4 CcNote( float index ) => Get( CcX + Math.Clamp( (int)(index + 1), 0, 11 ), CcY );

		void PassCcLights()
		{
			float cumulative = 0f;
			for ( int n = 0; n < CcMaxNotes; n++ )
			{
				float unic = Get( CcX + n + 1, CcY ).y;
				if ( unic > 0 ) cumulative += unic;
			}
			for ( int row = 0; row < 2; row++ )
			{
				for ( int x = 0; x < Width; x++ )
				{
					var cell = Get( x, CcLightsY + 1 );
					var thisNote = CcNote( cell.x );
					cell.y -= 1.0f * 0.01f;
					if ( thisNote.y < cell.y || cell.y <= 0 || thisNote.z < 0 )
					{
						float minToAcquire = TinyRand( x, row, m_Time / 20f );
						var selected = default( ALFloat4 );
						int selectedNo = -1;
						float sofar = 0f;
						for ( int n = 0; n < CcMaxNotes; n++ )
						{
							var note = Get( CcX + n + 1, CcY );
							if ( note.y > 0 )
							{
								sofar += note.y;
								if ( sofar / cumulative > minToAcquire ) { selected = note; selectedNo = n; break; }
							}
						}
						if ( selected.z > 0f ) { cell.x = selectedNo; cell.y = selected.y * 0.5f; }
						else { cell.x = 0; cell.y = 0; }
					}
					thisNote = CcNote( cell.x );
					if ( row == 0 )
					{
						if ( cell.y <= 0 ) Put( x, CcLightsY, default );
						else
						{
							var c = CcToRgb( GlslMod( thisNote.x, ExpBins ), thisNote.w / 3f, 0 );
							Put( x, CcLightsY, new ALFloat4( c.x, c.y, c.z, 1f ) );
						}
					}
					else Put( x, CcLightsY + 1, cell );
				}
			}
		}

		// ---------------------------------------------------------------- Pass10: filtered 4-band + chronotensity (zone 8)
		void PassFiltered()
		{
			for ( int band = 0; band < 4; band++ )
			{
				int y = FiltY + band;
				var baseVal = Get( 0, band );
				float k = MathF.Pow( 0.55f, m_Dt );
				float kp = 1f;
				for ( int x = 0; x < 16; x++ )
				{
					kp *= k; // pow(pow(.55, dt), x + 1)
					Put( x, y, ALFloat4.Lerp( baseVal, Get( x, y ), kp ) );
				}
				float filtered = Get( 0, y ).x;
				float slightly = Get( 4, y ).x;
				float raw = Get( 0, band ).x;
				for ( int x = ChronoX; x < ChronoX + 8; x++ )
				{
					uint value = DecodeUInt( Get( x, y ) );
					float comparing = (x & 1) != 0 ? slightly : baseVal.x;
					float diff = comparing - filtered;
					int mode = (x - 16) / 2;
					float valueDiff;
					if ( mode == 0 ) valueDiff = MathF.Max( diff, 0 );
					else if ( mode == 1 ) valueDiff = diff;
					else if ( mode == 2 ) valueDiff = MathF.Max( -diff, 0 );
					else if ( (x & 1) != 0 ) valueDiff = MathF.Max( -(raw - 0.05f), 0 ) * 2f;
					else valueDiff = MathF.Max( raw - 0.05f, 0 ) * 0.5f;
					double nv = (double)value + valueDiff * m_Dt * 1048576.0;
					uint next = nv <= 0 ? 0u : (uint)((ulong)nv & 0xFFFFFFFFul);
					Put( x, y, EncodeUInt( next ) );
				}
			}
		}

		// ---------------------------------------------------------------- Pass11: filtered VU (zone 9)
		void PassFilteredVu()
		{
			var rmsPeak = Get( VuX + 8, VuY );
			float k = MathF.Pow( 0.046f, m_Dt );
			for ( int ly = 0; ly < 4; ly++ )
			{
				int y = FiltY + ly;
				float kp = 1f;
				for ( int lx = 0; lx < 16; lx++ )
				{
					int x = FvuX + lx;
					if ( lx < 4 )
					{
						kp *= k;
						var prev = Get( x, y );
						var lastFiltered = Get( x, FiltY );
						float f = Lerp( rmsPeak.x, lastFiltered.x, kp );
						var marker = Get( x, FiltY + 2 );
						var timer = Get( x, FiltY + 3 );
						bool px = f > marker.x || timer.x > 0.5f, py = f > marker.y || timer.y > 0.5f;
						bool pz = f > marker.z || timer.z > 0.5f, pw = f > marker.w || timer.w > 0.5f;
						switch ( ly )
						{
							case 0: Put( x, y, new ALFloat4( f ) ); break;
							case 1:
								Put( x, y, new ALFloat4( MarkerFall( prev.x, marker.x, f ), MarkerFall( prev.y, marker.y, f ), MarkerFall( prev.z, marker.z, f ), MarkerFall( prev.w, marker.w, f ) ) );
								break;
							case 2: Put( x, y, new ALFloat4( px ? f : marker.x, py ? f : marker.y, pz ? f : marker.z, pw ? f : marker.w ) ); break;
							default: Put( x, y, new ALFloat4( px ? 0 : prev.x + m_Dt, py ? 0 : prev.y + m_Dt, pz ? 0 : prev.z + m_Dt, pw ? 0 : prev.w + m_Dt ) ); break;
						}
					}
					else if ( lx == 5 )
					{
						var prev = Get( x, y );
						float nowv = Get( 0, ly ).x;
						float beatdist = 0;
						if ( prev.x > prev.y && prev.x > nowv ) { beatdist = prev.z; prev.z = 0; }
						Put( x, y, new ALFloat4( nowv, prev.x, prev.z + 1, beatdist ) );
					}
					else Put( x, y, new ALFloat4( 1f ) );
				}
			}
		}

		static float MarkerFall( float prev, float marker, float filtered )
		{
			float speed = Lerp( 0.1f, 0.05f, MathF.Abs( prev - marker ) );
			return MathF.Max( filtered, Lerp( prev, marker, speed ) );
		}

		// ---------------------------------------------------------------- Pass12: global strings (zone 10)
		void PassStrings()
		{
			for ( int s = 0; s < 4; s++ )
				for ( int c = 0; c < 8; c++ )
				{
					int o = s * 32 + c * 4;
					Put( StringsX + c, FiltY + s, new ALFloat4( m_Strings[o], m_Strings[o + 1], m_Strings[o + 2], m_Strings[o + 3] ) );
				}
		}
	}
}
