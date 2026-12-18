using System;
using System.Collections.Generic;

namespace VRC2Sbox.Udon;

/// <summary>
/// Touch points with the Unity/VRChat shim used by the VM, the decoder and the loader.
/// Isolated here so that an API mismatch only needs fixing in one place.
/// </summary>
public static class UdonInterop
{
	public static UnityEngine.GameObject WrapGameObject( Sandbox.GameObject go ) =>
		go == null ? null : UnityEngine.GameObject.Wrap( go );

	/// <summary><c>VRC.Udon.UdonBehaviour</c> wrapper of a host (stable identity through the shim's factory).</summary>
	public static VRC.Udon.UdonBehaviour WrapHost( VrcUdonHost host ) =>
		host == null ? null : UnityEngine.Component.WrapNative( host ) as VRC.Udon.UdonBehaviour;

	/// <summary>Value of <c>self</c> for an owner: GameObject, Transform or UdonBehaviour.</summary>
	public static object ResolveSelf( VrcUdonHost host, string kind )
	{
		if ( host == null ) return null;
		var go = WrapGameObject( host.GameObject );
		switch ( kind )
		{
			case "Transform": return go?.transform;
			case "UdonBehaviour":
			case "IUdonEventReceiver":
			case "Component":
			case "Behaviour":
				return WrapHost( host );
			default: return go;
		}
	}

	/// <summary>Loads an exported asset and wraps it in the matching shim type.</summary>
	public static object LoadAsset( string kind, string path )
	{
		if ( string.IsNullOrEmpty( path ) ) return null;
		try
		{
			switch ( kind )
			{
				case "AudioClip": return new UnityEngine.AudioClip( path );
				case "Material": return new UnityEngine.Material( path );
				// Textures: path to the source image (.png/.jpg/.tga), not a .vtex
				case "Texture": return new UnityEngine.Texture( LoadImageTexture( path ) );
				case "Texture2D": return new UnityEngine.Texture2D( LoadImageTexture( path ) );
				case "Mesh": return new UnityEngine.Mesh( path );
				default:
					SboxApi.WarnOnce( "assetkind:" + kind, $"Unhandled asset kind: {kind} ({path})" );
					return null;
			}
		}
		catch ( Exception e )
		{
			SboxApi.WarnOnce( "asset:" + path, $"Asset not loaded: {path} ({e.Message})" );
			return null;
		}
	}

	/// <summary>Loads a raw image from the mounted assets (best effort).</summary>
	static Sandbox.Texture LoadImageTexture( string path )
	{
		try
		{
			// s&box API: verify — Texture.Load(BaseFileSystem, string, bool warnOnMissing)
			var t = Sandbox.Texture.Load( Sandbox.FileSystem.Mounted, path, false );
			if ( t != null ) return t;
		}
		catch ( Exception ) { }
		try { return SboxApi.LoadTexture( path ); }
		catch ( Exception ) { return null; }
	}

	// ------------------------------------------------------------------ components by type name

	/// <summary>GetComponent(typeName) on a shim GameObject (UdonBehaviour, UdonSharp classes and Unity types).</summary>
	public static object GetComponentByTypeName( UnityEngine.GameObject go, string typeName )
	{
		if ( go is null || string.IsNullOrEmpty( typeName ) ) return null;
		var c = go.GetComponent( new VRC2Sbox.TypeRef { Name = typeName } );
		if ( c != null ) return c;
		foreach ( var x in AllComponents( go ) )
			if ( UdonTypes.IsInstanceOf( x, typeName ) ) return x;
		return null;
	}

	static IEnumerable<object> AllComponents( UnityEngine.GameObject go )
	{
		foreach ( var c in go.__AllComponents() ) if ( c is not null ) yield return c;
	}

	/// <summary>Generic component query ("Udon" style: the type is passed as a <see cref="VRC2Sbox.TypeRef"/>).</summary>
	public enum Query { Self, Children, Parent }

	public static object FindComponent( object target, string typeName, Query q, bool includeInactive )
	{
		var list = FindComponents( target, typeName, q, includeInactive, true );
		return list.Count > 0 ? list[0] : null;
	}

	public static Array FindComponentsArray( object target, string typeName, Query q, bool includeInactive )
	{
		var list = FindComponents( target, typeName, q, includeInactive, false );
		var arr = UdonTypes.NewArray( typeName ?? "UnityEngine.Component", list.Count );
		for ( int i = 0; i < list.Count; i++ ) UdonTypes.SetArrayElement( arr, i, list[i] );
		return arr;
	}

	public static List<object> FindComponents( object target, string typeName, Query q, bool includeInactive, bool firstOnly )
	{
		var result = new List<object>();
		var go = AsGameObject( target );
		if ( go is null ) return result;
		typeName ??= "UnityEngine.Component";

		// GameObject/Transform requested as a "component"
		if ( typeName == "UnityEngine.Transform" || typeName == "UnityEngine.GameObject" )
		{
			IEnumerable<UnityEngine.GameObject> gos = q switch
			{
				Query.Self => new[] { go },
				Query.Children => SelfAndDescendants( go, includeInactive ),
				_ => SelfAndAncestors( go ),
			};
			foreach ( var g in gos )
			{
				result.Add( typeName == "UnityEngine.Transform" ? g.transform : g );
				if ( firstOnly ) break;
			}
			return result;
		}

		IEnumerable<UnityEngine.GameObject> scope = q switch
		{
			Query.Self => new[] { go },
			Query.Children => SelfAndDescendants( go, includeInactive ),
			_ => SelfAndAncestors( go ),
		};
		foreach ( var g in scope )
		{
			foreach ( var c in AllComponents( g ) )
			{
				if ( !UdonTypes.IsInstanceOf( c, typeName ) ) continue;
				result.Add( c );
				if ( firstOnly ) return result;
			}
		}
		return result;
	}

	public static UnityEngine.GameObject AsGameObject( object o ) => o switch
	{
		UnityEngine.GameObject g => g,
		UnityEngine.Component c => c.gameObject,
		_ => null,
	};

	static IEnumerable<UnityEngine.GameObject> SelfAndDescendants( UnityEngine.GameObject go, bool includeInactive )
	{
		if ( !includeInactive && !go.activeInHierarchy ) yield break;
		var stack = new Stack<UnityEngine.Transform>();
		stack.Push( go.transform );
		while ( stack.Count > 0 )
		{
			var t = stack.Pop();
			var g = t.gameObject;
			if ( !includeInactive && !g.activeSelf ) continue;
			yield return g;
			for ( int i = t.childCount - 1; i >= 0; i-- ) stack.Push( t.GetChild( i ) );
		}
	}

	static IEnumerable<UnityEngine.GameObject> SelfAndAncestors( UnityEngine.GameObject go )
	{
		var t = go.transform;
		while ( t != null )
		{
			yield return t.gameObject;
			t = t.parent;
		}
	}

	// ------------------------------------------------------------------ IUdonEventReceiver / UdonSharpBehaviour

	/// <summary>Event receiver: shim UdonBehaviour or UdonSharp instance.</summary>
	public static VRC.Udon.Common.Interfaces.IUdonEventReceiver Receiver( object o )
	{
		if ( o is VRC.Udon.Common.Interfaces.IUdonEventReceiver r ) return r;
		if ( o is UdonSharp.UdonSharpBehaviour usb && usb.__Host != null ) return WrapHost( usb.__Host );
		if ( o is UnityEngine.GameObject go ) return go.GetComponent<VRC.Udon.UdonBehaviour>();
		return null;
	}

	static VRC.Udon.Common.Interfaces.IUdonEventReceiver Need( object o )
	{
		var r = Receiver( o );
		if ( r == null ) throw new NullReferenceException( "Target UdonBehaviour is null or invalid" );
		return r;
	}

	public static void SendCustomEvent( object target, string name ) => Need( target ).SendCustomEvent( name );

	public static void SendCustomNetworkEvent( object target, int netTarget, string name ) =>
		Need( target ).SendCustomNetworkEvent( (VRC.Udon.Common.Interfaces.NetworkEventTarget)netTarget, name );

	public static void SendCustomEventDelayedSeconds( object target, string name, float delay, int timing ) =>
		Need( target ).SendCustomEventDelayedSeconds( name, delay, (VRC.Udon.Common.Enums.EventTiming)timing );

	public static void SendCustomEventDelayedFrames( object target, string name, int frames, int timing ) =>
		Need( target ).SendCustomEventDelayedFrames( name, frames, (VRC.Udon.Common.Enums.EventTiming)timing );

	public static object GetProgramVariable( object target, string name ) => Need( target ).GetProgramVariable( name );
	public static void SetProgramVariable( object target, string name, object value ) => Need( target ).SetProgramVariable( name, value );
	public static void RequestSerialization( object target ) => Need( target ).RequestSerialization();

	public static bool GetEnabled( object target ) => target is UnityEngine.Behaviour b ? b.enabled : Need( target ).enabled;
	public static void SetEnabled( object target, bool v )
	{
		if ( target is UnityEngine.Behaviour b ) b.enabled = v;
		else Need( target ).enabled = v;
	}

	public static bool GetDisableInteractive( object target ) => Need( target ).DisableInteractive;
	public static void SetDisableInteractive( object target, bool v ) => Need( target ).DisableInteractive = v;
	public static string GetInteractionText( object target ) => Need( target ).InteractionText;
	public static void SetInteractionText( object target, string v ) => Need( target ).InteractionText = v;

	/// <summary>Declared .NET type of a program variable (VM: heap type; otherwise the runtime type).</summary>
	public static VRC2Sbox.TypeRef GetProgramVariableType( object target, string name )
	{
		var r = Receiver( target );
		if ( r is VRC.Udon.UdonBehaviour ub && ub.Host?.Program is UdonVm vm )
		{
			var t = vm.GetVariableType( name );
			if ( t != null ) return new VRC2Sbox.TypeRef { Name = t };
		}
		var v = r?.GetProgramVariable( name );
		return v == null ? null : new VRC2Sbox.TypeRef { Name = UdonTypes.RuntimeTypeName( v ) };
	}
}
