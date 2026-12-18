using System.Collections.Generic;

// Back-ends of the TV control panel (SPEC §9.11). A back-end drives a TV the way its own UI would, so the package's
// sync, ownership and locking logic keeps running:
//   * ProTV 3.x (ArchiTech.ProTV.TVManager) and 2.x (TVManagerV2): IN_* input variables + parameterless "_Event"s,
//     exactly the Udon-graph-compatible API the ProTV docs describe;
//   * USharpVideo (UdonSharp.Video.USharpVideoPlayer): its public methods (TypeLibrary call for those with parameters);
//   * a raw VRCUnityVideoPlayer / VRCAVProVideoPlayer (VrcVideoPlayerComponent, SPEC §9.9) when no known controller exists.
// Everything goes through the VrcUdonHost (GetProgramVariable / SetProgramVariable / Run), so transpiled UdonSharp
// and Udon VM programs both work.

namespace VRC2Sbox.Extensions.Video.UI
{
	/// <summary>One playlist / queue entry shown by the panel.</summary>
	public sealed class TvMediaEntry
	{
		public int Index;
		public string Title;
		public string Url;
		public string AddedBy;
		public bool Current;
	}

	/// <summary>Udon program seen through its host: variables, events and (UdonSharp only) methods with parameters.</summary>
	public sealed class UdonTarget
	{
		public readonly VrcUdonHost Host;
		public UdonTarget( VrcUdonHost host ) { Host = host; }

		public bool Valid => SboxApi.Alive( Host ) && Host.Program != null;
		public Sandbox.GameObject GameObject => SboxApi.Alive( Host ) ? Host.GameObject : null;
		public UdonSharp.UdonSharpBehaviour UdonSharp => Valid && Host.Program is UdonSharpProgram p ? p.Behaviour : null;

		/// <summary>Short class / program name ("TVManager", "USharpVideoPlayer"…).</summary>
		public string ClassName => ShortName( Host );

		public static string ShortName( VrcUdonHost h )
		{
			if ( !SboxApi.Alive( h ) || h.Program == null ) return null;
			string n = h.Program is UdonSharpProgram p ? SboxApi.TypeName( p.Behaviour ) : h.Program.ProgramName;
			if ( string.IsNullOrEmpty( n ) ) return null;
			int dot = n.LastIndexOf( '.' );
			return dot >= 0 ? n.Substring( dot + 1 ) : n;
		}

		public static string FullName( VrcUdonHost h )
			=> SboxApi.Alive( h ) && h.Program is UdonSharpProgram p ? SboxApi.TypeName( p.Behaviour ) : h?.Program?.ProgramName;

		public object Get( string name )
		{
			if ( !Valid ) return null;
			try { return Host.GetProgramVariable( name ); }
			catch ( System.Exception ) { return null; }
		}

		public void Set( string name, object value ) { if ( Valid ) Host.SetProgramVariable( name, value ); }
		public bool Has( string udonEvent ) => Valid && Host.HasEvent( udonEvent );
		/// <summary>Runs a custom event if the program has it (VrcUdonHost.Run never throws).</summary>
		public bool Send( string udonEvent )
		{
			if ( !Has( udonEvent ) ) return false;
			Host.Run( udonEvent );
			return true;
		}

		public float F( string name, float def = 0f ) => TvValues.ToFloat( Get( name ), def );
		public int I( string name, int def = 0 ) => TvValues.ToInt( Get( name ), def );
		public bool B( string name ) => TvValues.ToBool( Get( name ) );
		public string S( string name ) => TvValues.ToText( Get( name ) );
		public UdonTarget Ref( string name ) => TvValues.ToTarget( Get( name ) );

		/// <summary>Calls a public method (with parameters) of a transpiled UdonSharp class. False for VM programs.</summary>
		public bool TryCall( string method, out object result, params object[] args ) => UdonMethods.TryInvoke( UdonSharp, method, args, out result );
		public bool TryCall( string method, params object[] args ) => TryCall( method, out _, args );
	}

	/// <summary>Lenient conversions of Udon values (boxed enums, VRCUrl, wrappers).</summary>
	public static class TvValues
	{
		public static int ToInt( object v, int def = 0 )
		{
			switch ( v )
			{
				case null: return def;
				case int i: return i;
				case bool b: return b ? 1 : 0;
				case float f: return (int)f;
				case System.Enum e: try { return System.Convert.ToInt32( e ); } catch ( System.Exception ) { return def; }
			}
			try { return System.Convert.ToInt32( v ); } catch ( System.Exception ) { return def; }
		}

		public static float ToFloat( object v, float def = 0f )
		{
			switch ( v )
			{
				case null: return def;
				case float f: return f;
				case double d: return (float)d;
				case int i: return i;
			}
			try { return System.Convert.ToSingle( v ); } catch ( System.Exception ) { return def; }
		}

		public static bool ToBool( object v ) => v switch { bool b => b, int i => i != 0, _ => false };

		public static string ToText( object v ) => v switch
		{
			null => "",
			string s => s,
			VRC.SDKBase.VRCUrl u => u.Get() ?? "",
			_ => v.ToString()
		};

		/// <summary>UdonSharp instance / UdonBehaviour / GameObject → its Udon host.</summary>
		public static UdonTarget ToTarget( object v )
		{
			switch ( v )
			{
				case UdonSharp.UdonSharpBehaviour usb when SboxApi.Alive( usb.__Host ): return new UdonTarget( usb.__Host );
				case VRC.Udon.UdonBehaviour ub when SboxApi.Alive( ub.Host ): return new UdonTarget( ub.Host );
			}
			return null;
		}

		/// <summary>Native video player behind a shim video player / component / GameObject.</summary>
		public static VrcVideoPlayerComponent ToPlayer( object v )
		{
			switch ( v )
			{
				case null: return null;
				case VrcVideoPlayerComponent c: return SboxApi.Alive( c ) ? c : null;
				case UnityEngine.Component uc:
				{
					if ( uc.NativeComponent is VrcVideoPlayerComponent n && SboxApi.Alive( n ) ) return n;
					var go = uc.__NativeGameObject;
					return SboxApi.Alive( go ) ? SboxApi.GetComponent<VrcVideoPlayerComponent>( go ) : null;
				}
				case UnityEngine.GameObject g: return SboxApi.Alive( g.Native ) ? SboxApi.GetComponent<VrcVideoPlayerComponent>( g.Native ) : null;
			}
			return null;
		}

		public static T[] Array<T>( object v ) => VrcConvert.ToArray<T>( v ) ?? System.Array.Empty<T>();
	}

	/// <summary>Calls methods with parameters on transpiled UdonSharp classes (the generated partial only exposes
	/// parameterless methods as events).</summary>
	public static class UdonMethods
	{
		// s&box API: verify — TypeLibrary.GetType( System.Type ).Methods, MethodDescription.Name / IsStatic / Invoke( target, args )
		public static bool TryInvoke( object target, string name, object[] args, out object result )
		{
			result = null;
			if ( target == null || string.IsNullOrEmpty( name ) ) return false;
			Sandbox.TypeDescription td;
			try { td = Sandbox.TypeLibrary.GetType( target.GetType() ); }
			catch ( System.Exception ) { return false; }
			var methods = td?.Methods;
			if ( methods == null ) return false;
			foreach ( var m in methods )
			{
				if ( m == null || m.IsStatic || m.Name != name ) continue;
				try
				{
					result = m.Invoke( target, args ?? System.Array.Empty<object>() );
					return true;
				}
				catch ( System.Exception ) { /* other overload / argument mismatch: try the next one */ }
			}
			return false;
		}
	}

	/// <summary>A TV as seen by the control panel.</summary>
	public abstract class TvBackend
	{
		static readonly TvMediaEntry[] s_none = System.Array.Empty<TvMediaEntry>();

		/// <summary>"ProTV 3", "ProTV 2", "USharpVideo", "Video player".</summary>
		public abstract string Kind { get; }
		/// <summary>Object of the controller (TVManager, USharpVideoPlayer or the raw player).</summary>
		public abstract Sandbox.GameObject Root { get; }
		public virtual string Name => SboxApi.Alive( Root ) ? Root.Name : Kind;
		public virtual bool IsValid => SboxApi.Alive( Root );

		// ---- state
		public abstract string Url { get; }
		public virtual string Title => null;
		public abstract bool IsPlaying { get; }
		public abstract bool IsPaused { get; }
		public virtual bool IsLoading => false;
		public virtual bool IsLive => false;
		public abstract float Time { get; }
		public abstract float Duration { get; }
		public abstract float Volume { get; }
		public abstract bool Muted { get; }
		public virtual bool Loop => false;
		public virtual bool Locked => false;
		/// <summary>The local player may change what plays (lock / master-only rules of the TV).</summary>
		public virtual bool CanControl => true;
		/// <summary>The local player may lock / unlock the TV.</summary>
		public virtual bool CanLock => false;
		/// <summary>Status line (errors, loading…), null = none.</summary>
		public virtual string Status => null;
		public virtual bool CanSeek => !IsLive && Duration > 0f;

		public virtual bool SupportsLoop => false;
		public virtual bool SupportsLock => false;
		public virtual bool SupportsSkip => false;
		public virtual bool SupportsResync => false;
		public virtual bool SupportsQueue => false;

		// ---- actions
		public abstract void PlayUrl( string url, string title );
		public abstract void Play();
		public abstract void Pause();
		public abstract void Stop();
		/// <summary>Seek to an absolute time in seconds.</summary>
		public abstract void Seek( float seconds );
		public abstract void SetVolume( float volume01 );
		public abstract void SetMuted( bool muted );
		public virtual void SetLoop( bool loop ) { }
		public virtual void SetLocked( bool locked ) { }
		public virtual void Skip() { }
		public virtual void Resync() { }

		// ---- lists
		public virtual IReadOnlyList<TvMediaEntry> Playlist => s_none;
		public virtual void PlayPlaylistEntry( int index ) { }
		public virtual IReadOnlyList<TvMediaEntry> Queue => s_none;
		public virtual void Enqueue( string url, string title ) => PlayUrl( url, title );
		public virtual void RemoveQueueEntry( int index ) { }

		/// <summary>Native player currently showing this TV's video (texture source), or null.</summary>
		public virtual VrcVideoPlayerComponent ActivePlayer => null;

		protected static VRC.SDKBase.VRCUrl MakeUrl( string url ) => new VRC.SDKBase.VRCUrl( (url ?? "").Trim() );
		protected static bool IsMaster => VrcNet.LocalPlayer?.isMaster ?? true;
		protected static void TakeOwnership( Sandbox.GameObject go )
		{
			var local = VrcNet.LocalPlayer;
			if ( local != null && SboxApi.Alive( go ) && !VRC.SDKBase.Networking.IsOwner( local, UnityEngine.GameObject.Wrap( go ) ) )
				VrcNet.SetOwner( local, go );
		}
	}

	// ======================================================================== ProTV 3.x

	/// <summary>ProTV 3.x <c>ArchiTech.ProTV.TVManager</c>.</summary>
	public sealed class ProTv3Backend : TvBackend
	{
		// TVPlayState: WAITING, STOPPED, PLAYING, PAUSED — TVErrorState: NONE, RETRY, BLOCKED, FAILED
		const int PLAYING = 2, PAUSED = 3;
		public readonly UdonTarget Tv;
		public ProTv3Backend( UdonTarget tv ) { Tv = tv; }

		public override string Kind => "ProTV";
		public override Sandbox.GameObject Root => Tv.GameObject;
		public override bool IsValid => Tv.Valid;

		public override string Url => Tv.S( "url" );
		public override string Title => Tv.S( "title" );
		public override bool IsPlaying => Tv.I( "state" ) == PLAYING;
		public override bool IsPaused => Tv.I( "state" ) == PAUSED;
		public override bool IsLoading => Tv.B( "loading" ) || Tv.B( "waitingForMediaRefresh" );
		public override bool IsLive => Tv.B( "isLive" );
		public override float Time => Tv.F( "currentTime" );
		public override float Duration { get { float e = Tv.F( "endTime" ); return e > 0f && !float.IsInfinity( e ) ? e : Tv.F( "videoDuration" ); } }
		public override float Volume => Tv.F( "volume", 0.5f );
		public override bool Muted => Tv.B( "mute" );
		public override bool Loop => Tv.I( "loop" ) != 0;
		public override bool Locked => Tv.B( "locked" );
		public override bool CanControl
		{
			get
			{
				if ( Tv.TryCall( "_IsAuthorized", out var r ) && r is bool ok ) return ok;
				return !Locked || IsMaster;
			}
		}
		public override bool CanLock
		{
			get
			{
				if ( Tv.TryCall( "_IsSuperAuthorized", out var r ) && r is bool ok ) return ok;
				return IsMaster;
			}
		}
		public override string Status
		{
			get
			{
				switch ( Tv.I( "errorState" ) )
				{
					case 1: return "Retrying…";
					case 2: return "URL blocked (domain whitelist)";
					case 3: return "Failed to load the media";
				}
				return IsLoading ? "Loading…" : null;
			}
		}
		public override bool SupportsLoop => true;
		public override bool SupportsLock => true;
		public override bool SupportsSkip => true;
		public override bool SupportsResync => true;

		void Own()
		{
			// ProTV syncs through the TVManager object and its TVManagerData (syncData).
			TakeOwnership( Tv.GameObject );
			var data = Tv.Ref( "syncData" );
			if ( data != null ) TakeOwnership( data.GameObject );
		}

		public override void PlayUrl( string url, string title )
		{
			Tv.Set( "IN_MAINURL", MakeUrl( url ) );
			Tv.Set( "IN_ALTURL", VRC.SDKBase.VRCUrl.Empty );
			Tv.Set( "IN_TITLE", title ?? "" );
			Tv.Send( "_ChangeMedia" );
		}
		public override void Play() => Tv.Send( "_Play" );
		public override void Pause() => Tv.Send( "_Pause" );
		public override void Stop() => Tv.Send( "_Stop" );
		public override void Seek( float seconds )
		{
			if ( CanControl ) Own();
			Tv.Set( "IN_SEEK", seconds );
			Tv.Send( "_ChangeSeekTime" );
		}
		public override void SetVolume( float v )
		{
			Tv.Set( "IN_VOLUME", UnityEngine.Mathf.Clamp01( v ) );
			Tv.Send( "_ChangeVolume" );
		}
		public override void SetMuted( bool m ) => Tv.Send( m ? "_Mute" : "_UnMute" );
		public override void SetLoop( bool loop ) => Tv.Send( loop ? "_LoopStart" : "_LoopStop" );
		public override void SetLocked( bool locked ) => Tv.Send( locked ? "_Lock" : "_UnLock" );
		public override void Skip() => Tv.Send( "_Skip" );
		public override void Resync() => Tv.Send( "_ReSync" );

		public override VrcVideoPlayerComponent ActivePlayer
		{
			get
			{
				var mgr = Tv.Ref( "activeManager" ) ?? Tv.Ref( "nextManager" );
				return mgr != null ? TvValues.ToPlayer( mgr.Get( "videoPlayer" ) ) : null;
			}
		}

		// ---- plugins (Playlist / Queue whose "tv" field is this TVManager)
		UdonTarget m_Queue, m_Playlist;
		float m_NextPluginScan;

		void ScanPlugins()
		{
			if ( SboxApi.Now < m_NextPluginScan ) return;
			m_NextPluginScan = SboxApi.Now + 3f;
			m_Queue = m_Playlist = null;
			foreach ( var h in VrcUdonHost.All )
			{
				var n = UdonTarget.ShortName( h );
				if ( n != "Queue" && n != "Playlist" ) continue;
				var t = new UdonTarget( h );
				var tv = t.Ref( "tv" );
				if ( tv == null || tv.Host != Tv.Host ) continue;
				if ( n == "Queue" ) m_Queue ??= t; else m_Playlist ??= t;
			}
		}

		public override bool SupportsQueue { get { ScanPlugins(); return m_Queue != null; } }

		public override IReadOnlyList<TvMediaEntry> Playlist
		{
			get
			{
				ScanPlugins();
				if ( m_Playlist == null ) return base.Playlist;
				var urls = TvValues.Array<VRC.SDKBase.VRCUrl>( m_Playlist.Get( "mainUrls" ) );
				var titles = TvValues.Array<string>( m_Playlist.Get( "titles" ) );
				string cur = Url;
				var list = new List<TvMediaEntry>( urls.Length );
				for ( int i = 0; i < urls.Length; i++ )
				{
					string u = urls[i]?.Get() ?? "";
					list.Add( new TvMediaEntry { Index = i, Url = u, Title = i < titles.Length && !string.IsNullOrEmpty( titles[i] ) ? titles[i] : u, Current = u.Length > 0 && u == cur } );
				}
				return list;
			}
		}

		public override void PlayPlaylistEntry( int index )
		{
			ScanPlugins();
			if ( m_Playlist == null ) return;
			m_Playlist.Set( "IN_INDEX", index );
			m_Playlist.Send( "SwitchEntry" );
		}

		public override IReadOnlyList<TvMediaEntry> Queue
		{
			get
			{
				ScanPlugins();
				if ( m_Queue == null ) return base.Queue;
				int n = m_Queue.I( "currentQueueLength" );
				var urls = TvValues.Array<VRC.SDKBase.VRCUrl>( m_Queue.Get( "mainUrls" ) );
				var titles = TvValues.Array<string>( m_Queue.Get( "titles" ) );
				var by = TvValues.Array<string>( m_Queue.Get( "addedBy" ) );
				n = System.Math.Min( n, urls.Length );
				var list = new List<TvMediaEntry>( n );
				for ( int i = 0; i < n; i++ )
				{
					string u = urls[i]?.Get() ?? "";
					list.Add( new TvMediaEntry
					{
						Index = i, Url = u, Title = i < titles.Length && !string.IsNullOrEmpty( titles[i] ) ? titles[i] : u,
						AddedBy = i < by.Length ? by[i] : null, Current = i == 0 && IsPlaying
					} );
				}
				return list;
			}
		}

		public override void Enqueue( string url, string title )
		{
			ScanPlugins();
			if ( m_Queue == null ) { PlayUrl( url, title ); return; }
			m_Queue.Set( "IN_MAINURL", MakeUrl( url ) );
			m_Queue.Set( "IN_ALTURL", VRC.SDKBase.VRCUrl.Empty );
			m_Queue.Set( "IN_TITLE", title ?? "" );
			m_Queue.Send( "_AddEntry" );
		}

		public override void RemoveQueueEntry( int index )
		{
			ScanPlugins();
			if ( m_Queue == null ) return;
			m_Queue.Set( "IN_INDEX", index );
			m_Queue.Send( "_RemoveEntry" );
		}
	}

	// ======================================================================== ProTV 2.x

	/// <summary>ProTV 2.x <c>ArchiTech.TVManagerV2</c>.</summary>
	public sealed class ProTv2Backend : TvBackend
	{
		const int PLAYING = 1, PAUSED = 2; // WAITING -1, STOPPED 0
		public readonly UdonTarget Tv;
		public ProTv2Backend( UdonTarget tv ) { Tv = tv; }

		public override string Kind => "ProTV 2";
		public override Sandbox.GameObject Root => Tv.GameObject;
		public override bool IsValid => Tv.Valid;
		public override string Url => Tv.S( "url" );
		public override bool IsPlaying => Tv.I( "state", -1 ) == PLAYING;
		public override bool IsPaused => Tv.I( "state", -1 ) == PAUSED;
		public override bool IsLoading => Tv.B( "loading" );
		public override bool IsLive => Tv.B( "isLive" );
		public override float Time => Tv.F( "currentTime" );
		public override float Duration { get { float e = Tv.F( "endTime" ); return e > 0f && !float.IsInfinity( e ) ? e : Tv.F( "videoDuration" ); } }
		public override float Volume => Tv.F( "volume", 0.5f );
		public override bool Muted => Tv.B( "mute" );
		public override bool Loop => Tv.I( "loop" ) != 0;
		public override bool Locked => Tv.B( "locked" );
		public override bool CanControl
		{
			get
			{
				if ( Tv.TryCall( "_CanTakeControl", out var r ) && r is bool ok ) return ok;
				return !Locked || IsMaster;
			}
		}
		public override bool CanLock => IsMaster;
		public override string Status => IsLoading ? "Loading…" : null;
		public override bool SupportsLoop => Tv.Has( "_ToggleLoop" );
		public override bool SupportsLock => true;
		public override bool SupportsSkip => true;
		public override bool SupportsResync => true;

		public override void PlayUrl( string url, string title )
		{
			Tv.Set( "IN_URL", MakeUrl( url ) );
			Tv.Set( "IN_ALT", VRC.SDKBase.VRCUrl.Empty );
			Tv.Send( "_ChangeMedia" );
		}
		public override void Play() => Tv.Send( "_Play" );
		public override void Pause() => Tv.Send( "_Pause" );
		public override void Stop() => Tv.Send( "_Stop" );
		public override void Seek( float seconds )
		{
			if ( CanControl ) TakeOwnership( Tv.GameObject );
			Tv.Set( "IN_SEEK", seconds );
			Tv.Send( "_ChangeSeekTime" );
		}
		public override void SetVolume( float v ) { Tv.Set( "IN_VOLUME", UnityEngine.Mathf.Clamp01( v ) ); Tv.Send( "_ChangeVolume" ); }
		public override void SetMuted( bool m ) => Tv.Send( m ? "_Mute" : "_UnMute" );
		public override void SetLoop( bool loop ) { if ( loop != Loop ) Tv.Send( "_ToggleLoop" ); }
		public override void SetLocked( bool locked ) => Tv.Send( locked ? "_Lock" : "_UnLock" );
		public override void Skip() => Tv.Send( "_Skip" );
		public override void Resync() => Tv.Send( "_ReSync" );

		public override VrcVideoPlayerComponent ActivePlayer
		{
			get
			{
				// 2.x: videoManagers[videoPlayer].videoPlayer
				var managers = TvValues.Array<object>( Tv.Get( "videoManagers" ) );
				int i = Tv.I( "videoPlayer", -1 );
				if ( i < 0 || i >= managers.Length ) return null;
				var mgr = TvValues.ToTarget( managers[i] );
				return mgr != null ? TvValues.ToPlayer( mgr.Get( "videoPlayer" ) ) : null;
			}
		}

		// Playlist plugin (2.x): urls / titles; entries are played through the TV directly.
		UdonTarget m_Playlist;
		float m_NextScan;
		public override IReadOnlyList<TvMediaEntry> Playlist
		{
			get
			{
				if ( SboxApi.Now >= m_NextScan )
				{
					m_NextScan = SboxApi.Now + 3f;
					m_Playlist = null;
					foreach ( var h in VrcUdonHost.All )
					{
						if ( UdonTarget.ShortName( h ) != "Playlist" ) continue;
						var t = new UdonTarget( h );
						if ( t.Ref( "tv" )?.Host == Tv.Host ) { m_Playlist = t; break; }
					}
				}
				if ( m_Playlist == null ) return base.Playlist;
				var urls = TvValues.Array<VRC.SDKBase.VRCUrl>( m_Playlist.Get( "urls" ) );
				var titles = TvValues.Array<string>( m_Playlist.Get( "titles" ) );
				string cur = Url;
				var list = new List<TvMediaEntry>( urls.Length );
				for ( int i = 0; i < urls.Length; i++ )
				{
					string u = urls[i]?.Get() ?? "";
					list.Add( new TvMediaEntry { Index = i, Url = u, Title = i < titles.Length && !string.IsNullOrEmpty( titles[i] ) ? titles[i] : u, Current = u.Length > 0 && u == cur } );
				}
				return list;
			}
		}
		public override void PlayPlaylistEntry( int index )
		{
			var e = Playlist;
			if ( index >= 0 && index < e.Count ) PlayUrl( e[index].Url, e[index].Title );
		}
	}

	// ======================================================================== USharpVideo

	/// <summary>MerlinVR's USharpVideo (<c>UdonSharp.Video.USharpVideoPlayer</c>).</summary>
	public sealed class USharpVideoBackend : TvBackend
	{
		public readonly UdonTarget Player;
		public USharpVideoBackend( UdonTarget player ) { Player = player; }

		public override string Kind => "USharpVideo";
		public override Sandbox.GameObject Root => Player.GameObject;
		public override bool IsValid => Player.Valid;

		UdonTarget Manager => Player.Ref( "_videoPlayerManager" );
		public override VrcVideoPlayerComponent ActivePlayer
		{
			get
			{
				var m = Manager;
				if ( m == null ) return null;
				// VideoPlayerManager.unityVideoPlayer / avProPlayer, chosen by USharpVideoPlayer.currentPlayerMode
				bool avpro = Player.I( "_localPlayerMode" ) == 1;
				var p = TvValues.ToPlayer( m.Get( avpro ? "avProPlayer" : "unityVideoPlayer" ) );
				return p ?? TvValues.ToPlayer( m.Get( avpro ? "unityVideoPlayer" : "avProPlayer" ) );
			}
		}

		public override string Url => Player.S( "_syncedURL" );
		public override bool IsPlaying { get { var p = ActivePlayer; return p != null ? p.IsPlaying : Player.B( "_ownerPlaying" ) && !Player.B( "_locallyPaused" ); } }
		public override bool IsPaused => Player.B( "_locallyPaused" ) || (ActivePlayer?.IsPaused ?? false);
		public override bool IsLoading => Player.B( "_loadingVideo" );
		public override bool IsLive => Player.I( "currentPlayerMode" ) == 1 && Duration <= 0f;
		public override float Time => ActivePlayer?.Time ?? 0f;
		public override float Duration { get { float d = ActivePlayer?.Duration ?? 0f; return float.IsInfinity( d ) || d == float.MaxValue ? 0f : d; } }
		public override float Volume
		{
			get
			{
				if ( Player.TryCall( "GetVolume", out var r ) ) return TvValues.ToFloat( r, 0.5f );
				return ActivePlayer?.Volume ?? 0.5f;
			}
		}
		public override bool Muted
		{
			get
			{
				if ( Player.TryCall( "IsMuted", out var r ) ) return TvValues.ToBool( r );
				return ActivePlayer?.Muted ?? false;
			}
		}
		public override bool Loop => Player.B( "_localLoopVideo" ) || Player.B( "_loopVideo" );
		public override bool Locked => Player.B( "_isMasterOnly" );
		public override bool CanControl
		{
			get
			{
				if ( Player.TryCall( "CanControlVideoPlayer", out var r ) && r is bool ok ) return ok;
				return !Locked || IsMaster;
			}
		}
		public override bool CanLock
		{
			get
			{
				if ( Player.TryCall( "IsPrivilegedUser", out var r, VrcNet.LocalPlayer ) && r is bool ok ) return ok;
				return IsMaster;
			}
		}
		public override bool CanSeek => base.CanSeek && Player.B( "allowSeeking" );
		public override bool SupportsLoop => true;
		public override bool SupportsLock => true;
		public override bool SupportsSkip => Player.Has( "PlayNextVideoFromPlaylist" );
		public override bool SupportsResync => true;

		void Own() { if ( CanControl ) Player.Send( "TakeOwnership" ); }

		public override void PlayUrl( string url, string title )
		{
			if ( Player.TryCall( "PlayVideo", MakeUrl( url ) ) ) return;
			// VM program (no method call): go through a control handler's URL field, as its UI does.
			foreach ( var h in VrcUdonHost.All )
			{
				if ( UdonTarget.ShortName( h ) != "VideoControlHandler" ) continue;
				var t = new UdonTarget( h );
				if ( t.Ref( "targetVideoPlayer" )?.Host != Player.Host ) continue;
				if ( t.Get( "urlField" ) is VRC.SDK3.Components.VRCUrlInputField f )
				{
					f.SetUrl( MakeUrl( url ) );
					t.Send( "OnURLInput" );
					return;
				}
			}
			SboxApi.WarnOnce( "usv-play", "USharpVideo: PlayVideo(VRCUrl) is not reachable on this player (Udon VM program without a URL field)." );
		}
		public override void Play() { Own(); if ( !Player.TryCall( "SetPaused", false ) ) Player.Send( "OnPlayButtonPress" ); }
		public override void Pause() { Own(); Player.TryCall( "SetPaused", true ); }
		public override void Stop() { Own(); Player.Send( "StopVideo" ); }
		public override void Seek( float seconds )
		{
			float d = Duration;
			if ( d <= 0f ) return;
			Own();
			Player.TryCall( "SeekTo", UnityEngine.Mathf.Clamp01( seconds / d ) );
		}
		public override void SetVolume( float v )
		{
			if ( !Player.TryCall( "SetVolume", UnityEngine.Mathf.Clamp01( v ) ) && ActivePlayer is { } p ) p.Volume = UnityEngine.Mathf.Clamp01( v );
		}
		public override void SetMuted( bool m )
		{
			if ( !Player.TryCall( "SetMuted", m ) && ActivePlayer is { } p ) p.Muted = m;
		}
		public override void SetLoop( bool loop ) { Own(); Player.TryCall( "SetLooping", loop ); }
		public override void SetLocked( bool locked ) => Player.TryCall( "SetLocked", locked );
		public override void Skip() { Own(); Player.Send( "PlayNextVideoFromPlaylist" ); }
		public override void Resync() => Player.Send( "ForceSyncVideo" );

		public override IReadOnlyList<TvMediaEntry> Playlist
		{
			get
			{
				var urls = TvValues.Array<VRC.SDKBase.VRCUrl>( Player.Get( "playlist" ) );
				string cur = Url;
				var list = new List<TvMediaEntry>( urls.Length );
				for ( int i = 0; i < urls.Length; i++ )
				{
					string u = urls[i]?.Get() ?? "";
					list.Add( new TvMediaEntry { Index = i, Url = u, Title = u, Current = u.Length > 0 && u == cur } );
				}
				return list;
			}
		}
		public override void PlayPlaylistEntry( int index )
		{
			var e = Playlist;
			if ( index >= 0 && index < e.Count ) PlayUrl( e[index].Url, null );
		}
	}

	// ======================================================================== raw VRChat player

	/// <summary>A VRCUnityVideoPlayer / VRCAVProVideoPlayer without a known controller: local control only
	/// (like calling the player from a script; nothing is synced).</summary>
	public sealed class RawPlayerBackend : TvBackend
	{
		public readonly VrcVideoPlayerComponent Player;
		public RawPlayerBackend( VrcVideoPlayerComponent player ) { Player = player; }

		public override string Kind => "Video player";
		public override Sandbox.GameObject Root => SboxApi.Alive( Player ) ? Player.GameObject : null;
		public override bool IsValid => SboxApi.Alive( Player );
		public override string Url => Player.CurrentUrl ?? "";
		public override bool IsPlaying => Player.IsPlaying;
		public override bool IsPaused => Player.IsPaused;
		public override bool IsLoading => !string.IsNullOrEmpty( Player.CurrentUrl ) && !Player.IsReady;
		public override float Time => Player.Time;
		public override float Duration { get { float d = Player.Duration; return float.IsInfinity( d ) || d == float.MaxValue ? 0f : d; } }
		public override bool IsLive => Player.IsReady && Duration <= 0f;
		public override float Volume => Player.Volume;
		public override bool Muted => Player.Muted;
		public override bool Loop => Player.Loop;
		public override string Status => "Local control (no synced controller found)";
		public override bool SupportsLoop => true;

		public override void PlayUrl( string url, string title ) => Player.PlayUrl( (url ?? "").Trim() );
		public override void Play() => Player.Play();
		public override void Pause() => Player.Pause();
		public override void Stop() => Player.Stop();
		public override void Seek( float seconds ) => Player.Seek( seconds );
		public override void SetVolume( float v ) => Player.Volume = UnityEngine.Mathf.Clamp01( v );
		public override void SetMuted( bool m ) => Player.Muted = m;
		public override void SetLoop( bool loop ) => Player.Loop = loop;
		public override VrcVideoPlayerComponent ActivePlayer => SboxApi.Alive( Player ) ? Player : null;
	}
}
