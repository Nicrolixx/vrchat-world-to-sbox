using System.Collections.Generic;

namespace VRC2Sbox
{
	/// <summary>Equivalent of VRC_Pickup (properties = §3 JSON keys in PascalCase; Proximity in meters).</summary>
	public sealed class VrcPickupComponent : Sandbox.Component, IVrcNetComponent
	{
		public static readonly List<VrcPickupComponent> All = new();

		/// <summary>"AutoDetect" | "Yes" | "No".</summary>
		[Property] public string AutoHold { get; set; } = "AutoDetect";
		[Property] public bool Pickupable { get; set; } = true;
		[Property] public string InteractionText { get; set; } = "";
		[Property] public string UseText { get; set; } = "";
		[Property] public bool DisallowTheft { get; set; }
		/// <summary>Meters.</summary>
		[Property] public float Proximity { get; set; } = 2f;
		[Property] public float ThrowVelocityBoostScale { get; set; } = 1f;
		[Property] public bool AllowManipulationWhenEquipped { get; set; }

		/// <summary>playerId of the holder, -1 if free.</summary>
		public int HolderPlayerId { get; private set; } = -1;
		public bool IsHeld => HolderPlayerId >= 0;
		/// <summary>Held by the local player.</summary>
		public bool HeldLocally { get; internal set; }

		bool m_SavedMotion = true;
		bool m_Holding;

		protected override void OnAwake() { if ( !All.Contains( this ) ) All.Add( this ); }
		protected override void OnDestroy() { All.Remove( this ); }

		Sandbox.Rigidbody Body => SboxApi.GetComponent<Sandbox.Rigidbody>( GameObject );

		internal void __BeginHold()
		{
			var rb = Body;
			if ( rb != null && !m_Holding )
			{
				m_SavedMotion = rb.MotionEnabled;
				rb.MotionEnabled = false;
			}
			m_Holding = true;
		}

		internal void __EndHold( global::Vector3 throwVelocity )
		{
			var rb = Body;
			if ( rb != null && m_Holding )
			{
				var sync = SboxApi.GetComponent<VrcObjectSyncComponent>( GameObject );
				bool kinematic = sync != null ? sync.Kinematic : !m_SavedMotion;
				rb.MotionEnabled = !kinematic;
				if ( !kinematic ) rb.Velocity = throwVelocity * ThrowVelocityBoostScale;
			}
			m_Holding = false;
		}

		/// <summary>Holder change (network or local).</summary>
		internal void __SetHolder( int playerId )
		{
			HolderPlayerId = playerId;
			if ( playerId >= 0 && playerId != VrcNet.LocalPlayerId && HeldLocally )
			{
				// Stolen: the local VrcInteractor will detect the change and drop it.
			}
			// Held by a remote player: local physics is suspended (the position comes from VRCObjectSync).
			if ( playerId >= 0 && playerId != VrcNet.LocalPlayerId ) __BeginHold();
			else if ( playerId < 0 && !HeldLocally && m_Holding ) __EndHold( global::Vector3.Zero );
		}

		public VRC.SDKBase.VRCPlayerApi CurrentPlayer => HolderPlayerId >= 0 ? VrcNet.GetPlayer( HolderPlayerId ) : null;

		public void Drop()
		{
			if ( HeldLocally ) VrcInteractor.Local?.DropHeld();
		}
		public void Drop( VRC.SDKBase.VRCPlayerApi player )
		{
			if ( player != null && player.isLocal ) Drop();
		}
	}

	/// <summary>Equivalent of VRCObjectSync: the owner broadcasts the transform (10 Hz), others interpolate.</summary>
	public sealed class VrcObjectSyncComponent : Sandbox.Component, IVrcNetComponent
	{
		public static readonly List<VrcObjectSyncComponent> All = new();

		[Property] public bool AllowCollisionOwnershipTransfer { get; set; }
		[Property] public float SendRate { get; set; } = 10f;

		public bool Kinematic { get; private set; }
		public bool UseGravity { get; private set; } = true;

		global::Vector3 m_StartLocalPos;
		global::Rotation m_StartLocalRot;
		global::Vector3 m_TargetPos, m_LastSentPos;
		global::Rotation m_TargetRot, m_LastSentRot;
		bool m_HasTarget;
		float m_NextSend, m_LastSendTime;
		bool m_Discontinuity;
		bool m_WasOwner;

		Sandbox.Rigidbody Body => SboxApi.GetComponent<Sandbox.Rigidbody>( GameObject );

		protected override void OnAwake() { if ( !All.Contains( this ) ) All.Add( this ); }
		protected override void OnDestroy() { All.Remove( this ); }

		protected override void OnStart()
		{
			m_StartLocalPos = LocalPosition;
			m_StartLocalRot = LocalRotation;
			var rb = Body;
			if ( rb != null ) { Kinematic = !rb.MotionEnabled; UseGravity = rb.Gravity; }
		}

		protected override void OnUpdate()
		{
			bool owner = VrcNet.IsLocalOwner( GameObject );
			var rb = Body;
			var pickup = SboxApi.GetComponent<VrcPickupComponent>( GameObject );
			bool heldRemotely = pickup != null && pickup.IsHeld && !pickup.HeldLocally;

			if ( owner )
			{
				if ( !m_WasOwner && rb != null && !(pickup != null && pickup.HeldLocally) ) { rb.MotionEnabled = !Kinematic; rb.Gravity = UseGravity; }
				m_WasOwner = true;
				m_HasTarget = false;
				if ( SboxApi.Now >= m_NextSend )
				{
					m_NextSend = SboxApi.Now + 1f / System.Math.Max( 1f, SendRate );
					bool moved = (WorldPosition - m_LastSentPos).Length > 0.05f || SboxApi.AngleBetween( m_LastSentRot, WorldRotation ) > 0.5f;
					if ( moved || m_Discontinuity || SboxApi.Now - m_LastSendTime > 1f ) __SendNow( m_Discontinuity );
				}
				return;
			}

			m_WasOwner = false;
			if ( rb != null && rb.MotionEnabled ) rb.MotionEnabled = false;
			if ( !m_HasTarget ) return;
			float t = 1f - (float)System.Math.Exp( -SboxApi.Delta * 15f );
			WorldPosition = global::Vector3.Lerp( WorldPosition, m_TargetPos, t );
			WorldRotation = global::Rotation.Slerp( WorldRotation, m_TargetRot, t );
		}

		internal void __SendNow( bool snap )
		{
			var rb = Body;
			m_LastSentPos = WorldPosition;
			m_LastSentRot = WorldRotation;
			m_LastSendTime = SboxApi.Now;
			m_Discontinuity = false;
			VrcNet.SendTransform( this, WorldPosition, WorldRotation, rb != null ? rb.Velocity : global::Vector3.Zero, rb != null ? rb.AngularVelocity : global::Vector3.Zero, snap );
		}

		internal void __ReceiveTransform( global::Vector3 pos, global::Rotation rot, global::Vector3 vel, global::Vector3 angVel, bool snap )
		{
			if ( VrcNet.IsLocalOwner( GameObject ) ) return;
			m_TargetPos = pos;
			m_TargetRot = rot;
			if ( snap || !m_HasTarget )
			{
				WorldPosition = pos;
				WorldRotation = rot;
			}
			m_HasTarget = true;
		}

		// ---- VRCObjectSync API ----
		public void SetKinematic( bool value )
		{
			Kinematic = value;
			var rb = Body;
			if ( rb != null && VrcNet.IsLocalOwner( GameObject ) ) rb.MotionEnabled = !value;
		}
		public void SetGravity( bool value )
		{
			UseGravity = value;
			var rb = Body;
			if ( rb != null ) rb.Gravity = value;
		}
		public void FlagDiscontinuity() => m_Discontinuity = true;
		public void Respawn()
		{
			if ( !VrcNet.IsLocalOwner( GameObject ) ) return;
			LocalPosition = m_StartLocalPos;
			LocalRotation = m_StartLocalRot;
			var rb = Body;
			if ( rb != null ) { rb.Velocity = global::Vector3.Zero; rb.AngularVelocity = global::Vector3.Zero; }
			m_Discontinuity = true;
		}
	}

	/// <summary>Equivalent of VRCStation.</summary>
	public sealed class VrcStationComponent : Sandbox.Component, IVrcNetComponent
	{
		public static readonly List<VrcStationComponent> All = new();

		[Property] public bool SeatedPose { get; set; } = true;
		[Property] public bool DisableStationExit { get; set; }
		[Property] public bool CanUseStationFromStation { get; set; } = true;
		[Property] public Sandbox.GameObject EntryTransform { get; set; }
		[Property] public Sandbox.GameObject ExitTransform { get; set; }
		/// <summary>"Mobile" | "Immobilize" | "ImmobilizeForVehicle".</summary>
		[Property] public string PlayerMobility { get; set; } = "Immobilize";

		public int SeatedPlayerId { get; private set; } = -1;

		protected override void OnAwake() { if ( !All.Contains( this ) ) All.Add( this ); }
		protected override void OnDestroy()
		{
			if ( SeatedPlayerId >= 0 && SeatedPlayerId == VrcNet.LocalPlayerId ) VrcPlayer.Local?.StandUp( this );
			All.Remove( this );
		}

		public VRC.SDKBase.VRCPlayerApi SeatedPlayer => SeatedPlayerId >= 0 ? VrcNet.GetPlayer( SeatedPlayerId ) : null;

		public void UseStation( VRC.SDKBase.VRCPlayerApi player )
		{
			if ( player == null || !player.isLocal ) return; // VRChat: only the local player can seat themselves
			if ( SeatedPlayerId >= 0 && SeatedPlayerId != player.playerId ) return;
			var cur = VrcPlayer.Local?.CurrentStation;
			if ( cur != null && cur != this && !CanUseStationFromStation ) return;
			VrcNet.SendStation( this, player.playerId, true );
		}

		public void ExitStation( VRC.SDKBase.VRCPlayerApi player )
		{
			if ( player == null || !player.isLocal || SeatedPlayerId != player.playerId ) return;
			VrcNet.SendStation( this, player.playerId, false );
		}

		internal void ExitLocal()
		{
			var local = VrcNet.LocalPlayer;
			if ( local != null && SeatedPlayerId == local.playerId ) VrcNet.SendStation( this, local.playerId, false );
			else VrcPlayer.Local?.StandUp( this );
		}

		/// <summary>Applies an occupant change (all peers).</summary>
		internal void __SetSeated( int playerId, bool enter )
		{
			var player = VrcNet.GetPlayer( playerId );
			if ( enter )
			{
				if ( SeatedPlayerId == playerId ) return;
				SeatedPlayerId = playerId;
				if ( playerId == VrcNet.LocalPlayerId ) VrcPlayer.Local?.SeatIn( this );
				if ( player != null ) Fire( VrcEvents.OnStationEntered, player );
			}
			else
			{
				if ( SeatedPlayerId != playerId && playerId >= 0 ) return;
				int old = SeatedPlayerId;
				SeatedPlayerId = -1;
				if ( old >= 0 && old == VrcNet.LocalPlayerId ) VrcPlayer.Local?.StandUp( this );
				var p = player ?? VrcNet.GetPlayer( old );
				if ( p != null ) Fire( VrcEvents.OnStationExited, p );
			}
		}

		void Fire( string evt, VRC.SDKBase.VRCPlayerApi p )
		{
			foreach ( var h in GameObject.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) )
				if ( h.Started ) h.Run( evt, p );
		}
	}

	/// <summary>
	/// AudioSource: plays a SoundFile (.vsnd) at the object's position. Distances in s&box units.
	/// 2D sound (SpatialBlend &lt; 0.5) follows the camera. Pause = stop and remember (resumes from the start).
	/// </summary>
	public sealed class VrcAudioSource : Sandbox.Component
	{
		/// <summary>Sound resource path (e.g. vrcworld/x/sounds/music.vsnd).</summary>
		[Property] public string Clip { get; set; }
		[Property] public float Volume { get; set; } = 1f;
		[Property] public float Pitch { get; set; } = 1f;
		[Property] public bool Loop { get; set; }
		[Property] public bool PlayOnAwake { get; set; } = true;
		[Property] public float SpatialBlend { get; set; } = 1f;
		[Property] public float MinDistance { get; set; } = 39.3701f;
		[Property] public float MaxDistance { get; set; } = 19685f;
		[Property] public bool Mute { get; set; }

		Sandbox.SoundFile m_File;
		string m_FilePath;
		Sandbox.SoundHandle m_Handle;
		readonly List<Sandbox.SoundHandle> m_OneShots = new();
		bool m_Playing;
		bool m_Paused;
		float m_StartedAt;
		float m_PausedTime;
		bool m_Started;

		public Sandbox.SoundFile ClipFile
		{
			get
			{
				if ( m_File == null || m_FilePath != Clip )
				{
					m_FilePath = Clip;
					m_File = null;
					if ( !string.IsNullOrEmpty( Clip ) )
					{
						try { m_File = SboxApi.LoadSound( Clip ); }
						catch ( System.Exception e ) { SboxApi.WarnOnce( "snd-" + Clip, "Sound not found: " + Clip + " (" + e.Message + ")" ); }
					}
				}
				return m_File;
			}
		}

		public void SetClip( Sandbox.SoundFile file, string path )
		{
			Stop();
			Clip = path;
			m_FilePath = path;
			m_File = file;
		}

		public bool IsPlaying => m_Playing && !m_Paused;

		public float Time
		{
			get
			{
				if ( m_Paused ) return m_PausedTime;
				if ( !m_Playing ) return 0f;
				float t = (SboxApi.Now - m_StartedAt) * Pitch;
				float len = SboxApi.SoundDuration( ClipFile );
				return Loop && len > 0f ? t % len : t;
			}
			set { /* seeking is not supported */ }
		}

		float EffectiveVolume => Mute ? 0f : Volume;
		global::Vector3 SoundPosition => SpatialBlend < 0.5f ? SboxApi.CameraPosition : WorldPosition;

		protected override void OnStart()
		{
			m_Started = true;
			if ( PlayOnAwake ) Play();
		}

		protected override void OnEnabled()
		{
			if ( m_Started && PlayOnAwake ) Play();
		}

		protected override void OnDisabled() => Stop();
		protected override void OnDestroy() => Stop();

		public void Play( float delay = 0f )
		{
			if ( delay > 0f )
			{
				VrcFrameSystem.Schedule( delay, () => { if ( SboxApi.Alive( this ) ) Play( 0f ); } );
				return;
			}
			StopHandle();
			m_Paused = false;
			var f = ClipFile;
			if ( f == null ) { m_Playing = false; return; }
			try { m_Handle = SboxApi.PlaySound( f, SoundPosition, EffectiveVolume, Pitch ); }
			catch ( System.Exception e ) { SboxApi.WarnOnce( "play-" + Clip, "Cannot play: " + e.Message ); m_Handle = null; }
			m_Playing = m_Handle != null;
			m_StartedAt = SboxApi.Now;
		}

		public void PlayOneShot( Sandbox.SoundFile file, float volumeScale )
		{
			if ( file == null ) return;
			try
			{
				var h = SboxApi.PlaySound( file, SoundPosition, EffectiveVolume * volumeScale, Pitch );
				if ( h != null ) m_OneShots.Add( h );
			}
			catch ( System.Exception e ) { SboxApi.WarnOnce( "oneshot", "PlayOneShot: " + e.Message ); }
		}

		public void Stop()
		{
			StopHandle();
			m_Playing = false;
			m_Paused = false;
		}

		public void Pause()
		{
			if ( !m_Playing || m_Paused ) return;
			m_PausedTime = Time;
			m_Paused = true;
			StopHandle();
		}

		public void UnPause()
		{
			if ( !m_Paused ) return;
			Play();
		}

		void StopHandle()
		{
			try { SboxApi.SoundStop( m_Handle ); } catch ( System.Exception ) { }
			m_Handle = null;
		}

		protected override void OnUpdate()
		{
			for ( int i = m_OneShots.Count - 1; i >= 0; i-- )
			{
				var h = m_OneShots[i];
				if ( !SboxApi.SoundPlaying( h ) ) { m_OneShots.RemoveAt( i ); continue; }
				try { SboxApi.SoundUpdate( h, SoundPosition, EffectiveVolume, Pitch ); } catch ( System.Exception ) { }
			}
			if ( !m_Playing || m_Paused ) return;
			if ( m_Handle != null && SboxApi.SoundPlaying( m_Handle ) )
			{
				try { SboxApi.SoundUpdate( m_Handle, SoundPosition, EffectiveVolume, Pitch ); } catch ( System.Exception ) { }
				return;
			}
			// End of playback
			if ( Loop ) Play();
			else { m_Playing = false; m_Handle = null; }
		}
	}
}
