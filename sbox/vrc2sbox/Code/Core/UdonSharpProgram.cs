namespace VRC2Sbox
{
	/// <summary>
	/// IVrcProgram → UdonSharpBehaviour adapter (transpiled class + generated partial).
	/// Creation: <c>UdonSharpProgram.Create("VrcConverted.myworld.MyClass")</c> or <c>new UdonSharpProgram(instance)</c>.
	/// </summary>
	public sealed class UdonSharpProgram : IVrcProgram
	{
		public UdonSharp.UdonSharpBehaviour Behaviour { get; }

		public UdonSharpProgram( UdonSharp.UdonSharpBehaviour behaviour )
		{
			Behaviour = behaviour;
		}

		/// <summary>Instantiates an UdonSharp class by full name via TypeLibrary; null if not found.</summary>
		public static UdonSharpProgram Create( string fullClassName )
		{
			var inst = SboxApi.CreateUdonSharp( fullClassName );
			if ( inst == null )
			{
				Log.Error( "[VRC2Sbox] UdonSharp class not found: " + fullClassName );
				return null;
			}
			return new UdonSharpProgram( inst );
		}

		public string ProgramName => SboxApi.TypeName( Behaviour ) ?? "UdonSharp";

		public void Bind( VrcUdonHost host ) => Behaviour.__Bind( host );

		public bool HasEvent( string udonEvent ) => Behaviour.__HasEvent( udonEvent );

		public void RunEvent( string udonEvent, object[] args )
		{
			Behaviour.__RunEvent( udonEvent, args ?? System.Array.Empty<object>() );
		}

		public object GetVariable( string name ) => Behaviour.__GetField( name );

		public void SetVariable( string name, object value )
		{
			if ( !Behaviour.__SetField( name, value ) )
				SboxApi.WarnOnce( "usp-var-" + ProgramName + "-" + name, "UdonSharp " + ProgramName + ": unknown field '" + name + "'." );
		}

		public bool HasSyncedVariables => Behaviour.__HasSynced;

		public string SerializeSynced() => VrcSyncCodec.Encode( Behaviour.__GetSynced() ?? System.Array.Empty<object>() );

		public void DeserializeSynced( string payload ) => Behaviour.__SetSynced( VrcSyncCodec.Decode( payload ) );

		public IVrcProgram CloneProgram() => new UdonSharpProgram( Behaviour.__CloneInstance() );

		/// <summary>
		/// After Instantiate: copies arrays and remaps references to the cloned hierarchy
		/// (requires __FieldNames in the generated code; otherwise shallow copy).
		/// </summary>
		public void __RemapAfterClone()
		{
			var names = Behaviour.__FieldNames;
			if ( names == null )
			{
				SboxApi.InfoOnce( "usp-fieldnames-" + ProgramName, "Instantiate " + ProgramName + ": __FieldNames missing, references not remapped (shallow copy)." );
				return;
			}
			foreach ( var n in names )
			{
				object v;
				try { v = Behaviour.__GetField( n ); } catch ( System.Exception ) { continue; }
				if ( v == null ) continue;
				if ( v is System.Array arr ) v = arr.Clone();
				v = VrcCloneContext.Remap( v );
				try { Behaviour.__SetField( n, v ); } catch ( System.Exception ) { }
			}
		}
	}
}
