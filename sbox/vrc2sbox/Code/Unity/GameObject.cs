using System.Collections.Generic;
using VRC2Sbox;

namespace UnityEngine
{
	/// <summary>
	/// Unity wrapper of a <see cref="Sandbox.GameObject"/>. One unique wrapper per native object (cached).
	/// layer/tag and "ghost" components (Unity types with no s&box equivalent) are stored on the wrapper.
	/// </summary>
	public sealed class GameObject : Object
	{
		public Sandbox.GameObject Native { get; private set; }
		Transform m_Transform;
		int m_Layer;
		string m_Tag = "Untagged";
		internal List<Component> m_Ghosts;

		static readonly Dictionary<Sandbox.GameObject, GameObject> s_cache = new();
		static int s_insertions;

		GameObject( Sandbox.GameObject native ) { Native = native; }

		public GameObject() : this( "New Game Object" ) { }
		public GameObject( string name )
		{
			Native = SboxApi.CreateGameObject( name, true );
			try { SboxApi.MakeLocalOnly( Native ); } catch ( System.Exception ) { }
			var root = VrcWorldRuntime.Root;
			if ( SboxApi.Alive( root ) ) SboxApi.SetParent( Native, root, false );
			s_cache[Native] = this;
		}
		public GameObject( string name, params System.Type[] components ) : this( name )
		{
			if ( components != null && components.Length > 0 )
				SboxApi.WarnOnce( "go-ctor-types", "new GameObject(name, types): components ignored." );
		}

		/// <summary>(Unique) wrapper of a native object; null if the object is null.</summary>
		public static GameObject Wrap( Sandbox.GameObject native )
		{
			if ( native == null ) return null;
			if ( s_cache.TryGetValue( native, out var w ) ) return w;
			w = new GameObject( native );
			s_cache[native] = w;
			if ( ++s_insertions % 512 == 0 ) PurgeDead();
			return w;
		}

		static void PurgeDead()
		{
			var dead = new List<Sandbox.GameObject>();
			foreach ( var kv in s_cache ) if ( !SboxApi.Alive( kv.Key ) ) dead.Add( kv.Key );
			foreach ( var d in dead ) s_cache.Remove( d );
		}
		internal static void __ClearCache() => s_cache.Clear();

		public override bool __IsAlive => SboxApi.Alive( Native );

		public override string name
		{
			get => __IsAlive ? Native.Name : "";
			set { if ( __IsAlive ) Native.Name = value; }
		}

		public GameObject gameObject => this;
		public Transform transform => m_Transform ??= new RectTransform( this ); // RectTransform: see UiExtras.cs

		public bool activeSelf => __IsAlive && Native.Enabled;
		public bool activeInHierarchy => __IsAlive && Native.Active;
		public void SetActive( bool value )
		{
			if ( __IsAlive ) Native.Enabled = value;
		}
		public bool isStatic { get; set; }

		public int layer
		{
			get => m_Layer;
			set => m_Layer = value < 0 || value > 31 ? 0 : value;
		}
		public string tag
		{
			get => m_Tag;
			set => m_Tag = string.IsNullOrEmpty( value ) ? "Untagged" : value;
		}
		public bool CompareTag( string tag ) => m_Tag == tag;

		public SceneManagement.Scene scene => default;

		protected internal override void __Destroy()
		{
			if ( __IsAlive ) Native.Destroy();
		}

		// ------------------------------------------------------------------
		// Enumerating Unity components
		// ------------------------------------------------------------------

		/// <summary>All Unity components of the object, in order: Transform, native components, ghosts.</summary>
		public List<Component> __AllComponents()
		{
			var list = new List<Component>();
			if ( !__IsAlive ) return list;
			list.Add( transform );
			foreach ( var nc in SboxApi.GetComponents( Native ) )
			{
				var w = Component.WrapNative( nc );
				if ( w is null ) continue;
				list.Add( w );
				if ( nc is VrcUdonHost host && host.Program is UdonSharpProgram usp && usp.Behaviour is not null )
					list.Add( usp.Behaviour );
			}
			if ( m_Ghosts != null ) list.AddRange( m_Ghosts );
			return list;
		}

		public T GetComponent<T>()
		{
			if ( !__IsAlive ) return default;
			if ( transform is T tt ) return tt;
			foreach ( var nc in SboxApi.GetComponents( Native ) )
			{
				var w = Component.WrapNative( nc );
				if ( w is T t ) return t;
				if ( nc is VrcUdonHost host && host.Program is UdonSharpProgram usp && usp.Behaviour is T ub ) return ub;
			}
			if ( m_Ghosts != null )
				foreach ( var g in m_Ghosts ) if ( g is T gt ) return gt;
			return default;
		}

		public bool TryGetComponent<T>( out T component ) { component = GetComponent<T>(); return component != null; }

		public T[] GetComponents<T>()
		{
			var r = new List<T>();
			foreach ( var c in __AllComponents() ) if ( c is T t ) r.Add( t );
			return r.ToArray();
		}
		public void GetComponents<T>( List<T> results ) { results.Clear(); results.AddRange( GetComponents<T>() ); }

		public Component GetComponent( string type )
		{
			if ( string.IsNullOrEmpty( type ) ) return null;
			foreach ( var c in __AllComponents() ) if ( c.__IsUnityType( type ) ) return c;
			// During loading only (resolving exported references): a Unity type with no native
			// equivalent (UI, Animator…) becomes a ghost component. At runtime, GetComponent returns null like Unity.
			if ( VrcWorldRuntime.Loading )
			{
				var ghost = GhostComponents.Create( type, this );
				if ( ghost is not null ) { AddGhost( ghost ); return ghost; }
			}
			return null;
		}
		public Component GetComponent( TypeRef type ) => type == null ? null : GetComponent( type.Name );
		public Component GetComponent( System.Type type ) => type == null ? null : GetComponent( SboxApi.TypeName( type ) );
		public Component[] GetComponents( TypeRef type )
		{
			var r = new List<Component>();
			if ( type == null ) return r.ToArray();
			foreach ( var c in __AllComponents() ) if ( c.__IsUnityType( type.Name ) ) r.Add( c );
			return r.ToArray();
		}
		public Component[] GetComponents( System.Type type ) => GetComponents( new TypeRef( SboxApi.TypeName( type ) ) );

		public T GetComponentInChildren<T>() => GetComponentInChildren<T>( false );
		public T GetComponentInChildren<T>( bool includeInactive )
		{
			foreach ( var go in Descendants( this, includeInactive, true ) )
			{
				var c = go.GetComponent<T>();
				if ( c != null ) return c;
			}
			return default;
		}
		public Component GetComponentInChildren( System.Type type ) => GetComponentInChildren( new TypeRef( SboxApi.TypeName( type ) ), false );
		public Component GetComponentInChildren( TypeRef type, bool includeInactive )
		{
			foreach ( var go in Descendants( this, includeInactive, true ) )
				foreach ( var c in go.__AllComponents() ) if ( c.__IsUnityType( type.Name ) ) return c;
			return null;
		}
		public T[] GetComponentsInChildren<T>() => GetComponentsInChildren<T>( false );
		public T[] GetComponentsInChildren<T>( bool includeInactive )
		{
			var r = new List<T>();
			foreach ( var go in Descendants( this, includeInactive, true ) )
				foreach ( var c in go.__AllComponents() ) if ( c is T t ) r.Add( t );
			return r.ToArray();
		}
		public Component[] GetComponentsInChildren( System.Type type ) => GetComponentsInChildren( new TypeRef( SboxApi.TypeName( type ) ), false );
		public Component[] GetComponentsInChildren( System.Type type, bool includeInactive ) => GetComponentsInChildren( new TypeRef( SboxApi.TypeName( type ) ), includeInactive );
		public Component[] GetComponentsInChildren( TypeRef type, bool includeInactive )
		{
			var r = new List<Component>();
			foreach ( var go in Descendants( this, includeInactive, true ) )
				foreach ( var c in go.__AllComponents() ) if ( c.__IsUnityType( type.Name ) ) r.Add( c );
			return r.ToArray();
		}
		public T GetComponentInParent<T>() => GetComponentInParent<T>( false );
		public T GetComponentInParent<T>( bool includeInactive )
		{
			var cur = this;
			while ( cur is not null )
			{
				if ( includeInactive || cur.activeInHierarchy )
				{
					var c = cur.GetComponent<T>();
					if ( c != null ) return c;
				}
				var p = cur.transform.parent;
				cur = p is null ? null : p.gameObject;
			}
			return default;
		}
		public T[] GetComponentsInParent<T>() => GetComponentsInParent<T>( false );
		public T[] GetComponentsInParent<T>( bool includeInactive )
		{
			var r = new List<T>();
			var cur = this;
			while ( cur is not null )
			{
				if ( includeInactive || cur.activeInHierarchy )
					foreach ( var c in cur.__AllComponents() ) if ( c is T t ) r.Add( t );
				var p = cur.transform.parent;
				cur = p is null ? null : p.gameObject;
			}
			return r.ToArray();
		}

		static IEnumerable<GameObject> Descendants( GameObject root, bool includeInactive, bool includeSelf )
		{
			if ( !root.__IsAlive ) yield break;
			if ( !includeInactive && !root.activeInHierarchy ) yield break;
			if ( includeSelf ) yield return root;
			var stack = new Stack<Sandbox.GameObject>();
			for ( int i = root.Native.Children.Count - 1; i >= 0; i-- ) stack.Push( root.Native.Children[i] );
			while ( stack.Count > 0 )
			{
				var n = stack.Pop();
				if ( !SboxApi.Alive( n ) ) continue;
				if ( !includeInactive && !n.Active ) continue;
				yield return Wrap( n );
				for ( int i = n.Children.Count - 1; i >= 0; i-- ) stack.Push( n.Children[i] );
			}
		}

		// ------------------------------------------------------------------
		// AddComponent (limited: Udon does not allow it; provided for compatibility)
		// ------------------------------------------------------------------
		public T AddComponent<T>() where T : Component
		{
			if ( !__IsAlive ) return null;
			Sandbox.Component nc = null;
			var t = typeof( T );
			if ( t == typeof( BoxCollider ) ) nc = Native.Components.Create<Sandbox.BoxCollider>();
			else if ( t == typeof( SphereCollider ) ) nc = Native.Components.Create<Sandbox.SphereCollider>();
			else if ( t == typeof( CapsuleCollider ) ) nc = Native.Components.Create<Sandbox.CapsuleCollider>();
			else if ( t == typeof( MeshCollider ) ) nc = Native.Components.Create<Sandbox.ModelCollider>();
			else if ( t == typeof( Rigidbody ) ) nc = Native.Components.Create<Sandbox.Rigidbody>();
			else if ( t == typeof( MeshRenderer ) ) nc = Native.Components.Create<Sandbox.ModelRenderer>();
			else if ( t == typeof( Light ) ) nc = Native.Components.Create<Sandbox.PointLight>();
			else if ( t == typeof( AudioSource ) ) nc = Native.Components.Create<VrcAudioSource>();
			if ( nc != null ) return Component.WrapNative( nc ) as T;
			var ghost = GhostComponents.Create( SboxApi.TypeName( t ), this );
			if ( ghost is T gt ) { AddGhost( ghost ); return gt; }
			Debug.LogError( "AddComponent<" + SboxApi.TypeName( t ) + "> is not supported by the shim." );
			return null;
		}
		public Component AddComponent( System.Type t )
		{
			var ghost = GhostComponents.Create( SboxApi.TypeName( t ), this );
			if ( ghost is not null ) { AddGhost( ghost ); return ghost; }
			Debug.LogError( "AddComponent(" + SboxApi.TypeName( t ) + ") is not supported by the shim." );
			return null;
		}

		/// <summary>Adds a "ghost" component (Unity type with no native equivalent, e.g. UI.Text).</summary>
		public void AddGhost( Component ghost )
		{
			if ( ghost is null ) return;
			(m_Ghosts ??= new List<Component>()).Add( ghost );
			if ( ghost is IGhostComponent gc ) gc.__Owner = this;
		}

		/// <summary>Declares a ghost component by Unity type name (used by the loader for "Unsupported" components).</summary>
		public Component AddGhostComponent( string unityType )
		{
			var g = GhostComponents.Create( unityType, this );
			if ( g is not null ) AddGhost( g );
			return g;
		}

		// ------------------------------------------------------------------
		// Messages (no reflection: routed to the custom events of Udon programs)
		// ------------------------------------------------------------------
		public void SendMessage( string methodName ) => SendMessage( methodName, null, SendMessageOptions.RequireReceiver );
		public void SendMessage( string methodName, object value ) => SendMessage( methodName, value, SendMessageOptions.RequireReceiver );
		public void SendMessage( string methodName, SendMessageOptions options ) => SendMessage( methodName, null, options );
		public void SendMessage( string methodName, object value, SendMessageOptions options )
		{
			if ( !__IsAlive ) return;
			bool any = false;
			foreach ( var h in Native.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EnabledInSelf ) )
			{
				if ( h.HasEvent( methodName ) ) { h.Run( methodName ); any = true; }
			}
			if ( !any && options == SendMessageOptions.RequireReceiver )
				Debug.LogWarning( "SendMessage " + methodName + " has no receiver!" );
		}
		public void BroadcastMessage( string methodName ) => BroadcastMessage( methodName, null, SendMessageOptions.DontRequireReceiver );
		public void BroadcastMessage( string methodName, object parameter ) => BroadcastMessage( methodName, parameter, SendMessageOptions.DontRequireReceiver );
		public void BroadcastMessage( string methodName, object parameter, SendMessageOptions options )
		{
			foreach ( var go in Descendants( this, false, true ) ) go.SendMessage( methodName, parameter, SendMessageOptions.DontRequireReceiver );
		}
		public void SendMessageUpwards( string methodName ) => SendMessageUpwards( methodName, null, SendMessageOptions.DontRequireReceiver );
		public void SendMessageUpwards( string methodName, object value, SendMessageOptions options )
		{
			var cur = this;
			while ( cur is not null )
			{
				cur.SendMessage( methodName, value, SendMessageOptions.DontRequireReceiver );
				var p = cur.transform.parent;
				cur = p is null ? null : p.gameObject;
			}
		}

		// ------------------------------------------------------------------
		// Static lookup
		// ------------------------------------------------------------------

		/// <summary>Unity "roots": children of the world root (or of the scene).</summary>
		internal static IEnumerable<Sandbox.GameObject> __RootNatives()
		{
			var root = VrcWorldRuntime.Root;
			Sandbox.GameObject container = SboxApi.Alive( root ) ? root : SboxApi.Scene;
			if ( container == null ) yield break;
			foreach ( var c in new List<Sandbox.GameObject>( container.Children ) ) yield return c;
			// Objects outside the world root (player pawns, objects created in the scene)
			if ( SboxApi.Alive( root ) && SboxApi.Scene != null )
				foreach ( var c in new List<Sandbox.GameObject>( SboxApi.Scene.Children ) )
					if ( c != root ) yield return c;
		}

		internal static IEnumerable<GameObject> __AllObjects( bool includeInactive )
		{
			foreach ( var r in __RootNatives() )
			{
				if ( !SboxApi.Alive( r ) ) continue;
				foreach ( var g in Descendants( Wrap( r ), includeInactive, true ) ) yield return g;
			}
		}

		public static GameObject Find( string name )
		{
			if ( string.IsNullOrEmpty( name ) ) return null;
			if ( name.IndexOf( '/' ) < 0 )
			{
				foreach ( var g in __AllObjects( false ) ) if ( g.name == name ) return g;
				return null;
			}
			bool rooted = name[0] == '/';
			string path = rooted ? name.Substring( 1 ) : name;
			int slash = path.IndexOf( '/' );
			string first = slash < 0 ? path : path.Substring( 0, slash );
			string rest = slash < 0 ? null : path.Substring( slash + 1 );
			IEnumerable<GameObject> candidates;
			if ( rooted )
			{
				var l = new List<GameObject>();
				foreach ( var r in __RootNatives() ) if ( SboxApi.Alive( r ) && r.Active ) l.Add( Wrap( r ) );
				candidates = l;
			}
			else candidates = __AllObjects( false );
			foreach ( var c in candidates )
			{
				if ( c.name != first ) continue;
				if ( rest == null ) return c;
				var t = c.transform.Find( rest );
				if ( t is not null && t.gameObject.activeInHierarchy ) return t.gameObject;
			}
			return null;
		}

		public static GameObject FindWithTag( string tag ) => FindGameObjectWithTag( tag );
		public static GameObject FindGameObjectWithTag( string tag )
		{
			foreach ( var g in __AllObjects( false ) ) if ( g.m_Tag == tag ) return g;
			return null;
		}
		public static GameObject[] FindGameObjectsWithTag( string tag )
		{
			var r = new List<GameObject>();
			foreach ( var g in __AllObjects( false ) ) if ( g.m_Tag == tag ) r.Add( g );
			return r.ToArray();
		}

		public static GameObject CreatePrimitive( PrimitiveType type )
		{
			var go = new GameObject( type.ToString() );
			var mr = go.Native.Components.Create<Sandbox.ModelRenderer>();
			string model = type == PrimitiveType.Sphere ? "models/dev/sphere.vmdl" : "models/dev/box.vmdl";
			mr.Model = SboxApi.LoadModel( model );
			return go;
		}

		// ------------------------------------------------------------------
		// Cloning (Instantiate)
		// ------------------------------------------------------------------
		internal static GameObject __CloneHierarchy( GameObject src, Transform parent, bool worldStays, Vector3? position, Quaternion? rotation,
			out Dictionary<Sandbox.GameObject, Sandbox.GameObject> map )
		{
			map = new Dictionary<Sandbox.GameObject, Sandbox.GameObject>();
			var srcN = src.Native;
			var srcT = src.transform;
			Vector3 srcWorldPos = srcT.position;
			Quaternion srcWorldRot = srcT.rotation;
			Vector3 srcLocalPos = srcT.localPosition;
			Quaternion srcLocalRot = srcT.localRotation;
			Vector3 srcLocalScale = srcT.localScale;

			Sandbox.GameObject cloneN;
			try { cloneN = SboxApi.Clone( srcN ); }
			catch ( System.Exception e )
			{
				Debug.LogError( "Instantiate: failed to clone " + src.name + " (" + e.Message + ")" );
				return null;
			}
			try { SboxApi.MakeLocalOnly( cloneN ); } catch ( System.Exception ) { }
			var parentN = parent is null ? null : parent.gameObject?.Native;
			SboxApi.SetParent( cloneN, parentN, true );
			var clone = Wrap( cloneN );
			var ct = clone.transform;
			ct.localScale = srcLocalScale;
			if ( position.HasValue || rotation.HasValue )
			{
				ct.position = position ?? srcWorldPos;
				ct.rotation = rotation ?? srcWorldRot;
			}
			else if ( parent is not null && !worldStays )
			{
				ct.localPosition = srcLocalPos;
				ct.localRotation = srcLocalRot;
			}
			else
			{
				ct.position = srcWorldPos;
				ct.rotation = srcWorldRot;
			}
			cloneN.Name = srcN.Name + "(Clone)";

			BuildMap( srcN, cloneN, map );

			// Wrapper metadata (layer, tag, ghosts)
			foreach ( var kv in map )
			{
				var ws = Wrap( kv.Key );
				var wd = Wrap( kv.Value );
				wd.m_Layer = ws.m_Layer;
				wd.m_Tag = ws.m_Tag;
				if ( ws.m_Ghosts != null )
					foreach ( var g in ws.m_Ghosts )
						if ( g is IGhostComponent gc ) wd.AddGhost( gc.__CloneGhost() );
			}

			// Udon programs: phase 1 = cloning (with remap context), phase 2 = remapping UdonSharp fields.
			var newPrograms = new List<IVrcProgram>();
			VrcCloneContext.Map = map;
			try
			{
				foreach ( var kv in map )
				{
					var srcHosts = new List<VrcUdonHost>( kv.Key.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) );
					var dstHosts = new List<VrcUdonHost>( kv.Value.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) );
					for ( int i = 0; i < srcHosts.Count && i < dstHosts.Count; i++ )
					{
						var sp = srcHosts[i].Program;
						if ( sp == null ) continue;
						IVrcProgram np = null;
						try { np = sp.CloneProgram(); }
						catch ( System.Exception e ) { Debug.LogError( "Instantiate: cannot clone program " + sp.ProgramName + " (" + e.Message + ")" ); }
						if ( np == null ) continue;
						dstHosts[i].CopySettingsFrom( srcHosts[i] );
						dstHosts[i].SetProgram( np );
						newPrograms.Add( np );
					}
				}
				foreach ( var np in newPrograms )
					if ( np is UdonSharpProgram usp ) usp.__RemapAfterClone();
			}
			finally
			{
				VrcCloneContext.Map = null;
			}
			return clone;
		}

		static void BuildMap( Sandbox.GameObject a, Sandbox.GameObject b, Dictionary<Sandbox.GameObject, Sandbox.GameObject> map )
		{
			map[a] = b;
			int n = System.Math.Min( a.Children.Count, b.Children.Count );
			for ( int i = 0; i < n; i++ ) BuildMap( a.Children[i], b.Children[i], map );
		}

		public override string ToString() => name + " (UnityEngine.GameObject)";
	}

	namespace SceneManagement
	{
		public struct Scene
		{
			public string name => VrcWorldRuntime.WorldName ?? "";
			public bool IsValid() => true;
			public bool isLoaded => true;
			public int buildIndex => 0;
		}
	}
}
