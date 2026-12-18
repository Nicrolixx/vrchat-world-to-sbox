using System;
using System.Collections.Generic;

namespace VRC2Sbox.Udon;

/// <summary>
/// Parsed Udon extern signature: <c>&lt;Type&gt;.__&lt;method&gt;__&lt;P1&gt;_&lt;P2&gt;__&lt;Ret&gt;</c>.
/// E.g. <c>UnityEngineTransform.__get_position__UnityEngineVector3</c>,
/// <c>SystemInt32.__op_Addition__SystemInt32_SystemInt32__SystemInt32</c>.
/// </summary>
public sealed class UdonExternSignature
{
	public string Full;
	public string TypeName;      // "UnityEngineTransform"
	public string Method;        // "get_position", "op_Addition", "ctor"
	public string[] Params;      // ["SystemInt32","SystemInt32"] (Udon types)
	public string Return;        // "SystemVoid" if absent
	public bool Valid;

	public bool IsVoid => Return == "SystemVoid";
	public bool IsGeneric => Return == "T" || Return == "TArray" || Array.IndexOf( Params, "T" ) >= 0 || Array.IndexOf( Params, "TArray" ) >= 0;
	public bool IsCtor => Method == "ctor";
	public bool IsOperator => Method.StartsWith( "op_", StringComparison.Ordinal );
	public bool IsGetter => Method.StartsWith( "get_", StringComparison.Ordinal );
	public bool IsSetter => Method.StartsWith( "set_", StringComparison.Ordinal );
	public bool IsArrayType => TypeName.EndsWith( "Array", StringComparison.Ordinal );
	public string ArrayElementType => IsArrayType ? TypeName.Substring( 0, TypeName.Length - 5 ) : null;

	static readonly Dictionary<string, UdonExternSignature> _cache = new( StringComparer.Ordinal );

	/// <summary>Parses (with caching). Never throws: <see cref="Valid"/> = false if the shape is unexpected.</summary>
	public static UdonExternSignature Parse( string sig )
	{
		if ( sig == null ) sig = "";
		if ( _cache.TryGetValue( sig, out var cached ) ) return cached;
		var r = new UdonExternSignature { Full = sig, TypeName = "", Method = "", Params = Array.Empty<string>(), Return = "SystemVoid" };
		_cache[sig] = r;

		int dot = sig.IndexOf( ".__", StringComparison.Ordinal );
		if ( dot <= 0 ) return r;
		r.TypeName = sig.Substring( 0, dot );
		var rest = sig.Substring( dot + 3 ); // after ".__"

		// rest = method [__ params] __ ret   (the method name does not contain "__")
		var parts = rest.Split( new[] { "__" }, StringSplitOptions.None );
		if ( parts.Length < 2 ) { r.Method = rest; return r; }
		r.Method = parts[0];
		if ( parts.Length == 2 )
		{
			r.Return = parts[1];
		}
		else
		{
			// The parameter segment may itself have been split if a type contained "__" (rare): rejoin it.
			var ps = string.Join( "__", parts, 1, parts.Length - 2 );
			r.Params = SplitParams( ps );
			r.Return = parts[parts.Length - 1];
		}
		if ( string.IsNullOrEmpty( r.Return ) ) r.Return = "SystemVoid";
		r.Valid = true;
		return r;
	}

	/// <summary>
	/// Splits "P1_P2_P3". Udon names normally have no '_', except the legacy VRChat types
	/// "VRC_xxx" (VRCSDKBaseVRC_Pickup, VRC_SceneDescriptor…): a token ending in "VRC" is rejoined with the next one.
	/// </summary>
	static string[] SplitParams( string ps )
	{
		if ( string.IsNullOrEmpty( ps ) ) return Array.Empty<string>();
		var raw = ps.Split( '_' );
		var list = new List<string>( raw.Length );
		for ( int i = 0; i < raw.Length; i++ )
		{
			var tok = raw[i];
			while ( tok.EndsWith( "VRC", StringComparison.Ordinal ) && i + 1 < raw.Length )
				tok = tok + "_" + raw[++i];
			if ( tok.Length > 0 ) list.Add( tok );
		}
		return list.ToArray();
	}

	/// <summary>Arity for an instance or static call (instance + params + return).</summary>
	public int ArityFor( bool isStatic ) => (isStatic ? 0 : 1) + Params.Length + (IsVoid ? 0 : 1);

	/// <summary>Builds a signature from its parts.</summary>
	public static string Build( string type, string method, string ret, params string[] ps )
	{
		if ( ps == null || ps.Length == 0 ) return type + ".__" + method + "__" + ret;
		return type + ".__" + method + "__" + string.Join( "_", ps ) + "__" + ret;
	}

	/// <summary>Same signature with another declaring type (used to walk up the hierarchy).</summary>
	public string WithType( string newType )
	{
		int dot = Full.IndexOf( ".__", StringComparison.Ordinal );
		return dot < 0 ? Full : newType + Full.Substring( dot );
	}

	public override string ToString() => Full;
}
