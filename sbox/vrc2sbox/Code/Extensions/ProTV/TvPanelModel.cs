using System.Collections.Generic;

namespace VRC2Sbox.Extensions.Video.UI
{
	/// <summary>
	/// State and actions of the TV control panel (TvControlPanel.razor only renders this). Seek / volume slider moves are
	/// rate-limited so dragging does not flood the network with the TV's sync events.
	/// </summary>
	public sealed class TvPanelModel
	{
		public readonly TvBackend Tv;
		readonly System.Action m_Close;

		/// <summary>Text typed in the URL box (not part of the render hash: typing must not rebuild the panel).</summary>
		public string UrlText { get; set; } = "";
		/// <summary>0 = none, 1 = playlist, 2 = queue.</summary>
		public int Tab { get; private set; }

		int m_Version;
		string m_Message;
		float m_MessageUntil;
		float m_PendingSeek = -1f, m_LastSeek = -10f;
		float m_PendingVolume = -1f, m_LastVolume = -10f;
		const float SeekInterval = 0.35f, VolumeInterval = 0.15f;

		public TvPanelModel( TvBackend tv, System.Action close )
		{
			Tv = tv;
			m_Close = close;
			if ( tv.Playlist.Count > 0 ) Tab = 1;
		}

		// ------------------------------------------------------------------ display

		public string Header => Tv.Name;
		public bool CanControl => Tv.CanControl;
		public string NowPlaying
		{
			get
			{
				string t = Tv.Title;
				if ( !string.IsNullOrEmpty( t ) ) return t;
				string u = Tv.Url;
				return string.IsNullOrEmpty( u ) ? "Nothing playing" : u;
			}
		}
		public string StatusText
		{
			get
			{
				if ( m_Message != null && SboxApi.RealNow < m_MessageUntil ) return m_Message;
				if ( Tv.Locked && !Tv.CanControl ) return "Locked: only authorized players can change the video.";
				return Tv.Status;
			}
		}
		public string TimeText => Tv.IsLive ? "LIVE" : Format( Tv.Time ) + " / " + Format( Tv.Duration );
		public float SeekMax => System.Math.Max( 1f, Tv.Duration );
		public float SeekValue => m_PendingSeek >= 0f ? m_PendingSeek : UnityEngine.Mathf.Clamp( Tv.Time, 0f, SeekMax );
		public float VolumeValue => m_PendingVolume >= 0f ? m_PendingVolume : UnityEngine.Mathf.Clamp01( Tv.Volume );
		public string PlayIcon => Tv.IsPlaying ? "pause" : "play_arrow";
		public string MuteIcon => Tv.Muted || VolumeValue <= 0.001f ? "volume_off" : VolumeValue < 0.5f ? "volume_down" : "volume_up";
		public IReadOnlyList<TvMediaEntry> Entries => Tab == 1 ? Tv.Playlist : Tab == 2 ? Tv.Queue : System.Array.Empty<TvMediaEntry>();
		public bool HasPlaylist => Tv.Playlist.Count > 0;
		public bool HasQueue => Tv.SupportsQueue;

		/// <summary>Render hash (TvControlPanel.BuildHash): changes once per second while playing and on every state change.</summary>
		public int Hash
		{
			get
			{
				var entries = Entries;
				return System.HashCode.Combine(
					System.HashCode.Combine( m_Version, Tv.IsPlaying, Tv.IsPaused, Tv.IsLoading, Tv.Locked, Tv.Muted, Tv.Loop ),
					System.HashCode.Combine( (int)Tv.Time, (int)Tv.Duration, (int)(VolumeValue * 100f), Tv.Url, Tv.Title, StatusText ),
					System.HashCode.Combine( Tab, entries.Count, entries.Count > 0 ? entries[0].Url : null, CanControl ) );
			}
		}

		public static string Format( float seconds )
		{
			if ( float.IsNaN( seconds ) || float.IsInfinity( seconds ) || seconds < 0f ) seconds = 0f;
			int s = (int)seconds;
			return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
		}

		void Say( string message ) { m_Message = message; m_MessageUntil = SboxApi.RealNow + 4f; m_Version++; }

		bool Allowed()
		{
			if ( Tv.CanControl ) return true;
			Say( "This TV is locked." );
			return false;
		}

		static bool ValidUrl( string url )
		{
			if ( string.IsNullOrWhiteSpace( url ) ) return false;
			url = url.Trim();
			return url.StartsWith( "http://", System.StringComparison.OrdinalIgnoreCase ) || url.StartsWith( "https://", System.StringComparison.OrdinalIgnoreCase )
				|| url.StartsWith( "rtsp://", System.StringComparison.OrdinalIgnoreCase ) || url.StartsWith( "rtmp://", System.StringComparison.OrdinalIgnoreCase );
		}

		// ------------------------------------------------------------------ actions

		public void Submit()
		{
			if ( !ValidUrl( UrlText ) ) { Say( "Enter an http(s) URL." ); return; }
			if ( !Allowed() ) return;
			Tv.PlayUrl( UrlText.Trim(), null );
			UrlText = "";
			Say( "Loading…" );
		}

		public void AddToQueue()
		{
			if ( !ValidUrl( UrlText ) ) { Say( "Enter an http(s) URL." ); return; }
			Tv.Enqueue( UrlText.Trim(), null );
			UrlText = "";
			Tab = 2;
			Say( "Added to the queue." );
		}

		public void TogglePlay()
		{
			if ( Tv.IsPlaying ) Tv.Pause(); else Tv.Play();
			m_Version++;
		}

		public void Stop() { if ( Allowed() ) { Tv.Stop(); m_Version++; } }
		public void Skip() { if ( Allowed() ) { Tv.Skip(); m_Version++; } }
		public void Resync() { Tv.Resync(); Say( "Resynchronizing…" ); }
		public void ToggleMute() { Tv.SetMuted( !Tv.Muted ); m_Version++; }
		public void ToggleLoop() { if ( Allowed() ) { Tv.SetLoop( !Tv.Loop ); m_Version++; } }
		public void ToggleLock()
		{
			if ( !Tv.CanLock ) { Say( "Only the instance master / authorized players can lock this TV." ); return; }
			Tv.SetLocked( !Tv.Locked );
			m_Version++;
		}

		public void OnSeekSlider( float seconds )
		{
			if ( !Tv.CanSeek ) return;
			if ( System.Math.Abs( seconds - Tv.Time ) < 0.75f ) return; // the slider following playback
			m_PendingSeek = seconds;
		}

		public void OnVolumeSlider( float volume ) => m_PendingVolume = UnityEngine.Mathf.Clamp01( volume );

		public void ShowPlaylist() { Tab = Tab == 1 ? 0 : 1; m_Version++; }
		public void ShowQueue() { Tab = Tab == 2 ? 0 : 2; m_Version++; }

		public void PlayEntry( TvMediaEntry e )
		{
			if ( e == null || Tab != 1 || !Allowed() ) return; // queue entries play in order (ProTV's own queue logic)
			Tv.PlayPlaylistEntry( e.Index );
			Say( "Loading " + (e.Title ?? e.Url) + "…" );
		}

		public void RemoveEntry( TvMediaEntry e )
		{
			if ( e == null || Tab != 2 ) return;
			Tv.RemoveQueueEntry( e.Index );
			m_Version++;
		}

		public void Close() => m_Close?.Invoke();

		/// <summary>Called every frame by TvControlSystem while the panel is open.</summary>
		public void Tick()
		{
			float now = SboxApi.RealNow;
			if ( m_PendingSeek >= 0f && now - m_LastSeek >= SeekInterval )
			{
				if ( Allowed() ) Tv.Seek( m_PendingSeek );
				m_PendingSeek = -1f;
				m_LastSeek = now;
			}
			if ( m_PendingVolume >= 0f && now - m_LastVolume >= VolumeInterval )
			{
				Tv.SetVolume( m_PendingVolume );
				if ( Tv.Muted && m_PendingVolume > 0f ) Tv.SetMuted( false );
				m_PendingVolume = -1f;
				m_LastVolume = now;
			}
		}
	}
}
