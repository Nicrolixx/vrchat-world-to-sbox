using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace VRC2Sbox;

/// <summary>
/// Loader calls whose s&amp;box signature (or that of the in-house runtime components) may change.
/// Every uncertain spot is marked "s&amp;box API: verify".
/// </summary>
internal static class LoaderSbox
{
	// ------------------------------------------------------------------ misc

	// s&box API: verify — Rotation(x, y, z, w) constructor (same assumption as VrcSpace.ToSboxRot)
	public static global::Rotation MakeRotation( float x, float y, float z, float w ) => new global::Rotation( x, y, z, w );

	public static global::Vector3 Abs( global::Vector3 v ) => new global::Vector3( MathF.Abs( v.x ), MathF.Abs( v.y ), MathF.Abs( v.z ) );

	// s&box API: verify — GameObject.WorldPosition / WorldRotation / WorldScale
	public static bool IsIdentityRoot( Sandbox.GameObject go )
	{
		var p = go.WorldPosition;
		var s = go.WorldScale;
		var r = go.WorldRotation;
		return p.Length < 0.01f
			&& MathF.Abs( s.x - 1f ) < 1e-4f && MathF.Abs( s.y - 1f ) < 1e-4f && MathF.Abs( s.z - 1f ) < 1e-4f
			&& MathF.Abs( r.w ) > 0.9999f;
	}

	/// <summary>First <c>vrcworld/*/world.json</c> found in the mounted assets.</summary>
	public static string FindFirstWorld()
	{
		try
		{
			// s&box API: verify — BaseFileSystem.FindDirectory(folder) / FileExists(path)
			foreach ( var dir in Sandbox.FileSystem.Mounted.FindDirectory( "vrcworld" ) )
			{
				var p = "vrcworld/" + dir + "/world.json";
				if ( Sandbox.FileSystem.Mounted.FileExists( p ) ) return p;
			}
		}
		catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] Could not search for world.json: {e.Message}" ); }
		return null;
	}

	// ------------------------------------------------------------------ rendering

	public static void ApplyMaterials( Sandbox.ModelRenderer mr, List<Sandbox.Material> mats )
	{
		if ( mats == null || mats.Count == 0 ) return;
		// Exported .vmdl files already reference their .vmat (usemtl): the override guarantees the mapping
		// even if the model was recompiled without a remap.
		if ( mats.Count == 1 )
		{
			if ( mats[0] != null ) mr.MaterialOverride = mats[0];
			return;
		}
		for ( int i = 0; i < mats.Count; i++ )
		{
			if ( mats[i] == null ) continue;
			try
			{
				// s&box API: verify — ModelRenderer.Materials.SetOverride(int, Material)
				mr.Materials.SetOverride( i, mats[i] );
			}
			catch ( Exception e )
			{
				SboxApi.WarnOnce( "matoverride", $"Multi-material override unavailable ({e.Message}): using the .vmdl's materials." );
				return;
			}
		}
	}

	public static void SetCastShadows( Sandbox.ModelRenderer mr, bool cast )
	{
		// s&box API: verify — ModelRenderer.RenderType / ShadowRenderType
		mr.RenderType = cast ? Sandbox.ModelRenderer.ShadowRenderType.On : Sandbox.ModelRenderer.ShadowRenderType.Off;
	}

	// ------------------------------------------------------------------ lights

	static global::Color LightColor( JsonObject j )
	{
		float r = 1, g = 1, b = 1;
		if ( j["color"] is JsonArray c && c.Count >= 3 )
		{
			r = c[0].GetValue<float>(); g = c[1].GetValue<float>(); b = c[2].GetValue<float>();
		}
		float i = j["intensity"]?.GetValue<float>() ?? 1f;
		// Unity intensity is baked into the color (s&box has no separate field)
		return new global::Color( r * i, g * i, b * i, 1f );
	}

	public static Sandbox.Component CreateLight( Sandbox.GameObject go, JsonObject j, bool enabled )
	{
		var type = (string)j["lightType"] ?? "Point";
		var color = LightColor( j );
		float range = j["range"]?.GetValue<float>() ?? 10f * VrcSpace.Meter; // already in s&box units
		float spot = j["spotAngle"]?.GetValue<float>() ?? 30f;
		bool shadows = j["shadows"]?.GetValue<bool>() ?? true;

		switch ( type )
		{
			case "Directional":
			{
				var l = go.Components.Create<Sandbox.DirectionalLight>( enabled );
				// s&box API: verify — LightColor / Shadows
				l.LightColor = color;
				l.Shadows = shadows;
				return l;
			}
			case "Spot":
			{
				var l = go.Components.Create<Sandbox.SpotLight>( enabled );
				l.LightColor = color;
				l.Radius = range;
				// s&box API: verify — ConeOuter / ConeInner (half-angles in degrees)
				l.ConeOuter = spot * 0.5f;
				l.ConeInner = spot * 0.5f * 0.8f;
				l.Shadows = shadows;
				return l;
			}
			case "Area":
				SboxApi.InfoOnce( "arealight", "Area light converted to a PointLight (no equivalent)." );
				goto default;
			default:
			{
				var l = go.Components.Create<Sandbox.PointLight>( enabled );
				l.LightColor = color;
				l.Radius = range;
				l.Shadows = shadows;
				return l;
			}
		}
	}

	// ------------------------------------------------------------------ in-house runtime components

	public static void ConfigureAudio( VrcAudioSource a, JsonObject j )
	{
		a.Clip = (string)j["clip"];
		a.Volume = j["volume"]?.GetValue<float>() ?? 1f;
		a.Pitch = j["pitch"]?.GetValue<float>() ?? 1f;
		a.Loop = j["loop"]?.GetValue<bool>() ?? false;
		a.PlayOnAwake = j["playOnAwake"]?.GetValue<bool>() ?? true;
		a.SpatialBlend = j["spatialBlend"]?.GetValue<float>() ?? 1f;
		a.MinDistance = j["minDistance"]?.GetValue<float>() ?? VrcSpace.Meter;
		a.MaxDistance = j["maxDistance"]?.GetValue<float>() ?? 500f * VrcSpace.Meter;
	}

	public static void ConfigurePickup( VrcPickupComponent p, JsonObject j )
	{
		p.AutoHold = (string)j["autoHold"] ?? "AutoDetect";
		p.Pickupable = j["pickupable"]?.GetValue<bool>() ?? true;
		p.InteractionText = (string)j["interactionText"] ?? "";
		p.UseText = (string)j["useText"] ?? "";
		p.DisallowTheft = j["disallowTheft"]?.GetValue<bool>() ?? false;
		p.Proximity = j["proximity"]?.GetValue<float>() ?? 2f;
	}

	public static void ConfigureObjectSync( VrcObjectSyncComponent s, JsonObject j )
	{
		s.AllowCollisionOwnershipTransfer = j["allowCollisionOwnershipTransfer"]?.GetValue<bool>() ?? false;
	}

	public static void ConfigureStation( VrcStationComponent s, JsonObject j )
	{
		s.SeatedPose = j["seatedPose"]?.GetValue<bool>() ?? true;
		s.DisableStationExit = j["disableStationExit"]?.GetValue<bool>() ?? false;
		s.CanUseStationFromStation = j["canUseStationFromStation"]?.GetValue<bool>() ?? true;
	}

	public static void SetStationTransforms( VrcStationComponent s, Sandbox.GameObject entry, Sandbox.GameObject exit )
	{
		s.EntryTransform = entry;
		s.ExitTransform = exit;
	}

	/// <summary>Instantiates a transpiled UdonSharp class by its full name (TypeLibrary, no reflection).</summary>
	public static UdonSharp.UdonSharpBehaviour CreateUdonSharp( string className )
	{
		if ( string.IsNullOrEmpty( className ) ) return null;
		var td = Sandbox.TypeLibrary.GetType( className );
		if ( td == null )
		{
			// Fallback: short name (in case the namespace was edited by hand)
			int i = className.LastIndexOf( '.' );
			if ( i >= 0 ) td = Sandbox.TypeLibrary.GetType( className.Substring( i + 1 ) );
		}
		return td?.Create<UdonSharp.UdonSharpBehaviour>();
	}

	public static IVrcProgram WrapUdonSharp( UdonSharp.UdonSharpBehaviour b ) => new UdonSharpProgram( b );

	/// <summary>Host settings (the program is attached later, once its references are resolved).</summary>
	public static void ConfigureHost( VrcUdonHost host, JsonObject j )
	{
		host.SyncMode = (string)j["syncMode"] ?? "None";
		host.InteractText = (string)j["interactText"] ?? "Use";
		host.Proximity = j["proximity"]?.GetValue<float>() ?? 2f; // meters (the host converts)
		host.ProgramSource = (string)j["program"] ?? (string)j["class"];
	}

	/// <summary>Attaches the program: SetProgram calls Bind(host).</summary>
	public static void AttachProgram( VrcUdonHost host, IVrcProgram program ) => host.SetProgram( program );

	// ------------------------------------------------------------------ scene

	static global::Color Col3( JsonNode n, global::Color def )
	{
		if ( n is not JsonArray a || a.Count < 3 ) return def;
		return new global::Color( a[0].GetValue<float>(), a[1].GetValue<float>(), a[2].GetValue<float>(), 1f );
	}

	public static void ApplySceneSettings( Sandbox.GameObject root, JsonObject s )
	{
		var holder = new Sandbox.GameObject( true, "VRC Scene Settings" );
		holder.SetParent( root, false );

		// Ambient
		var amb = Col3( s["ambientColor"], new global::Color( 0.2f, 0.2f, 0.2f, 1f ) );
		float ai = s["ambientIntensity"]?.GetValue<float>() ?? 1f;
		try
		{
			// s&box API: verify — AmbientLight component (Color property)
			var al = holder.Components.Create<Sandbox.AmbientLight>();
			al.Color = new global::Color( amb.r * ai, amb.g * ai, amb.b * ai, 1f );
		}
		catch ( Exception e ) { SboxApi.WarnOnce( "ambient", $"Ambient light not applied: {e.Message}" ); }

		// Fog (start/end already in s&box units)
		if ( s["fog"] is JsonObject fog && (fog["enabled"]?.GetValue<bool>() ?? false) )
		{
			try
			{
				// s&box API: verify — GradientFog (Color, StartDistance, EndDistance)
				var gf = holder.Components.Create<Sandbox.GradientFog>();
				gf.Color = Col3( fog["color"], global::Color.Gray );
				gf.StartDistance = fog["start"]?.GetValue<float>() ?? 0f;
				gf.EndDistance = fog["end"]?.GetValue<float>() ?? 4096f;
			}
			catch ( Exception e ) { SboxApi.WarnOnce( "fog", $"Fog not applied: {e.Message}" ); }
		}

		// Skybox
		var sky = (string)s["skyboxMaterial"];
		if ( !string.IsNullOrEmpty( sky ) )
		{
			try
			{
				var mat = SboxApi.LoadMaterial( sky );
				if ( mat != null )
				{
					// s&box API: verify — SkyBox2D.SkyMaterial
					var sb = holder.Components.Create<Sandbox.SkyBox2D>();
					sb.SkyMaterial = mat;
				}
			}
			catch ( Exception e ) { SboxApi.WarnOnce( "sky", $"Skybox not applied: {e.Message}" ); }
		}
	}
}
