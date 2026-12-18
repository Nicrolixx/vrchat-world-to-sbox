using System.Collections.Generic;

// =====================================================================================
// VrcUdonHost — s&box host for an Udon program (VM or UdonSharp).
//
// NETWORKING APPROACH (chosen by agent 2):
//  * World objects are NEVER NetworkSpawned: the loader runs on every peer and builds
//    an identical hierarchy. Each network-bearing object is identified by its export id
//    (VrcNetworkSetup.RegisterWorldObject / VrcWorldRuntime.Objects) and each network component
//    (VrcUdonHost, VrcObjectSyncComponent, VrcPickupComponent, VrcStationComponent: interface
//    IVrcNetComponent) by its rank among the object's IVrcNetComponents (creation order, identical everywhere).
//  * A single VrcNetworkHub component (networked scene object, next to VrcWorldLoader and
//    VrcNetworkBootstrap) routes all messages via broadcast RPCs: network events, synced
//    variables (VrcSyncCodec payload), VRCObjectSync transforms (10 Hz, unreliable), pickups,
//    stations, teleports, object ownership, player list and server time.
//  * Ownership: per GameObject (like VRChat), objId → playerId table replicated by the hub.
//    Default owner = master (player with the smallest id, in practice the host). An object without an id
//    (created by Instantiate) is local: the local player owns it.
//  * Players: the host assigns playerIds (join order, stable) and broadcasts the list; each peer
//    derives OnPlayerJoined/OnPlayerLeft from it. Newcomers request the state (RpcRequestState) once
//    their world has loaded: everyone resends the synced variables they own.
//  * Offline (no lobby or no hub), everything runs locally with a local player with id 1.
//
// INTERFACE CHANGE: IVrcProgram.CloneProgram() was added (required for Object.Instantiate).
//  During the call, VrcCloneContext.Remap(value) remaps references to the cloned hierarchy.
//
// Properties set by the loader: SetProgram(...), SyncMode ("None"|"Continuous"|"Manual"),
// InteractText, Proximity (meters), DisableInteractive. _start only runs once
// VrcWorldRuntime.MarkLoaded() has been called (or if Loading was never set to true).
// =====================================================================================

namespace VRC2Sbox
{
	/// <summary>Marker for components routed by the VrcNetworkHub (rank = index among these components on the object).</summary>
	public interface IVrcNetComponent { }

	public enum VrcSyncKind { None = 0, Continuous = 1, Manual = 2 }

	public sealed class VrcUdonHost : Sandbox.Component, Sandbox.Component.ITriggerListener, Sandbox.Component.ICollisionListener, IVrcNetComponent
	{
		public static readonly List<VrcUdonHost> All = new();

		/// <summary>"None" | "Continuous" | "Manual" (world.json values).</summary>
		[Property] public string SyncMode { get; set; } = "None";
		[Property] public string InteractText { get; set; } = "Use";
		/// <summary>Interaction distance in meters (Unity).</summary>
		[Property] public float Proximity { get; set; } = 2f;
		[Property] public bool DisableInteractive { get; set; }
		/// <summary>Informational: UdonSharp class or path of the .udonprog.json.</summary>
		[Property] public string ProgramSource { get; set; }

		public IVrcProgram Program { get; private set; }
		public bool Started { get; private set; }

		public VrcSyncKind SyncKind
		{
			get
			{
				switch ( SyncMode )
				{
					case "Continuous": return VrcSyncKind.Continuous;
					case "Manual": return VrcSyncKind.Manual;
				}
				return VrcSyncKind.None;
			}
		}

		/// <summary>Unity wrapper (VRC.Udon.UdonBehaviour) of this component.</summary>
		public VRC.Udon.UdonBehaviour Behaviour => UnityEngine.Component.WrapNative( this ) as VRC.Udon.UdonBehaviour;

		bool m_HasUpdate, m_HasLateUpdate, m_HasFixedUpdate, m_HasTriggerStay, m_HasPlayerTriggerStay, m_HasCollisionStay;
		bool m_SerializeRequested;
		float m_NextContinuous;
		string m_LastContinuousPayload;
		float m_LastContinuousSend;
		string m_PendingSync;
		bool m_PendingSyncSet;

		// ---------------- Program ----------------
		public void SetProgram( IVrcProgram program )
		{
			Program = program;
			if ( program == null ) return;
			try { program.Bind( this ); }
			catch ( System.Exception e ) { Log.Error( "[VRC2Sbox] Bind " + program.ProgramName + " : " + e ); }
			m_HasUpdate = HasEvent( VrcEvents.Update );
			m_HasLateUpdate = HasEvent( VrcEvents.LateUpdate );
			m_HasFixedUpdate = HasEvent( VrcEvents.FixedUpdate );
			m_HasTriggerStay = HasEvent( VrcEvents.OnTriggerStay );
			m_HasPlayerTriggerStay = HasEvent( VrcEvents.OnPlayerTriggerStay );
			m_HasCollisionStay = HasEvent( VrcEvents.OnCollisionStay );
		}

		public void CopySettingsFrom( VrcUdonHost other )
		{
			if ( other == null ) return;
			SyncMode = other.SyncMode;
			InteractText = other.InteractText;
			Proximity = other.Proximity;
			DisableInteractive = other.DisableInteractive;
			ProgramSource = other.ProgramSource;
		}

		public bool HasEvent( string udonEvent )
		{
			if ( Program == null || string.IsNullOrEmpty( udonEvent ) ) return false;
			try { return Program.HasEvent( udonEvent ); }
			catch ( System.Exception ) { return false; }
		}

		/// <summary>Runs an event if it exists. Never lets an exception escape.</summary>
		public void Run( string udonEvent, params object[] args )
		{
			if ( Program == null || string.IsNullOrEmpty( udonEvent ) ) return;
			try
			{
				if ( !Program.HasEvent( udonEvent ) ) return;
				Program.RunEvent( udonEvent, args ?? System.Array.Empty<object>() );
			}
			catch ( System.Exception e )
			{
				Log.Error( "[Udon] " + Program.ProgramName + " (" + (GameObject != null ? GameObject.Name : "?") + ") event '" + udonEvent + "' : " + e );
			}
		}

		public object GetProgramVariable( string name )
		{
			if ( Program == null ) return null;
			try { return Program.GetVariable( name ); }
			catch ( System.Exception e ) { Log.Warning( "[Udon] GetProgramVariable(" + name + ") : " + e.Message ); return null; }
		}

		public void SetProgramVariable( string name, object value )
		{
			if ( Program == null ) return;
			try { Program.SetVariable( name, value ); }
			catch ( System.Exception e ) { Log.Warning( "[Udon] SetProgramVariable(" + name + ") : " + e.Message ); }
		}

		// ---------------- Lifecycle ----------------
		protected override void OnAwake()
		{
			if ( !All.Contains( this ) ) All.Add( this );
		}

		protected override void OnStart() => TryStart();

		void TryStart()
		{
			if ( Started || Program == null ) return;
			if ( VrcWorldRuntime.Loading ) return;
			if ( !VrcNet.ReadyForStart ) return;
			Started = true;
			Run( VrcEvents.OnEnable );
			Run( VrcEvents.Start );
			if ( m_PendingSyncSet )
			{
				m_PendingSyncSet = false;
				ApplySync( m_PendingSync );
			}
			// VRChat: OnPlayerJoined for each player present, after Start.
			if ( HasEvent( VrcEvents.OnPlayerJoined ) )
				foreach ( var p in VrcNet.Players ) Run( VrcEvents.OnPlayerJoined, p );
		}

		protected override void OnEnabled()
		{
			if ( !All.Contains( this ) ) All.Add( this );
			if ( Started ) Run( VrcEvents.OnEnable );
		}

		protected override void OnDisabled()
		{
			if ( Started ) Run( VrcEvents.OnDisable );
			m_PlayersInside.Clear();
			m_OthersInside.Clear();
		}

		protected override void OnDestroy()
		{
			if ( Started ) Run( VrcEvents.OnDestroy );
			All.Remove( this );
		}

		protected override void OnUpdate()
		{
			if ( !Started )
			{
				TryStart();
				if ( !Started ) return;
			}
			ProcessDelayed( VRC.Udon.Common.Enums.EventTiming.Update );
			if ( m_HasUpdate ) Run( VrcEvents.Update );

			if ( m_HasPlayerTriggerStay && m_PlayersInside.Count > 0 )
			{
				foreach ( var id in new List<int>( m_PlayersInside.Keys ) )
				{
					var p = VrcNet.GetPlayer( id );
					if ( p == null ) { m_PlayersInside.Remove( id ); continue; }
					Run( VrcEvents.OnPlayerTriggerStay, p );
				}
			}
			if ( m_HasTriggerStay && m_OthersInside.Count > 0 )
			{
				foreach ( var c in new List<Sandbox.Collider>( m_OthersInside ) )
				{
					if ( !SboxApi.Alive( c ) ) { m_OthersInside.Remove( c ); continue; }
					Run( VrcEvents.OnTriggerStay, UnityEngine.Collider.__Wrap( c, c.GameObject ) );
				}
			}

			if ( SyncKind == VrcSyncKind.Continuous && Program != null && Program.HasSyncedVariables && SboxApi.Now >= m_NextContinuous )
			{
				m_NextContinuous = SboxApi.Now + 0.1f;
				if ( VrcNet.IsLocalOwner( GameObject ) ) SerializeNow( true );
			}
		}

		protected override void OnFixedUpdate()
		{
			if ( !Started || !m_HasFixedUpdate ) return;
			VrcFrameSystem.InFixedUpdate = true;
			try { Run( VrcEvents.FixedUpdate ); }
			finally { VrcFrameSystem.InFixedUpdate = false; }
		}

		/// <summary>Called by VrcFrameSystem at the end of the frame.</summary>
		internal void LateTick()
		{
			if ( !Started ) return;
			if ( Enabled && GameObject != null && GameObject.Active )
			{
				ProcessDelayed( VRC.Udon.Common.Enums.EventTiming.LateUpdate );
				if ( m_HasLateUpdate ) Run( VrcEvents.LateUpdate );
			}
			if ( m_SerializeRequested )
			{
				m_SerializeRequested = false;
				if ( VrcNet.IsLocalOwner( GameObject ) ) SerializeNow( false );
			}
		}

		// ---------------- Deferred events ----------------
		struct Delayed
		{
			public string Event;
			public bool ByFrame;
			public float Time;
			public int Frame;
			public VRC.Udon.Common.Enums.EventTiming Timing;
		}
		readonly List<Delayed> m_Delayed = new();

		public void SendCustomEventDelayedSeconds( string eventName, float delaySeconds, VRC.Udon.Common.Enums.EventTiming timing = VRC.Udon.Common.Enums.EventTiming.Update )
		{
			m_Delayed.Add( new Delayed { Event = eventName, Time = UnityEngine.Time.time + System.Math.Max( 0f, delaySeconds ), Timing = timing } );
		}

		public void SendCustomEventDelayedFrames( string eventName, int delayFrames, VRC.Udon.Common.Enums.EventTiming timing = VRC.Udon.Common.Enums.EventTiming.Update )
		{
			m_Delayed.Add( new Delayed { Event = eventName, ByFrame = true, Frame = VrcFrameSystem.FrameCount + System.Math.Max( 0, delayFrames ), Timing = timing } );
		}

		void ProcessDelayed( VRC.Udon.Common.Enums.EventTiming timing )
		{
			if ( m_Delayed.Count == 0 ) return;
			float now = UnityEngine.Time.time;
			int frame = VrcFrameSystem.FrameCount;
			List<string> due = null;
			for ( int i = 0; i < m_Delayed.Count; i++ )
			{
				var d = m_Delayed[i];
				if ( d.Timing != timing ) continue;
				bool ready = d.ByFrame ? frame >= d.Frame : now >= d.Time;
				if ( !ready ) continue;
				(due ??= new List<string>()).Add( d.Event );
				m_Delayed.RemoveAt( i );
				i--;
			}
			if ( due == null ) return;
			foreach ( var e in due ) Run( e );
		}

		// ---------------- Networking ----------------
		public void SendCustomEvent( string eventName ) => Run( eventName );

		public void SendCustomNetworkEvent( VRC.Udon.Common.Interfaces.NetworkEventTarget target, string eventName, object[] args = null )
		{
			if ( string.IsNullOrEmpty( eventName ) ) return;
			if ( eventName[0] == '_' )
			{
				SboxApi.WarnOnce( "netevt_" + eventName, "SendCustomNetworkEvent: events starting with '_' cannot be sent over the network (" + eventName + ")." );
				return;
			}
			VrcNet.SendEvent( this, target, eventName, args );
		}

		/// <summary>Requests sending the synced variables at the end of the frame (if owner).</summary>
		public void RequestSerialization()
		{
			if ( SyncKind == VrcSyncKind.None )
			{
				SboxApi.WarnOnce( "reqser_none_" + (Program?.ProgramName ?? ""), "RequestSerialization on a behaviour with no sync (" + Program?.ProgramName + ")." );
			}
			m_SerializeRequested = true;
		}

		/// <summary>Serializes and broadcasts immediately (owner). <paramref name="onlyIfChanged"/> for Continuous mode.</summary>
		internal void SerializeNow( bool onlyIfChanged )
		{
			if ( Program == null || !Program.HasSyncedVariables ) return;
			if ( !onlyIfChanged ) Run( VrcEvents.OnPreSerialization );
			string payload;
			try { payload = Program.SerializeSynced(); }
			catch ( System.Exception e )
			{
				Log.Error( "[Udon] " + Program.ProgramName + " SerializeSynced : " + e );
				if ( !onlyIfChanged ) Run( VrcEvents.OnPostSerialization, new VRC.Udon.Common.SerializationResult( false, 0 ) );
				return;
			}
			if ( onlyIfChanged )
			{
				// Continuous: sends if changed, otherwise a refresh every second.
				if ( payload == m_LastContinuousPayload && SboxApi.Now - m_LastContinuousSend < 1f ) return;
				Run( VrcEvents.OnPreSerialization );
				try { payload = Program.SerializeSynced(); } catch ( System.Exception ) { }
			}
			m_LastContinuousPayload = payload;
			m_LastContinuousSend = SboxApi.Now;
			VrcNet.SendSync( this, payload );
			Run( VrcEvents.OnPostSerialization, new VRC.Udon.Common.SerializationResult( true, payload?.Length ?? 0 ) );
		}

		/// <summary>Receives a synced state (called by the hub).</summary>
		internal void ReceiveSync( string payload )
		{
			if ( !Started )
			{
				m_PendingSync = payload;
				m_PendingSyncSet = true;
				return;
			}
			ApplySync( payload );
		}

		void ApplySync( string payload )
		{
			if ( Program == null ) return;
			try { Program.DeserializeSynced( payload ); }
			catch ( System.Exception e ) { Log.Error( "[Udon] " + Program.ProgramName + " DeserializeSynced : " + e ); return; }
			Run( VrcEvents.OnDeserialization );
		}

		// ---------------- Triggers / collisions ----------------
		readonly Dictionary<int, int> m_PlayersInside = new();
		readonly HashSet<Sandbox.Collider> m_OthersInside = new();

		void Sandbox.Component.ITriggerListener.OnTriggerEnter( Sandbox.Collider other )
		{
			if ( !Started || other == null ) return;
			var player = VrcPlayer.FromGameObject( other.GameObject );
			if ( player != null )
			{
				var api = player.Api;
				if ( api == null ) return;
				m_PlayersInside.TryGetValue( api.playerId, out int n );
				m_PlayersInside[api.playerId] = n + 1;
				if ( n == 0 ) Run( VrcEvents.OnPlayerTriggerEnter, api );
				return;
			}
			m_OthersInside.Add( other );
			if ( HasEvent( VrcEvents.OnTriggerEnter ) ) Run( VrcEvents.OnTriggerEnter, UnityEngine.Collider.__Wrap( other, other.GameObject ) );
		}

		void Sandbox.Component.ITriggerListener.OnTriggerExit( Sandbox.Collider other )
		{
			if ( !Started || other == null ) return;
			var player = VrcPlayer.FromGameObject( other.GameObject );
			if ( player != null )
			{
				var api = player.Api;
				if ( api == null ) return;
				if ( !m_PlayersInside.TryGetValue( api.playerId, out int n ) ) return;
				if ( n <= 1 )
				{
					m_PlayersInside.Remove( api.playerId );
					Run( VrcEvents.OnPlayerTriggerExit, api );
				}
				else m_PlayersInside[api.playerId] = n - 1;
				return;
			}
			m_OthersInside.Remove( other );
			if ( HasEvent( VrcEvents.OnTriggerExit ) ) Run( VrcEvents.OnTriggerExit, UnityEngine.Collider.__Wrap( other, other.GameObject ) );
		}

		void Sandbox.Component.ICollisionListener.OnCollisionStart( Sandbox.Collision collision )
		{
			if ( !Started ) return;
			Sandbox.GameObject otherGo = null;
			try { otherGo = SboxApi.OtherGameObject( collision ); } catch ( System.Exception ) { }
			var player = VrcPlayer.FromGameObject( otherGo );
			if ( player != null )
			{
				if ( player.Api != null ) Run( VrcEvents.OnPlayerCollisionEnter, player.Api );
				return;
			}
			if ( HasEvent( VrcEvents.OnCollisionEnter ) ) Run( VrcEvents.OnCollisionEnter, UnityEngine.Collision.__FromSbox( collision ) );
		}

		void Sandbox.Component.ICollisionListener.OnCollisionUpdate( Sandbox.Collision collision )
		{
			if ( !Started ) return;
			if ( m_HasCollisionStay || HasEvent( VrcEvents.OnPlayerCollisionStay ) )
			{
				Sandbox.GameObject otherGo = null;
				try { otherGo = SboxApi.OtherGameObject( collision ); } catch ( System.Exception ) { }
				var player = VrcPlayer.FromGameObject( otherGo );
				if ( player != null ) { if ( player.Api != null ) Run( VrcEvents.OnPlayerCollisionStay, player.Api ); }
				else if ( m_HasCollisionStay ) Run( VrcEvents.OnCollisionStay, UnityEngine.Collision.__FromSbox( collision ) );
			}
		}

		void Sandbox.Component.ICollisionListener.OnCollisionStop( Sandbox.CollisionStop collision )
		{
			if ( !Started ) return;
			Sandbox.GameObject otherGo = null;
			try { otherGo = SboxApi.OtherGameObject( collision ); } catch ( System.Exception ) { }
			var player = VrcPlayer.FromGameObject( otherGo );
			if ( player != null )
			{
				if ( player.Api != null ) Run( VrcEvents.OnPlayerCollisionExit, player.Api );
				return;
			}
			if ( HasEvent( VrcEvents.OnCollisionExit ) ) Run( VrcEvents.OnCollisionExit, UnityEngine.Collision.__FromStop( collision ) );
		}

		/// <summary>Removes a departed player from the trigger sets.</summary>
		internal void ForgetPlayer( int playerId ) => m_PlayersInside.Remove( playerId );

		/// <summary>All started and active hosts (for broadcasting global events).</summary>
		internal static List<VrcUdonHost> ActiveStarted()
		{
			var r = new List<VrcUdonHost>();
			foreach ( var h in All )
				if ( SboxApi.Alive( h ) && h.Started && h.Enabled && h.GameObject != null && h.GameObject.Active ) r.Add( h );
			return r;
		}
	}
}
