using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace VRC2Sbox.Udon;

/// <summary>Synced variable declared by the program.</summary>
public sealed class UdonSyncedVar
{
	public string Name;
	public string Interpolation; // None | Linear | Smooth
}

/// <summary>
/// Udon program loaded from a <c>*.udonprog.json</c> (§5), shared by all the instances
/// (UdonBehaviours) that use it. The bytecode is pre-decoded into an instruction array indexed by
/// word (pc / 4) and each EXTERN is resolved only once (cache keyed by heap address).
/// </summary>
public sealed class UdonProgramData
{
	public const byte OP_NOP = 0, OP_PUSH = 1, OP_POP = 2, OP_JUMP_IF_FALSE = 4, OP_JUMP = 5, OP_EXTERN = 6,
		OP_ANNOTATION = 7, OP_JUMP_INDIRECT = 8, OP_COPY = 9;
	/// <summary>Marks a word that is an instruction's operand (not the start of an instruction).</summary>
	public const byte OP_OPERAND = 0xFE;
	public const byte OP_INVALID = 0xFF;
	public const uint HALT = 0xFFFFFFFC;

	public string Name = "";
	public string SourcePath = "";
	public byte[] Bytecode = Array.Empty<byte>();
	public int HeapCapacity;

	/// <summary>Encoded initial values, indexed by address (null if absent).</summary>
	public JsonNode[] HeapValues = Array.Empty<JsonNode>();
	/// <summary>Declared .NET type of each address (null if unknown).</summary>
	public string[] HeapTypes = Array.Empty<string>();

	public readonly Dictionary<string, uint> Symbols = new( StringComparer.Ordinal );
	public readonly HashSet<string> Exported = new( StringComparer.Ordinal );
	public readonly Dictionary<string, uint> EntryPoints = new( StringComparer.Ordinal );
	public readonly List<UdonSyncedVar> Synced = new();

	// --- Pre-decoded bytecode (indexed by word) ---
	public byte[] Ops = Array.Empty<byte>();
	public uint[] Operands = Array.Empty<uint>();
	/// <summary>Resolved extern for each EXTERN instruction (null elsewhere).</summary>
	public UdonExtern[] Externs = Array.Empty<UdonExtern>();
	/// <summary>Number of addresses to pop for each EXTERN instruction.</summary>
	public int[] ExternArity = Array.Empty<int>();
	public uint CodeLength => (uint)Bytecode.Length;

	/// <summary>Extern cache keyed by heap address (the signature is a string constant in the heap).</summary>
	readonly Dictionary<uint, UdonExtern> _externByAddr = new();

	static readonly Dictionary<string, UdonProgramData> _cache = new( StringComparer.OrdinalIgnoreCase );

	/// <summary>Loads (with caching) a program from the mounted file system. Null on failure (logged).</summary>
	public static UdonProgramData Load( string path )
	{
		if ( string.IsNullOrEmpty( path ) ) return null;
		if ( _cache.TryGetValue( path, out var p ) ) return p;
		try
		{
			var text = Sandbox.FileSystem.Mounted.ReadAllText( path );
			if ( string.IsNullOrEmpty( text ) )
			{
				Log.Error( $"[VRC2Sbox] Udon program not found or empty: {path}" );
				_cache[path] = null;
				return null;
			}
			p = Parse( text, path );
		}
		catch ( Exception e )
		{
			Log.Error( $"[VRC2Sbox] Failed to load Udon program {path}: {e.Message}" );
			p = null;
		}
		_cache[path] = p;
		return p;
	}

	public static void ClearCache() => _cache.Clear();

	/// <summary>Parses a program's JSON (§5) and pre-decodes the bytecode.</summary>
	public static UdonProgramData Parse( string json, string sourcePath = "" )
	{
		var root = JsonNode.Parse( json )?.AsObject() ?? throw new FormatException( "Empty JSON" );
		var fmt = (string)root["format"];
		if ( fmt != null && !fmt.StartsWith( "udonprog/", StringComparison.Ordinal ) )
			Log.Warning( $"[VRC2Sbox] Unexpected program format '{fmt}' ({sourcePath})" );

		var p = new UdonProgramData
		{
			Name = (string)root["name"] ?? "UdonProgram",
			SourcePath = sourcePath ?? "",
		};

		var b64 = (string)root["bytecode"] ?? "";
		p.Bytecode = b64.Length == 0 ? Array.Empty<byte>() : Convert.FromBase64String( b64 );

		int cap = root["heapCapacity"] != null ? root["heapCapacity"].GetValue<int>() : 0;
		uint maxAddr = 0;
		var heap = root["heap"] as JsonArray;
		if ( heap != null )
			foreach ( var e in heap )
				if ( e?["addr"] != null ) maxAddr = Math.Max( maxAddr, e["addr"].GetValue<uint>() + 1 );
		if ( root["symbols"] is JsonObject symsForCap )
			foreach ( var kv in symsForCap )
				if ( kv.Value != null ) maxAddr = Math.Max( maxAddr, kv.Value.GetValue<uint>() + 1 );
		p.HeapCapacity = Math.Max( cap, (int)maxAddr );

		p.HeapValues = new JsonNode[p.HeapCapacity];
		p.HeapTypes = new string[p.HeapCapacity];
		if ( heap != null )
		{
			foreach ( var e in heap )
			{
				if ( e == null || e["addr"] == null ) continue;
				uint a = e["addr"].GetValue<uint>();
				p.HeapTypes[a] = (string)e["type"];
				p.HeapValues[a] = e["value"];
			}
		}

		if ( root["symbols"] is JsonObject syms )
			foreach ( var kv in syms )
				if ( kv.Value != null ) p.Symbols[kv.Key] = kv.Value.GetValue<uint>();

		if ( root["exported"] is JsonArray exp )
			foreach ( var e in exp )
				if ( e != null ) p.Exported.Add( (string)e );

		if ( root["entryPoints"] is JsonObject eps )
			foreach ( var kv in eps )
				if ( kv.Value != null ) p.EntryPoints[kv.Key] = kv.Value.GetValue<uint>();

		if ( root["synced"] is JsonArray syn )
			foreach ( var e in syn )
			{
				if ( e == null ) continue;
				if ( e is JsonValue ) { p.Synced.Add( new UdonSyncedVar { Name = (string)e, Interpolation = "None" } ); continue; }
				p.Synced.Add( new UdonSyncedVar { Name = (string)e["name"], Interpolation = (string)e["interp"] ?? "None" } );
			}

		p.Predecode();
		return p;
	}

	/// <summary>Reads the string constant at an address (extern signatures).</summary>
	public string HeapString( uint addr )
	{
		if ( addr >= HeapValues.Length ) return null;
		var n = HeapValues[addr];
		if ( n is JsonObject o ) return (string)o["v"];
		if ( n is JsonValue v && v.TryGetValue<string>( out var s ) ) return s;
		return null;
	}

	static uint ReadWord( byte[] b, int offset ) =>
		((uint)b[offset] << 24) | ((uint)b[offset + 1] << 16) | ((uint)b[offset + 2] << 8) | b[offset + 3];

	static bool HasOperand( uint op ) =>
		op == OP_PUSH || op == OP_JUMP_IF_FALSE || op == OP_JUMP || op == OP_EXTERN || op == OP_ANNOTATION || op == OP_JUMP_INDIRECT;

	void Predecode()
	{
		int words = Bytecode.Length / 4;
		Ops = new byte[words];
		Operands = new uint[words];
		Externs = new UdonExtern[words];
		ExternArity = new int[words];
		for ( int i = 0; i < words; i++ ) Ops[i] = OP_INVALID;

		var starts = new List<int>( words );
		int w = 0;
		while ( w < words )
		{
			uint op = ReadWord( Bytecode, w * 4 );
			if ( op > OP_COPY || op == 3 )
			{
				Log.Warning( $"[VRC2Sbox] {Name}: unknown opcode {op} at 0x{w * 4:X}" );
				Ops[w] = OP_INVALID;
				w++;
				continue;
			}
			Ops[w] = (byte)op;
			starts.Add( w );
			if ( HasOperand( op ) )
			{
				if ( w + 1 < words )
				{
					Operands[w] = ReadWord( Bytecode, (w + 1) * 4 );
					Ops[w + 1] = OP_OPERAND;
				}
				w += 2;
			}
			else w++;
		}

		// One-time extern resolution (cache keyed by heap address) + arity
		for ( int k = 0; k < starts.Count; k++ )
		{
			int i = starts[k];
			if ( Ops[i] != OP_EXTERN ) continue;
			uint addr = Operands[i];
			if ( !_externByAddr.TryGetValue( addr, out var ext ) )
			{
				var sig = HeapString( addr );
				ext = UdonExterns.Resolve( sig ?? $"<invalid@{addr}>" );
				_externByAddr[addr] = ext;
			}
			Externs[i] = ext;

			// Number of contiguous PUSHes preceding the EXTERN (the Udon compiler emits them right before it).
			int pushes = 0;
			for ( int j = k - 1; j >= 0 && Ops[starts[j]] == OP_PUSH; j-- ) pushes++;
			ExternArity[i] = ext.Arity >= 0 ? ext.Arity : pushes;
			if ( ext.Arity >= 0 && ext.Arity > pushes && ext.Known )
				UdonExterns.WarnOnce( "arity:" + ext.Signature,
					$"[Udon] {Name}: arity {ext.Arity} expected for {ext.Signature}, {pushes} PUSH found at 0x{i * 4:X} (keeping {ext.Arity})." );
		}
	}

	public bool TryGetSymbol( string name, out uint addr ) => Symbols.TryGetValue( name, out addr );
}
