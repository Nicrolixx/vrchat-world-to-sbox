using System.Collections;
using System.Collections.Generic;
using System.Globalization;

namespace VRC2Sbox
{
	/// <summary>
	/// Runtime value conversions (no reflection): between numeric types, enum ← integer,
	/// arrays element by element, GameObject ↔ Transform/Component, null → default.
	/// </summary>
	public static class VrcConvert
	{
		static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

		public static T To<T>( object v )
		{
			if ( v is T t ) return t;
			if ( v == null ) return default;

			// Enum (a boxed integer can be "unboxed" to an enum with the same underlying type).
			if ( default( T ) is System.Enum )
				return ToEnum<T>( v );

			object r = ConvertKnown( v, typeof( T ) );
			if ( r is T rt ) return rt;

			// Arrays of unlisted types (e.g. MyUdonSharpClass[]).
			if ( v is IList srcList && !(v is string) && default( T ) == null )
			{
				string tn = SboxApi.TypeName( typeof( T ) );
				if ( tn != null && tn.EndsWith( "[]" ) )
				{
					try
					{
						object arr = CreateArrayOf<T>( srcList.Count );
						if ( arr is IList dst )
						{
							for ( int i = 0; i < srcList.Count; i++ )
							{
								try { dst[i] = srcList[i]; }
								catch ( System.Exception ) { /* incompatible element: left null */ }
							}
							return (T)arr;
						}
					}
					catch ( System.Exception e )
					{
						SboxApi.WarnOnce( "conv-arr-" + tn, "VrcConvert: cannot create an array of " + tn + " (" + e.Message + ")" );
					}
				}
			}

			// GameObject → component of type T (UdonSharp field reference to an object).
			if ( v is UnityEngine.GameObject go )
			{
				var c = go.GetComponent<T>();
				if ( c != null ) return c;
			}
			if ( v is UnityEngine.Component comp && !(comp is T) )
			{
				var c = comp.GetComponent<T>();
				if ( c != null ) return c;
			}

			SboxApi.WarnOnce( "conv-" + SboxApi.TypeName( v ) + "-" + SboxApi.TypeName( typeof( T ) ),
				"VrcConvert: cannot convert " + SboxApi.TypeName( v ) + " → " + SboxApi.TypeName( typeof( T ) ) + ", using default value." );
			return default;
		}

		/// <summary>Conversion to a typed TElem[] array (alternative without Array.CreateInstance).</summary>
		public static TElem[] ToArray<TElem>( object v )
		{
			if ( v == null ) return null;
			if ( v is TElem[] direct ) return direct;
			if ( v is IList list && !(v is string) )
			{
				var r = new TElem[list.Count];
				for ( int i = 0; i < r.Length; i++ ) r[i] = To<TElem>( list[i] );
				return r;
			}
			return null;
		}

		static object CreateArrayOf<T>( int n ) => SboxApi.CreateArrayOfType( typeof( T ), n );

		static T ToEnum<T>( object v )
		{
			long l;
			try { l = System.Convert.ToInt64( v is System.Enum ? (object)System.Convert.ToInt64( v, Inv ) : v, Inv ); }
			catch ( System.Exception ) { return default; }
			try { return (T)(object)(int)l; } catch ( System.InvalidCastException ) { }
			try { return (T)(object)(byte)l; } catch ( System.InvalidCastException ) { }
			try { return (T)(object)(short)l; } catch ( System.InvalidCastException ) { }
			try { return (T)(object)(long)l; } catch ( System.InvalidCastException ) { }
			try { return (T)(object)(uint)l; } catch ( System.InvalidCastException ) { }
			try { return (T)(object)(ushort)l; } catch ( System.InvalidCastException ) { }
			try { return (T)(object)(sbyte)l; } catch ( System.InvalidCastException ) { }
			try { return (T)(object)(ulong)l; } catch ( System.InvalidCastException ) { }
			return default;
		}

		static bool IsNumeric( object v ) => v is int || v is float || v is double || v is long || v is uint || v is ulong
			|| v is short || v is ushort || v is byte || v is sbyte || v is decimal || v is bool || v is char || v is System.Enum;

		static object ConvertKnown( object v, System.Type t )
		{
			try
			{
				if ( t == typeof( object ) ) return v;
				if ( t == typeof( string ) ) return v is string s0 ? s0 : (v is UnityEngine.Object uo && uo == null ? null : v.ToString());
				if ( t == typeof( bool ) ) return IsNumeric( v ) || v is string ? System.Convert.ToBoolean( v, Inv ) : (object)null;
				if ( t == typeof( char ) )
				{
					if ( v is string cs ) return cs.Length > 0 ? cs[0] : '\0';
					return IsNumeric( v ) ? System.Convert.ToChar( System.Convert.ToInt32( v, Inv ) ) : (object)null;
				}
				if ( IsNumeric( v ) || v is string )
				{
					if ( v is System.Enum ) v = System.Convert.ToInt64( v, Inv );
					if ( v is char ch ) v = (int)ch;
					if ( t == typeof( int ) ) return System.Convert.ToInt32( v, Inv );
					if ( t == typeof( float ) ) return System.Convert.ToSingle( v, Inv );
					if ( t == typeof( double ) ) return System.Convert.ToDouble( v, Inv );
					if ( t == typeof( long ) ) return System.Convert.ToInt64( v, Inv );
					if ( t == typeof( uint ) ) return System.Convert.ToUInt32( v, Inv );
					if ( t == typeof( ulong ) ) return System.Convert.ToUInt64( v, Inv );
					if ( t == typeof( short ) ) return System.Convert.ToInt16( v, Inv );
					if ( t == typeof( ushort ) ) return System.Convert.ToUInt16( v, Inv );
					if ( t == typeof( byte ) ) return System.Convert.ToByte( v, Inv );
					if ( t == typeof( sbyte ) ) return System.Convert.ToSByte( v, Inv );
					if ( t == typeof( decimal ) ) return System.Convert.ToDecimal( v, Inv );
					if ( t == typeof( UnityEngine.LayerMask ) ) return (UnityEngine.LayerMask)System.Convert.ToInt32( v, Inv );
				}
				if ( t == typeof( UnityEngine.LayerMask ) && v is UnityEngine.LayerMask lm ) return lm;
				if ( t == typeof( int ) && v is UnityEngine.LayerMask lm2 ) return lm2.value;

				if ( t == typeof( UnityEngine.Vector3 ) )
				{
					if ( v is UnityEngine.Vector2 a ) return (UnityEngine.Vector3)a;
					if ( v is UnityEngine.Vector4 b ) return (UnityEngine.Vector3)b;
					if ( v is UnityEngine.Vector3Int c ) return (UnityEngine.Vector3)c;
				}
				if ( t == typeof( UnityEngine.Vector2 ) )
				{
					if ( v is UnityEngine.Vector3 a ) return (UnityEngine.Vector2)a;
					if ( v is UnityEngine.Vector4 b ) return (UnityEngine.Vector2)b;
					if ( v is UnityEngine.Vector2Int c ) return (UnityEngine.Vector2)c;
				}
				if ( t == typeof( UnityEngine.Vector4 ) )
				{
					if ( v is UnityEngine.Vector3 a ) return (UnityEngine.Vector4)a;
					if ( v is UnityEngine.Vector2 b ) return (UnityEngine.Vector4)b;
					if ( v is UnityEngine.Color c ) return (UnityEngine.Vector4)c;
					if ( v is UnityEngine.Quaternion q ) return new UnityEngine.Vector4( q.x, q.y, q.z, q.w );
				}
				if ( t == typeof( UnityEngine.Quaternion ) && v is UnityEngine.Vector4 qv ) return new UnityEngine.Quaternion( qv.x, qv.y, qv.z, qv.w );
				if ( t == typeof( UnityEngine.Color ) )
				{
					if ( v is UnityEngine.Color32 c32 ) return (UnityEngine.Color)c32;
					if ( v is UnityEngine.Vector4 cv ) return (UnityEngine.Color)cv;
				}
				if ( t == typeof( UnityEngine.Color32 ) && v is UnityEngine.Color cc ) return (UnityEngine.Color32)cc;

				if ( t == typeof( UnityEngine.GameObject ) && v is UnityEngine.Component cmp ) return cmp.gameObject;
				if ( t == typeof( UnityEngine.Transform ) )
				{
					if ( v is UnityEngine.GameObject g ) return g.transform;
					if ( v is UnityEngine.Component c2 ) return c2.transform;
				}
				if ( t == typeof( VRC.SDKBase.VRCUrl ) && v is string us ) return new VRC.SDKBase.VRCUrl( us );
				if ( t == typeof( TypeRef ) && v is string ts ) return new TypeRef( ts );

				// Arrays of known types
				if ( v is IList list && !(v is string) )
				{
					if ( t == typeof( object[] ) ) return CopyList<object>( list );
					if ( t == typeof( int[] ) ) return CopyList<int>( list );
					if ( t == typeof( float[] ) ) return CopyList<float>( list );
					if ( t == typeof( bool[] ) ) return CopyList<bool>( list );
					if ( t == typeof( string[] ) ) return CopyList<string>( list );
					if ( t == typeof( double[] ) ) return CopyList<double>( list );
					if ( t == typeof( long[] ) ) return CopyList<long>( list );
					if ( t == typeof( uint[] ) ) return CopyList<uint>( list );
					if ( t == typeof( ulong[] ) ) return CopyList<ulong>( list );
					if ( t == typeof( short[] ) ) return CopyList<short>( list );
					if ( t == typeof( ushort[] ) ) return CopyList<ushort>( list );
					if ( t == typeof( byte[] ) ) return CopyList<byte>( list );
					if ( t == typeof( sbyte[] ) ) return CopyList<sbyte>( list );
					if ( t == typeof( char[] ) ) return CopyList<char>( list );
					if ( t == typeof( UnityEngine.Vector2[] ) ) return CopyList<UnityEngine.Vector2>( list );
					if ( t == typeof( UnityEngine.Vector3[] ) ) return CopyList<UnityEngine.Vector3>( list );
					if ( t == typeof( UnityEngine.Vector4[] ) ) return CopyList<UnityEngine.Vector4>( list );
					if ( t == typeof( UnityEngine.Quaternion[] ) ) return CopyList<UnityEngine.Quaternion>( list );
					if ( t == typeof( UnityEngine.Color[] ) ) return CopyList<UnityEngine.Color>( list );
					if ( t == typeof( UnityEngine.Color32[] ) ) return CopyList<UnityEngine.Color32>( list );
					if ( t == typeof( UnityEngine.GameObject[] ) ) return CopyList<UnityEngine.GameObject>( list );
					if ( t == typeof( UnityEngine.Transform[] ) ) return CopyList<UnityEngine.Transform>( list );
					if ( t == typeof( UnityEngine.Component[] ) ) return CopyList<UnityEngine.Component>( list );
					if ( t == typeof( UnityEngine.Collider[] ) ) return CopyList<UnityEngine.Collider>( list );
					if ( t == typeof( UnityEngine.Rigidbody[] ) ) return CopyList<UnityEngine.Rigidbody>( list );
					if ( t == typeof( UnityEngine.Renderer[] ) ) return CopyList<UnityEngine.Renderer>( list );
					if ( t == typeof( UnityEngine.MeshRenderer[] ) ) return CopyList<UnityEngine.MeshRenderer>( list );
					if ( t == typeof( UnityEngine.Material[] ) ) return CopyList<UnityEngine.Material>( list );
					if ( t == typeof( UnityEngine.AudioSource[] ) ) return CopyList<UnityEngine.AudioSource>( list );
					if ( t == typeof( UnityEngine.AudioClip[] ) ) return CopyList<UnityEngine.AudioClip>( list );
					if ( t == typeof( UnityEngine.Light[] ) ) return CopyList<UnityEngine.Light>( list );
					if ( t == typeof( UnityEngine.Texture[] ) ) return CopyList<UnityEngine.Texture>( list );
					if ( t == typeof( UnityEngine.Animator[] ) ) return CopyList<UnityEngine.Animator>( list );
					if ( t == typeof( VRC.Udon.UdonBehaviour[] ) ) return CopyList<VRC.Udon.UdonBehaviour>( list );
					if ( t == typeof( UdonSharp.UdonSharpBehaviour[] ) ) return CopyList<UdonSharp.UdonSharpBehaviour>( list );
					if ( t == typeof( VRC.SDKBase.VRCPlayerApi[] ) ) return CopyList<VRC.SDKBase.VRCPlayerApi>( list );
					if ( t == typeof( VRC.SDKBase.VRCUrl[] ) ) return CopyList<VRC.SDKBase.VRCUrl>( list );
				}
			}
			catch ( System.Exception e )
			{
				SboxApi.WarnOnce( "conv-ex-" + SboxApi.TypeName( v ) + "-" + SboxApi.TypeName( t ), "VrcConvert: " + e.Message );
			}
			return null;
		}

		static TElem[] CopyList<TElem>( IList list )
		{
			var r = new TElem[list.Count];
			for ( int i = 0; i < r.Length; i++ ) r[i] = To<TElem>( list[i] );
			return r;
		}

		// ------------------------------------------------------------------
		// Conversion by full .NET type name (Udon heap, SPEC §4/§5).
		// ------------------------------------------------------------------
		public static object ToType( object v, string fullTypeName )
		{
			if ( string.IsNullOrEmpty( fullTypeName ) ) return v;
			if ( fullTypeName.EndsWith( "[]" ) )
			{
				if ( v == null ) return null;
				string elem = fullTypeName.Substring( 0, fullTypeName.Length - 2 );
				if ( v is IList list && !(v is string) ) return ConvertArrayByName( list, elem );
				return v;
			}
			if ( v == null ) return DefaultFor( fullTypeName );
			switch ( fullTypeName )
			{
				case "System.Object": return v;
				case "System.Boolean": return To<bool>( v );
				case "System.Int32": return To<int>( v );
				case "System.UInt32": return To<uint>( v );
				case "System.Int64": return To<long>( v );
				case "System.UInt64": return To<ulong>( v );
				case "System.Int16": return To<short>( v );
				case "System.UInt16": return To<ushort>( v );
				case "System.Byte": return To<byte>( v );
				case "System.SByte": return To<sbyte>( v );
				case "System.Single": return To<float>( v );
				case "System.Double": return To<double>( v );
				case "System.Decimal": return To<decimal>( v );
				case "System.Char": return To<char>( v );
				case "System.String": return To<string>( v );
				case "UnityEngine.Vector2": return To<UnityEngine.Vector2>( v );
				case "UnityEngine.Vector3": return To<UnityEngine.Vector3>( v );
				case "UnityEngine.Vector4": return To<UnityEngine.Vector4>( v );
				case "UnityEngine.Quaternion": return To<UnityEngine.Quaternion>( v );
				case "UnityEngine.Color": return To<UnityEngine.Color>( v );
				case "UnityEngine.Color32": return To<UnityEngine.Color32>( v );
				case "UnityEngine.LayerMask": return To<UnityEngine.LayerMask>( v );
				case "UnityEngine.GameObject": return To<UnityEngine.GameObject>( v );
				case "UnityEngine.Transform": return To<UnityEngine.Transform>( v );
				case "VRC.SDKBase.VRCUrl": return To<VRC.SDKBase.VRCUrl>( v );
				case "System.Type": return v is string s ? new TypeRef( s ) : v;
			}
			return v;
		}

		/// <summary>Default value of a type by name (known structs; null otherwise).</summary>
		public static object DefaultFor( string fullTypeName )
		{
			switch ( fullTypeName )
			{
				case "System.Boolean": return false;
				case "System.Int32": return 0;
				case "System.UInt32": return 0u;
				case "System.Int64": return 0L;
				case "System.UInt64": return 0UL;
				case "System.Int16": return (short)0;
				case "System.UInt16": return (ushort)0;
				case "System.Byte": return (byte)0;
				case "System.SByte": return (sbyte)0;
				case "System.Single": return 0f;
				case "System.Double": return 0d;
				case "System.Decimal": return 0m;
				case "System.Char": return '\0';
				case "UnityEngine.Vector2": return UnityEngine.Vector2.zero;
				case "UnityEngine.Vector3": return UnityEngine.Vector3.zero;
				case "UnityEngine.Vector4": return UnityEngine.Vector4.zero;
				case "UnityEngine.Quaternion": return new UnityEngine.Quaternion( 0, 0, 0, 0 );
				case "UnityEngine.Color": return new UnityEngine.Color( 0, 0, 0, 0 );
				case "UnityEngine.Color32": return new UnityEngine.Color32( 0, 0, 0, 0 );
				case "UnityEngine.LayerMask": return (UnityEngine.LayerMask)0;
				case "UnityEngine.Vector2Int": return UnityEngine.Vector2Int.zero;
				case "UnityEngine.Vector3Int": return UnityEngine.Vector3Int.zero;
			}
			return null;
		}

		static object ConvertArrayByName( IList list, string elem )
		{
			switch ( elem )
			{
				case "System.Object": return CopyList<object>( list );
				case "System.Boolean": return CopyList<bool>( list );
				case "System.Int32": return CopyList<int>( list );
				case "System.UInt32": return CopyList<uint>( list );
				case "System.Int64": return CopyList<long>( list );
				case "System.UInt64": return CopyList<ulong>( list );
				case "System.Int16": return CopyList<short>( list );
				case "System.UInt16": return CopyList<ushort>( list );
				case "System.Byte": return CopyList<byte>( list );
				case "System.SByte": return CopyList<sbyte>( list );
				case "System.Single": return CopyList<float>( list );
				case "System.Double": return CopyList<double>( list );
				case "System.Char": return CopyList<char>( list );
				case "System.String": return CopyList<string>( list );
				case "UnityEngine.Vector2": return CopyList<UnityEngine.Vector2>( list );
				case "UnityEngine.Vector3": return CopyList<UnityEngine.Vector3>( list );
				case "UnityEngine.Vector4": return CopyList<UnityEngine.Vector4>( list );
				case "UnityEngine.Quaternion": return CopyList<UnityEngine.Quaternion>( list );
				case "UnityEngine.Color": return CopyList<UnityEngine.Color>( list );
				case "UnityEngine.Color32": return CopyList<UnityEngine.Color32>( list );
				case "UnityEngine.GameObject": return CopyList<UnityEngine.GameObject>( list );
				case "UnityEngine.Transform": return CopyList<UnityEngine.Transform>( list );
				case "UnityEngine.Component": return CopyList<UnityEngine.Component>( list );
				case "UnityEngine.Collider": return CopyList<UnityEngine.Collider>( list );
				case "UnityEngine.Rigidbody": return CopyList<UnityEngine.Rigidbody>( list );
				case "UnityEngine.Renderer": return CopyList<UnityEngine.Renderer>( list );
				case "UnityEngine.MeshRenderer": return CopyList<UnityEngine.MeshRenderer>( list );
				case "UnityEngine.Material": return CopyList<UnityEngine.Material>( list );
				case "UnityEngine.AudioSource": return CopyList<UnityEngine.AudioSource>( list );
				case "UnityEngine.AudioClip": return CopyList<UnityEngine.AudioClip>( list );
				case "UnityEngine.Light": return CopyList<UnityEngine.Light>( list );
				case "UnityEngine.Texture": return CopyList<UnityEngine.Texture>( list );
				case "UnityEngine.Animator": return CopyList<UnityEngine.Animator>( list );
				case "VRC.Udon.UdonBehaviour": return CopyList<VRC.Udon.UdonBehaviour>( list );
				case "VRC.SDKBase.VRCPlayerApi": return CopyList<VRC.SDKBase.VRCPlayerApi>( list );
				case "VRC.SDKBase.VRCUrl": return CopyList<VRC.SDKBase.VRCUrl>( list );
			}
			// Unknown type: keep the array as is if already typed, otherwise object[].
			if ( list is object[] oa ) return oa;
			return CopyList<object>( list );
		}
	}
}
