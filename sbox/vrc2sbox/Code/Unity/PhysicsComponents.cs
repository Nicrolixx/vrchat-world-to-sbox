using VRC2Sbox;

namespace UnityEngine
{
	public class Collider : Component
	{
		protected readonly Sandbox.Collider m_Native;
		internal Collider( Sandbox.Collider native ) { m_Native = native; }
		public override Sandbox.Component NativeComponent => m_Native;
		public Sandbox.Collider Native => m_Native;

		static readonly string[] s_names = { "UnityEngine.Collider", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		/// <summary>Wrapper of the native collider, or of the object's first collider if the native one is unknown.</summary>
		public static Collider __Wrap( Sandbox.Collider native, Sandbox.GameObject fallback )
		{
			if ( SboxApi.Alive( native ) ) return WrapNative( native ) as Collider;
			if ( SboxApi.Alive( fallback ) ) return GameObject.Wrap( fallback ).GetComponent<Collider>();
			return null;
		}

		public bool enabled
		{
			get => SboxApi.Alive( m_Native ) && m_Native.Enabled;
			set { if ( SboxApi.Alive( m_Native ) ) m_Native.Enabled = value; }
		}
		public bool isTrigger
		{
			get => SboxApi.Alive( m_Native ) && m_Native.IsTrigger;
			set { if ( SboxApi.Alive( m_Native ) ) m_Native.IsTrigger = value; }
		}
		public Rigidbody attachedRigidbody => gameObject?.GetComponentInParent<Rigidbody>( true );
		public float contactOffset { get; set; } = 0.01f;
		public bool hasModifiableContacts { get; set; }
		public PhysicMaterial material { get; set; }
		public PhysicMaterial sharedMaterial { get; set; }

		/// <summary>Local corners (local Unity space) of the shape, for bounds computation.</summary>
		protected virtual bool LocalBox( out Vector3 center, out Vector3 extents )
		{
			center = Vector3.zero; extents = Vector3.zero; return false;
		}

		public Bounds bounds
		{
			get
			{
				var t = transform;
				if ( t is null ) return default;
				if ( LocalBox( out var c, out var e ) )
				{
					Bounds b = new Bounds( t.TransformPoint( c ), Vector3.zero );
					for ( int i = 0; i < 8; i++ )
					{
						var corner = new Vector3( (i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z );
						b.Encapsulate( t.TransformPoint( c + corner ) );
					}
					return b;
				}
				try
				{
					var bb = SboxApi.Bounds( m_Native.GameObject );
					var a = VrcSpace.ToUnityPos( bb.Mins );
					var z = VrcSpace.ToUnityPos( bb.Maxs );
					var r = new Bounds( a, Vector3.zero );
					r.Encapsulate( z );
					return r;
				}
				catch ( System.Exception ) { return new Bounds( t.position, Vector3.zero ); }
			}
		}

		public Vector3 ClosestPoint( Vector3 position ) => bounds.ClosestPoint( position );
		public Vector3 ClosestPointOnBounds( Vector3 position ) => bounds.ClosestPoint( position );

		public bool Raycast( Ray ray, out RaycastHit hitInfo, float maxDistance )
		{
			foreach ( var h in Physics.CastCore( ray.origin, ray.direction, maxDistance, 0f, Physics.AllLayers, QueryTriggerInteraction.Collide, true ) )
			{
				if ( ReferenceEquals( h.collider, this ) ) { hitInfo = h; return true; }
			}
			hitInfo = default;
			return false;
		}
	}

	public class BoxCollider : Collider
	{
		readonly Sandbox.BoxCollider m_Box;
		internal BoxCollider( Sandbox.BoxCollider native ) : base( native ) { m_Box = native; }
		static readonly string[] s_names = { "UnityEngine.BoxCollider", "UnityEngine.Collider", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public Vector3 center
		{
			get => VrcSpace.ToUnityPos( m_Box.Center );
			set => m_Box.Center = VrcSpace.ToSboxPos( value );
		}
		public Vector3 size
		{
			get => VrcSpace.ToUnityScale( m_Box.Scale ) * VrcSpace.InvMeter;
			set => m_Box.Scale = VrcSpace.ToSboxScale( value ) * VrcSpace.Meter;
		}
		protected override bool LocalBox( out Vector3 c, out Vector3 e ) { c = center; e = size * 0.5f; return true; }
	}

	public class SphereCollider : Collider
	{
		readonly Sandbox.SphereCollider m_Sphere;
		internal SphereCollider( Sandbox.SphereCollider native ) : base( native ) { m_Sphere = native; }
		static readonly string[] s_names = { "UnityEngine.SphereCollider", "UnityEngine.Collider", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public Vector3 center
		{
			get => VrcSpace.ToUnityPos( m_Sphere.Center );
			set => m_Sphere.Center = VrcSpace.ToSboxPos( value );
		}
		public float radius
		{
			get => m_Sphere.Radius * VrcSpace.InvMeter;
			set => m_Sphere.Radius = value * VrcSpace.Meter;
		}
		protected override bool LocalBox( out Vector3 c, out Vector3 e ) { c = center; float r = radius; e = new Vector3( r, r, r ); return true; }
	}

	public class CapsuleCollider : Collider
	{
		readonly Sandbox.CapsuleCollider m_Capsule;
		internal CapsuleCollider( Sandbox.CapsuleCollider native ) : base( native ) { m_Capsule = native; }
		static readonly string[] s_names = { "UnityEngine.CapsuleCollider", "UnityEngine.Collider", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		Vector3 UStart => VrcSpace.ToUnityPos( m_Capsule.Start );
		Vector3 UEnd => VrcSpace.ToUnityPos( m_Capsule.End );

		public Vector3 center
		{
			get => (UStart + UEnd) * 0.5f;
			set => Rebuild( value, radius, height, direction );
		}
		public float radius
		{
			get => m_Capsule.Radius * VrcSpace.InvMeter;
			set => Rebuild( center, value, height, direction );
		}
		public float height
		{
			get => (UEnd - UStart).magnitude + 2f * radius;
			set => Rebuild( center, radius, value, direction );
		}
		/// <summary>0 = X, 1 = Y, 2 = Z (local Unity axes).</summary>
		public int direction
		{
			get
			{
				Vector3 d = UEnd - UStart;
				if ( d.sqrMagnitude < 1e-10f ) return 1;
				float ax = Mathf.Abs( d.x ), ay = Mathf.Abs( d.y ), az = Mathf.Abs( d.z );
				if ( ax >= ay && ax >= az ) return 0;
				return ay >= az ? 1 : 2;
			}
			set => Rebuild( center, radius, height, value );
		}

		void Rebuild( Vector3 c, float r, float h, int dir )
		{
			Vector3 axis = dir == 0 ? Vector3.right : dir == 2 ? Vector3.forward : Vector3.up;
			float half = Mathf.Max( 0f, h * 0.5f - r );
			m_Capsule.Radius = r * VrcSpace.Meter;
			m_Capsule.Start = VrcSpace.ToSboxPos( c - axis * half );
			m_Capsule.End = VrcSpace.ToSboxPos( c + axis * half );
		}
		protected override bool LocalBox( out Vector3 c, out Vector3 e )
		{
			c = center;
			float r = radius;
			Vector3 d = (UEnd - UStart) * 0.5f;
			e = new Vector3( Mathf.Abs( d.x ) + r, Mathf.Abs( d.y ) + r, Mathf.Abs( d.z ) + r );
			return true;
		}
	}

	public class MeshCollider : Collider
	{
		readonly Sandbox.ModelCollider m_Model;
		internal MeshCollider( Sandbox.ModelCollider native ) : base( native ) { m_Model = native; }
		static readonly string[] s_names = { "UnityEngine.MeshCollider", "UnityEngine.Collider", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public bool convex { get; set; }
		public Mesh sharedMesh
		{
			get => m_Model.Model != null ? new Mesh( m_Model.Model ) : null;
			set { if ( value is not null ) m_Model.Model = value.Native; }
		}
	}

	/// <summary>Unity Rigidbody on top of Sandbox.Rigidbody (values in Unity space).</summary>
	public class Rigidbody : Component
	{
		readonly Sandbox.Rigidbody m_Rb;
		internal Rigidbody( Sandbox.Rigidbody native ) { m_Rb = native; }
		public override Sandbox.Component NativeComponent => m_Rb;
		public Sandbox.Rigidbody Native => m_Rb;
		static readonly string[] s_names = { "UnityEngine.Rigidbody", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		bool Ok => SboxApi.Alive( m_Rb );

		public Vector3 velocity
		{
			get => Ok ? VrcSpace.ToUnityVel( m_Rb.Velocity ) : Vector3.zero;
			set { if ( Ok ) m_Rb.Velocity = VrcSpace.ToSboxVel( value ); }
		}
		/// <summary>rad/s (assumes Sandbox.Rigidbody.AngularVelocity is also in rad/s — to be verified).</summary>
		public Vector3 angularVelocity
		{
			get => Ok ? VrcSpace.ToUnityAngular( m_Rb.AngularVelocity ) : Vector3.zero;
			set { if ( Ok ) m_Rb.AngularVelocity = VrcSpace.ToSboxAngular( value ); }
		}
		public bool isKinematic
		{
			get => Ok && !m_Rb.MotionEnabled;
			set { if ( Ok ) m_Rb.MotionEnabled = !value; }
		}
		public bool useGravity
		{
			get => Ok && m_Rb.Gravity;
			set { if ( Ok ) m_Rb.Gravity = value; }
		}
		public float mass
		{
			get => Ok ? SboxApi.GetMass( m_Rb ) : 1f;
			set { if ( Ok ) SboxApi.SetMass( m_Rb, value ); }
		}
		public float drag
		{
			get => Ok ? SboxApi.GetLinearDamping( m_Rb ) : 0f;
			set { if ( Ok ) SboxApi.SetLinearDamping( m_Rb, value ); }
		}
		public float angularDrag
		{
			get => Ok ? SboxApi.GetAngularDamping( m_Rb ) : 0.05f;
			set { if ( Ok ) SboxApi.SetAngularDamping( m_Rb, value ); }
		}
		public float linearDamping { get => drag; set => drag = value; }
		public float angularDamping { get => angularDrag; set => angularDrag = value; }
		public Vector3 linearVelocity { get => velocity; set => velocity = value; }

		public Vector3 position
		{
			get => transform?.position ?? Vector3.zero;
			set { var t = transform; if ( t is not null ) t.position = value; }
		}
		public Quaternion rotation
		{
			get => transform?.rotation ?? Quaternion.identity;
			set { var t = transform; if ( t is not null ) t.rotation = value; }
		}
		public void MovePosition( Vector3 position ) => this.position = position;
		public void MoveRotation( Quaternion rot ) => rotation = rot;

		public RigidbodyConstraints constraints { get; set; }
		public bool freezeRotation
		{
			get => (constraints & RigidbodyConstraints.FreezeRotation) == RigidbodyConstraints.FreezeRotation;
			set => constraints = value ? constraints | RigidbodyConstraints.FreezeRotation : constraints & ~RigidbodyConstraints.FreezeRotation;
		}
		public RigidbodyInterpolation interpolation { get; set; }
		public CollisionDetectionMode collisionDetectionMode { get; set; }
		public bool detectCollisions { get; set; } = true;
		public float maxAngularVelocity { get; set; } = 7f;
		public float maxDepenetrationVelocity { get; set; } = 1e32f;
		public float sleepThreshold { get; set; } = 0.005f;
		public int solverIterations { get; set; } = 6;
		public Vector3 centerOfMass { get; set; }
		public Vector3 worldCenterOfMass => transform is null ? Vector3.zero : transform.TransformPoint( centerOfMass );
		public Vector3 inertiaTensor { get; set; } = Vector3.one;

		public void Sleep() { if ( Ok ) SboxApi.SetSleeping( m_Rb, true ); }
		public void WakeUp() { if ( Ok ) SboxApi.SetSleeping( m_Rb, false ); }
		public bool IsSleeping() => Ok && SboxApi.IsSleeping( m_Rb );

		float Dt => Time.fixedDeltaTime > 0f ? (VrcFrameSystem.InFixedUpdate ? Time.fixedDeltaTime : Mathf.Max( Time.deltaTime, 1e-4f )) : 0.02f;

		// Forces applied as velocity changes (deterministic, independent of the s&box force API).
		public void AddForce( Vector3 force ) => AddForce( force, ForceMode.Force );
		public void AddForce( float x, float y, float z ) => AddForce( new Vector3( x, y, z ), ForceMode.Force );
		public void AddForce( float x, float y, float z, ForceMode mode ) => AddForce( new Vector3( x, y, z ), mode );
		public void AddForce( Vector3 force, ForceMode mode )
		{
			if ( !Ok || isKinematic ) return;
			Vector3 dv;
			float m = Mathf.Max( mass, 1e-4f );
			switch ( mode )
			{
				case ForceMode.Force: dv = force / m * Dt; break;
				case ForceMode.Acceleration: dv = force * Dt; break;
				case ForceMode.Impulse: dv = force / m; break;
				default: dv = force; break;
			}
			velocity += dv;
		}
		public void AddRelativeForce( Vector3 force ) => AddRelativeForce( force, ForceMode.Force );
		public void AddRelativeForce( Vector3 force, ForceMode mode ) => AddForce( transform is null ? force : transform.TransformDirection( force ), mode );
		public void AddRelativeForce( float x, float y, float z ) => AddRelativeForce( new Vector3( x, y, z ), ForceMode.Force );
		public void AddRelativeForce( float x, float y, float z, ForceMode mode ) => AddRelativeForce( new Vector3( x, y, z ), mode );

		public void AddTorque( Vector3 torque ) => AddTorque( torque, ForceMode.Force );
		public void AddTorque( float x, float y, float z ) => AddTorque( new Vector3( x, y, z ), ForceMode.Force );
		public void AddTorque( float x, float y, float z, ForceMode mode ) => AddTorque( new Vector3( x, y, z ), mode );
		public void AddTorque( Vector3 torque, ForceMode mode )
		{
			if ( !Ok || isKinematic ) return;
			// Approximation: isotropic inertia tensor (= mass).
			float m = Mathf.Max( mass, 1e-4f );
			Vector3 dw;
			switch ( mode )
			{
				case ForceMode.Force: dw = torque / m * Dt; break;
				case ForceMode.Acceleration: dw = torque * Dt; break;
				case ForceMode.Impulse: dw = torque / m; break;
				default: dw = torque; break;
			}
			angularVelocity += dw;
		}
		public void AddRelativeTorque( Vector3 torque ) => AddRelativeTorque( torque, ForceMode.Force );
		public void AddRelativeTorque( Vector3 torque, ForceMode mode ) => AddTorque( transform is null ? torque : transform.TransformDirection( torque ), mode );
		public void AddRelativeTorque( float x, float y, float z ) => AddRelativeTorque( new Vector3( x, y, z ), ForceMode.Force );

		public void AddForceAtPosition( Vector3 force, Vector3 position ) => AddForceAtPosition( force, position, ForceMode.Force );
		public void AddForceAtPosition( Vector3 force, Vector3 position, ForceMode mode )
		{
			AddForce( force, mode );
			AddTorque( Vector3.Cross( position - worldCenterOfMass, force ), mode );
		}
		public void AddExplosionForce( float explosionForce, Vector3 explosionPosition, float explosionRadius ) => AddExplosionForce( explosionForce, explosionPosition, explosionRadius, 0f, ForceMode.Force );
		public void AddExplosionForce( float explosionForce, Vector3 explosionPosition, float explosionRadius, float upwardsModifier ) => AddExplosionForce( explosionForce, explosionPosition, explosionRadius, upwardsModifier, ForceMode.Force );
		public void AddExplosionForce( float explosionForce, Vector3 explosionPosition, float explosionRadius, float upwardsModifier, ForceMode mode )
		{
			Vector3 pos = worldCenterOfMass;
			Vector3 origin = explosionPosition - Vector3.up * upwardsModifier;
			Vector3 dir = pos - origin;
			float dist = dir.magnitude;
			if ( explosionRadius > 0f && dist > explosionRadius ) return;
			float falloff = explosionRadius > 0f ? 1f - dist / explosionRadius : 1f;
			if ( dist < 1e-4f ) dir = Vector3.up; else dir /= dist;
			AddForce( dir * explosionForce * falloff, mode );
		}

		public Vector3 GetPointVelocity( Vector3 worldPoint ) => velocity + Vector3.Cross( angularVelocity, worldPoint - worldCenterOfMass );
		public Vector3 GetRelativePointVelocity( Vector3 relativePoint ) => GetPointVelocity( transform is null ? relativePoint : transform.TransformPoint( relativePoint ) );
		public void ResetCenterOfMass() => centerOfMass = Vector3.zero;
		public void ResetInertiaTensor() => inertiaTensor = Vector3.one;
		public Vector3 ClosestPointOnBounds( Vector3 position )
		{
			var c = GetComponent<Collider>();
			return c is null ? this.position : c.ClosestPointOnBounds( position );
		}
		public bool SweepTest( Vector3 direction, out RaycastHit hitInfo, float maxDistance = Mathf.Infinity )
		{
			var c = GetComponent<Collider>();
			float r = c is null ? 0.1f : Mathf.Max( 0.01f, c.bounds.extents.magnitude * 0.5f );
			return Physics.SphereCast( position, r, direction, out hitInfo, maxDistance );
		}
	}
}
