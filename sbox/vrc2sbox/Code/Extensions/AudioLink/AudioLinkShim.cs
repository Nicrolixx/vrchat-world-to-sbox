using System;
using System.Collections.Generic;

// =====================================================================================
// Script-facing shim of llealloo's AudioLink (namespace "AudioLink", like the original), so transpiled UdonSharp
// scripts that use AudioLink compile and run against the native s&box implementation (SPEC §9.6).
//
// Every shim implements IUdonEventReceiver, so Udon VM programs (which talk to other behaviours through
// SendCustomEvent / SetProgramVariable / GetProgramVariable) can drive them too. Public fields of the original are
// exposed as properties with the same names.
// =====================================================================================

namespace AudioLink
{
	// Inside the namespace so that Color/Vector* resolve to UnityEngine before the s&box global types (SPEC §7).
	using UnityEngine;
	using VRC2Sbox;
	using ALC = VRC2Sbox.Extensions.AudioLink.AudioLinkComponent;
	using ALCtrl = VRC2Sbox.Extensions.AudioLink.AudioLinkControllerComponent;

	public enum AudioLinkBand { BASS = 0, LOWMID = 1, HIGHMID = 2, TREBLE = 3 }
	public enum AudioReactiveLightColorMode { STATIC, THEME0, THEME1, THEME2, THEME3 }
	public enum MediaPlaying { None = 0, Playing = 1, Paused = 2, Stopped = 3, Loading = 4, Streaming = 5, Error = 6 }
	public enum MediaLoop { None = 0, Loop = 1, LoopOne = 2, Random = 3, RandomLoop = 4 }
	public enum ControllerSyncMode { All = 0, ExcludePower = 1, ExcludePowerAndGain = 2, None = 3 }

	/// <summary>Common Udon-facing plumbing: custom events and program variables mapped to C# members.</summary>
	public abstract class AudioLinkBehaviourShim : Behaviour, VRC.Udon.Common.Interfaces.IUdonEventReceiver
	{
		readonly Dictionary<string, object> m_Params = new();

		/// <summary>Runs a parameterless public method by name. Return false if unknown.</summary>
		protected abstract bool Invoke( string method );
		/// <summary>Reads a public field by name.</summary>
		protected abstract bool TryGetVar( string name, out object value );
		/// <summary>Writes a public field by name.</summary>
		protected abstract bool TrySetVar( string name, object value );

		object m_LastReturn;

		/// <summary>Value of the last SetProgramVariable for parameter <paramref name="param"/> (plain or UdonSharp-mangled name, e.g. "__0_state__param").</summary>
		protected T Param<T>( string param, T def )
		{
			foreach ( var kv in m_Params )
			{
				var k = kv.Key;
				if ( k == param || k.EndsWith( "_" + param + "__param", StringComparison.Ordinal ) || k.EndsWith( "_" + param, StringComparison.Ordinal ) )
					return VrcConvert.To<T>( kv.Value );
			}
			return def;
		}

		protected bool HasParam( string param )
		{
			foreach ( var k in m_Params.Keys )
				if ( k == param || k.EndsWith( "_" + param + "__param", StringComparison.Ordinal ) || k.EndsWith( "_" + param, StringComparison.Ordinal ) ) return true;
			return false;
		}

		/// <summary>Stores the return value of a method run through SendCustomEvent (read back with GetProgramVariable("...__ret")).</summary>
		protected bool Return( object value ) { m_LastReturn = value; return true; }

		static string Unmangle( string name )
		{
			// UdonSharp exports methods with parameters as "__<n>_Name": keep "Name".
			if ( name != null && name.StartsWith( "__", StringComparison.Ordinal ) )
			{
				int i = 2;
				while ( i < name.Length && char.IsDigit( name[i] ) ) i++;
				if ( i > 2 && i < name.Length && name[i] == '_' ) return name.Substring( i + 1 );
			}
			return name;
		}

		public void SendCustomEvent( string eventName )
		{
			if ( string.IsNullOrEmpty( eventName ) || eventName[0] == '_' && !eventName.StartsWith( "__", StringComparison.Ordinal ) ) return; // built-in events
			if ( !Invoke( Unmangle( eventName ) ) )
				SboxApi.WarnOnce( "al-ev-" + eventName, $"[VRC2Sbox] {GetType().Name}: custom event '{eventName}' is not supported." );
		}

		public void SendCustomNetworkEvent( VRC.Udon.Common.Interfaces.NetworkEventTarget target, string eventName ) => SendCustomEvent( eventName );

		public void SendCustomEventDelayedSeconds( string eventName, float delaySeconds, VRC.Udon.Common.Enums.EventTiming eventTiming = VRC.Udon.Common.Enums.EventTiming.Update )
			=> VrcFrameSystem.Schedule( delaySeconds, () => { if ( __IsAlive ) SendCustomEvent( eventName ); } );

		public void SendCustomEventDelayedFrames( string eventName, int delayFrames, VRC.Udon.Common.Enums.EventTiming eventTiming = VRC.Udon.Common.Enums.EventTiming.Update )
			=> VrcFrameSystem.Schedule( Math.Max( 0, delayFrames ) / 60f, () => { if ( __IsAlive ) SendCustomEvent( eventName ); } );

		public void SetProgramVariable( string symbolName, object value )
		{
			if ( symbolName == null ) return;
			if ( !TrySetVar( symbolName, value ) ) m_Params[symbolName] = value;
		}

		public object GetProgramVariable( string symbolName )
		{
			if ( symbolName == null ) return null;
			if ( TryGetVar( symbolName, out var v ) ) return v;
			if ( symbolName.EndsWith( "__ret", StringComparison.Ordinal ) ) return m_LastReturn;
			return m_Params.TryGetValue( symbolName, out var p ) ? p : null;
		}

		public T GetProgramVariable<T>( string symbolName ) => VrcConvert.To<T>( GetProgramVariable( symbolName ) );

		public void RequestSerialization() { }
		public bool DisableInteractive { get; set; } = true;
		public string InteractionText { get; set; } = "";

		protected static T To<T>( object v ) => VrcConvert.To<T>( v );
		protected static UnityEngine.Color ToUnity( global::Color c ) => new UnityEngine.Color( c.r, c.g, c.b, c.a );
		protected static global::Color ToSbox( UnityEngine.Color c ) => new global::Color( c.r, c.g, c.b, c.a );
	}

	/// <summary>Shim of <c>AudioLink.AudioLink</c> (wrapper of <see cref="ALC"/>).</summary>
	public partial class AudioLink : AudioLinkBehaviourShim
	{
		readonly ALC m_C;

		public AudioLink( ALC native ) { m_C = native; }
		public ALC Native => m_C;
		public override Sandbox.Component NativeComponent => m_C;
		static readonly string[] s_names = { "AudioLink.AudioLink", "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		bool Ok => SboxApi.Alive( m_C );

		// ---------------------------------------------------------------- fields of AudioLink.cs
		public AudioSource audioSource
		{
			get => Ok && m_C.Source != null ? Component.WrapNative( m_C.Source ) as AudioSource : null;
			set { if ( Ok ) m_C.Source = value?.Native; }
		}
		public AudioSource optionalRightAudioSource
		{
			get => Ok && m_C.RightSource != null ? Component.WrapNative( m_C.RightSource ) as AudioSource : null;
			set { if ( Ok ) m_C.RightSource = value?.Native; }
		}
		public float gain { get => Ok ? m_C.Gain : 1f; set { if ( Ok ) m_C.Gain = value; } }
		public float bass { get => Ok ? m_C.Bass : 1f; set { if ( Ok ) m_C.Bass = value; } }
		public float treble { get => Ok ? m_C.Treble : 1f; set { if ( Ok ) m_C.Treble = value; } }
		public float x0 { get => Ok ? m_C.X0 : 0f; set { if ( Ok ) m_C.X0 = value; } }
		public float x1 { get => Ok ? m_C.X1 : 0.25f; set { if ( Ok ) m_C.X1 = value; } }
		public float x2 { get => Ok ? m_C.X2 : 0.5f; set { if ( Ok ) m_C.X2 = value; } }
		public float x3 { get => Ok ? m_C.X3 : 0.75f; set { if ( Ok ) m_C.X3 = value; } }
		public float threshold0 { get => Ok ? m_C.Threshold0 : 0.45f; set { if ( Ok ) m_C.Threshold0 = value; } }
		public float threshold1 { get => Ok ? m_C.Threshold1 : 0.45f; set { if ( Ok ) m_C.Threshold1 = value; } }
		public float threshold2 { get => Ok ? m_C.Threshold2 : 0.45f; set { if ( Ok ) m_C.Threshold2 = value; } }
		public float threshold3 { get => Ok ? m_C.Threshold3 : 0.45f; set { if ( Ok ) m_C.Threshold3 = value; } }
		public float fadeLength { get => Ok ? m_C.FadeLength : 0.25f; set { if ( Ok ) m_C.FadeLength = value; } }
		public float fadeExpFalloff { get => Ok ? m_C.FadeExpFalloff : 0.75f; set { if ( Ok ) m_C.FadeExpFalloff = value; } }
		public bool autogain { get => Ok && m_C.Autogain; set { if ( Ok ) m_C.Autogain = value; } }
		public float autogainDerate { get => Ok ? m_C.AutogainDerate : 0.1f; set { if ( Ok ) m_C.AutogainDerate = value; } }
		public int themeColorMode { get => Ok ? m_C.ThemeColorMode : 0; set { if ( Ok ) m_C.ThemeColorMode = value; } }
		public Color customThemeColor0 { get => Ok ? ToUnity( m_C.CustomThemeColor0 ) : Color.yellow; set { if ( Ok ) m_C.CustomThemeColor0 = ToSbox( value ); } }
		public Color customThemeColor1 { get => Ok ? ToUnity( m_C.CustomThemeColor1 ) : Color.blue; set { if ( Ok ) m_C.CustomThemeColor1 = ToSbox( value ); } }
		public Color customThemeColor2 { get => Ok ? ToUnity( m_C.CustomThemeColor2 ) : Color.red; set { if ( Ok ) m_C.CustomThemeColor2 = ToSbox( value ); } }
		public Color customThemeColor3 { get => Ok ? ToUnity( m_C.CustomThemeColor3 ) : Color.green; set { if ( Ok ) m_C.CustomThemeColor3 = ToSbox( value ); } }
		public string customString1 { get => Ok ? m_C.CustomString1 : ""; set { if ( Ok ) m_C.CustomString1 = value ?? ""; } }
		public string customString2 { get => Ok ? m_C.CustomString2 : ""; set { if ( Ok ) m_C.CustomString2 = value ?? ""; } }
		public bool autoSetMediaState { get => Ok && m_C.AutoSetMediaState; set { if ( Ok ) m_C.AutoSetMediaState = value; } }
		public bool audioDataToggle { get => Ok && m_C.Readback; set { if ( Ok ) m_C.Readback = value; } }
		/// <summary>Readback of the AudioLink texture (filled every frame while readback is enabled), index y * 128 + x.</summary>
		public Color[] audioData => Ok ? m_C.AudioData : s_empty;
		static readonly Color[] s_empty = new Color[AudioLinkWidth * AudioLinkHeight];
		/// <summary>Not available (the texture lives in s&amp;box): always null.</summary>
		public Material audioMaterial { get => null; set { } }
		public Texture2D audioData2D { get => null; set { } }
		public bool AudioLinkEnabled { get => Ok && m_C.AudioLinkEnabled; set => SetAudioLinkState( value ); }

		// ---------------------------------------------------------------- methods of AudioLink.cs
		/// <summary>Settings are applied every frame: nothing to do.</summary>
		public void UpdateSettings() { }
		public void UpdateThemeColors() { }
		public void UpdateCustomStrings() { }
		public void SendAudioOutputData() { }
		public void ToggleAudioLink() => SetAudioLinkState( !AudioLinkEnabled );
		public void SetAudioLinkState( bool state ) { if ( Ok ) m_C.SetAudioLinkState( state ); }
		public void EnableAudioLink() => SetAudioLinkState( true );
		public void DisableAudioLink() => SetAudioLinkState( false );
		public void EnableReadback() => audioDataToggle = true;
		public void DisableReadback() => audioDataToggle = false;

		// AudioLink.PlayerAPI.cs (call with autoSetMediaState = false to keep your values)
		public void SetMediaVolume( float volume ) { if ( Ok ) m_C.MediaVolume = volume; }
		public void SetMediaTime( float time ) { if ( Ok ) m_C.MediaTime = time; }
		public void SetMediaPlaying( MediaPlaying playingstate ) { if ( Ok ) m_C.MediaPlaying = (int)playingstate; }
		public void SetMediaLoop( MediaLoop loopstate ) { if ( Ok ) m_C.MediaLoop = (int)loopstate; }

		// ---------------------------------------------------------------- AudioLink.DataAPI.cs
		public bool AudioDataIsAvailable() => audioDataToggle && audioData != null && audioData.Length > 0;

		/// <summary>Live texel of the AudioLink texture (does not need readback).</summary>
		public Vector4 GetDataAtPixel( int x, int y )
		{
			if ( !Ok || (uint)x >= AudioLinkWidth || (uint)y >= AudioLinkHeight ) return Vector4.zero;
			return m_C.GetPixel( x, y );
		}
		public Vector4 GetDataAtPixel( Vector2 position ) => GetDataAtPixel( (int)position.x, (int)position.y );

		public Vector4 GetBandAsSmooth( AudioLinkBand band, int delay, bool smooth )
		{
			int bandID = (int)band;
			if ( smooth )
			{
				bandID += Mathf.FloorToInt( GetALPassFilteredAudioLink().y );
				delay = Mathf.FloorToInt( GetALPassFilteredAudioLinkSize().x ) - (delay + 1);
			}
			return GetDataAtPixel( new Vector2( delay, bandID ) );
		}

		public Vector4 LerpAudioDataAtPixel( float x, float y ) => Vector4.Lerp( GetDataAtPixel( (int)x, (int)y ), GetDataAtPixel( (int)x + 1, (int)y ), x % 1.0f );
		public Vector4 LerpAudioDataAtPixel( Vector2 position ) => LerpAudioDataAtPixel( position.x, position.y );
		public Vector4 GetDataAtPixelMultiline( int x, int y ) => GetDataAtPixel( x % AudioLinkWidth, y + x / AudioLinkWidth );
		public Vector4 GetDataAtPixelMultiline( Vector2 position ) => GetDataAtPixelMultiline( (int)position.x, (int)position.y );
		public Vector4 LerpAudioDataAtPixelMultiline( float x, float y ) => Vector4.Lerp( GetDataAtPixelMultiline( (int)x, (int)y ), GetDataAtPixelMultiline( (int)x + 1, (int)y ), x % 1.0f );
		public Vector4 LerpAudioDataAtPixelMultiline( Vector2 position ) => LerpAudioDataAtPixelMultiline( position.x, position.y );

		public uint DecodeDataAsUInt( Vector2 position )
		{
			Vector4 rpx = GetDataAtPixel( position );
			return (uint)rpx.x + (uint)rpx.y * 1024 + (uint)rpx.z * 1048576 + (uint)rpx.w * 1073741824;
		}

		public float DecodeDataAsSeconds( Vector2 position )
		{
			int time = (int)DecodeDataAsUInt( position ) & 0x7ffffff;
			return (float)(time / 1000) + (float)(time % 1000) / 1000.0f;
		}

		public Vector4 GetAmplitudeAtFrequency( float hertz )
		{
			float note = AudioLinkExpBins * Mathf.Log( hertz / AudioLinkBottomFrequency, 2 );
			return LerpAudioDataAtPixelMultiline( GetALPassDft() + new Vector2( note, 0 ) );
		}
		public Vector4 GetAmplitudeAtQuarterNote( float octave, float quarter ) => LerpAudioDataAtPixelMultiline( GetALPassDft() + new Vector2( octave * AudioLinkExpBins + quarter, 0 ) );
		public Vector4 GetAmplitudeAtNote( float octave, float note ) => GetAmplitudeAtQuarterNote( octave, note * 2.0f );
		public Vector4 GetAmplitudesAtQuarterNote( float quarter )
		{
			Vector4 amplitude = Vector4.zero;
			for ( int i = 0; i < AudioLinkExpOct; i++ ) amplitude += GetAmplitudeAtQuarterNote( i, quarter );
			return amplitude;
		}
		public Vector4 GetAmplitudesAtNote( float note ) => GetAmplitudesAtQuarterNote( note * 2.0f );

		public float GetChronoTime( uint index, uint band ) => DecodeDataAsUInt( GetALPassChronotensity() + new Vector2( (int)index, (int)band ) ) / 100000.0f;
		public float GetChronoTimeNormalized( uint index, uint band, float speed ) => (GetChronoTime( index, band ) * speed) % 1.0f;
		public float GetChronoTimeInterval( uint index, uint band, float speed, float interval ) => GetChronoTimeNormalized( index, band, speed ) * interval;

		public string GetCustomString1() => customString1;
		public string GetCustomString2() => customString2;

		public static float ToGrayscale( Vector3 vector ) => Vector3.Dot( vector, new Vector3( 0.299f, 0.587f, 0.114f ) );

		// ---------------------------------------------------------------- Udon access
		protected override bool Invoke( string method )
		{
			switch ( method )
			{
				case "UpdateSettings": case "UpdateThemeColors": case "UpdateCustomStrings": case "SendAudioOutputData": return true;
				case "ToggleAudioLink": ToggleAudioLink(); return true;
				case "EnableAudioLink": EnableAudioLink(); return true;
				case "DisableAudioLink": DisableAudioLink(); return true;
				case "EnableReadback": EnableReadback(); return true;
				case "DisableReadback": DisableReadback(); return true;
				case "SetAudioLinkState": SetAudioLinkState( Param( "state", true ) ); return true;
				case "SetMediaVolume": SetMediaVolume( Param( "volume", 0f ) ); return true;
				case "SetMediaTime": SetMediaTime( Param( "time", 0f ) ); return true;
				case "SetMediaPlaying": SetMediaPlaying( (MediaPlaying)Param( "playingstate", 0 ) ); return true;
				case "SetMediaLoop": SetMediaLoop( (MediaLoop)Param( "loopstate", 0 ) ); return true;
				// Methods with a return value (UdonSharp: parameters and result go through program variables).
				case "AudioDataIsAvailable": return Return( AudioDataIsAvailable() );
				case "GetDataAtPixel":
					return Return( HasParam( "position" ) ? GetDataAtPixel( Param( "position", Vector2.zero ) ) : GetDataAtPixel( Param( "x", 0 ), Param( "y", 0 ) ) );
				case "GetBandAsSmooth": return Return( GetBandAsSmooth( (AudioLinkBand)Param( "band", 0 ), Param( "delay", 0 ), Param( "smooth", false ) ) );
				case "LerpAudioDataAtPixel":
					return Return( HasParam( "position" ) ? LerpAudioDataAtPixel( Param( "position", Vector2.zero ) ) : LerpAudioDataAtPixel( Param( "x", 0f ), Param( "y", 0f ) ) );
				case "DecodeDataAsUInt": return Return( DecodeDataAsUInt( Param( "position", Vector2.zero ) ) );
				case "DecodeDataAsSeconds": return Return( DecodeDataAsSeconds( Param( "position", Vector2.zero ) ) );
				case "GetAmplitudeAtFrequency": return Return( GetAmplitudeAtFrequency( Param( "hertz", 440f ) ) );
				case "GetAmplitudeAtNote": return Return( GetAmplitudeAtNote( Param( "octave", 0f ), Param( "note", 0f ) ) );
				case "GetChronoTime": return Return( GetChronoTime( Param( "index", 0u ), Param( "band", 0u ) ) );
				case "GetChronoTimeNormalized": return Return( GetChronoTimeNormalized( Param( "index", 0u ), Param( "band", 0u ), Param( "speed", 1f ) ) );
				case "GetCustomString1": return Return( GetCustomString1() );
				case "GetCustomString2": return Return( GetCustomString2() );
			}
			return false;
		}

		protected override bool TryGetVar( string name, out object value )
		{
			switch ( name )
			{
				case "audioSource": value = audioSource; return true;
				case "optionalRightAudioSource": value = optionalRightAudioSource; return true;
				case "gain": value = gain; return true;
				case "bass": value = bass; return true;
				case "treble": value = treble; return true;
				case "x0": value = x0; return true;
				case "x1": value = x1; return true;
				case "x2": value = x2; return true;
				case "x3": value = x3; return true;
				case "threshold0": value = threshold0; return true;
				case "threshold1": value = threshold1; return true;
				case "threshold2": value = threshold2; return true;
				case "threshold3": value = threshold3; return true;
				case "fadeLength": value = fadeLength; return true;
				case "fadeExpFalloff": value = fadeExpFalloff; return true;
				case "autogain": value = autogain; return true;
				case "autogainDerate": value = autogainDerate; return true;
				case "themeColorMode": value = themeColorMode; return true;
				case "customThemeColor0": value = customThemeColor0; return true;
				case "customThemeColor1": value = customThemeColor1; return true;
				case "customThemeColor2": value = customThemeColor2; return true;
				case "customThemeColor3": value = customThemeColor3; return true;
				case "customString1": value = customString1; return true;
				case "customString2": value = customString2; return true;
				case "autoSetMediaState": value = autoSetMediaState; return true;
				case "audioDataToggle": value = audioDataToggle; return true;
				case "audioData": value = audioData; return true;
				case "_audioLinkEnabled": case "AudioLinkEnabled": value = AudioLinkEnabled; return true;
			}
			value = null;
			return false;
		}

		protected override bool TrySetVar( string name, object v )
		{
			switch ( name )
			{
				case "audioSource": audioSource = v as AudioSource; return true;
				case "optionalRightAudioSource": optionalRightAudioSource = v as AudioSource; return true;
				case "gain": gain = To<float>( v ); return true;
				case "bass": bass = To<float>( v ); return true;
				case "treble": treble = To<float>( v ); return true;
				case "x0": x0 = To<float>( v ); return true;
				case "x1": x1 = To<float>( v ); return true;
				case "x2": x2 = To<float>( v ); return true;
				case "x3": x3 = To<float>( v ); return true;
				case "threshold0": threshold0 = To<float>( v ); return true;
				case "threshold1": threshold1 = To<float>( v ); return true;
				case "threshold2": threshold2 = To<float>( v ); return true;
				case "threshold3": threshold3 = To<float>( v ); return true;
				case "fadeLength": fadeLength = To<float>( v ); return true;
				case "fadeExpFalloff": fadeExpFalloff = To<float>( v ); return true;
				case "autogain": autogain = To<bool>( v ); return true;
				case "autogainDerate": autogainDerate = To<float>( v ); return true;
				case "themeColorMode": themeColorMode = To<int>( v ); return true;
				case "customThemeColor0": customThemeColor0 = To<Color>( v ); return true;
				case "customThemeColor1": customThemeColor1 = To<Color>( v ); return true;
				case "customThemeColor2": customThemeColor2 = To<Color>( v ); return true;
				case "customThemeColor3": customThemeColor3 = To<Color>( v ); return true;
				case "customString1": customString1 = v as string; return true;
				case "customString2": customString2 = v as string; return true;
				case "autoSetMediaState": autoSetMediaState = To<bool>( v ); return true;
				case "audioDataToggle": audioDataToggle = To<bool>( v ); return true;
			}
			return false;
		}

		// ---------------------------------------------------------------- AudioLink.DataAPI.cs: passes, sizes, constants
		public static Vector2 GetALPassDft() => new Vector2( 0, 4 );
		public static Vector2 GetALPassWaveform() => new Vector2( 0, 6 );
		public static Vector2 GetALPassAudioLink() => new Vector2( 0, 0 );
		public static Vector2 GetALPassAudioBass() => new Vector2( 0, 0 );
		public static Vector2 GetALPassAudioLowMids() => new Vector2( 0, 1 );
		public static Vector2 GetALPassAudioHighMids() => new Vector2( 0, 2 );
		public static Vector2 GetALPassAudioTreble() => new Vector2( 0, 3 );
		public static Vector2 GetALPassAudioLinkHistory() => new Vector2( 1, 0 );
		public static Vector2 GetALPassGeneralVU() => new Vector2( 0, 22 );
		public static Vector2 GetALPassGeneralVUInstanceTime() => new Vector2( 2, 22 );
		public static Vector2 GetALPassGeneralVULocalTime() => new Vector2( 3, 22 );
		public static Vector2 GetALPassGeneralVUNetworkTime() => new Vector2( 4, 22 );
		public static Vector2 GetALPassGeneralVUPlayerInfo() => new Vector2( 6, 22 );
		public static Vector2 GetALPassThemeColor0() => new Vector2( 0, 23 );
		public static Vector2 GetALPassThemeColor1() => new Vector2( 1, 23 );
		public static Vector2 GetALPassThemeColor2() => new Vector2( 2, 23 );
		public static Vector2 GetALPassThemeColor3() => new Vector2( 3, 23 );
		public static Vector2 GetALPassGeneralVUUnixDays() => new Vector2( 5, 23 );
		public static Vector2 GetALPassGeneralVUUnixSeconds() => new Vector2( 6, 23 );
		public static Vector2 GetALPassGeneralVUSourcePos() => new Vector2( 7, 23 );
		public static Vector2 GetALPassMediaState() => new Vector2( 5, 22 );
		public static Vector2 GetALPassCcInternal() => new Vector2( 12, 22 );
		public static Vector2 GetALPassCcColors() => new Vector2( 25, 22 );
		public static Vector2 GetALPassCcStrip() => new Vector2( 0, 24 );
		public static Vector2 GetALPassCcLights() => new Vector2( 0, 25 );
		public static Vector2 GetALPassAutoCorrelator() => new Vector2( 0, 27 );
		public static Vector2 GetALPassFilteredAudioLink() => new Vector2( 0, 28 );
		public static Vector2 GetALPassChronotensity() => new Vector2( 16, 28 );
		public static Vector2 GetALPassFilteredVU() => new Vector2( 24, 28 );
		public static Vector2 GetALPassFilteredVUIntensity() => new Vector2( 24, 28 );
		public static Vector2 GetALPassFilteredVUMarker() => new Vector2( 24, 29 );
		public static Vector2 GetALPassGlobalStrings() => new Vector2( 40, 28 );
		public static Vector2 GetALPassDftSize() => new Vector2( 128, 2 );
		public static Vector2 GetALPassWaveformSize() => new Vector2( 128, 16 );
		public static Vector2 GetALPassAudioLinkSize() => new Vector2( 128, 4 );
		public static Vector2 GetALPassAudioBassSize() => new Vector2( 128, 1 );
		public static Vector2 GetALPassAudioLowMidsSize() => new Vector2( 128, 1 );
		public static Vector2 GetALPassAudioHighMidsSize() => new Vector2( 128, 1 );
		public static Vector2 GetALPassAudioTrebleSize() => new Vector2( 128, 1 );
		public static Vector2 GetALPassAudioLinkHistorySize() => new Vector2( 127, 4 );
		public static Vector2 GetALPassGeneralVUSize() => new Vector2( 12, 1 );
		public static Vector2 GetALPassGeneralVUInstanceTimeSize() => new Vector2( 1, 1 );
		public static Vector2 GetALPassGeneralVULocalTimeSize() => new Vector2( 1, 1 );
		public static Vector2 GetALPassGeneralVUNetworkTimeSize() => new Vector2( 1, 1 );
		public static Vector2 GetALPassGeneralVUPlayerInfoSize() => new Vector2( 1, 1 );
		public static Vector2 GetALPassThemeColor0Size() => new Vector2( 1, 1 );
		public static Vector2 GetALPassThemeColor1Size() => new Vector2( 1, 1 );
		public static Vector2 GetALPassThemeColor2Size() => new Vector2( 1, 1 );
		public static Vector2 GetALPassThemeColor3Size() => new Vector2( 1, 1 );
		public static Vector2 GetALPassGeneralVUUnixDaysSize() => new Vector2( 1, 1 );
		public static Vector2 GetALPassGeneralVUUnixSecondsSize() => new Vector2( 1, 1 );
		public static Vector2 GetALPassGeneralVUSourcePosSize() => new Vector2( 1, 1 );
		public static Vector2 GetALPassMediaStateSize() => new Vector2( 1, 1 );
		public static Vector2 GetALPassCcInternalSize() => new Vector2( 12, 2 );
		public static Vector2 GetALPassCcColorsSize() => new Vector2( 12, 1 );
		public static Vector2 GetALPassCcStripSize() => new Vector2( 128, 1 );
		public static Vector2 GetALPassCcLightsSize() => new Vector2( 128, 2 );
		public static Vector2 GetALPassAutoCorrelatorSize() => new Vector2( 128, 1 );
		public static Vector2 GetALPassFilteredAudioLinkSize() => new Vector2( 16, 4 );
		public static Vector2 GetALPassChronotensitySize() => new Vector2( 8, 4 );
		public static Vector2 GetALPassFilteredVUSize() => new Vector2( 4, 4 );
		public static Vector2 GetALPassFilteredVUIntensitySize() => new Vector2( 4, 1 );
		public static Vector2 GetALPassFilteredVUMarkerSize() => new Vector2( 4, 1 );
		public static Vector2 GetALPassGlobalStringsSize() => new Vector2( 8, 4 );

		[System.Obsolete] public static Vector2 ALPassDft => new Vector2( 0, 4 );
		[System.Obsolete] public static Vector2 ALPassWaveform => new Vector2( 0, 6 );
		[System.Obsolete] public static Vector2 ALPassAudioLink => new Vector2( 0, 0 );
		[System.Obsolete] public static Vector2 ALPassAudioBass => new Vector2( 0, 0 );
		[System.Obsolete] public static Vector2 ALPassAudioLowMids => new Vector2( 0, 1 );
		[System.Obsolete] public static Vector2 ALPassAudioHighMids => new Vector2( 0, 2 );
		[System.Obsolete] public static Vector2 ALPassAudioTreble => new Vector2( 0, 3 );
		[System.Obsolete] public static Vector2 ALPassAudioLinkHistory => new Vector2( 1, 0 );
		[System.Obsolete] public static Vector2 ALPassGeneralVU => new Vector2( 0, 22 );
		[System.Obsolete] public static Vector2 ALPassGeneralVUInstanceTime => new Vector2( 2, 22 );
		[System.Obsolete] public static Vector2 ALPassGeneralVULocalTime => new Vector2( 3, 22 );
		[System.Obsolete] public static Vector2 ALPassGeneralVUNetworkTime => new Vector2( 4, 22 );
		[System.Obsolete] public static Vector2 ALPassGeneralVUPlayerInfo => new Vector2( 6, 22 );
		[System.Obsolete] public static Vector2 ALPassThemeColor0 => new Vector2( 0, 23 );
		[System.Obsolete] public static Vector2 ALPassThemeColor1 => new Vector2( 1, 23 );
		[System.Obsolete] public static Vector2 ALPassThemeColor2 => new Vector2( 2, 23 );
		[System.Obsolete] public static Vector2 ALPassThemeColor3 => new Vector2( 3, 23 );
		[System.Obsolete] public static Vector2 ALPassGeneralVUUnixDays => new Vector2( 5, 23 );
		[System.Obsolete] public static Vector2 ALPassGeneralVUUnixSeconds => new Vector2( 6, 23 );
		[System.Obsolete] public static Vector2 ALPassGeneralVUSourcePos => new Vector2( 7, 23 );
		[System.Obsolete] public static Vector2 ALPassMediaState => new Vector2( 5, 22 );
		[System.Obsolete] public static Vector2 ALPassCcInternal => new Vector2( 12, 22 );
		[System.Obsolete] public static Vector2 ALPassCcColors => new Vector2( 25, 22 );
		[System.Obsolete] public static Vector2 ALPassCcStrip => new Vector2( 0, 24 );
		[System.Obsolete] public static Vector2 ALPassCcLights => new Vector2( 0, 25 );
		[System.Obsolete] public static Vector2 ALPassAutoCorrelator => new Vector2( 0, 27 );
		[System.Obsolete] public static Vector2 ALPassFilteredAudioLink => new Vector2( 0, 28 );
		[System.Obsolete] public static Vector2 ALPassChronotensity => new Vector2( 16, 28 );
		[System.Obsolete] public static Vector2 ALPassFilteredVU => new Vector2( 24, 28 );
		[System.Obsolete] public static Vector2 ALPassFilteredVUIntensity => new Vector2( 24, 28 );
		[System.Obsolete] public static Vector2 ALPassFilteredVUMarker => new Vector2( 24, 29 );
		[System.Obsolete] public static Vector2 ALPassGlobalStrings => new Vector2( 40, 28 );

		public const int AudioLinkExpBins = 24;
		public const int AudioLinkExpOct = 10;
		public const int AudioLinkETotalBins = (AudioLinkExpBins * AudioLinkExpOct);
		public const int AudioLinkWidth = 128;
		public const int AudioLinkHeight = 64;
		public const int AudioLinkSps = 48000;
		public const int AudioLinkRootNote = 0;
		public const float AudioLink4BandFreqFloor = 0.123f;
		public const int AudioLink4BandFreqCeiling = 1;
		public const float AudioLinkBottomFrequency = 13.75f;
		public const float AudioLinkBaseAmplitude = 2.5f;
		public const float AudioLinkDelayCoefficientMin = 0.3f;
		public const float AudioLinkDelayCoefficientMax = 0.9f;
		public const float AudioLinkDftQ = 4.0f;
		public const float AudioLinkTrebleCorrection = 5.0f;
		public const float AudioLink4BandTargetRate = 90.0f;
		public const int ColorChordEMaxBin = 192;
		public const float ColorChordNoteClosest = 3.0f;
		public const float ColorChordNewNoteGain = 8.0f;
		public const int ColorChordMaxNotes = 10;	}

	/// <summary>Shim of <c>AudioLink.AudioLinkController</c> (no UI; see AudioLinkControllerComponent).</summary>
	public class AudioLinkController : AudioLinkBehaviourShim
	{
		readonly ALCtrl m_C;
		public AudioLinkController( ALCtrl native ) { m_C = native; }
		public override Sandbox.Component NativeComponent => m_C;
		static readonly string[] s_names = { "AudioLink.AudioLinkController", "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;
		bool Ok => SboxApi.Alive( m_C );

		public AudioLink audioLink
		{
			get => Ok && m_C.AudioLink != null ? Component.WrapNative( m_C.AudioLink ) as AudioLink : null;
			set { if ( Ok ) m_C.AudioLink = value?.Native; }
		}
		public ControllerSyncMode controllerSyncMode { get => Ok ? (ControllerSyncMode)m_C.ControllerSyncMode : ControllerSyncMode.None; set { if ( Ok ) m_C.ControllerSyncMode = (int)value; } }
		public ThemeColorController themeColorController { get; set; }
		public Material audioLinkUI { get => null; set { } }

		public void SetControllerSyncMode( ControllerSyncMode syncMode ) => controllerSyncMode = syncMode;
		public void UpdateSettings() { if ( Ok ) m_C.UpdateSettings(); }
		public void ResetSettings() { if ( Ok ) m_C.ResetSettings(); }

		protected override bool Invoke( string method )
		{
			switch ( method )
			{
				case "UpdateSettings": UpdateSettings(); return true;
				case "ResetSettings": ResetSettings(); return true;
				case "SetControllerSyncMode": SetControllerSyncMode( (ControllerSyncMode)Param( "syncMode", 3 ) ); return true;
			}
			return false;
		}

		protected override bool TryGetVar( string name, out object value )
		{
			switch ( name )
			{
				case "audioLink": value = audioLink; return true;
				case "controllerSyncMode": value = (int)controllerSyncMode; return true;
			}
			value = null;
			return false;
		}

		protected override bool TrySetVar( string name, object v )
		{
			switch ( name )
			{
				case "audioLink": audioLink = v as AudioLink; return true;
				case "controllerSyncMode": controllerSyncMode = (ControllerSyncMode)To<int>( v ); return true;
			}
			return false;
		}
	}

	/// <summary>Base of the AudioReactive shims.</summary>
	public abstract class AudioReactive : AudioLinkBehaviourShim
	{
		readonly VRC2Sbox.Extensions.AudioLink.AudioReactiveBase m_R;
		protected AudioReactive( VRC2Sbox.Extensions.AudioLink.AudioReactiveBase native ) { m_R = native; }
		public override Sandbox.Component NativeComponent => m_R;
		protected bool Ok => SboxApi.Alive( m_R );

		public AudioLink audioLink
		{
			get => Ok && m_R.AudioLink != null ? Component.WrapNative( m_R.AudioLink ) as AudioLink : null;
			set { if ( Ok ) m_R.AudioLink = value?.Native; }
		}
		public AudioLinkBand band { get => Ok ? (AudioLinkBand)m_R.Band : AudioLinkBand.BASS; set { if ( Ok ) m_R.Band = (int)value; } }
		public bool smooth { get => Ok && m_R.Smooth; set { if ( Ok ) m_R.Smooth = value; } }
		public int delay { get => Ok ? m_R.Delay : 0; set { if ( Ok ) m_R.Delay = value; } }

		protected override bool Invoke( string method ) => false;

		protected override bool TryGetVar( string name, out object value )
		{
			switch ( name )
			{
				case "audioLink": value = audioLink; return true;
				case "band": value = (int)band; return true;
				case "smooth": value = smooth; return true;
				case "delay": value = delay; return true;
			}
			value = null;
			return false;
		}

		protected override bool TrySetVar( string name, object v )
		{
			switch ( name )
			{
				case "audioLink": audioLink = v as AudioLink; return true;
				case "band": band = (AudioLinkBand)To<int>( v ); return true;
				case "smooth": smooth = To<bool>( v ); return true;
				case "delay": delay = To<int>( v ); return true;
			}
			return false;
		}
	}

	public class AudioReactiveLight : AudioReactive
	{
		readonly VRC2Sbox.Extensions.AudioLink.AudioReactiveLightComponent m_C;
		public AudioReactiveLight( VRC2Sbox.Extensions.AudioLink.AudioReactiveLightComponent native ) : base( native ) { m_C = native; }
		static readonly string[] s_names = { "AudioLink.AudioReactiveLight", "AudioLink.AudioReactive", "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public AudioReactiveLightColorMode colorMode { get => Ok ? (AudioReactiveLightColorMode)m_C.ColorMode : 0; set { if ( Ok ) m_C.ColorMode = (int)value; } }
		public bool affectIntensity { get => Ok && m_C.AffectIntensity; set { if ( Ok ) m_C.AffectIntensity = value; } }
		public float intensityMultiplier { get => Ok ? m_C.IntensityMultiplier : 1f; set { if ( Ok ) m_C.IntensityMultiplier = value; } }
		public float hueShift { get => Ok ? m_C.HueShiftAmount : 0f; set { if ( Ok ) m_C.HueShiftAmount = value; } }
	}

	public class AudioReactiveObject : AudioReactive
	{
		readonly VRC2Sbox.Extensions.AudioLink.AudioReactiveObjectComponent m_C;
		public AudioReactiveObject( VRC2Sbox.Extensions.AudioLink.AudioReactiveObjectComponent native ) : base( native ) { m_C = native; }
		static readonly string[] s_names = { "AudioLink.AudioReactiveObject", "AudioLink.AudioReactive", "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		static Vector3 U( global::Vector3 v ) => new Vector3( v.x, v.y, v.z );
		static global::Vector3 S( Vector3 v ) => new global::Vector3( v.x, v.y, v.z );
		/// <summary>Unity-space offsets (stored as-is, no axis conversion).</summary>
		public Vector3 position { get => Ok ? U( m_C.Position ) : Vector3.zero; set { if ( Ok ) m_C.Position = S( value ); } }
		public Vector3 rotation { get => Ok ? U( m_C.Rotation ) : Vector3.zero; set { if ( Ok ) m_C.Rotation = S( value ); } }
		public Vector3 scale { get => Ok ? U( m_C.Scale ) : Vector3.one; set { if ( Ok ) m_C.Scale = S( value ); } }
	}

	public class AudioReactiveSurface : AudioReactive
	{
		readonly VRC2Sbox.Extensions.AudioLink.AudioReactiveSurfaceComponent m_C;
		public AudioReactiveSurface( VRC2Sbox.Extensions.AudioLink.AudioReactiveSurfaceComponent native ) : base( native ) { m_C = native; }
		static readonly string[] s_names = { "AudioLink.AudioReactiveSurface", "AudioLink.AudioReactive", "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public Color color { get => Ok ? ToUnity( m_C.EmissionColor ) : Color.white; set { if ( Ok ) m_C.EmissionColor = ToSbox( value ); } }
		public float intensity { get => Ok ? m_C.Intensity : 1f; set { if ( Ok ) m_C.Intensity = value; } }
		public float hueShift { get => Ok ? m_C.HueShiftAmount : 0f; set { if ( Ok ) m_C.HueShiftAmount = value; } }
		public float pulseLength { get => Ok ? m_C.PulseLength : 0f; set { if ( Ok ) m_C.PulseLength = value; } }
		public float pulseRotation { get => Ok ? m_C.PulseRotation : 0f; set { if ( Ok ) m_C.PulseRotation = value; } }
		public void UpdateMaterial() { if ( Ok ) m_C.UpdateMaterial(); }

		protected override bool Invoke( string method )
		{
			if ( method == "UpdateMaterial" ) { UpdateMaterial(); return true; }
			return false;
		}
	}

	/// <summary>
	/// Minimal ThemeColorController (the original is a UI panel and is not converted, so references to it are null);
	/// provided so that scripts using it compile. A script-created instance forwards colours to its AudioLink.
	/// </summary>
	public class ThemeColorController : MonoBehaviour
	{
		public AudioLink audioLink;
		public Material audioLinkUI;
		public Color themeColor1 = Color.yellow, themeColor2 = Color.blue, themeColor3 = Color.red, themeColor4 = Color.green;
		public int customColorIndex;
		public bool networkSynced = true;
		Color[] m_Colors;

		public Color[] customThemeColors
		{
			get => m_Colors ??= new[] { themeColor1, themeColor2, themeColor3, themeColor4 };
			set => m_Colors = value;
		}

		public Color[] GetCustomThemeColors() => customThemeColors;
		public void SetCustomThemeColors( params Color[] colors )
		{
			var c = customThemeColors;
			for ( int i = 0; i < c.Length && colors != null && i < colors.Length; i++ ) c[i] = colors[i];
			UpdateAudioLinkThemeColors();
		}
		public void SelectCustomColor0() => customColorIndex = 0;
		public void SelectCustomColor1() => customColorIndex = 1;
		public void SelectCustomColor2() => customColorIndex = 2;
		public void SelectCustomColor3() => customColorIndex = 3;
		public void SelectCustomColorN( int n ) => customColorIndex = n;
		public void ToggleThemeColorMode() { if ( audioLink is not null ) audioLink.themeColorMode = audioLink.themeColorMode == 1 ? 0 : 1; }
		public void ForceThemeColorMode() { if ( audioLink is not null ) audioLink.themeColorMode = 1; }
		public void ResetThemeColors() { m_Colors = null; UpdateAudioLinkThemeColors(); }
		public void InitializeAudioLinkThemeColors() { }
		public void OnGUIchange() { }
		public void UpdateGUI() { }
		public void UpdateAudioLinkThemeColors()
		{
			if ( audioLink is null ) return;
			var c = customThemeColors;
			audioLink.customThemeColor0 = c[0]; audioLink.customThemeColor1 = c[1];
			audioLink.customThemeColor2 = c[2]; audioLink.customThemeColor3 = c[3];
		}
	}
}
