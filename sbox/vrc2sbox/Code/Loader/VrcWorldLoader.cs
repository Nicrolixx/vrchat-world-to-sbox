using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using VRC2Sbox.Udon;

namespace VRC2Sbox;

/// <summary>
/// Rebuilds an exported VRChat world (<c>world.json</c>, SPEC §3) under the object that carries this component.
/// Order (SPEC §7): disabled objects → native components → hosts/programs → reference resolution
/// → publicVars/fields → networking → activation → <see cref="VrcWorldRuntime.MarkLoaded"/> (releases the _start events).
/// Runs on every peer, deterministically: the created objects are identical everywhere.
/// </summary>
[Title( "VRChat World Loader" ), Category( "VRC2Sbox" ), Icon( "public" )]
public sealed class VrcWorldLoader : Sandbox.Component
{
	/// <summary>Path of the world.json relative to Assets/ (e.g. <c>vrcworld/myworld/world.json</c>). Empty: first world found.</summary>
	[Property] public string WorldJson { get; set; }

	/// <summary>Also creates "bakedOnly" lights (otherwise the scene is often black, since baked lighting is not exported).</summary>
	[Property] public bool IncludeBakedLights { get; set; } = true;

	/// <summary>Applies the exported scene's ambient light / fog / skybox.</summary>
	[Property] public bool ApplySceneSettings { get; set; } = true;

	/// <summary>Loads automatically when the component starts.</summary>
	[Property] public bool LoadOnStart { get; set; } = true;

	public bool IsLoaded { get; private set; }
	public string WorldName { get; private set; }

	// ------------------------------------------------------------------ internal records

	sealed class ObjRec
	{
		public int Id;
		public JsonObject Json;
		public Sandbox.GameObject Go;
		public bool Active;
		public readonly List<CompRec> Comps = new();
		public bool Networked;
	}

	sealed class CompRec
	{
		public int Index;
		public string Type;
		public JsonObject Json;
		public Sandbox.Component Native;
		public VrcUdonHost Host;
		public UdonVm Vm;
		public UdonSharp.UdonSharpBehaviour USharp;
		public IVrcProgram Program;
		public IVrcComponentFactory Factory;
	}

	/// <summary>Inactive root object under which the exporter stores referenced prefabs.</summary>
	public const string PrefabRootName = "__VRC2Sbox_Prefabs";

	readonly Dictionary<int, ObjRec> _objs = new();
	readonly List<ObjRec> _order = new();

	protected override void OnStart()
	{
		if ( LoadOnStart && !IsLoaded ) Load();
	}

	/// <summary>Loads the world. Never throws: errors are logged.</summary>
	public void Load()
	{
		if ( IsLoaded ) return;
		var path = NormalizePath( WorldJson );
		if ( string.IsNullOrEmpty( path ) ) path = LoaderSbox.FindFirstWorld();
		if ( string.IsNullOrEmpty( path ) )
		{
			Log.Error( "[VRC2Sbox] No world.json: set VrcWorldLoader.WorldJson (e.g. vrcworld/myworld/world.json)." );
			return;
		}

		JsonObject root;
		try
		{
			var text = Sandbox.FileSystem.Mounted.ReadAllText( path );
			if ( string.IsNullOrEmpty( text ) ) { Log.Error( $"[VRC2Sbox] world.json not found or empty: {path}" ); return; }
			root = JsonNode.Parse( text )?.AsObject();
		}
		catch ( Exception e )
		{
			Log.Error( $"[VRC2Sbox] Could not read {path}: {e.Message}" );
			return;
		}
		if ( root == null ) return;

		var fmt = (string)root["format"];
		if ( fmt != null && !fmt.StartsWith( "vrc2sbox/", StringComparison.Ordinal ) )
			Log.Warning( $"[VRC2Sbox] Unexpected format '{fmt}' in {path}" );

		WorldName = (string)root["name"] ?? "World";
		var t0 = Sandbox.RealTime.Now;
		if ( !LoaderSbox.IsIdentityRoot( GameObject ) )
			Log.Warning( "[VRC2Sbox] The loader object is not at the origin / scale 1: space conversions assume an identity root." );

		VrcWorldRuntime.BeginLoad( GameObject, WorldName );
		_objs.Clear();
		_order.Clear();
		try
		{
			BuildObjects( root["objects"] as JsonArray );                       // 1. disabled objects
			foreach ( var o in _order ) CreateNativeComponents( o );            // 2. native components
			foreach ( var o in _order ) CreateHosts( o );                       // 3. hosts / programs
			foreach ( var o in _order ) ResolveReferences( o );                 // 4-5. references + publicVars/fields
			ApplyDescriptor( root["descriptor"] as JsonObject );
			if ( ApplySceneSettings ) ApplyScene( root["scene"] as JsonObject );
			ApplyExtensions( root["extensions"] as JsonObject );               // SPEC §9
			foreach ( var o in _order ) RegisterNetwork( o );                   // networking
			Activate();                                                         // 6. activation
		}
		catch ( Exception e )
		{
			Log.Error( $"[VRC2Sbox] Failed to build world {WorldName}: {e}" );
		}
		finally
		{
			VrcWorldRuntime.MarkLoaded();                                       // 7. _start events released
			IsLoaded = true;
		}

		int hosts = 0;
		foreach ( var o in _order ) foreach ( var c in o.Comps ) if ( c.Host != null ) hosts++;
		Log.Info( $"[VRC2Sbox] World '{WorldName}' loaded: {_order.Count} objects, {hosts} UdonBehaviours, {(Sandbox.RealTime.Now - t0) * 1000f:0} ms." );
	}

	static string NormalizePath( string p )
	{
		if ( string.IsNullOrWhiteSpace( p ) ) return null;
		p = p.Trim().Replace( '\\', '/' );
		if ( p.StartsWith( "/" ) ) p = p.Substring( 1 );
		if ( p.StartsWith( "Assets/", StringComparison.OrdinalIgnoreCase ) ) p = p.Substring( 7 );
		if ( !p.EndsWith( ".json", StringComparison.OrdinalIgnoreCase ) ) p = p.TrimEnd( '/' ) + "/world.json";
		return p;
	}

	// ------------------------------------------------------------------ 1. hierarchy

	void BuildObjects( JsonArray objects )
	{
		if ( objects == null ) { Log.Warning( "[VRC2Sbox] world.json has no objects." ); return; }
		foreach ( var n in objects )
		{
			if ( n is not JsonObject j ) continue;
			int id = j["id"]?.GetValue<int>() ?? -1;
			int parentId = j["parent"]?.GetValue<int>() ?? -1;
			var name = (string)j["name"] ?? "GameObject";

			var go = new Sandbox.GameObject( false, name );
			Sandbox.GameObject parent = GameObject;
			if ( parentId >= 0 )
			{
				if ( _objs.TryGetValue( parentId, out var pr ) ) parent = pr.Go;
				else Log.Warning( $"[VRC2Sbox] Unknown parent {parentId} for '{name}' ({id}): attached to the root." );
			}
			go.SetParent( parent, false );
			go.LocalPosition = Vec( j["pos"], global::Vector3.Zero );
			go.LocalRotation = Rot( j["rot"] );
			go.LocalScale = Vec( j["scale"], global::Vector3.One );

			var rec = new ObjRec { Id = id, Json = j, Go = go, Active = j["active"]?.GetValue<bool>() ?? true };
			// Root of the exported prefabs: templates for Instantiate, never activated
			if ( parentId < 0 && name == PrefabRootName ) rec.Active = false;
			_objs[id] = rec;
			_order.Add( rec );
			VrcWorldRuntime.Objects[id] = go;

			// layer / tag: carried by the Unity wrapper (the shim stores them)
			try
			{
				var w = UdonInterop.WrapGameObject( go );
				int layer = j["layer"]?.GetValue<int>() ?? 0;
				var tag = (string)j["tag"] ?? "Untagged";
				if ( layer != 0 ) w.layer = layer;
				if ( tag != "Untagged" ) w.tag = tag;
			}
			catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] layer/tag of '{name}': {e.Message}" ); }

			if ( j["components"] is JsonArray comps )
			{
				for ( int i = 0; i < comps.Count; i++ )
				{
					if ( comps[i] is not JsonObject cj ) continue;
					rec.Comps.Add( new CompRec { Index = i, Json = cj, Type = (string)cj["type"] ?? "Unsupported" } );
				}
			}
		}
	}

	// ------------------------------------------------------------------ 2. native components

	void CreateNativeComponents( ObjRec o )
	{
		foreach ( var c in o.Comps )
		{
			try { CreateNative( o, c ); }
			catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] {o.Go.Name}: component {c.Type} not created ({e.Message})" ); }
		}
	}

	void CreateNative( ObjRec o, CompRec c )
	{
		var j = c.Json;
		var go = o.Go;
		bool enabled = j["enabled"]?.GetValue<bool>() ?? true;
		bool trigger = j["isTrigger"]?.GetValue<bool>() ?? false;

		switch ( c.Type )
		{
			case "MeshRenderer":
			case "SkinnedMeshRenderer":
			{
				var mr = go.Components.Create<Sandbox.ModelRenderer>( enabled );
				var model = SboxApi.LoadModel( (string)j["model"] );
				if ( model != null ) mr.Model = model;
				var mats = new List<Sandbox.Material>();
				if ( j["materials"] is JsonArray ma )
					foreach ( var m in ma ) mats.Add( m == null ? null : SboxApi.LoadMaterial( (string)m ) );
				LoaderSbox.ApplyMaterials( mr, mats );
				LoaderSbox.SetCastShadows( mr, j["castShadows"]?.GetValue<bool>() ?? true );
				c.Native = mr;
				break;
			}
			case "BoxCollider":
			{
				var bc = go.Components.Create<Sandbox.BoxCollider>( enabled );
				bc.Center = Vec( j["center"], global::Vector3.Zero );
				bc.Scale = LoaderSbox.Abs( Vec( j["size"], global::Vector3.One ) );
				bc.IsTrigger = trigger;
				c.Native = bc;
				break;
			}
			case "SphereCollider":
			{
				var sc = go.Components.Create<Sandbox.SphereCollider>( enabled );
				sc.Center = Vec( j["center"], global::Vector3.Zero );
				sc.Radius = F( j["radius"], 1f );
				sc.IsTrigger = trigger;
				c.Native = sc;
				break;
			}
			case "CapsuleCollider":
			{
				var cc = go.Components.Create<Sandbox.CapsuleCollider>( enabled );
				var center = Vec( j["center"], global::Vector3.Zero );
				float radius = F( j["radius"], 0.5f * VrcSpace.Meter );
				float height = F( j["height"], 2f * VrcSpace.Meter );
				var axis = ((string)j["direction"]) switch
				{
					"X" => new global::Vector3( 1, 0, 0 ),
					"Y" => new global::Vector3( 0, 1, 0 ),
					_ => new global::Vector3( 0, 0, 1 ),
				};
				// s&box: Start→End segment + radius; Unity: total height (hemispheres included)
				float half = MathF.Max( 0f, height * 0.5f - radius );
				cc.Start = center - axis * half;
				cc.End = center + axis * half;
				cc.Radius = radius;
				cc.IsTrigger = trigger;
				c.Native = cc;
				break;
			}
			case "MeshCollider":
			{
				var mc = go.Components.Create<Sandbox.ModelCollider>( enabled );
				var model = SboxApi.LoadModel( (string)j["model"] );
				if ( model != null ) mc.Model = model;
				mc.IsTrigger = trigger;
				if ( (j["convex"]?.GetValue<bool>() ?? false) && trigger )
					SboxApi.InfoOnce( "convex-trigger", "Convex trigger MeshCollider: used as is (exported physics mesh)." );
				c.Native = mc;
				break;
			}
			case "Rigidbody":
			{
				var rb = go.Components.Create<Sandbox.Rigidbody>( true );
				SboxApi.SetMass( rb, F( j["mass"], 1f ) );
				rb.Gravity = j["useGravity"]?.GetValue<bool>() ?? true;
				rb.MotionEnabled = !(j["isKinematic"]?.GetValue<bool>() ?? false);
				SboxApi.SetLinearDamping( rb, F( j["drag"], 0f ) );
				SboxApi.SetAngularDamping( rb, F( j["angularDrag"], 0.05f ) );
				c.Native = rb;
				break;
			}
			case "Light":
			{
				bool baked = j["bakedOnly"]?.GetValue<bool>() ?? false;
				if ( baked && !IncludeBakedLights ) break;
				c.Native = LoaderSbox.CreateLight( go, j, enabled );
				break;
			}
			case "AudioSource":
			{
				var a = go.Components.Create<VrcAudioSource>( enabled );
				LoaderSbox.ConfigureAudio( a, j );
				c.Native = a;
				break;
			}
			case "VRCPickup":
			{
				var p = go.Components.Create<VrcPickupComponent>( true );
				LoaderSbox.ConfigurePickup( p, j );
				c.Native = p;
				o.Networked = true;
				break;
			}
			case "VRCObjectSync":
			{
				var s = go.Components.Create<VrcObjectSyncComponent>( true );
				LoaderSbox.ConfigureObjectSync( s, j );
				c.Native = s;
				o.Networked = true;
				break;
			}
			case "VRCStation":
			{
				var s = go.Components.Create<VrcStationComponent>( true );
				LoaderSbox.ConfigureStation( s, j );
				c.Native = s;
				o.Networked = true;
				break;
			}
			case "Camera":
				break; // informational only
			case "UdonBehaviour":
			case "UdonSharp":
				break; // step 3
			case "VRCMirror":
			case "VRCAvatarPedestal":
			case "VRCPortal":
				SboxApi.InfoOnce( "stub:" + c.Type, $"{c.Type} has no s&box equivalent: ignored (object '{go.Name}')." );
				break;
			case "Unsupported":
				SboxApi.InfoOnce( "unsup:" + (string)j["unityType"], $"Unsupported Unity component: {(string)j["unityType"]} (e.g. '{go.Name}')." );
				break;
			default:
			{
				var factory = VrcExtensions.GetFactory( c.Type );   // extensions (SPEC §9)
				if ( factory != null )
				{
					c.Factory = factory;
					c.Native = factory.Create( go, j, MakeExtensionContext( null ) );
					break;
				}
				SboxApi.WarnOnce( "ctype:" + c.Type, $"Unknown component type in world.json: {c.Type}" );
				break;
			}
		}
	}

	// ------------------------------------------------------------------ 3. hosts Udon

	void CreateHosts( ObjRec o )
	{
		foreach ( var c in o.Comps )
		{
			if ( c.Type != "UdonBehaviour" && c.Type != "UdonSharp" ) continue;
			try { CreateHost( o, c ); }
			catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] {o.Go.Name}: {c.Type} not created ({e.Message})" ); }
		}
	}

	void CreateHost( ObjRec o, CompRec c )
	{
		var j = c.Json;
		IVrcProgram program = null;

		if ( c.Type == "UdonBehaviour" )
		{
			var path = (string)j["program"];
			var data = UdonProgramData.Load( path );
			if ( data == null ) { Log.Warning( $"[VRC2Sbox] {o.Go.Name}: Udon program missing ({path}), UdonBehaviour ignored." ); return; }
			c.Vm = new UdonVm( data );
			program = c.Vm;
		}
		else
		{
			var cls = (string)j["class"];
			c.USharp = LoaderSbox.CreateUdonSharp( cls );
			if ( c.USharp == null )
			{
				Log.Warning( $"[VRC2Sbox] {o.Go.Name}: UdonSharp class '{cls}' not found (transpiled file missing from Code/VrcConverted?)." );
				return;
			}
			program = LoaderSbox.WrapUdonSharp( c.USharp );
		}

		var host = o.Go.Components.Create<VrcUdonHost>( false );
		LoaderSbox.ConfigureHost( host, j );
		c.Host = host;
		c.Program = program;
		c.Native = host;
		var sync = (string)j["syncMode"] ?? "None";
		if ( sync != "None" || (program?.HasSyncedVariables ?? false) ) o.Networked = true;
	}

	// ------------------------------------------------------------------ 4-5. references, publicVars, fields

	/// <summary>Shim wrapper of the component at index <paramref name="index"/> on object <paramref name="id"/>.</summary>
	object ResolveComponent( int id, int index, string ctype, bool forVm )
	{
		if ( !_objs.TryGetValue( id, out var o ) ) return null;
		CompRec c = null;
		foreach ( var x in o.Comps ) if ( x.Index == index ) { c = x; break; }
		if ( c == null ) return null;
		if ( c.Host != null )
		{
			// VM program: always an UdonBehaviour. UdonSharp code: the instance itself if the requested type is its class.
			if ( c.USharp != null && !forVm && ctype != "VRC.Udon.UdonBehaviour" && ctype != "VRC.Udon.Common.Interfaces.IUdonEventReceiver" )
				return c.USharp;
			return UdonInterop.WrapHost( c.Host );
		}
		if ( c.Native != null ) return UnityEngine.Component.WrapNative( c.Native );
		return null;
	}

	UdonDecodeContext MakeContext( ObjRec o, CompRec c, bool forVm ) => new UdonDecodeContext
	{
		Host = c.Host,
		Where = $"{o.Go.Name}/{c.Type}#{c.Index}",
		ResolveObject = id => _objs.TryGetValue( id, out var r ) ? r.Go : VrcWorldRuntime.GetObject( id ),
		ResolveComponent = ( id, idx, ct ) => ResolveComponent( id, idx, ct, forVm ),
	};

	// ------------------------------------------------------------------ extensions (SPEC §9)

	VrcLoadContext MakeExtensionContext( UdonDecodeContext dctx )
	{
		var worldDir = NormalizePath( WorldJson ) ?? "";
		int slash = worldDir.LastIndexOf( '/' );
		return new VrcLoadContext
		{
			WorldDir = slash > 0 ? worldDir.Substring( 0, slash ) : worldDir,
			Root = GameObject,
			ResolveObject = id => _objs.TryGetValue( id, out var r ) ? r.Go : VrcWorldRuntime.GetObject( id ),
			DecodeValue = dctx == null ? null : node => UdonValueDecoder.Decode( node, dctx ),
		};
	}

	void ApplyExtensions( JsonObject extensions )
	{
		if ( extensions == null ) return;
		var dctx = new UdonDecodeContext
		{
			Where = "extensions",
			ResolveObject = id => _objs.TryGetValue( id, out var r ) ? r.Go : VrcWorldRuntime.GetObject( id ),
			ResolveComponent = ( id, idx, ct ) => ResolveComponent( id, idx, ct, false ),
		};
		var ectx = MakeExtensionContext( dctx );
		foreach ( var ext in VrcExtensions.WorldExtensions )
		{
			if ( extensions[ext.Key] is not JsonObject section ) continue;
			try { ext.OnWorldLoaded( section, ectx ); }
			catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] extension {ext.Key}: {e.Message}" ); }
		}
	}

	void ResolveReferences( ObjRec o )
	{
		foreach ( var c in o.Comps )
		{
			try
			{
				if ( c.Vm != null ) ResolveVm( o, c );
				else if ( c.USharp != null ) ResolveUdonSharp( o, c );
				else if ( c.Type == "VRCStation" && c.Native is VrcStationComponent st ) ResolveStation( st, c.Json );
				else if ( c.Factory != null ) c.Factory.Resolve( c.Native, c.Json, MakeExtensionContext( MakeContext( o, c, false ) ) );
			}
			catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] {o.Go.Name}: resolving {c.Type} ({e.Message})" ); }
			// Safety net: a host is never left without a program
			if ( c.Host != null && c.Program != null && c.Host.Program == null )
			{
				try { LoaderSbox.AttachProgram( c.Host, c.Program ); }
				catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] {o.Go.Name}: program not attached ({e.Message})" ); }
			}
		}
	}

	void ResolveVm( ObjRec o, CompRec c )
	{
		var ctx = MakeContext( o, c, true );
		c.Vm.InitializeHeap( ctx );
		if ( c.Json["publicVars"] is JsonObject pv )
		{
			foreach ( var kv in pv )
			{
				if ( !c.Vm.HasSymbol( kv.Key ) )
				{
					SboxApi.WarnOnce( $"pv:{c.Vm.ProgramName}:{kv.Key}", $"Public variable '{kv.Key}' not found in program {c.Vm.ProgramName}: ignored." );
					continue;
				}
				ctx.Where = $"{o.Go.Name}/{c.Vm.ProgramName}.{kv.Key}";
				var v = UdonValueDecoder.Decode( kv.Value, c.Vm.GetVariableType( kv.Key ), ctx );
				c.Vm.SetVariableRaw( kv.Key, v );
			}
		}
		LoaderSbox.AttachProgram( c.Host, c.Program ); // Bind: replaces the self values
	}

	void ResolveUdonSharp( ObjRec o, CompRec c )
	{
		try { ApplyUdonSharpFields( o, c ); }
		finally { LoaderSbox.AttachProgram( c.Host, c.Program ); }
	}

	void ApplyUdonSharpFields( ObjRec o, CompRec c )
	{
		if ( c.Json["fields"] is not JsonObject fields ) return;
		var ctx = MakeContext( o, c, false );
		foreach ( var kv in fields )
		{
			ctx.Where = $"{o.Go.Name}/{c.USharp.GetType().Name}.{kv.Key}";
			var v = UdonValueDecoder.Decode( kv.Value, ctx );
			bool ok;
			try { ok = c.USharp.__SetField( kv.Key, v ); }
			catch ( Exception e ) { ok = false; Log.Warning( $"[VRC2Sbox] {ctx.Where}: {e.Message}" ); }
			if ( !ok ) SboxApi.WarnOnce( $"field:{c.USharp.GetType().FullName}:{kv.Key}", $"Field '{kv.Key}' not applied on {c.USharp.GetType().FullName}." );
		}
	}

	void ResolveStation( VrcStationComponent st, JsonObject j )
	{
		Sandbox.GameObject Obj( JsonNode n )
		{
			if ( n == null ) return null;
			int id = n.GetValue<int>();
			return _objs.TryGetValue( id, out var r ) ? r.Go : null;
		}
		LoaderSbox.SetStationTransforms( st, Obj( j["entryTransform"] ), Obj( j["exitTransform"] ) );
	}

	// ------------------------------------------------------------------ descriptor / scene / networking / activation

	void ApplyDescriptor( JsonObject d )
	{
		if ( d == null ) return;
		VrcWorldRuntime.RespawnHeight = F( d["respawnHeight"], -100f );
		VrcWorldRuntime.SpawnOrder = (string)d["spawnOrder"] ?? "Sequential";
		if ( d["spawns"] is JsonArray sp )
			foreach ( var n in sp )
				if ( n != null && _objs.TryGetValue( n.GetValue<int>(), out var r ) ) VrcWorldRuntime.Spawns.Add( r.Go );
	}

	void ApplyScene( JsonObject s )
	{
		if ( s == null ) return;
		try { LoaderSbox.ApplySceneSettings( GameObject, s ); }
		catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] Scene settings not applied: {e.Message}" ); }
	}

	void RegisterNetwork( ObjRec o )
	{
		if ( !o.Networked ) return;
		try { VrcNetworkSetup.RegisterWorldObject( o.Go, o.Id ); }
		catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] Networking for '{o.Go.Name}': {e.Message}" ); }
	}

	void Activate()
	{
		// Hosts: enabled according to "enabled" (the object is still inactive, so nothing starts yet)
		foreach ( var o in _order )
			foreach ( var c in o.Comps )
				if ( c.Host != null ) c.Host.Enabled = c.Json["enabled"]?.GetValue<bool>() ?? true;

		// Children first, roots last: the whole world wakes up at once when the roots are activated.
		for ( int i = _order.Count - 1; i >= 0; i-- )
			_order[i].Go.Enabled = _order[i].Active;
	}

	// ------------------------------------------------------------------ JSON reading

	static float F( JsonNode n, float def )
	{
		if ( n == null ) return def;
		try { return n.GetValue<float>(); }
		catch { return def; }
	}

	static global::Vector3 Vec( JsonNode n, global::Vector3 def )
	{
		if ( n is not JsonArray a || a.Count < 3 ) return def;
		return new global::Vector3( F( a[0], def.x ), F( a[1], def.y ), F( a[2], def.z ) );
	}

	static global::Rotation Rot( JsonNode n )
	{
		if ( n is not JsonArray a || a.Count < 4 ) return global::Rotation.Identity;
		return LoaderSbox.MakeRotation( F( a[0], 0 ), F( a[1], 0 ), F( a[2], 0 ), F( a[3], 1 ) );
	}
}
