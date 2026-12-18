using System.Collections.Generic;

namespace VRC2Sbox
{
	/// <summary>
	/// Global state of the loaded world (filled by VrcWorldLoader, agent 3).
	/// </summary>
	public static class VrcWorldRuntime
	{
		/// <summary>export id → native object.</summary>
		public static readonly Dictionary<int, Sandbox.GameObject> Objects = new();
		/// <summary>Inverse of <see cref="Objects"/> (filled on demand and by RegisterWorldObject).</summary>
		internal static readonly Dictionary<Sandbox.GameObject, int> Ids = new();

		/// <summary>World root (the loader's object). Its direct children are Unity "roots" (transform.parent == null).</summary>
		public static Sandbox.GameObject Root;
		public static string WorldName;

		/// <summary>Respawn height (Unity Y, meters).</summary>
		public static float RespawnHeight = -100f;
		/// <summary>Spawn points (native objects, in descriptor order).</summary>
		public static readonly List<Sandbox.GameObject> Spawns = new();
		/// <summary>"Sequential" | "Random" | "Demo".</summary>
		public static string SpawnOrder = "Sequential";

		/// <summary>Sandbox.Time.Now when the world started (base for UnityEngine.Time.time).</summary>
		public static float StartTime;
		public static float RealStartTime;

		/// <summary>True during construction: VrcUdonHosts wait for it to finish before _start.</summary>
		public static bool Loading;
		/// <summary>True once the world is fully built (the loader calls <see cref="MarkLoaded"/>).</summary>
		public static bool Loaded { get; private set; }

		/// <summary>To be called by the loader before building the world.</summary>
		public static void BeginLoad( Sandbox.GameObject root, string worldName )
		{
			Reset();
			Root = root;
			WorldName = worldName;
			Loading = true;
			StartTime = SboxApi.Now;
			RealStartTime = SboxApi.RealNow;
		}

		/// <summary>To be called by the loader once everything is built and resolved: releases the _start calls.</summary>
		public static void MarkLoaded()
		{
			// World objects are recreated by every peer: never included in network snapshots.
			if ( SboxApi.Alive( Root ) )
				foreach ( var c in new List<Sandbox.GameObject>( Root.Children ) ) MarkLocalRecursive( c );
			Loading = false;
			Loaded = true;
		}

		static void MarkLocalRecursive( Sandbox.GameObject go )
		{
			if ( !SboxApi.Alive( go ) ) return;
			try { SboxApi.MakeLocalOnly( go ); } catch ( System.Exception ) { }
			foreach ( var c in go.Children ) MarkLocalRecursive( c );
		}

		public static void Reset()
		{
			Objects.Clear();
			Ids.Clear();
			Spawns.Clear();
			Root = null;
			WorldName = null;
			RespawnHeight = -100f;
			SpawnOrder = "Sequential";
			Loading = false;
			Loaded = false;
			StartTime = SboxApi.Now;
			RealStartTime = SboxApi.RealNow;
			VrcNetworkSetup.ClearRegistrations();
			UnityEngine.Object.__ClearCaches();
		}

		/// <summary>Export id of a native object, or -1.</summary>
		public static int GetId( Sandbox.GameObject go )
		{
			if ( go == null ) return -1;
			if ( Ids.TryGetValue( go, out var id ) ) return id;
			if ( Ids.Count < Objects.Count )
			{
				foreach ( var kv in Objects )
					if ( kv.Value != null ) Ids[kv.Value] = kv.Key;
				if ( Ids.TryGetValue( go, out id ) ) return id;
			}
			return -1;
		}

		public static Sandbox.GameObject GetObject( int id ) => Objects.TryGetValue( id, out var go ) ? go : null;

		/// <summary>Is the object a Unity "root" (parent = scene or world root)?</summary>
		public static bool IsWorldRootParent( Sandbox.GameObject parent )
		{
			if ( parent == null ) return true;
			if ( parent is Sandbox.Scene ) return true;
			if ( Root != null && parent == Root ) return true;
			return false;
		}
	}

	/// <summary>
	/// Network entry point for the loader: see the header of VrcUdonHost.cs for the approach.
	/// </summary>
	public static class VrcNetworkSetup
	{
		static readonly HashSet<int> s_networked = new();

		/// <summary>
		/// Declares a world object as network-bearing (synced VrcUdonHost, VRCObjectSync, pickup…).
		/// No NetworkSpawn: all messages go through the VrcNetworkHub (scene object) with this id.
		/// </summary>
		public static void RegisterWorldObject( Sandbox.GameObject go, int exportId )
		{
			if ( go == null ) return;
			VrcWorldRuntime.Objects[exportId] = go;
			VrcWorldRuntime.Ids[go] = exportId;
			s_networked.Add( exportId );
		}

		public static bool IsNetworked( int exportId ) => s_networked.Contains( exportId );
		internal static void ClearRegistrations() => s_networked.Clear();
	}
}
