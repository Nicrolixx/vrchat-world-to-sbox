using System;
using System.Globalization;

namespace VRC2Sbox.Udon;

/// <summary>Numeric kind of an Udon primitive type.</summary>
public enum UdonNumKind
{
	None, Boolean, Char, SByte, Byte, Int16, UInt16, Int32, UInt32, Int64, UInt64, Single, Double, Decimal, String, Object
}

/// <summary>
/// C#-style arithmetic and conversions on boxed values, without reflection.
/// Powers the generated extern families (operators, SystemConvert, Parse…).
/// </summary>
public static partial class UdonNum
{
	public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static readonly UdonNumKind[] NumericKinds =
	{
		UdonNumKind.SByte, UdonNumKind.Byte, UdonNumKind.Int16, UdonNumKind.UInt16, UdonNumKind.Int32,
		UdonNumKind.UInt32, UdonNumKind.Int64, UdonNumKind.UInt64, UdonNumKind.Single, UdonNumKind.Double
	};

	public static string UdonName( UdonNumKind k ) => k switch
	{
		UdonNumKind.Boolean => "SystemBoolean",
		UdonNumKind.Char => "SystemChar",
		UdonNumKind.SByte => "SystemSByte",
		UdonNumKind.Byte => "SystemByte",
		UdonNumKind.Int16 => "SystemInt16",
		UdonNumKind.UInt16 => "SystemUInt16",
		UdonNumKind.Int32 => "SystemInt32",
		UdonNumKind.UInt32 => "SystemUInt32",
		UdonNumKind.Int64 => "SystemInt64",
		UdonNumKind.UInt64 => "SystemUInt64",
		UdonNumKind.Single => "SystemSingle",
		UdonNumKind.Double => "SystemDouble",
		UdonNumKind.Decimal => "SystemDecimal",
		UdonNumKind.String => "SystemString",
		UdonNumKind.Object => "SystemObject",
		_ => "SystemObject",
	};

	public static UdonNumKind FromUdonName( string n ) => n switch
	{
		"SystemBoolean" => UdonNumKind.Boolean,
		"SystemChar" => UdonNumKind.Char,
		"SystemSByte" => UdonNumKind.SByte,
		"SystemByte" => UdonNumKind.Byte,
		"SystemInt16" => UdonNumKind.Int16,
		"SystemUInt16" => UdonNumKind.UInt16,
		"SystemInt32" => UdonNumKind.Int32,
		"SystemUInt32" => UdonNumKind.UInt32,
		"SystemInt64" => UdonNumKind.Int64,
		"SystemUInt64" => UdonNumKind.UInt64,
		"SystemSingle" => UdonNumKind.Single,
		"SystemDouble" => UdonNumKind.Double,
		"SystemDecimal" => UdonNumKind.Decimal,
		"SystemString" => UdonNumKind.String,
		"SystemObject" => UdonNumKind.Object,
		_ => UdonNumKind.None,
	};

	public static UdonNumKind KindOf( object o ) => o switch
	{
		null => UdonNumKind.None,
		int => UdonNumKind.Int32,
		float => UdonNumKind.Single,
		bool => UdonNumKind.Boolean,
		double => UdonNumKind.Double,
		long => UdonNumKind.Int64,
		uint => UdonNumKind.UInt32,
		ulong => UdonNumKind.UInt64,
		short => UdonNumKind.Int16,
		ushort => UdonNumKind.UInt16,
		byte => UdonNumKind.Byte,
		sbyte => UdonNumKind.SByte,
		char => UdonNumKind.Char,
		decimal => UdonNumKind.Decimal,
		string => UdonNumKind.String,
		Enum => UdonNumKind.Int32,
		_ => UdonNumKind.Object,
	};

	public static bool IsFloat( UdonNumKind k ) => k == UdonNumKind.Single || k == UdonNumKind.Double || k == UdonNumKind.Decimal;
	public static bool IsUnsigned( UdonNumKind k ) => k == UdonNumKind.Byte || k == UdonNumKind.UInt16 || k == UdonNumKind.UInt32 || k == UdonNumKind.UInt64 || k == UdonNumKind.Char;
	public static bool Is64( UdonNumKind k ) => k == UdonNumKind.Int64 || k == UdonNumKind.UInt64;
	public static bool IsIntegral( UdonNumKind k ) => k >= UdonNumKind.Char && k <= UdonNumKind.UInt64;

	/// <summary>Result type of a C# binary operator (numeric promotion).</summary>
	public static UdonNumKind Promote( UdonNumKind a, UdonNumKind b )
	{
		if ( a == UdonNumKind.Decimal || b == UdonNumKind.Decimal ) return UdonNumKind.Decimal;
		if ( a == UdonNumKind.Double || b == UdonNumKind.Double ) return UdonNumKind.Double;
		if ( a == UdonNumKind.Single || b == UdonNumKind.Single ) return UdonNumKind.Single;
		if ( a == UdonNumKind.UInt64 || b == UdonNumKind.UInt64 ) return UdonNumKind.UInt64;
		if ( a == UdonNumKind.Int64 || b == UdonNumKind.Int64 ) return UdonNumKind.Int64;
		if ( a == UdonNumKind.UInt32 || b == UdonNumKind.UInt32 )
		{
			// uint op int → long in C#
			var other = a == UdonNumKind.UInt32 ? b : a;
			if ( other == UdonNumKind.SByte || other == UdonNumKind.Int16 || other == UdonNumKind.Int32 ) return UdonNumKind.Int64;
			return UdonNumKind.UInt32;
		}
		return UdonNumKind.Int32;
	}

	public static UdonNumKind PromoteUnary( UdonNumKind a ) => a switch
	{
		UdonNumKind.SByte or UdonNumKind.Byte or UdonNumKind.Int16 or UdonNumKind.UInt16 or UdonNumKind.Char => UdonNumKind.Int32,
		_ => a,
	};

	// ---------------------------------------------------------------- reads

	public static long ToI64( object o ) => o switch
	{
		int i => i,
		float f => (long)f,
		double d => (long)d,
		long l => l,
		uint u => u,
		ulong ul => unchecked((long)ul),
		short s => s,
		ushort us => us,
		byte b => b,
		sbyte sb => sb,
		char c => c,
		bool bo => bo ? 1 : 0,
		decimal m => (long)m,
		null => 0,
		Enum e => Convert.ToInt64( e, Inv ),
		string str => long.TryParse( str, NumberStyles.Integer, Inv, out var p ) ? p : 0,
		_ => VrcConvert.To<long>( o ),
	};

	public static ulong ToU64( object o ) => o switch
	{
		ulong ul => ul,
		float f => (ulong)f,
		double d => (ulong)d,
		decimal m => (ulong)m,
		_ => unchecked((ulong)ToI64( o )),
	};

	public static double ToF64( object o ) => o switch
	{
		float f => f,
		double d => d,
		int i => i,
		long l => l,
		uint u => u,
		ulong ul => ul,
		short s => s,
		ushort us => us,
		byte b => b,
		sbyte sb => sb,
		char c => c,
		bool bo => bo ? 1 : 0,
		decimal m => (double)m,
		null => 0,
		Enum e => Convert.ToDouble( e, Inv ),
		string str => double.TryParse( str, NumberStyles.Float, Inv, out var p ) ? p : 0,
		_ => VrcConvert.To<double>( o ),
	};

	public static decimal ToDec( object o ) => o switch
	{
		decimal m => m,
		float f => (decimal)f,
		double d => (decimal)d,
		ulong ul => ul,
		_ => ToI64( o ),
	};

	public static bool ToBool( object o ) => o switch
	{
		bool b => b,
		null => false,
		string s => bool.TryParse( s, out var r ) && r,
		_ => ToF64( o ) != 0,
	};

	public static int ToInt32Loose( object o ) => o is int i ? i : unchecked((int)ToI64( o ));

	// ---------------------------------------------------------------- writes ("unchecked" wrap like C#)

	public static object FromI64( UdonNumKind k, long v ) => k switch
	{
		UdonNumKind.Int32 => unchecked((int)v),
		UdonNumKind.Single => (float)v,
		UdonNumKind.Double => (double)v,
		UdonNumKind.Int64 => v,
		UdonNumKind.UInt32 => unchecked((uint)v),
		UdonNumKind.UInt64 => unchecked((ulong)v),
		UdonNumKind.Int16 => unchecked((short)v),
		UdonNumKind.UInt16 => unchecked((ushort)v),
		UdonNumKind.Byte => unchecked((byte)v),
		UdonNumKind.SByte => unchecked((sbyte)v),
		UdonNumKind.Char => unchecked((char)v),
		UdonNumKind.Boolean => v != 0,
		UdonNumKind.Decimal => (decimal)v,
		UdonNumKind.String => v.ToString( Inv ),
		_ => unchecked((int)v),
	};

	public static object FromU64( UdonNumKind k, ulong v ) => k switch
	{
		UdonNumKind.UInt64 => v,
		UdonNumKind.Single => (float)v,
		UdonNumKind.Double => (double)v,
		UdonNumKind.Decimal => (decimal)v,
		UdonNumKind.String => v.ToString( Inv ),
		_ => FromI64( k, unchecked((long)v) ),
	};

	public static object FromF64( UdonNumKind k, double v ) => k switch
	{
		UdonNumKind.Single => (float)v,
		UdonNumKind.Double => v,
		UdonNumKind.Decimal => (decimal)v,
		UdonNumKind.Boolean => v != 0,
		UdonNumKind.String => v.ToString( "R", Inv ),
		UdonNumKind.UInt64 => unchecked((ulong)v),
		_ => FromI64( k, unchecked((long)v) ),
	};

	public static object FromDec( UdonNumKind k, decimal v ) => k switch
	{
		UdonNumKind.Decimal => v,
		UdonNumKind.Single => (float)v,
		UdonNumKind.Double => (double)v,
		_ => FromI64( k, (long)v ),
	};

	// ---------------------------------------------------------------- operators

	public enum Op { Add, Sub, Mul, Div, Rem, And, Or, Xor, Shl, Shr }
	public enum Cmp { Eq, Ne, Lt, Le, Gt, Ge }

	/// <summary>Numeric binary operator; <paramref name="domain"/> = promoted operand type, <paramref name="ret"/> = return type.</summary>
	public static object Binary( Op op, object x, object y, UdonNumKind domain, UdonNumKind ret )
	{
		if ( op == Op.Shl || op == Op.Shr )
		{
			int s = ToInt32Loose( y );
			switch ( domain )
			{
				case UdonNumKind.Int64: return FromI64( ret, op == Op.Shl ? ToI64( x ) << s : ToI64( x ) >> s );
				case UdonNumKind.UInt64: return FromU64( ret, op == Op.Shl ? ToU64( x ) << s : ToU64( x ) >> s );
				case UdonNumKind.UInt32: { uint u = unchecked((uint)ToI64( x )); return FromI64( ret, op == Op.Shl ? u << s : u >> s ); }
				default: { int i = unchecked((int)ToI64( x )); return FromI64( ret, op == Op.Shl ? i << s : i >> s ); }
			}
		}

		if ( domain == UdonNumKind.Boolean )
		{
			bool a = ToBool( x ), b = ToBool( y );
			return op switch { Op.And => a & b, Op.Or => a | b, Op.Xor => a ^ b, _ => false };
		}

		if ( domain == UdonNumKind.Decimal )
		{
			decimal a = ToDec( x ), b = ToDec( y );
			decimal r = op switch { Op.Add => a + b, Op.Sub => a - b, Op.Mul => a * b, Op.Div => a / b, Op.Rem => a % b, _ => 0m };
			return FromDec( ret, r );
		}

		if ( IsFloat( domain ) )
		{
			double a = ToF64( x ), b = ToF64( y );
			if ( domain == UdonNumKind.Single )
			{
				// Exact single-precision arithmetic (result rounded to float as in C#)
				float fa = (float)a, fb = (float)b;
				float fr = op switch { Op.Add => fa + fb, Op.Sub => fa - fb, Op.Mul => fa * fb, Op.Div => fa / fb, Op.Rem => fa % fb, _ => 0f };
				return FromF64( ret, fr );
			}
			double r = op switch { Op.Add => a + b, Op.Sub => a - b, Op.Mul => a * b, Op.Div => a / b, Op.Rem => a % b, _ => 0d };
			return FromF64( ret, r );
		}

		if ( domain == UdonNumKind.UInt64 )
		{
			ulong a = ToU64( x ), b = ToU64( y );
			ulong r = op switch
			{
				Op.Add => unchecked(a + b), Op.Sub => unchecked(a - b), Op.Mul => unchecked(a * b),
				Op.Div => a / b, Op.Rem => a % b, Op.And => a & b, Op.Or => a | b, Op.Xor => a ^ b, _ => 0,
			};
			return FromU64( ret, r );
		}

		{
			long a = ToI64( x ), b = ToI64( y );
			long r;
			switch ( op )
			{
				case Op.Add: r = unchecked(a + b); break;
				case Op.Sub: r = unchecked(a - b); break;
				case Op.Mul: r = unchecked(a * b); break;
				case Op.Div:
					if ( b == 0 ) throw new DivideByZeroException();
					if ( domain == UdonNumKind.Int32 ) r = unchecked((int)a / (int)b);
					else if ( domain == UdonNumKind.UInt32 ) r = unchecked((uint)a / (uint)b);
					else r = a / b;
					break;
				case Op.Rem:
					if ( b == 0 ) throw new DivideByZeroException();
					if ( domain == UdonNumKind.Int32 ) r = unchecked((int)a % (int)b);
					else if ( domain == UdonNumKind.UInt32 ) r = unchecked((uint)a % (uint)b);
					else r = a % b;
					break;
				case Op.And: r = a & b; break;
				case Op.Or: r = a | b; break;
				case Op.Xor: r = a ^ b; break;
				default: r = 0; break;
			}
			// The 32-bit wrap happens in FromI64 (unchecked cast).
			return FromI64( ret, r );
		}
	}

	public static bool Compare( Cmp c, object x, object y, UdonNumKind domain )
	{
		int r;
		if ( domain == UdonNumKind.Boolean )
		{
			bool a = ToBool( x ), b = ToBool( y );
			if ( c == Cmp.Eq ) return a == b;
			if ( c == Cmp.Ne ) return a != b;
			r = a.CompareTo( b );
		}
		else if ( IsFloat( domain ) )
		{
			double a = ToF64( x ), b = ToF64( y );
			// IEEE semantics: every comparison with NaN is false (except !=)
			return c switch { Cmp.Eq => a == b, Cmp.Ne => a != b, Cmp.Lt => a < b, Cmp.Le => a <= b, Cmp.Gt => a > b, _ => a >= b };
		}
		else if ( domain == UdonNumKind.UInt64 ) r = ToU64( x ).CompareTo( ToU64( y ) );
		else r = ToI64( x ).CompareTo( ToI64( y ) );

		return c switch { Cmp.Eq => r == 0, Cmp.Ne => r != 0, Cmp.Lt => r < 0, Cmp.Le => r <= 0, Cmp.Gt => r > 0, _ => r >= 0 };
	}

	public static object Negate( object x, UdonNumKind ret )
	{
		var k = KindOf( x );
		if ( k == UdonNumKind.Boolean ) return !(bool)x;
		if ( k == UdonNumKind.Decimal ) return FromDec( ret, -ToDec( x ) );
		if ( IsFloat( k ) ) return FromF64( ret, -ToF64( x ) );
		return FromI64( ret, unchecked(-ToI64( x )) );
	}

	public static object Complement( object x, UdonNumKind ret )
	{
		var k = KindOf( x );
		if ( k == UdonNumKind.Boolean ) return !(bool)x;
		if ( k == UdonNumKind.UInt64 ) return FromU64( ret, ~ToU64( x ) );
		return FromI64( ret, ~ToI64( x ) );
	}

	public static object Increment( object x, UdonNumKind ret, int delta )
	{
		var k = KindOf( x );
		if ( IsFloat( k ) ) return FromF64( ret, ToF64( x ) + delta );
		if ( k == UdonNumKind.UInt64 ) return FromU64( ret, unchecked(ToU64( x ) + (ulong)(long)delta) );
		return FromI64( ret, unchecked(ToI64( x ) + delta) );
	}

	// ---------------------------------------------------------------- System.Convert

	/// <summary>System.Convert.ToXxx(value) semantics: banker's rounding from floats, checked overflow, invariant parsing.</summary>
	public static object ConvertTo( UdonNumKind target, object v )
	{
		if ( target == UdonNumKind.String ) return ToStr( v );
		if ( target == UdonNumKind.Object ) return v;
		if ( v is string s ) return Parse( target, s );
		if ( v == null ) return FromI64( target, 0 );
		if ( target == UdonNumKind.Boolean ) return ToBool( v );
		var src = KindOf( v );
		if ( target == UdonNumKind.Char )
		{
			if ( IsFloat( src ) ) throw new InvalidCastException( "Invalid cast from floating point to Char." );
			return checked((char)ToI64( v ));
		}
		if ( IsFloat( target ) )
		{
			if ( src == UdonNumKind.UInt64 ) return FromU64( target, ToU64( v ) );
			if ( src == UdonNumKind.Decimal ) return FromDec( target, ToDec( v ) );
			return FromF64( target, ToF64( v ) );
		}
		if ( src == UdonNumKind.Char && target != UdonNumKind.Char ) { /* char→int ok */ }
		if ( IsFloat( src ) )
		{
			double d = src == UdonNumKind.Decimal ? (double)Math.Round( ToDec( v ), MidpointRounding.ToEven ) : Math.Round( ToF64( v ), MidpointRounding.ToEven );
			if ( double.IsNaN( d ) ) throw new OverflowException();
			if ( target == UdonNumKind.UInt64 )
			{
				if ( d < 0 || d >= 18446744073709551616.0 ) throw new OverflowException();
				return (ulong)d;
			}
			if ( d < -9223372036854775808.0 || d >= 9223372036854775808.0 ) throw new OverflowException();
			return CheckedFromI64( target, (long)d );
		}
		if ( src == UdonNumKind.UInt64 )
		{
			ulong u = ToU64( v );
			if ( target == UdonNumKind.UInt64 ) return u;
			if ( u > long.MaxValue ) throw new OverflowException();
			return CheckedFromI64( target, (long)u );
		}
		long l = ToI64( v );
		if ( target == UdonNumKind.UInt64 )
		{
			if ( l < 0 ) throw new OverflowException();
			return (ulong)l;
		}
		return CheckedFromI64( target, l );
	}

	static object CheckedFromI64( UdonNumKind k, long v ) => k switch
	{
		UdonNumKind.Int32 => checked((int)v),
		UdonNumKind.Int64 => v,
		UdonNumKind.UInt32 => checked((uint)v),
		UdonNumKind.Int16 => checked((short)v),
		UdonNumKind.UInt16 => checked((ushort)v),
		UdonNumKind.Byte => checked((byte)v),
		UdonNumKind.SByte => checked((sbyte)v),
		UdonNumKind.Char => checked((char)v),
		UdonNumKind.Decimal => (decimal)v,
		_ => FromI64( k, v ),
	};

	public static object Parse( UdonNumKind k, string s )
	{
		if ( s == null ) return FromI64( k, 0 ); // Convert.ToInt32((string)null) == 0
		s = s.Trim();
		switch ( k )
		{
			case UdonNumKind.Boolean: return bool.Parse( s );
			case UdonNumKind.Char: if ( s.Length != 1 ) throw new FormatException(); return s[0];
			case UdonNumKind.SByte: return sbyte.Parse( s, NumberStyles.Integer, Inv );
			case UdonNumKind.Byte: return byte.Parse( s, NumberStyles.Integer, Inv );
			case UdonNumKind.Int16: return short.Parse( s, NumberStyles.Integer, Inv );
			case UdonNumKind.UInt16: return ushort.Parse( s, NumberStyles.Integer, Inv );
			case UdonNumKind.Int32: return int.Parse( s, NumberStyles.Integer, Inv );
			case UdonNumKind.UInt32: return uint.Parse( s, NumberStyles.Integer, Inv );
			case UdonNumKind.Int64: return long.Parse( s, NumberStyles.Integer, Inv );
			case UdonNumKind.UInt64: return ulong.Parse( s, NumberStyles.Integer, Inv );
			case UdonNumKind.Single: return float.Parse( s, NumberStyles.Float | NumberStyles.AllowThousands, Inv );
			case UdonNumKind.Double: return double.Parse( s, NumberStyles.Float | NumberStyles.AllowThousands, Inv );
			case UdonNumKind.Decimal: return decimal.Parse( s, NumberStyles.Number, Inv );
			case UdonNumKind.String: return s;
			default: return null;
		}
	}

	public static bool TryParse( UdonNumKind k, string s, out object result )
	{
		try { result = Parse( k, s ); return result != null; }
		catch { result = FromI64( k, 0 ); return false; }
	}

	/// <summary>Culture-invariant ToString (most VRChat worlds are written assuming a decimal point).</summary>
	public static string ToStr( object v )
	{
		switch ( v )
		{
			case null: return "";
			case string s: return s;
			case bool b: return b ? "True" : "False";
			case float f: return f.ToString( Inv );
			case double d: return d.ToString( Inv );
			case IFormattable fmt: return fmt.ToString( null, Inv );
			default: return v.ToString();
		}
	}

	public static string ToStr( object v, string format )
	{
		if ( v is IFormattable fmt ) return fmt.ToString( format, Inv );
		return ToStr( v );
	}

	/// <summary>"Loose" equality: numerics compared by value (enums included), otherwise Equals.</summary>
	public static bool LooseEquals( object a, object b )
	{
		if ( ReferenceEquals( a, b ) ) return true;
		if ( a == null || b == null ) return false;
		var ka = KindOf( a ); var kb = KindOf( b );
		if ( (IsIntegral( ka ) || IsFloat( ka )) && (IsIntegral( kb ) || IsFloat( kb )) )
			return Compare( Cmp.Eq, a, b, Promote( ka, kb ) );
		return a.Equals( b );
	}
}
