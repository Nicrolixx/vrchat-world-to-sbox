using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace VRC2Sbox
{
	using VRC.SDKBase;
	using NetTarget = VRC.Udon.Common.Interfaces.NetworkEventTarget;

	/// <summary>
	/// Static networking facade (see the header of VrcUdonHost.cs). Works offline (everything local)
	/// and online via <see cref="VrcNetworkHub"/>.
	/// </summary>
	public static class VrcNet
	{
		// =========================== Players ===========================
		static readonly SortedDictionary<int, VRCPlayerApi> s_players = new();
		public static int LocalPlayerId { get; private set; } = -1;
		static float s_waitStart = -1f;

		/// <summary>Connection key of the local peer (Guid online, "local" offline).</summary>
		public static string LocalConnectionKey => SboxApi.NetActive ? SboxApi.LocalConnectionId.ToString() : "local";

		public static bool Online => SboxApi.NetActive && SboxApi.Alive( VrcNetworkHub.Instance );

		public static IEnumerable<VRCPlayerApi> Players => new List<VRCPlayerApi>( s_players.Values );
		public static int PlayerCount => s_players.Count;

		public static VRCPlayerApi LocalPlayer => LocalPlayerId >= 0 && s_players.TryGetValue( LocalPlayerId, out var p ) ? p : null;
		public static VRCPlayerApi GetPlayer( int id ) => s_players.TryGetValue( id, out var p ) ? p : null;
		public static VRCPlayerApi Master
		{
			get
			{
				foreach ( var p in s_players.Values ) return p; // SortedDictionary: smallest id
				return null;
			}
		}
		public static int MasterId => Master?.playerId ?? LocalPlayerId;

		public static VRCPlayerApi FindByConnection( string conn )
		{
			if ( string.IsNullOrEmpty( conn ) ) return null;
			foreach ( var p in s_players.Values ) if ( p.__ConnectionKey == conn ) return p;
			return null;
		}

		/// <summary>Hosts may run _start: local player known, or 5 s timeout elapsed.</summary>
		public static bool ReadyForStart
		{
			get
			{
				if ( LocalPlayerId >= 0 ) return true;
				if ( s_waitStart < 0f ) s_waitStart = SboxApi.RealNow;
				return SboxApi.RealNow - s_waitStart > 5f;
			}
		}

		public struct PlayerEntry
		{
			public int Id;
			public string Conn;
			public string Name;
		}

		public static string EncodePlayers( List<PlayerEntry> list )
		{
			var a = new JsonArray();
			foreach ( var e in list ) a.Add( new JsonObject { ["id"] = e.Id, ["conn"] = e.Conn, ["name"] = e.Name } );
			return a.ToJsonString();
		}
		public static List<PlayerEntry> DecodePlayers( string json )
		{
			var r = new List<PlayerEntry>();
			try
			{
				if ( JsonNode.Parse( json ) is JsonArray a )
					foreach ( var n in a )
						r.Add( new PlayerEntry { Id = n["id"].GetValue<int>(), Conn = n["conn"]?.GetValue<string>(), Name = n["name"]?.GetValue<string>() } );
			}
			catch ( System.Exception e ) { Log.Warning( "[VRC2Sbox] unreadable player list: " + e.Message ); }
			return r;
		}

		/// <summary>Applies the authoritative player list (broadcast by the host).</summary>
		public static void ApplyPlayerList( List<PlayerEntry> list )
		{
			var incoming = new Dictionary<int, PlayerEntry>();
			foreach ( var e in list ) incoming[e.Id] = e;

			// Departures
			var left = new List<VRCPlayerApi>();
			foreach ( var kv in s_players ) if ( !incoming.ContainsKey( kv.Key ) ) left.Add( kv.Value );
			foreach ( var p in left ) RemovePlayer( p );

			// Arrivals (ascending id order)
			string localKey = LocalConnectionKey;
			var joined = new List<VRCPlayerApi>();
			var ids = new List<int>( incoming.Keys );
			ids.Sort();
			foreach ( var id in ids )
			{
				var e = incoming[id];
				if ( s_players.TryGetValue( id, out var existing ) )
				{
					existing.__SetName( e.Name );
					continue;
				}
				bool isLocal = e.Conn == localKey;
				var api = VRCPlayerApi.__Create( id, e.Name, e.Conn, isLocal );
				s_players[id] = api;
				if ( isLocal ) LocalPlayerId = id;
				joined.Add( api );
			}

			// If the local player just became known, hosts start on the next Update and replay OnPlayerJoined themselves.
			foreach ( var api in joined )
				foreach ( var h in VrcUdonHost.ActiveStarted() ) h.Run( VrcEvents.OnPlayerJoined, api );
		}

		static void RemovePlayer( VRCPlayerApi p )
		{
			int id = p.playerId;
			// Owned objects → master (transfer event)
			var affected = new List<int>();
			foreach ( var kv in s_owners ) if ( kv.Value == id ) affected.Add( kv.Key );
			s_players.Remove( id );
			p.__Invalidate();
			foreach ( var objId in affected ) s_owners.Remove( objId );

			foreach ( var h in VrcUdonHost.ActiveStarted() )
			{
				h.ForgetPlayer( id );
				h.Run( VrcEvents.OnPlayerLeft, p );
			}
			var master = Master;
			if ( master != null )
				foreach ( var objId in affected ) FireOwnershipTransferred( objId, master );

			// Pickups / stations held by this player
			foreach ( var pk in VrcPickupComponent.All ) if ( pk.HolderPlayerId == id ) pk.__SetHolder( -1 );
			foreach ( var st in VrcStationComponent.All ) if ( st.SeatedPlayerId == id ) st.__SetSeated( -1, false );
		}

		/// <summary>Offline mode: a single local player, id 1.</summary>
		public static void RegisterOffline( string displayName )
		{
			if ( LocalPlayerId >= 0 ) return;
			ApplyPlayerList( new List<PlayerEntry> { new PlayerEntry { Id = 1, Conn = "local", Name = string.IsNullOrEmpty( displayName ) ? "Player" : displayName } } );
		}

		public static void ResetAll()
		{
			s_players.Clear();
			s_owners.Clear();
			s_hostEntries.Clear();
			s_nextId = 1;
			LocalPlayerId = -1;
			s_waitStart = -1f;
			s_serverTimeOffset = 0f;
		}

		// ---- Host side: id assignment ----
		static readonly List<PlayerEntry> s_hostEntries = new();
		static int s_nextId = 1;

		/// <summary>Host: registers a connection (idempotent) and rebroadcasts the list.</summary>
		public static void HostAddConnection( string conn, string name )
		{
			foreach ( var e in s_hostEntries ) if ( e.Conn == conn ) { HostBroadcastPlayers(); return; }
			s_hostEntries.Add( new PlayerEntry { Id = s_nextId++, Conn = conn, Name = name } );
			HostBroadcastPlayers();
		}
		public static void HostRemoveConnection( string conn )
		{
			s_hostEntries.RemoveAll( e => e.Conn == conn );
			HostBroadcastPlayers();
		}
		public static void HostBroadcastPlayers()
		{
			var hub = VrcNetworkHub.Instance;
			string json = EncodePlayers( s_hostEntries );
			if ( Online ) hub.RpcPlayerList( json );
			else ApplyPlayerList( new List<PlayerEntry>( s_hostEntries ) );
		}
		public static int HostIdOf( string conn )
		{
			foreach ( var e in s_hostEntries ) if ( e.Conn == conn ) return e.Id;
			return -1;
		}

		// =========================== Ownership ===========================
		static readonly Dictionary<int, int> s_owners = new();

		public static int GetOwnerId( Sandbox.GameObject go )
		{
			int objId = VrcWorldRuntime.GetId( go );
			if ( objId < 0 ) return LocalPlayerId; // local object (Instantiate)
			if ( s_owners.TryGetValue( objId, out var pid ) && s_players.ContainsKey( pid ) ) return pid;
			return MasterId;
		}
		public static VRCPlayerApi GetOwner( Sandbox.GameObject go ) => GetPlayer( GetOwnerId( go ) ) ?? LocalPlayer;
		public static bool IsLocalOwner( Sandbox.GameObject go )
		{
			if ( go == null ) return false;
			if ( LocalPlayerId < 0 ) return !SboxApi.NetActive || SboxApi.NetIsHost;
			return GetOwnerId( go ) == LocalPlayerId;
		}

		public static void SetOwner( VRCPlayerApi player, Sandbox.GameObject go )
		{
			if ( player == null || go == null ) return;
			int objId = VrcWorldRuntime.GetId( go );
			if ( objId < 0 ) return;
			if ( GetOwnerId( go ) == player.playerId ) return;
			if ( Online ) VrcNetworkHub.Instance.RpcSetOwner( objId, player.playerId );
			else ApplyOwner( objId, player.playerId );
		}

		internal static void ApplyOwner( int objId, int playerId )
		{
			var go = VrcWorldRuntime.GetObject( objId );
			int old = go != null ? GetOwnerId( go ) : -1;
			s_owners[objId] = playerId;
			if ( old == playerId ) return;
			var p = GetPlayer( playerId );
			if ( p != null ) FireOwnershipTransferred( objId, p );
		}

		static void FireOwnershipTransferred( int objId, VRCPlayerApi newOwner )
		{
			var go = VrcWorldRuntime.GetObject( objId );
			if ( !SboxApi.Alive( go ) ) return;
			foreach ( var h in go.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) )
				if ( h.Started ) h.Run( VrcEvents.OnOwnershipTransferred, newOwner );
		}

		public static string EncodeOwners()
		{
			var o = new JsonObject();
			foreach ( var kv in s_owners ) o[kv.Key.ToString()] = kv.Value;
			return o.ToJsonString();
		}
		internal static void ApplyOwners( string json )
		{
			try
			{
				if ( JsonNode.Parse( json ) is JsonObject o )
					foreach ( var kv in o )
						if ( int.TryParse( kv.Key, out var objId ) ) ApplyOwner( objId, kv.Value.GetValue<int>() );
			}
			catch ( System.Exception e ) { Log.Warning( "[VRC2Sbox] unreadable ownership table: " + e.Message ); }
		}

		// =========================== Component addressing ===========================
		/// <summary>(objId, rank) of a network component; false if the object has no export id.</summary>
		public static bool TryGetKey( Sandbox.Component c, out int objId, out int ordinal )
		{
			objId = -1; ordinal = -1;
			if ( !SboxApi.Alive( c ) ) return false;
			objId = VrcWorldRuntime.GetId( c.GameObject );
			if ( objId < 0 ) return false;
			int i = 0;
			foreach ( var x in SboxApi.GetComponents( c.GameObject ) )
			{
				if ( x is not IVrcNetComponent ) continue;
				if ( x == c ) { ordinal = i; return true; }
				i++;
			}
			return false;
		}

		public static T Resolve<T>( int objId, int ordinal ) where T : Sandbox.Component
		{
			var go = VrcWorldRuntime.GetObject( objId );
			if ( !SboxApi.Alive( go ) ) return null;
			int i = 0;
			foreach ( var x in SboxApi.GetComponents( go ) )
			{
				if ( x is not IVrcNetComponent ) continue;
				if ( i == ordinal ) return x as T;
				i++;
			}
			return null;
		}

		// =========================== Network events ===========================
		public static void SendEvent( VrcUdonHost host, NetTarget target, string evt, object[] args )
		{
			if ( host == null ) return;
			if ( target == NetTarget.Self ) { host.Run( evt, args ); return; }
			if ( !Online || !TryGetKey( host, out int objId, out int ord ) )
			{
				// Local: All → run; Owner → if local owner; Others → nobody.
				if ( target == NetTarget.All || (target == NetTarget.Owner && IsLocalOwner( host.GameObject )) )
					host.Run( evt, args );
				return;
			}
			string encoded = args != null && args.Length > 0 ? VrcSyncCodec.Encode( args ) : "";
			VrcNetworkHub.Instance.RpcEvent( objId, ord, evt, (int)target, encoded );
		}

		internal static void ReceiveEvent( int objId, int ord, string evt, int target, string args, bool fromLocal )
		{
			var host = Resolve<VrcUdonHost>( objId, ord );
			if ( host == null ) return;
			var t = (NetTarget)target;
			if ( t == NetTarget.Owner && !IsLocalOwner( host.GameObject ) ) return;
			if ( t == NetTarget.Others && fromLocal ) return;
			object[] a = string.IsNullOrEmpty( args ) ? System.Array.Empty<object>() : VrcSyncCodec.Decode( args );
			host.Run( evt, a );
		}

		// =========================== Synced variables ===========================
		public static void SendSync( VrcUdonHost host, string payload )
		{
			if ( !Online || !TryGetKey( host, out int objId, out int ord ) ) return;
			VrcNetworkHub.Instance.RpcSync( objId, ord, payload ?? "" );
		}

		internal static void ReceiveSync( int objId, int ord, string payload, bool fromLocal )
		{
			if ( fromLocal ) return;
			var host = Resolve<VrcUdonHost>( objId, ord );
			host?.ReceiveSync( payload );
		}

		/// <summary>Resends all the state the local peer is responsible for (for a newcomer).</summary>
		internal static void ResendOwnedState()
		{
			foreach ( var h in new List<VrcUdonHost>( VrcUdonHost.All ) )
			{
				if ( !SboxApi.Alive( h ) || !h.Started || h.Program == null || !h.Program.HasSyncedVariables ) continue;
				if ( h.SyncKind == VrcSyncKind.None ) continue;
				if ( IsLocalOwner( h.GameObject ) ) h.SerializeNow( false );
			}
			foreach ( var os in new List<VrcObjectSyncComponent>( VrcObjectSyncComponent.All ) )
				if ( SboxApi.Alive( os ) && IsLocalOwner( os.GameObject ) ) os.__SendNow( true );
			foreach ( var pk in new List<VrcPickupComponent>( VrcPickupComponent.All ) )
				if ( SboxApi.Alive( pk ) && pk.HeldLocally ) SendPickup( pk, LocalPlayerId );
			foreach ( var st in new List<VrcStationComponent>( VrcStationComponent.All ) )
				if ( SboxApi.Alive( st ) && st.SeatedPlayerId >= 0 && st.SeatedPlayerId == LocalPlayerId ) SendStation( st, LocalPlayerId, true );
		}

		// =========================== Transforms (VRCObjectSync) ===========================
		internal static void SendTransform( VrcObjectSyncComponent c, global::Vector3 pos, global::Rotation rot, global::Vector3 vel, global::Vector3 angVel, bool snap )
		{
			if ( !Online || !TryGetKey( c, out int objId, out int ord ) ) return;
			VrcNetworkHub.Instance.RpcTransform( objId, ord, pos, rot, vel, angVel, snap );
		}
		internal static void ReceiveTransform( int objId, int ord, global::Vector3 pos, global::Rotation rot, global::Vector3 vel, global::Vector3 angVel, bool snap, bool fromLocal )
		{
			if ( fromLocal ) return;
			var c = Resolve<VrcObjectSyncComponent>( objId, ord );
			c?.__ReceiveTransform( pos, rot, vel, angVel, snap );
		}

		// =========================== Pickups ===========================
		internal static void SendPickup( VrcPickupComponent p, int holderId )
		{
			if ( !Online || !TryGetKey( p, out int objId, out int ord ) ) { p.__SetHolder( holderId ); return; }
			VrcNetworkHub.Instance.RpcPickup( objId, ord, holderId );
		}
		internal static void ReceivePickup( int objId, int ord, int holderId )
		{
			var p = Resolve<VrcPickupComponent>( objId, ord );
			p?.__SetHolder( holderId );
		}

		// =========================== Stations ===========================
		internal static void SendStation( VrcStationComponent s, int playerId, bool enter )
		{
			if ( !Online || !TryGetKey( s, out int objId, out int ord ) ) { s.__SetSeated( playerId, enter ); return; }
			VrcNetworkHub.Instance.RpcStation( objId, ord, playerId, enter );
		}
		internal static void ReceiveStation( int objId, int ord, int playerId, bool enter )
		{
			var s = Resolve<VrcStationComponent>( objId, ord );
			s?.__SetSeated( playerId, enter );
		}

		// =========================== Teleportation ===========================
		public static void Teleport( VRCPlayerApi player, global::Vector3 pos, global::Rotation rot )
		{
			if ( player == null ) return;
			if ( player.isLocal || !Online ) { VrcPlayer.Local?.Teleport( pos, rot ); return; }
			VrcNetworkHub.Instance.RpcTeleport( player.playerId, pos, rot );
		}
		internal static void ReceiveTeleport( int playerId, global::Vector3 pos, global::Rotation rot )
		{
			if ( playerId == LocalPlayerId ) VrcPlayer.Local?.Teleport( pos, rot );
		}

		// =========================== Server time ===========================
		static float s_serverTimeOffset;
		internal static void ApplyServerTime( float hostRealNow )
		{
			if ( SboxApi.NetIsHost ) { s_serverTimeOffset = 0f; return; }
			s_serverTimeOffset = hostRealNow - SboxApi.RealNow;
		}
		public static double ServerTimeSeconds => SboxApi.RealNow + s_serverTimeOffset;
	}
}
