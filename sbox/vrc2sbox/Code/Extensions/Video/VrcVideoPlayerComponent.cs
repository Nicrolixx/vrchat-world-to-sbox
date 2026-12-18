using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace VRC2Sbox.Extensions.Video
{
	/// <summary>Which VRChat component a <see cref="VrcVideoPlayerComponent"/> stands for (scripts see the matching shim type).</summary>
	public enum VrcVideoPlayerKind { Unity, AVPro }

	/// <summary>
	/// Native replacement of VRChat's VRCUnityVideoPlayer / VRCAVProVideoPlayer (SPEC §9.9, §9.10), built on
	/// <see cref="Sandbox.VideoPlayer"/>. Implements the BaseVRCVideoPlayer semantics (LoadURL vs PlayURL, AutoPlay, Loop,
	/// Play/Pause/Stop/SetTime/GetTime/GetDuration) and sends the Udon video events to every VrcUdonHost on its GameObject.
	/// No VRChat rate limit is emulated. Video players are not synced by themselves: scripts sync them.
	/// </summary>
	[Title( "VRChat Video Player (VRC2Sbox)" ), Category( "VRC2Sbox" ), Icon( "smart_display" )]
	public sealed class VrcVideoPlayerComponent : Sandbox.Component, IUnityWrappable
	{
		// ---------------------------------------------------------------- Udon events (SPEC §9.9)
		public const string EvReady = "_onVideoReady", EvStart = "_onVideoStart", EvPlay = "_onVideoPlay", EvPause = "_onVideoPause",
			EvEnd = "_onVideoEnd", EvLoop = "_onVideoLoop", EvError = "_onVideoError";
		/// <summary>Udon symbol receiving the VideoError of _onVideoError.</summary>
		public const string ErrorSymbol = "onVideoErrorVideoError";

		static readonly List<VrcVideoPlayerComponent> s_all = new();
		/// <summary>Every player in the scene.</summary>
		public static IReadOnlyList<VrcVideoPlayerComponent> All => s_all;

		// ---------------------------------------------------------------- settings
		[Property] public VrcVideoPlayerKind Kind { get; set; } = VrcVideoPlayerKind.Unity;
		/// <summary>URL set in the Unity inspector, played at start when <see cref="AutoPlay"/> is on.</summary>
		[Property] public string InitialUrl { get; set; } = "";
		/// <summary>Start playing as soon as a URL is loaded (LoadURL included), and play <see cref="InitialUrl"/> at start.</summary>
		[Property] public bool AutoPlay { get; set; }
		[Property]
		public bool Loop
		{
			get => m_Loop;
			set { m_Loop = value; try { if ( m_Player != null ) m_Player.Repeat = value; } catch ( Exception ) { } }
		}
		/// <summary>VRChat maximum resolution (passed to the resolver as "{height}").</summary>
		[Property] public int MaximumResolution { get; set; } = 720;
		/// <summary>AVPro "Use Low Latency" (informational: s&amp;box has no equivalent switch).</summary>
		[Property] public bool UseLowLatency { get; set; }
		/// <summary>VRChat audio/video resync (informational: s&amp;box keeps them in sync).</summary>
		[Property] public bool EnableAutomaticResync { get; set; } = true;
		public float AutomaticResyncInterval { get; set; } = 10f;
		/// <summary>Local volume multiplier (0..1), on top of the speaker AudioSource volume.</summary>
		[Property, Range( 0, 1 )] public float Volume { get; set; } = 1f;
		[Property] public bool Muted { get; set; }
		/// <summary>Seconds before a load that never completes raises OnVideoError(PlayerError). 0 = settings default.</summary>
		[Property] public float LoadTimeout { get; set; }

		// VRCUnityVideoPlayer output
		/// <summary>"RenderTexture" or "MaterialOverride" (VRCUnityVideoPlayer render mode).</summary>
		[Property, Group( "Unity Player Output" )] public string RenderMode { get; set; } = "RenderTexture";
		/// <summary>Name of the target Unity RenderTexture (see <see cref="VrcVideoTextures"/>).</summary>
		[Property, Group( "Unity Player Output" )] public string TargetRenderTexture { get; set; }
		[Property, Group( "Unity Player Output" )] public Sandbox.ModelRenderer TargetRenderer { get; set; }
		[Property, Group( "Unity Player Output" )] public string TargetMaterialProperty { get; set; } = "_MainTex";
		/// <summary>VideoAspectRatio name (informational: the frame is applied stretched, like "Stretch").</summary>
		[Property, Group( "Unity Player Output" )] public string AspectRatio { get; set; } = "FitInside";
		/// <summary>Material slots of <see cref="TargetRenderer"/> that have the property (+ shader family), from the exporter.</summary>
		public readonly List<(int slot, string shader)> TargetSlots = new();
		/// <summary>VRCUnityVideoPlayer targetAudioSources.</summary>
		public readonly List<VrcAudioSource> TargetAudioSources = new();

		// ---------------------------------------------------------------- public state (SPEC §9.9)
		/// <summary>URL requested by scripts (before resolution).</summary>
		public string CurrentUrl { get; private set; } = "";
		/// <summary>URL given to Sandbox.VideoPlayer.</summary>
		public string ResolvedUrl { get; private set; } = "";
		public bool IsReady => m_Loaded;
		public bool IsPlaying => m_Loaded && m_Playing;
		public bool IsPaused => m_Loaded && !m_Playing && m_Started && !m_Ended;
		public bool IsLoading => m_Phase == Phase.Resolving || m_Phase == Phase.Loading;
		/// <summary>Last error (VideoError value) or -1.</summary>
		public int LastError { get; private set; } = -1;

		/// <summary>Playback position in seconds (exact after SetTime/Seek, 0 before load / after Stop).</summary>
		public float Time
		{
			get
			{
				if ( !m_Loaded || m_Player == null ) return m_PendingSeek >= 0 ? m_PendingSeek : 0f;
				if ( m_SeekHold > 0 ) return m_SeekTarget;
				float t;
				try { t = m_Player.PlaybackTime; } catch ( Exception ) { t = 0f; }
				float d = Duration;
				if ( m_Ended && d > 0 ) return d;
				return d > 0 ? Math.Clamp( t, 0f, d ) : Math.Max( 0f, t );
			}
		}

		/// <summary>Duration in seconds (0 when unknown; live streams report 0 or +inf in VRChat).</summary>
		public float Duration
		{
			get
			{
				if ( !m_Loaded || m_Player == null ) return 0f;
				try { var d = m_Player.Duration; return float.IsFinite( d ) && d > 0 ? d : 0f; } catch ( Exception ) { return 0f; }
			}
		}

		/// <summary>Current video frame, or null when nothing is loaded.</summary>
		public Sandbox.Texture Texture => m_Loaded && m_Player != null ? m_Player.Texture : null;

		public int VideoWidth => m_Player != null ? m_Player.Width : 0;
		public int VideoHeight => m_Player != null ? m_Player.Height : 0;

		/// <summary>Udon event names, raised after they were sent to the scripts.</summary>
		public event Action<string> OnVideoEvent;

		/// <summary>Mixer the video sound goes to (child of Mixer.Default), null in headless runs.</summary>
		public Sandbox.Audio.Mixer Mixer => m_Mixer;
		public VideoAudioTap AudioTap => m_Tap;
		/// <summary>AudioLink feed of this player (attached automatically to AudioLinks listening to one of its speakers).</summary>
		public VideoAudioLinkInput AudioLinkInput => m_AlInput ??= new VideoAudioLinkInput( this );

		// ---------------------------------------------------------------- internals
		enum Phase { Idle, Resolving, Loading, Loaded }

		Sandbox.VideoPlayer m_Player;
		Phase m_Phase = Phase.Idle;
		bool m_Loop, m_Loaded, m_Playing, m_Started, m_Ended, m_WantPlay;
		int m_LoadToken;
		float m_LoadStart, m_PendingSeek = -1f, m_SeekTarget, m_SeekHold;
		float m_EndCheck;
		Sandbox.Audio.Mixer m_Mixer;
		VideoAudioTap m_Tap;
		VideoAudioLinkInput m_AlInput;
		bool m_AudioFailed;
		float m_AudioLinkScan;
		readonly List<VideoMaterialBinding> m_Bindings = new();
		bool m_BindingsBuilt;
		readonly List<(string evt, object[] args, float t)> m_Deferred = new();
		readonly HashSet<global::VRC2Sbox.Extensions.AudioLink.AudioLinkComponent> m_DrivenAudioLinks = new();

		public UnityEngine.Component CreateUnityWrapper() => Kind == VrcVideoPlayerKind.AVPro
			? new VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer( this )
			: new VRC.SDK3.Video.Components.VRCUnityVideoPlayer( this );

		// ---------------------------------------------------------------- lifecycle
		protected override void OnEnabled()
		{
			if ( !s_all.Contains( this ) ) s_all.Add( this );
			EnsureEventParams();
		}

		protected override void OnDisabled()
		{
			s_all.Remove( this );
			// Like Unity: a disabled player stops producing frames/sound.
			if ( m_Playing ) { try { m_Player?.Pause(); } catch ( Exception ) { } m_Playing = false; }
			ApplyAudio( false );
		}

		protected override void OnStart()
		{
			if ( AutoPlay && !string.IsNullOrWhiteSpace( InitialUrl ) && m_Phase == Phase.Idle ) PlayUrl( InitialUrl );
		}

		protected override void OnDestroy()
		{
			s_all.Remove( this );
			Unload();
			ReleaseAudioLinks();
			try { m_Mixer?.Destroy(); } catch ( Exception ) { }
			m_Mixer = null;
			m_Tap = null;
		}

		// ---------------------------------------------------------------- control API (BaseVRCVideoPlayer)
		/// <summary>VRChat LoadURL: loads and sends _onVideoReady; plays only if <see cref="AutoPlay"/>.</summary>
		public void LoadUrl( string url ) => BeginLoad( url, false );

		/// <summary>VRChat PlayURL: loads, sends _onVideoReady then starts (_onVideoStart).</summary>
		public void PlayUrl( string url ) => BeginLoad( url, true );

		/// <summary>VRChat Play: resumes / starts the loaded video (_onVideoPlay, + _onVideoStart when starting from the beginning).</summary>
		public void Play()
		{
			if ( !m_Loaded ) { if ( IsLoading ) m_WantPlay = true; return; }
			if ( m_Playing ) return;
			if ( m_Ended )
			{
				SafeSeek( 0f );
				m_Ended = false;
				m_Started = false;
			}
			StartPlayback( true );
		}

		/// <summary>VRChat Pause (_onVideoPause).</summary>
		public void Pause()
		{
			if ( !m_Loaded ) { m_WantPlay = false; return; }
			if ( !m_Playing ) return;
			try { m_Player.Pause(); } catch ( Exception e ) { Warn( "pause", e ); }
			m_Playing = false;
			ApplyAudio( false );
			Send( EvPause );
		}

		/// <summary>VRChat Stop: pauses and rewinds (the video stays loaded, IsReady stays true). Cancels a pending load.</summary>
		public void Stop()
		{
			if ( !m_Loaded )
			{
				if ( IsLoading ) Unload();
				return;
			}
			try { m_Player.Pause(); } catch ( Exception ) { }
			SafeSeek( 0f );
			m_Playing = false;
			m_Started = false;
			m_Ended = false;
			ApplyAudio( false );
		}

		/// <summary>VRChat SetTime: seeks (stored and applied on load when nothing is loaded yet).</summary>
		public void Seek( float seconds )
		{
			if ( float.IsNaN( seconds ) ) return;
			seconds = Math.Max( 0f, seconds );
			if ( !m_Loaded ) { m_PendingSeek = seconds; return; }
			float d = Duration;
			if ( d > 0 ) seconds = Math.Min( seconds, Math.Max( 0f, d - 0.05f ) );
			SafeSeek( seconds );
			if ( m_Ended && (d <= 0 || seconds < d - 0.1f) ) m_Ended = false;
		}

		void SafeSeek( float seconds )
		{
			try { m_Player?.Seek( seconds ); } catch ( Exception e ) { Warn( "seek", e ); }
			// PlaybackTime may lag behind a seek for a few frames: report the target meanwhile.
			m_SeekTarget = seconds;
			m_SeekHold = 0.5f;
		}

		// ---------------------------------------------------------------- loading
		void BeginLoad( string url, bool play )
		{
			EnsureEventParams();
			url = url?.Trim() ?? "";
			Unload();
			CurrentUrl = url;
			m_WantPlay = play;
			LastError = -1;
			int token = ++m_LoadToken;
			m_Phase = Phase.Resolving;
			m_LoadStart = Sandbox.RealTime.Now;

			Task<VideoResolveResult> task;
			try { task = VideoUrlResolver.ResolveAsync( url, MaximumResolution ); }
			catch ( Exception e ) { task = Task.FromResult( VideoResolveResult.Fail( VRC.SDK3.Components.Video.VideoError.PlayerError, e.Message ) ); }

			if ( task.IsCompleted ) OnResolved( token, task );
			else _ = WaitResolve( token, task );
		}

		async Task WaitResolve( int token, Task<VideoResolveResult> task )
		{
			try { await task; } catch ( Exception ) { }
			OnResolved( token, task );
		}

		void OnResolved( int token, Task<VideoResolveResult> task )
		{
			if ( token != m_LoadToken || !SboxApi.Alive( this ) ) return;
			VideoResolveResult r;
			if ( task.Status == TaskStatus.RanToCompletion ) r = task.Result;
			else r = VideoResolveResult.Fail( VRC.SDK3.Components.Video.VideoError.PlayerError, task.Exception?.InnerException?.Message ?? "resolver failed" );
			if ( !r.Ok ) { Fail( (VRC.SDK3.Components.Video.VideoError)r.Error, r.Message ); return; }
			StartNativeLoad( token, r.Url );
		}

		void StartNativeLoad( int token, string url )
		{
			ResolvedUrl = url;
			if ( VideoUrlResolver.IsLikelyBlockedHost( url ) )
				SboxApi.WarnOnce( "video-localhost", $"[VRC2Sbox] video: '{url}' is a local/IP address; s&box only allows it in the editor with -allowlocalhttp or in standalone builds." );
			try
			{
				var p = new Sandbox.VideoPlayer();
				m_Player = p;
				p.Repeat = m_Loop;
				p.OnLoaded = () => OnNativeLoaded( token );
				p.OnFinished = () => OnNativeFinished( token );
				p.OnRepeated = () => OnNativeRepeated( token );
				p.OnAudioReady = () => { if ( token == m_LoadToken ) ApplyAudio( true ); };
				EnsureMixer();
				ApplyAudio( true );
				m_Phase = Phase.Loading;
				m_LoadStart = Sandbox.RealTime.Now;
				p.Play( url );
			}
			catch ( InvalidOperationException e )
			{
				// VideoPlayer.Play throws when Http.IsAllowed refuses the host.
				Fail( VRC.SDK3.Components.Video.VideoError.AccessDenied, e.Message );
			}
			catch ( Exception e )
			{
				Fail( VRC.SDK3.Components.Video.VideoError.PlayerError, e.Message );
			}
		}

		void OnNativeLoaded( int token )
		{
			if ( token != m_LoadToken || !SboxApi.Alive( this ) || m_Player == null ) return;
			m_Phase = Phase.Loaded;
			m_Loaded = true;
			m_Started = false;
			m_Ended = false;
			// Sandbox.VideoPlayer starts playing on load: hold it until scripts (or AutoPlay / PlayURL) start it.
			try { m_Player.Pause(); } catch ( Exception ) { }
			m_Playing = false;
			if ( m_PendingSeek > 0f ) SafeSeek( m_PendingSeek );
			m_PendingSeek = -1f;
			ApplyAudio( false );
			Send( EvReady );
			if ( m_WantPlay || AutoPlay ) StartPlayback( false );
		}

		void StartPlayback( bool explicitPlay )
		{
			try { m_Player.Resume(); } catch ( Exception e ) { Warn( "resume", e ); }
			m_Playing = true;
			m_WantPlay = false;
			m_EndCheck = 0f;
			ApplyAudio( false );
			if ( explicitPlay ) Send( EvPlay );
			if ( !m_Started ) { m_Started = true; Send( EvStart ); }
		}

		void OnNativeFinished( int token )
		{
			if ( token != m_LoadToken || !m_Loaded ) return;
			if ( m_Loop )
			{
				// Repeat normally raises OnRepeated; if the decoder stopped anyway, restart it by hand.
				SafeSeek( 0f );
				try { m_Player?.Resume(); } catch ( Exception ) { }
				Send( EvLoop );
				return;
			}
			FinishPlayback();
		}

		void FinishPlayback()
		{
			if ( m_Ended ) return;
			m_Playing = false;
			m_Ended = true;
			m_Started = false;
			ApplyAudio( false );
			Send( EvEnd );
		}

		void OnNativeRepeated( int token )
		{
			if ( token != m_LoadToken || !m_Loaded ) return;
			Send( EvLoop );
		}

		void Fail( VRC.SDK3.Components.Video.VideoError error, string message )
		{
			Log.Warning( $"[VRC2Sbox] video '{GameObject?.Name}': {error} — {message}" );
			Unload();
			LastError = (int)error;
			Send( EvError, (int)error );
		}

		/// <summary>Drops the current video (no event).</summary>
		void Unload()
		{
			m_LoadToken++;
			var p = m_Player;
			m_Player = null;
			if ( p != null )
			{
				try { p.OnLoaded = null; p.OnFinished = null; p.OnRepeated = null; p.OnAudioReady = null; p.Stop(); } catch ( Exception ) { }
				try { p.Dispose(); } catch ( Exception ) { }
			}
			m_Phase = Phase.Idle;
			m_Loaded = m_Playing = m_Started = m_Ended = false;
			m_SeekHold = 0f;
			ResolvedUrl = "";
		}

		// ---------------------------------------------------------------- frame
		protected override void OnUpdate()
		{
			float dt = Sandbox.RealTime.Delta;
			if ( m_SeekHold > 0 ) m_SeekHold -= dt;

			if ( m_Player != null )
			{
				try { m_Player.Present(); }   // s&box API: verify — Present() decodes/uploads the current frame (main thread)
				catch ( Exception e ) { Warn( "present", e ); }
			}

			// Load timeout (Sandbox.VideoPlayer has no error callback)
			if ( m_Phase == Phase.Loading )
			{
				float timeout = LoadTimeout > 0 ? LoadTimeout : VrcVideoConfig.Current.LoadTimeout;
				if ( Sandbox.RealTime.Now - m_LoadStart > timeout )
					Fail( VRC.SDK3.Components.Video.VideoError.PlayerError, $"'{CurrentUrl}' did not load within {timeout:0} s." );
			}

			// End fallback: some streams never raise OnFinished.
			if ( m_Playing && !m_Loop )
			{
				float d = Duration;
				if ( d > 0 && Time >= d - 0.05f ) { m_EndCheck += dt; if ( m_EndCheck > 0.75f ) FinishPlayback(); }
				else m_EndCheck = 0f;
			}

			PresentTexture();
			ApplyAudio( false );
			FlushDeferred();

			m_AudioLinkScan -= dt;
			if ( m_AudioLinkScan <= 0f ) { m_AudioLinkScan = 1f; HookAudioLinks(); }
			DriveAudioLinkMedia();
		}

		// ---------------------------------------------------------------- texture
		/// <summary>Frame shown on the targets: the video when loaded, black otherwise (an empty VRChat RenderTexture).</summary>
		Sandbox.Texture OutputTexture
		{
			get
			{
				var t = Texture;
				if ( t != null ) return t;
				// s&box API: verify — Texture.Black
				try { return Sandbox.Texture.Black; } catch ( Exception ) { return null; }
			}
		}

		void PresentTexture()
		{
			var tex = OutputTexture;
			if ( Kind == VrcVideoPlayerKind.Unity )
			{
				if ( IsMaterialOverride )
				{
					BuildBindings();
					foreach ( var b in m_Bindings ) b.Apply( tex );
				}
				else if ( !string.IsNullOrEmpty( TargetRenderTexture ) )
				{
					VrcVideoTextures.Register( TargetRenderTexture, tex, this );
				}
			}
			// AVPro: VrcVideoScreenComponents pull Texture themselves.
		}

		bool IsMaterialOverride => RenderMode != null && RenderMode.IndexOf( "Material", StringComparison.OrdinalIgnoreCase ) >= 0;

		void BuildBindings()
		{
			if ( m_BindingsBuilt ) return;
			m_BindingsBuilt = true;
			m_Bindings.Clear();
			if ( !SboxApi.Alive( TargetRenderer ) ) return;
			if ( TargetSlots.Count == 0 ) m_Bindings.Add( new VideoMaterialBinding( TargetRenderer, -1, TargetMaterialProperty, "lit", false ) );
			foreach ( var (slot, shader) in TargetSlots )
				m_Bindings.Add( new VideoMaterialBinding( TargetRenderer, slot, TargetMaterialProperty, shader, false ) );
		}

		/// <summary>Re-reads the Unity output settings (call after changing TargetRenderer / TargetSlots at runtime).</summary>
		public void RefreshOutputs() => m_BindingsBuilt = false;

		// ---------------------------------------------------------------- audio
		void EnsureMixer()
		{
			if ( m_Mixer != null || m_AudioFailed ) return;
			try
			{
				// s&box API: verify — Mixer.Default / Mixer.Master, Mixer.AddChild(), Mixer.Name, AddProcessor, DistanceAttenuation
				var parent = Sandbox.Audio.Mixer.Default ?? Sandbox.Audio.Mixer.Master;
				if ( parent == null ) return;
				m_Mixer = parent.AddChild();
				m_Mixer.Name = "VRC2Sbox Video " + (GameObject?.Name ?? "");
				// Distance falloff is computed here (Unity logarithmic rolloff), so the engine doesn't attenuate twice and
				// the tapped samples stay at source level for AudioLink.
				m_Mixer.DistanceAttenuation = 0f;
				m_Tap = new VideoAudioTap();
				m_Mixer.AddProcessor( m_Tap );
			}
			catch ( Exception e )
			{
				m_AudioFailed = true;
				SboxApi.WarnOnce( "video-mixer", "[VRC2Sbox] video: no dedicated mixer (" + e.Message + "); AudioLink won't hear videos." );
			}
		}

		/// <summary>Output picked for this frame: nearest enabled speaker / target AudioSource.</summary>
		struct AudioOut { public bool Valid; public global::Vector3 Position; public float Volume; public bool Spatial; public float MinDistance, MaxDistance; }

		AudioOut PickOutput()
		{
			var best = new AudioOut();
			float bestDist = float.MaxValue;
			var listener = ListenerPosition();

			void Consider( VrcAudioSource src )
			{
				if ( !SboxApi.Alive( src ) || !src.Active ) return;
				float dist = (src.WorldPosition - listener).Length;
				if ( best.Valid && dist >= bestDist ) return;
				bestDist = dist;
				best = new AudioOut
				{
					Valid = true,
					Position = src.WorldPosition,
					Volume = src.Mute ? 0f : Math.Clamp( src.Volume, 0f, 1f ),
					Spatial = src.SpatialBlend >= 0.5f,
					MinDistance = Math.Max( 1f, src.MinDistance ),
					MaxDistance = Math.Max( 1f, src.MaxDistance ),
				};
			}

			if ( Kind == VrcVideoPlayerKind.AVPro )
			{
				foreach ( var s in VrcVideoSpeakerComponent.All )
					if ( s != null && s.Player == this && s.Active ) Consider( s.ResolveSource() );
			}
			foreach ( var a in TargetAudioSources ) Consider( a );
			return best;
		}

		global::Vector3 ListenerPosition()
		{
			try
			{
				var cam = Scene?.Camera;
				if ( cam != null ) return cam.WorldPosition;
			}
			catch ( Exception ) { }
			return WorldPosition;
		}

		void ApplyAudio( bool force )
		{
			var p = m_Player;
			if ( p == null ) return;
			try
			{
				var a = p.Audio;
				var o = PickOutput();
				float vol = Muted ? 0f : Math.Clamp( Volume, 0f, 1f );
				if ( o.Valid )
				{
					vol *= o.Volume;
					a.ListenLocal = !o.Spatial;
					if ( o.Spatial )
					{
						a.Position = o.Position;
						a.Distance = o.MaxDistance;
						float dist = (o.Position - ListenerPosition()).Length;
						vol *= Rolloff( dist, o.MinDistance, o.MaxDistance );
					}
				}
				else a.ListenLocal = true;   // no speaker: 2D sound

				float source = vol;
				if ( !m_Playing || !Enabled ) vol = 0f;
				if ( m_Mixer != null && a.TargetMixer != m_Mixer ) a.TargetMixer = m_Mixer;
				a.Volume = vol;
				if ( m_Tap != null ) m_Tap.ReadGain = source > 0.01f ? 1f / source : 1f;
			}
			catch ( Exception e )
			{
				if ( force ) Warn( "audio", e );
			}
		}

		/// <summary>Unity logarithmic rolloff: 1 inside min distance, min/d beyond, clamped at max distance.</summary>
		public static float Rolloff( float distance, float minDistance, float maxDistance )
		{
			if ( distance <= minDistance ) return 1f;
			float d = Math.Min( distance, Math.Max( minDistance, maxDistance ) );
			return Math.Clamp( minDistance / d, 0f, 1f );
		}

		// ---------------------------------------------------------------- AudioLink (SPEC §9.6)
		bool IsMyAudioSource( VrcAudioSource src )
		{
			if ( !SboxApi.Alive( src ) ) return false;
			foreach ( var a in TargetAudioSources ) if ( a == src ) return true;
			foreach ( var s in VrcVideoSpeakerComponent.All )
				if ( s != null && s.Player == this && s.ResolveSource() == src ) return true;
			var sp = SboxApi.GetComponent<VrcVideoSpeakerComponent>( src.GameObject );
			return sp != null && sp.Player == this;
		}

		void HookAudioLinks()
		{
			var scene = Scene;
			if ( scene == null ) return;
			try
			{
				foreach ( var al in scene.GetAllComponents<global::VRC2Sbox.Extensions.AudioLink.AudioLinkComponent>() )
				{
					if ( al == null ) continue;
					bool mine = IsMyAudioSource( al.Source ) || IsMyAudioSource( al.RightSource );
					if ( mine && al.ExternalInput == null )
					{
						al.ExternalInput = AudioLinkInput;
						if ( al.AutoSetMediaState ) { al.AutoSetMediaState = false; m_DrivenAudioLinks.Add( al ); }
					}
					else if ( !mine && ReferenceEquals( al.ExternalInput, m_AlInput ) && m_AlInput != null )
					{
						al.ExternalInput = null;
						if ( m_DrivenAudioLinks.Remove( al ) ) al.AutoSetMediaState = true;
					}
				}
			}
			catch ( Exception e ) { SboxApi.WarnOnce( "video-al", "[VRC2Sbox] video → AudioLink: " + e.Message ); }
		}

		void DriveAudioLinkMedia()
		{
			if ( m_DrivenAudioLinks.Count == 0 ) return;
			float d = Duration;
			// AudioLink MediaPlaying: 1 Playing, 2 Paused, 3 Stopped, 4 Loading, 5 Streaming, 6 Error; MediaLoop: 0 None, 1 Loop
			int state = LastError >= 0 ? 6 : IsLoading ? 4 : m_Playing ? (d > 0 ? 1 : 5) : m_Started ? 2 : 3;
			foreach ( var al in m_DrivenAudioLinks )
			{
				if ( !SboxApi.Alive( al ) ) continue;
				al.MediaPlaying = state;
				al.MediaTime = d > 0 ? Math.Clamp( Time / d, 0f, 1f ) : 0f;
				al.MediaVolume = Muted ? 0f : Volume;
				al.MediaLoop = m_Loop ? 1 : 0;
			}
		}

		void ReleaseAudioLinks()
		{
			var scene = Scene;
			if ( scene == null || m_AlInput == null ) return;
			try
			{
				foreach ( var al in scene.GetAllComponents<global::VRC2Sbox.Extensions.AudioLink.AudioLinkComponent>() )
					if ( al != null && ReferenceEquals( al.ExternalInput, m_AlInput ) ) al.ExternalInput = null;
				foreach ( var al in m_DrivenAudioLinks ) if ( SboxApi.Alive( al ) ) al.AutoSetMediaState = true;
			}
			catch ( Exception ) { }
			m_DrivenAudioLinks.Clear();
		}

		// ---------------------------------------------------------------- events
		static bool s_paramsRegistered;

		/// <summary>Registers the video events in VrcEvents.Params so the VM writes the onVideoErrorVideoError symbol.</summary>
		public static void EnsureEventParams()
		{
			if ( s_paramsRegistered ) return;
			s_paramsRegistered = true;
			var p = VrcEvents.Params;
			foreach ( var e in new[] { EvReady, EvStart, EvPlay, EvPause, EvEnd, EvLoop } ) p.TryAdd( e, Array.Empty<string>() );
			p.TryAdd( EvError, new[] { ErrorSymbol } );
		}

		/// <summary>
		/// Sends an Udon event to every VrcUdonHost on this GameObject. Events raised before the hosts ran _start (AutoPlay
		/// at world load) are kept and delivered once they started (dropped after 15 s).
		/// </summary>
		void Send( string evt, params object[] args )
		{
			if ( HostsReady() ) Deliver( evt, args );
			else m_Deferred.Add( (evt, args, Sandbox.RealTime.Now) );
		}

		bool HostsReady()
		{
			var go = GameObject;
			if ( !SboxApi.Alive( go ) ) return true;
			foreach ( var h in go.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) )
				if ( h != null && h.Enabled && !h.Started ) return false;
			return true;
		}

		void FlushDeferred()
		{
			if ( m_Deferred.Count == 0 ) return;
			bool ready = HostsReady();
			if ( !ready && Sandbox.RealTime.Now - m_Deferred[0].t < 15f ) return;
			var list = m_Deferred.ToArray();
			m_Deferred.Clear();
			foreach ( var d in list ) Deliver( d.evt, d.args );
		}

		void Deliver( string evt, object[] args )
		{
			var go = GameObject;
			if ( SboxApi.Alive( go ) )
			{
				foreach ( var h in go.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) )
				{
					if ( h == null || !h.Started ) continue;
					h.Run( evt, args );   // never throws
				}
			}
			try { OnVideoEvent?.Invoke( evt ); }
			catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] video event listener ({evt}): {e.Message}" ); }
		}

		void Warn( string what, Exception e ) => SboxApi.WarnOnce( "video-" + what, $"[VRC2Sbox] video {what}: {e.Message}" );
	}
}
