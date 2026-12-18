using System;
using System.Collections.Generic;

namespace VRC2Sbox.Udon;

/// <summary>Resolved extern: implementation + number of popped addresses (-1 = inferred from the preceding PUSHes).</summary>
public sealed class UdonExtern
{
	public readonly string Signature;
	public readonly int Arity;
	public readonly Action<UdonVm, uint[]> Fn;
	/// <summary>False for the stub of an unknown extern.</summary>
	public readonly bool Known;

	public UdonExtern( string signature, int arity, Action<UdonVm, uint[]> fn, bool known = true )
	{
		Signature = signature; Arity = arity; Fn = fn; Known = known;
	}

	public override string ToString() => Signature;
}

/// <summary>
/// Udon extern table. Concrete signatures are registered at initialization:
/// <list type="bullet">
/// <item>generated families (UdonExterns.Primitives.cs): operators of each primitive type, SystemConvert, Parse/ToString…;</item>
/// <item>array families (UdonExterns.Arrays.cs): <c>&lt;Type&gt;Array.__ctor/Get/Set/get_Length…</c> for each known type;</item>
/// <item>hand-written APIs: System (String, Object, Type, Math, DateTime), UnityEngine, VRChat.</item>
/// </list>
/// Unregistered signatures go through <see cref="Resolve"/>: dynamic families (primitive operators
/// on unusual types, arrays of unknown types), walking up the type hierarchy
/// (e.g. <c>UnityEngineBoxCollider</c> → <c>UnityEngineCollider</c> → <c>UnityEngineComponent</c>),
/// generic object methods (ToString, Equals, op_Equality…), then a stub: one-time warning + default.
///
/// Counting: see <see cref="DocumentedCount"/> (value measured by <see cref="RegisteredCount"/>).
/// </summary>
/// <summary>Implemented by extensions to add Udon externs (SPEC §9.8). Call <see cref="UdonExterns.Register"/>.</summary>
public interface IUdonExternProvider
{
	void RegisterExterns();
}

public static partial class UdonExterns
{
	// Common Udon type names
	public const string Void = "SystemVoid", Bool = "SystemBoolean", Int = "SystemInt32", UInt = "SystemUInt32",
		Long = "SystemInt64", ULong = "SystemUInt64", Float = "SystemSingle", Double = "SystemDouble",
		Str = "SystemString", Obj = "SystemObject", Char = "SystemChar", SType = "SystemType", Byte = "SystemByte",
		StrArr = "SystemStringArray", ObjArr = "SystemObjectArray", CharArr = "SystemCharArray", SArray = "SystemArray";
	public const string V2 = "UnityEngineVector2", V3 = "UnityEngineVector3", V4 = "UnityEngineVector4",
		Quat = "UnityEngineQuaternion", Col = "UnityEngineColor", Col32 = "UnityEngineColor32",
		UObj = "UnityEngineObject", GO = "UnityEngineGameObject", TR = "UnityEngineTransform",
		Comp = "UnityEngineComponent", Beh = "UnityEngineBehaviour", Coll = "UnityEngineCollider",
		RB = "UnityEngineRigidbody", AS = "UnityEngineAudioSource", Clip = "UnityEngineAudioClip",
		Light = "UnityEngineLight", Rend = "UnityEngineRenderer", Mat = "UnityEngineMaterial",
		Tex = "UnityEngineTexture", Anim = "UnityEngineAnimator", Phys = "UnityEnginePhysics",
		LM = "UnityEngineLayerMask", Hit = "UnityEngineRaycastHit", HitRef = "UnityEngineRaycastHitRef",
		Ray = "UnityEngineRay", Bounds = "UnityEngineBounds", KeyCode = "UnityEngineKeyCode",
		ForceMode = "UnityEngineForceMode", Space = "UnityEngineSpace", QTI = "UnityEngineQueryTriggerInteraction";
	public const string Player = "VRCSDKBaseVRCPlayerApi", PlayerArr = "VRCSDKBaseVRCPlayerApiArray",
		Networking = "VRCSDKBaseNetworking", UB = "VRCUdonUdonBehaviour",
		Recv = "VRCUdonCommonInterfacesIUdonEventReceiver", NetTarget = "VRCUdonCommonInterfacesNetworkEventTarget",
		Timing = "VRCUdonCommonEnumsEventTiming", Url = "VRCSDKBaseVRCUrl";

	/// <summary>
	/// Concrete signatures registered at initialization, as measured (RegisteredCount): 2705 in total —
	/// arrays 904 (60 types × 15 members + SystemArray), SystemConvert 216, operators/members of the 12 primitives 449,
	/// other System (String, StringBuilder, Object, Type, Math, DateTime, TimeSpan) 227, UnityEngine 722,
	/// VRChat (PlayerApi, Networking, UdonBehaviour/IUdonEventReceiver/UdonSharpBehaviour, Pickup, ObjectSync, Station…) 187.
	/// On top of these come the dynamic families resolved on demand (see Resolve).
	/// </summary>
	public const int DocumentedCount = 2705;

	static readonly Dictionary<string, UdonExtern> _table = new( StringComparer.Ordinal );
	static readonly HashSet<string> _warned = new( StringComparer.Ordinal );
	static bool _init;
	static int _registered;

	/// <summary>Number of concrete signatures registered at initialization (families included).</summary>
	public static int RegisteredCount { get { EnsureInit(); return _registered; } }

	/// <summary>Read access to the table (diagnostics).</summary>
	public static IReadOnlyDictionary<string, UdonExtern> Table { get { EnsureInit(); return _table; } }

	public static void EnsureInit()
	{
		if ( _init ) return;
		_init = true;
		RegisterPrimitives();
		RegisterArrays();
		RegisterSystem();
		RegisterUnityMath();
		RegisterUnityObjects();
		RegisterVrc();
		RegisterExtensionProviders();
		_registered = _table.Count;
	}

	/// <summary>Public registration for extensions (SPEC §9.8): same as the internal registration.</summary>
	public static void Register( string signature, int arity, Action<UdonVm, uint[]> fn ) => Reg( signature, arity, fn );

	// Extensions add externs by implementing IUdonExternProvider (discovered through TypeLibrary).
	static void RegisterExtensionProviders()
	{
		// s&box API: verify — TypeLibrary.GetTypes<T>() / TypeDescription.Create<T>()
		foreach ( var td in Sandbox.TypeLibrary.GetTypes<IUdonExternProvider>() )
		{
			if ( td.IsAbstract || td.IsInterface ) continue;
			try { td.Create<IUdonExternProvider>()?.RegisterExterns(); }
			catch ( Exception e ) { Log.Warning( $"[Udon] extern provider {td.Name}: {e.Message}" ); }
		}
	}

	public static void WarnOnce( string key, string message )
	{
		if ( _warned.Add( key ) ) Log.Warning( message );
	}

	// ======================================================================== resolution

	/// <summary>Resolves a signature (never null: stub for unknown ones).</summary>
	public static UdonExtern Resolve( string signature )
	{
		EnsureInit();
		signature ??= "";
		if ( _table.TryGetValue( signature, out var e ) ) return e;

		var sig = UdonExternSignature.Parse( signature );
		e = sig.Valid ? ResolveFamily( sig, 0 ) : null;
		if ( e == null )
		{
			// Unknown: one-time warning, return = the type's default, arity inferred from the PUSHes.
			var retDefault = sig.Valid && !sig.IsVoid ? UdonTypes.DefaultForUdon( sig.Return ) : null;
			bool hasRet = sig.Valid && !sig.IsVoid;
			var s = signature;
			e = new UdonExtern( signature, -1, ( vm, a ) =>
			{
				WarnOnce( "unknown:" + s, $"[Udon] Unsupported extern: {s} (program {vm.ProgramName}) — returning default." );
				if ( hasRet && a.Length > 0 ) vm.Set( a[a.Length - 1], retDefault );
			}, known: false );
		}
		_table[signature] = e;
		return e;
	}

	/// <summary>Parent Udon type, for walking up the hierarchy.</summary>
	static readonly Dictionary<string, string> _baseType = new( StringComparer.Ordinal )
	{
		["UnityEngineGameObject"] = UObj,
		["UnityEngineComponent"] = UObj,
		["UnityEngineTransform"] = Comp,
		["UnityEngineBehaviour"] = Comp,
		["UnityEngineMonoBehaviour"] = Beh,
		["UnityEngineCollider"] = Comp,
		["UnityEngineBoxCollider"] = Coll,
		["UnityEngineSphereCollider"] = Coll,
		["UnityEngineCapsuleCollider"] = Coll,
		["UnityEngineMeshCollider"] = Coll,
		["UnityEngineTerrainCollider"] = Coll,
		["UnityEngineCharacterController"] = Coll,
		["UnityEngineRigidbody"] = Comp,
		["UnityEngineRenderer"] = Comp,
		["UnityEngineMeshRenderer"] = Rend,
		["UnityEngineSkinnedMeshRenderer"] = Rend,
		["UnityEngineParticleSystemRenderer"] = Rend,
		["UnityEngineLineRenderer"] = Rend,
		["UnityEngineTrailRenderer"] = Rend,
		["UnityEngineAudioSource"] = Beh,
		["UnityEngineLight"] = Beh,
		["UnityEngineAnimator"] = Beh,
		["UnityEngineCamera"] = Beh,
		["UnityEngineMeshFilter"] = Comp,
		["UnityEngineParticleSystem"] = Comp,
		["UnityEngineTexture2D"] = Tex,
		["UnityEngineRenderTexture"] = Tex,
		["UnityEngineTexture"] = UObj,
		["UnityEngineMaterial"] = UObj,
		["UnityEngineMesh"] = UObj,
		["UnityEngineAudioClip"] = UObj,
		[UB] = Beh,
		[Recv] = Beh,
		["UdonSharpUdonSharpBehaviour"] = UB,
		["VRCUdonAbstractUdonBehaviour"] = UB,
		["VRCSDK3ComponentsVRCPickup"] = Beh,
		["VRCSDK3ComponentsVRCObjectSync"] = Beh,
		["VRCSDK3ComponentsVRCStation"] = Beh,
		["VRCSDK3ComponentsVRCMirrorReflection"] = Beh,
		["VRCSDKBaseVRC_Pickup"] = "VRCSDK3ComponentsVRCPickup",
		["VRCSDKBaseVRCStation"] = "VRCSDK3ComponentsVRCStation",
		["VRCSDKBaseVRC_Station"] = "VRCSDK3ComponentsVRCStation",
		["VRCSDKBaseVRC_ObjectSync"] = "VRCSDK3ComponentsVRCObjectSync",
		["VRCSDK3VideoComponentsBaseBaseVRCVideoPlayer"] = Beh,
		["SystemRuntimeType"] = SType,
	};

	static UdonExtern ResolveFamily( UdonExternSignature sig, int depth )
	{
		// 1. Primitive operators / conversions on unusual types
		var e = ResolvePrimitiveDynamic( sig );
		if ( e != null ) return e;

		// 2. Arrays of unknown types
		if ( sig.IsArrayType )
		{
			e = ResolveArrayDynamic( sig );
			if ( e != null ) return e;
		}

		// 3. Walk up the hierarchy
		if ( depth < 8 && _baseType.TryGetValue( sig.TypeName, out var bt ) )
		{
			var baseSig = sig.WithType( bt );
			if ( _table.TryGetValue( baseSig, out var be ) ) return be;
			var bs = UdonExternSignature.Parse( baseSig );
			e = ResolveFamily( bs, depth + 1 );
			if ( e != null ) return e;
		}

		// 4. Generic object methods / enums
		return ResolveObjectGeneric( sig );
	}

	/// <summary>Universal members: ToString, Equals, GetHashCode, GetType, op_Equality/Inequality, op_Implicit → bool, enums.</summary>
	static UdonExtern ResolveObjectGeneric( UdonExternSignature sig )
	{
		var s = sig.Full;
		int np = sig.Params.Length;
		switch ( sig.Method )
		{
			case "ToString" when np == 0 && sig.Return == Str:
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], UdonNum.ToStr( vm[a[0]] ) ) );
			case "ToString" when np == 1 && sig.Params[0] == Str && sig.Return == Str:
				return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], UdonNum.ToStr( vm[a[0]], vm.GetString( a[1] ) ) ) );
			case "Equals" when np == 1 && sig.Return == Bool:
				return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], ObjEquals( vm[a[0]], vm[a[1]] ) ) );
			case "GetHashCode" when np == 0:
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], vm[a[0]]?.GetHashCode() ?? 0 ) );
			case "GetType" when np == 0:
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], TypeOf( vm[a[0]] ) ) );
			case "op_Equality" when np == 2:
				return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], OpEquals( vm[a[0]], vm[a[1]] ) ) );
			case "op_Inequality" when np == 2:
				return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], !OpEquals( vm[a[0]], vm[a[1]] ) ) );
			case "op_Implicit" when np == 1 && sig.Return == Bool:
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], IsAlive( vm[a[0]] ) ) );
			case "op_Implicit" when np == 1:
			case "op_Explicit" when np == 1:
			{
				var ret = sig.Return;
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], CoerceUdon( vm[a[0]], ret ) ) );
			}
			case "CompareTo" when np == 1 && sig.Return == Int:
				return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], CompareObj( vm[a[0]], vm[a[1]] ) ) );
			case "get_gameObject" when np == 0:
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], (vm[a[0]] as UnityEngine.Component)?.gameObject ) );
			case "get_transform" when np == 0:
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], (vm[a[0]] as UnityEngine.Component)?.transform ) );
		}
		return null;
	}

	// ======================================================================== shared helpers

	/// <summary>Unity equality: a destroyed object == null (shim operator), otherwise reference/value equality.</summary>
	public static bool OpEquals( object x, object y )
	{
		if ( x is UnityEngine.Object || y is UnityEngine.Object )
		{
			var ux = x as UnityEngine.Object;
			var uy = y as UnityEngine.Object;
			// One side is not a Unity object (e.g. VRCPlayerApi): reference equality
			if ( (x != null && ux is null) || (y != null && uy is null) ) return ReferenceEquals( x, y );
			return ux == uy; // shim operator: a destroyed object == null
		}
		if ( x is ValueType || y is ValueType ) return UdonNum.LooseEquals( x, y );
		if ( x is string sx && y is string sy ) return sx == sy;
		if ( x is VRC2Sbox.TypeRef tx && y is VRC2Sbox.TypeRef ty ) return tx.Name == ty.Name;
		return ReferenceEquals( x, y );
	}

	public static bool ObjEquals( object x, object y )
	{
		if ( x == null ) return y == null;
		if ( x is VRC2Sbox.TypeRef tx && y is VRC2Sbox.TypeRef ty ) return tx.Name == ty.Name;
		if ( x is ValueType && y is ValueType && UdonNum.KindOf( x ) != UdonNum.KindOf( y ) ) return false;
		return x.Equals( y );
	}

	public static int CompareObj( object x, object y )
	{
		if ( x == null ) return y == null ? 0 : -1;
		if ( y == null ) return 1;
		if ( x is string sx ) return string.CompareOrdinal( sx, y as string ?? y.ToString() );
		if ( x is IComparable c )
		{
			try { return c.CompareTo( y ); }
			catch { /* different types: compare the numeric values */ }
		}
		return UdonNum.ToF64( x ).CompareTo( UdonNum.ToF64( y ) );
	}

	/// <summary>Equivalent of Unity's "if (obj)": not null and not destroyed.</summary>
	public static bool IsAlive( object o )
	{
		if ( o is UnityEngine.Object uo ) return uo != null;
		return o != null;
	}

	public static VRC2Sbox.TypeRef TypeOf( object o )
	{
		if ( o == null ) return new VRC2Sbox.TypeRef { Name = "System.Object" };
		return new VRC2Sbox.TypeRef { Name = UdonTypes.RuntimeTypeName( o ) };
	}

	/// <summary>Conversion to a type given by its Udon name.</summary>
	public static object CoerceUdon( object v, string udonType )
	{
		var t = UdonTypes.ByUdon( udonType );
		if ( t == null ) return v;
		return UdonTypes.CoerceTo( v, t.NetName );
	}

	// ======================================================================== registration

	static void Reg( string sig, int arity, Action<UdonVm, uint[]> fn )
	{
		_table[sig] = new UdonExtern( sig, arity, fn );
	}

	static string Sig( string type, string method, string ret, params string[] ps ) => UdonExternSignature.Build( type, method, ret, ps );

	/// <summary>Registers the same implementation for several declaring types (aliases).</summary>
	static void RegAlias( string fromSig, params string[] toTypes )
	{
		if ( !_table.TryGetValue( fromSig, out var e ) ) return;
		var parsed = UdonExternSignature.Parse( fromSig );
		foreach ( var t in toTypes )
		{
			var s = parsed.WithType( t );
			if ( !_table.ContainsKey( s ) ) _table[s] = new UdonExtern( s, e.Arity, e.Fn );
		}
	}

	// --- instance properties ---
	static void G<TI, TR>( string t, string prop, string ret, Func<TI, TR> f ) =>
		Reg( Sig( t, "get_" + prop, ret ), 2, ( vm, a ) => vm.Set( a[1], f( vm.Get<TI>( a[0] ) ) ) );

	static void P<TI, TV>( string t, string prop, string vt, Func<TI, TV> get, Action<TI, TV> set )
	{
		if ( get != null ) G( t, prop, vt, get );
		if ( set != null ) Reg( Sig( t, "set_" + prop, Void, vt ), 2, ( vm, a ) => set( vm.Get<TI>( a[0] ), vm.Get<TV>( a[1] ) ) );
	}

	/// <summary>Value-type property: the setter writes the modified instance back to the heap (like Udon).</summary>
	static void PS<TI, TV>( string t, string prop, string vt, Func<TI, TV> get, Func<TI, TV, TI> set )
	{
		if ( get != null ) G( t, prop, vt, get );
		if ( set != null ) Reg( Sig( t, "set_" + prop, Void, vt ), 2, ( vm, a ) => vm.Set( a[0], set( vm.Get<TI>( a[0] ), vm.Get<TV>( a[1] ) ) ) );
	}

	// --- instance methods with a return value ---
	static void M<TI, TR>( string t, string m, string ret, Func<TI, TR> f ) =>
		Reg( Sig( t, m, ret ), 2, ( vm, a ) => vm.Set( a[1], f( vm.Get<TI>( a[0] ) ) ) );
	static void M<TI, P1, TR>( string t, string m, string p1, string ret, Func<TI, P1, TR> f ) =>
		Reg( Sig( t, m, ret, p1 ), 3, ( vm, a ) => vm.Set( a[2], f( vm.Get<TI>( a[0] ), vm.Get<P1>( a[1] ) ) ) );
	static void M<TI, P1, P2, TR>( string t, string m, string p1, string p2, string ret, Func<TI, P1, P2, TR> f ) =>
		Reg( Sig( t, m, ret, p1, p2 ), 4, ( vm, a ) => vm.Set( a[3], f( vm.Get<TI>( a[0] ), vm.Get<P1>( a[1] ), vm.Get<P2>( a[2] ) ) ) );
	static void M<TI, P1, P2, P3, TR>( string t, string m, string p1, string p2, string p3, string ret, Func<TI, P1, P2, P3, TR> f ) =>
		Reg( Sig( t, m, ret, p1, p2, p3 ), 5, ( vm, a ) => vm.Set( a[4], f( vm.Get<TI>( a[0] ), vm.Get<P1>( a[1] ), vm.Get<P2>( a[2] ), vm.Get<P3>( a[3] ) ) ) );

	// --- void instance methods ---
	static void A<TI>( string t, string m, Action<TI> f ) =>
		Reg( Sig( t, m, Void ), 1, ( vm, a ) => f( vm.Get<TI>( a[0] ) ) );
	static void A<TI, P1>( string t, string m, string p1, Action<TI, P1> f ) =>
		Reg( Sig( t, m, Void, p1 ), 2, ( vm, a ) => f( vm.Get<TI>( a[0] ), vm.Get<P1>( a[1] ) ) );
	static void A<TI, P1, P2>( string t, string m, string p1, string p2, Action<TI, P1, P2> f ) =>
		Reg( Sig( t, m, Void, p1, p2 ), 3, ( vm, a ) => f( vm.Get<TI>( a[0] ), vm.Get<P1>( a[1] ), vm.Get<P2>( a[2] ) ) );
	static void A<TI, P1, P2, P3>( string t, string m, string p1, string p2, string p3, Action<TI, P1, P2, P3> f ) =>
		Reg( Sig( t, m, Void, p1, p2, p3 ), 4, ( vm, a ) => f( vm.Get<TI>( a[0] ), vm.Get<P1>( a[1] ), vm.Get<P2>( a[2] ), vm.Get<P3>( a[3] ) ) );
	static void A<TI, P1, P2, P3, P4>( string t, string m, string p1, string p2, string p3, string p4, Action<TI, P1, P2, P3, P4> f ) =>
		Reg( Sig( t, m, Void, p1, p2, p3, p4 ), 5, ( vm, a ) => f( vm.Get<TI>( a[0] ), vm.Get<P1>( a[1] ), vm.Get<P2>( a[2] ), vm.Get<P3>( a[3] ), vm.Get<P4>( a[4] ) ) );

	// --- statics ---
	static void SG<TR>( string t, string prop, string ret, Func<TR> f ) =>
		Reg( Sig( t, "get_" + prop, ret ), 1, ( vm, a ) => vm.Set( a[0], f() ) );
	static void SP<TV>( string t, string prop, string vt, Func<TV> get, Action<TV> set )
	{
		if ( get != null ) SG( t, prop, vt, get );
		if ( set != null ) Reg( Sig( t, "set_" + prop, Void, vt ), 1, ( vm, a ) => set( vm.Get<TV>( a[0] ) ) );
	}
	static void F<TR>( string t, string m, string ret, Func<TR> f ) =>
		Reg( Sig( t, m, ret ), 1, ( vm, a ) => vm.Set( a[0], f() ) );
	static void F<P1, TR>( string t, string m, string p1, string ret, Func<P1, TR> f ) =>
		Reg( Sig( t, m, ret, p1 ), 2, ( vm, a ) => vm.Set( a[1], f( vm.Get<P1>( a[0] ) ) ) );
	static void F<P1, P2, TR>( string t, string m, string p1, string p2, string ret, Func<P1, P2, TR> f ) =>
		Reg( Sig( t, m, ret, p1, p2 ), 3, ( vm, a ) => vm.Set( a[2], f( vm.Get<P1>( a[0] ), vm.Get<P2>( a[1] ) ) ) );
	static void F<P1, P2, P3, TR>( string t, string m, string p1, string p2, string p3, string ret, Func<P1, P2, P3, TR> f ) =>
		Reg( Sig( t, m, ret, p1, p2, p3 ), 4, ( vm, a ) => vm.Set( a[3], f( vm.Get<P1>( a[0] ), vm.Get<P2>( a[1] ), vm.Get<P3>( a[2] ) ) ) );
	static void F<P1, P2, P3, P4, TR>( string t, string m, string p1, string p2, string p3, string p4, string ret, Func<P1, P2, P3, P4, TR> f ) =>
		Reg( Sig( t, m, ret, p1, p2, p3, p4 ), 5, ( vm, a ) => vm.Set( a[4], f( vm.Get<P1>( a[0] ), vm.Get<P2>( a[1] ), vm.Get<P3>( a[2] ), vm.Get<P4>( a[3] ) ) ) );
	static void F<P1, P2, P3, P4, P5, TR>( string t, string m, string p1, string p2, string p3, string p4, string p5, string ret, Func<P1, P2, P3, P4, P5, TR> f ) =>
		Reg( Sig( t, m, ret, p1, p2, p3, p4, p5 ), 6, ( vm, a ) => vm.Set( a[5], f( vm.Get<P1>( a[0] ), vm.Get<P2>( a[1] ), vm.Get<P3>( a[2] ), vm.Get<P4>( a[3] ), vm.Get<P5>( a[4] ) ) ) );

	static void F<P1, P2, P3, P4, P5, P6, TR>( string t, string m, string p1, string p2, string p3, string p4, string p5, string p6, string ret, Func<P1, P2, P3, P4, P5, P6, TR> f ) =>
		Reg( Sig( t, m, ret, p1, p2, p3, p4, p5, p6 ), 7, ( vm, a ) => vm.Set( a[6], f( vm.Get<P1>( a[0] ), vm.Get<P2>( a[1] ), vm.Get<P3>( a[2] ), vm.Get<P4>( a[3] ), vm.Get<P5>( a[4] ), vm.Get<P6>( a[5] ) ) ) );

	static void SA( string t, string m, Action f ) =>
		Reg( Sig( t, m, Void ), 0, ( vm, a ) => f() );
	static void SA<P1>( string t, string m, string p1, Action<P1> f ) =>
		Reg( Sig( t, m, Void, p1 ), 1, ( vm, a ) => f( vm.Get<P1>( a[0] ) ) );
	static void SA<P1, P2>( string t, string m, string p1, string p2, Action<P1, P2> f ) =>
		Reg( Sig( t, m, Void, p1, p2 ), 2, ( vm, a ) => f( vm.Get<P1>( a[0] ), vm.Get<P2>( a[1] ) ) );
	static void SA<P1, P2, P3>( string t, string m, string p1, string p2, string p3, Action<P1, P2, P3> f ) =>
		Reg( Sig( t, m, Void, p1, p2, p3 ), 3, ( vm, a ) => f( vm.Get<P1>( a[0] ), vm.Get<P2>( a[1] ), vm.Get<P3>( a[2] ) ) );
	static void SA<P1, P2, P3, P4>( string t, string m, string p1, string p2, string p3, string p4, Action<P1, P2, P3, P4> f ) =>
		Reg( Sig( t, m, Void, p1, p2, p3, p4 ), 4, ( vm, a ) => f( vm.Get<P1>( a[0] ), vm.Get<P2>( a[1] ), vm.Get<P3>( a[2] ), vm.Get<P4>( a[3] ) ) );

	static void SA<P1, P2, P3, P4, P5>( string t, string m, string p1, string p2, string p3, string p4, string p5, Action<P1, P2, P3, P4, P5> f ) =>
		Reg( Sig( t, m, Void, p1, p2, p3, p4, p5 ), 5, ( vm, a ) => f( vm.Get<P1>( a[0] ), vm.Get<P2>( a[1] ), vm.Get<P3>( a[2] ), vm.Get<P4>( a[3] ), vm.Get<P5>( a[4] ) ) );

	/// <summary>Raw registration with an explicit arity (out/ref, generics…).</summary>
	static void Raw( string sig, int arity, Action<UdonVm, uint[]> fn ) => Reg( sig, arity, fn );
}
