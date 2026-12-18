using System;
using System.Collections.Generic;

namespace VRC2Sbox.Udon;

/// <summary>
/// Udon virtual machine (§5): <c>object[]</c> heap, <c>uint</c> address stack, pre-decoded bytecode.
/// One instance per UdonBehaviour; the <see cref="UdonProgramData"/> is shared.
/// All values are in Unity space (the shim converts at the boundaries).
/// </summary>
public sealed class UdonVm : IVrcProgram
{
	/// <summary>Per-event safety limit (§5).</summary>
	public static int InstructionLimit = 10_000_000;

	/// <summary>If true, an exception halts the program permanently (VRChat behavior). Otherwise it is logged and the next events still run.</summary>
	public static bool HaltOnException = false;

	/// <summary>Maximum depth of nested calls (SendCustomEvent on itself, etc.).</summary>
	public static int MaxReentrancy = 64;

	public readonly UdonProgramData Data;
	public object[] Heap;
	public VrcUdonHost Host { get; private set; }

	/// <summary>Halted after an exception (if <see cref="HaltOnException"/>).</summary>
	public bool Crashed { get; private set; }

	uint[] _stack = new uint[256];
	int _sp;
	int _depth;
	bool _heapReady;
	readonly List<KeyValuePair<uint, string>> _selfRefs = new();

	// Context of the current instruction (for error messages)
	uint _pc;
	string _event = "";

	public string ProgramName => Data?.Name ?? "UdonProgram";

	public UdonVm( UdonProgramData data )
	{
		Data = data ?? throw new ArgumentNullException( nameof( data ) );
		Heap = new object[Math.Max( 1, data.HeapCapacity )];
	}

	// ======================================================================== initialization

	/// <summary>
	/// Decodes the initial heap values (after all objects are created: references are resolved here).
	/// <c>self</c> values are recorded and substituted at <see cref="Bind"/>.
	/// </summary>
	public void InitializeHeap( UdonDecodeContext ctx )
	{
		ctx ??= new UdonDecodeContext();
		var where = ctx.Where;
		_selfRefs.Clear();
		for ( uint a = 0; a < Data.HeapValues.Length; a++ )
		{
			var node = Data.HeapValues[a];
			var type = Data.HeapTypes[a];
			if ( node == null ) { Heap[a] = UdonTypes.DefaultForNet( type ); continue; }
			ctx.Where = where + " @" + a;
			// self is always deferred to Bind so it can be re-resolved (CloneProgram)
			var host = ctx.Host; ctx.Host = null;
			var v = UdonValueDecoder.Decode( node, type, ctx );
			ctx.Host = host;
			if ( v is UdonSelfRef sr ) { _selfRefs.Add( new KeyValuePair<uint, string>( a, sr.Kind ) ); v = null; }
			// {"t":"null"} on a value type (System.Int32…): the type's default, like the Udon heap
			Heap[a] = v ?? UdonTypes.DefaultForNet( type );
		}
		ctx.Where = where;
		_heapReady = true;
		if ( Host != null ) ResolveSelf();
	}

	/// <summary>Binds the program to its owner: substitutes the <c>self</c> values.</summary>
	public void Bind( VrcUdonHost host )
	{
		Host = host;
		if ( !_heapReady ) InitializeHeap( new UdonDecodeContext { Host = null, Where = ProgramName } );
		ResolveSelf();
	}

	void ResolveSelf()
	{
		if ( Host == null ) return;
		foreach ( var kv in _selfRefs )
		{
			try { Heap[kv.Key] = UdonInterop.ResolveSelf( Host, kv.Value ); }
			catch ( Exception e ) { Log.Warning( $"[Udon] {ProgramName}: self({kv.Value}) not resolved: {e.Message}" ); }
		}
	}

	/// <summary>Copy: heap copied (arrays cloned, objects shared), same program, self re-resolved at the next Bind.</summary>
	public IVrcProgram CloneProgram() => CloneProgram( VrcCloneContext.Active ? VrcCloneContext.Remap : null );

	/// <summary>
	/// Copy with optional reference remapping (for Instantiate: a reference to an object in the
	/// source hierarchy must point to its clone).
	/// </summary>
	public UdonVm CloneProgram( Func<object, object> remapReference )
	{
		var c = new UdonVm( Data );
		for ( int i = 0; i < Heap.Length; i++ ) c.Heap[i] = CloneValue( Heap[i], remapReference );
		c._selfRefs.AddRange( _selfRefs );
		c._heapReady = _heapReady;
		return c;
	}

	static object CloneValue( object v, Func<object, object> remap )
	{
		switch ( v )
		{
			case null: return null;
			case string: return v;
			case Array arr:
			{
				var copy = (Array)arr.Clone();
				if ( remap != null && copy is object[] objs )
					for ( int i = 0; i < objs.Length; i++ ) objs[i] = remap( objs[i] ) ?? objs[i];
				else if ( remap != null )
				{
					// Typed reference arrays (GameObject[], Transform[]…)
					for ( int i = 0; i < copy.Length; i++ )
					{
						var e = UdonTypes.GetArrayElement( copy, i );
						if ( e != null && !(e is ValueType) && !(e is string) )
						{
							var r = remap( e );
							if ( r != null && !ReferenceEquals( r, e ) ) UdonTypes.SetArrayElement( copy, i, r );
						}
					}
				}
				return copy;
			}
			case ValueType: return v; // immutable boxes
			default: return remap?.Invoke( v ) ?? v;
		}
	}

	// ======================================================================== IVrcProgram

	public bool HasEvent( string udonEvent ) => udonEvent != null && Data.EntryPoints.ContainsKey( udonEvent );

	public bool HasSyncedVariables => Data.Synced.Count > 0;

	public object GetVariable( string name )
	{
		if ( name != null && Data.Symbols.TryGetValue( name, out var a ) && a < Heap.Length ) return Heap[a];
		return null;
	}

	/// <summary>SetProgramVariable: writes the variable, then fires <c>_onVarChange_&lt;name&gt;</c> if the program defines it.</summary>
	public void SetVariable( string name, object value ) => SetVariable( name, value, true );

	public void SetVariable( string name, object value, bool fireChange )
	{
		if ( name == null || !Data.Symbols.TryGetValue( name, out var a ) || a >= Heap.Length ) return;
		var old = Heap[a];
		var v = UdonTypes.CoerceTo( value, Data.HeapTypes[a] );
		Heap[a] = v;
		if ( fireChange ) FireVarChange( name, old, v );
	}

	/// <summary>Writes a variable without firing any event (used by the loader for publicVars).</summary>
	public bool SetVariableRaw( string name, object value )
	{
		if ( name == null || !Data.Symbols.TryGetValue( name, out var a ) || a >= Heap.Length ) return false;
		Heap[a] = value == null ? UdonTypes.DefaultForNet( Data.HeapTypes[a] ) : UdonTypes.CoerceTo( value, Data.HeapTypes[a] );
		return true;
	}

	public bool HasSymbol( string name ) => name != null && Data.Symbols.ContainsKey( name );
	public bool IsExported( string name ) => name != null && Data.Exported.Contains( name );
	public string GetVariableType( string name ) =>
		name != null && Data.Symbols.TryGetValue( name, out var a ) && a < Data.HeapTypes.Length ? Data.HeapTypes[a] : null;

	void FireVarChange( string name, object oldValue, object newValue )
	{
		var evt = "_onVarChange_" + name;
		if ( !Data.EntryPoints.ContainsKey( evt ) ) return;
		if ( !(newValue is Array) && UdonNum.LooseEquals( oldValue, newValue ) ) return;
		if ( Data.Symbols.TryGetValue( "_old_" + name, out var oa ) && oa < Heap.Length ) Heap[oa] = oldValue;
		else if ( Data.Symbols.TryGetValue( "__old_" + name, out var oa2 ) && oa2 < Heap.Length ) Heap[oa2] = oldValue;
		RunEvent( evt, null );
	}

	public string SerializeSynced()
	{
		var vals = new object[Data.Synced.Count];
		for ( int i = 0; i < vals.Length; i++ ) vals[i] = GetVariable( Data.Synced[i].Name );
		return VrcSyncCodec.Encode( vals );
	}

	public void DeserializeSynced( string payload )
	{
		object[] vals;
		try { vals = VrcSyncCodec.Decode( payload ); }
		catch ( Exception e ) { Log.Warning( $"[Udon] {ProgramName}: unreadable sync state: {e.Message}" ); return; }
		if ( vals == null ) return;
		var changed = new List<(string name, object old, object nv)>();
		for ( int i = 0; i < Data.Synced.Count && i < vals.Length; i++ )
		{
			var name = Data.Synced[i].Name;
			if ( !Data.Symbols.TryGetValue( name, out var a ) || a >= Heap.Length ) continue;
			var old = Heap[a];
			var nv = UdonTypes.CoerceTo( vals[i], Data.HeapTypes[a] );
			Heap[a] = nv;
			changed.Add( (name, old, nv) );
		}
		// Change callbacks fire once all values have been written (like VRChat)
		foreach ( var c in changed ) FireVarChange( c.name, c.old, c.nv );
	}

	// ======================================================================== execution

	public void RunEvent( string udonEvent, object[] args )
	{
		if ( Crashed || udonEvent == null ) return;
		if ( !Data.EntryPoints.TryGetValue( udonEvent, out var entry ) ) return;
		if ( _depth >= MaxReentrancy )
		{
			Log.Warning( $"[Udon] {ProgramName}: recursion too deep on {udonEvent}, ignored." );
			return;
		}

		// Event parameters → symbols (§6)
		if ( args != null && args.Length > 0 && VrcEvents.Params.TryGetValue( udonEvent, out var names ) && names != null )
		{
			for ( int i = 0; i < names.Length && i < args.Length; i++ )
				if ( Data.Symbols.TryGetValue( names[i], out var pa ) && pa < Heap.Length )
					Heap[pa] = args[i];
		}

		var prevEvent = _event;
		var prevPc = _pc;
		int baseSp = _sp;
		_depth++;
		_event = udonEvent;
		try
		{
			Execute( entry );
		}
		catch ( Exception e )
		{
			string sig = "";
			uint wi = _pc >> 2;
			if ( wi < Data.Ops.Length && Data.Ops[wi] == UdonProgramData.OP_EXTERN ) sig = " [" + Data.Externs[wi]?.Signature + "]";
			var where = Host != null ? Host.GameObject?.Name : "?";
			Log.Error( $"[Udon] {ProgramName} ({where}) event {udonEvent} @0x{_pc:X}{sig} : {e.GetType().Name}: {e.Message}" );
			if ( HaltOnException ) Crashed = true;
		}
		finally
		{
			_sp = baseSp;
			_depth--;
			_event = prevEvent;
			_pc = prevPc;
		}
	}

	void Push( uint v )
	{
		if ( _sp >= _stack.Length ) Array.Resize( ref _stack, _stack.Length * 2 );
		_stack[_sp++] = v;
	}

	uint Pop( int floor )
	{
		if ( _sp <= floor ) throw new InvalidOperationException( "Udon stack empty (POP)" );
		return _stack[--_sp];
	}

	void Execute( uint entry )
	{
		var ops = Data.Ops;
		var operands = Data.Operands;
		var heap = Heap;
		uint len = Data.CodeLength;
		int floor = _sp;
		uint pc = entry;
		int budget = InstructionLimit;

		while ( pc != UdonProgramData.HALT && pc < len )
		{
			if ( --budget < 0 )
				throw new InvalidOperationException( $"Limit of {InstructionLimit} instructions reached (infinite loop?)" );
			if ( (pc & 3) != 0 ) throw new InvalidOperationException( $"Unaligned code address 0x{pc:X}" );

			int wi = (int)(pc >> 2);
			_pc = pc;
			switch ( ops[wi] )
			{
				case UdonProgramData.OP_NOP:
					pc += 4;
					break;

				case UdonProgramData.OP_PUSH:
					Push( operands[wi] );
					pc += 8;
					break;

				case UdonProgramData.OP_POP:
					Pop( floor );
					pc += 4;
					break;

				case UdonProgramData.OP_JUMP_IF_FALSE:
				{
					uint addr = Pop( floor );
					var v = heap[addr];
					bool cond = v is bool b ? b : UdonNum.ToBool( v );
					pc = cond ? pc + 8 : operands[wi];
					break;
				}

				case UdonProgramData.OP_JUMP:
					pc = operands[wi];
					break;

				case UdonProgramData.OP_EXTERN:
				{
					var ext = Data.Externs[wi];
					int n = Data.ExternArity[wi];
					uint[] a = n == 0 ? Array.Empty<uint>() : new uint[n];
					for ( int k = n - 1; k >= 0; k-- ) a[k] = Pop( floor );
					ext.Fn( this, a );
					pc += 8;
					break;
				}

				case UdonProgramData.OP_ANNOTATION:
					pc += 8;
					break;

				case UdonProgramData.OP_JUMP_INDIRECT:
				{
					var v = heap[operands[wi]];
					pc = v is uint u ? u : unchecked((uint)UdonNum.ToI64( v ));
					break;
				}

				case UdonProgramData.OP_COPY:
				{
					uint dst = Pop( floor );
					uint src = Pop( floor );
					heap[dst] = heap[src];
					pc += 4;
					break;
				}

				default:
					throw new InvalidOperationException( $"Invalid instruction (opcode {ops[wi]}) at 0x{pc:X}" );
			}
		}
	}

	// ======================================================================== heap access for externs

	/// <summary>Raw value.</summary>
	public object this[uint addr]
	{
		get => Heap[addr];
		set => Heap[addr] = value;
	}

	/// <summary>Reads a parameter, converting it to <typeparamref name="T"/> (VrcConvert.To).</summary>
	public T Get<T>( uint addr )
	{
		var v = Heap[addr];
		if ( v is T t ) return t;
		return VrcConvert.To<T>( v );
	}

	public object GetObj( uint addr ) => Heap[addr];

	public int GetInt( uint addr )
	{
		var v = Heap[addr];
		return v is int i ? i : UdonNum.ToInt32Loose( v );
	}

	public float GetFloat( uint addr )
	{
		var v = Heap[addr];
		return v is float f ? f : (float)UdonNum.ToF64( v );
	}

	public bool GetBool( uint addr )
	{
		var v = Heap[addr];
		return v is bool b ? b : UdonNum.ToBool( v );
	}

	public string GetString( uint addr )
	{
		var v = Heap[addr];
		return v as string ?? v?.ToString();
	}

	public void Set( uint addr, object value ) => Heap[addr] = value;

	/// <summary>Name of the event currently running (diagnostics).</summary>
	public string CurrentEvent => _event;

	public override string ToString() => "UdonVm(" + ProgramName + ")";
}
