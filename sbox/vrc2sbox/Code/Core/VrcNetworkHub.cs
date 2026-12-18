namespace VRC2Sbox
{
	/// <summary>
	/// Single network router (see the header of VrcUdonHost.cs). Must be on a networked SCENE object
	/// (NetworkMode = Object), typically the same one as VrcWorldLoader + VrcNetworkBootstrap
	/// (VrcNetworkBootstrap creates it if missing).
	/// Broadcast RPCs also run on the sender: "fromLocal" lets it ignore them.
	/// </summary>
	public sealed class VrcNetworkHub : Sandbox.Component
	{
		public static VrcNetworkHub Instance { get; private set; }

		float m_NextServerTime;
		bool m_StateRequested;

		protected override void OnAwake()
		{
			Instance = this;
		}

		protected override void OnDestroy()
		{
			if ( Instance == this ) Instance = null;
		}

		// s&box API: verify — Rpc.Caller (Connection), Connection.Id / IsHost
		static bool CallerIsLocal()
		{
			var c = Sandbox.Rpc.Caller;
			if ( c == null ) return true;
			return c.Id == SboxApi.LocalConnectionId;
		}
		static bool CallerIsHost()
		{
			var c = Sandbox.Rpc.Caller;
			return c == null || c.IsHost;
		}

		protected override void OnUpdate()
		{
			if ( !SboxApi.NetActive ) return;
			if ( SboxApi.NetIsHost )
			{
				if ( SboxApi.RealNow >= m_NextServerTime )
				{
					m_NextServerTime = SboxApi.RealNow + 2f;
					RpcServerTime( SboxApi.RealNow );
				}
			}
			else if ( !m_StateRequested && VrcWorldRuntime.Loaded && VrcNet.LocalPlayerId >= 0 )
			{
				m_StateRequested = true;
				RpcRequestState();
			}
		}

		// ------------------------------------------------------------------ players / state
		[Sandbox.Rpc.Broadcast]
		public void RpcPlayerList( string json )
		{
			if ( !CallerIsHost() ) return;
			VrcNet.ApplyPlayerList( VrcNet.DecodePlayers( json ) );
		}

		[Sandbox.Rpc.Broadcast]
		public void RpcRequestState()
		{
			if ( CallerIsLocal() ) return;
			if ( SboxApi.NetIsHost )
			{
				VrcNet.HostBroadcastPlayers();
				RpcOwners( VrcNet.EncodeOwners() );
				RpcServerTime( SboxApi.RealNow );
			}
			VrcNet.ResendOwnedState();
		}

		[Sandbox.Rpc.Broadcast]
		public void RpcOwners( string json )
		{
			if ( !CallerIsHost() || CallerIsLocal() ) return;
			VrcNet.ApplyOwners( json );
		}

		[Sandbox.Rpc.Broadcast]
		public void RpcSetOwner( int objId, int playerId ) => VrcNet.ApplyOwner( objId, playerId );

		[Sandbox.Rpc.Broadcast]
		public void RpcServerTime( float hostRealNow )
		{
			if ( !CallerIsHost() ) return;
			VrcNet.ApplyServerTime( hostRealNow );
		}

		// ------------------------------------------------------------------ Udon
		[Sandbox.Rpc.Broadcast]
		public void RpcEvent( int objId, int ordinal, string evt, int target, string args )
			=> VrcNet.ReceiveEvent( objId, ordinal, evt, target, args, CallerIsLocal() );

		[Sandbox.Rpc.Broadcast]
		public void RpcSync( int objId, int ordinal, string payload )
			=> VrcNet.ReceiveSync( objId, ordinal, payload, CallerIsLocal() );

		// ------------------------------------------------------------------ objects
		// s&box API: verify — NetFlags.Unreliable
		[Sandbox.Rpc.Broadcast( Sandbox.NetFlags.Unreliable )]
		public void RpcTransform( int objId, int ordinal, global::Vector3 pos, global::Rotation rot, global::Vector3 vel, global::Vector3 angVel, bool snap )
			=> VrcNet.ReceiveTransform( objId, ordinal, pos, rot, vel, angVel, snap, CallerIsLocal() );

		[Sandbox.Rpc.Broadcast]
		public void RpcPickup( int objId, int ordinal, int holderId ) => VrcNet.ReceivePickup( objId, ordinal, holderId );

		[Sandbox.Rpc.Broadcast]
		public void RpcStation( int objId, int ordinal, int playerId, bool enter ) => VrcNet.ReceiveStation( objId, ordinal, playerId, enter );

		[Sandbox.Rpc.Broadcast]
		public void RpcTeleport( int playerId, global::Vector3 pos, global::Rotation rot ) => VrcNet.ReceiveTeleport( playerId, pos, rot );
	}
}
