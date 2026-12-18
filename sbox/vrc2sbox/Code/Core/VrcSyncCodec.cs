using System.Collections;
using System.Globalization;
using System.Text.Json.Nodes;

namespace VRC2Sbox
{
	/// <summary>
	/// Text (JSON) encoding of synced variables and network event parameters.
	/// Format: JSON array of tagged values {"t":TAG,"v":…} (subset of SPEC §4).
	/// </summary>
	public static class VrcSyncCodec
	{
		static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

		public static string Encode( object[] values )
		{
			var arr = new JsonArray();
			if ( values != null )
				foreach ( var v in values ) arr.Add( EncodeValue( v ) );
			return arr.ToJsonString();
		}

		public static object[] Decode( string payload )
		{
			if ( string.IsNullOrEmpty( payload ) ) return System.Array.Empty<object>();
			JsonArray arr;
			try { arr = JsonNode.Parse( payload ) as JsonArray; }
			catch ( System.Exception e )
			{
				Log.Warning( "[VRC2Sbox] VrcSyncCodec: invalid payload (" + e.Message + ")" );
				return System.Array.Empty<object>();
			}
			if ( arr == null ) return System.Array.Empty<object>();
			var r = new object[arr.Count];
			for ( int i = 0; i < r.Length; i++ ) r[i] = DecodeValue( arr[i] );
			return r;
		}

		// ---------------- encoding ----------------
		static JsonNode F( float f )
		{
			if ( float.IsNaN( f ) || float.IsInfinity( f ) ) return JsonValue.Create( f.ToString( "R", Inv ) );
			return JsonValue.Create( f );
		}
		static JsonNode D( double f )
		{
			if ( double.IsNaN( f ) || double.IsInfinity( f ) ) return JsonValue.Create( f.ToString( "R", Inv ) );
			return JsonValue.Create( f );
		}
		static JsonObject Tag( string t, JsonNode v )
		{
			var o = new JsonObject { ["t"] = t };
			if ( v != null ) o["v"] = v;
			return o;
		}
		static JsonArray Floats( params float[] fs )
		{
			var a = new JsonArray();
			foreach ( var f in fs ) a.Add( F( f ) );
			return a;
		}

		public static JsonNode EncodeValue( object v )
		{
			switch ( v )
			{
				case null: return Tag( "null", null );
				case bool b: return Tag( "bool", JsonValue.Create( b ) );
				case int i: return Tag( "int", JsonValue.Create( i ) );
				case uint ui: return Tag( "uint", JsonValue.Create( ui ) );
				case long l: return Tag( "long", JsonValue.Create( l ) );
				case ulong ul: return Tag( "ulong", JsonValue.Create( ul ) );
				case short s: return Tag( "short", JsonValue.Create( s ) );
				case ushort us: return Tag( "ushort", JsonValue.Create( us ) );
				case byte by: return Tag( "byte", JsonValue.Create( by ) );
				case sbyte sb: return Tag( "sbyte", JsonValue.Create( sb ) );
				case float f: return Tag( "float", F( f ) );
				case double d: return Tag( "double", D( d ) );
				case char c: return Tag( "char", JsonValue.Create( c.ToString() ) );
				case string str: return Tag( "string", JsonValue.Create( str ) );
				case UnityEngine.Vector2 v2: return Tag( "Vector2", Floats( v2.x, v2.y ) );
				case UnityEngine.Vector3 v3: return Tag( "Vector3", Floats( v3.x, v3.y, v3.z ) );
				case UnityEngine.Vector4 v4: return Tag( "Vector4", Floats( v4.x, v4.y, v4.z, v4.w ) );
				case UnityEngine.Quaternion q: return Tag( "Quaternion", Floats( q.x, q.y, q.z, q.w ) );
				case UnityEngine.Color col: return Tag( "Color", Floats( col.r, col.g, col.b, col.a ) );
				case UnityEngine.Color32 c32:
					{
						var a = new JsonArray { c32.r, c32.g, c32.b, c32.a };
						return Tag( "Color32", a );
					}
				case VRC.SDKBase.VRCUrl url: return Tag( "VRCUrl", JsonValue.Create( url.Get() ) );
				case System.Enum e: return Tag( "int", JsonValue.Create( System.Convert.ToInt32( e, Inv ) ) );
				case IList list:
					{
						var o = new JsonObject { ["t"] = "array", ["elem"] = ElemTag( list ) };
						var a = new JsonArray();
						foreach ( var item in list ) a.Add( EncodeValue( item ) );
						o["v"] = a;
						return o;
					}
			}
			SboxApi.WarnOnce( "sync-type-" + SboxApi.TypeName( v ), "Sync: unsupported type " + SboxApi.TypeName( v ) + " (sent as null)." );
			return Tag( "null", null );
		}

		static string ElemTag( IList list )
		{
			switch ( list )
			{
				case bool[]: return "bool";
				case int[]: return "int";
				case uint[]: return "uint";
				case long[]: return "long";
				case ulong[]: return "ulong";
				case short[]: return "short";
				case ushort[]: return "ushort";
				case byte[]: return "byte";
				case sbyte[]: return "sbyte";
				case float[]: return "float";
				case double[]: return "double";
				case char[]: return "char";
				case string[]: return "string";
				case UnityEngine.Vector2[]: return "Vector2";
				case UnityEngine.Vector3[]: return "Vector3";
				case UnityEngine.Vector4[]: return "Vector4";
				case UnityEngine.Quaternion[]: return "Quaternion";
				case UnityEngine.Color[]: return "Color";
				case UnityEngine.Color32[]: return "Color32";
				case VRC.SDKBase.VRCUrl[]: return "VRCUrl";
			}
			return "object";
		}

		// ---------------- decoding ----------------
		static float RF( JsonNode n )
		{
			if ( n == null ) return 0f;
			var jv = n.AsValue();
			if ( jv.TryGetValue<float>( out var f ) ) return f;
			if ( jv.TryGetValue<double>( out var d ) ) return (float)d;
			if ( jv.TryGetValue<string>( out var s ) && float.TryParse( s, NumberStyles.Float, Inv, out var fs ) ) return fs;
			return 0f;
		}
		static double RD( JsonNode n )
		{
			if ( n == null ) return 0d;
			var jv = n.AsValue();
			if ( jv.TryGetValue<double>( out var d ) ) return d;
			if ( jv.TryGetValue<string>( out var s ) && double.TryParse( s, NumberStyles.Float, Inv, out var ds ) ) return ds;
			return 0d;
		}

		public static object DecodeValue( JsonNode node )
		{
			if ( node is not JsonObject o ) return null;
			string t = o["t"]?.GetValue<string>();
			JsonNode v = o["v"];
			try
			{
				switch ( t )
				{
					case "null": return null;
					case "bool": return v.GetValue<bool>();
					case "int": return v.GetValue<int>();
					case "uint": return v.GetValue<uint>();
					case "long": return v.GetValue<long>();
					case "ulong": return v.GetValue<ulong>();
					case "short": return v.GetValue<short>();
					case "ushort": return v.GetValue<ushort>();
					case "byte": return v.GetValue<byte>();
					case "sbyte": return v.GetValue<sbyte>();
					case "float": return RF( v );
					case "double": return RD( v );
					case "char": { var s = v.GetValue<string>(); return string.IsNullOrEmpty( s ) ? '\0' : s[0]; }
					case "string": return v?.GetValue<string>();
					case "Vector2": { var a = v.AsArray(); return new UnityEngine.Vector2( RF( a[0] ), RF( a[1] ) ); }
					case "Vector3": { var a = v.AsArray(); return new UnityEngine.Vector3( RF( a[0] ), RF( a[1] ), RF( a[2] ) ); }
					case "Vector4": { var a = v.AsArray(); return new UnityEngine.Vector4( RF( a[0] ), RF( a[1] ), RF( a[2] ), RF( a[3] ) ); }
					case "Quaternion": { var a = v.AsArray(); return new UnityEngine.Quaternion( RF( a[0] ), RF( a[1] ), RF( a[2] ), RF( a[3] ) ); }
					case "Color": { var a = v.AsArray(); return new UnityEngine.Color( RF( a[0] ), RF( a[1] ), RF( a[2] ), RF( a[3] ) ); }
					case "Color32":
						{
							var a = v.AsArray();
							return new UnityEngine.Color32( (byte)a[0].GetValue<int>(), (byte)a[1].GetValue<int>(), (byte)a[2].GetValue<int>(), (byte)a[3].GetValue<int>() );
						}
					case "VRCUrl": return new VRC.SDKBase.VRCUrl( v?.GetValue<string>() ?? "" );
					case "array": return DecodeArray( o["elem"]?.GetValue<string>(), v as JsonArray );
				}
			}
			catch ( System.Exception e )
			{
				Log.Warning( "[VRC2Sbox] VrcSyncCodec: unreadable value '" + t + "' (" + e.Message + ")" );
			}
			return null;
		}

		static T[] Arr<T>( JsonArray a )
		{
			var r = new T[a.Count];
			for ( int i = 0; i < r.Length; i++ )
			{
				var x = DecodeValue( a[i] );
				r[i] = x is T tx ? tx : VrcConvert.To<T>( x );
			}
			return r;
		}

		static object DecodeArray( string elem, JsonArray a )
		{
			if ( a == null ) return null;
			switch ( elem )
			{
				case "bool": return Arr<bool>( a );
				case "int": return Arr<int>( a );
				case "uint": return Arr<uint>( a );
				case "long": return Arr<long>( a );
				case "ulong": return Arr<ulong>( a );
				case "short": return Arr<short>( a );
				case "ushort": return Arr<ushort>( a );
				case "byte": return Arr<byte>( a );
				case "sbyte": return Arr<sbyte>( a );
				case "float": return Arr<float>( a );
				case "double": return Arr<double>( a );
				case "char": return Arr<char>( a );
				case "string": return Arr<string>( a );
				case "Vector2": return Arr<UnityEngine.Vector2>( a );
				case "Vector3": return Arr<UnityEngine.Vector3>( a );
				case "Vector4": return Arr<UnityEngine.Vector4>( a );
				case "Quaternion": return Arr<UnityEngine.Quaternion>( a );
				case "Color": return Arr<UnityEngine.Color>( a );
				case "Color32": return Arr<UnityEngine.Color32>( a );
				case "VRCUrl": return Arr<VRC.SDKBase.VRCUrl>( a );
			}
			return Arr<object>( a );
		}
	}
}
