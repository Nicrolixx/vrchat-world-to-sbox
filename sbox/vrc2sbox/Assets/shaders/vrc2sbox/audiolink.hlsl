// VRC2Sbox — AudioLink shader API for s&box (SPEC §9.3, §9.6).
// Port of llealloo's AudioLink.cginc (AudioLink 1.x/2.x, MIT licence, https://github.com/llealloo/audiolink).
//
// The 128x64 RGBA float texture is computed on the CPU by VRC2Sbox.Extensions.AudioLink.AudioLinkComponent (same
// layout as the Unity CustomRenderTexture) and bound as the global attributes:
//    _AudioTexture            Texture2D, 128 x 64, RGBA32F, texel (0,0) = AudioLink pixel (0,0)
//    _AudioTexture_TexelSize  float4 (1/128, 1/64, 128, 64), or 0 when no AudioLink runs
// Every public function / constant of AudioLink.cginc is kept with the same name, so ported shaders work unchanged.
// Positions returned by AudioLinkGetAudioSourcePosition() are in UNITY space (metres): use V2S_ToSboxPos to convert.
//
// Global declaration syntax: the current s&box Slang syntax ([Attribute( "Name" )] on module globals). Define
// V2S_AL_LEGACY_SYNTAX before including this file for the legacy "Type Name < Attribute( "Name" ); >;" annotations.

#ifndef AUDIOLINK_CGINC_INCLUDED
#define AUDIOLINK_CGINC_INCLUDED
#define VRC2SBOX_AUDIOLINK_HLSL

// Map of where features in AudioLink are.
#define ALPASS_DFT                      uint2(0,4)  //Size: 128, 2
#define ALPASS_WAVEFORM                 uint2(0,6)  //Size: 128, 16
#define ALPASS_AUDIOLINK                uint2(0,0)  //Size: 128, 4
#define ALPASS_AUDIOBASS                uint2(0,0)  //Size: 128, 1
#define ALPASS_AUDIOLOWMIDS             uint2(0,1)  //Size: 128, 1
#define ALPASS_AUDIOHIGHMIDS            uint2(0,2)  //Size: 128, 1
#define ALPASS_AUDIOTREBLE              uint2(0,3)  //Size: 128, 1
#define ALPASS_AUDIOLINKHISTORY         uint2(1,0)  //Size: 127, 4
#define ALPASS_GENERALVU                uint2(0,22) //Size: 12, 1
#define ALPASS_GENERALVU_INSTANCE_TIME  uint2(2,22) //Size: 1, 1
#define ALPASS_GENERALVU_LOCAL_TIME     uint2(3,22) //Size: 1, 1
#define ALPASS_GENERALVU_NETWORK_TIME   uint2(4,22) //Size: 1, 1
#define ALPASS_GENERALVU_PLAYERINFO     uint2(6,22) //Size: 1, 1
#define ALPASS_THEME_COLOR0             uint2(0,23) //Size: 1, 1
#define ALPASS_THEME_COLOR1             uint2(1,23) //Size: 1, 1
#define ALPASS_THEME_COLOR2             uint2(2,23) //Size: 1, 1
#define ALPASS_THEME_COLOR3             uint2(3,23) //Size: 1, 1
#define ALPASS_GENERALVU_UNIX_DAYS      uint2(5,23) //Size: 1, 1
#define ALPASS_GENERALVU_UNIX_SECONDS   uint2(6,23) //Size: 1, 1
#define ALPASS_GENERALVU_SOURCE_POS     uint2(7,23) //Size: 1, 1
#define ALPASS_MEDIASTATE               uint2(5,22) //Size: 1, 1

#define ALPASS_CCINTERNAL               uint2(12,22) //Size: 12, 2
#define ALPASS_CCCOLORS                 uint2(25,22) //Size: 12, 1 (Note Color #0 is always black, Colors start at 1)
#define ALPASS_CCSTRIP                  uint2(0,24)  //Size: 128, 1
#define ALPASS_CCLIGHTS                 uint2(0,25)  //Size: 128, 2
#define ALPASS_AUTOCORRELATOR           uint2(0,27)  //Size: 128, 1
#define ALPASS_FILTEREDAUDIOLINK        uint2(0,28)  //Size: 16, 4
#define ALPASS_CHRONOTENSITY            uint2(16,28) //Size: 8, 4
#define ALPASS_FILTEREDVU               uint2(24,28) //Size: 4, 4
#define ALPASS_FILTEREDVU_INTENSITY     uint2(24,28) //Size: 4, 1
#define ALPASS_FILTEREDVU_MARKER        uint2(24,29) //Size: 4, 1
#define ALPASS_GLOBAL_STRINGS           uint2(40,28) //Size: 8, 4

// Some basic constants to use (Note, these should be compatible with future version of AudioLink, but may change.)
#define AUDIOLINK_SAMPHIST              3069        // Internal use for algos, do not change.
#define AUDIOLINK_SAMPLEDATA24          2046
#define AUDIOLINK_EXPBINS               24
#define AUDIOLINK_EXPOCT                10
#define AUDIOLINK_ETOTALBINS            (AUDIOLINK_EXPBINS * AUDIOLINK_EXPOCT)
#define AUDIOLINK_WIDTH                 128
#define AUDIOLINK_SPS                   48000       // Samples per second
#define AUDIOLINK_ROOTNOTE              0
#define AUDIOLINK_4BAND_FREQFLOOR       0.123
#define AUDIOLINK_4BAND_FREQCEILING     1
#define AUDIOLINK_BOTTOM_FREQUENCY      13.75
#define AUDIOLINK_BASE_AMPLITUDE        2.5
#define AUDIOLINK_DELAY_COEFFICIENT_MIN 0.3
#define AUDIOLINK_DELAY_COEFFICIENT_MAX 0.9
#define AUDIOLINK_DFT_Q                 4.0
#define AUDIOLINK_TREBLE_CORRECTION     5.0
#define AUDIOLINK_4BAND_TARGET_RATE     90.0

// Text constants
#define AUDIOLINK_STRING_MAX_CHARS      32
#define AUDIOLINK_STRING_LOCALPLAYER    0
#define AUDIOLINK_STRING_MASTER         1
#define AUDIOLINK_STRING_CUSTOM1        2
#define AUDIOLINK_STRING_CUSTOM2        3

// ColorChord constants
#define COLORCHORD_EMAXBIN              192
#define COLORCHORD_NOTE_CLOSEST         3.0
#define COLORCHORD_NEW_NOTE_GAIN        8.0
#define COLORCHORD_MAX_NOTES            10

#ifndef glsl_mod
	#define glsl_mod(x,y) (((x)-(y)*floor((x)/(y))))
#endif

#ifndef UNITY_UNROLL
	#define UNITY_UNROLL [unroll]
#endif

// ------------------------------------------------------------------------------------------------ globals
// s&box API: verify — module-scope [Attribute] globals for a Texture2D<float4> and a float4 set through
// CameraComponent.RenderAttributes (VrcShaderGlobals). Unset attributes read as 0 / a default texture, so
// AudioLinkIsAvailable() returns false when no AudioLink runs.
#ifdef V2S_AL_LEGACY_SYNTAX
	Texture2D<float4> _AudioTexture < Attribute( "_AudioTexture" ); SrgbRead( false ); >;
	float4 _AudioTexture_TexelSize < Attribute( "_AudioTexture_TexelSize" ); Default4( 0.0, 0.0, 0.0, 0.0 ); >;
#else
	[Attribute( "_AudioTexture" )] Texture2D<float4> _AudioTexture;
	[Attribute( "_AudioTexture_TexelSize" )] float4 _AudioTexture_TexelSize;
#endif

// Mechanism to index into texture (point loads, like the original's non-standard indexing).
#define AudioLinkData(xycoord) _AudioTexture.Load( int3( uint2( xycoord ), 0 ) )

// Convenient mechanism to read from the AudioLink texture that handles reading off the end of one line and onto the next above it.
float4 AudioLinkDataMultiline( uint2 xycoord ) { return AudioLinkData( uint2( xycoord.x % AUDIOLINK_WIDTH, xycoord.y + xycoord.x / AUDIOLINK_WIDTH ) ); }

// Mechanism to sample between two adjacent pixels and lerp between them, like "linear" supersampling
float4 AudioLinkLerp( float2 xy ) { return lerp( AudioLinkData( xy ), AudioLinkData( xy + int2( 1, 0 ) ), frac( xy.x ) ); }

// Same as AudioLinkLerp but properly handles multiline reading.
float4 AudioLinkLerpMultiline( float2 xy ) { return lerp( AudioLinkDataMultiline( xy ), AudioLinkDataMultiline( xy + float2( 1, 0 ) ), frac( xy.x ) ); }

// Tests to see if Audio Link texture is available
bool AudioLinkIsAvailable()
{
	uint width, height;
	_AudioTexture.GetDimensions( width, height );
	return width > 16 && _AudioTexture_TexelSize.z > 16;
}

// DEPRECATED! Use AudioLinkGetVersionMajor and AudioLinkGetVersionMinor() instead.
float AudioLinkGetVersion()
{
	if ( !AudioLinkIsAvailable() ) return 0;
	return AudioLinkData( ALPASS_GENERALVU ).x;
}

float AudioLinkGetVersionMajor() { return AudioLinkIsAvailable() ? AudioLinkData( ALPASS_GENERALVU ).y : 0; }

float AudioLinkGetVersionMinor()
{
	if ( AudioLinkGetVersionMajor() > 0 ) return AudioLinkData( ALPASS_GENERALVU ).w;
	return AudioLinkGetVersion();
}

// Extra utility functions for time.
uint AudioLinkDecodeDataAsUInt( uint2 indexloc )
{
	uint4 rpx = AudioLinkData( indexloc );
	return rpx.x + rpx.y * 1024 + rpx.z * 1048576 + rpx.w * 1073741824;
}

// Note: This will truncate time to every 134,217.728 seconds (~1.5 days of an instance being up) to prevent floating point aliasing.
float AudioLinkDecodeDataAsSeconds( uint2 indexloc )
{
	uint time = AudioLinkDecodeDataAsUInt( indexloc ) & 0x7ffffff;
	return float( time / 1000 ) + float( time % 1000 ) / 1000.;
}

#define ALDecodeDataAsSeconds( x ) AudioLinkDecodeDataAsSeconds( x )
#define ALDecodeDataAsUInt( x ) AudioLinkDecodeDataAsUInt( x )

float AudioLinkRemap( float t, float a, float b, float u, float v ) { return ( ( t - a ) / ( b - a ) ) * ( v - u ) + u; }

float3 AudioLinkHSVtoRGB( float3 HSV )
{
	float3 RGB = 0;
	float C = HSV.z * HSV.y;
	float H = HSV.x * 6;
	float X = C * ( 1 - abs( fmod( H, 2 ) - 1 ) );
	if ( HSV.y != 0 )
	{
		float I = floor( H );
		if ( I == 0 ) { RGB = float3( C, X, 0 ); }
		else if ( I == 1 ) { RGB = float3( X, C, 0 ); }
		else if ( I == 2 ) { RGB = float3( 0, C, X ); }
		else if ( I == 3 ) { RGB = float3( 0, X, C ); }
		else if ( I == 4 ) { RGB = float3( X, 0, C ); }
		else { RGB = float3( C, 0, X ); }
	}
	float M = HSV.z - C;
	return RGB + M;
}

float3 AudioLinkCCtoRGB( float bin, float intensity, int rootNote )
{
	float note = bin / AUDIOLINK_EXPBINS;
	float hue = 0.0;
	note *= 12.0;
	note = glsl_mod( 4. - note + rootNote, 12.0 );
	if ( note < 4.0 ) hue = ( note ) / 24.0;                 // YELLOW -> RED
	else if ( note < 8.0 ) hue = ( note - 2.0 ) / 12.0;      // RED -> BLUE
	else hue = ( note - 4.0 ) / 8.0;                         // BLUE -> YELLOW
	float val = intensity - 0.1;
	return AudioLinkHSVtoRGB( float3( fmod( hue, 1.0 ), 1.0, clamp( val, 0.0, 1.0 ) ) );
}

float AudioLinkGetSphericalMappedAutoCorrelatorValue( float3 pos )
{
	float phi = atan2( pos.x + 0.001, pos.z ) / 3.14159;
	float placeInAutoCorrelator = abs( phi );
	float autoCorrValue = AudioLinkLerp( ALPASS_AUTOCORRELATOR + float2( placeInAutoCorrelator * AUDIOLINK_WIDTH, 0. ) ).x;
	return autoCorrValue * ( .5 - abs( pos.y ) ) * 0.4 + .6;
}

// Sample the amplitude of a given frequency in the DFT, supports frequencies in [13.75; 14080].
float4 AudioLinkGetAmplitudeAtFrequency( float hertz )
{
	float note = AUDIOLINK_EXPBINS * log2( hertz / AUDIOLINK_BOTTOM_FREQUENCY );
	return AudioLinkLerpMultiline( ALPASS_DFT + float2( note, 0 ) );
}

// Sample the amplitude of a given quartertone in an octave. Octave is in [0; 9] while quarter is [0; 23].
float4 AudioLinkGetAmplitudeAtQuarterNote( float octave, float quarter )
{
	return AudioLinkLerpMultiline( ALPASS_DFT + float2( octave * AUDIOLINK_EXPBINS + quarter, 0 ) );
}

// Sample the amplitude of a given semitone in an octave. Octave is in [0; 9] while note is [0; 11].
float4 AudioLinkGetAmplitudeAtNote( float octave, float note )
{
	return AudioLinkGetAmplitudeAtQuarterNote( octave, note * 2.0 );
}

// Sample the amplitude of a given quartertone across all octaves. Quarter is [0; 23].
float4 AudioLinkGetAmplitudesAtQuarterNote( float quarter )
{
	float4 amplitude = 0;
	UNITY_UNROLL
	for ( int i = 0; i < AUDIOLINK_EXPOCT; i++ )
		amplitude += AudioLinkGetAmplitudeAtQuarterNote( i, quarter );
	return amplitude;
}

// Sample the amplitude of a given semitone across all octaves. Note is [0; 11].
float4 AudioLinkGetAmplitudesAtNote( float note )
{
	return AudioLinkGetAmplitudesAtQuarterNote( note * 2.0 );
}

// Drop-in replacement time value for _Time.y with the given chronotensity index [0; 7] and band [0; 3].
float AudioLinkGetChronoTime( uint index, uint band )
{
	return ( AudioLinkDecodeDataAsUInt( ALPASS_CHRONOTENSITY + uint2( index, band ) ) ) / 100000.0;
}

// Chronotensity value in [0; 1], modulated by speed.
float AudioLinkGetChronoTimeNormalized( uint index, uint band, float speed )
{
	return frac( AudioLinkGetChronoTime( index, band ) * speed );
}

// Chronotensity value in [0; interval], modulated by speed.
float AudioLinkGetChronoTimeInterval( uint index, uint band, float speed, float interval )
{
	return AudioLinkGetChronoTimeNormalized( index, band, speed ) * interval;
}

// Time of day: float3(hour, minute, second).
float3 AudioLinkGetTimeOfDay()
{
	float value = AudioLinkDecodeDataAsSeconds( ALPASS_GENERALVU_UNIX_SECONDS );
	float hour = floor( value / 3600.0 );
	float minute = floor( value / 60.0 ) % 60.0;
	float second = value % 60.0;
	return float3( hour, minute, second );
}

// Character (UTF-32 code point) of a global string: 0 local player, 1 master, 2/3 custom strings; char index [0; 31].
uint AudioLinkGetGlobalStringChar( uint stringIndex, uint charIndex )
{
	uint4 fourChars = asuint( AudioLinkData( ALPASS_GLOBAL_STRINGS + uint2( charIndex / 4, stringIndex ) ) );
	return fourChars[charIndex % 4];
}

uint AudioLinkGetLocalPlayerNameChar( uint charIndex ) { return AudioLinkGetGlobalStringChar( AUDIOLINK_STRING_LOCALPLAYER, charIndex ); }
uint AudioLinkGetMasterNameChar( uint charIndex ) { return AudioLinkGetGlobalStringChar( AUDIOLINK_STRING_MASTER, charIndex ); }
uint AudioLinkGetCustomString1Char( uint charIndex ) { return AudioLinkGetGlobalStringChar( AUDIOLINK_STRING_CUSTOM1, charIndex ); }
uint AudioLinkGetCustomString2Char( uint charIndex ) { return AudioLinkGetGlobalStringChar( AUDIOLINK_STRING_CUSTOM2, charIndex ); }

// Position of the AudioLink AudioSource (UNITY world space, metres).
float4 AudioLinkGetAudioSourcePosition()
{
	return float4( AudioLinkData( ALPASS_GENERALVU_SOURCE_POS ).xyz, 1 );
}

// ------------------------------------------------------------------------------------------------ VRC2Sbox helpers
// Band value (0..1) with history delay 0..127, or 0 when AudioLink is not available.
float V2S_AudioLinkBand( uint band, uint delay )
{
	return AudioLinkIsAvailable() ? AudioLinkData( ALPASS_AUDIOLINK + uint2( delay, band ) ).x : 0;
}

// Filtered band value (filter 0..15, higher = smoother).
float V2S_AudioLinkFilteredBand( uint band, uint filter )
{
	return AudioLinkIsAvailable() ? AudioLinkData( ALPASS_FILTEREDAUDIOLINK + uint2( filter, band ) ).x : 0;
}

#endif
