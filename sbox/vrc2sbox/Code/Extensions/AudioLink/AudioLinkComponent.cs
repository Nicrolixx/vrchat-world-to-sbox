using System;

namespace VRC2Sbox.Extensions.AudioLink
{
	/// <summary>
	/// Native replacement of llealloo's AudioLink behaviour (SPEC §9.6): captures the configured audio source, runs the
	/// AudioLink CRT on the CPU (<see cref="AudioLinkCrt"/>) and publishes the 128x64 float texture as the global
	/// shader attribute <c>_AudioTexture</c> (+ <c>_AudioTexture_TexelSize</c>) through <see cref="VrcShaderGlobals"/>.
	/// Scripts see it as <c>AudioLink.AudioLink</c>.
	/// </summary>
	[Title( "AudioLink (VRC2Sbox)" ), Category( "VRC2Sbox" ), Icon( "graphic_eq" )]
	public sealed class AudioLinkComponent : Sandbox.Component, IUnityWrappable
	{
		public const string TextureAttribute = "_AudioTexture";
		public const string TexelSizeAttribute = "_AudioTexture_TexelSize";

		// ---------------------------------------------------------------- settings (AudioLink.cs fields)
		[Property] public VrcAudioSource Source { get; set; }
		/// <summary>Optional right channel source (dual-mono AVPro setups).</summary>
		[Property] public VrcAudioSource RightSource { get; set; }

		[Property, Group( "Basic EQ" ), Range( 0, 2 )] public float Gain { get; set; } = 1f;
		[Property, Group( "Basic EQ" ), Range( 0, 2 )] public float Bass { get; set; } = 1f;
		[Property, Group( "Basic EQ" ), Range( 0, 2 )] public float Treble { get; set; } = 1f;

		[Property, Group( "4 Band Crossover" ), Range( 0f, 0.168f )] public float X0 { get; set; } = 0f;
		[Property, Group( "4 Band Crossover" ), Range( 0.242f, 0.387f )] public float X1 { get; set; } = 0.25f;
		[Property, Group( "4 Band Crossover" ), Range( 0.461f, 0.628f )] public float X2 { get; set; } = 0.5f;
		[Property, Group( "4 Band Crossover" ), Range( 0.704f, 0.953f )] public float X3 { get; set; } = 0.75f;

		[Property, Group( "4 Band Threshold" ), Range( 0, 1 )] public float Threshold0 { get; set; } = 0.45f;
		[Property, Group( "4 Band Threshold" ), Range( 0, 1 )] public float Threshold1 { get; set; } = 0.45f;
		[Property, Group( "4 Band Threshold" ), Range( 0, 1 )] public float Threshold2 { get; set; } = 0.45f;
		[Property, Group( "4 Band Threshold" ), Range( 0, 1 )] public float Threshold3 { get; set; } = 0.45f;

		[Property, Group( "Fade" ), Range( 0, 1 )] public float FadeLength { get; set; } = 0.25f;
		[Property, Group( "Fade" ), Range( 0, 1 )] public float FadeExpFalloff { get; set; } = 0.75f;

		[Property, Group( "Autogain" )] public bool Autogain { get; set; } = true;
		[Property, Group( "Autogain" ), Range( 0.001f, 1f )] public float AutogainDerate { get; set; } = 0.1f;

		/// <summary>0 = ColorChord, 1 = Custom, 2 = Persistent ColorChord.</summary>
		[Property, Group( "Theme Colors" )] public int ThemeColorMode { get; set; }
		/// <summary>Custom theme colours (gamma space, like the Unity inspector).</summary>
		[Property, Group( "Theme Colors" )] public global::Color CustomThemeColor0 { get; set; } = new global::Color( 1, 1, 0, 1 );
		[Property, Group( "Theme Colors" )] public global::Color CustomThemeColor1 { get; set; } = new global::Color( 0, 0, 1, 1 );
		[Property, Group( "Theme Colors" )] public global::Color CustomThemeColor2 { get; set; } = new global::Color( 1, 0, 0, 1 );
		[Property, Group( "Theme Colors" )] public global::Color CustomThemeColor3 { get; set; } = new global::Color( 0, 1, 0, 1 );

		[Property, Group( "Misc" )] public string CustomString1 { get; set; } = "";
		[Property, Group( "Misc" )] public string CustomString2 { get; set; } = "";
		[Property, Group( "Misc" )] public bool AutoSetMediaState { get; set; } = true;
		/// <summary>Fill <see cref="AudioData"/> every frame (AudioLink's "audioDataToggle" / EnableReadback).</summary>
		[Property, Group( "Misc" )] public bool Readback { get; set; }

		/// <summary>Optional external feed (video players...). When set, it replaces <see cref="Source"/>.</summary>
		public IAudioLinkInput ExternalInput { get; set; }

		// ---------------------------------------------------------------- state
		public AudioLinkCrt Crt { get; } = new AudioLinkCrt();
		/// <summary>CPU copy of the texture (AudioLink "audioData"), index = y * 128 + x. Updated when <see cref="Readback"/> is on.</summary>
		public UnityEngine.Color[] AudioData { get; } = new UnityEngine.Color[AudioLinkCrt.Width * AudioLinkCrt.Height];
		public Sandbox.Texture Texture => m_Texture;
		/// <summary>AudioLink "AudioLinkEnabled" (power).</summary>
		public bool AudioLinkEnabled { get; private set; } = true;
		/// <summary>True when the last frame had real input samples.</summary>
		public bool HasInput { get; private set; }

		// media state overrides (SetMediaXxx)
		public float MediaVolume, MediaTime;
		public int MediaPlaying, MediaLoop;

		Sandbox.Texture m_Texture;
		bool m_TextureFailed;
		float m_Time;
		double m_FpsTimer;
		int m_FpsCount;
		string m_LocalName, m_MasterName, m_Custom1, m_Custom2;

		public UnityEngine.Component CreateUnityWrapper() => new global::AudioLink.AudioLink( this );

		protected override void OnEnabled()
		{
			AudioLinkRuntime.Register( this );
			if ( AudioLinkEnabled ) Publish();
		}

		protected override void OnDisabled()
		{
			AudioLinkRuntime.Unregister( this );
			Unpublish();
		}

		protected override void OnDestroy()
		{
			AudioLinkRuntime.Unregister( this );
			Unpublish();
		}

		// ---------------------------------------------------------------- power (AudioLink.EnableAudioLink / DisableAudioLink)
		public void SetAudioLinkState( bool on )
		{
			if ( on == AudioLinkEnabled ) return;
			AudioLinkEnabled = on;
			if ( on ) Publish(); else Unpublish();
		}

		void Publish()
		{
			if ( AudioLinkRuntime.Active != this ) return;
			EnsureTexture();
			if ( m_Texture == null ) return;
			VrcShaderGlobals.Set( TextureAttribute, m_Texture );
			VrcShaderGlobals.Set( TexelSizeAttribute, new global::Vector4( 1f / AudioLinkCrt.Width, 1f / AudioLinkCrt.Height, AudioLinkCrt.Width, AudioLinkCrt.Height ) );
		}

		void Unpublish()
		{
			// Another AudioLink may still be running.
			var other = AudioLinkRuntime.Active;
			if ( other != null && other != this && other.AudioLinkEnabled ) { other.Publish(); return; }
			if ( VrcShaderGlobals.TryGet( TextureAttribute, out var cur ) && cur != m_Texture && cur != null ) return;
			VrcShaderGlobals.Remove( TextureAttribute );
			VrcShaderGlobals.Set( TexelSizeAttribute, new global::Vector4( 0, 0, 0, 0 ) );
		}

		void EnsureTexture()
		{
			if ( m_Texture != null || m_TextureFailed ) return;
			try
			{
				// s&box API: verify — Texture.Create(w, h, ImageFormat).WithDynamicUsage().Finish(), RGBA32323232F = 4 x float32
				m_Texture = Sandbox.Texture.Create( AudioLinkCrt.Width, AudioLinkCrt.Height, Sandbox.ImageFormat.RGBA32323232F )
					.WithDynamicUsage()
					.Finish();
			}
			catch ( Exception e )
			{
				m_TextureFailed = true;
				Log.Warning( $"[VRC2Sbox] AudioLink: cannot create the audio texture ({e.Message})." );
			}
		}

		// ---------------------------------------------------------------- frame
		protected override void OnUpdate()
		{
			if ( !AudioLinkEnabled ) return;
			float dt = SboxApi.Delta;
			m_Time += dt;
			try
			{
				Tick( dt );
			}
			catch ( Exception e )
			{
				SboxApi.WarnOnce( "audiolink-tick", "[VRC2Sbox] AudioLink update failed: " + e.Message );
			}
		}

		void Tick( float dt )
		{
			var crt = Crt;
			CaptureInput( crt );
			ApplySettings( crt );
			UpdateInfo( crt, dt );
			crt.Step( dt, m_Time );

			if ( AudioLinkRuntime.Active == this )
			{
				EnsureTexture();
				if ( m_Texture != null )
				{
					// s&box API: verify — Texture.Update<T>(ReadOnlySpan<T>, x, y, w, h) uploads raw texel data.
					m_Texture.Update<float>( crt.Data );
					if ( !VrcShaderGlobals.TryGet( TextureAttribute, out var cur ) || cur != m_Texture ) Publish();
				}
			}

			if ( Readback )
			{
				var d = crt.Data;
				var a = AudioData;
				for ( int i = 0, j = 0; i < a.Length; i++, j += 4 )
					a[i] = new UnityEngine.Color( d[j], d[j + 1], d[j + 2], d[j + 3] );
			}
		}

		void CaptureInput( AudioLinkCrt crt )
		{
			if ( ExternalInput != null )
			{
				HasInput = ExternalInput.Fill( crt.Left, crt.Right );
				return;
			}
			if ( SboxApi.Alive( RightSource ) )
			{
				bool l = AudioLinkClipReader.Fill( Source, crt.Left, null, true );
				bool r = AudioLinkClipReader.Fill( RightSource, null, crt.Right, true );
				HasInput = l || r;
				return;
			}
			HasInput = AudioLinkClipReader.Fill( Source, crt.Left, crt.Right );
		}

		void ApplySettings( AudioLinkCrt crt )
		{
			crt.Gain = Gain; crt.Bass = Bass; crt.Treble = Treble;
			crt.X0 = X0; crt.X1 = X1; crt.X2 = X2; crt.X3 = X3;
			crt.Threshold0 = Threshold0; crt.Threshold1 = Threshold1; crt.Threshold2 = Threshold2; crt.Threshold3 = Threshold3;
			crt.FadeLength = FadeLength; crt.FadeExpFalloff = FadeExpFalloff;
			crt.Autogain = Autogain; crt.AutogainDerate = AutogainDerate;
			crt.ThemeColorMode = ThemeColorMode;
			// Unity uploads material colours in linear space (VRChat projects are linear).
			crt.CustomThemeColors[0] = Linear( CustomThemeColor0 );
			crt.CustomThemeColors[1] = Linear( CustomThemeColor1 );
			crt.CustomThemeColors[2] = Linear( CustomThemeColor2 );
			crt.CustomThemeColors[3] = Linear( CustomThemeColor3 );
			// Samples are read before the source volume is applied, which is what AudioLink's 1/_SourceVolume compensates.
			crt.SourceVolume = 1f;
		}

		static float ToLinear( float c ) => c <= 0.04045f ? c / 12.92f : MathF.Pow( (c + 0.055f) / 1.055f, 2.4f );
		static ALFloat4 Linear( global::Color c ) => new ALFloat4( ToLinear( c.r ), ToLinear( c.g ), ToLinear( c.b ), c.a );

		void UpdateInfo( AudioLinkCrt crt, float dt )
		{
			// Media state (AudioLink.autoSetMediaState)
			var src = Source;
			if ( AutoSetMediaState && SboxApi.Alive( src ) )
			{
				MediaVolume = src.Volume;
				float len = SboxApi.SoundDuration( src.ClipFile );
				MediaTime = len > 0f ? src.Time / len : 0f;
				MediaPlaying = src.IsPlaying ? 1 : 3;   // Playing / Stopped
				MediaLoop = src.Loop ? 1 : 0;           // Loop / None
			}
			crt.MediaVolume = MediaVolume; crt.MediaTime = MediaTime; crt.MediaPlaying = MediaPlaying; crt.MediaLoop = MediaLoop;

			if ( SboxApi.Alive( src ) )
			{
				var p = VrcSpace.ToUnityPos( src.WorldPosition );
				crt.SourcePosition = new ALFloat4( p.x, p.y, p.z, 0f );
			}

			// Time: instance time = synced server time (VRChat: time since the master joined), wrapped every 1024 s.
			double instance = VRC.SDKBase.Networking.GetServerTimeInSeconds();
			if ( instance < 0 ) instance = 0;
			double msw = Math.Floor( instance / 1024.0 );
			var now = DateTime.Now;
			crt.AdvancedTimeProps0 = new ALFloat4( (float)(instance - msw * 1024.0), (float)msw, (float)now.TimeOfDay.TotalSeconds, 0f );
			int netMs = VRC.SDKBase.Networking.GetServerTimeInMilliseconds();
			double unix = DateTime.UtcNow.Ticks / 10000000.0 - 62135596800.0;
			crt.AdvancedTimeProps1 = new ALFloat4( netMs & 65535, netMs >> 16, (float)Math.Floor( unix / 86400.0 ), (float)(unix % 86400.0) );

			// Once per second: FPS, player info (AudioLink.FPSUpdate)
			m_FpsCount++;
			m_FpsTimer += dt;
			if ( m_FpsTimer >= 1.0 )
			{
				m_FpsTimer -= Math.Floor( m_FpsTimer );
				crt.VersionNumberAndFps = new ALFloat4( 3.02f, AudioLinkCrt.VersionMajor, m_FpsCount, AudioLinkCrt.VersionMinor );
				m_FpsCount = 0;
				bool master = VRC.SDKBase.Networking.IsMaster;
				crt.PlayerCountAndData = new ALFloat4( VRC.SDKBase.VRCPlayerApi.GetPlayerCount(), master ? 1f : 0f, master ? 1f : 0f, 0f );

				var local = VRC.SDKBase.Networking.LocalPlayer;
				var masterPl = VRC.SDKBase.Networking.Master;
				SetString( crt, 0, local != null ? local.displayName : "", ref m_LocalName );
				SetString( crt, 1, masterPl != null ? masterPl.displayName : "", ref m_MasterName );
			}
			SetString( crt, 2, CustomString1, ref m_Custom1 );
			SetString( crt, 3, CustomString2, ref m_Custom2 );
		}

		static void SetString( AudioLinkCrt crt, int index, string value, ref string last )
		{
			value ??= "";
			if ( value == last ) return;
			last = value;
			crt.SetGlobalString( index, value );
		}

		/// <summary>Reads a texel of the current AudioLink texture (x 0..127, y 0..63).</summary>
		public UnityEngine.Vector4 GetPixel( int x, int y )
		{
			var p = Crt.Get( x, y );
			return new UnityEngine.Vector4( p.x, p.y, p.z, p.w );
		}
	}
}
