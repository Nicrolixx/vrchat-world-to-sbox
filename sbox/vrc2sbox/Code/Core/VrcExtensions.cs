using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

// =====================================================================================
// Extension points for third-party world systems (VRC Light Volumes, AudioLink, ...). See docs/SPEC.md §9.
//
//  * IVrcComponentFactory : creates the s&box component for a world.json component "type" that the core loader
//    doesn't know. Discovered automatically through TypeLibrary (no registration needed).
//  * IVrcWorldExtension   : receives world.json "extensions"[Key] once all objects exist.
//  * IUnityWrappable      : lets a custom s&box component expose a UnityEngine.Component wrapper, so scripts
//    (UdonSharp and Udon VM) can reference it through GetComponent / serialized fields.
//  * VrcShaderGlobals     : global shader attributes (textures, buffers, floats) pushed to every camera each frame.
// =====================================================================================

namespace VRC2Sbox
{
	/// <summary>A custom s&amp;box component that scripts can see as a UnityEngine.Component.</summary>
	public interface IUnityWrappable
	{
		UnityEngine.Component CreateUnityWrapper();
	}

	/// <summary>Services offered by the loader to extensions.</summary>
	public sealed class VrcLoadContext
	{
		/// <summary>Resource folder of the world (e.g. "vrcworld/myworld").</summary>
		public string WorldDir;
		/// <summary>Export id → GameObject (valid once all objects are built).</summary>
		public Func<int, Sandbox.GameObject> ResolveObject;
		/// <summary>Decodes a SPEC §4 VALUE (references resolved). Only valid during Resolve / OnWorldLoaded.</summary>
		public Func<JsonNode, object> DecodeValue;
		/// <summary>The loader's root object.</summary>
		public Sandbox.GameObject Root;
	}

	/// <summary>Creates the s&amp;box component of a world.json component type (SPEC §9).</summary>
	public interface IVrcComponentFactory
	{
		/// <summary>world.json component "type" handled by this factory.</summary>
		string Type { get; }

		/// <summary>Step 2 of the load (objects exist but are disabled, references can't be decoded yet).
		/// Return the created component (it becomes the target of references to this component index), or null.</summary>
		Sandbox.Component Create( Sandbox.GameObject go, JsonObject json, VrcLoadContext ctx );

		/// <summary>Called after every object, component and Udon host exists: decode references here.</summary>
		void Resolve( Sandbox.Component created, JsonObject json, VrcLoadContext ctx );
	}

	/// <summary>Receives a world-level section of world.json "extensions".</summary>
	public interface IVrcWorldExtension
	{
		string Key { get; }
		void OnWorldLoaded( JsonObject section, VrcLoadContext ctx );
	}

	public static class VrcExtensions
	{
		static Dictionary<string, IVrcComponentFactory> s_factories;
		static List<IVrcWorldExtension> s_world;

		static void Init()
		{
			if ( s_factories != null ) return;
			s_factories = new Dictionary<string, IVrcComponentFactory>();
			s_world = new List<IVrcWorldExtension>();
			// s&box API: verify — TypeLibrary.GetTypes<T>() / TypeDescription.IsAbstract / IsInterface / Create<T>()
			foreach ( var td in Sandbox.TypeLibrary.GetTypes<IVrcComponentFactory>() )
			{
				if ( td.IsAbstract || td.IsInterface ) continue;
				try
				{
					var f = td.Create<IVrcComponentFactory>();
					if ( f != null && !string.IsNullOrEmpty( f.Type ) ) s_factories[f.Type] = f;
				}
				catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] extension factory {td.Name}: {e.Message}" ); }
			}
			foreach ( var td in Sandbox.TypeLibrary.GetTypes<IVrcWorldExtension>() )
			{
				if ( td.IsAbstract || td.IsInterface ) continue;
				try
				{
					var x = td.Create<IVrcWorldExtension>();
					if ( x != null ) s_world.Add( x );
				}
				catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] world extension {td.Name}: {e.Message}" ); }
			}
		}

		public static IVrcComponentFactory GetFactory( string type )
		{
			Init();
			return type != null && s_factories.TryGetValue( type, out var f ) ? f : null;
		}

		public static IReadOnlyList<IVrcWorldExtension> WorldExtensions
		{
			get { Init(); return s_world; }
		}
	}

	/// <summary>
	/// Global shader attributes shared by the VRC2Sbox shaders (Light Volumes, AudioLink...). Values are stored here
	/// and applied to the RenderAttributes of every camera of the active scene each frame by <see cref="VrcFrameSystem"/>
	/// (call <see cref="ApplyToScene"/> yourself if you render outside of it).
	/// </summary>
	public static class VrcShaderGlobals
	{
		static readonly Dictionary<string, object> s_values = new();
		public static int Version { get; private set; }

		public static void Set( string name, float v ) { s_values[name] = v; Version++; }
		public static void Set( string name, int v ) { s_values[name] = v; Version++; }
		public static void Set( string name, bool v ) { s_values[name] = v; Version++; }
		public static void Set( string name, global::Vector4 v ) { s_values[name] = v; Version++; }
		public static void Set( string name, global::Vector3 v ) { s_values[name] = v; Version++; }
		public static void Set( string name, Sandbox.Texture v ) { s_values[name] = v; Version++; }
		/// <summary>Structured buffer (Sandbox.GpuBuffer&lt;T&gt;).</summary>
		public static void SetBuffer( string name, object gpuBuffer ) { s_values[name] = gpuBuffer; Version++; }
		public static void Remove( string name ) { if ( s_values.Remove( name ) ) Version++; }
		public static void Clear() { s_values.Clear(); Version++; }

		public static bool TryGet( string name, out object v ) => s_values.TryGetValue( name, out v );

		public static void ApplyToScene( Sandbox.Scene scene )
		{
			if ( scene == null || s_values.Count == 0 ) return;
			foreach ( var cam in scene.GetAllComponents<Sandbox.CameraComponent>() )
				Apply( cam );
		}

		// s&box API: verify — CameraComponent.RenderAttributes and RenderAttributes.Set overloads
		static void Apply( Sandbox.CameraComponent cam )
		{
			var ra = cam.RenderAttributes;
			if ( ra == null ) return;
			foreach ( var kv in s_values )
			{
				switch ( kv.Value )
				{
					case float f: ra.Set( kv.Key, f ); break;
					case int i: ra.Set( kv.Key, i ); break;
					case bool b: ra.Set( kv.Key, b ); break;
					case global::Vector4 v4: ra.Set( kv.Key, v4 ); break;
					case global::Vector3 v3: ra.Set( kv.Key, v3 ); break;
					case Sandbox.Texture t: ra.Set( kv.Key, t ); break;
					default: SboxApi.SetRenderAttributeBuffer( ra, kv.Key, kv.Value ); break;
				}
			}
		}
	}
}
