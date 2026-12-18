using System.Collections.Generic;
using VRC2Sbox;

namespace UnityEngine
{
	/// <summary>
	/// Base class of component wrappers. A native wrapper wraps a <see cref="Sandbox.Component"/>;
	/// UdonSharpBehaviour and "ghost" components (UI, Animator…) also derive from this class.
	/// </summary>
	public class Component : Object
	{
		/// <summary>Wrapped s&box component (null for Transform and ghost components).</summary>
		public virtual Sandbox.Component NativeComponent => null;

		/// <summary>Native GameObject that holds it.</summary>
		public virtual Sandbox.GameObject __NativeGameObject => NativeComponent?.GameObject;

		public override bool __IsAlive
		{
			get
			{
				var nc = NativeComponent;
				if ( nc != null ) return SboxApi.Alive( nc );
				return SboxApi.Alive( __NativeGameObject );
			}
		}

		public GameObject gameObject => GameObject.Wrap( __NativeGameObject );
		public Transform transform => gameObject?.transform;

		public override string name
		{
			get => gameObject?.name ?? "";
			set { var g = gameObject; if ( g is not null ) g.name = value; }
		}
		public string tag
		{
			get => gameObject?.tag ?? "Untagged";
			set { var g = gameObject; if ( g is not null ) g.tag = value; }
		}
		public bool CompareTag( string tag ) => gameObject is not null && gameObject.CompareTag( tag );

		/// <summary>Matching Unity type names (the first one = exact type), for GetComponent(string/TypeRef).</summary>
		public virtual string[] __UnityTypeNames => s_componentNames;
		static readonly string[] s_componentNames = { "UnityEngine.Component", "UnityEngine.Object" };

		public bool __IsUnityType( string fullName )
		{
			if ( string.IsNullOrEmpty( fullName ) ) return false;
			string full = SboxApi.TypeName( this );
			if ( full == fullName ) return true;
			bool hasDot = fullName.IndexOf( '.' ) >= 0;
			if ( !hasDot && full != null && (full.EndsWith( "." + fullName ) || full == fullName) ) return true;
			foreach ( var n in __UnityTypeNames )
			{
				if ( n == fullName ) return true;
				if ( !hasDot && n.EndsWith( "." + fullName ) ) return true;
			}
			return false;
		}

		// ---- GetComponent (delegated to the GameObject) ----
		public T GetComponent<T>() { var g = gameObject; return g is null ? default : g.GetComponent<T>(); }
		public Component GetComponent( System.Type type ) => gameObject?.GetComponent( type );
		public Component GetComponent( string type ) => gameObject?.GetComponent( type );
		public Component GetComponent( TypeRef type ) => gameObject?.GetComponent( type );
		public bool TryGetComponent<T>( out T component ) { component = GetComponent<T>(); return component != null; }
		public T[] GetComponents<T>() { var g = gameObject; return g is null ? System.Array.Empty<T>() : g.GetComponents<T>(); }
		public void GetComponents<T>( List<T> results ) { results.Clear(); results.AddRange( GetComponents<T>() ); }
		public T GetComponentInChildren<T>() => GetComponentInChildren<T>( false );
		public T GetComponentInChildren<T>( bool includeInactive ) { var g = gameObject; return g is null ? default : g.GetComponentInChildren<T>( includeInactive ); }
		public T[] GetComponentsInChildren<T>() => GetComponentsInChildren<T>( false );
		public T[] GetComponentsInChildren<T>( bool includeInactive ) { var g = gameObject; return g is null ? System.Array.Empty<T>() : g.GetComponentsInChildren<T>( includeInactive ); }
		public T GetComponentInParent<T>() => GetComponentInParent<T>( false );
		public T GetComponentInParent<T>( bool includeInactive ) { var g = gameObject; return g is null ? default : g.GetComponentInParent<T>( includeInactive ); }
		public T[] GetComponentsInParent<T>() => GetComponentsInParent<T>( false );
		public T[] GetComponentsInParent<T>( bool includeInactive ) { var g = gameObject; return g is null ? System.Array.Empty<T>() : g.GetComponentsInParent<T>( includeInactive ); }
		public Component GetComponentInChildren( System.Type t ) => gameObject?.GetComponentInChildren( t );
		public Component[] GetComponentsInChildren( System.Type t ) => gameObject?.GetComponentsInChildren( t, false ) ?? System.Array.Empty<Component>();
		public Component[] GetComponentsInChildren( System.Type t, bool includeInactive ) => gameObject?.GetComponentsInChildren( t, includeInactive ) ?? System.Array.Empty<Component>();

		public void SendMessage( string methodName ) => gameObject?.SendMessage( methodName );
		public void SendMessage( string methodName, object value ) => gameObject?.SendMessage( methodName, value );
		public void SendMessage( string methodName, object value, SendMessageOptions options ) => gameObject?.SendMessage( methodName, value, options );
		public void SendMessage( string methodName, SendMessageOptions options ) => gameObject?.SendMessage( methodName, null, options );
		public void BroadcastMessage( string methodName ) => gameObject?.BroadcastMessage( methodName );
		public void BroadcastMessage( string methodName, object parameter ) => gameObject?.BroadcastMessage( methodName, parameter );
		public void SendMessageUpwards( string methodName ) => gameObject?.SendMessageUpwards( methodName );

		/// <summary>Shallow copy (ghost components).</summary>
		protected internal Component __ShallowCloneComponent()
		{
			var c = (Component)MemberwiseClone();
			c.__NewInstanceId();
			return c;
		}

		protected internal override void __Destroy()
		{
			var nc = NativeComponent;
			if ( SboxApi.Alive( nc ) ) nc.Destroy();
			else base.__Destroy();
		}

		// ------------------------------------------------------------------
		// Wrapper factory (stable identity: same native ⇒ same wrapper)
		// ------------------------------------------------------------------
		static readonly Dictionary<Sandbox.Component, Component> s_wrappers = new();
		static int s_insertions;

		internal static void __ClearCache() => s_wrappers.Clear();

		/// <summary>Unity wrapper of an s&box component (null if the type has no equivalent).</summary>
		public static Component WrapNative( Sandbox.Component c )
		{
			if ( !SboxApi.Alive( c ) ) return null;
			if ( s_wrappers.TryGetValue( c, out var w ) ) return w;
			w = CreateWrapper( c );
			if ( w is null ) return null;
			s_wrappers[c] = w;
			if ( ++s_insertions % 512 == 0 ) PurgeDead();
			return w;
		}

		/// <summary>Inverse of WrapNative.</summary>
		public static Sandbox.Component ToNative( Component c ) => c?.NativeComponent;

		static void PurgeDead()
		{
			var dead = new List<Sandbox.Component>();
			foreach ( var kv in s_wrappers ) if ( !SboxApi.Alive( kv.Key ) ) dead.Add( kv.Key );
			foreach ( var d in dead ) s_wrappers.Remove( d );
		}

		static Component CreateWrapper( Sandbox.Component c )
		{
			switch ( c )
			{
				case VrcUdonHost h: return new VRC.Udon.UdonBehaviour( h );
				case Sandbox.BoxCollider b: return new BoxCollider( b );
				case Sandbox.SphereCollider s: return new SphereCollider( s );
				case Sandbox.CapsuleCollider cc: return new CapsuleCollider( cc );
				case Sandbox.ModelCollider mc: return new MeshCollider( mc );
				case Sandbox.Rigidbody rb: return new Rigidbody( rb );
				case Sandbox.ModelRenderer mr: return new MeshRenderer( mr );
				case Sandbox.SpotLight sl: return new Light( sl );
				case Sandbox.PointLight pl: return new Light( pl );
				case Sandbox.DirectionalLight dl: return new Light( dl );
				case VrcAudioSource a: return new AudioSource( a );
				case VrcPickupComponent p: return new VRC.SDK3.Components.VRCPickup( p );
				case VrcObjectSyncComponent o: return new VRC.SDK3.Components.VRCObjectSync( o );
				case VrcStationComponent st: return new VRC.SDK3.Components.VRCStation( st );
				case Sandbox.CameraComponent cam: return new Camera( cam );
				case VRC2Sbox.IUnityWrappable uw: return uw.CreateUnityWrapper(); // extensions (SPEC §9)
			}
			return null;
		}

		/// <summary>
		/// Finds the component matching <paramref name="c"/> in the cloned hierarchy (same object, same rank).
		/// </summary>
		public static Component __RemapToClone( Component c, Dictionary<Sandbox.GameObject, Sandbox.GameObject> map )
		{
			if ( c is null || map == null ) return c;
			var srcGo = c.__NativeGameObject;
			if ( srcGo == null || !map.TryGetValue( srcGo, out var dstGo ) ) return c;
			var srcList = GameObject.Wrap( srcGo ).__AllComponents();
			int idx = -1;
			for ( int i = 0; i < srcList.Count; i++ ) if ( ReferenceEquals( srcList[i], c ) ) { idx = i; break; }
			if ( idx < 0 ) return c;
			var dstList = GameObject.Wrap( dstGo ).__AllComponents();
			return idx < dstList.Count ? dstList[idx] : c;
		}
	}

	public class Behaviour : Component
	{
		bool m_GhostEnabled = true;

		public virtual bool enabled
		{
			get
			{
				var nc = NativeComponent;
				return nc != null ? nc.Enabled : m_GhostEnabled;
			}
			set
			{
				var nc = NativeComponent;
				if ( nc != null ) nc.Enabled = value;
				else m_GhostEnabled = value;
			}
		}
		public bool isActiveAndEnabled => enabled && gameObject is not null && gameObject.activeInHierarchy;

		static readonly string[] s_names = { "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;
	}

	public class MonoBehaviour : Behaviour
	{
		public bool useGUILayout { get; set; } = true;
		public static void print( object message ) => Debug.Log( message );

		public void Invoke( string methodName, float time )
			=> SboxApi.WarnOnce( "invoke", "MonoBehaviour.Invoke is not supported (use SendCustomEventDelayedSeconds)." );
		public void InvokeRepeating( string methodName, float time, float repeatRate )
			=> SboxApi.WarnOnce( "invokerep", "MonoBehaviour.InvokeRepeating is not supported." );
		public void CancelInvoke() { }
		public void CancelInvoke( string methodName ) { }
		public bool IsInvoking( string methodName ) => false;

		static readonly string[] s_names = { "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;
	}
}
