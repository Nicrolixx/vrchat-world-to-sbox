using System;
using System.Collections;
using System.Collections.Generic;

namespace VRC2Sbox.Udon;

/// <summary>
/// Description of a type known to the Udon runtime: full .NET name, Udon name (no dots),
/// typed array factory, default value, instance test and conversion.
/// No use of System.Reflection: everything is generated through closed generics.
/// </summary>
public sealed class UdonTypeInfo
{
	public string NetName;          // e.g. "UnityEngine.Vector3", "System.Single[]"
	public string UdonName;         // e.g. "UnityEngineVector3", "SystemSingleArray"
	public object Default;          // boxed default(T) (null for reference types)
	public Func<int, Array> NewArray;            // new T[n]
	public Func<object, bool> IsInstance;        // o is T
	public Func<object, object> Coerce;          // boxed VrcConvert.To<T>(o)
	public Action<Array, int, object> SetElem;   // ((T[])a)[i] = To<T>(v)  (a is a T[])
	public Func<Array, int, object> GetElem;     // ((T[])a)[i]
	public UdonTypeInfo ElementOf;               // for T[]: info of T
	public UdonTypeInfo ArrayOf;                 // for T: info of T[]
	public bool IsEnum;                          // enums are stored as int in the VM
}

/// <summary>Table of known types, indexed by .NET name and by Udon name.</summary>
public static class UdonTypes
{
	static readonly Dictionary<string, UdonTypeInfo> _byNet = new( StringComparer.Ordinal );
	static readonly Dictionary<string, UdonTypeInfo> _byUdon = new( StringComparer.Ordinal );
	static readonly List<UdonTypeInfo> _elementTypes = new();

	/// <summary>Known "element" types (excluding arrays), used to generate the array families.</summary>
	public static IReadOnlyList<UdonTypeInfo> ElementTypes { get { Init(); return _elementTypes; } }

	static bool _init;

	/// <summary>Full .NET name → Udon name: "UnityEngine.Vector3[]" → "UnityEngineVector3Array".</summary>
	public static string ToUdonName( string netName )
	{
		if ( string.IsNullOrEmpty( netName ) ) return "SystemObject";
		var s = netName;
		int arrays = 0;
		while ( s.EndsWith( "[]", StringComparison.Ordinal ) ) { s = s.Substring( 0, s.Length - 2 ); arrays++; }
		s = s.Replace( ".", "" ).Replace( "+", "" ).Replace( "&", "Ref" );
		for ( int i = 0; i < arrays; i++ ) s += "Array";
		return s;
	}

	public static UdonTypeInfo ByNet( string netName )
	{
		Init();
		if ( netName == null ) return null;
		if ( _byNet.TryGetValue( netName, out var t ) ) return t;
		return null;
	}

	public static UdonTypeInfo ByUdon( string udonName )
	{
		Init();
		if ( udonName == null ) return null;
		if ( _byUdon.TryGetValue( udonName, out var t ) ) return t;
		return null;
	}

	/// <summary>Default value of an Udon type (for the return values of unknown externs).</summary>
	public static object DefaultForUdon( string udonName )
	{
		if ( udonName == null || udonName == "SystemVoid" ) return null;
		var t = ByUdon( udonName );
		if ( t != null ) return t.IsEnum ? 0 : t.Default;
		return null;
	}

	public static object DefaultForNet( string netName )
	{
		var t = ByNet( netName );
		if ( t != null ) return t.IsEnum ? 0 : t.Default;
		return null;
	}

	/// <summary>"o is &lt;type&gt;" test by name (.NET or Udon). Fallback: compare the runtime type name.</summary>
	public static bool IsInstanceOf( object o, string typeName )
	{
		if ( o == null || string.IsNullOrEmpty( typeName ) ) return false;
		// Shim components: they know their Unity type names (hierarchy included)
		if ( o is UnityEngine.Component comp && comp.__IsUnityType( typeName ) ) return true;
		var t = ByNet( typeName ) ?? ByUdon( typeName );
		if ( t != null && !t.IsEnum ) return t.IsInstance( o );
		var full = RuntimeTypeName( o );
		return full == typeName || ToUdonName( full ) == typeName;
	}

	/// <summary>Full name of an object's runtime type (GetType().FullName is allowed in s&amp;box).</summary>
	public static string RuntimeTypeName( object o ) => o?.GetType().FullName ?? "System.Object";

	/// <summary>Creates a typed array from the element's .NET name (fallback: object[]).</summary>
	public static Array NewArray( string elemNetName, int length )
	{
		var t = ByNet( elemNetName ) ?? ByUdon( elemNetName );
		if ( t != null && !t.IsEnum ) return t.NewArray( length );
		if ( t != null && t.IsEnum ) return new int[length];
		return new object[length];
	}

	/// <summary>Writes an element into any array, converting to the element type if known.</summary>
	public static void SetArrayElement( Array arr, int index, object value )
	{
		var info = ArrayInfoOf( arr );
		if ( info?.ElementOf != null ) { info.ElementOf.SetElem( arr, index, value ); return; }
		((IList)arr)[index] = value;
	}

	public static object GetArrayElement( Array arr, int index )
	{
		var info = ArrayInfoOf( arr );
		if ( info?.ElementOf != null ) return info.ElementOf.GetElem( arr, index );
		return ((IList)arr)[index];
	}

	/// <summary>Array type info of an array instance (null if the element type is unknown).</summary>
	public static UdonTypeInfo ArrayInfoOf( Array arr )
	{
		if ( arr == null ) return null;
		Init();
		return ByNet( RuntimeTypeName( arr ) );
	}

	/// <summary>Converts a value to a named (.NET) type. Unknown types leave the value unchanged.</summary>
	public static object CoerceTo( object v, string netName )
	{
		if ( netName == null ) return v;
		var t = ByNet( netName );
		if ( t == null ) return v;
		if ( t.IsEnum ) return v == null ? 0 : (v is int ? v : (object)UdonNum.ToInt32Loose( v ));
		if ( v != null && t.IsInstance( v ) ) return v;
		try { return t.Coerce( v ); }
		catch { return v; }
	}

	// ----------------------------------------------------------------------------------------

	static void Init()
	{
		if ( _init ) return;
		_init = true;

		// Primitives
		Add<bool>( "System.Boolean" );
		Add<char>( "System.Char" );
		Add<sbyte>( "System.SByte" );
		Add<byte>( "System.Byte" );
		Add<short>( "System.Int16" );
		Add<ushort>( "System.UInt16" );
		Add<int>( "System.Int32" );
		Add<uint>( "System.UInt32" );
		Add<long>( "System.Int64" );
		Add<ulong>( "System.UInt64" );
		Add<float>( "System.Single" );
		Add<double>( "System.Double" );
		Add<decimal>( "System.Decimal" );
		Add<string>( "System.String" );
		Add<object>( "System.Object" );
		Add<VRC2Sbox.TypeRef>( "System.Type" );
		Add<DateTime>( "System.DateTime" );
		Add<TimeSpan>( "System.TimeSpan" );

		// UnityEngine — value types
		Add<UnityEngine.Vector2>( "UnityEngine.Vector2" );
		Add<UnityEngine.Vector3>( "UnityEngine.Vector3" );
		Add<UnityEngine.Vector4>( "UnityEngine.Vector4" );
		Add<UnityEngine.Quaternion>( "UnityEngine.Quaternion" );
		Add<UnityEngine.Color>( "UnityEngine.Color" );
		Add<UnityEngine.Color32>( "UnityEngine.Color32" );
		Add<UnityEngine.LayerMask>( "UnityEngine.LayerMask" );
		Add<UnityEngine.Ray>( "UnityEngine.Ray" );
		Add<UnityEngine.RaycastHit>( "UnityEngine.RaycastHit" );
		Add<UnityEngine.Bounds>( "UnityEngine.Bounds" );

		// UnityEngine — objects
		Add<UnityEngine.Object>( "UnityEngine.Object" );
		Add<UnityEngine.GameObject>( "UnityEngine.GameObject" );
		Add<UnityEngine.Component>( "UnityEngine.Component" );
		Add<UnityEngine.Behaviour>( "UnityEngine.Behaviour" );
		Add<UnityEngine.Transform>( "UnityEngine.Transform" );
		Add<UnityEngine.Collider>( "UnityEngine.Collider" );
		Add<UnityEngine.BoxCollider>( "UnityEngine.BoxCollider" );
		Add<UnityEngine.SphereCollider>( "UnityEngine.SphereCollider" );
		Add<UnityEngine.CapsuleCollider>( "UnityEngine.CapsuleCollider" );
		Add<UnityEngine.MeshCollider>( "UnityEngine.MeshCollider" );
		Add<UnityEngine.Collision>( "UnityEngine.Collision" );
		Add<UnityEngine.Rigidbody>( "UnityEngine.Rigidbody" );
		Add<UnityEngine.Renderer>( "UnityEngine.Renderer" );
		Add<UnityEngine.MeshRenderer>( "UnityEngine.MeshRenderer" );
		Add<UnityEngine.Material>( "UnityEngine.Material" );
		Add<UnityEngine.Texture>( "UnityEngine.Texture" );
		Add<UnityEngine.Texture2D>( "UnityEngine.Texture2D" );
		Add<UnityEngine.Mesh>( "UnityEngine.Mesh" );
		Add<UnityEngine.AudioClip>( "UnityEngine.AudioClip" );
		Add<UnityEngine.AudioSource>( "UnityEngine.AudioSource" );
		Add<UnityEngine.Light>( "UnityEngine.Light" );
		Add<UnityEngine.Animator>( "UnityEngine.Animator" );
		Add<UnityEngine.Camera>( "UnityEngine.Camera" );

		// VRChat
		Add<VRC.SDKBase.VRCPlayerApi>( "VRC.SDKBase.VRCPlayerApi" );
		Add<VRC.SDKBase.VRCUrl>( "VRC.SDKBase.VRCUrl" );
		Add<VRC.Udon.UdonBehaviour>( "VRC.Udon.UdonBehaviour" );
		Add<VRC.Udon.Common.Interfaces.IUdonEventReceiver>( "VRC.Udon.Common.Interfaces.IUdonEventReceiver" );
		Add<UdonSharp.UdonSharpBehaviour>( "UdonSharp.UdonSharpBehaviour" );
		Add<VRC.SDK3.Components.VRCPickup>( "VRC.SDK3.Components.VRCPickup" );
		Add<global::AudioLink.AudioLink>( "AudioLink.AudioLink" );             // extension (SPEC §9.6)
		Add<global::AudioLink.AudioLinkController>( "AudioLink.AudioLinkController" );
		Add<VRC.SDK3.Components.VRCObjectSync>( "VRC.SDK3.Components.VRCObjectSync" );
		Add<VRC.SDK3.Components.VRCStation>( "VRC.SDK3.Components.VRCStation" );
		// Video players (SPEC §9.10, Code/Extensions/Video)
		Add<VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer>( "VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer" );
		Add<VRC.SDK3.Video.Components.VRCUnityVideoPlayer>( "VRC.SDK3.Video.Components.VRCUnityVideoPlayer" );
		Add<VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer>( "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer" );
		Add<VRC.SDK3.Video.Components.AVPro.VRCAVProVideoScreen>( "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoScreen" );
		Add<VRC.SDK3.Video.Components.AVPro.VRCAVProVideoSpeaker>( "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoSpeaker" );
		AddEnum( "VRC.SDK3.Components.Video.VideoError" );
		AddEnum( "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoSpeaker+ChannelMode" );

		// Enums (stored as int): only the name matters
		foreach ( var e in new[] {
			"UnityEngine.KeyCode", "UnityEngine.ForceMode", "UnityEngine.Space", "UnityEngine.HumanBodyBones",
			"UnityEngine.QueryTriggerInteraction", "UnityEngine.SendMessageOptions", "UnityEngine.FFTWindow",
			"UnityEngine.RigidbodyConstraints", "UnityEngine.CollisionDetectionMode", "UnityEngine.RigidbodyInterpolation",
			"VRC.Udon.Common.Interfaces.NetworkEventTarget", "VRC.Udon.Common.Enums.EventTiming",
			"VRC.SDKBase.VRCPlayerApi+TrackingDataType", "VRC.SDKBase.VRC_Pickup+PickupHand",
			"VRC.SDKBase.VRC_Pickup+AutoHoldMode", "VRC.SDKBase.VRC_SceneDescriptor+SpawnOrientation",
			"VRC.SDKBase.VRC_PlayerMobility", "System.DayOfWeek", "System.StringSplitOptions",
			"System.StringComparison", "System.MidpointRounding", "System.DateTimeKind" } )
			AddEnum( e );

		// Legacy Udon aliases
		Alias( "VRCSDKBaseVRC_Pickup", "VRC.SDK3.Components.VRCPickup" );
		Alias( "VRCSDKBaseVRCStation", "VRC.SDK3.Components.VRCStation" );
		Alias( "VRCSDKBaseVRC_Station", "VRC.SDK3.Components.VRCStation" );
		Alias( "VRCSDKBaseVRC_ObjectSync", "VRC.SDK3.Components.VRCObjectSync" );
		Alias( "SystemRuntimeType", "System.Type" );
	}

	static void Alias( string udonName, string netName )
	{
		if ( _byNet.TryGetValue( netName, out var t ) ) _byUdon[udonName] = t;
	}

	static void AddEnum( string netName )
	{
		var info = new UdonTypeInfo
		{
			NetName = netName, UdonName = ToUdonName( netName ), Default = 0, IsEnum = true,
			NewArray = n => new int[n],
			IsInstance = o => o is int || o is Enum,
			Coerce = o => UdonNum.ToInt32Loose( o ),
			SetElem = ( a, i, v ) => ((int[])a)[i] = UdonNum.ToInt32Loose( v ),
			GetElem = ( a, i ) => ((int[])a)[i],
		};
		_byNet[netName] = info;
		_byUdon[info.UdonName] = info;
	}

	static void Add<T>( string netName )
	{
		var elem = new UdonTypeInfo
		{
			NetName = netName,
			UdonName = ToUdonName( netName ),
			Default = default( T ),
			NewArray = n => new T[n],
			IsInstance = o => o is T,
			Coerce = o => o is T t ? t : VrcConvert.To<T>( o ),
			SetElem = ( a, i, v ) => ((T[])a)[i] = v is T t ? t : VrcConvert.To<T>( v ),
			GetElem = ( a, i ) => ((T[])a)[i],
		};
		var arr = new UdonTypeInfo
		{
			NetName = netName + "[]",
			UdonName = elem.UdonName + "Array",
			Default = null,
			NewArray = n => new T[n][],
			IsInstance = o => o is T[],
			Coerce = o => o is T[] t ? t : VrcConvert.To<T[]>( o ),
			SetElem = ( a, i, v ) => ((T[][])a)[i] = v is T[] t ? t : VrcConvert.To<T[]>( v ),
			GetElem = ( a, i ) => ((T[][])a)[i],
			ElementOf = elem,
		};
		elem.ArrayOf = arr;
		_byNet[elem.NetName] = elem;
		_byUdon[elem.UdonName] = elem;
		_byNet[arr.NetName] = arr;
		_byUdon[arr.UdonName] = arr;
		_elementTypes.Add( elem );
	}
}
