using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace VRC2Sbox.Udon;

/// <summary>Marker for a <c>self</c> value not yet bound to its owner (substituted at <c>Bind(host)</c>).</summary>
public sealed class UdonSelfRef
{
	public readonly string Kind; // "GameObject" | "Transform" | "UdonBehaviour"
	public UdonSelfRef( string kind ) { Kind = kind ?? "GameObject"; }
	public override string ToString() => "self(" + Kind + ")";
}

/// <summary>
/// Decoding context for VALUEs (§4). References (exported object ids) are resolved through
/// <see cref="ResolveObject"/> / <see cref="ResolveComponent"/>: the loader only decodes once
/// all objects and components have been created (deferred resolution).
/// </summary>
public sealed class UdonDecodeContext
{
	/// <summary>Export id → s&amp;box GameObject. Default: <see cref="VrcWorldRuntime.Objects"/>.</summary>
	public Func<int, Sandbox.GameObject> ResolveObject;

	/// <summary>(id, component index, ctype) → shim wrapper. May be null (fallback: GetComponent by type).</summary>
	public Func<int, int, string, object> ResolveComponent;

	/// <summary>Owning host for <c>self</c> values; null ⇒ a <see cref="UdonSelfRef"/> is produced.</summary>
	public VrcUdonHost Host;

	/// <summary>Text for messages (e.g. "Door/UdonBehaviour").</summary>
	public string Where = "";

	public UdonDecodeContext()
	{
		ResolveObject = id => VrcWorldRuntime.Objects != null && VrcWorldRuntime.Objects.TryGetValue( id, out var go ) ? go : null;
	}
}

/// <summary>Decoder from encoded values (§4) to the shim's runtime types.</summary>
public static class UdonValueDecoder
{
	static readonly HashSet<string> _warned = new();

	static void WarnOnce( string key, string msg )
	{
		if ( _warned.Add( key ) ) Log.Warning( "[VRC2Sbox] " + msg );
	}

	/// <summary>Decodes a VALUE. Never throws: errors are logged and yield null.</summary>
	public static object Decode( JsonNode value, UdonDecodeContext ctx )
	{
		try { return DecodeInner( value, ctx ?? new UdonDecodeContext() ); }
		catch ( Exception e )
		{
			Log.Warning( $"[VRC2Sbox] Unreadable value ({ctx?.Where}): {e.Message} — {Trim( value?.ToJsonString() )}" );
			return null;
		}
	}

	/// <summary>Decodes, then converts to the expected .NET type (e.g. the declared type of the heap slot).</summary>
	public static object Decode( JsonNode value, string expectedNetType, UdonDecodeContext ctx )
	{
		var v = Decode( value, ctx );
		if ( v == null || v is UdonSelfRef || expectedNetType == null ) return v;
		return UdonTypes.CoerceTo( v, expectedNetType );
	}

	static string Trim( string s ) => s == null ? "null" : (s.Length > 160 ? s.Substring( 0, 160 ) + "…" : s);

	static object DecodeInner( JsonNode node, UdonDecodeContext ctx )
	{
		if ( node == null ) return null;
		if ( node is not JsonObject o )
		{
			// Leniency: raw JSON value (not compliant with §4)
			if ( node is JsonValue jv )
			{
				if ( jv.TryGetValue<bool>( out var b ) ) return b;
				if ( jv.TryGetValue<string>( out var s ) ) return s;
				if ( jv.TryGetValue<int>( out var i ) ) return i;
				if ( jv.TryGetValue<double>( out var d ) ) return (float)d;
			}
			return null;
		}

		var t = (string)o["t"];
		var v = o["v"];
		switch ( t )
		{
			case null:
			case "null": return null;
			case "bool": return v != null && v.GetValue<bool>();
			case "int": return Num<int>( v );
			case "uint": return Num<uint>( v );
			case "long": return Num<long>( v );
			case "ulong": return Num<ulong>( v );
			case "short": return Num<short>( v );
			case "ushort": return Num<ushort>( v );
			case "byte": return Num<byte>( v );
			case "sbyte": return Num<sbyte>( v );
			case "float": return NumF( v );
			case "double": return NumD( v );
			case "char": { var s = v == null ? "" : (string)v; return s.Length > 0 ? s[0] : '\0'; }
			case "string": return v == null ? null : (string)v;

			case "Vector2": { var a = Floats( v, 2 ); return new UnityEngine.Vector2( a[0], a[1] ); }
			case "Vector3": { var a = Floats( v, 3 ); return new UnityEngine.Vector3( a[0], a[1], a[2] ); }
			case "Vector4": { var a = Floats( v, 4 ); return new UnityEngine.Vector4( a[0], a[1], a[2], a[3] ); }
			case "Quaternion": { var a = Floats( v, 4, 1f ); return new UnityEngine.Quaternion( a[0], a[1], a[2], a[3] ); }
			case "Color": { var a = Floats( v, 4, 1f ); return new UnityEngine.Color( a[0], a[1], a[2], a[3] ); }
			case "Color32":
			{
				var a = Floats( v, 4, 255f );
				return new UnityEngine.Color32( ClampByte( a[0] ), ClampByte( a[1] ), ClampByte( a[2] ), ClampByte( a[3] ) );
			}
			case "LayerMask":
			{
				UnityEngine.LayerMask m = Num<int>( v ); // implicit int → LayerMask conversion (Unity API)
				return m;
			}
			case "enum": return Num<int>( v );

			case "GameObject":
			{
				var go = ctx.ResolveObject?.Invoke( Id( o ) );
				return go == null ? null : UdonInterop.WrapGameObject( go );
			}
			case "Transform":
			{
				var go = ctx.ResolveObject?.Invoke( Id( o ) );
				return go == null ? null : UdonInterop.WrapGameObject( go )?.transform;
			}
			case "Component":
			{
				int id = Id( o );
				int index = o["index"] != null ? o["index"].GetValue<int>() : -1;
				var ctype = (string)o["ctype"];
				object c = ctx.ResolveComponent?.Invoke( id, index, ctype );
				if ( c != null ) return c;
				var go = ctx.ResolveObject?.Invoke( id );
				if ( go == null ) return null;
				c = UdonInterop.GetComponentByTypeName( UdonInterop.WrapGameObject( go ), ctype );
				if ( c == null ) WarnOnce( "comp:" + id + ":" + index, $"Component not found: object {id}, index {index}, type {ctype} ({ctx.Where})" );
				return c;
			}
			case "self":
			{
				var kind = (string)o["kind"] ?? "GameObject";
				if ( ctx.Host == null ) return new UdonSelfRef( kind );
				return UdonInterop.ResolveSelf( ctx.Host, kind );
			}
			case "Type": return new VRC2Sbox.TypeRef { Name = v == null ? "System.Object" : (string)v };
			case "asset": return UdonInterop.LoadAsset( (string)o["kind"], (string)o["path"] );
			case "VRCUrl": return new VRC.SDKBase.VRCUrl( v == null ? "" : (string)v );

			case "array":
			{
				var elem = (string)o["elem"] ?? "System.Object";
				var items = v as JsonArray;
				int n = items?.Count ?? 0;
				var arr = UdonTypes.NewArray( elem, n );
				for ( int i = 0; i < n; i++ )
				{
					var item = DecodeInner( items[i], ctx );
					if ( item is UdonSelfRef ) item = null; // self inside an array: not supported (rare)
					UdonTypes.SetArrayElement( arr, i, item );
				}
				return arr;
			}

			case "unsupported":
				WarnOnce( "unsup:" + (string)o["type"], $"Value of unsupported type: {(string)o["type"]} ({ctx.Where}) → null" );
				return null;

			default:
				WarnOnce( "tag:" + t, $"Unknown value tag '{t}' ({ctx.Where}) → null" );
				return null;
		}
	}

	static int Id( JsonObject o ) => o["id"] != null ? o["id"].GetValue<int>() : -1;

	static T Num<T>( JsonNode v )
	{
		if ( v == null ) return default;
		var jv = v.AsValue();
		if ( jv.TryGetValue<T>( out var r ) ) return r;
		// Fallback: number written in another form (e.g. 1.0 for an int, string)
		if ( jv.TryGetValue<double>( out var d ) ) return VrcConvert.To<T>( d );
		if ( jv.TryGetValue<string>( out var s ) ) return VrcConvert.To<T>( s );
		return default;
	}

	static float NumF( JsonNode v )
	{
		if ( v == null ) return 0f;
		var jv = v.AsValue();
		if ( jv.TryGetValue<float>( out var f ) ) return f;
		if ( jv.TryGetValue<string>( out var s ) ) return ParseSpecial( s );
		return 0f;
	}

	static double NumD( JsonNode v )
	{
		if ( v == null ) return 0d;
		var jv = v.AsValue();
		if ( jv.TryGetValue<double>( out var d ) ) return d;
		if ( jv.TryGetValue<string>( out var s ) ) return ParseSpecial( s );
		return 0d;
	}

	/// <summary>Values that cannot be represented in JSON ("NaN", "Infinity", "-Infinity").</summary>
	static float ParseSpecial( string s ) => s switch
	{
		"NaN" => float.NaN,
		"Infinity" or "+Infinity" or "∞" => float.PositiveInfinity,
		"-Infinity" or "-∞" => float.NegativeInfinity,
		_ => float.TryParse( s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f ) ? f : 0f,
	};

	static float[] Floats( JsonNode v, int n, float lastDefault = 0f )
	{
		var r = new float[n];
		if ( n > 0 ) r[n - 1] = lastDefault;
		if ( v is JsonArray a )
		{
			for ( int i = 0; i < n && i < a.Count; i++ )
				r[i] = NumF( a[i] );
		}
		return r;
	}

	static byte ClampByte( float f ) => (byte)Math.Clamp( (int)MathF.Round( f ), 0, 255 );
}
