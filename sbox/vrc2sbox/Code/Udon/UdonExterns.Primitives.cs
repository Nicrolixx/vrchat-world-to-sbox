using System;

namespace VRC2Sbox.Udon;

// Generated families for primitive types: operators, SystemConvert, Parse/TryParse/ToString/Equals…
public static partial class UdonExterns
{
	static readonly UdonNumKind[] IntegralKinds =
	{
		UdonNumKind.SByte, UdonNumKind.Byte, UdonNumKind.Int16, UdonNumKind.UInt16,
		UdonNumKind.Int32, UdonNumKind.UInt32, UdonNumKind.Int64, UdonNumKind.UInt64
	};

	static readonly UdonNumKind[] ConvertKinds =
	{
		UdonNumKind.Boolean, UdonNumKind.Char, UdonNumKind.SByte, UdonNumKind.Byte, UdonNumKind.Int16, UdonNumKind.UInt16,
		UdonNumKind.Int32, UdonNumKind.UInt32, UdonNumKind.Int64, UdonNumKind.UInt64, UdonNumKind.Single, UdonNumKind.Double,
		UdonNumKind.Decimal, UdonNumKind.String
	};

	static readonly string[] BinaryArith = { "op_Addition", "op_Subtraction", "op_Multiply", "op_Division", "op_Remainder" };
	static readonly string[] Comparisons = { "op_Equality", "op_Inequality", "op_LessThan", "op_LessThanOrEqual", "op_GreaterThan", "op_GreaterThanOrEqual" };
	static readonly string[] BitwiseOps = { "op_LogicalAnd", "op_LogicalOr", "op_LogicalXor", "op_BitwiseAnd", "op_BitwiseOr", "op_ExclusiveOr" };

	static void RegisterPrimitives()
	{
		// ---- Numeric operators
		foreach ( var k in UdonNum.NumericKinds )
		{
			var T = UdonNum.UdonName( k );
			var promoted = UdonNum.Promote( k, k );
			foreach ( var op in BinaryArith )
			{
				RegPrimOp( op, k, k, promoted );
				if ( promoted != k ) RegPrimOp( op, k, k, k ); // "same type" variant (small integers)
			}
			foreach ( var op in Comparisons ) RegPrimOp( op, k, k, UdonNumKind.Boolean );

			var unaryRet = UdonNum.PromoteUnary( k );
			if ( k != UdonNumKind.UInt64 )
			{
				RegPrimUnary( "op_UnaryMinus", k, unaryRet == UdonNumKind.UInt32 ? UdonNumKind.Int64 : unaryRet );
				RegPrimUnary( "op_UnaryNegation", k, unaryRet == UdonNumKind.UInt32 ? UdonNumKind.Int64 : unaryRet );
			}
			RegPrimUnary( "op_UnaryPlus", k, unaryRet );
			RegPrimUnary( "op_Increment", k, k );
			RegPrimUnary( "op_Decrement", k, k );

			if ( UdonNum.IsIntegral( k ) )
			{
				foreach ( var op in BitwiseOps ) RegPrimOp( op, k, k, promoted );
				RegPrimOp( "op_LeftShift", k, UdonNumKind.Int32, unaryRet );
				RegPrimOp( "op_RightShift", k, UdonNumKind.Int32, unaryRet );
				RegPrimUnary( "op_OnesComplement", k, unaryRet );
			}

			RegPrimMembers( k );
		}

		// ---- Booleans
		{
			var b = UdonNumKind.Boolean;
			foreach ( var op in new[] { "op_LogicalAnd", "op_LogicalOr", "op_LogicalXor", "op_ConditionalAnd", "op_ConditionalOr", "op_BitwiseAnd", "op_BitwiseOr", "op_ExclusiveOr", "op_Equality", "op_Inequality" } )
				RegPrimOp( op, b, b, b );
			RegPrimUnary( "op_UnaryNegation", b, b );
			RegPrimUnary( "op_LogicalNot", b, b );
			RegPrimMembers( b );
		}

		// ---- Char
		{
			var c = UdonNumKind.Char;
			foreach ( var op in Comparisons ) RegPrimOp( op, c, c, UdonNumKind.Boolean );
			RegPrimOp( "op_Addition", c, c, UdonNumKind.Int32 );
			RegPrimOp( "op_Subtraction", c, c, UdonNumKind.Int32 );
			RegPrimUnary( "op_Increment", c, c );
			RegPrimUnary( "op_Decrement", c, c );
			RegPrimMembers( c );
			F<char, bool>( Char, "IsDigit", Char, Bool, char.IsDigit );
			F<char, bool>( Char, "IsLetter", Char, Bool, char.IsLetter );
			F<char, bool>( Char, "IsLetterOrDigit", Char, Bool, char.IsLetterOrDigit );
			F<char, bool>( Char, "IsWhiteSpace", Char, Bool, char.IsWhiteSpace );
			F<char, bool>( Char, "IsUpper", Char, Bool, char.IsUpper );
			F<char, bool>( Char, "IsLower", Char, Bool, char.IsLower );
			F<char, bool>( Char, "IsPunctuation", Char, Bool, char.IsPunctuation );
			F<char, bool>( Char, "IsNumber", Char, Bool, char.IsNumber );
			F<char, bool>( Char, "IsControl", Char, Bool, char.IsControl );
			F<char, char>( Char, "ToUpper", Char, Char, char.ToUpperInvariant );
			F<char, char>( Char, "ToLower", Char, Char, char.ToLowerInvariant );
			F<char, char>( Char, "ToUpperInvariant", Char, Char, char.ToUpperInvariant );
			F<char, char>( Char, "ToLowerInvariant", Char, Char, char.ToLowerInvariant );
			F<char, double>( Char, "GetNumericValue", Char, Double, char.GetNumericValue );
			F<string, int, bool>( Char, "IsDigit", Str, Int, Bool, ( s, i ) => char.IsDigit( s, i ) );
			F<string, int, bool>( Char, "IsLetter", Str, Int, Bool, ( s, i ) => char.IsLetter( s, i ) );
			F<string, int, bool>( Char, "IsWhiteSpace", Str, Int, Bool, ( s, i ) => char.IsWhiteSpace( s, i ) );
		}

		// ---- Floating point: constants and tests
		foreach ( var k in new[] { UdonNumKind.Single, UdonNumKind.Double } )
		{
			var T = UdonNum.UdonName( k );
			bool f = k == UdonNumKind.Single;
			RegPrimTest( T, "IsNaN", k, double.IsNaN );
			RegPrimTest( T, "IsInfinity", k, double.IsInfinity );
			RegPrimTest( T, "IsPositiveInfinity", k, double.IsPositiveInfinity );
			RegPrimTest( T, "IsNegativeInfinity", k, double.IsNegativeInfinity );
			RegPrimTest( T, "IsFinite", k, double.IsFinite );
			SG<object>( T, "NaN", T, () => f ? (object)float.NaN : double.NaN );
			SG<object>( T, "PositiveInfinity", T, () => f ? (object)float.PositiveInfinity : double.PositiveInfinity );
			SG<object>( T, "NegativeInfinity", T, () => f ? (object)float.NegativeInfinity : double.NegativeInfinity );
			SG<object>( T, "Epsilon", T, () => f ? (object)float.Epsilon : double.Epsilon );
		}

		// ---- SystemConvert: 14 targets × 15 sources
		foreach ( var target in ConvertKinds )
		{
			var method = "To" + (target == UdonNumKind.Boolean ? "Boolean" : UdonNum.UdonName( target ).Substring( 6 ));
			var ret = UdonNum.UdonName( target );
			foreach ( var src in ConvertKinds )
				RegConvert( method, src, target, ret );
			RegConvert( method, UdonNumKind.Object, target, ret );
		}
		// Convert.ToString(value, IFormatProvider) is not exposed; Convert.ToInt32(string, base) is:
		F<string, int, int>( "SystemConvert", "ToInt32", Str, Int, Int, ( s, b ) => Convert.ToInt32( s, b ) );
		F<string, int, long>( "SystemConvert", "ToInt64", Str, Int, Long, ( s, b ) => Convert.ToInt64( s, b ) );
		F<int, int, string>( "SystemConvert", "ToString", Int, Int, Str, ( v, b ) => Convert.ToString( v, b ) );
		F<long, int, string>( "SystemConvert", "ToString", Long, Int, Str, ( v, b ) => Convert.ToString( v, b ) );
		F<byte[], string>( "SystemConvert", "ToBase64String", "SystemByteArray", Str, Convert.ToBase64String );
		F<string, byte[]>( "SystemConvert", "FromBase64String", Str, "SystemByteArray", Convert.FromBase64String );
	}

	static void RegConvert( string method, UdonNumKind src, UdonNumKind target, string ret )
	{
		var s = Sig( "SystemConvert", method, ret, UdonNum.UdonName( src ) );
		Reg( s, 2, ( vm, a ) => vm.Set( a[1], UdonNum.ConvertTo( target, vm[a[0]] ) ) );
	}

	static void RegPrimTest( string T, string name, UdonNumKind k, Func<double, bool> test )
	{
		Reg( Sig( T, name, Bool, T ), 2, ( vm, a ) => vm.Set( a[1], test( UdonNum.ToF64( vm[a[0]] ) ) ) );
	}

	/// <summary>Members shared by every primitive: ToString, Equals, GetHashCode, CompareTo, Parse, TryParse, MinValue/MaxValue.</summary>
	static void RegPrimMembers( UdonNumKind k )
	{
		var T = UdonNum.UdonName( k );
		Reg( Sig( T, "ToString", Str ), 2, ( vm, a ) => vm.Set( a[1], UdonNum.ToStr( vm[a[0]] ) ) );
		Reg( Sig( T, "ToString", Str, Str ), 3, ( vm, a ) => vm.Set( a[2], UdonNum.ToStr( vm[a[0]], vm.GetString( a[1] ) ) ) );
		Reg( Sig( T, "Equals", Bool, Obj ), 3, ( vm, a ) => vm.Set( a[2], ObjEquals( UdonNum.ConvertTo( k, vm[a[0]] ), vm[a[1]] ) ) );
		Reg( Sig( T, "Equals", Bool, T ), 3, ( vm, a ) => vm.Set( a[2], UdonNum.Compare( UdonNum.Cmp.Eq, vm[a[0]], vm[a[1]], k ) ) );
		Reg( Sig( T, "GetHashCode", Int ), 2, ( vm, a ) => vm.Set( a[1], vm[a[0]]?.GetHashCode() ?? 0 ) );
		Reg( Sig( T, "CompareTo", Int, T ), 3, ( vm, a ) => vm.Set( a[2], CompareObj( UdonNum.ConvertTo( k, vm[a[0]] ), UdonNum.ConvertTo( k, vm[a[1]] ) ) ) );
		Reg( Sig( T, "CompareTo", Int, Obj ), 3, ( vm, a ) => vm.Set( a[2], CompareObj( vm[a[0]], vm[a[1]] ) ) );
		Reg( Sig( T, "GetType", SType ), 2, ( vm, a ) => vm.Set( a[1], new VRC2Sbox.TypeRef { Name = UdonTypes.ByUdon( T )?.NetName ?? "System.Object" } ) );
		Reg( Sig( T, "Parse", T, Str ), 2, ( vm, a ) => vm.Set( a[1], UdonNum.Parse( k, vm.GetString( a[0] ) ) ) );
		Reg( Sig( T, "TryParse", Bool, Str, T + "Ref" ), 3, ( vm, a ) =>
		{
			bool ok = UdonNum.TryParse( k, vm.GetString( a[0] ), out var r );
			vm.Set( a[1], r );
			vm.Set( a[2], ok );
		} );

		object min = null, max = null;
		switch ( k )
		{
			case UdonNumKind.SByte: min = sbyte.MinValue; max = sbyte.MaxValue; break;
			case UdonNumKind.Byte: min = byte.MinValue; max = byte.MaxValue; break;
			case UdonNumKind.Int16: min = short.MinValue; max = short.MaxValue; break;
			case UdonNumKind.UInt16: min = ushort.MinValue; max = ushort.MaxValue; break;
			case UdonNumKind.Int32: min = int.MinValue; max = int.MaxValue; break;
			case UdonNumKind.UInt32: min = uint.MinValue; max = uint.MaxValue; break;
			case UdonNumKind.Int64: min = long.MinValue; max = long.MaxValue; break;
			case UdonNumKind.UInt64: min = ulong.MinValue; max = ulong.MaxValue; break;
			case UdonNumKind.Single: min = float.MinValue; max = float.MaxValue; break;
			case UdonNumKind.Double: min = double.MinValue; max = double.MaxValue; break;
			case UdonNumKind.Char: min = char.MinValue; max = char.MaxValue; break;
		}
		if ( min != null )
		{
			var mn = min; var mx = max;
			Reg( Sig( T, "get_MinValue", T ), 1, ( vm, a ) => vm.Set( a[0], mn ) );
			Reg( Sig( T, "get_MaxValue", T ), 1, ( vm, a ) => vm.Set( a[0], mx ) );
		}
	}

	static void RegPrimOp( string op, UdonNumKind left, UdonNumKind right, UdonNumKind ret )
	{
		var s = Sig( UdonNum.UdonName( left ), op, UdonNum.UdonName( ret ), UdonNum.UdonName( left ), UdonNum.UdonName( right ) );
		var e = BuildPrimBinary( s, op, left, right, ret );
		if ( e != null ) _table[s] = e;
	}

	static void RegPrimUnary( string op, UdonNumKind k, UdonNumKind ret )
	{
		var s = Sig( UdonNum.UdonName( k ), op, UdonNum.UdonName( ret ), UdonNum.UdonName( k ) );
		var e = BuildPrimUnary( s, op, k, ret );
		if ( e != null ) _table[s] = e;
	}

	static UdonExtern BuildPrimBinary( string s, string op, UdonNumKind left, UdonNumKind right, UdonNumKind ret )
	{
		var domain = (left == UdonNumKind.Boolean && right == UdonNumKind.Boolean) ? UdonNumKind.Boolean : UdonNum.Promote( left, right );

		// int/float fast paths (the most frequent)
		if ( left == UdonNumKind.Int32 && right == UdonNumKind.Int32 && ret == UdonNumKind.Int32 )
		{
			switch ( op )
			{
				case "op_Addition": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], unchecked(vm.GetInt( a[0] ) + vm.GetInt( a[1] )) ) );
				case "op_Subtraction": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], unchecked(vm.GetInt( a[0] ) - vm.GetInt( a[1] )) ) );
				case "op_Multiply": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], unchecked(vm.GetInt( a[0] ) * vm.GetInt( a[1] )) ) );
			}
		}
		if ( left == UdonNumKind.Single && right == UdonNumKind.Single && ret == UdonNumKind.Single )
		{
			switch ( op )
			{
				case "op_Addition": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetFloat( a[0] ) + vm.GetFloat( a[1] ) ) );
				case "op_Subtraction": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetFloat( a[0] ) - vm.GetFloat( a[1] ) ) );
				case "op_Multiply": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetFloat( a[0] ) * vm.GetFloat( a[1] ) ) );
				case "op_Division": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetFloat( a[0] ) / vm.GetFloat( a[1] ) ) );
			}
		}
		if ( left == UdonNumKind.Int32 && right == UdonNumKind.Int32 && ret == UdonNumKind.Boolean )
		{
			switch ( op )
			{
				case "op_LessThan": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetInt( a[0] ) < vm.GetInt( a[1] ) ) );
				case "op_GreaterThan": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetInt( a[0] ) > vm.GetInt( a[1] ) ) );
				case "op_LessThanOrEqual": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetInt( a[0] ) <= vm.GetInt( a[1] ) ) );
				case "op_GreaterThanOrEqual": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetInt( a[0] ) >= vm.GetInt( a[1] ) ) );
				case "op_Equality": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetInt( a[0] ) == vm.GetInt( a[1] ) ) );
				case "op_Inequality": return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetInt( a[0] ) != vm.GetInt( a[1] ) ) );
			}
		}

		UdonNum.Op arith;
		switch ( op )
		{
			case "op_Addition": arith = UdonNum.Op.Add; break;
			case "op_Subtraction": arith = UdonNum.Op.Sub; break;
			case "op_Multiply": arith = UdonNum.Op.Mul; break;
			case "op_Division": arith = UdonNum.Op.Div; break;
			case "op_Remainder":
			case "op_Modulus": arith = UdonNum.Op.Rem; break;
			case "op_LogicalAnd":
			case "op_BitwiseAnd": arith = UdonNum.Op.And; break;
			case "op_LogicalOr":
			case "op_BitwiseOr": arith = UdonNum.Op.Or; break;
			case "op_LogicalXor":
			case "op_ExclusiveOr": arith = UdonNum.Op.Xor; break;
			case "op_LeftShift": arith = UdonNum.Op.Shl; domain = UdonNum.PromoteUnary( left ); break;
			case "op_RightShift": arith = UdonNum.Op.Shr; domain = UdonNum.PromoteUnary( left ); break;
			case "op_ConditionalAnd":
				return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetBool( a[0] ) && vm.GetBool( a[1] ) ) );
			case "op_ConditionalOr":
				return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], vm.GetBool( a[0] ) || vm.GetBool( a[1] ) ) );
			default:
			{
				UdonNum.Cmp cmp;
				switch ( op )
				{
					case "op_Equality": cmp = UdonNum.Cmp.Eq; break;
					case "op_Inequality": cmp = UdonNum.Cmp.Ne; break;
					case "op_LessThan": cmp = UdonNum.Cmp.Lt; break;
					case "op_LessThanOrEqual": cmp = UdonNum.Cmp.Le; break;
					case "op_GreaterThan": cmp = UdonNum.Cmp.Gt; break;
					case "op_GreaterThanOrEqual": cmp = UdonNum.Cmp.Ge; break;
					default: return null;
				}
				return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], UdonNum.Compare( cmp, vm[a[0]], vm[a[1]], domain ) ) );
			}
		}
		var d = domain;
		return new UdonExtern( s, 3, ( vm, a ) => vm.Set( a[2], UdonNum.Binary( arith, vm[a[0]], vm[a[1]], d, ret ) ) );
	}

	static UdonExtern BuildPrimUnary( string s, string op, UdonNumKind k, UdonNumKind ret )
	{
		switch ( op )
		{
			case "op_UnaryMinus":
			case "op_UnaryNegation":
				if ( k == UdonNumKind.Boolean ) return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], !vm.GetBool( a[0] ) ) );
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], UdonNum.Negate( vm[a[0]], ret ) ) );
			case "op_LogicalNot":
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], !vm.GetBool( a[0] ) ) );
			case "op_UnaryPlus":
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], UdonNum.ConvertTo( ret, vm[a[0]] ) ) );
			case "op_OnesComplement":
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], UdonNum.Complement( vm[a[0]], ret ) ) );
			case "op_Increment":
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], UdonNum.Increment( vm[a[0]], ret, 1 ) ) );
			case "op_Decrement":
				return new UdonExtern( s, 2, ( vm, a ) => vm.Set( a[1], UdonNum.Increment( vm[a[0]], ret, -1 ) ) );
		}
		return null;
	}

	/// <summary>Dynamic family: primitive operator or SystemConvert with a type combination that was not pre-registered.</summary>
	static UdonExtern ResolvePrimitiveDynamic( UdonExternSignature sig )
	{
		var tk = UdonNum.FromUdonName( sig.TypeName );
		if ( sig.TypeName == "SystemConvert" && sig.Params.Length == 1 && sig.Method.StartsWith( "To", StringComparison.Ordinal ) )
		{
			var target = UdonNum.FromUdonName( sig.Return );
			if ( target == UdonNumKind.None ) return null;
			return new UdonExtern( sig.Full, 2, ( vm, a ) => vm.Set( a[1], UdonNum.ConvertTo( target, vm[a[0]] ) ) );
		}
		if ( tk == UdonNumKind.None || tk == UdonNumKind.String || tk == UdonNumKind.Object || !sig.IsOperator ) return null;

		var ret = UdonNum.FromUdonName( sig.Return );
		if ( ret == UdonNumKind.None ) return null;
		if ( sig.Params.Length == 2 )
		{
			var l = UdonNum.FromUdonName( sig.Params[0] );
			var r = UdonNum.FromUdonName( sig.Params[1] );
			if ( l == UdonNumKind.None || r == UdonNumKind.None ) return null;
			return BuildPrimBinary( sig.Full, sig.Method, l, r, ret );
		}
		if ( sig.Params.Length == 1 )
		{
			var p = UdonNum.FromUdonName( sig.Params[0] );
			if ( p == UdonNumKind.None ) return null;
			if ( sig.Method == "op_Implicit" || sig.Method == "op_Explicit" )
				return new UdonExtern( sig.Full, 2, ( vm, a ) => vm.Set( a[1], UdonNum.FromF64OrI64( ret, vm[a[0]] ) ) );
			return BuildPrimUnary( sig.Full, sig.Method, p, ret );
		}
		return null;
	}
}

public static partial class UdonNum
{
	/// <summary>Explicit C# cast (truncation, wrap) to <paramref name="k"/>.</summary>
	public static object FromF64OrI64( UdonNumKind k, object v )
	{
		var src = KindOf( v );
		if ( IsFloat( src ) ) return FromF64( k, ToF64( v ) );
		if ( src == UdonNumKind.UInt64 ) return FromU64( k, ToU64( v ) );
		return FromI64( k, ToI64( v ) );
	}
}
