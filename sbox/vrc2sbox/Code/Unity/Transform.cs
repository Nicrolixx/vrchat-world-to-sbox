using System.Collections;
using System.Collections.Generic;
using VRC2Sbox;

namespace UnityEngine
{
	/// <summary>
	/// Unity Transform on top of a <see cref="Sandbox.GameObject"/>. All exposed values are in Unity space
	/// (meters, Y up); conversion goes through <see cref="VrcSpace"/>.
	/// </summary>
	public class Transform : Component, IEnumerable
	{
		readonly GameObject m_Owner;
		internal Transform( GameObject owner ) { m_Owner = owner; }

		Sandbox.GameObject N => m_Owner.Native;
		public override Sandbox.GameObject __NativeGameObject => m_Owner.Native;
		public override bool __IsAlive => m_Owner.__IsAlive;

		static readonly string[] s_names = { "UnityEngine.Transform", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public bool hasChanged { get; set; } = true;

		// ---------------- Position / rotation / scale ----------------
		public Vector3 position
		{
			get => __IsAlive ? VrcSpace.ToUnityPos( N.WorldPosition ) : Vector3.zero;
			set { if ( __IsAlive ) { N.WorldPosition = VrcSpace.ToSboxPos( value ); hasChanged = true; } }
		}
		public Vector3 localPosition
		{
			get => __IsAlive ? VrcSpace.ToUnityPos( N.LocalPosition ) : Vector3.zero;
			set { if ( __IsAlive ) { N.LocalPosition = VrcSpace.ToSboxPos( value ); hasChanged = true; } }
		}
		public Quaternion rotation
		{
			get => __IsAlive ? VrcSpace.ToUnityRot( N.WorldRotation ) : Quaternion.identity;
			set { if ( __IsAlive ) { N.WorldRotation = VrcSpace.ToSboxRot( Quaternion.Normalize( value ) ); hasChanged = true; } }
		}
		public Quaternion localRotation
		{
			get => __IsAlive ? VrcSpace.ToUnityRot( N.LocalRotation ) : Quaternion.identity;
			set { if ( __IsAlive ) { N.LocalRotation = VrcSpace.ToSboxRot( Quaternion.Normalize( value ) ); hasChanged = true; } }
		}
		public Vector3 eulerAngles
		{
			get => rotation.eulerAngles;
			set => rotation = Quaternion.Euler( value );
		}
		public Vector3 localEulerAngles
		{
			get => localRotation.eulerAngles;
			set => localRotation = Quaternion.Euler( value );
		}
		public Vector3 localScale
		{
			get => __IsAlive ? VrcSpace.ToUnityScale( N.LocalScale ) : Vector3.one;
			set { if ( __IsAlive ) { N.LocalScale = VrcSpace.ToSboxScale( value ); hasChanged = true; } }
		}
		public Vector3 lossyScale => __IsAlive ? VrcSpace.ToUnityScale( N.WorldScale ) : Vector3.one;

		public Vector3 forward
		{
			get => rotation * Vector3.forward;
			set => rotation = Quaternion.LookRotation( value );
		}
		public Vector3 right
		{
			get => rotation * Vector3.right;
			set => rotation = Quaternion.FromToRotation( Vector3.right, value );
		}
		public Vector3 up
		{
			get => rotation * Vector3.up;
			set => rotation = Quaternion.FromToRotation( Vector3.up, value );
		}

		public void SetPositionAndRotation( Vector3 position, Quaternion rotation ) { this.position = position; this.rotation = rotation; }
		public void SetLocalPositionAndRotation( Vector3 localPosition, Quaternion localRotation ) { this.localPosition = localPosition; this.localRotation = localRotation; }
		public void GetPositionAndRotation( out Vector3 position, out Quaternion rotation ) { position = this.position; rotation = this.rotation; }
		public void GetLocalPositionAndRotation( out Vector3 localPosition, out Quaternion localRotation ) { localPosition = this.localPosition; localRotation = this.localRotation; }

		// ---------------- Hierarchy ----------------
		public Transform parent
		{
			get
			{
				if ( !__IsAlive ) return null;
				var p = N.Parent;
				if ( VrcWorldRuntime.IsWorldRootParent( p ) ) return null;
				return GameObject.Wrap( p ).transform;
			}
			set => SetParent( value, true );
		}
		public Transform parentInternal { get => parent; set => parent = value; }

		public void SetParent( Transform p ) => SetParent( p, true );
		public void SetParent( Transform p, bool worldPositionStays )
		{
			if ( !__IsAlive ) return;
			if ( p is not null && p.IsChildOf( this ) )
			{
				Debug.LogError( "SetParent: cannot parent an object to one of its descendants." );
				return;
			}
			SboxApi.SetParent( N, p is null ? null : p.N, worldPositionStays );
			hasChanged = true;
		}

		public Transform root
		{
			get
			{
				Transform cur = this;
				while ( true )
				{
					var p = cur.parent;
					if ( p is null ) return cur;
					cur = p;
				}
			}
		}

		public int childCount => __IsAlive ? N.Children.Count : 0;
		public Transform GetChild( int index )
		{
			if ( !__IsAlive || index < 0 || index >= N.Children.Count )
				throw new UnityException( "Transform child out of bounds" );
			return GameObject.Wrap( N.Children[index] ).transform;
		}

		public Transform Find( string n )
		{
			if ( !__IsAlive || n == null ) return null;
			Transform cur = this;
			foreach ( var part in n.Split( '/' ) )
			{
				if ( part.Length == 0 ) continue;
				if ( part == ".." ) { cur = cur.parent; if ( cur is null ) return null; continue; }
				Transform found = null;
				foreach ( var c in cur.N.Children )
				{
					if ( SboxApi.Alive( c ) && c.Name == part ) { found = GameObject.Wrap( c ).transform; break; }
				}
				if ( found is null ) return null;
				cur = found;
			}
			return cur;
		}
		public Transform FindChild( string n ) => Find( n );

		public int GetSiblingIndex()
		{
			if ( !__IsAlive ) return 0;
			return SboxApi.ChildIndex( N );
		}
		public void SetSiblingIndex( int index ) => SboxApi.WarnOnce( "sibling", "Transform.SetSiblingIndex is not supported (child order unchanged)." );
		public void SetAsFirstSibling() => SetSiblingIndex( 0 );
		public void SetAsLastSibling() => SetSiblingIndex( -1 );

		public bool IsChildOf( Transform p )
		{
			if ( p is null ) return false;
			Transform cur = this;
			while ( cur is not null )
			{
				if ( ReferenceEquals( cur, p ) || (cur.__IsAlive && p.__IsAlive && cur.N == p.N) ) return true;
				cur = cur.parent;
			}
			return false;
		}

		public void DetachChildren()
		{
			if ( !__IsAlive ) return;
			foreach ( var c in new List<Sandbox.GameObject>( N.Children ) ) SboxApi.SetParent( c, null, true );
		}

		public IEnumerator GetEnumerator()
		{
			if ( !__IsAlive ) yield break;
			foreach ( var c in new List<Sandbox.GameObject>( N.Children ) )
				yield return GameObject.Wrap( c ).transform;
		}

		// ---------------- Spaces ----------------
		static Vector3 SafeInvScale( Vector3 v, Vector3 s ) => new Vector3(
			s.x != 0f ? v.x / s.x : 0f, s.y != 0f ? v.y / s.y : 0f, s.z != 0f ? v.z / s.z : 0f );

		List<Transform> ChainRootToSelf()
		{
			var chain = new List<Transform>();
			Transform cur = this;
			while ( cur is not null ) { chain.Add( cur ); cur = cur.parent; }
			chain.Reverse();
			return chain;
		}

		public Vector3 TransformPoint( Vector3 p )
		{
			Transform cur = this;
			while ( cur is not null )
			{
				p = cur.localPosition + cur.localRotation * Vector3.Scale( cur.localScale, p );
				cur = cur.parent;
			}
			return p;
		}
		public Vector3 TransformPoint( float x, float y, float z ) => TransformPoint( new Vector3( x, y, z ) );

		public Vector3 InverseTransformPoint( Vector3 p )
		{
			foreach ( var t in ChainRootToSelf() )
				p = SafeInvScale( Quaternion.Inverse( t.localRotation ) * (p - t.localPosition), t.localScale );
			return p;
		}
		public Vector3 InverseTransformPoint( float x, float y, float z ) => InverseTransformPoint( new Vector3( x, y, z ) );

		public Vector3 TransformDirection( Vector3 d ) => rotation * d;
		public Vector3 TransformDirection( float x, float y, float z ) => TransformDirection( new Vector3( x, y, z ) );
		public Vector3 InverseTransformDirection( Vector3 d ) => Quaternion.Inverse( rotation ) * d;
		public Vector3 InverseTransformDirection( float x, float y, float z ) => InverseTransformDirection( new Vector3( x, y, z ) );

		public Vector3 TransformVector( Vector3 v )
		{
			Transform cur = this;
			while ( cur is not null )
			{
				v = cur.localRotation * Vector3.Scale( cur.localScale, v );
				cur = cur.parent;
			}
			return v;
		}
		public Vector3 TransformVector( float x, float y, float z ) => TransformVector( new Vector3( x, y, z ) );
		public Vector3 InverseTransformVector( Vector3 v )
		{
			foreach ( var t in ChainRootToSelf() )
				v = SafeInvScale( Quaternion.Inverse( t.localRotation ) * v, t.localScale );
			return v;
		}
		public Vector3 InverseTransformVector( float x, float y, float z ) => InverseTransformVector( new Vector3( x, y, z ) );

		public Matrix4x4 localToWorldMatrix
		{
			get
			{
				Matrix4x4 m = Matrix4x4.identity;
				foreach ( var t in ChainRootToSelf() )
					m = m * Matrix4x4.TRS( t.localPosition, t.localRotation, t.localScale );
				return m;
			}
		}
		public Matrix4x4 worldToLocalMatrix => localToWorldMatrix.inverse;

		// ---------------- Movement ----------------
		public void Translate( Vector3 translation ) => Translate( translation, Space.Self );
		public void Translate( Vector3 translation, Space relativeTo )
		{
			if ( relativeTo == Space.World ) position += translation;
			else position += TransformDirection( translation );
		}
		public void Translate( float x, float y, float z ) => Translate( new Vector3( x, y, z ), Space.Self );
		public void Translate( float x, float y, float z, Space relativeTo ) => Translate( new Vector3( x, y, z ), relativeTo );
		public void Translate( Vector3 translation, Transform relativeTo )
		{
			if ( relativeTo is not null ) position += relativeTo.TransformDirection( translation );
			else position += translation;
		}
		public void Translate( float x, float y, float z, Transform relativeTo ) => Translate( new Vector3( x, y, z ), relativeTo );

		public void Rotate( Vector3 eulers ) => Rotate( eulers, Space.Self );
		public void Rotate( Vector3 eulers, Space relativeTo )
		{
			Quaternion eulerRot = Quaternion.Euler( eulers.x, eulers.y, eulers.z );
			if ( relativeTo == Space.Self ) localRotation = localRotation * eulerRot;
			else rotation = rotation * (Quaternion.Inverse( rotation ) * eulerRot * rotation);
		}
		public void Rotate( float xAngle, float yAngle, float zAngle ) => Rotate( new Vector3( xAngle, yAngle, zAngle ), Space.Self );
		public void Rotate( float xAngle, float yAngle, float zAngle, Space relativeTo ) => Rotate( new Vector3( xAngle, yAngle, zAngle ), relativeTo );
		public void Rotate( Vector3 axis, float angle ) => Rotate( axis, angle, Space.Self );
		public void Rotate( Vector3 axis, float angle, Space relativeTo )
		{
			if ( relativeTo == Space.Self ) RotateAroundInternal( TransformDirection( axis ), angle );
			else RotateAroundInternal( axis, angle );
		}
		void RotateAroundInternal( Vector3 worldAxis, float angleDeg )
		{
			rotation = Quaternion.AngleAxis( angleDeg, worldAxis ) * rotation;
		}
		public void RotateAround( Vector3 point, Vector3 axis, float angle )
		{
			Vector3 worldPos = position;
			Quaternion q = Quaternion.AngleAxis( angle, axis );
			Vector3 dif = worldPos - point;
			dif = q * dif;
			worldPos = point + dif;
			position = worldPos;
			RotateAroundInternal( axis, angle );
		}

		public void LookAt( Transform target ) { if ( target is not null ) LookAt( target.position, Vector3.up ); }
		public void LookAt( Transform target, Vector3 worldUp ) { if ( target is not null ) LookAt( target.position, worldUp ); }
		public void LookAt( Vector3 worldPosition ) => LookAt( worldPosition, Vector3.up );
		public void LookAt( Vector3 worldPosition, Vector3 worldUp )
		{
			Vector3 dir = worldPosition - position;
			if ( dir.sqrMagnitude < 1e-12f ) return;
			rotation = Quaternion.LookRotation( dir, worldUp );
		}

		public override string ToString() => name + " (UnityEngine.Transform)";
	}

	public class UnityException : System.Exception
	{
		public UnityException() { }
		public UnityException( string message ) : base( message ) { }
	}
}
