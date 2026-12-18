using System;
using V3T = UnityEngine.Vector3;
using QT = UnityEngine.Quaternion;
using CT = UnityEngine.Color;
using GOT = UnityEngine.GameObject;
using TRT = UnityEngine.Transform;
using UOT = UnityEngine.Object;
using CompT = UnityEngine.Component;

namespace VRC2Sbox.Udon;

// UnityEngine: Debug, Object, GameObject, Transform, Component, Behaviour, Collider, Collision, Rigidbody,
// AudioSource, AudioClip, Light, Renderer, Material, Texture, Animator, Physics, Input, LayerMask, RaycastHit, Ray, Bounds
public static partial class UdonExterns
{
	static void RegisterUnityObjects()
	{
		RegisterDebug();
		RegisterObject();
		RegisterGameObject();
		RegisterComponentQueries();
		RegisterTransform();
		RegisterComponents();
		RegisterPhysics();
		RegisterInput();
	}

	static void RegisterDebug()
	{
		const string T = "UnityEngineDebug";
		SA<object>( T, "Log", Obj, o => UnityEngine.Debug.Log( o ) );
		SA<object>( T, "LogWarning", Obj, o => UnityEngine.Debug.LogWarning( o ) );
		SA<object>( T, "LogError", Obj, o => UnityEngine.Debug.LogError( o ) );
		SA<object, UOT>( T, "Log", Obj, UObj, ( o, c ) => UnityEngine.Debug.Log( o ) );
		SA<object, UOT>( T, "LogWarning", Obj, UObj, ( o, c ) => UnityEngine.Debug.LogWarning( o ) );
		SA<object, UOT>( T, "LogError", Obj, UObj, ( o, c ) => UnityEngine.Debug.LogError( o ) );
		Reg( Sig( T, "LogFormat", Void, Str, ObjArr ), 2, ( vm, a ) => UnityEngine.Debug.Log( Fmt( vm.GetString( a[0] ), ToObjArray( vm[a[1]] ) ) ) );
		Reg( Sig( T, "LogWarningFormat", Void, Str, ObjArr ), 2, ( vm, a ) => UnityEngine.Debug.LogWarning( Fmt( vm.GetString( a[0] ), ToObjArray( vm[a[1]] ) ) ) );
		Reg( Sig( T, "LogErrorFormat", Void, Str, ObjArr ), 2, ( vm, a ) => UnityEngine.Debug.LogError( Fmt( vm.GetString( a[0] ), ToObjArray( vm[a[1]] ) ) ) );
		SA<V3T, V3T>( T, "DrawLine", V3, V3, ( x, y ) => UnityEngine.Debug.DrawLine( x, y ) );
		SA<V3T, V3T, CT>( T, "DrawLine", V3, V3, Col, ( x, y, c ) => UnityEngine.Debug.DrawLine( x, y, c ) );
		SA<V3T, V3T, CT, float>( T, "DrawLine", V3, V3, Col, Float, ( x, y, c, d ) => UnityEngine.Debug.DrawLine( x, y, c, d ) );
		SA<V3T, V3T>( T, "DrawRay", V3, V3, ( x, y ) => UnityEngine.Debug.DrawRay( x, y ) );
		SA<V3T, V3T, CT>( T, "DrawRay", V3, V3, Col, ( x, y, c ) => UnityEngine.Debug.DrawRay( x, y, c ) );
		SA<V3T, V3T, CT, float>( T, "DrawRay", V3, V3, Col, Float, ( x, y, c, d ) => UnityEngine.Debug.DrawRay( x, y, c, d ) );
		SA<bool>( T, "Assert", Bool, b => { if ( !b ) UnityEngine.Debug.LogError( "Assertion failed" ); } );
		SA<bool, object>( T, "Assert", Bool, Obj, ( b, m ) => { if ( !b ) UnityEngine.Debug.LogError( m ); } );
	}

	static void RegisterObject()
	{
		const string T = UObj;
		P<UOT, string>( T, "name", Str, o => o.name, ( o, v ) => o.name = v );
		M<UOT, int>( T, "GetInstanceID", Int, o => o.GetInstanceID() );
		M<UOT, string>( T, "ToString", Str, o => o.ToString() );
		M<UOT, object, bool>( T, "Equals", Obj, Bool, ( o, x ) => OpEquals( o, x ) );
		M<UOT, int>( T, "GetHashCode", Int, o => o.GetHashCode() );
		Reg( Sig( T, "op_Equality", Bool, UObj, UObj ), 3, ( vm, a ) => vm.Set( a[2], OpEquals( vm[a[0]], vm[a[1]] ) ) );
		Reg( Sig( T, "op_Inequality", Bool, UObj, UObj ), 3, ( vm, a ) => vm.Set( a[2], !OpEquals( vm[a[0]], vm[a[1]] ) ) );
		Reg( Sig( T, "op_Implicit", Bool, UObj ), 2, ( vm, a ) => vm.Set( a[1], IsAlive( vm[a[0]] ) ) );
		SA<UOT>( T, "Destroy", UObj, o => UOT.Destroy( o ) );
		SA<UOT, float>( T, "Destroy", UObj, Float, ( o, t ) => UOT.Destroy( o, t ) );
		SA<UOT>( T, "DestroyImmediate", UObj, o => UOT.Destroy( o ) );
		F<UOT, UOT>( T, "Instantiate", UObj, UObj, o => UOT.Instantiate( o ) );
		F<UOT, V3T, QT, UOT>( T, "Instantiate", UObj, V3, Quat, UObj, ( o, p, r ) => UOT.Instantiate( o, p, r ) );
		F<UOT, V3T, QT, TRT, UOT>( T, "Instantiate", UObj, V3, Quat, TR, UObj, ( o, p, r, par ) => UOT.Instantiate( o, p, r, par ) );
		F<UOT, TRT, UOT>( T, "Instantiate", UObj, TR, UObj, ( o, par ) => UOT.Instantiate( o, par ) );
		F<UOT, TRT, bool, UOT>( T, "Instantiate", UObj, TR, Bool, UObj, ( o, par, w ) => UOT.Instantiate( o, par, w ) );
		// Generic Instantiate<T>: same implementation, arity inferred from the PUSHes
		Raw( "UnityEngineObject.__Instantiate__T__T", -1, ( vm, a ) => vm.Set( a[a.Length - 1], UOT.Instantiate( vm.Get<UOT>( a[0] ) ) ) );
		Raw( "VRCSDKBaseVRCInstantiate.__Instantiate__UnityEngineGameObject__UnityEngineGameObject", 2, ( vm, a ) =>
			vm.Set( a[1], UOT.Instantiate( vm.Get<GOT>( a[0] ) ) ) );
		Raw( "VRCInstantiate.__Instantiate__UnityEngineGameObject__UnityEngineGameObject", 2, ( vm, a ) =>
			vm.Set( a[1], UOT.Instantiate( vm.Get<GOT>( a[0] ) ) ) );
		SA<UOT>( T, "DontDestroyOnLoad", UObj, o => { } );
	}

	static void RegisterGameObject()
	{
		const string T = GO;
		A<GOT, bool>( T, "SetActive", Bool, ( g, v ) => g.SetActive( v ) );
		G<GOT, bool>( T, "activeSelf", Bool, g => g.activeSelf );
		G<GOT, bool>( T, "activeInHierarchy", Bool, g => g.activeInHierarchy );
		G<GOT, TRT>( T, "transform", TR, g => g.transform );
		G<GOT, GOT>( T, "gameObject", GO, g => g );
		P<GOT, int>( T, "layer", Int, g => g.layer, ( g, v ) => g.layer = v );
		P<GOT, string>( T, "tag", Str, g => g.tag, ( g, v ) => g.tag = v );
		M<GOT, string, bool>( T, "CompareTag", Str, Bool, ( g, t ) => g.CompareTag( t ) );
		F<string, GOT>( T, "Find", Str, GO, GOT.Find );
		P<GOT, string>( T, "name", Str, g => g.name, ( g, v ) => g.name = v );
		G<GOT, bool>( T, "isStatic", Bool, g => false );
		M<GOT, string>( T, "ToString", Str, g => g.ToString() );
		Reg( Sig( T, "SendMessage", Void, Str ), 2, ( vm, a ) => SendMessageCompat( vm[a[0]], vm.GetString( a[1] ) ) );
		Reg( Sig( T, "SendMessage", Void, Str, Obj ), 3, ( vm, a ) => SendMessageCompat( vm[a[0]], vm.GetString( a[1] ) ) );
	}

	/// <summary>SendMessage: relayed as SendCustomEvent to every UdonBehaviour on the object.</summary>
	static void SendMessageCompat( object target, string method )
	{
		var go = UdonInterop.AsGameObject( target );
		if ( go is null || string.IsNullOrEmpty( method ) ) return;
		foreach ( var c in UdonInterop.FindComponents( go, "VRC.Udon.UdonBehaviour", UdonInterop.Query.Self, true, false ) )
			UdonInterop.Receiver( c )?.SendCustomEvent( method );
	}

	/// <summary>GetComponent(s)[InChildren|InParent]: Udon types (SystemType, SystemString) and generic variants (__T).</summary>
	static void RegisterComponentQueries()
	{
		foreach ( var T in new[] { GO, Comp, UB, TR } )
		{
			RegQuery( T, "GetComponent", UdonInterop.Query.Self, false, false );
			RegQuery( T, "GetComponents", UdonInterop.Query.Self, true, false );
			RegQuery( T, "GetComponentInChildren", UdonInterop.Query.Children, false, true );
			RegQuery( T, "GetComponentsInChildren", UdonInterop.Query.Children, true, true );
			RegQuery( T, "GetComponentInParent", UdonInterop.Query.Parent, false, true );
			RegQuery( T, "GetComponentsInParent", UdonInterop.Query.Parent, true, true );
			// GetComponent(string)
			Reg( Sig( T, "GetComponent", Comp, Str ), 3, ( vm, a ) =>
				vm.Set( a[2], UdonInterop.GetComponentByTypeName( UdonInterop.AsGameObject( vm[a[0]] ), QualifyTypeName( vm.GetString( a[1] ) ) ) ) );
		}
	}

	static void RegQuery( string T, string method, UdonInterop.Query q, bool plural, bool hasInactiveFlag )
	{
		string ret = plural ? Comp + "Array" : Comp;
		// Typed form: (SystemType) and (SystemType, SystemBoolean)
		Reg( Sig( T, method, ret, SType ), 3, ( vm, a ) =>
		{
			var type = vm[a[1]] as VRC2Sbox.TypeRef;
			bool inactive = q == UdonInterop.Query.Parent; // GetComponent(s)InParent(Type) includes inactive objects in Unity ≥ 2021
			vm.Set( a[2], plural ? UdonInterop.FindComponentsArray( vm[a[0]], type?.Name, q, inactive )
				: UdonInterop.FindComponent( vm[a[0]], type?.Name, q, inactive ) );
		} );
		if ( hasInactiveFlag )
		{
			Reg( Sig( T, method, ret, SType, Bool ), 4, ( vm, a ) =>
			{
				var type = vm[a[1]] as VRC2Sbox.TypeRef;
				bool inactive = vm.GetBool( a[2] );
				vm.Set( a[3], plural ? UdonInterop.FindComponentsArray( vm[a[0]], type?.Name, q, inactive )
					: UdonInterop.FindComponent( vm[a[0]], type?.Name, q, inactive ) );
			} );
		}
		// Generic forms: __Method__T, __Method__TArray, __Method__SystemBoolean__T… (type passed as SystemType; arity = PUSH count)
		Action<UdonVm, uint[]> generic = ( vm, a ) =>
		{
			string typeName = null;
			bool inactive = q == UdonInterop.Query.Parent;
			for ( int i = 1; i < a.Length - 1; i++ )
			{
				var v = vm[a[i]];
				if ( v is VRC2Sbox.TypeRef tr ) typeName = tr.Name;
				else if ( v is bool b ) inactive = b;
			}
			typeName ??= "UnityEngine.Component";
			vm.Set( a[a.Length - 1], plural ? UdonInterop.FindComponentsArray( vm[a[0]], typeName, q, inactive )
				: UdonInterop.FindComponent( vm[a[0]], typeName, q, inactive ) );
		};
		string gret = plural ? "TArray" : "T";
		Raw( T + ".__" + method + "__" + gret, -1, generic );
		if ( hasInactiveFlag ) Raw( T + ".__" + method + "__" + Bool + "__" + gret, -1, generic );
	}

	/// <summary>"AudioSource" → "UnityEngine.AudioSource" (GetComponent(string) takes a short name).</summary>
	static string QualifyTypeName( string n )
	{
		if ( string.IsNullOrEmpty( n ) || n.Contains( '.' ) ) return n;
		if ( n == "UdonBehaviour" ) return "VRC.Udon.UdonBehaviour";
		if ( n == "VRCPickup" || n == "VRCObjectSync" || n == "VRCStation" ) return "VRC.SDK3.Components." + n;
		return UdonTypes.ByNet( "UnityEngine." + n ) != null ? "UnityEngine." + n : n;
	}

	static void RegisterTransform()
	{
		const string T = TR;
		P<TRT, V3T>( T, "position", V3, t => t.position, ( t, v ) => t.position = v );
		P<TRT, V3T>( T, "localPosition", V3, t => t.localPosition, ( t, v ) => t.localPosition = v );
		P<TRT, QT>( T, "rotation", Quat, t => t.rotation, ( t, v ) => t.rotation = v );
		P<TRT, QT>( T, "localRotation", Quat, t => t.localRotation, ( t, v ) => t.localRotation = v );
		P<TRT, V3T>( T, "eulerAngles", V3, t => t.eulerAngles, ( t, v ) => t.eulerAngles = v );
		P<TRT, V3T>( T, "localEulerAngles", V3, t => t.localEulerAngles, ( t, v ) => t.localEulerAngles = v );
		P<TRT, V3T>( T, "localScale", V3, t => t.localScale, ( t, v ) => t.localScale = v );
		G<TRT, V3T>( T, "lossyScale", V3, t => t.lossyScale );
		P<TRT, TRT>( T, "parent", TR, t => t.parent, ( t, v ) => t.parent = v );
		G<TRT, TRT>( T, "root", TR, t => t.root );
		G<TRT, int>( T, "childCount", Int, t => t.childCount );
		P<TRT, V3T>( T, "forward", V3, t => t.forward, ( t, v ) => t.forward = v );
		P<TRT, V3T>( T, "right", V3, t => t.right, ( t, v ) => t.right = v );
		P<TRT, V3T>( T, "up", V3, t => t.up, ( t, v ) => t.up = v );
		A<TRT, TRT>( T, "SetParent", TR, ( t, p ) => t.SetParent( p ) );
		A<TRT, TRT, bool>( T, "SetParent", TR, Bool, ( t, p, w ) => t.SetParent( p, w ) );
		M<TRT, int, TRT>( T, "GetChild", Int, TR, ( t, i ) => t.GetChild( i ) );
		M<TRT, string, TRT>( T, "Find", Str, TR, ( t, n ) => t.Find( n ) );
		M<TRT, string, TRT>( T, "FindChild", Str, TR, ( t, n ) => t.Find( n ) );
		M<TRT, V3T, V3T>( T, "TransformPoint", V3, V3, ( t, v ) => t.TransformPoint( v ) );
		M<TRT, float, float, float, V3T>( T, "TransformPoint", Float, Float, Float, V3, ( t, x, y, z ) => t.TransformPoint( new V3T( x, y, z ) ) );
		M<TRT, V3T, V3T>( T, "TransformDirection", V3, V3, ( t, v ) => t.TransformDirection( v ) );
		M<TRT, V3T, V3T>( T, "TransformVector", V3, V3, ( t, v ) => t.TransformVector( v ) );
		M<TRT, V3T, V3T>( T, "InverseTransformPoint", V3, V3, ( t, v ) => t.InverseTransformPoint( v ) );
		M<TRT, float, float, float, V3T>( T, "InverseTransformPoint", Float, Float, Float, V3, ( t, x, y, z ) => t.InverseTransformPoint( new V3T( x, y, z ) ) );
		M<TRT, V3T, V3T>( T, "InverseTransformDirection", V3, V3, ( t, v ) => t.InverseTransformDirection( v ) );
		M<TRT, V3T, V3T>( T, "InverseTransformVector", V3, V3, ( t, v ) => t.InverseTransformVector( v ) );
		A<TRT, TRT>( T, "LookAt", TR, ( t, o ) => t.LookAt( o ) );
		A<TRT, V3T>( T, "LookAt", V3, ( t, p ) => t.LookAt( p ) );
		A<TRT, TRT, V3T>( T, "LookAt", TR, V3, ( t, o, up ) => t.LookAt( o, up ) );
		A<TRT, V3T, V3T>( T, "LookAt", V3, V3, ( t, p, up ) => t.LookAt( p, up ) );
		A<TRT, V3T>( T, "Rotate", V3, ( t, e ) => t.Rotate( e ) );
		A<TRT, V3T, int>( T, "Rotate", V3, Space, ( t, e, s ) => t.Rotate( e, (UnityEngine.Space)s ) );
		A<TRT, float, float, float>( T, "Rotate", Float, Float, Float, ( t, x, y, z ) => t.Rotate( x, y, z ) );
		A<TRT, float, float, float, int>( T, "Rotate", Float, Float, Float, Space, ( t, x, y, z, s ) => t.Rotate( x, y, z, (UnityEngine.Space)s ) );
		A<TRT, V3T, float>( T, "Rotate", V3, Float, ( t, axis, ang ) => t.Rotate( axis, ang ) );
		A<TRT, V3T, float, int>( T, "Rotate", V3, Float, Space, ( t, axis, ang, s ) => t.Rotate( axis, ang, (UnityEngine.Space)s ) );
		A<TRT, V3T, V3T, float>( T, "RotateAround", V3, V3, Float, ( t, p, axis, ang ) => t.RotateAround( p, axis, ang ) );
		A<TRT, V3T>( T, "Translate", V3, ( t, v ) => t.Translate( v ) );
		A<TRT, V3T, int>( T, "Translate", V3, Space, ( t, v, s ) => t.Translate( v, (UnityEngine.Space)s ) );
		A<TRT, float, float, float>( T, "Translate", Float, Float, Float, ( t, x, y, z ) => t.Translate( x, y, z ) );
		A<TRT, float, float, float, int>( T, "Translate", Float, Float, Float, Space, ( t, x, y, z, s ) => t.Translate( new V3T( x, y, z ), (UnityEngine.Space)s ) );
		A<TRT, V3T, TRT>( T, "Translate", V3, TR, ( t, v, rel ) => t.Translate( rel != null ? rel.TransformDirection( v ) : v, UnityEngine.Space.World ) );
		A<TRT, V3T, QT>( T, "SetPositionAndRotation", V3, Quat, ( t, p, r ) => t.SetPositionAndRotation( p, r ) );
		A<TRT, V3T, QT>( T, "SetLocalPositionAndRotation", V3, Quat, ( t, p, r ) => { t.localPosition = p; t.localRotation = r; } );
		Reg( Sig( T, "GetPositionAndRotation", Void, V3 + "Ref", Quat + "Ref" ), 3, ( vm, a ) =>
		{ var t = vm.Get<TRT>( a[0] ); vm.Set( a[1], t.position ); vm.Set( a[2], t.rotation ); } );
		Reg( Sig( T, "GetLocalPositionAndRotation", Void, V3 + "Ref", Quat + "Ref" ), 3, ( vm, a ) =>
		{ var t = vm.Get<TRT>( a[0] ); vm.Set( a[1], t.localPosition ); vm.Set( a[2], t.localRotation ); } );
		M<TRT, int>( T, "GetSiblingIndex", Int, t => t.GetSiblingIndex() );
		A<TRT, int>( T, "SetSiblingIndex", Int, ( t, i ) => t.SetSiblingIndex( i ) );
		A<TRT>( T, "SetAsFirstSibling", t => t.SetAsFirstSibling() );
		A<TRT>( T, "SetAsLastSibling", t => t.SetAsLastSibling() );
		M<TRT, TRT, bool>( T, "IsChildOf", TR, Bool, ( t, p ) => t.IsChildOf( p ) );
		A<TRT>( T, "DetachChildren", t => t.DetachChildren() );
		P<TRT, bool>( T, "hasChanged", Bool, t => true, ( t, v ) => { } );
	}

	static void RegisterComponents()
	{
		// Component / Behaviour
		G<CompT, GOT>( Comp, "gameObject", GO, c => c.gameObject );
		G<CompT, TRT>( Comp, "transform", TR, c => c.transform );
		P<CompT, string>( Comp, "tag", Str, c => c.gameObject.tag, ( c, v ) => c.gameObject.tag = v );
		P<CompT, string>( Comp, "name", Str, c => c.gameObject.name, ( c, v ) => c.gameObject.name = v );
		M<CompT, string, bool>( Comp, "CompareTag", Str, Bool, ( c, t ) => c.gameObject.CompareTag( t ) );
		Reg( Sig( Comp, "SendMessage", Void, Str ), 2, ( vm, a ) => SendMessageCompat( vm[a[0]], vm.GetString( a[1] ) ) );
		P<UnityEngine.Behaviour, bool>( Beh, "enabled", Bool, b => b.enabled, ( b, v ) => b.enabled = v );
		G<UnityEngine.Behaviour, bool>( Beh, "isActiveAndEnabled", Bool, b => b.enabled && b.gameObject.activeInHierarchy );

		// Collider
		P<UnityEngine.Collider, bool>( Coll, "enabled", Bool, c => c.enabled, ( c, v ) => c.enabled = v );
		P<UnityEngine.Collider, bool>( Coll, "isTrigger", Bool, c => c.isTrigger, ( c, v ) => c.isTrigger = v );
		G<UnityEngine.Collider, UnityEngine.Bounds>( Coll, "bounds", Bounds, c => c.bounds );
		G<UnityEngine.Collider, UnityEngine.Rigidbody>( Coll, "attachedRigidbody", RB, c => c.gameObject.GetComponentInParent<UnityEngine.Rigidbody>() );

		// Collision (OnCollisionEnter parameter)
		const string CO = "UnityEngineCollision";
		G<UnityEngine.Collision, UnityEngine.Collider>( CO, "collider", Coll, c => c.collider );
		G<UnityEngine.Collision, GOT>( CO, "gameObject", GO, c => c.gameObject );
		G<UnityEngine.Collision, TRT>( CO, "transform", TR, c => c.transform );
		G<UnityEngine.Collision, UnityEngine.Rigidbody>( CO, "rigidbody", RB, c => c.rigidbody );
		G<UnityEngine.Collision, V3T>( CO, "relativeVelocity", V3, c => c.relativeVelocity );

		// Rigidbody
		const string R = RB;
		P<UnityEngine.Rigidbody, V3T>( R, "velocity", V3, r => r.velocity, ( r, v ) => r.velocity = v );
		P<UnityEngine.Rigidbody, V3T>( R, "linearVelocity", V3, r => r.velocity, ( r, v ) => r.velocity = v );
		P<UnityEngine.Rigidbody, V3T>( R, "angularVelocity", V3, r => r.angularVelocity, ( r, v ) => r.angularVelocity = v );
		P<UnityEngine.Rigidbody, bool>( R, "isKinematic", Bool, r => r.isKinematic, ( r, v ) => r.isKinematic = v );
		P<UnityEngine.Rigidbody, bool>( R, "useGravity", Bool, r => r.useGravity, ( r, v ) => r.useGravity = v );
		P<UnityEngine.Rigidbody, float>( R, "mass", Float, r => r.mass, ( r, v ) => r.mass = v );
		P<UnityEngine.Rigidbody, float>( R, "drag", Float, r => r.drag, ( r, v ) => r.drag = v );
		P<UnityEngine.Rigidbody, float>( R, "angularDrag", Float, r => r.angularDrag, ( r, v ) => r.angularDrag = v );
		P<UnityEngine.Rigidbody, V3T>( R, "position", V3, r => r.position, ( r, v ) => r.position = v );
		P<UnityEngine.Rigidbody, QT>( R, "rotation", Quat, r => r.rotation, ( r, v ) => r.rotation = v );
		A<UnityEngine.Rigidbody, V3T>( R, "AddForce", V3, ( r, f ) => r.AddForce( f ) );
		A<UnityEngine.Rigidbody, V3T, int>( R, "AddForce", V3, ForceMode, ( r, f, m ) => r.AddForce( f, (UnityEngine.ForceMode)m ) );
		A<UnityEngine.Rigidbody, float, float, float>( R, "AddForce", Float, Float, Float, ( r, x, y, z ) => r.AddForce( new V3T( x, y, z ) ) );
		A<UnityEngine.Rigidbody, V3T>( R, "AddRelativeForce", V3, ( r, f ) => r.AddForce( r.transform.TransformDirection( f ) ) );
		A<UnityEngine.Rigidbody, V3T, int>( R, "AddRelativeForce", V3, ForceMode, ( r, f, m ) => r.AddForce( r.transform.TransformDirection( f ), (UnityEngine.ForceMode)m ) );
		A<UnityEngine.Rigidbody, V3T>( R, "AddTorque", V3, ( r, f ) => r.AddTorque( f ) );
		A<UnityEngine.Rigidbody, V3T, int>( R, "AddTorque", V3, ForceMode, ( r, f, m ) => r.AddTorque( f, (UnityEngine.ForceMode)m ) );
		A<UnityEngine.Rigidbody, V3T, V3T>( R, "AddForceAtPosition", V3, V3, ( r, f, p ) => r.AddForceAtPosition( f, p ) );
		A<UnityEngine.Rigidbody, V3T>( R, "MovePosition", V3, ( r, p ) => r.MovePosition( p ) );
		A<UnityEngine.Rigidbody, QT>( R, "MoveRotation", Quat, ( r, q ) => r.MoveRotation( q ) );
		A<UnityEngine.Rigidbody>( R, "Sleep", r => r.Sleep() );
		A<UnityEngine.Rigidbody>( R, "WakeUp", r => r.WakeUp() );
		M<UnityEngine.Rigidbody, bool>( R, "IsSleeping", Bool, r => r.IsSleeping() );

		// AudioSource / AudioClip
		const string S = AS;
		P<UnityEngine.AudioSource, UnityEngine.AudioClip>( S, "clip", Clip, s => s.clip, ( s, c ) => s.clip = c );
		A<UnityEngine.AudioSource>( S, "Play", s => s.Play() );
		A<UnityEngine.AudioSource, ulong>( S, "Play", ULong, ( s, d ) => s.Play() );
		A<UnityEngine.AudioSource, float>( S, "PlayDelayed", Float, ( s, d ) => s.PlayDelayed( d ) );
		A<UnityEngine.AudioSource>( S, "Stop", s => s.Stop() );
		A<UnityEngine.AudioSource>( S, "Pause", s => s.Pause() );
		A<UnityEngine.AudioSource>( S, "UnPause", s => s.UnPause() );
		A<UnityEngine.AudioSource, UnityEngine.AudioClip>( S, "PlayOneShot", Clip, ( s, c ) => s.PlayOneShot( c ) );
		A<UnityEngine.AudioSource, UnityEngine.AudioClip, float>( S, "PlayOneShot", Clip, Float, ( s, c, v ) => s.PlayOneShot( c, v ) );
		G<UnityEngine.AudioSource, bool>( S, "isPlaying", Bool, s => s.isPlaying );
		P<UnityEngine.AudioSource, float>( S, "volume", Float, s => s.volume, ( s, v ) => s.volume = v );
		P<UnityEngine.AudioSource, float>( S, "pitch", Float, s => s.pitch, ( s, v ) => s.pitch = v );
		P<UnityEngine.AudioSource, bool>( S, "loop", Bool, s => s.loop, ( s, v ) => s.loop = v );
		P<UnityEngine.AudioSource, float>( S, "time", Float, s => s.time, ( s, v ) => s.time = v );
		P<UnityEngine.AudioSource, bool>( S, "mute", Bool, s => s.mute, ( s, v ) => s.mute = v );
		P<UnityEngine.AudioSource, bool>( S, "playOnAwake", Bool, s => s.playOnAwake, ( s, v ) => s.playOnAwake = v );
		P<UnityEngine.AudioSource, float>( S, "spatialBlend", Float, s => s.spatialBlend, ( s, v ) => s.spatialBlend = v );
		P<UnityEngine.AudioSource, float>( S, "minDistance", Float, s => s.minDistance, ( s, v ) => s.minDistance = v );
		P<UnityEngine.AudioSource, float>( S, "maxDistance", Float, s => s.maxDistance, ( s, v ) => s.maxDistance = v );
		SA<UnityEngine.AudioClip, V3T>( S, "PlayClipAtPoint", Clip, V3, ( c, p ) => UnityEngine.AudioSource.PlayClipAtPoint( c, p ) );
		SA<UnityEngine.AudioClip, V3T, float>( S, "PlayClipAtPoint", Clip, V3, Float, ( c, p, v ) => UnityEngine.AudioSource.PlayClipAtPoint( c, p, v ) );
		G<UnityEngine.AudioClip, float>( Clip, "length", Float, c => c.length );

		// Light
		P<UnityEngine.Light, CT>( Light, "color", Col, l => l.color, ( l, c ) => l.color = c );
		P<UnityEngine.Light, float>( Light, "intensity", Float, l => l.intensity, ( l, v ) => l.intensity = v );
		P<UnityEngine.Light, float>( Light, "range", Float, l => l.range, ( l, v ) => l.range = v );
		P<UnityEngine.Light, float>( Light, "spotAngle", Float, l => l.spotAngle, ( l, v ) => l.spotAngle = v );

		// Renderer / Material / Texture
		P<UnityEngine.Renderer, bool>( Rend, "enabled", Bool, r => r.enabled, ( r, v ) => r.enabled = v );
		P<UnityEngine.Renderer, UnityEngine.Material>( Rend, "material", Mat, r => r.material, ( r, v ) => r.material = v );
		P<UnityEngine.Renderer, UnityEngine.Material>( Rend, "sharedMaterial", Mat, r => r.sharedMaterial, ( r, v ) => r.sharedMaterial = v );
		P<UnityEngine.Renderer, UnityEngine.Material[]>( Rend, "materials", Mat + "Array", r => r.materials, ( r, v ) => r.materials = v );
		P<UnityEngine.Renderer, UnityEngine.Material[]>( Rend, "sharedMaterials", Mat + "Array", r => r.sharedMaterials, ( r, v ) => r.sharedMaterials = v );
		G<UnityEngine.Renderer, UnityEngine.Bounds>( Rend, "bounds", Bounds, r => r.bounds );
		P<UnityEngine.Material, CT>( Mat, "color", Col, m => m.color, ( m, c ) => m.color = c );
		P<UnityEngine.Material, UnityEngine.Texture>( Mat, "mainTexture", Tex, m => m.mainTexture, ( m, t ) => m.mainTexture = t );
		A<UnityEngine.Material, string, CT>( Mat, "SetColor", Str, Col, ( m, n, c ) => m.SetColor( n, c ) );
		M<UnityEngine.Material, string, CT>( Mat, "GetColor", Str, Col, ( m, n ) => m.GetColor( n ) );
		A<UnityEngine.Material, string, float>( Mat, "SetFloat", Str, Float, ( m, n, v ) => m.SetFloat( n, v ) );
		M<UnityEngine.Material, string, float>( Mat, "GetFloat", Str, Float, ( m, n ) => m.GetFloat( n ) );
		A<UnityEngine.Material, string, int>( Mat, "SetInt", Str, Int, ( m, n, v ) => m.SetFloat( n, v ) );
		M<UnityEngine.Material, string, int>( Mat, "GetInt", Str, Int, ( m, n ) => (int)m.GetFloat( n ) );
		A<UnityEngine.Material, string, UnityEngine.Texture>( Mat, "SetTexture", Str, Tex, ( m, n, t ) => m.SetTexture( n, t ) );
		A<UnityEngine.Material, string, UnityEngine.Vector4>( Mat, "SetVector", Str, V4, ( m, n, v ) => m.SetColor( n, new CT( v.x, v.y, v.z, v.w ) ) );
		G<UnityEngine.Texture, int>( Tex, "width", Int, t => t.width );
		G<UnityEngine.Texture, int>( Tex, "height", Int, t => t.height );

		// Animator (stubbed in the shim: calls are logged)
		const string AN = Anim;
		A<UnityEngine.Animator, string, bool>( AN, "SetBool", Str, Bool, ( a, n, v ) => a.SetBool( n, v ) );
		A<UnityEngine.Animator, string, float>( AN, "SetFloat", Str, Float, ( a, n, v ) => a.SetFloat( n, v ) );
		A<UnityEngine.Animator, string, int>( AN, "SetInteger", Str, Int, ( a, n, v ) => a.SetInteger( n, v ) );
		A<UnityEngine.Animator, string>( AN, "SetTrigger", Str, ( a, n ) => a.SetTrigger( n ) );
		A<UnityEngine.Animator, string>( AN, "ResetTrigger", Str, ( a, n ) => { } );
		M<UnityEngine.Animator, string, bool>( AN, "GetBool", Str, Bool, ( a, n ) => a.GetBool( n ) );
		M<UnityEngine.Animator, string, float>( AN, "GetFloat", Str, Float, ( a, n ) => a.GetFloat( n ) );
		M<UnityEngine.Animator, string, int>( AN, "GetInteger", Str, Int, ( a, n ) => a.GetInteger( n ) );
		A<UnityEngine.Animator, string>( AN, "Play", Str, ( a, n ) => SboxApi.WarnOnce( "anim.play:" + n, $"Animator.Play(\"{n}\") ignored (Animator not supported)" ) );
		A<UnityEngine.Animator, string, int, float>( AN, "Play", Str, Int, Float, ( a, n, l, t ) => SboxApi.WarnOnce( "anim.play:" + n, $"Animator.Play(\"{n}\") ignored (Animator not supported)" ) );
		P<UnityEngine.Animator, float>( AN, "speed", Float, a => 1f, ( a, v ) => { } );

		// Ray / RaycastHit / Bounds / LayerMask
		F<V3T, V3T, UnityEngine.Ray>( Ray, "ctor", V3, V3, Ray, ( o, d ) => new UnityEngine.Ray( o, d ) );
		PS<UnityEngine.Ray, V3T>( Ray, "origin", V3, r => r.origin, ( r, v ) => { r.origin = v; return r; } );
		PS<UnityEngine.Ray, V3T>( Ray, "direction", V3, r => r.direction, ( r, v ) => { r.direction = v; return r; } );
		M<UnityEngine.Ray, float, V3T>( Ray, "GetPoint", Float, V3, ( r, d ) => r.GetPoint( d ) );
		G<UnityEngine.RaycastHit, V3T>( Hit, "point", V3, h => h.point );
		G<UnityEngine.RaycastHit, V3T>( Hit, "normal", V3, h => h.normal );
		G<UnityEngine.RaycastHit, float>( Hit, "distance", Float, h => h.distance );
		G<UnityEngine.RaycastHit, UnityEngine.Collider>( Hit, "collider", Coll, h => h.collider );
		G<UnityEngine.RaycastHit, TRT>( Hit, "transform", TR, h => h.transform );
		G<UnityEngine.RaycastHit, UnityEngine.Rigidbody>( Hit, "rigidbody", RB, h => h.rigidbody );
		F<V3T, V3T, UnityEngine.Bounds>( Bounds, "ctor", V3, V3, Bounds, ( c, s ) => new UnityEngine.Bounds( c, s ) );
		G<UnityEngine.Bounds, V3T>( Bounds, "center", V3, b => b.center );
		G<UnityEngine.Bounds, V3T>( Bounds, "size", V3, b => b.size );
		G<UnityEngine.Bounds, V3T>( Bounds, "extents", V3, b => b.extents );
		G<UnityEngine.Bounds, V3T>( Bounds, "min", V3, b => b.min );
		G<UnityEngine.Bounds, V3T>( Bounds, "max", V3, b => b.max );
		M<UnityEngine.Bounds, V3T, bool>( Bounds, "Contains", V3, Bool, ( b, p ) => b.Contains( p ) );
		M<UnityEngine.Bounds, V3T, V3T>( Bounds, "ClosestPoint", V3, V3, ( b, p ) => b.ClosestPoint( p ) );
		M<UnityEngine.Bounds, UnityEngine.Bounds, bool>( Bounds, "Intersects", Bounds, Bool, ( b, o ) => b.Intersects( o ) );

		F<string, int>( LM, "NameToLayer", Str, Int, UnityEngine.LayerMask.NameToLayer );
		F<int, string>( LM, "LayerToName", Int, Str, UnityEngine.LayerMask.LayerToName );
		F<string[], int>( LM, "GetMask", StrArr, Int, UnityEngine.LayerMask.GetMask );
		PS<UnityEngine.LayerMask, int>( LM, "value", Int, m => m.value, ( m, v ) => { m.value = v; return m; } );
		F<UnityEngine.LayerMask, int>( LM, "op_Implicit", LM, Int, m => m );
		F<int, UnityEngine.LayerMask>( LM, "op_Implicit", Int, LM, i => i );
	}

	// ------------------------------------------------------------------ Physics

	const float RayInf = float.PositiveInfinity;
	const int DefaultMask = -5; // Physics.DefaultRaycastLayers

	static void RegisterPhysics()
	{
		const string T = Phys;
		SP( T, "gravity", V3, () => UnityEngine.Physics.gravity, v => UnityEngine.Physics.gravity = v );

		// Raycast without hit
		F<V3T, V3T, bool>( T, "Raycast", V3, V3, Bool, ( o, d ) => Cast( o, d, out _, RayInf, DefaultMask ) );
		F<V3T, V3T, float, bool>( T, "Raycast", V3, V3, Float, Bool, ( o, d, m ) => Cast( o, d, out _, m, DefaultMask ) );
		F<V3T, V3T, float, int, bool>( T, "Raycast", V3, V3, Float, Int, Bool, ( o, d, m, l ) => Cast( o, d, out _, m, l ) );
		F<V3T, V3T, float, int, int, bool>( T, "Raycast", V3, V3, Float, Int, QTI, Bool, ( o, d, m, l, q ) => Cast( o, d, out _, m, l ) );
		F<UnityEngine.Ray, bool>( T, "Raycast", Ray, Bool, r => Cast( r.origin, r.direction, out _, RayInf, DefaultMask ) );
		F<UnityEngine.Ray, float, bool>( T, "Raycast", Ray, Float, Bool, ( r, m ) => Cast( r.origin, r.direction, out _, m, DefaultMask ) );
		F<UnityEngine.Ray, float, int, bool>( T, "Raycast", Ray, Float, Int, Bool, ( r, m, l ) => Cast( r.origin, r.direction, out _, m, l ) );

		// Raycast with "out RaycastHit" (Ref address: written back)
		RegRaycastHit( Sig( T, "Raycast", Bool, V3, V3, HitRef ), 4, 2, ( vm, a ) => (vm.Get<V3T>( a[0] ), vm.Get<V3T>( a[1] ), RayInf, DefaultMask) );
		RegRaycastHit( Sig( T, "Raycast", Bool, V3, V3, HitRef, Float ), 5, 2, ( vm, a ) => (vm.Get<V3T>( a[0] ), vm.Get<V3T>( a[1] ), vm.GetFloat( a[3] ), DefaultMask) );
		RegRaycastHit( Sig( T, "Raycast", Bool, V3, V3, HitRef, Float, Int ), 6, 2, ( vm, a ) => (vm.Get<V3T>( a[0] ), vm.Get<V3T>( a[1] ), vm.GetFloat( a[3] ), vm.GetInt( a[4] )) );
		RegRaycastHit( Sig( T, "Raycast", Bool, V3, V3, HitRef, Float, Int, QTI ), 7, 2, ( vm, a ) => (vm.Get<V3T>( a[0] ), vm.Get<V3T>( a[1] ), vm.GetFloat( a[3] ), vm.GetInt( a[4] )) );
		RegRaycastHit( Sig( T, "Raycast", Bool, Ray, HitRef ), 3, 1, ( vm, a ) => { var r = vm.Get<UnityEngine.Ray>( a[0] ); return (r.origin, r.direction, RayInf, DefaultMask); } );
		RegRaycastHit( Sig( T, "Raycast", Bool, Ray, HitRef, Float ), 4, 1, ( vm, a ) => { var r = vm.Get<UnityEngine.Ray>( a[0] ); return (r.origin, r.direction, vm.GetFloat( a[2] ), DefaultMask); } );
		RegRaycastHit( Sig( T, "Raycast", Bool, Ray, HitRef, Float, Int ), 5, 1, ( vm, a ) => { var r = vm.Get<UnityEngine.Ray>( a[0] ); return (r.origin, r.direction, vm.GetFloat( a[2] ), vm.GetInt( a[3] )); } );
		RegRaycastHit( Sig( T, "Raycast", Bool, Ray, HitRef, Float, Int, QTI ), 6, 1, ( vm, a ) => { var r = vm.Get<UnityEngine.Ray>( a[0] ); return (r.origin, r.direction, vm.GetFloat( a[2] ), vm.GetInt( a[3] )); } );

		const string HA = Hit + "Array";
		F<V3T, V3T, UnityEngine.RaycastHit[]>( T, "RaycastAll", V3, V3, HA, ( o, d ) => UnityEngine.Physics.RaycastAll( o, d, RayInf, DefaultMask ) );
		F<V3T, V3T, float, UnityEngine.RaycastHit[]>( T, "RaycastAll", V3, V3, Float, HA, ( o, d, m ) => UnityEngine.Physics.RaycastAll( o, d, m, DefaultMask ) );
		F<V3T, V3T, float, int, UnityEngine.RaycastHit[]>( T, "RaycastAll", V3, V3, Float, Int, HA, ( o, d, m, l ) => UnityEngine.Physics.RaycastAll( o, d, m, l ) );
		F<UnityEngine.Ray, UnityEngine.RaycastHit[]>( T, "RaycastAll", Ray, HA, r => UnityEngine.Physics.RaycastAll( r.origin, r.direction, RayInf, DefaultMask ) );
		F<UnityEngine.Ray, float, UnityEngine.RaycastHit[]>( T, "RaycastAll", Ray, Float, HA, ( r, m ) => UnityEngine.Physics.RaycastAll( r.origin, r.direction, m, DefaultMask ) );
		F<UnityEngine.Ray, float, int, UnityEngine.RaycastHit[]>( T, "RaycastAll", Ray, Float, Int, HA, ( r, m, l ) => UnityEngine.Physics.RaycastAll( r.origin, r.direction, m, l ) );

		// SphereCast (origin, radius, direction, out hit, maxDistance[, mask])
		Reg( Sig( T, "SphereCast", Bool, V3, Float, V3, HitRef, Float ), 6, ( vm, a ) =>
		{
			bool ok = UnityEngine.Physics.SphereCast( vm.Get<V3T>( a[0] ), vm.GetFloat( a[1] ), vm.Get<V3T>( a[2] ), out var hit, vm.GetFloat( a[4] ), DefaultMask );
			vm.Set( a[3], hit ); vm.Set( a[5], ok );
		} );
		Reg( Sig( T, "SphereCast", Bool, V3, Float, V3, HitRef, Float, Int ), 7, ( vm, a ) =>
		{
			bool ok = UnityEngine.Physics.SphereCast( vm.Get<V3T>( a[0] ), vm.GetFloat( a[1] ), vm.Get<V3T>( a[2] ), out var hit, vm.GetFloat( a[4] ), vm.GetInt( a[5] ) );
			vm.Set( a[3], hit ); vm.Set( a[6], ok );
		} );
		Reg( Sig( T, "SphereCast", Bool, V3, Float, V3, HitRef ), 5, ( vm, a ) =>
		{
			bool ok = UnityEngine.Physics.SphereCast( vm.Get<V3T>( a[0] ), vm.GetFloat( a[1] ), vm.Get<V3T>( a[2] ), out var hit, RayInf, DefaultMask );
			vm.Set( a[3], hit ); vm.Set( a[4], ok );
		} );

		const string CA = Coll + "Array";
		F<V3T, float, UnityEngine.Collider[]>( T, "OverlapSphere", V3, Float, CA, ( p, r ) => UnityEngine.Physics.OverlapSphere( p, r, DefaultMask ) );
		F<V3T, float, int, UnityEngine.Collider[]>( T, "OverlapSphere", V3, Float, Int, CA, ( p, r, l ) => UnityEngine.Physics.OverlapSphere( p, r, l ) );
		F<V3T, float, int, int, UnityEngine.Collider[]>( T, "OverlapSphere", V3, Float, Int, QTI, CA, ( p, r, l, q ) => UnityEngine.Physics.OverlapSphere( p, r, l ) );
		F<V3T, float, bool>( T, "CheckSphere", V3, Float, Bool, ( p, r ) => UnityEngine.Physics.OverlapSphere( p, r, DefaultMask ).Length > 0 );
		F<V3T, float, int, bool>( T, "CheckSphere", V3, Float, Int, Bool, ( p, r, l ) => UnityEngine.Physics.OverlapSphere( p, r, l ).Length > 0 );
		F<V3T, V3T, bool>( T, "Linecast", V3, V3, Bool, ( s, e ) => Cast( s, e - s, out _, (e - s).magnitude, DefaultMask ) );
		F<V3T, V3T, int, bool>( T, "Linecast", V3, V3, Int, Bool, ( s, e, l ) => Cast( s, e - s, out _, (e - s).magnitude, l ) );
		Reg( Sig( T, "Linecast", Bool, V3, V3, HitRef ), 4, ( vm, a ) =>
		{
			var s = vm.Get<V3T>( a[0] ); var e = vm.Get<V3T>( a[1] );
			bool ok = Cast( s, e - s, out var hit, (e - s).magnitude, DefaultMask );
			vm.Set( a[2], hit ); vm.Set( a[3], ok );
		} );
	}

	static bool Cast( V3T origin, V3T dir, out UnityEngine.RaycastHit hit, float maxDistance, int mask ) =>
		UnityEngine.Physics.Raycast( origin, dir, out hit, maxDistance, mask );

	/// <summary>Raycast with out RaycastHit: <paramref name="hitIndex"/> = position of the Ref address, the return value is the last argument.</summary>
	static void RegRaycastHit( string sig, int arity, int hitIndex, Func<UdonVm, uint[], (V3T o, V3T d, float max, int mask)> args )
	{
		Reg( sig, arity, ( vm, a ) =>
		{
			var p = args( vm, a );
			bool ok = Cast( p.o, p.d, out var hit, p.max, p.mask );
			vm.Set( a[hitIndex], hit );
			vm.Set( a[arity - 1], ok );
		} );
	}

	static void RegisterInput()
	{
		const string T = "UnityEngineInput";
		F<int, bool>( T, "GetKey", KeyCode, Bool, k => UnityEngine.Input.GetKey( (UnityEngine.KeyCode)k ) );
		F<int, bool>( T, "GetKeyDown", KeyCode, Bool, k => UnityEngine.Input.GetKeyDown( (UnityEngine.KeyCode)k ) );
		F<int, bool>( T, "GetKeyUp", KeyCode, Bool, k => UnityEngine.Input.GetKeyUp( (UnityEngine.KeyCode)k ) );
		F<string, float>( T, "GetAxis", Str, Float, UnityEngine.Input.GetAxis );
		F<string, float>( T, "GetAxisRaw", Str, Float, UnityEngine.Input.GetAxis );
		F<int, bool>( T, "GetMouseButton", Int, Bool, b => UnityEngine.Input.GetKey( (UnityEngine.KeyCode)(323 + b) ) );
		F<int, bool>( T, "GetMouseButtonDown", Int, Bool, b => UnityEngine.Input.GetKeyDown( (UnityEngine.KeyCode)(323 + b) ) );
		F<int, bool>( T, "GetMouseButtonUp", Int, Bool, b => UnityEngine.Input.GetKeyUp( (UnityEngine.KeyCode)(323 + b) ) );
		F<string, bool>( T, "GetButton", Str, Bool, n => UnityEngine.Input.GetAxis( n ) != 0f );
	}
}
