using System.Collections.Generic;

namespace VRC2Sbox
{
	/// <summary>
	/// Player pawn component (created by VrcNetworkBootstrap). Binds the pawn to VRCPlayerApi via the owner
	/// connection, applies VRChat locomotion, handles spawning, respawning below RespawnHeight and sitting in stations.
	/// </summary>
	public sealed class VrcPlayer : Sandbox.Component
	{
		public static readonly List<VrcPlayer> All = new();
		public static VrcPlayer Local { get; private set; }

		[Property] public bool UseVrcLocomotion { get; set; } = true;

		// VRChat settings (meters / seconds)
		public float WalkSpeed { get; private set; } = 2f;
		public float RunSpeed { get; private set; } = 4f;
		public float StrafeSpeed { get; private set; } = 2f;
		public float JumpImpulse { get; private set; } = 3f;
		public float GravityStrength { get; private set; } = 1f;
		public bool Immobilized { get; private set; }
		public bool PickupsEnabled { get; private set; } = true;

		bool m_LocomotionDirty = true;
		bool m_Spawned;
		int m_SpawnIndex = -1;
		global::Vector3 m_LastPos;
		global::Vector3 m_EstimatedVelocity;
		VrcStationComponent m_Station;
		bool m_StationMotionWasEnabled;

		Sandbox.PlayerController m_Controller;
		public Sandbox.PlayerController Controller
		{
			get
			{
				if ( !SboxApi.Alive( m_Controller ) ) m_Controller = SboxApi.GetComponent<Sandbox.PlayerController>( GameObject );
				return m_Controller;
			}
		}

		/// <summary>True if this pawn is controlled by the local machine.</summary>
		public bool IsLocal => !SboxApi.NetActive || !IsProxy;

		/// <summary>Connection key of the pawn's owner ("local" offline).</summary>
		public string ConnectionKey
		{
			get
			{
				if ( !SboxApi.NetActive ) return "local";
				var o = SboxApi.OwnerOf( GameObject );
				return o != null ? o.Id.ToString() : "";
			}
		}

		public VRC.SDKBase.VRCPlayerApi Api => VrcNet.FindByConnection( ConnectionKey );

		public VrcStationComponent CurrentStation => m_Station;

		/// <summary>Pawn containing <paramref name="go"/> (itself or a parent), or null.</summary>
		public static VrcPlayer FromGameObject( Sandbox.GameObject go )
		{
			var cur = go;
			int guard = 0;
			while ( cur != null && guard++ < 64 )
			{
				if ( cur is Sandbox.Scene ) return null;
				var p = SboxApi.GetComponent<VrcPlayer>( cur );
				if ( p != null ) return p;
				cur = cur.Parent;
			}
			return null;
		}

		/// <summary>A player's pawn (lookup by connection).</summary>
		public static VrcPlayer Find( VRC.SDKBase.VRCPlayerApi api )
		{
			if ( api == null ) return null;
			if ( api.isLocal && SboxApi.Alive( Local ) ) return Local;
			foreach ( var p in All ) if ( SboxApi.Alive( p ) && p.ConnectionKey == api.__ConnectionKey ) return p;
			return null;
		}

		protected override void OnStart()
		{
			if ( !All.Contains( this ) ) All.Add( this );
			m_LastPos = WorldPosition;
			var w = UnityEngine.GameObject.Wrap( GameObject );
			if ( IsLocal )
			{
				Local = this;
				w.layer = 10; // PlayerLocal
			}
			else
			{
				w.layer = 9; // Player
				try { SboxApi.SetCameraControls( Controller, false ); } catch ( System.Exception ) { }
			}
		}

		protected override void OnDestroy()
		{
			All.Remove( this );
			if ( Local == this ) Local = null;
		}

		protected override void OnUpdate()
		{
			float dt = System.Math.Max( SboxApi.Delta, 1e-4f );
			var pos = WorldPosition;
			m_EstimatedVelocity = (pos - m_LastPos) / dt;
			m_LastPos = pos;

			// Unity layer of the pawn (reapplied: the wrapper cache may be cleared when the world loads)
			var w = UnityEngine.GameObject.Wrap( GameObject );
			int layer = IsLocal ? 10 : 9;
			if ( w.layer != layer ) w.layer = layer;

			if ( !IsLocal ) return;

			if ( m_LocomotionDirty ) ApplyLocomotion();

			if ( !m_Spawned && (VrcWorldRuntime.Loaded || (!VrcWorldRuntime.Loading && VrcWorldRuntime.Spawns.Count > 0)) )
			{
				m_Spawned = true;
				Respawn( false );
			}

			if ( SboxApi.Alive( m_Station ) ) UpdateSeated();
			else if ( m_Station != null ) m_Station = null;

			if ( m_Spawned && m_Station == null )
			{
				var u = VrcSpace.ToUnityPos( WorldPosition );
				if ( u.y < VrcWorldRuntime.RespawnHeight ) Respawn( true );
			}
		}

		protected override void OnFixedUpdate()
		{
			if ( !IsLocal || GravityStrength == 1f ) return;
			var body = SboxApi.Body( Controller );
			if ( body == null || !body.Gravity || !body.MotionEnabled ) return;
			body.Velocity += SboxApi.Gravity * (GravityStrength - 1f) * SboxApi.Delta;
		}

		// ---------------- Locomotion ----------------
		void ApplyLocomotion()
		{
			m_LocomotionDirty = false;
			if ( !UseVrcLocomotion ) return;
			try
			{
				if ( Immobilized ) SboxApi.SetMoveSpeeds( Controller, 0f, 0f, 0f );
				else SboxApi.SetMoveSpeeds( Controller, WalkSpeed * VrcSpace.Meter, RunSpeed * VrcSpace.Meter, JumpImpulse * VrcSpace.Meter );
			}
			catch ( System.Exception e ) { SboxApi.WarnOnce( "locomotion", "Locomotion: " + e.Message ); }
		}

		public void SetWalkSpeed( float v ) { WalkSpeed = v; m_LocomotionDirty = true; UseVrcLocomotion = true; }
		public void SetRunSpeed( float v ) { RunSpeed = v; m_LocomotionDirty = true; UseVrcLocomotion = true; }
		public void SetStrafeSpeed( float v ) { StrafeSpeed = v; m_LocomotionDirty = true; }
		public void SetJumpImpulse( float v ) { JumpImpulse = v; m_LocomotionDirty = true; UseVrcLocomotion = true; }
		public void SetGravityStrength( float v ) { GravityStrength = v; }
		public void SetImmobilized( bool v ) { Immobilized = v; m_LocomotionDirty = true; UseVrcLocomotion = true; }
		public void SetPickupsEnabled( bool v ) { PickupsEnabled = v; if ( !v ) VrcInteractor.Local?.DropHeld(); }

		// ---------------- Positions ----------------
		public global::Vector3 EyePosition
		{
			get
			{
				try { var pc = Controller; if ( pc != null ) return SboxApi.EyePosition( pc ); } catch ( System.Exception ) { }
				return WorldPosition + new global::Vector3( 0, 0, 64f );
			}
		}
		public global::Rotation EyeRotation
		{
			get
			{
				try { var pc = Controller; if ( pc != null ) return SboxApi.EyeAngles( pc ).ToRotation(); } catch ( System.Exception ) { }
				return WorldRotation;
			}
		}
		public global::Rotation YawRotation => global::Rotation.FromYaw( EyeRotation.Angles().yaw );

		public global::Vector3 Velocity
		{
			get
			{
				var body = SboxApi.Body( Controller );
				if ( IsLocal && body != null ) return body.Velocity;
				return m_EstimatedVelocity;
			}
			set
			{
				var body = SboxApi.Body( Controller );
				if ( body != null ) body.Velocity = value;
			}
		}

		public bool IsGrounded
		{
			get
			{
				try { return SboxApi.IsGrounded( Controller ); }
				catch ( System.Exception ) { return true; }
			}
		}

		/// <summary>Teleports the local pawn (feet position, rotation → yaw).</summary>
		public void Teleport( global::Vector3 pos, global::Rotation rot )
		{
			WorldPosition = pos;
			m_LastPos = pos;
			try
			{
				var pc = Controller;
				if ( pc != null )
				{
					var a = SboxApi.EyeAngles( pc );
					SboxApi.SetEyeAngles( pc, new global::Angles( a.pitch, rot.Angles().yaw, 0f ) );
				}
				var body = SboxApi.Body( pc );
				if ( body != null ) body.Velocity = global::Vector3.Zero;
			}
			catch ( System.Exception ) { }
		}

		/// <summary>Respawns at a spawn point of the descriptor; fireEvent ⇒ local _onPlayerRespawn.</summary>
		public void Respawn( bool fireEvent )
		{
			var spawns = VrcWorldRuntime.Spawns;
			global::Vector3 pos = WorldPosition;
			global::Rotation rot = WorldRotation;
			if ( spawns.Count > 0 )
			{
				int idx;
				var api = Api;
				switch ( VrcWorldRuntime.SpawnOrder )
				{
					case "Random": idx = new System.Random().Next( spawns.Count ); break;
					case "Demo": idx = 0; break;
					default:
						if ( m_SpawnIndex < 0 ) m_SpawnIndex = api != null ? (api.playerId - 1) : 0;
						idx = ((m_SpawnIndex % spawns.Count) + spawns.Count) % spawns.Count;
						break;
				}
				var s = spawns[idx];
				if ( SboxApi.Alive( s ) ) { pos = s.WorldPosition; rot = s.WorldRotation; }
			}
			else if ( VrcWorldRuntime.Root != null )
			{
				pos = VrcWorldRuntime.Root.WorldPosition + new global::Vector3( 0, 0, 10f );
			}
			if ( m_Station != null ) m_Station.ExitLocal();
			Teleport( pos, rot );
			if ( fireEvent )
			{
				var api = Api;
				if ( api != null )
					foreach ( var h in VrcUdonHost.ActiveStarted() ) h.Run( VrcEvents.OnPlayerRespawn, api );
			}
		}

		// ---------------- Stations ----------------
		internal void SeatIn( VrcStationComponent station )
		{
			if ( m_Station == station ) return;
			if ( m_Station != null ) m_Station.ExitLocal();
			m_Station = station;
			var body = SboxApi.Body( Controller );
			m_StationMotionWasEnabled = body == null || body.MotionEnabled;
			if ( body != null ) { body.Velocity = global::Vector3.Zero; body.MotionEnabled = false; }
			try { SboxApi.SetInputEnabled( Controller, false ); } catch ( System.Exception ) { }
			UpdateSeated();
		}

		internal void StandUp( VrcStationComponent station )
		{
			if ( m_Station != station ) return;
			m_Station = null;
			var body = SboxApi.Body( Controller );
			if ( body != null ) body.MotionEnabled = m_StationMotionWasEnabled;
			try { SboxApi.SetInputEnabled( Controller, true ); } catch ( System.Exception ) { }
			var exit = SboxApi.Alive( station.ExitTransform ) ? station.ExitTransform : null;
			if ( exit != null ) Teleport( exit.WorldPosition, exit.WorldRotation );
		}

		void UpdateSeated()
		{
			var anchor = SboxApi.Alive( m_Station.EntryTransform ) ? m_Station.EntryTransform : m_Station.GameObject;
			WorldPosition = anchor.WorldPosition;
			m_LastPos = WorldPosition;
			var body = SboxApi.Body( Controller );
			if ( body != null ) body.Velocity = global::Vector3.Zero;
			if ( !m_Station.DisableStationExit && SboxApi.ActionPressed( "jump" ) ) m_Station.ExitLocal();
		}
	}
}
