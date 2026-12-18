using System.Collections.Generic;
using System.Text.Json.Nodes;

// Finding the TV behind a screen (SPEC §9.11).
//  * world.json "extensions.tvControls" (written by TvControlsExporter) lists every TV controller with its screen objects;
//  * without it (older exports), a looked-at object is a screen when a known controller or a video player lives in its
//    own subtree or in the subtree of one of its two closest ancestors, and the objects on the way are named like a screen.

namespace VRC2Sbox.Extensions.Video.UI
{
	public static class TvRegistry
	{
		/// <summary>Screen object → controller object (from the exporter).</summary>
		static readonly Dictionary<Sandbox.GameObject, Sandbox.GameObject> s_screens = new();
		static readonly Dictionary<Sandbox.GameObject, TvBackend> s_backends = new();
		static readonly List<TvBackend> s_all = new();
		static float s_nextScan;

		/// <summary>True when the world was exported with the TV controls extension (exact screen list).</summary>
		public static bool HasExportedScreens => s_screens.Count > 0;

		public static void RegisterScreen( Sandbox.GameObject screen, Sandbox.GameObject controller )
		{
			if ( SboxApi.Alive( screen ) && SboxApi.Alive( controller ) ) s_screens[screen] = controller;
		}

		public static void Reset()
		{
			s_screens.Clear();
			s_backends.Clear();
			s_all.Clear();
			s_nextScan = 0f;
		}

		/// <summary>Every known TV controller of the scene (rescanned every 2 s).</summary>
		public static IReadOnlyList<TvBackend> All
		{
			get
			{
				if ( SboxApi.Now >= s_nextScan )
				{
					s_nextScan = SboxApi.Now + 2f;
					s_all.Clear();
					foreach ( var h in VrcUdonHost.All )
					{
						if ( !SboxApi.Alive( h ) || KindOf( h ) == null ) continue;
						var b = BackendFor( h.GameObject );
						if ( b != null && !s_all.Contains( b ) ) s_all.Add( b );
					}
				}
				return s_all;
			}
		}

		/// <summary>Controller kind of a host: "ProTV3", "ProTV2", "USharpVideo" or null.</summary>
		public static string KindOf( VrcUdonHost h )
		{
			switch ( UdonTarget.ShortName( h ) )
			{
				case "TVManager":
				{
					string full = UdonTarget.FullName( h ) ?? "";
					// ProTV 3 (ArchiTech.ProTV.TVManager); a VM program only carries its asset name.
					return full.Contains( "ProTV" ) || full == "TVManager" ? "ProTV3" : null;
				}
				case "TVManagerV2": return "ProTV2";
				case "USharpVideoPlayer": return "USharpVideo";
			}
			return null;
		}

		/// <summary>Back-end of the controller (or raw player) on this object, or null.</summary>
		public static TvBackend BackendFor( Sandbox.GameObject go )
		{
			if ( !SboxApi.Alive( go ) ) return null;
			if ( s_backends.TryGetValue( go, out var cached ) && cached.IsValid ) return cached;
			TvBackend b = null;
			foreach ( var h in go.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) )
			{
				switch ( KindOf( h ) )
				{
					case "ProTV3": b = new ProTv3Backend( new UdonTarget( h ) ); break;
					case "ProTV2": b = new ProTv2Backend( new UdonTarget( h ) ); break;
					case "USharpVideo": b = new USharpVideoBackend( new UdonTarget( h ) ); break;
				}
				if ( b != null ) break;
			}
			if ( b == null )
			{
				var p = SboxApi.GetComponent<VrcVideoPlayerComponent>( go );
				if ( p != null ) b = new RawPlayerBackend( p );
			}
			if ( b != null ) s_backends[go] = b;
			return b;
		}

		/// <summary>TV shown by (or controlled from) the looked-at object, or null.</summary>
		public static TvBackend Find( Sandbox.GameObject hit )
		{
			if ( !SboxApi.Alive( hit ) ) return null;

			// 1. exported screen list
			if ( s_screens.Count > 0 )
			{
				var cur = hit;
				for ( int i = 0; i < 8 && SboxApi.Alive( cur ); i++, cur = cur.Parent )
					if ( s_screens.TryGetValue( cur, out var ctrl ) ) return BackendFor( ctrl ) ?? FindIn( ctrl, 3 );
				return null; // the export lists every screen: anything else is not one
			}

			// 2. heuristic
			var node = hit;
			bool named = LooksLikeScreen( hit );
			for ( int level = 0; level <= 2 && SboxApi.Alive( node ); level++ )
			{
				if ( level > 0 && !named ) return null;
				var b = FindIn( node, level == 0 ? 2 : 4 );
				if ( b != null ) return b;
				node = node.Parent;
				if ( SboxApi.Alive( node ) && LooksLikeScreen( node ) ) named = true;
			}
			return null;
		}

		static bool LooksLikeScreen( Sandbox.GameObject go )
		{
			string n = (go?.Name ?? "").ToLowerInvariant();
			return n.Contains( "screen" ) || n.Contains( "video" ) || n.Contains( "tv" ) || n.Contains( "display" ) || n.Contains( "monitor" ) || n.Contains( "player" );
		}

		/// <summary>Known controller first, then a raw player (preferring a controller above that player).</summary>
		static TvBackend FindIn( Sandbox.GameObject root, int maxDepth )
		{
			Sandbox.GameObject rawGo = null;
			var queue = new Queue<(Sandbox.GameObject go, int depth)>();
			queue.Enqueue( (root, 0) );
			while ( queue.Count > 0 )
			{
				var (go, depth) = queue.Dequeue();
				if ( !SboxApi.Alive( go ) ) continue;
				foreach ( var h in go.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) )
					if ( KindOf( h ) != null ) return BackendFor( go );
				if ( rawGo == null && SboxApi.GetComponent<VrcVideoPlayerComponent>( go ) != null ) rawGo = go;
				if ( depth < maxDepth )
					foreach ( var c in go.Children ) queue.Enqueue( (c, depth + 1) );
			}
			if ( rawGo == null ) return null;
			// a player inside a ProTV / USharpVideo prefab belongs to that controller
			var up = rawGo.Parent;
			for ( int i = 0; i < 4 && SboxApi.Alive( up ); i++, up = up.Parent )
			{
				foreach ( var h in up.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) )
					if ( KindOf( h ) != null ) return BackendFor( up );
				foreach ( var c in up.Children )
					foreach ( var h in c.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) )
						if ( KindOf( h ) != null ) return BackendFor( c );
			}
			return BackendFor( rawGo );
		}
	}

	/// <summary>world.json "extensions.tvControls": <c>{ "tvs": [ { "controller": id, "kind": "...", "screens": [id…] } ] }</c>.</summary>
	public sealed class TvControlsWorldExtension : IVrcWorldExtension
	{
		public string Key => "tvControls";

		public void OnWorldLoaded( JsonObject section, VrcLoadContext ctx )
		{
			TvRegistry.Reset();
			if ( section?["tvs"] is not JsonArray tvs ) return;
			int screens = 0;
			foreach ( var n in tvs )
			{
				if ( n is not JsonObject tv ) continue;
				var ctrl = Resolve( tv["controller"], ctx );
				if ( ctrl == null ) continue;
				if ( tv["screens"] is JsonArray arr )
					foreach ( var s in arr )
					{
						var go = Resolve( s, ctx );
						if ( go == null ) continue;
						TvRegistry.RegisterScreen( go, ctrl );
						screens++;
					}
			}
			Log.Info( $"[VRC2Sbox] TV controls: {tvs.Count} TV(s), {screens} screen(s). Look at a screen and press E (use)." );
		}

		static Sandbox.GameObject Resolve( JsonNode n, VrcLoadContext ctx )
		{
			if ( n == null || ctx?.ResolveObject == null ) return null;
			int id;
			try { id = n.GetValue<int>(); } catch ( System.Exception ) { return null; }
			var go = ctx.ResolveObject( id );
			return SboxApi.Alive( go ) ? go : null;
		}
	}
}
