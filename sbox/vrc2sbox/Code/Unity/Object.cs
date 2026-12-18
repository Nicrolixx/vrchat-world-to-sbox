using System.Collections.Generic;
using VRC2Sbox;

namespace UnityEngine
{
	/// <summary>
	/// Base class of the shim's Unity objects. Unity "fake null" semantics: a destroyed object is == null.
	/// </summary>
	public class Object
	{
		static int s_nextInstanceId = 0;
		int m_InstanceID;
		string m_Name;

		protected Object()
		{
			m_InstanceID = --s_nextInstanceId; // negative runtime ids, like Unity
		}

		public int GetInstanceID() => m_InstanceID;
		internal void __NewInstanceId() => m_InstanceID = --s_nextInstanceId;

		public virtual string name
		{
			get => m_Name ?? "";
			set => m_Name = value;
		}

		/// <summary>True as long as the underlying native object exists.</summary>
		public virtual bool __IsAlive => true;

		public HideFlags hideFlags { get; set; }

		public static implicit operator bool( Object exists ) => exists is not null && exists.__IsAlive;

		public static bool operator ==( Object x, Object y ) => CompareBaseObjects( x, y );
		public static bool operator !=( Object x, Object y ) => !CompareBaseObjects( x, y );

		static bool CompareBaseObjects( Object lhs, Object rhs )
		{
			bool lhsNull = lhs is null;
			bool rhsNull = rhs is null;
			if ( lhsNull && rhsNull ) return true;
			if ( rhsNull ) return !lhs.__IsAlive;
			if ( lhsNull ) return !rhs.__IsAlive;
			return ReferenceEquals( lhs, rhs ) || lhs.m_InstanceID == rhs.m_InstanceID;
		}

		public override bool Equals( object other )
		{
			if ( other is Object o ) return CompareBaseObjects( this, o );
			if ( other == null ) return !__IsAlive;
			return false;
		}
		public override int GetHashCode() => m_InstanceID;

		public override string ToString() => name + " (" + SboxApi.TypeName( this ) + ")";

		// ------------------------------------------------------------------
		// Destroy / Instantiate
		// ------------------------------------------------------------------
		public static void Destroy( Object obj ) => Destroy( obj, 0f );
		public static void Destroy( Object obj, float t )
		{
			if ( obj is null || !obj.__IsAlive ) return;
			if ( t > 0f )
			{
				VrcFrameSystem.Schedule( t, () => Destroy( obj, 0f ) );
				return;
			}
			obj.__Destroy();
		}
		public static void DestroyImmediate( Object obj ) => Destroy( obj, 0f );
		public static void DestroyImmediate( Object obj, bool allowDestroyingAssets ) => Destroy( obj, 0f );
		public static void DontDestroyOnLoad( Object target ) { }

		/// <summary>Actual destruction (overridden by GameObject/Component).</summary>
		protected internal virtual void __Destroy()
		{
			SboxApi.WarnOnce( "destroy-" + SboxApi.TypeName( this ), "Destroy is not supported for " + SboxApi.TypeName( this ) );
		}

		public static Object Instantiate( Object original ) => InstantiateCore( original, null, true, null, null );
		public static Object Instantiate( Object original, Vector3 position, Quaternion rotation ) => InstantiateCore( original, null, true, position, rotation );
		public static Object Instantiate( Object original, Vector3 position, Quaternion rotation, Transform parent ) => InstantiateCore( original, parent, true, position, rotation );
		public static Object Instantiate( Object original, Transform parent ) => InstantiateCore( original, parent, false, null, null );
		public static Object Instantiate( Object original, Transform parent, bool instantiateInWorldSpace ) => InstantiateCore( original, parent, instantiateInWorldSpace, null, null );
		public static T Instantiate<T>( T original ) where T : Object => (T)InstantiateCore( original, null, true, null, null );
		public static T Instantiate<T>( T original, Vector3 position, Quaternion rotation ) where T : Object => (T)InstantiateCore( original, null, true, position, rotation );
		public static T Instantiate<T>( T original, Vector3 position, Quaternion rotation, Transform parent ) where T : Object => (T)InstantiateCore( original, parent, true, position, rotation );
		public static T Instantiate<T>( T original, Transform parent ) where T : Object => (T)InstantiateCore( original, parent, false, null, null );
		public static T Instantiate<T>( T original, Transform parent, bool worldPositionStays ) where T : Object => (T)InstantiateCore( original, parent, worldPositionStays, null, null );

		internal static Object InstantiateCore( Object original, Transform parent, bool worldStays, Vector3? position, Quaternion? rotation )
		{
			if ( original is null || !original.__IsAlive )
			{
				Debug.LogError( "The Object you want to instantiate is null." );
				return null;
			}
			if ( original is GameObject go )
				return GameObject.__CloneHierarchy( go, parent, worldStays, position, rotation, out _ );
			if ( original is Component comp )
			{
				var src = comp.gameObject;
				if ( src is null ) return null;
				var clone = GameObject.__CloneHierarchy( src, parent, worldStays, position, rotation, out var map );
				var r = Component.__RemapToClone( comp, map );
				return r ?? (Object)clone;
			}
			return original.__CloneAsset();
		}

		/// <summary>Cloning an asset (Material…); returns the original by default.</summary>
		protected internal virtual Object __CloneAsset()
		{
			SboxApi.WarnOnce( "inst-" + SboxApi.TypeName( this ), "Instantiate is not supported for " + SboxApi.TypeName( this ) + " (original returned)." );
			return this;
		}

		// ------------------------------------------------------------------
		// Lookup
		// ------------------------------------------------------------------
		public static T FindObjectOfType<T>() where T : Object => FindObjectOfType<T>( false );
		public static T FindObjectOfType<T>( bool includeInactive ) where T : Object
		{
			foreach ( var go in GameObject.__AllObjects( includeInactive ) )
			{
				var c = go.GetComponent<T>();
				if ( c != null ) return c;
			}
			return null;
		}
		public static T[] FindObjectsOfType<T>() where T : Object => FindObjectsOfType<T>( false );
		public static T[] FindObjectsOfType<T>( bool includeInactive ) where T : Object
		{
			var list = new List<T>();
			foreach ( var go in GameObject.__AllObjects( includeInactive ) )
				list.AddRange( go.GetComponents<T>() );
			return list.ToArray();
		}
		public static T FindAnyObjectByType<T>() where T : Object => FindObjectOfType<T>( false );
		public static T FindFirstObjectByType<T>() where T : Object => FindObjectOfType<T>( false );

		/// <summary>Clears the wrapper caches (new world load).</summary>
		public static void __ClearCaches()
		{
			GameObject.__ClearCache();
			Component.__ClearCache();
		}
	}

	[System.Flags]
	public enum HideFlags
	{
		None = 0, HideInHierarchy = 1, HideInInspector = 2, DontSaveInEditor = 4, NotEditable = 8,
		DontSaveInBuild = 16, DontUnloadUnusedAsset = 32, DontSave = 52, HideAndDontSave = 61
	}
}
