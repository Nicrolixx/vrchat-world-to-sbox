namespace VRC2Sbox
{
	/// <summary>
	/// Executable Udon program (Udon VM or UdonSharp adapter), hosted by a <see cref="VrcUdonHost"/>.
	/// Contract from SPEC §7, plus <see cref="CloneProgram"/> (added by agent 2: required for Object.Instantiate).
	/// </summary>
	public interface IVrcProgram
	{
		string ProgramName { get; }
		/// <summary>Called before any event (and again after cloning, on the new host).</summary>
		void Bind( VrcUdonHost host );
		bool HasEvent( string udonEvent );
		/// <summary>args in the order of VrcEvents.Params[udonEvent].</summary>
		void RunEvent( string udonEvent, object[] args );
		object GetVariable( string name );
		void SetVariable( string name, object value );
		bool HasSyncedVariables { get; }
		string SerializeSynced();
		void DeserializeSynced( string payload );
		/// <summary>
		/// Independent copy of the program (including state/variables) for Instantiate. The clone is not bound:
		/// the host calls Bind() afterwards. During the call, <see cref="VrcCloneContext.Remap"/> can be used to
		/// remap references (GameObject/Transform/Component) to the cloned hierarchy.
		/// </summary>
		IVrcProgram CloneProgram();
	}

	/// <summary>Udon/Unity type referenced by name (replaces System.Type in heaps and externs, see SPEC §4).</summary>
	public sealed class TypeRef
	{
		public string Name;
		public TypeRef() { }
		public TypeRef( string name ) { Name = name; }
		public string FullName => Name;
		/// <summary>Short name (after the last '.').</summary>
		public string ShortName
		{
			get
			{
				if ( string.IsNullOrEmpty( Name ) ) return Name;
				int i = Name.LastIndexOf( '.' );
				return i >= 0 ? Name.Substring( i + 1 ) : Name;
			}
		}
		public override string ToString() => Name;
		public override bool Equals( object obj ) => obj is TypeRef t && t.Name == Name;
		public override int GetHashCode() => Name == null ? 0 : Name.GetHashCode();
		public static bool operator ==( TypeRef a, TypeRef b ) => ReferenceEquals( a, b ) || (a is not null && b is not null && a.Name == b.Name);
		public static bool operator !=( TypeRef a, TypeRef b ) => !(a == b);
	}

	/// <summary>Cloning context (Instantiate): remaps a reference from the original to its cloned counterpart.</summary>
	public static class VrcCloneContext
	{
		internal static System.Collections.Generic.Dictionary<Sandbox.GameObject, Sandbox.GameObject> Map;

		public static bool Active => Map != null;

		/// <summary>Returns the remapped value (GameObject/Transform/Component from the source hierarchy → clone; arrays element by element), otherwise the value unchanged.</summary>
		public static object Remap( object value )
		{
			if ( Map == null || value == null ) return value;
			switch ( value )
			{
				case UnityEngine.GameObject go:
					return Map.TryGetValue( go.Native, out var ng ) ? UnityEngine.GameObject.Wrap( ng ) : go;
				case UnityEngine.Transform tr:
					{
						var g = tr.gameObject;
						if ( g is not null && Map.TryGetValue( g.Native, out var nt ) ) return UnityEngine.GameObject.Wrap( nt ).transform;
						return tr;
					}
				case UnityEngine.Component c:
					return UnityEngine.Component.__RemapToClone( c, Map );
				case UnityEngine.GameObject[] garr:
					{
						var r = new UnityEngine.GameObject[garr.Length];
						for ( int i = 0; i < garr.Length; i++ ) r[i] = (UnityEngine.GameObject)Remap( garr[i] );
						return r;
					}
				case UnityEngine.Transform[] tarr:
					{
						var r = new UnityEngine.Transform[tarr.Length];
						for ( int i = 0; i < tarr.Length; i++ ) r[i] = (UnityEngine.Transform)Remap( tarr[i] );
						return r;
					}
				case UnityEngine.Component[] carr:
					{
						var r = (UnityEngine.Component[])carr.Clone();
						for ( int i = 0; i < carr.Length; i++ ) r[i] = Remap( carr[i] ) as UnityEngine.Component ?? carr[i];
						return r;
					}
				case object[] arr: // last: covariance would make typed arrays match
					{
						var r = new object[arr.Length];
						for ( int i = 0; i < arr.Length; i++ ) r[i] = Remap( arr[i] );
						return r;
					}
			}
			return value;
		}
	}
}
