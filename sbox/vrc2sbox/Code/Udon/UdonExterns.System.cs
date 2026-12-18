using System;
using System.Text;

namespace VRC2Sbox.Udon;

// System : String, Object, Type, Math, DateTime, TimeSpan, StringBuilder
public static partial class UdonExterns
{
	static void RegisterSystem()
	{
		RegisterString();
		RegisterObjectAndType();
		RegisterMath();
		RegisterDateTime();
	}

	static string S( object o ) => UdonNum.ToStr( o );

	static void RegisterString()
	{
		const string T = Str;
		// Concat
		F<string, string, string>( T, "Concat", Str, Str, Str, string.Concat );
		F<string, string, string, string>( T, "Concat", Str, Str, Str, Str, string.Concat );
		F<string, string, string, string, string>( T, "Concat", Str, Str, Str, Str, Str, string.Concat );
		Reg( Sig( T, "Concat", Str, Obj ), 2, ( vm, a ) => vm.Set( a[1], S( vm[a[0]] ) ) );
		Reg( Sig( T, "Concat", Str, Obj, Obj ), 3, ( vm, a ) => vm.Set( a[2], S( vm[a[0]] ) + S( vm[a[1]] ) ) );
		Reg( Sig( T, "Concat", Str, Obj, Obj, Obj ), 4, ( vm, a ) => vm.Set( a[3], S( vm[a[0]] ) + S( vm[a[1]] ) + S( vm[a[2]] ) ) );
		Reg( Sig( T, "Concat", Str, Obj, Obj, Obj, Obj ), 5, ( vm, a ) => vm.Set( a[4], S( vm[a[0]] ) + S( vm[a[1]] ) + S( vm[a[2]] ) + S( vm[a[3]] ) ) );
		Reg( Sig( T, "Concat", Str, ObjArr ), 2, ( vm, a ) => vm.Set( a[1], ConcatArray( vm[a[0]] as Array ) ) );
		Reg( Sig( T, "Concat", Str, StrArr ), 2, ( vm, a ) => vm.Set( a[1], ConcatArray( vm[a[0]] as Array ) ) );
		// Format
		Reg( Sig( T, "Format", Str, Str, Obj ), 3, ( vm, a ) => vm.Set( a[2], Fmt( vm.GetString( a[0] ), vm[a[1]] ) ) );
		Reg( Sig( T, "Format", Str, Str, Obj, Obj ), 4, ( vm, a ) => vm.Set( a[3], Fmt( vm.GetString( a[0] ), vm[a[1]], vm[a[2]] ) ) );
		Reg( Sig( T, "Format", Str, Str, Obj, Obj, Obj ), 5, ( vm, a ) => vm.Set( a[4], Fmt( vm.GetString( a[0] ), vm[a[1]], vm[a[2]], vm[a[3]] ) ) );
		Reg( Sig( T, "Format", Str, Str, ObjArr ), 3, ( vm, a ) => vm.Set( a[2], Fmt( vm.GetString( a[0] ), ToObjArray( vm[a[1]] ) ) ) );
		// Comparisons
		F<string, string, bool>( T, "op_Equality", Str, Str, Bool, ( x, y ) => x == y );
		F<string, string, bool>( T, "op_Inequality", Str, Str, Bool, ( x, y ) => x != y );
		F<string, string, string>( T, "op_Addition", Str, Str, Str, ( x, y ) => x + y );
		F<string, string, int>( T, "Compare", Str, Str, Int, ( x, y ) => string.Compare( x, y, StringComparison.CurrentCulture ) );
		F<string, string, bool, int>( T, "Compare", Str, Str, Bool, Int, ( x, y, ic ) => string.Compare( x, y, ic ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal ) );
		F<string, string, int>( T, "CompareOrdinal", Str, Str, Int, string.CompareOrdinal );
		F<string, string, bool>( T, "Equals", Str, Str, Bool, ( x, y ) => string.Equals( x, y ) );
		M<string, string, bool>( T, "Equals", Str, Bool, ( x, y ) => x == y );
		M<string, object, bool>( T, "Equals", Obj, Bool, ( x, y ) => y is string ys && x == ys );
		M<string, string, int, bool>( T, "Equals", Str, "SystemStringComparison", Bool, ( x, y, c ) => string.Equals( x, y, (StringComparison)c ) );
		M<string, string, int>( T, "CompareTo", Str, Int, ( x, y ) => string.Compare( x, y, StringComparison.CurrentCulture ) );
		M<string, object, int>( T, "CompareTo", Obj, Int, ( x, y ) => string.Compare( x, y as string, StringComparison.CurrentCulture ) );
		// Properties
		G<string, int>( T, "Length", Int, s => s.Length );
		M<string, int, char>( T, "get_Chars", Int, Char, ( s, i ) => s[i] );
		SG<string>( T, "Empty", Str, () => string.Empty );
		F<string, bool>( T, "IsNullOrEmpty", Str, Bool, string.IsNullOrEmpty );
		F<string, bool>( T, "IsNullOrWhiteSpace", Str, Bool, string.IsNullOrWhiteSpace );
		// Search
		M<string, string, bool>( T, "Contains", Str, Bool, ( s, v ) => s.Contains( v ) );
		M<string, char, bool>( T, "Contains", Char, Bool, ( s, v ) => s.IndexOf( v ) >= 0 );
		M<string, string, bool>( T, "StartsWith", Str, Bool, ( s, v ) => s.StartsWith( v, StringComparison.Ordinal ) );
		M<string, string, bool>( T, "EndsWith", Str, Bool, ( s, v ) => s.EndsWith( v, StringComparison.Ordinal ) );
		M<string, char, bool>( T, "StartsWith", Char, Bool, ( s, v ) => s.Length > 0 && s[0] == v );
		M<string, char, bool>( T, "EndsWith", Char, Bool, ( s, v ) => s.Length > 0 && s[s.Length - 1] == v );
		M<string, string, int>( T, "IndexOf", Str, Int, ( s, v ) => s.IndexOf( v, StringComparison.Ordinal ) );
		M<string, char, int>( T, "IndexOf", Char, Int, ( s, v ) => s.IndexOf( v ) );
		M<string, string, int, int>( T, "IndexOf", Str, Int, Int, ( s, v, i ) => s.IndexOf( v, i, StringComparison.Ordinal ) );
		M<string, char, int, int>( T, "IndexOf", Char, Int, Int, ( s, v, i ) => s.IndexOf( v, i ) );
		M<string, string, int>( T, "LastIndexOf", Str, Int, ( s, v ) => s.LastIndexOf( v, StringComparison.Ordinal ) );
		M<string, char, int>( T, "LastIndexOf", Char, Int, ( s, v ) => s.LastIndexOf( v ) );
		M<string, char[], int>( T, "IndexOfAny", CharArr, Int, ( s, v ) => s.IndexOfAny( v ) );
		// Transformations
		M<string, int, string>( T, "Substring", Int, Str, ( s, i ) => s.Substring( i ) );
		M<string, int, int, string>( T, "Substring", Int, Int, Str, ( s, i, n ) => s.Substring( i, n ) );
		M<string, string, string, string>( T, "Replace", Str, Str, Str, ( s, x, y ) => s.Replace( x, y ) );
		M<string, char, char, string>( T, "Replace", Char, Char, Str, ( s, x, y ) => s.Replace( x, y ) );
		M<string, string>( T, "ToUpper", Str, s => s.ToUpperInvariant() );
		M<string, string>( T, "ToLower", Str, s => s.ToLowerInvariant() );
		M<string, string>( T, "ToUpperInvariant", Str, s => s.ToUpperInvariant() );
		M<string, string>( T, "ToLowerInvariant", Str, s => s.ToLowerInvariant() );
		M<string, string>( T, "Trim", Str, s => s.Trim() );
		M<string, char[], string>( T, "Trim", CharArr, Str, ( s, c ) => s.Trim( c ) );
		M<string, char, string>( T, "Trim", Char, Str, ( s, c ) => s.Trim( c ) );
		M<string, string>( T, "TrimStart", Str, s => s.TrimStart() );
		M<string, string>( T, "TrimEnd", Str, s => s.TrimEnd() );
		M<string, char[], string>( T, "TrimStart", CharArr, Str, ( s, c ) => s.TrimStart( c ) );
		M<string, char[], string>( T, "TrimEnd", CharArr, Str, ( s, c ) => s.TrimEnd( c ) );
		M<string, int, string, string>( T, "Insert", Int, Str, Str, ( s, i, v ) => s.Insert( i, v ) );
		M<string, int, string>( T, "Remove", Int, Str, ( s, i ) => s.Remove( i ) );
		M<string, int, int, string>( T, "Remove", Int, Int, Str, ( s, i, n ) => s.Remove( i, n ) );
		M<string, int, string>( T, "PadLeft", Int, Str, ( s, n ) => s.PadLeft( n ) );
		M<string, int, string>( T, "PadRight", Int, Str, ( s, n ) => s.PadRight( n ) );
		M<string, int, char, string>( T, "PadLeft", Int, Char, Str, ( s, n, c ) => s.PadLeft( n, c ) );
		M<string, int, char, string>( T, "PadRight", Int, Char, Str, ( s, n, c ) => s.PadRight( n, c ) );
		M<string, char[]>( T, "ToCharArray", CharArr, s => s.ToCharArray() );
		M<string, int, int, char[]>( T, "ToCharArray", Int, Int, CharArr, ( s, i, n ) => s.ToCharArray( i, n ) );
		M<string, char[], string[]>( T, "Split", CharArr, StrArr, ( s, c ) => s.Split( c ) );
		M<string, char, string[]>( T, "Split", Char, StrArr, ( s, c ) => s.Split( c ) );
		M<string, char[], int, string[]>( T, "Split", CharArr, "SystemStringSplitOptions", StrArr, ( s, c, o ) => s.Split( c, (StringSplitOptions)o ) );
		M<string, string[], int, string[]>( T, "Split", StrArr, "SystemStringSplitOptions", StrArr, ( s, c, o ) => s.Split( c, (StringSplitOptions)o ) );
		M<string, string, int, string[]>( T, "Split", Str, "SystemStringSplitOptions", StrArr, ( s, c, o ) => s.Split( c, (StringSplitOptions)o ) );
		M<string, char[], int, string[]>( T, "Split", CharArr, Int, StrArr, ( s, c, n ) => s.Split( c, n ) );
		F<string, string[], string>( T, "Join", Str, StrArr, Str, string.Join );
		Reg( Sig( T, "Join", Str, Str, ObjArr ), 3, ( vm, a ) => vm.Set( a[2], JoinArray( vm.GetString( a[0] ), vm[a[1]] as Array ) ) );
		F<char, int, string>( T, "ctor", Char, Int, Str, ( c, n ) => new string( c, n ) );
		F<char[], string>( T, "ctor", CharArr, Str, c => new string( c ) );
		M<string, string>( T, "ToString", Str, s => s );
		M<string, int>( T, "GetHashCode", Int, s => s.GetHashCode() );
		M<string, string>( T, "Normalize", Str, s => s.Normalize() );
		M<string, string>( T, "Clone", Obj, s => s );
		F<string, string>( T, "Copy", Str, Str, s => s );

		// StringBuilder (exposed by Udon)
		const string SB = "SystemTextStringBuilder";
		F<StringBuilder>( SB, "ctor", SB, () => new StringBuilder() );
		F<string, StringBuilder>( SB, "ctor", Str, SB, s => new StringBuilder( s ) );
		F<int, StringBuilder>( SB, "ctor", Int, SB, n => new StringBuilder( n ) );
		M<StringBuilder, string, StringBuilder>( SB, "Append", Str, SB, ( b, s ) => b.Append( s ) );
		Reg( Sig( SB, "Append", SB, Obj ), 3, ( vm, a ) => vm.Set( a[2], vm.Get<StringBuilder>( a[0] ).Append( S( vm[a[1]] ) ) ) );
		M<StringBuilder, char, StringBuilder>( SB, "Append", Char, SB, ( b, c ) => b.Append( c ) );
		M<StringBuilder, int, StringBuilder>( SB, "Append", Int, SB, ( b, v ) => b.Append( v ) );
		M<StringBuilder, float, StringBuilder>( SB, "Append", Float, SB, ( b, v ) => b.Append( S( v ) ) );
		M<StringBuilder, bool, StringBuilder>( SB, "Append", Bool, SB, ( b, v ) => b.Append( S( v ) ) );
		M<StringBuilder, string, StringBuilder>( SB, "AppendLine", Str, SB, ( b, s ) => b.Append( s ).Append( '\n' ) );
		M<StringBuilder, StringBuilder>( SB, "AppendLine", SB, b => b.Append( '\n' ) );
		M<StringBuilder, StringBuilder>( SB, "Clear", SB, b => b.Clear() );
		M<StringBuilder, string>( SB, "ToString", Str, b => b.ToString() );
		P<StringBuilder, int>( SB, "Length", Int, b => b.Length, ( b, v ) => b.Length = v );
		M<StringBuilder, int, string, StringBuilder>( SB, "Insert", Int, Str, SB, ( b, i, s ) => b.Insert( i, s ) );
		M<StringBuilder, int, int, StringBuilder>( SB, "Remove", Int, Int, SB, ( b, i, n ) => b.Remove( i, n ) );
		M<StringBuilder, string, string, StringBuilder>( SB, "Replace", Str, Str, SB, ( b, x, y ) => b.Replace( x, y ) );
	}

	static string ConcatArray( Array arr )
	{
		if ( arr == null ) return "";
		var sb = new StringBuilder();
		for ( int i = 0; i < arr.Length; i++ ) sb.Append( S( UdonTypes.GetArrayElement( arr, i ) ) );
		return sb.ToString();
	}

	static string JoinArray( string sep, Array arr )
	{
		if ( arr == null ) return "";
		var sb = new StringBuilder();
		for ( int i = 0; i < arr.Length; i++ )
		{
			if ( i > 0 ) sb.Append( sep );
			sb.Append( S( UdonTypes.GetArrayElement( arr, i ) ) );
		}
		return sb.ToString();
	}

	static object[] ToObjArray( object v )
	{
		if ( v is object[] oa ) return oa;
		if ( v is Array arr )
		{
			var r = new object[arr.Length];
			for ( int i = 0; i < r.Length; i++ ) r[i] = UdonTypes.GetArrayElement( arr, i );
			return r;
		}
		return new[] { v };
	}

	/// <summary>Invariant string.Format; shim objects use their own ToString.</summary>
	static string Fmt( string format, params object[] args )
	{
		if ( format == null ) throw new ArgumentNullException( "format" );
		return string.Format( UdonNum.Inv, format, args );
	}

	static void RegisterObjectAndType()
	{
		const string T = Obj;
		Reg( Sig( T, "Equals", Bool, Obj ), 3, ( vm, a ) => vm.Set( a[2], ObjEquals( vm[a[0]], vm[a[1]] ) ) );
		Reg( Sig( T, "Equals", Bool, Obj, Obj ), 3, ( vm, a ) => vm.Set( a[2], ObjEquals( vm[a[0]], vm[a[1]] ) ) );
		Reg( Sig( T, "ReferenceEquals", Bool, Obj, Obj ), 3, ( vm, a ) => vm.Set( a[2], ReferenceEquals( vm[a[0]], vm[a[1]] ) ) );
		Reg( Sig( T, "ToString", Str ), 2, ( vm, a ) => vm.Set( a[1], S( vm[a[0]] ) ) );
		Reg( Sig( T, "GetHashCode", Int ), 2, ( vm, a ) => vm.Set( a[1], vm[a[0]]?.GetHashCode() ?? 0 ) );
		Reg( Sig( T, "GetType", SType ), 2, ( vm, a ) => vm.Set( a[1], TypeOf( vm[a[0]] ) ) );
		Reg( Sig( T, "op_Equality", Bool, Obj, Obj ), 3, ( vm, a ) => vm.Set( a[2], OpEquals( vm[a[0]], vm[a[1]] ) ) );
		Reg( Sig( T, "op_Inequality", Bool, Obj, Obj ), 3, ( vm, a ) => vm.Set( a[2], !OpEquals( vm[a[0]], vm[a[1]] ) ) );

		// System.Type (represented by VRC2Sbox.TypeRef)
		G<VRC2Sbox.TypeRef, string>( SType, "Name", Str, t => ShortName( t?.Name ) );
		G<VRC2Sbox.TypeRef, string>( SType, "FullName", Str, t => t?.Name );
		G<VRC2Sbox.TypeRef, string>( SType, "Namespace", Str, t => NamespaceOf( t?.Name ) );
		G<VRC2Sbox.TypeRef, bool>( SType, "IsArray", Bool, t => t?.Name != null && t.Name.EndsWith( "[]", StringComparison.Ordinal ) );
		M<VRC2Sbox.TypeRef, VRC2Sbox.TypeRef>( SType, "GetElementType", SType, t => t?.Name != null && t.Name.EndsWith( "[]", StringComparison.Ordinal ) ? new VRC2Sbox.TypeRef { Name = t.Name.Substring( 0, t.Name.Length - 2 ) } : null );
		M<VRC2Sbox.TypeRef, string>( SType, "ToString", Str, t => t?.Name );
		F<VRC2Sbox.TypeRef, VRC2Sbox.TypeRef, bool>( SType, "op_Equality", SType, SType, Bool, ( x, y ) => x?.Name == y?.Name );
		F<VRC2Sbox.TypeRef, VRC2Sbox.TypeRef, bool>( SType, "op_Inequality", SType, SType, Bool, ( x, y ) => x?.Name != y?.Name );
		M<VRC2Sbox.TypeRef, object, bool>( SType, "Equals", Obj, Bool, ( x, y ) => y is VRC2Sbox.TypeRef ty && x?.Name == ty.Name );
		M<VRC2Sbox.TypeRef, VRC2Sbox.TypeRef, bool>( SType, "Equals", SType, Bool, ( x, y ) => x?.Name == y?.Name );
		M<VRC2Sbox.TypeRef, object, bool>( SType, "IsInstanceOfType", Obj, Bool, ( t, o ) => UdonTypes.IsInstanceOf( o, t?.Name ) );
		F<string, VRC2Sbox.TypeRef>( SType, "GetType", Str, SType, n => new VRC2Sbox.TypeRef { Name = n } );
		F<object, VRC2Sbox.TypeRef>( SType, "GetTypeFromHandle", "SystemRuntimeTypeHandle", SType, h => h as VRC2Sbox.TypeRef );
	}

	static string ShortName( string full )
	{
		if ( full == null ) return null;
		int i = Math.Max( full.LastIndexOf( '.' ), full.LastIndexOf( '+' ) );
		return i >= 0 ? full.Substring( i + 1 ) : full;
	}

	static string NamespaceOf( string full )
	{
		if ( full == null ) return null;
		int i = full.LastIndexOf( '.' );
		return i >= 0 ? full.Substring( 0, i ) : "";
	}

	static void RegisterMath()
	{
		const string T = "SystemMath";
		SG<double>( T, "PI", Double, () => Math.PI );
		SG<double>( T, "E", Double, () => Math.E );
		F<double, double>( T, "Abs", Double, Double, Math.Abs );
		F<float, float>( T, "Abs", Float, Float, Math.Abs );
		F<int, int>( T, "Abs", Int, Int, Math.Abs );
		F<long, long>( T, "Abs", Long, Long, Math.Abs );
		F<double, double, double>( T, "Max", Double, Double, Double, Math.Max );
		F<float, float, float>( T, "Max", Float, Float, Float, Math.Max );
		F<int, int, int>( T, "Max", Int, Int, Int, Math.Max );
		F<long, long, long>( T, "Max", Long, Long, Long, Math.Max );
		F<double, double, double>( T, "Min", Double, Double, Double, Math.Min );
		F<float, float, float>( T, "Min", Float, Float, Float, Math.Min );
		F<int, int, int>( T, "Min", Int, Int, Int, Math.Min );
		F<long, long, long>( T, "Min", Long, Long, Long, Math.Min );
		F<double, double, double, double>( T, "Clamp", Double, Double, Double, Double, Math.Clamp );
		F<float, float, float, float>( T, "Clamp", Float, Float, Float, Float, Math.Clamp );
		F<int, int, int, int>( T, "Clamp", Int, Int, Int, Int, Math.Clamp );
		F<double, double>( T, "Floor", Double, Double, Math.Floor );
		F<double, double>( T, "Ceiling", Double, Double, Math.Ceiling );
		F<double, double>( T, "Round", Double, Double, Math.Round );
		F<double, int, double>( T, "Round", Double, Int, Double, ( v, d ) => Math.Round( v, d ) );
		F<double, double>( T, "Truncate", Double, Double, Math.Truncate );
		F<double, double>( T, "Sqrt", Double, Double, Math.Sqrt );
		F<double, double, double>( T, "Pow", Double, Double, Double, Math.Pow );
		F<double, double>( T, "Exp", Double, Double, Math.Exp );
		F<double, double>( T, "Log", Double, Double, Math.Log );
		F<double, double, double>( T, "Log", Double, Double, Double, Math.Log );
		F<double, double>( T, "Log10", Double, Double, Math.Log10 );
		F<double, double>( T, "Sin", Double, Double, Math.Sin );
		F<double, double>( T, "Cos", Double, Double, Math.Cos );
		F<double, double>( T, "Tan", Double, Double, Math.Tan );
		F<double, double>( T, "Asin", Double, Double, Math.Asin );
		F<double, double>( T, "Acos", Double, Double, Math.Acos );
		F<double, double>( T, "Atan", Double, Double, Math.Atan );
		F<double, double, double>( T, "Atan2", Double, Double, Double, Math.Atan2 );
		F<double, double>( T, "Sinh", Double, Double, Math.Sinh );
		F<double, double>( T, "Cosh", Double, Double, Math.Cosh );
		F<double, double>( T, "Tanh", Double, Double, Math.Tanh );
		F<double, int>( T, "Sign", Double, Int, Math.Sign );
		F<float, int>( T, "Sign", Float, Int, Math.Sign );
		F<int, int>( T, "Sign", Int, Int, Math.Sign );
		F<double, double, double>( T, "IEEERemainder", Double, Double, Double, Math.IEEERemainder );
		F<int, int, long>( T, "BigMul", Int, Int, Long, Math.BigMul );
	}

	static void RegisterDateTime()
	{
		const string T = "SystemDateTime", TS = "SystemTimeSpan";
		SG<DateTime>( T, "Now", T, () => DateTime.Now );
		SG<DateTime>( T, "UtcNow", T, () => DateTime.UtcNow );
		SG<DateTime>( T, "Today", T, () => DateTime.Today );
		G<DateTime, int>( T, "Year", Int, d => d.Year );
		G<DateTime, int>( T, "Month", Int, d => d.Month );
		G<DateTime, int>( T, "Day", Int, d => d.Day );
		G<DateTime, int>( T, "Hour", Int, d => d.Hour );
		G<DateTime, int>( T, "Minute", Int, d => d.Minute );
		G<DateTime, int>( T, "Second", Int, d => d.Second );
		G<DateTime, int>( T, "Millisecond", Int, d => d.Millisecond );
		G<DateTime, int>( T, "DayOfYear", Int, d => d.DayOfYear );
		G<DateTime, int>( T, "DayOfWeek", "SystemDayOfWeek", d => (int)d.DayOfWeek );
		G<DateTime, long>( T, "Ticks", Long, d => d.Ticks );
		G<DateTime, DateTime>( T, "Date", T, d => d.Date );
		G<DateTime, TimeSpan>( T, "TimeOfDay", TS, d => d.TimeOfDay );
		M<DateTime, string>( T, "ToString", Str, d => d.ToString( UdonNum.Inv ) );
		M<DateTime, string, string>( T, "ToString", Str, Str, ( d, f ) => d.ToString( f, UdonNum.Inv ) );
		M<DateTime, string>( T, "ToShortTimeString", Str, d => d.ToString( "HH:mm", UdonNum.Inv ) );
		M<DateTime, string>( T, "ToShortDateString", Str, d => d.ToString( "d", UdonNum.Inv ) );
		M<DateTime, string>( T, "ToLongTimeString", Str, d => d.ToString( "HH:mm:ss", UdonNum.Inv ) );
		M<DateTime, DateTime>( T, "ToLocalTime", T, d => d.ToLocalTime() );
		M<DateTime, DateTime>( T, "ToUniversalTime", T, d => d.ToUniversalTime() );
		M<DateTime, double, DateTime>( T, "AddSeconds", Double, T, ( d, v ) => d.AddSeconds( v ) );
		M<DateTime, double, DateTime>( T, "AddMinutes", Double, T, ( d, v ) => d.AddMinutes( v ) );
		M<DateTime, double, DateTime>( T, "AddHours", Double, T, ( d, v ) => d.AddHours( v ) );
		M<DateTime, double, DateTime>( T, "AddDays", Double, T, ( d, v ) => d.AddDays( v ) );
		M<DateTime, double, DateTime>( T, "AddMilliseconds", Double, T, ( d, v ) => d.AddMilliseconds( v ) );
		M<DateTime, long, DateTime>( T, "AddTicks", Long, T, ( d, v ) => d.AddTicks( v ) );
		M<DateTime, TimeSpan, DateTime>( T, "Add", TS, T, ( d, v ) => d.Add( v ) );
		M<DateTime, DateTime, TimeSpan>( T, "Subtract", T, TS, ( d, v ) => d.Subtract( v ) );
		F<DateTime, DateTime, TimeSpan>( T, "op_Subtraction", T, T, TS, ( x, y ) => x - y );
		F<DateTime, TimeSpan, DateTime>( T, "op_Addition", T, TS, T, ( x, y ) => x + y );
		F<DateTime, DateTime, bool>( T, "op_Equality", T, T, Bool, ( x, y ) => x == y );
		F<DateTime, DateTime, bool>( T, "op_Inequality", T, T, Bool, ( x, y ) => x != y );
		F<DateTime, DateTime, bool>( T, "op_LessThan", T, T, Bool, ( x, y ) => x < y );
		F<DateTime, DateTime, bool>( T, "op_GreaterThan", T, T, Bool, ( x, y ) => x > y );
		F<DateTime, DateTime, bool>( T, "op_LessThanOrEqual", T, T, Bool, ( x, y ) => x <= y );
		F<DateTime, DateTime, bool>( T, "op_GreaterThanOrEqual", T, T, Bool, ( x, y ) => x >= y );
		F<int, int, int, DateTime>( T, "ctor", Int, Int, Int, T, ( y, m, d ) => new DateTime( y, m, d ) );
		F<long, DateTime>( T, "ctor", Long, T, t => new DateTime( t ) );
		F<int, int, int, int, int, int, DateTime>( T, "ctor", Int, Int, Int, Int, Int, Int, T, ( y, mo, d, h, mi, s ) => new DateTime( y, mo, d, h, mi, s ) );
		F<int, int, int>( T, "DaysInMonth", Int, Int, Int, DateTime.DaysInMonth );
		F<int, bool>( T, "IsLeapYear", Int, Bool, DateTime.IsLeapYear );

		G<TimeSpan, double>( TS, "TotalSeconds", Double, t => t.TotalSeconds );
		G<TimeSpan, double>( TS, "TotalMilliseconds", Double, t => t.TotalMilliseconds );
		G<TimeSpan, double>( TS, "TotalMinutes", Double, t => t.TotalMinutes );
		G<TimeSpan, double>( TS, "TotalHours", Double, t => t.TotalHours );
		G<TimeSpan, double>( TS, "TotalDays", Double, t => t.TotalDays );
		G<TimeSpan, int>( TS, "Days", Int, t => t.Days );
		G<TimeSpan, int>( TS, "Hours", Int, t => t.Hours );
		G<TimeSpan, int>( TS, "Minutes", Int, t => t.Minutes );
		G<TimeSpan, int>( TS, "Seconds", Int, t => t.Seconds );
		G<TimeSpan, int>( TS, "Milliseconds", Int, t => t.Milliseconds );
		G<TimeSpan, long>( TS, "Ticks", Long, t => t.Ticks );
		F<double, TimeSpan>( TS, "FromSeconds", Double, TS, TimeSpan.FromSeconds );
		F<double, TimeSpan>( TS, "FromMilliseconds", Double, TS, TimeSpan.FromMilliseconds );
		F<double, TimeSpan>( TS, "FromMinutes", Double, TS, TimeSpan.FromMinutes );
		F<double, TimeSpan>( TS, "FromHours", Double, TS, TimeSpan.FromHours );
		F<double, TimeSpan>( TS, "FromDays", Double, TS, TimeSpan.FromDays );
		M<TimeSpan, string>( TS, "ToString", Str, t => t.ToString() );
		M<TimeSpan, string, string>( TS, "ToString", Str, Str, ( t, f ) => t.ToString( f, UdonNum.Inv ) );
		F<TimeSpan, TimeSpan, TimeSpan>( TS, "op_Addition", TS, TS, TS, ( x, y ) => x + y );
		F<TimeSpan, TimeSpan, TimeSpan>( TS, "op_Subtraction", TS, TS, TS, ( x, y ) => x - y );
	}
}
