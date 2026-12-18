using System;
using System.Collections;

namespace VRC2Sbox.Udon;

// Array families: in Udon an array type is written "<Type>Array" (SystemSingleArray, UnityEngineGameObjectArray…).
public static partial class UdonExterns
{
	static void RegisterArrays()
	{
		foreach ( var elem in UdonTypes.ElementTypes )
		{
			foreach ( var e in BuildArrayFamily( elem.UdonName, elem ) )
				_table[e.Signature] = e;
		}

		// System.Array (static and untyped instance)
		F<Array, object, int>( SArray, "IndexOf", SArray, Obj, Int, ( arr, v ) => IndexOf( arr, v, 0 ) );
		F<Array, object, int, int>( SArray, "IndexOf", SArray, Obj, Int, Int, IndexOf );
		F<Array, object, int>( SArray, "LastIndexOf", SArray, Obj, Int, LastIndexOf );
		SA<Array, Array, int>( SArray, "Copy", SArray, SArray, Int, ( s, d, n ) => CopyArray( s, 0, d, 0, n ) );
		SA<Array, int, Array, int, int>( SArray, "Copy", SArray, Int, SArray, Int, Int, CopyArray );
		SA<Array>( SArray, "Reverse", SArray, arr => ReverseArray( arr, 0, arr.Length ) );
		SA<Array, int, int>( SArray, "Reverse", SArray, Int, Int, ReverseArray );
		SA<Array, int, int>( SArray, "Clear", SArray, Int, Int, ( arr, i, n ) => Array.Clear( arr, i, n ) );
		SA<Array>( SArray, "Sort", SArray, SortArray );
		SA<Array, int, int>( SArray, "Sort", SArray, Int, Int, ( arr, i, n ) => SortArray( arr, i, n ) );
		G<Array, int>( SArray, "Length", Int, arr => arr.Length );
		G<Array, long>( SArray, "LongLength", Long, arr => arr.LongLength );
		G<Array, int>( SArray, "Rank", Int, arr => arr.Rank );
		M<Array, int, object>( SArray, "GetValue", Int, Obj, ( arr, i ) => UdonTypes.GetArrayElement( arr, i ) );
		A<Array, object, int>( SArray, "SetValue", Obj, Int, ( arr, v, i ) => UdonTypes.SetArrayElement( arr, i, v ) );
		M<Array, object>( SArray, "Clone", Obj, arr => arr.Clone() );
		M<Array, int, int>( SArray, "GetLength", Int, Int, ( arr, d ) => arr.GetLength( d ) );
		A<Array, Array, int>( SArray, "CopyTo", SArray, Int, ( arr, dst, i ) => CopyArray( arr, 0, dst, i, arr.Length ) );
		F<Array, object, bool>( SArray, "Exists", SArray, Obj, Bool, ( arr, v ) => IndexOf( arr, v, 0 ) >= 0 );
	}

	/// <summary>Members of an array type "&lt;Elem&gt;Array"; <paramref name="elem"/> may be null (→ object[]).</summary>
	static UdonExtern[] BuildArrayFamily( string elemUdon, UdonTypeInfo elem )
	{
		string at = elemUdon + "Array";
		Func<int, Array> make = elem != null && !elem.IsEnum ? elem.NewArray : (elem != null ? ( n => new int[n] ) : ( n => new object[n] ));
		return new[]
		{
			new UdonExtern( Sig( at, "ctor", at, Int ), 2, ( vm, a ) => vm.Set( a[1], make( vm.GetInt( a[0] ) ) ) ),
			new UdonExtern( Sig( at, "Get", elemUdon, Int ), 3, ( vm, a ) => vm.Set( a[2], ArrGet( vm, a[0], vm.GetInt( a[1] ) ) ) ),
			new UdonExtern( Sig( at, "Set", Void, Int, elemUdon ), 3, ( vm, a ) => ArrSet( vm, a[0], vm.GetInt( a[1] ), vm[a[2]] ) ),
			new UdonExtern( Sig( at, "get_Length", Int ), 2, ( vm, a ) => vm.Set( a[1], ArrOf( vm, a[0] ).Length ) ),
			new UdonExtern( Sig( at, "get_LongLength", Long ), 2, ( vm, a ) => vm.Set( a[1], ArrOf( vm, a[0] ).LongLength ) ),
			new UdonExtern( Sig( at, "get_Rank", Int ), 2, ( vm, a ) => vm.Set( a[1], ArrOf( vm, a[0] ).Rank ) ),
			new UdonExtern( Sig( at, "GetValue", Obj, Int ), 3, ( vm, a ) => vm.Set( a[2], ArrGet( vm, a[0], vm.GetInt( a[1] ) ) ) ),
			new UdonExtern( Sig( at, "SetValue", Void, Obj, Int ), 3, ( vm, a ) => ArrSet( vm, a[0], vm.GetInt( a[2] ), vm[a[1]] ) ),
			new UdonExtern( Sig( at, "Clone", Obj ), 2, ( vm, a ) => vm.Set( a[1], ArrOf( vm, a[0] ).Clone() ) ),
			new UdonExtern( Sig( at, "GetLength", Int, Int ), 3, ( vm, a ) => vm.Set( a[2], ArrOf( vm, a[0] ).GetLength( vm.GetInt( a[1] ) ) ) ),
			new UdonExtern( Sig( at, "CopyTo", Void, SArray, Int ), 3, ( vm, a ) =>
			{
				var src = ArrOf( vm, a[0] );
				CopyArray( src, 0, vm[a[1]] as Array, vm.GetInt( a[2] ), src.Length );
			} ),
			new UdonExtern( Sig( at, "Equals", Bool, Obj ), 3, ( vm, a ) => vm.Set( a[2], ReferenceEquals( vm[a[0]], vm[a[1]] ) ) ),
			new UdonExtern( Sig( at, "GetHashCode", Int ), 2, ( vm, a ) => vm.Set( a[1], vm[a[0]]?.GetHashCode() ?? 0 ) ),
			new UdonExtern( Sig( at, "ToString", Str ), 2, ( vm, a ) => vm.Set( a[1], (elem?.NetName ?? "System.Object") + "[]" ) ),
			new UdonExtern( Sig( at, "GetType", SType ), 2, ( vm, a ) => vm.Set( a[1], new VRC2Sbox.TypeRef { Name = (elem?.NetName ?? "System.Object") + "[]" } ) ),
		};
	}

	static UdonExtern ResolveArrayDynamic( UdonExternSignature sig )
	{
		var elemUdon = sig.ArrayElementType;
		var elem = UdonTypes.ByUdon( elemUdon );
		foreach ( var e in BuildArrayFamily( elemUdon, elem ) )
		{
			// Match by method name + parameter count (the exact type names may differ)
			var es = UdonExternSignature.Parse( e.Signature );
			if ( es.Method == sig.Method && es.Params.Length == sig.Params.Length )
				return new UdonExtern( sig.Full, e.Arity, e.Fn );
		}
		return null;
	}

	static Array ArrOf( UdonVm vm, uint addr )
	{
		var v = vm[addr];
		if ( v is Array arr ) return arr;
		if ( v == null ) throw new NullReferenceException( "Null array" );
		throw new InvalidCastException( "Not an array: " + UdonTypes.RuntimeTypeName( v ) );
	}

	static object ArrGet( UdonVm vm, uint addr, int i )
	{
		var arr = ArrOf( vm, addr );
		if ( arr is object[] oa ) return oa[i];
		if ( arr is float[] fa ) return fa[i];
		if ( arr is int[] ia ) return ia[i];
		return UdonTypes.GetArrayElement( arr, i );
	}

	static void ArrSet( UdonVm vm, uint addr, int i, object v )
	{
		var arr = ArrOf( vm, addr );
		if ( arr is object[] oa ) { oa[i] = v; return; }
		if ( arr is float[] fa ) { fa[i] = v is float f ? f : (float)UdonNum.ToF64( v ); return; }
		if ( arr is int[] ia ) { ia[i] = v is int n ? n : UdonNum.ToInt32Loose( v ); return; }
		UdonTypes.SetArrayElement( arr, i, v );
	}

	static int IndexOf( Array arr, object v, int start )
	{
		if ( arr == null ) throw new ArgumentNullException( "array" );
		for ( int i = Math.Max( 0, start ); i < arr.Length; i++ )
			if ( ObjEquals( UdonTypes.GetArrayElement( arr, i ), v ) || OpEquals( UdonTypes.GetArrayElement( arr, i ), v ) ) return i;
		return -1;
	}

	static int LastIndexOf( Array arr, object v )
	{
		if ( arr == null ) throw new ArgumentNullException( "array" );
		for ( int i = arr.Length - 1; i >= 0; i-- )
			if ( ObjEquals( UdonTypes.GetArrayElement( arr, i ), v ) || OpEquals( UdonTypes.GetArrayElement( arr, i ), v ) ) return i;
		return -1;
	}

	static void CopyArray( Array src, int srcIndex, Array dst, int dstIndex, int length )
	{
		if ( src == null || dst == null ) throw new ArgumentNullException( "array" );
		if ( srcIndex < 0 || dstIndex < 0 || length < 0 || srcIndex + length > src.Length || dstIndex + length > dst.Length )
			throw new ArgumentOutOfRangeException( "length" );
		// Element-by-element copy with conversion (Array.Copy refuses narrowing conversions)
		if ( ReferenceEquals( src, dst ) && srcIndex < dstIndex )
		{
			for ( int i = length - 1; i >= 0; i-- )
				UdonTypes.SetArrayElement( dst, dstIndex + i, UdonTypes.GetArrayElement( src, srcIndex + i ) );
		}
		else
		{
			for ( int i = 0; i < length; i++ )
				UdonTypes.SetArrayElement( dst, dstIndex + i, UdonTypes.GetArrayElement( src, srcIndex + i ) );
		}
	}

	static void ReverseArray( Array arr, int index, int length )
	{
		int i = index, j = index + length - 1;
		while ( i < j )
		{
			var t = UdonTypes.GetArrayElement( arr, i );
			UdonTypes.SetArrayElement( arr, i, UdonTypes.GetArrayElement( arr, j ) );
			UdonTypes.SetArrayElement( arr, j, t );
			i++; j--;
		}
	}

	static void SortArray( Array arr ) => SortArray( arr, 0, arr.Length );

	static void SortArray( Array arr, int index, int length )
	{
		var tmp = new object[length];
		for ( int i = 0; i < length; i++ ) tmp[i] = UdonTypes.GetArrayElement( arr, index + i );
		Array.Sort( tmp, ( x, y ) => CompareObj( x, y ) );
		for ( int i = 0; i < length; i++ ) UdonTypes.SetArrayElement( arr, index + i, tmp[i] );
	}
}
