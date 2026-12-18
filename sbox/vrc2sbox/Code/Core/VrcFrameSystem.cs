using System.Collections.Generic;

namespace VRC2Sbox
{
	/// <summary>
	/// Per-scene system: frame counter (Time.frameCount), deferred actions (Destroy(obj, t)),
	/// and LateUpdate emulation (_lateUpdate + deferred EventTiming.LateUpdate events + sending serializations).
	/// </summary>
	// s&box API: verify — GameObjectSystem(Scene), Listen(Stage, int, Action, string), Stage.StartUpdate / FinishUpdate
	public sealed class VrcFrameSystem : Sandbox.GameObjectSystem
	{
		public static int FrameCount { get; private set; }
		/// <summary>True while dispatching _fixedUpdate (Time.deltaTime then returns fixedDeltaTime).</summary>
		public static bool InFixedUpdate { get; internal set; }

		struct Scheduled
		{
			public float Time;
			public System.Action Action;
		}
		static readonly List<Scheduled> s_scheduled = new();

		public VrcFrameSystem( Sandbox.Scene scene ) : base( scene )
		{
			Listen( Stage.StartUpdate, -1000, OnStartUpdate, "VRC2Sbox.StartUpdate" );
			Listen( Stage.FinishUpdate, 1000, OnFinishUpdate, "VRC2Sbox.LateUpdate" );
		}

		/// <summary>Runs <paramref name="action"/> after <paramref name="delay"/> seconds (game time).</summary>
		public static void Schedule( float delay, System.Action action )
		{
			if ( action == null ) return;
			s_scheduled.Add( new Scheduled { Time = SboxApi.Now + System.Math.Max( 0f, delay ), Action = action } );
		}

		void OnStartUpdate()
		{
			FrameCount++;
			if ( s_scheduled.Count == 0 ) return;
			float now = SboxApi.Now;
			var due = new List<System.Action>();
			for ( int i = s_scheduled.Count - 1; i >= 0; i-- )
			{
				if ( s_scheduled[i].Time <= now )
				{
					due.Add( s_scheduled[i].Action );
					s_scheduled.RemoveAt( i );
				}
			}
			for ( int i = due.Count - 1; i >= 0; i-- )
			{
				try { due[i](); }
				catch ( System.Exception e ) { Log.Error( "[VRC2Sbox] deferred action: " + e ); }
			}
		}

		void OnFinishUpdate()
		{
			try { VrcShaderGlobals.ApplyToScene( Scene ); }
			catch ( System.Exception e ) { SboxApi.WarnOnce( "shaderglobals", "shader globals: " + e.Message ); }
			var hosts = VrcUdonHost.All;
			if ( hosts.Count == 0 ) return;
			var copy = hosts.ToArray();
			foreach ( var h in copy )
			{
				if ( !SboxApi.Alive( h ) ) continue;
				h.LateTick();
			}
		}
	}
}
