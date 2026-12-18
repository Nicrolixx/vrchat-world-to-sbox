using V2T = UnityEngine.Vector2;
using V3T = UnityEngine.Vector3;
using V4T = UnityEngine.Vector4;
using QT = UnityEngine.Quaternion;
using CT = UnityEngine.Color;
using C32T = UnityEngine.Color32;
using MF = UnityEngine.Mathf;

namespace VRC2Sbox.Udon;

// UnityEngine: Vector2/3/4, Quaternion, Color, Color32, Mathf, Random, Time (Unity space, see §1)
public static partial class UdonExterns
{
	static void RegisterUnityMath()
	{
		RegisterVector3();
		RegisterVector2();
		RegisterVector4();
		RegisterQuaternion();
		RegisterColor();
		RegisterMathf();
		RegisterRandomTime();
	}

	static void RegisterVector3()
	{
		const string T = V3;
		SG( T, "zero", T, () => V3T.zero ); SG( T, "one", T, () => V3T.one );
		SG( T, "up", T, () => V3T.up ); SG( T, "down", T, () => V3T.down );
		SG( T, "left", T, () => V3T.left ); SG( T, "right", T, () => V3T.right );
		SG( T, "forward", T, () => V3T.forward ); SG( T, "back", T, () => V3T.back );
		SG( T, "positiveInfinity", T, () => V3T.positiveInfinity ); SG( T, "negativeInfinity", T, () => V3T.negativeInfinity );
		F<float, float, float, V3T>( T, "ctor", Float, Float, Float, T, ( x, y, z ) => new V3T( x, y, z ) );
		F<float, float, V3T>( T, "ctor", Float, Float, T, ( x, y ) => new V3T( x, y ) );
		PS<V3T, float>( T, "x", Float, v => v.x, ( v, f ) => { v.x = f; return v; } );
		PS<V3T, float>( T, "y", Float, v => v.y, ( v, f ) => { v.y = f; return v; } );
		PS<V3T, float>( T, "z", Float, v => v.z, ( v, f ) => { v.z = f; return v; } );
		M<V3T, int, float>( T, "get_Item", Int, Float, ( v, i ) => v[i] );
		Reg( Sig( T, "set_Item", Void, Int, Float ), 3, ( vm, a ) => { var v = vm.Get<V3T>( a[0] ); v[vm.GetInt( a[1] )] = vm.GetFloat( a[2] ); vm.Set( a[0], v ); } );
		G<V3T, float>( T, "magnitude", Float, v => v.magnitude );
		G<V3T, float>( T, "sqrMagnitude", Float, v => v.sqrMagnitude );
		G<V3T, V3T>( T, "normalized", T, v => v.normalized );
		Reg( Sig( T, "Normalize", Void ), 1, ( vm, a ) => { var v = vm.Get<V3T>( a[0] ); v.Normalize(); vm.Set( a[0], v ); } );
		Reg( Sig( T, "Set", Void, Float, Float, Float ), 4, ( vm, a ) => { var v = vm.Get<V3T>( a[0] ); v.Set( vm.GetFloat( a[1] ), vm.GetFloat( a[2] ), vm.GetFloat( a[3] ) ); vm.Set( a[0], v ); } );
		Reg( Sig( T, "Scale", Void, T ), 2, ( vm, a ) => { var v = vm.Get<V3T>( a[0] ); v.Scale( vm.Get<V3T>( a[1] ) ); vm.Set( a[0], v ); } );
		M<V3T, string>( T, "ToString", Str, v => v.ToString() );
		M<V3T, string, string>( T, "ToString", Str, Str, ( v, f ) => v.ToString( f ) );
		M<V3T, object, bool>( T, "Equals", Obj, Bool, ( v, o ) => v.Equals( o ) );
		M<V3T, V3T, bool>( T, "Equals", T, Bool, ( v, o ) => v.Equals( o ) );
		M<V3T, int>( T, "GetHashCode", Int, v => v.GetHashCode() );
		F<V3T, V3T>( T, "Normalize", T, T, V3T.Normalize );
		F<V3T, float>( T, "Magnitude", T, Float, V3T.Magnitude );
		F<V3T, float>( T, "SqrMagnitude", T, Float, V3T.SqrMagnitude );
		F<V3T, V3T, float>( T, "Dot", T, T, Float, V3T.Dot );
		F<V3T, V3T, V3T>( T, "Cross", T, T, T, V3T.Cross );
		F<V3T, V3T, float>( T, "Distance", T, T, Float, V3T.Distance );
		F<V3T, V3T, float>( T, "Angle", T, T, Float, V3T.Angle );
		F<V3T, V3T, V3T, float>( T, "SignedAngle", T, T, T, Float, V3T.SignedAngle );
		F<V3T, V3T, float, V3T>( T, "Lerp", T, T, Float, T, V3T.Lerp );
		F<V3T, V3T, float, V3T>( T, "LerpUnclamped", T, T, Float, T, V3T.LerpUnclamped );
		F<V3T, V3T, float, V3T>( T, "Slerp", T, T, Float, T, V3T.Slerp );
		F<V3T, V3T, float, V3T>( T, "SlerpUnclamped", T, T, Float, T, V3T.SlerpUnclamped );
		F<V3T, V3T, float, V3T>( T, "MoveTowards", T, T, Float, T, V3T.MoveTowards );
		F<V3T, V3T, float, float, V3T>( T, "RotateTowards", T, T, Float, Float, T, V3T.RotateTowards );
		F<V3T, float, V3T>( T, "ClampMagnitude", T, Float, T, V3T.ClampMagnitude );
		F<V3T, V3T, V3T>( T, "Scale", T, T, T, V3T.Scale );
		F<V3T, V3T, V3T>( T, "Reflect", T, T, T, V3T.Reflect );
		F<V3T, V3T, V3T>( T, "Project", T, T, T, V3T.Project );
		F<V3T, V3T, V3T>( T, "ProjectOnPlane", T, T, T, V3T.ProjectOnPlane );
		F<V3T, V3T, V3T>( T, "Min", T, T, T, V3T.Min );
		F<V3T, V3T, V3T>( T, "Max", T, T, T, V3T.Max );
		// SmoothDamp (ref currentVelocity)
		Reg( Sig( T, "SmoothDamp", T, T, T, T + "Ref", Float ), 5, ( vm, a ) =>
		{ var vel = vm.Get<V3T>( a[2] ); var r = V3T.SmoothDamp( vm.Get<V3T>( a[0] ), vm.Get<V3T>( a[1] ), ref vel, vm.GetFloat( a[3] ) ); vm.Set( a[2], vel ); vm.Set( a[4], r ); } );
		Reg( Sig( T, "SmoothDamp", T, T, T, T + "Ref", Float, Float ), 6, ( vm, a ) =>
		{ var vel = vm.Get<V3T>( a[2] ); var r = V3T.SmoothDamp( vm.Get<V3T>( a[0] ), vm.Get<V3T>( a[1] ), ref vel, vm.GetFloat( a[3] ), vm.GetFloat( a[4] ) ); vm.Set( a[2], vel ); vm.Set( a[5], r ); } );
		Reg( Sig( T, "SmoothDamp", T, T, T, T + "Ref", Float, Float, Float ), 7, ( vm, a ) =>
		{ var vel = vm.Get<V3T>( a[2] ); var r = V3T.SmoothDamp( vm.Get<V3T>( a[0] ), vm.Get<V3T>( a[1] ), ref vel, vm.GetFloat( a[3] ), vm.GetFloat( a[4] ), vm.GetFloat( a[5] ) ); vm.Set( a[2], vel ); vm.Set( a[6], r ); } );
		Reg( Sig( T, "OrthoNormalize", Void, T + "Ref", T + "Ref" ), 2, ( vm, a ) =>
		{ var n = vm.Get<V3T>( a[0] ); var t = vm.Get<V3T>( a[1] ); V3T.OrthoNormalize( ref n, ref t ); vm.Set( a[0], n ); vm.Set( a[1], t ); } );
		// Operators
		F<V3T, V3T, V3T>( T, "op_Addition", T, T, T, ( x, y ) => x + y );
		F<V3T, V3T, V3T>( T, "op_Subtraction", T, T, T, ( x, y ) => x - y );
		F<V3T, V3T>( T, "op_UnaryNegation", T, T, x => -x );
		F<V3T, float, V3T>( T, "op_Multiply", T, Float, T, ( x, f ) => x * f );
		F<float, V3T, V3T>( T, "op_Multiply", Float, T, T, ( f, x ) => f * x );
		F<V3T, float, V3T>( T, "op_Division", T, Float, T, ( x, f ) => x / f );
		F<V3T, V3T, bool>( T, "op_Equality", T, T, Bool, ( x, y ) => x == y );
		F<V3T, V3T, bool>( T, "op_Inequality", T, T, Bool, ( x, y ) => x != y );
		F<V3T, V2T>( T, "op_Implicit", T, V2, x => (V2T)x );
		F<V2T, V3T>( T, "op_Implicit", V2, T, x => (V3T)x );
		F<V3T, V4T>( T, "op_Implicit", T, V4, x => (V4T)x );
		F<V4T, V3T>( T, "op_Implicit", V4, T, x => (V3T)x );
	}

	static void RegisterVector2()
	{
		const string T = V2;
		SG( T, "zero", T, () => V2T.zero ); SG( T, "one", T, () => V2T.one );
		SG( T, "up", T, () => V2T.up ); SG( T, "down", T, () => V2T.down );
		SG( T, "left", T, () => V2T.left ); SG( T, "right", T, () => V2T.right );
		SG( T, "positiveInfinity", T, () => V2T.positiveInfinity ); SG( T, "negativeInfinity", T, () => V2T.negativeInfinity );
		F<float, float, V2T>( T, "ctor", Float, Float, T, ( x, y ) => new V2T( x, y ) );
		PS<V2T, float>( T, "x", Float, v => v.x, ( v, f ) => { v.x = f; return v; } );
		PS<V2T, float>( T, "y", Float, v => v.y, ( v, f ) => { v.y = f; return v; } );
		M<V2T, int, float>( T, "get_Item", Int, Float, ( v, i ) => v[i] );
		Reg( Sig( T, "set_Item", Void, Int, Float ), 3, ( vm, a ) => { var v = vm.Get<V2T>( a[0] ); v[vm.GetInt( a[1] )] = vm.GetFloat( a[2] ); vm.Set( a[0], v ); } );
		G<V2T, float>( T, "magnitude", Float, v => v.magnitude );
		G<V2T, float>( T, "sqrMagnitude", Float, v => v.sqrMagnitude );
		G<V2T, V2T>( T, "normalized", T, v => v.normalized );
		Reg( Sig( T, "Normalize", Void ), 1, ( vm, a ) => { var v = vm.Get<V2T>( a[0] ); v.Normalize(); vm.Set( a[0], v ); } );
		Reg( Sig( T, "Set", Void, Float, Float ), 3, ( vm, a ) => { var v = vm.Get<V2T>( a[0] ); v.Set( vm.GetFloat( a[1] ), vm.GetFloat( a[2] ) ); vm.Set( a[0], v ); } );
		M<V2T, string>( T, "ToString", Str, v => v.ToString() );
		M<V2T, object, bool>( T, "Equals", Obj, Bool, ( v, o ) => v.Equals( o ) );
		F<V2T, V2T, float>( T, "Dot", T, T, Float, V2T.Dot );
		F<V2T, V2T, float>( T, "Distance", T, T, Float, V2T.Distance );
		F<V2T, V2T, float>( T, "Angle", T, T, Float, V2T.Angle );
		F<V2T, V2T, float>( T, "SignedAngle", T, T, Float, V2T.SignedAngle );
		F<V2T, V2T, float, V2T>( T, "Lerp", T, T, Float, T, V2T.Lerp );
		F<V2T, V2T, float, V2T>( T, "LerpUnclamped", T, T, Float, T, V2T.LerpUnclamped );
		F<V2T, V2T, float, V2T>( T, "MoveTowards", T, T, Float, T, V2T.MoveTowards );
		F<V2T, float, V2T>( T, "ClampMagnitude", T, Float, T, V2T.ClampMagnitude );
		F<V2T, V2T, V2T>( T, "Scale", T, T, T, V2T.Scale );
		F<V2T, V2T, V2T>( T, "Reflect", T, T, T, V2T.Reflect );
		F<V2T, V2T>( T, "Perpendicular", T, T, V2T.Perpendicular );
		F<V2T, float>( T, "SqrMagnitude", T, Float, V2T.SqrMagnitude );
		F<V2T, V2T, V2T>( T, "Min", T, T, T, V2T.Min );
		F<V2T, V2T, V2T>( T, "Max", T, T, T, V2T.Max );
		Reg( Sig( T, "SmoothDamp", T, T, T, T + "Ref", Float ), 5, ( vm, a ) =>
		{ var vel = vm.Get<V2T>( a[2] ); var r = V2T.SmoothDamp( vm.Get<V2T>( a[0] ), vm.Get<V2T>( a[1] ), ref vel, vm.GetFloat( a[3] ) ); vm.Set( a[2], vel ); vm.Set( a[4], r ); } );
		F<V2T, V2T, V2T>( T, "op_Addition", T, T, T, ( x, y ) => x + y );
		F<V2T, V2T, V2T>( T, "op_Subtraction", T, T, T, ( x, y ) => x - y );
		F<V2T, V2T, V2T>( T, "op_Multiply", T, T, T, ( x, y ) => x * y );
		F<V2T, V2T, V2T>( T, "op_Division", T, T, T, ( x, y ) => x / y );
		F<V2T, V2T>( T, "op_UnaryNegation", T, T, x => -x );
		F<V2T, float, V2T>( T, "op_Multiply", T, Float, T, ( x, f ) => x * f );
		F<float, V2T, V2T>( T, "op_Multiply", Float, T, T, ( f, x ) => f * x );
		F<V2T, float, V2T>( T, "op_Division", T, Float, T, ( x, f ) => x / f );
		F<V2T, V2T, bool>( T, "op_Equality", T, T, Bool, ( x, y ) => x == y );
		F<V2T, V2T, bool>( T, "op_Inequality", T, T, Bool, ( x, y ) => x != y );
		F<V3T, V2T>( T, "op_Implicit", V3, T, x => (V2T)x );
		F<V2T, V3T>( T, "op_Implicit", T, V3, x => (V3T)x );
		F<V4T, V2T>( T, "op_Implicit", V4, T, x => (V2T)x );
		F<V2T, V4T>( T, "op_Implicit", T, V4, x => (V4T)x );
	}

	static void RegisterVector4()
	{
		const string T = V4;
		SG( T, "zero", T, () => V4T.zero ); SG( T, "one", T, () => V4T.one );
		F<float, float, float, float, V4T>( T, "ctor", Float, Float, Float, Float, T, ( x, y, z, w ) => new V4T( x, y, z, w ) );
		F<float, float, float, V4T>( T, "ctor", Float, Float, Float, T, ( x, y, z ) => new V4T( x, y, z ) );
		PS<V4T, float>( T, "x", Float, v => v.x, ( v, f ) => { v.x = f; return v; } );
		PS<V4T, float>( T, "y", Float, v => v.y, ( v, f ) => { v.y = f; return v; } );
		PS<V4T, float>( T, "z", Float, v => v.z, ( v, f ) => { v.z = f; return v; } );
		PS<V4T, float>( T, "w", Float, v => v.w, ( v, f ) => { v.w = f; return v; } );
		G<V4T, float>( T, "magnitude", Float, v => v.magnitude );
		G<V4T, float>( T, "sqrMagnitude", Float, v => v.sqrMagnitude );
		G<V4T, V4T>( T, "normalized", T, v => v.normalized );
		M<V4T, string>( T, "ToString", Str, v => v.ToString() );
		F<V4T, V4T, float>( T, "Dot", T, T, Float, V4T.Dot );
		F<V4T, V4T, float>( T, "Distance", T, T, Float, V4T.Distance );
		F<V4T, V4T, float, V4T>( T, "Lerp", T, T, Float, T, V4T.Lerp );
		F<V4T, V4T, float, V4T>( T, "LerpUnclamped", T, T, Float, T, V4T.LerpUnclamped );
		F<V4T, V4T, float, V4T>( T, "MoveTowards", T, T, Float, T, V4T.MoveTowards );
		F<V4T, V4T, V4T>( T, "Scale", T, T, T, V4T.Scale );
		F<V4T, V4T>( T, "Normalize", T, T, V4T.Normalize );
		F<V4T, V4T, V4T>( T, "op_Addition", T, T, T, ( x, y ) => x + y );
		F<V4T, V4T, V4T>( T, "op_Subtraction", T, T, T, ( x, y ) => x - y );
		F<V4T, V4T>( T, "op_UnaryNegation", T, T, x => -x );
		F<V4T, float, V4T>( T, "op_Multiply", T, Float, T, ( x, f ) => x * f );
		F<V4T, float, V4T>( T, "op_Division", T, Float, T, ( x, f ) => x / f );
		F<V4T, V4T, bool>( T, "op_Equality", T, T, Bool, ( x, y ) => x == y );
		F<V4T, V4T, bool>( T, "op_Inequality", T, T, Bool, ( x, y ) => x != y );
		F<V3T, V4T>( T, "op_Implicit", V3, T, x => (V4T)x );
		F<V4T, V3T>( T, "op_Implicit", T, V3, x => (V3T)x );
		F<CT, V4T>( T, "op_Implicit", Col, T, c => (V4T)c );
	}

	static void RegisterQuaternion()
	{
		const string T = Quat;
		SG( T, "identity", T, () => QT.identity );
		F<float, float, float, float, QT>( T, "ctor", Float, Float, Float, Float, T, ( x, y, z, w ) => new QT( x, y, z, w ) );
		PS<QT, float>( T, "x", Float, q => q.x, ( q, f ) => { q.x = f; return q; } );
		PS<QT, float>( T, "y", Float, q => q.y, ( q, f ) => { q.y = f; return q; } );
		PS<QT, float>( T, "z", Float, q => q.z, ( q, f ) => { q.z = f; return q; } );
		PS<QT, float>( T, "w", Float, q => q.w, ( q, f ) => { q.w = f; return q; } );
		PS<QT, V3T>( T, "eulerAngles", V3, q => q.eulerAngles, ( q, e ) => { q.eulerAngles = e; return q; } );
		G<QT, QT>( T, "normalized", T, q => q.normalized );
		Reg( Sig( T, "Normalize", Void ), 1, ( vm, a ) => { var q = vm.Get<QT>( a[0] ); q.Normalize(); vm.Set( a[0], q ); } );
		Reg( Sig( T, "Set", Void, Float, Float, Float, Float ), 5, ( vm, a ) => { var q = vm.Get<QT>( a[0] ); q.Set( vm.GetFloat( a[1] ), vm.GetFloat( a[2] ), vm.GetFloat( a[3] ), vm.GetFloat( a[4] ) ); vm.Set( a[0], q ); } );
		Reg( Sig( T, "SetFromToRotation", Void, V3, V3 ), 3, ( vm, a ) => { var q = vm.Get<QT>( a[0] ); q.SetFromToRotation( vm.Get<V3T>( a[1] ), vm.Get<V3T>( a[2] ) ); vm.Set( a[0], q ); } );
		Reg( Sig( T, "SetLookRotation", Void, V3 ), 2, ( vm, a ) => { var q = vm.Get<QT>( a[0] ); q.SetLookRotation( vm.Get<V3T>( a[1] ) ); vm.Set( a[0], q ); } );
		Reg( Sig( T, "SetLookRotation", Void, V3, V3 ), 3, ( vm, a ) => { var q = vm.Get<QT>( a[0] ); q.SetLookRotation( vm.Get<V3T>( a[1] ), vm.Get<V3T>( a[2] ) ); vm.Set( a[0], q ); } );
		Reg( Sig( T, "ToAngleAxis", Void, Float + "Ref", V3 + "Ref" ), 3, ( vm, a ) => { vm.Get<QT>( a[0] ).ToAngleAxis( out float ang, out V3T axis ); vm.Set( a[1], ang ); vm.Set( a[2], axis ); } );
		M<QT, string>( T, "ToString", Str, q => q.ToString() );
		M<QT, object, bool>( T, "Equals", Obj, Bool, ( q, o ) => q.Equals( o ) );
		F<float, V3T, QT>( T, "AngleAxis", Float, V3, T, QT.AngleAxis );
		F<float, float, float, QT>( T, "Euler", Float, Float, Float, T, QT.Euler );
		F<V3T, QT>( T, "Euler", V3, T, QT.Euler );
		F<V3T, V3T, QT>( T, "FromToRotation", V3, V3, T, QT.FromToRotation );
		F<QT, QT>( T, "Inverse", T, T, QT.Inverse );
		F<QT, QT, float, QT>( T, "Lerp", T, T, Float, T, QT.Lerp );
		F<QT, QT, float, QT>( T, "LerpUnclamped", T, T, Float, T, QT.LerpUnclamped );
		F<QT, QT, float, QT>( T, "Slerp", T, T, Float, T, QT.Slerp );
		F<QT, QT, float, QT>( T, "SlerpUnclamped", T, T, Float, T, QT.SlerpUnclamped );
		F<QT, QT, float, QT>( T, "RotateTowards", T, T, Float, T, QT.RotateTowards );
		F<V3T, QT>( T, "LookRotation", V3, T, QT.LookRotation );
		F<V3T, V3T, QT>( T, "LookRotation", V3, V3, T, QT.LookRotation );
		F<QT, QT>( T, "Normalize", T, T, QT.Normalize );
		F<QT, QT, float>( T, "Angle", T, T, Float, QT.Angle );
		F<QT, QT, float>( T, "Dot", T, T, Float, QT.Dot );
		F<QT, QT, QT>( T, "op_Multiply", T, T, T, ( x, y ) => x * y );
		F<QT, V3T, V3T>( T, "op_Multiply", T, V3, V3, ( q, v ) => q * v );
		F<QT, QT, bool>( T, "op_Equality", T, T, Bool, ( x, y ) => x == y );
		F<QT, QT, bool>( T, "op_Inequality", T, T, Bool, ( x, y ) => x != y );
	}

	static void RegisterColor()
	{
		const string T = Col;
		SG( T, "red", T, () => CT.red ); SG( T, "green", T, () => CT.green ); SG( T, "blue", T, () => CT.blue );
		SG( T, "white", T, () => CT.white ); SG( T, "black", T, () => CT.black ); SG( T, "yellow", T, () => CT.yellow );
		SG( T, "cyan", T, () => CT.cyan ); SG( T, "magenta", T, () => CT.magenta ); SG( T, "gray", T, () => CT.gray );
		SG( T, "grey", T, () => CT.grey ); SG( T, "clear", T, () => CT.clear );
		F<float, float, float, CT>( T, "ctor", Float, Float, Float, T, ( r, g, b ) => new CT( r, g, b ) );
		F<float, float, float, float, CT>( T, "ctor", Float, Float, Float, Float, T, ( r, g, b, al ) => new CT( r, g, b, al ) );
		PS<CT, float>( T, "r", Float, c => c.r, ( c, f ) => { c.r = f; return c; } );
		PS<CT, float>( T, "g", Float, c => c.g, ( c, f ) => { c.g = f; return c; } );
		PS<CT, float>( T, "b", Float, c => c.b, ( c, f ) => { c.b = f; return c; } );
		PS<CT, float>( T, "a", Float, c => c.a, ( c, f ) => { c.a = f; return c; } );
		G<CT, CT>( T, "gamma", T, c => c.gamma );
		G<CT, CT>( T, "linear", T, c => c.linear );
		G<CT, float>( T, "grayscale", Float, c => c.grayscale );
		G<CT, float>( T, "maxColorComponent", Float, c => c.maxColorComponent );
		M<CT, string>( T, "ToString", Str, c => c.ToString() );
		M<CT, object, bool>( T, "Equals", Obj, Bool, ( c, o ) => c.Equals( o ) );
		F<CT, CT, float, CT>( T, "Lerp", T, T, Float, T, CT.Lerp );
		F<CT, CT, float, CT>( T, "LerpUnclamped", T, T, Float, T, CT.LerpUnclamped );
		F<float, float, float, CT>( T, "HSVToRGB", Float, Float, Float, T, CT.HSVToRGB );
		F<float, float, float, bool, CT>( T, "HSVToRGB", Float, Float, Float, Bool, T, CT.HSVToRGB );
		Reg( Sig( T, "RGBToHSV", Void, T, Float + "Ref", Float + "Ref", Float + "Ref" ), 4, ( vm, a ) =>
		{ CT.RGBToHSV( vm.Get<CT>( a[0] ), out float h, out float s, out float v ); vm.Set( a[1], h ); vm.Set( a[2], s ); vm.Set( a[3], v ); } );
		F<CT, CT, CT>( T, "op_Addition", T, T, T, ( x, y ) => x + y );
		F<CT, CT, CT>( T, "op_Subtraction", T, T, T, ( x, y ) => x - y );
		F<CT, CT, CT>( T, "op_Multiply", T, T, T, ( x, y ) => x * y );
		F<CT, float, CT>( T, "op_Multiply", T, Float, T, ( x, f ) => x * f );
		F<float, CT, CT>( T, "op_Multiply", Float, T, T, ( f, x ) => f * x );
		F<CT, float, CT>( T, "op_Division", T, Float, T, ( x, f ) => x / f );
		F<CT, CT, bool>( T, "op_Equality", T, T, Bool, ( x, y ) => x == y );
		F<CT, CT, bool>( T, "op_Inequality", T, T, Bool, ( x, y ) => x != y );
		F<CT, V4T>( T, "op_Implicit", T, V4, c => (V4T)c );
		F<V4T, CT>( T, "op_Implicit", V4, T, v => (CT)v );
		F<C32T, CT>( T, "op_Implicit", Col32, T, c => (CT)c );
		F<CT, C32T>( T, "op_Implicit", T, Col32, c => (C32T)c );

		const string T32 = Col32;
		F<byte, byte, byte, byte, C32T>( T32, "ctor", Byte, Byte, Byte, Byte, T32, ( r, g, b, al ) => new C32T( r, g, b, al ) );
		PS<C32T, byte>( T32, "r", Byte, c => c.r, ( c, v ) => { c.r = v; return c; } );
		PS<C32T, byte>( T32, "g", Byte, c => c.g, ( c, v ) => { c.g = v; return c; } );
		PS<C32T, byte>( T32, "b", Byte, c => c.b, ( c, v ) => { c.b = v; return c; } );
		PS<C32T, byte>( T32, "a", Byte, c => c.a, ( c, v ) => { c.a = v; return c; } );
		M<C32T, string>( T32, "ToString", Str, c => c.ToString() );
		F<C32T, C32T, float, C32T>( T32, "Lerp", T32, T32, Float, T32, C32T.Lerp );
		F<C32T, C32T, float, C32T>( T32, "LerpUnclamped", T32, T32, Float, T32, C32T.LerpUnclamped );
		F<C32T, CT>( T32, "op_Implicit", T32, Col, c => (CT)c );
		F<CT, C32T>( T32, "op_Implicit", Col, T32, c => (C32T)c );
	}

	static void RegisterMathf()
	{
		const string T = "UnityEngineMathf";
		SG( T, "PI", Float, () => MF.PI );
		SG( T, "Infinity", Float, () => MF.Infinity );
		SG( T, "NegativeInfinity", Float, () => MF.NegativeInfinity );
		SG( T, "Deg2Rad", Float, () => MF.Deg2Rad );
		SG( T, "Rad2Deg", Float, () => MF.Rad2Deg );
		SG( T, "Epsilon", Float, () => MF.Epsilon );
		F<float, float>( T, "Abs", Float, Float, MF.Abs );
		F<int, int>( T, "Abs", Int, Int, MF.Abs );
		F<float, float, bool>( T, "Approximately", Float, Float, Bool, MF.Approximately );
		F<float, float>( T, "Ceil", Float, Float, MF.Ceil );
		F<float, int>( T, "CeilToInt", Float, Int, MF.CeilToInt );
		F<float, float>( T, "Floor", Float, Float, MF.Floor );
		F<float, int>( T, "FloorToInt", Float, Int, MF.FloorToInt );
		F<float, float>( T, "Round", Float, Float, MF.Round );
		F<float, int>( T, "RoundToInt", Float, Int, MF.RoundToInt );
		F<float, float, float, float>( T, "Clamp", Float, Float, Float, Float, MF.Clamp );
		F<int, int, int, int>( T, "Clamp", Int, Int, Int, Int, MF.Clamp );
		F<float, float>( T, "Clamp01", Float, Float, MF.Clamp01 );
		F<float, float, float, float>( T, "Lerp", Float, Float, Float, Float, MF.Lerp );
		F<float, float, float, float>( T, "LerpUnclamped", Float, Float, Float, Float, MF.LerpUnclamped );
		F<float, float, float, float>( T, "LerpAngle", Float, Float, Float, Float, MF.LerpAngle );
		F<float, float, float, float>( T, "InverseLerp", Float, Float, Float, Float, MF.InverseLerp );
		F<float, float, float>( T, "Max", Float, Float, Float, MF.Max );
		F<int, int, int>( T, "Max", Int, Int, Int, MF.Max );
		F<float, float, float>( T, "Min", Float, Float, Float, MF.Min );
		F<int, int, int>( T, "Min", Int, Int, Int, MF.Min );
		F<float[], float>( T, "Max", "SystemSingleArray", Float, MF.Max );
		F<float[], float>( T, "Min", "SystemSingleArray", Float, MF.Min );
		F<int[], int>( T, "Max", "SystemInt32Array", Int, MF.Max );
		F<int[], int>( T, "Min", "SystemInt32Array", Int, MF.Min );
		F<float, float, float, float>( T, "MoveTowards", Float, Float, Float, Float, MF.MoveTowards );
		F<float, float, float, float>( T, "MoveTowardsAngle", Float, Float, Float, Float, MF.MoveTowardsAngle );
		F<float, float, float, float>( T, "SmoothStep", Float, Float, Float, Float, MF.SmoothStep );
		F<float, float, float>( T, "DeltaAngle", Float, Float, Float, MF.DeltaAngle );
		F<float, float, float>( T, "Repeat", Float, Float, Float, MF.Repeat );
		F<float, float, float>( T, "PingPong", Float, Float, Float, MF.PingPong );
		F<float, float, float>( T, "Pow", Float, Float, Float, MF.Pow );
		F<float, float>( T, "Sqrt", Float, Float, MF.Sqrt );
		F<float, float>( T, "Exp", Float, Float, MF.Exp );
		F<float, float>( T, "Log", Float, Float, MF.Log );
		F<float, float, float>( T, "Log", Float, Float, Float, MF.Log );
		F<float, float>( T, "Log10", Float, Float, MF.Log10 );
		F<float, float>( T, "Sin", Float, Float, MF.Sin );
		F<float, float>( T, "Cos", Float, Float, MF.Cos );
		F<float, float>( T, "Tan", Float, Float, MF.Tan );
		F<float, float>( T, "Asin", Float, Float, MF.Asin );
		F<float, float>( T, "Acos", Float, Float, MF.Acos );
		F<float, float>( T, "Atan", Float, Float, MF.Atan );
		F<float, float, float>( T, "Atan2", Float, Float, Float, MF.Atan2 );
		F<float, float>( T, "Sign", Float, Float, MF.Sign );
		F<int, bool>( T, "IsPowerOfTwo", Int, Bool, MF.IsPowerOfTwo );
		F<int, int>( T, "NextPowerOfTwo", Int, Int, MF.NextPowerOfTwo );
		F<int, int>( T, "ClosestPowerOfTwo", Int, Int, MF.ClosestPowerOfTwo );
		F<float, float, float>( T, "PerlinNoise", Float, Float, Float, MF.PerlinNoise );
		F<float, float>( T, "GammaToLinearSpace", Float, Float, MF.GammaToLinearSpace );
		F<float, float>( T, "LinearToGammaSpace", Float, Float, MF.LinearToGammaSpace );
		F<float, float, float, float>( T, "Gamma", Float, Float, Float, Float, MF.Gamma );
		Reg( Sig( T, "SmoothDamp", Float, Float, Float, Float + "Ref", Float ), 5, ( vm, a ) =>
		{ var vel = vm.GetFloat( a[2] ); var r = MF.SmoothDamp( vm.GetFloat( a[0] ), vm.GetFloat( a[1] ), ref vel, vm.GetFloat( a[3] ) ); vm.Set( a[2], vel ); vm.Set( a[4], r ); } );
		Reg( Sig( T, "SmoothDamp", Float, Float, Float, Float + "Ref", Float, Float ), 6, ( vm, a ) =>
		{ var vel = vm.GetFloat( a[2] ); var r = MF.SmoothDamp( vm.GetFloat( a[0] ), vm.GetFloat( a[1] ), ref vel, vm.GetFloat( a[3] ), vm.GetFloat( a[4] ) ); vm.Set( a[2], vel ); vm.Set( a[5], r ); } );
		Reg( Sig( T, "SmoothDamp", Float, Float, Float, Float + "Ref", Float, Float, Float ), 7, ( vm, a ) =>
		{ var vel = vm.GetFloat( a[2] ); var r = MF.SmoothDamp( vm.GetFloat( a[0] ), vm.GetFloat( a[1] ), ref vel, vm.GetFloat( a[3] ), vm.GetFloat( a[4] ), vm.GetFloat( a[5] ) ); vm.Set( a[2], vel ); vm.Set( a[6], r ); } );
		Reg( Sig( T, "SmoothDampAngle", Float, Float, Float, Float + "Ref", Float ), 5, ( vm, a ) =>
		{ var vel = vm.GetFloat( a[2] ); var r = MF.SmoothDampAngle( vm.GetFloat( a[0] ), vm.GetFloat( a[1] ), ref vel, vm.GetFloat( a[3] ) ); vm.Set( a[2], vel ); vm.Set( a[4], r ); } );
	}

	static void RegisterRandomTime()
	{
		const string R = "UnityEngineRandom";
		F<float, float, float>( R, "Range", Float, Float, Float, UnityEngine.Random.Range );
		F<int, int, int>( R, "Range", Int, Int, Int, UnityEngine.Random.Range );
		SG( R, "value", Float, () => UnityEngine.Random.value );
		SG( R, "insideUnitSphere", V3, () => UnityEngine.Random.insideUnitSphere );
		SG( R, "onUnitSphere", V3, () => UnityEngine.Random.onUnitSphere );
		SG( R, "insideUnitCircle", V2, () => UnityEngine.Random.insideUnitCircle );
		SG( R, "rotation", Quat, () => UnityEngine.Random.rotation );
		SG( R, "rotationUniform", Quat, () => UnityEngine.Random.rotationUniform );
		SA<int>( R, "InitState", Int, UnityEngine.Random.InitState );
		F( R, "ColorHSV", Col, () => UnityEngine.Random.ColorHSV() );
		F<float, float, CT>( R, "ColorHSV", Float, Float, Col, ( a, b ) => UnityEngine.Random.ColorHSV( a, b ) );
		F<float, float, float, float, CT>( R, "ColorHSV", Float, Float, Float, Float, Col, ( a, b, c, d ) => UnityEngine.Random.ColorHSV( a, b, c, d ) );

		const string T = "UnityEngineTime";
		SG( T, "time", Float, () => UnityEngine.Time.time );
		SG( T, "deltaTime", Float, () => UnityEngine.Time.deltaTime );
		SG( T, "fixedDeltaTime", Float, () => UnityEngine.Time.fixedDeltaTime );
		SG( T, "frameCount", Int, () => UnityEngine.Time.frameCount );
		SG( T, "realtimeSinceStartup", Float, () => UnityEngine.Time.realtimeSinceStartup );
		SG( T, "timeSinceLevelLoad", Float, () => UnityEngine.Time.timeSinceLevelLoad );
		SG( T, "unscaledTime", Float, () => UnityEngine.Time.unscaledTime );
		SG( T, "unscaledDeltaTime", Float, () => UnityEngine.Time.unscaledDeltaTime );
		SG( T, "smoothDeltaTime", Float, () => UnityEngine.Time.deltaTime );
		SG( T, "fixedTime", Float, () => UnityEngine.Time.fixedTime );
		SG( T, "timeAsDouble", Double, () => (double)UnityEngine.Time.time );
		SG( T, "realtimeSinceStartupAsDouble", Double, () => (double)UnityEngine.Time.realtimeSinceStartup );
		SP( T, "timeScale", Float, () => UnityEngine.Time.timeScale, v => UnityEngine.Time.timeScale = v );
	}
}
