using System.Collections.Generic;
using VRC2Sbox;

namespace UnityEngine
{
	public struct RaycastHit
	{
		internal Vector3 m_Point;
		internal Vector3 m_Normal;
		internal float m_Distance;
		internal Collider m_Collider;

		public Vector3 point { get => m_Point; set => m_Point = value; }
		public Vector3 normal { get => m_Normal; set => m_Normal = value; }
		public float distance { get => m_Distance; set => m_Distance = value; }
		public Collider collider => m_Collider;
		public Transform transform => m_Collider is null ? null : m_Collider.transform;
		public Rigidbody rigidbody => m_Collider is null ? null : m_Collider.attachedRigidbody;
		public Vector3 barycentricCoordinate { get; set; }
		public int triangleIndex => -1;
		public Vector2 textureCoord => Vector2.zero;
		public Vector2 textureCoord2 => Vector2.zero;
		public Vector2 lightmapCoord => Vector2.zero;
	}

	public struct ContactPoint
	{
		internal Vector3 m_Point, m_Normal, m_Impulse;
		internal Collider m_This, m_Other;
		internal float m_Separation;
		public Vector3 point => m_Point;
		public Vector3 normal => m_Normal;
		public Vector3 impulse => m_Impulse;
		public Collider thisCollider => m_This;
		public Collider otherCollider => m_Other;
		public float separation => m_Separation;
	}

	public class Collision
	{
		internal Collider m_Collider;
		internal Vector3 m_RelativeVelocity;
		internal Vector3 m_Impulse;
		internal ContactPoint[] m_Contacts = System.Array.Empty<ContactPoint>();
		internal GameObject m_GameObject;

		public Collider collider => m_Collider;
		public GameObject gameObject => m_GameObject ?? m_Collider?.gameObject;
		public Transform transform => gameObject?.transform;
		public Rigidbody rigidbody => m_Collider?.attachedRigidbody ?? gameObject?.GetComponentInParent<Rigidbody>();
		public Component body => rigidbody;
		public Vector3 relativeVelocity => m_RelativeVelocity;
		public Vector3 impulse => m_Impulse;
		public int contactCount => m_Contacts.Length;
		public ContactPoint[] contacts => (ContactPoint[])m_Contacts.Clone();
		public ContactPoint GetContact( int index ) => m_Contacts[index];
		public int GetContacts( ContactPoint[] contacts )
		{
			int n = System.Math.Min( contacts.Length, m_Contacts.Length );
			for ( int i = 0; i < n; i++ ) contacts[i] = m_Contacts[i];
			return n;
		}

		/// <summary>Builds a Unity Collision from the s&box event (from the point of view of <paramref name="self"/>).</summary>
		public static Collision __FromSbox( Sandbox.Collision c )
		{
			var col = new Collision();
			try
			{
				var otherGo = SboxApi.OtherGameObject( c );
				col.m_GameObject = GameObject.Wrap( otherGo );
				col.m_Collider = Collider.__Wrap( SboxApi.OtherCollider( c ), otherGo );
				var selfCol = Collider.__Wrap( SboxApi.SelfCollider( c ), null );
				col.m_RelativeVelocity = VrcSpace.ToUnityVel( SboxApi.ContactSpeed( c ) );
				var cp = new ContactPoint
				{
					m_Point = VrcSpace.ToUnityPos( SboxApi.ContactPoint( c ) ),
					m_Normal = VrcSpace.ToUnityDir( SboxApi.ContactNormal( c ) ),
					m_This = selfCol,
					m_Other = col.m_Collider,
				};
				col.m_Contacts = new[] { cp };
			}
			catch ( System.Exception e )
			{
				SboxApi.WarnOnce( "collision-conv", "Incomplete Collision conversion: " + e.Message );
			}
			return col;
		}

		public static Collision __FromStop( Sandbox.CollisionStop c )
		{
			var col = new Collision();
			try
			{
				var otherGo = SboxApi.OtherGameObject( c );
				col.m_GameObject = GameObject.Wrap( otherGo );
				col.m_Collider = Collider.__Wrap( SboxApi.OtherCollider( c ), otherGo );
			}
			catch ( System.Exception ) { }
			return col;
		}
	}

	public class PhysicMaterial : Object
	{
		public float dynamicFriction { get; set; } = 0.6f;
		public float staticFriction { get; set; } = 0.6f;
		public float bounciness { get; set; }
		public PhysicMaterial() { }
		public PhysicMaterial( string name ) { this.name = name; }
	}

	public static class Physics
	{
		public const int IgnoreRaycastLayer = 1 << 2;
		public const int DefaultRaycastLayers = ~IgnoreRaycastLayer;
		public const int AllLayers = -1;
		const float MaxDistance = 10000f; // meters, cap for Mathf.Infinity

		public static bool queriesHitTriggers { get; set; } = true;
		public static bool queriesHitBackfaces { get; set; }
		public static bool autoSyncTransforms { get; set; }
		public static float bounceThreshold { get; set; } = 2f;
		public static float defaultContactOffset { get; set; } = 0.01f;

		public static Vector3 gravity
		{
			get => VrcSpace.ToUnityVel( SboxApi.Gravity );
			set => SboxApi.Gravity = VrcSpace.ToSboxVel( value );
		}

		static bool HitTriggers( QueryTriggerInteraction q ) => q == QueryTriggerInteraction.Collide || (q == QueryTriggerInteraction.UseGlobal && queriesHitTriggers);

		internal static List<RaycastHit> CastCore( Vector3 origin, Vector3 direction, float maxDistance, float radius, int layerMask, QueryTriggerInteraction q, bool all )
		{
			var result = new List<RaycastHit>();
			if ( direction.sqrMagnitude < 1e-12f ) return result;
			direction = direction.normalized;
			if ( float.IsInfinity( maxDistance ) || maxDistance > MaxDistance ) maxDistance = MaxDistance;
			if ( maxDistance < 0f ) return result;
			bool trig = HitTriggers( q );
			List<SboxTraceHit> hits;
			try
			{
				hits = SboxApi.TraceAll( VrcSpace.ToSboxPos( origin ), VrcSpace.ToSboxPos( origin + direction * maxDistance ),
					radius > 0f ? radius * VrcSpace.Meter : 0f, trig, null );
			}
			catch ( System.Exception e )
			{
				SboxApi.WarnOnce( "trace-fail", "Physics: trace failed (" + e.Message + ")" );
				return result;
			}
			foreach ( var h in hits )
			{
				if ( !h.Hit || !SboxApi.Alive( h.GameObject ) ) continue;
				var go = GameObject.Wrap( h.GameObject );
				if ( (layerMask & (1 << go.layer)) == 0 ) continue;
				var col = Collider.__Wrap( h.Collider, h.GameObject );
				if ( col is not null && col.isTrigger && !trig ) continue;
				result.Add( new RaycastHit
				{
					m_Point = VrcSpace.ToUnityPos( h.Position ),
					m_Normal = VrcSpace.ToUnityDir( h.Normal ),
					m_Distance = h.Distance * VrcSpace.InvMeter,
					m_Collider = col,
				} );
				if ( !all ) break;
			}
			return result;
		}

		// ---------------- Raycast ----------------
		public static bool Raycast( Vector3 origin, Vector3 direction ) => Raycast( origin, direction, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Vector3 origin, Vector3 direction, float maxDistance ) => Raycast( origin, direction, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Vector3 origin, Vector3 direction, float maxDistance, int layerMask ) => Raycast( origin, direction, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Vector3 origin, Vector3 direction, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction )
			=> CastCore( origin, direction, maxDistance, 0f, layerMask, queryTriggerInteraction, false ).Count > 0;

		public static bool Raycast( Vector3 origin, Vector3 direction, out RaycastHit hitInfo ) => Raycast( origin, direction, out hitInfo, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Vector3 origin, Vector3 direction, out RaycastHit hitInfo, float maxDistance ) => Raycast( origin, direction, out hitInfo, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Vector3 origin, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask ) => Raycast( origin, direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Vector3 origin, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction )
		{
			var r = CastCore( origin, direction, maxDistance, 0f, layerMask, queryTriggerInteraction, false );
			hitInfo = r.Count > 0 ? r[0] : default;
			return r.Count > 0;
		}

		public static bool Raycast( Ray ray ) => Raycast( ray.origin, ray.direction, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Ray ray, float maxDistance ) => Raycast( ray.origin, ray.direction, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Ray ray, float maxDistance, int layerMask ) => Raycast( ray.origin, ray.direction, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Ray ray, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction ) => Raycast( ray.origin, ray.direction, maxDistance, layerMask, queryTriggerInteraction );
		public static bool Raycast( Ray ray, out RaycastHit hitInfo ) => Raycast( ray.origin, ray.direction, out hitInfo, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Ray ray, out RaycastHit hitInfo, float maxDistance ) => Raycast( ray.origin, ray.direction, out hitInfo, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Ray ray, out RaycastHit hitInfo, float maxDistance, int layerMask ) => Raycast( ray.origin, ray.direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool Raycast( Ray ray, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction ) => Raycast( ray.origin, ray.direction, out hitInfo, maxDistance, layerMask, queryTriggerInteraction );

		public static RaycastHit[] RaycastAll( Ray ray ) => RaycastAll( ray.origin, ray.direction, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] RaycastAll( Ray ray, float maxDistance ) => RaycastAll( ray.origin, ray.direction, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] RaycastAll( Ray ray, float maxDistance, int layerMask ) => RaycastAll( ray.origin, ray.direction, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] RaycastAll( Ray ray, float maxDistance, int layerMask, QueryTriggerInteraction q ) => RaycastAll( ray.origin, ray.direction, maxDistance, layerMask, q );
		public static RaycastHit[] RaycastAll( Vector3 origin, Vector3 direction ) => RaycastAll( origin, direction, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] RaycastAll( Vector3 origin, Vector3 direction, float maxDistance ) => RaycastAll( origin, direction, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] RaycastAll( Vector3 origin, Vector3 direction, float maxDistance, int layerMask ) => RaycastAll( origin, direction, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] RaycastAll( Vector3 origin, Vector3 direction, float maxDistance, int layerMask, QueryTriggerInteraction q )
			=> CastCore( origin, direction, maxDistance, 0f, layerMask, q, true ).ToArray();

		public static int RaycastNonAlloc( Ray ray, RaycastHit[] results ) => RaycastNonAlloc( ray, results, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static int RaycastNonAlloc( Ray ray, RaycastHit[] results, float maxDistance ) => RaycastNonAlloc( ray, results, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static int RaycastNonAlloc( Ray ray, RaycastHit[] results, float maxDistance, int layerMask ) => RaycastNonAlloc( ray, results, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static int RaycastNonAlloc( Ray ray, RaycastHit[] results, float maxDistance, int layerMask, QueryTriggerInteraction q )
			=> Fill( CastCore( ray.origin, ray.direction, maxDistance, 0f, layerMask, q, true ), results );
		public static int RaycastNonAlloc( Vector3 origin, Vector3 direction, RaycastHit[] results, float maxDistance, int layerMask, QueryTriggerInteraction q )
			=> Fill( CastCore( origin, direction, maxDistance, 0f, layerMask, q, true ), results );

		static int Fill<T>( List<T> src, T[] dst )
		{
			if ( dst == null ) return 0;
			int n = System.Math.Min( src.Count, dst.Length );
			for ( int i = 0; i < n; i++ ) dst[i] = src[i];
			return n;
		}

		public static bool Linecast( Vector3 start, Vector3 end ) => Linecast( start, end, out _, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool Linecast( Vector3 start, Vector3 end, int layerMask ) => Linecast( start, end, out _, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool Linecast( Vector3 start, Vector3 end, int layerMask, QueryTriggerInteraction q ) => Linecast( start, end, out _, layerMask, q );
		public static bool Linecast( Vector3 start, Vector3 end, out RaycastHit hitInfo ) => Linecast( start, end, out hitInfo, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool Linecast( Vector3 start, Vector3 end, out RaycastHit hitInfo, int layerMask ) => Linecast( start, end, out hitInfo, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool Linecast( Vector3 start, Vector3 end, out RaycastHit hitInfo, int layerMask, QueryTriggerInteraction q )
		{
			Vector3 dir = end - start;
			return Raycast( start, dir, out hitInfo, dir.magnitude, layerMask, q );
		}

		// ---------------- SphereCast / CapsuleCast / BoxCast ----------------
		public static bool SphereCast( Vector3 origin, float radius, Vector3 direction, out RaycastHit hitInfo ) => SphereCast( origin, radius, direction, out hitInfo, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool SphereCast( Vector3 origin, float radius, Vector3 direction, out RaycastHit hitInfo, float maxDistance ) => SphereCast( origin, radius, direction, out hitInfo, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool SphereCast( Vector3 origin, float radius, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask ) => SphereCast( origin, radius, direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool SphereCast( Vector3 origin, float radius, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction q )
		{
			var r = CastCore( origin, direction, maxDistance, radius, layerMask, q, false );
			hitInfo = r.Count > 0 ? r[0] : default;
			return r.Count > 0;
		}
		public static bool SphereCast( Ray ray, float radius ) => SphereCast( ray.origin, radius, ray.direction, out _, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool SphereCast( Ray ray, float radius, float maxDistance ) => SphereCast( ray.origin, radius, ray.direction, out _, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool SphereCast( Ray ray, float radius, float maxDistance, int layerMask ) => SphereCast( ray.origin, radius, ray.direction, out _, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool SphereCast( Ray ray, float radius, out RaycastHit hitInfo ) => SphereCast( ray.origin, radius, ray.direction, out hitInfo, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool SphereCast( Ray ray, float radius, out RaycastHit hitInfo, float maxDistance ) => SphereCast( ray.origin, radius, ray.direction, out hitInfo, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool SphereCast( Ray ray, float radius, out RaycastHit hitInfo, float maxDistance, int layerMask ) => SphereCast( ray.origin, radius, ray.direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool SphereCast( Ray ray, float radius, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction q ) => SphereCast( ray.origin, radius, ray.direction, out hitInfo, maxDistance, layerMask, q );

		public static RaycastHit[] SphereCastAll( Vector3 origin, float radius, Vector3 direction ) => SphereCastAll( origin, radius, direction, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] SphereCastAll( Vector3 origin, float radius, Vector3 direction, float maxDistance ) => SphereCastAll( origin, radius, direction, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] SphereCastAll( Vector3 origin, float radius, Vector3 direction, float maxDistance, int layerMask ) => SphereCastAll( origin, radius, direction, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] SphereCastAll( Vector3 origin, float radius, Vector3 direction, float maxDistance, int layerMask, QueryTriggerInteraction q )
			=> CastCore( origin, direction, maxDistance, radius, layerMask, q, true ).ToArray();
		public static RaycastHit[] SphereCastAll( Ray ray, float radius ) => SphereCastAll( ray.origin, radius, ray.direction, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] SphereCastAll( Ray ray, float radius, float maxDistance ) => SphereCastAll( ray.origin, radius, ray.direction, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static RaycastHit[] SphereCastAll( Ray ray, float radius, float maxDistance, int layerMask ) => SphereCastAll( ray.origin, radius, ray.direction, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );

		/// <summary>Approximation: sphere at the middle of the capsule segment.</summary>
		public static bool CapsuleCast( Vector3 point1, Vector3 point2, float radius, Vector3 direction ) => CapsuleCast( point1, point2, radius, direction, out _, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool CapsuleCast( Vector3 point1, Vector3 point2, float radius, Vector3 direction, out RaycastHit hitInfo ) => CapsuleCast( point1, point2, radius, direction, out hitInfo, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool CapsuleCast( Vector3 point1, Vector3 point2, float radius, Vector3 direction, out RaycastHit hitInfo, float maxDistance ) => CapsuleCast( point1, point2, radius, direction, out hitInfo, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool CapsuleCast( Vector3 point1, Vector3 point2, float radius, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask ) => CapsuleCast( point1, point2, radius, direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool CapsuleCast( Vector3 point1, Vector3 point2, float radius, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction q )
		{
			Vector3 mid = (point1 + point2) * 0.5f;
			float r = radius + (point2 - point1).magnitude * 0.5f;
			return SphereCast( mid, r, direction, out hitInfo, maxDistance, layerMask, q );
		}

		/// <summary>Approximation: sphere inscribed in the box (smallest half-extent).</summary>
		public static bool BoxCast( Vector3 center, Vector3 halfExtents, Vector3 direction ) => BoxCast( center, halfExtents, direction, out _, Quaternion.identity, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool BoxCast( Vector3 center, Vector3 halfExtents, Vector3 direction, out RaycastHit hitInfo ) => BoxCast( center, halfExtents, direction, out hitInfo, Quaternion.identity, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool BoxCast( Vector3 center, Vector3 halfExtents, Vector3 direction, out RaycastHit hitInfo, Quaternion orientation ) => BoxCast( center, halfExtents, direction, out hitInfo, orientation, Mathf.Infinity, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool BoxCast( Vector3 center, Vector3 halfExtents, Vector3 direction, out RaycastHit hitInfo, Quaternion orientation, float maxDistance ) => BoxCast( center, halfExtents, direction, out hitInfo, orientation, maxDistance, DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal );
		public static bool BoxCast( Vector3 center, Vector3 halfExtents, Vector3 direction, out RaycastHit hitInfo, Quaternion orientation, float maxDistance, int layerMask ) => BoxCast( center, halfExtents, direction, out hitInfo, orientation, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal );
		public static bool BoxCast( Vector3 center, Vector3 halfExtents, Vector3 direction, out RaycastHit hitInfo, Quaternion orientation, float maxDistance, int layerMask, QueryTriggerInteraction q )
		{
			float r = Mathf.Min( Mathf.Abs( halfExtents.x ), Mathf.Min( Mathf.Abs( halfExtents.y ), Mathf.Abs( halfExtents.z ) ) );
			return SphereCast( center, r, direction, out hitInfo, maxDistance, layerMask, q );
		}

		// ---------------- Overlap ----------------
		static Collider[] CollectColliders( IEnumerable<Sandbox.GameObject> gos, int layerMask, QueryTriggerInteraction q, System.Func<Collider, bool> filter )
		{
			var list = new List<Collider>();
			var seen = new HashSet<Collider>();
			bool trig = HitTriggers( q );
			foreach ( var n in gos )
			{
				if ( !SboxApi.Alive( n ) ) continue;
				var go = GameObject.Wrap( n );
				if ( (layerMask & (1 << go.layer)) == 0 ) continue;
				foreach ( var c in go.GetComponents<Collider>() )
				{
					if ( !c.enabled ) continue;
					if ( c.isTrigger && !trig ) continue;
					if ( filter != null && !filter( c ) ) continue;
					if ( seen.Add( c ) ) list.Add( c );
				}
			}
			return list.ToArray();
		}

		public static Collider[] OverlapSphere( Vector3 position, float radius ) => OverlapSphere( position, radius, AllLayers, QueryTriggerInteraction.UseGlobal );
		public static Collider[] OverlapSphere( Vector3 position, float radius, int layerMask ) => OverlapSphere( position, radius, layerMask, QueryTriggerInteraction.UseGlobal );
		public static Collider[] OverlapSphere( Vector3 position, float radius, int layerMask, QueryTriggerInteraction q )
		{
			try
			{
				var gos = SboxApi.FindInSphere( VrcSpace.ToSboxPos( position ), radius * VrcSpace.Meter );
				return CollectColliders( gos, layerMask, q, null );
			}
			catch ( System.Exception e )
			{
				SboxApi.WarnOnce( "overlap-fail", "Physics.OverlapSphere failed (" + e.Message + ")" );
				return System.Array.Empty<Collider>();
			}
		}
		public static int OverlapSphereNonAlloc( Vector3 position, float radius, Collider[] results ) => Fill( new List<Collider>( OverlapSphere( position, radius ) ), results );
		public static int OverlapSphereNonAlloc( Vector3 position, float radius, Collider[] results, int layerMask ) => Fill( new List<Collider>( OverlapSphere( position, radius, layerMask ) ), results );
		public static int OverlapSphereNonAlloc( Vector3 position, float radius, Collider[] results, int layerMask, QueryTriggerInteraction q ) => Fill( new List<Collider>( OverlapSphere( position, radius, layerMask, q ) ), results );
		public static bool CheckSphere( Vector3 position, float radius ) => OverlapSphere( position, radius, DefaultRaycastLayers ).Length > 0;
		public static bool CheckSphere( Vector3 position, float radius, int layerMask ) => OverlapSphere( position, radius, layerMask ).Length > 0;
		public static bool CheckSphere( Vector3 position, float radius, int layerMask, QueryTriggerInteraction q ) => OverlapSphere( position, radius, layerMask, q ).Length > 0;

		/// <summary>AABB approximation (orientation is ignored for the query).</summary>
		public static Collider[] OverlapBox( Vector3 center, Vector3 halfExtents ) => OverlapBox( center, halfExtents, Quaternion.identity, AllLayers, QueryTriggerInteraction.UseGlobal );
		public static Collider[] OverlapBox( Vector3 center, Vector3 halfExtents, Quaternion orientation ) => OverlapBox( center, halfExtents, orientation, AllLayers, QueryTriggerInteraction.UseGlobal );
		public static Collider[] OverlapBox( Vector3 center, Vector3 halfExtents, Quaternion orientation, int layerMask ) => OverlapBox( center, halfExtents, orientation, layerMask, QueryTriggerInteraction.UseGlobal );
		public static Collider[] OverlapBox( Vector3 center, Vector3 halfExtents, Quaternion orientation, int layerMask, QueryTriggerInteraction q )
		{
			try
			{
				// AABB enclosing the oriented box
				Vector3 ax = orientation * new Vector3( halfExtents.x, 0, 0 );
				Vector3 ay = orientation * new Vector3( 0, halfExtents.y, 0 );
				Vector3 az = orientation * new Vector3( 0, 0, halfExtents.z );
				Vector3 ext = new Vector3(
					Mathf.Abs( ax.x ) + Mathf.Abs( ay.x ) + Mathf.Abs( az.x ),
					Mathf.Abs( ax.y ) + Mathf.Abs( ay.y ) + Mathf.Abs( az.y ),
					Mathf.Abs( ax.z ) + Mathf.Abs( ay.z ) + Mathf.Abs( az.z ) );
				var a = VrcSpace.ToSboxPos( center - ext );
				var b = VrcSpace.ToSboxPos( center + ext );
				var mins = new global::Vector3( System.Math.Min( a.x, b.x ), System.Math.Min( a.y, b.y ), System.Math.Min( a.z, b.z ) );
				var maxs = new global::Vector3( System.Math.Max( a.x, b.x ), System.Math.Max( a.y, b.y ), System.Math.Max( a.z, b.z ) );
				return CollectColliders( SboxApi.FindInBox( mins, maxs ), layerMask, q, null );
			}
			catch ( System.Exception e )
			{
				SboxApi.WarnOnce( "overlapbox-fail", "Physics.OverlapBox failed (" + e.Message + ")" );
				return System.Array.Empty<Collider>();
			}
		}
		public static int OverlapBoxNonAlloc( Vector3 center, Vector3 halfExtents, Collider[] results ) => Fill( new List<Collider>( OverlapBox( center, halfExtents ) ), results );
		public static int OverlapBoxNonAlloc( Vector3 center, Vector3 halfExtents, Collider[] results, Quaternion orientation, int mask ) => Fill( new List<Collider>( OverlapBox( center, halfExtents, orientation, mask ) ), results );
		public static bool CheckBox( Vector3 center, Vector3 halfExtents ) => OverlapBox( center, halfExtents, Quaternion.identity, DefaultRaycastLayers ).Length > 0;
		public static bool CheckBox( Vector3 center, Vector3 halfExtents, Quaternion orientation ) => OverlapBox( center, halfExtents, orientation, DefaultRaycastLayers ).Length > 0;
		public static bool CheckBox( Vector3 center, Vector3 halfExtents, Quaternion orientation, int layermask ) => OverlapBox( center, halfExtents, orientation, layermask ).Length > 0;
		public static bool CheckBox( Vector3 center, Vector3 halfExtents, Quaternion orientation, int layermask, QueryTriggerInteraction q ) => OverlapBox( center, halfExtents, orientation, layermask, q ).Length > 0;

		public static Collider[] OverlapCapsule( Vector3 point0, Vector3 point1, float radius ) => OverlapCapsule( point0, point1, radius, AllLayers, QueryTriggerInteraction.UseGlobal );
		public static Collider[] OverlapCapsule( Vector3 point0, Vector3 point1, float radius, int layerMask ) => OverlapCapsule( point0, point1, radius, layerMask, QueryTriggerInteraction.UseGlobal );
		public static Collider[] OverlapCapsule( Vector3 point0, Vector3 point1, float radius, int layerMask, QueryTriggerInteraction q )
		{
			Vector3 mid = (point0 + point1) * 0.5f;
			return OverlapSphere( mid, radius + (point1 - point0).magnitude * 0.5f, layerMask, q );
		}
		public static bool CheckCapsule( Vector3 start, Vector3 end, float radius ) => OverlapCapsule( start, end, radius, DefaultRaycastLayers ).Length > 0;
		public static bool CheckCapsule( Vector3 start, Vector3 end, float radius, int layermask ) => OverlapCapsule( start, end, radius, layermask ).Length > 0;
		public static bool CheckCapsule( Vector3 start, Vector3 end, float radius, int layermask, QueryTriggerInteraction q ) => OverlapCapsule( start, end, radius, layermask, q ).Length > 0;

		// ---------------- Misc ----------------
		public static void IgnoreCollision( Collider collider1, Collider collider2 ) => IgnoreCollision( collider1, collider2, true );
		public static void IgnoreCollision( Collider collider1, Collider collider2, bool ignore )
			=> SboxApi.WarnOnce( "ignorecol", "Physics.IgnoreCollision is not supported." );
		public static void IgnoreLayerCollision( int layer1, int layer2 ) { }
		public static void IgnoreLayerCollision( int layer1, int layer2, bool ignore ) { }
		public static bool GetIgnoreLayerCollision( int layer1, int layer2 ) => false;
		public static void SyncTransforms() { }
		public static Vector3 ClosestPoint( Vector3 point, Collider collider, Vector3 position, Quaternion rotation )
			=> collider is null ? point : collider.ClosestPoint( point );
	}
}
