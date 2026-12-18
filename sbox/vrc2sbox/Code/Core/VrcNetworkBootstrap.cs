using System.Collections.Generic;

namespace VRC2Sbox
{
	/// <summary>
	/// Network startup: creates the lobby if needed, assigns playerIds (host), creates one pawn per connection
	/// (PlayerController + VrcPlayer + VrcInteractor) and the local HUD. Put it on the VrcWorldLoader's scene object.
	/// Offline (lobby unavailable or disabled): a local player with id 1 and a local pawn.
	/// </summary>
	public sealed class VrcNetworkBootstrap : Sandbox.Component, Sandbox.Component.INetworkListener
	{
		[Property] public bool StartServer { get; set; } = true;
		[Property] public int MaxPlayers { get; set; } = 16;
		[Property] public string LobbyName { get; set; } = "VRChat World";
		/// <summary>Optional pawn prefab (must contain a PlayerController); otherwise a pawn is built.</summary>
		[Property] public Sandbox.GameObject PlayerPrefab { get; set; }
		/// <summary>Default VRChat speeds (walk 2 m/s, run 4 m/s, jump 3 m/s).</summary>
		[Property] public bool UseVrcLocomotion { get; set; } = true;
		[Property] public bool CreateHud { get; set; } = true;
		/// <summary>Delay before going offline if no lobby is active.</summary>
		[Property] public float OfflineFallbackDelay { get; set; } = 1.5f;

		float m_StartTime;
		bool m_Offline;
		readonly Dictionary<string, Sandbox.GameObject> m_Pawns = new();

		protected override void OnAwake()
		{
			// The hub lives on the same scene object.
			SboxApi.GetOrCreate<VrcNetworkHub>( GameObject );
			try
			{
				if ( !SboxApi.NetActive ) SboxApi.MakeNetworkObject( GameObject );
			}
			catch ( System.Exception e ) { Log.Warning( "[VRC2Sbox] NetworkMode: " + e.Message ); }
		}

		protected override void OnStart()
		{
			m_StartTime = SboxApi.RealNow;
			VrcNet.ResetAll();

			if ( CreateHud ) CreateHudObject();

			if ( !SboxApi.NetActive && StartServer )
			{
				try { SboxApi.CreateLobby( MaxPlayers, LobbyName ); }
				catch ( System.Exception e ) { Log.Warning( "[VRC2Sbox] cannot create lobby: " + e.Message ); }
			}

			if ( SboxApi.NetActive && SboxApi.NetIsHost )
				foreach ( var c in SboxApi.AllConnections ) HandleJoin( c );
		}

		protected override void OnUpdate()
		{
			if ( m_Offline || SboxApi.NetActive || VrcNet.LocalPlayerId >= 0 ) return;
			if ( SboxApi.RealNow - m_StartTime < OfflineFallbackDelay ) return;
			// No networking: solo mode.
			m_Offline = true;
			string name = "Player";
			try { name = SboxApi.LocalConnection?.DisplayName ?? name; } catch ( System.Exception ) { }
			VrcNet.RegisterOffline( name );
			SpawnPawn( null, "local" );
			Log.Info( "[VRC2Sbox] Offline mode (local player id 1)." );
		}

		void Sandbox.Component.INetworkListener.OnActive( Sandbox.Connection channel )
		{
			if ( !SboxApi.NetIsHost ) return;
			HandleJoin( channel );
		}

		void Sandbox.Component.INetworkListener.OnDisconnected( Sandbox.Connection channel )
		{
			if ( !SboxApi.NetIsHost || channel == null ) return;
			string key = channel.Id.ToString();
			VrcNet.HostRemoveConnection( key );
			if ( m_Pawns.TryGetValue( key, out var pawn ) )
			{
				m_Pawns.Remove( key );
				if ( SboxApi.Alive( pawn ) ) pawn.Destroy();
			}
		}

		void HandleJoin( Sandbox.Connection c )
		{
			if ( c == null ) return;
			string key = c.Id.ToString();
			VrcNet.HostAddConnection( key, c.DisplayName );
			if ( !m_Pawns.ContainsKey( key ) ) SpawnPawn( c, key );
		}

		void SpawnPawn( Sandbox.Connection owner, string key )
		{
			Sandbox.GameObject pawn;
			if ( SboxApi.Alive( PlayerPrefab ) )
			{
				pawn = SboxApi.Clone( PlayerPrefab );
				pawn.Enabled = true;
			}
			else
			{
				pawn = SboxApi.CreateGameObject( "VrcPlayer", true );
				pawn.Components.Create<Sandbox.PlayerController>();
			}
			pawn.Name = "Player - " + (owner?.DisplayName ?? "local");
			pawn.WorldPosition = SpawnPosition( m_Pawns.Count );
			var vp = SboxApi.GetOrCreate<VrcPlayer>( pawn );
			vp.UseVrcLocomotion = UseVrcLocomotion;
			SboxApi.GetOrCreate<VrcInteractor>( pawn );
			m_Pawns[key] = pawn;
			if ( owner != null && SboxApi.NetActive )
			{
				try { SboxApi.NetworkSpawn( pawn, owner ); }
				catch ( System.Exception e ) { Log.Error( "[VRC2Sbox] pawn NetworkSpawn failed: " + e.Message ); }
			}
		}

		static global::Vector3 SpawnPosition( int index )
		{
			var spawns = VrcWorldRuntime.Spawns;
			if ( spawns.Count > 0 )
			{
				var s = spawns[index % spawns.Count];
				if ( SboxApi.Alive( s ) ) return s.WorldPosition;
			}
			return global::Vector3.Zero + new global::Vector3( 0, 0, 10f );
		}

		void CreateHudObject()
		{
			try
			{
				var hud = SboxApi.CreateGameObject( "VrcHud", true );
				SboxApi.MakeLocalOnly( hud );
				hud.Components.Create<Sandbox.ScreenPanel>();
				hud.Components.Create<VrcHud>();
			}
			catch ( System.Exception e ) { Log.Warning( "[VRC2Sbox] HUD : " + e.Message ); }
		}
	}
}
