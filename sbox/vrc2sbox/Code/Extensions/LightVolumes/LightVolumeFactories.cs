using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace VRC2Sbox.Extensions.LightVolumes
{
	/// <summary>JSON helpers shared by the Light Volumes factories.</summary>
	internal static class LvJson
	{
		public static float F( JsonObject j, string k, float def )
		{
			try { var n = j?[k]; return n is null ? def : (float)n.AsValue().GetValue<double>(); }
			catch ( Exception ) { return def; }
		}

		public static int I( JsonObject j, string k, int def )
		{
			try { var n = j?[k]; return n is null ? def : (int)n.AsValue().GetValue<double>(); }
			catch ( Exception ) { return def; }
		}

		public static bool B( JsonObject j, string k, bool def )
		{
			try { var n = j?[k]; return n is null ? def : n.AsValue().GetValue<bool>(); }
			catch ( Exception ) { return def; }
		}

		public static string S( JsonObject j, string k )
		{
			try { var n = j?[k]; return n is null ? null : n.AsValue().GetValue<string>(); }
			catch ( Exception ) { return null; }
		}

		public static float[] Arr( JsonNode n, int count )
		{
			var r = new float[count];
			if ( n is not JsonArray a ) return r;
			for ( int i = 0; i < count && i < a.Count; i++ )
			{
				try { r[i] = a[i] is null ? 0f : (float)a[i].AsValue().GetValue<double>(); }
				catch ( Exception ) { r[i] = 0f; }
			}
			return r;
		}

		public static UnityEngine.Color Color( JsonObject j, string k )
		{
			if ( j?[k] is not JsonArray a ) return UnityEngine.Color.white;
			var v = Arr( a, 4 );
			return new UnityEngine.Color( v[0], v[1], v[2], a.Count > 3 ? v[3] : 1f );
		}

		public static UnityEngine.Vector4 V4( JsonNode n )
		{
			var v = Arr( n, 4 );
			return new UnityEngine.Vector4( v[0], v[1], v[2], v[3] );
		}

		/// <summary>Flattens a decoded SPEC §4 value (array, list or single object) into its items.</summary>
		public static IEnumerable<object> Items( object decoded )
		{
			if ( decoded is null ) yield break;
			if ( decoded is string ) { yield return decoded; yield break; }
			if ( decoded is IEnumerable e )
			{
				foreach ( var x in e ) if ( x != null ) yield return x;
				yield break;
			}
			yield return decoded;
		}

		public static LightVolumeComponent AsVolume( object o ) => o switch
		{
			VRCLightVolumes.LightVolumeInstance w => w.Component,
			LightVolumeComponent c => c,
			_ => null,
		};

		public static PointLightVolumeComponent AsPoint( object o ) => o switch
		{
			VRCLightVolumes.PointLightVolumeInstance w => w.Component,
			PointLightVolumeComponent c => c,
			_ => null,
		};
	}

	// ------------------------------------------------------------------------------------------------ factories

	public sealed class LightVolumeManagerFactory : IVrcComponentFactory
	{
		public string Type => "LightVolumeManager";

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject json, VrcLoadContext ctx )
		{
			LightVolumeRuntime.EnsureWorld( ctx?.Root );
			var c = go.AddComponent<LightVolumeManagerComponent>();
			if ( LightVolumeRuntime.HasManager )
				SboxApi.WarnOnce( "lv-2managers", "[VRC2Sbox] Light Volumes: several managers in the world, the first one is used." );
			else
			{
				LightVolumeRuntime.HasManager = true;
				LightVolumeRuntime.Manager = c;
			}
			LightVolumeRuntime.LightProbesBlending = LvJson.B( json, "lightProbesBlending", true );
			LightVolumeRuntime.SharpBounds = LvJson.B( json, "sharpBounds", true );
			LightVolumeRuntime.AutoUpdateVolumes = LvJson.B( json, "autoUpdateVolumes", true );
			LightVolumeRuntime.AdditiveMaxOverdraw = LvJson.I( json, "additiveMaxOverdraw", 4 );
			LightVolumeRuntime.LightsBrightnessCutoff = LvJson.F( json, "lightsBrightnessCutoff", 0.35f );
			c.Enabled = LvJson.B( json, "enabled", true );
			LightVolumeRuntime.MarkDirty();
			return c;
		}

		public void Resolve( Sandbox.Component created, JsonObject json, VrcLoadContext ctx ) { }
	}

	public sealed class LightVolumeInstanceFactory : IVrcComponentFactory
	{
		public string Type => "LightVolumeInstance";

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject json, VrcLoadContext ctx )
		{
			LightVolumeRuntime.EnsureWorld( ctx?.Root );
			var c = go.AddComponent<LightVolumeComponent>( false );
			c.IsDynamic = LvJson.B( json, "isDynamic", false );
			c.IsAdditive = LvJson.B( json, "isAdditive", false );
			c.Color = LvJson.Color( json, "color" );
			c.Intensity = LvJson.F( json, "intensity", 1f );
			c.SmoothBlending = LvJson.F( json, "smoothBlending", 0.25f );
			if ( json?["uvw"] is JsonArray uvw )
			{
				c.BoundsUvwMin0 = uvw.Count > 0 ? LvJson.V4( uvw[0] ) : default;
				c.BoundsUvwMin1 = uvw.Count > 1 ? LvJson.V4( uvw[1] ) : default;
				c.BoundsUvwMin2 = uvw.Count > 2 ? LvJson.V4( uvw[2] ) : default;
			}
			var q = LvJson.Arr( json?["invBakedRotation"], 4 );
			c.InvBakedRotation = json?["invBakedRotation"] is JsonArray ? new UnityEngine.Quaternion( q[0], q[1], q[2], q[3] ) : UnityEngine.Quaternion.identity;
			c.Weight = LvJson.F( json, "weight", 0f );
			c.Order = LvJson.I( json, "order", int.MaxValue );
			if ( c.Order == int.MaxValue ) c.Order = int.MaxValue - 100000 + LightVolumeRuntime.NextOrder();
			c.RegistryIndex = LvJson.I( json, "registryIndex", -1 );
			c.Enabled = LvJson.B( json, "enabled", true );
			return c;
		}

		public void Resolve( Sandbox.Component created, JsonObject json, VrcLoadContext ctx ) { }
	}

	public sealed class PointLightVolumeInstanceFactory : IVrcComponentFactory
	{
		public string Type => "PointLightVolumeInstance";

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject json, VrcLoadContext ctx )
		{
			LightVolumeRuntime.EnsureWorld( ctx?.Root );
			var c = go.AddComponent<PointLightVolumeComponent>( false );
			c.IsDynamic = LvJson.B( json, "isDynamic", false );
			c.LightType = LvJson.I( json, "lightType", 0 );
			c.Color = LvJson.Color( json, "color" );
			c.Intensity = LvJson.F( json, "intensity", 100f );
			c.ShadingStrength = LvJson.F( json, "shadingStrength", 1f );
			c.LightSourceSize = LvJson.F( json, "lightSourceSize", 0.025f );
			c.InverseSquaredRange = LvJson.F( json, "inverseSquaredRange", 1f );
			c.Angle = LvJson.F( json, "angle", 0.5235988f );
			c.ConeFalloff = LvJson.F( json, "coneFalloff", 1f );
			c.SpotCookieAspect = LvJson.F( json, "spotCookieAspect", 1f );
			c.ProjectionMode = LvJson.I( json, "projectionMode", 0 );
			c.CustomSource = LvJson.I( json, "customSource", -1 );
			c.Weight = LvJson.F( json, "weight", 0f );
			c.Order = LvJson.I( json, "order", int.MaxValue );
			if ( c.Order == int.MaxValue ) c.Order = int.MaxValue - 100000 + LightVolumeRuntime.NextOrder();
			c.RegistryIndex = LvJson.I( json, "registryIndex", -1 );
			c.IsRangeDirty = true;
			c.Enabled = LvJson.B( json, "enabled", true );
			return c;
		}

		public void Resolve( Sandbox.Component created, JsonObject json, VrcLoadContext ctx ) { }
	}

	public sealed class LightVolumeAudioLinkFactory : IVrcComponentFactory
	{
		public string Type => "LightVolumeAudioLink";

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject json, VrcLoadContext ctx )
		{
			var c = go.AddComponent<LightVolumeAudioLinkComponent>( false );
			c.AudioBand = LvJson.I( json, "audioBand", 0 );
			c.Delay = LvJson.I( json, "delay", 0 );
			c.SmoothingEnabled = LvJson.B( json, "smoothingEnabled", true );
			c.Smoothing = LvJson.F( json, "smoothing", 0.25f );
			c.Invert = LvJson.B( json, "invert", false );
			c.MinimumAdd = LvJson.F( json, "minimumAdd", 0f );
			c.MaximumAdd = LvJson.F( json, "maximumAdd", 0f );
			c.MinimumMultiply = LvJson.F( json, "minimumMultiply", 1f );
			c.MaximumMultiply = LvJson.F( json, "maximumMultiply", 1f );
			c.ColorMode = LvJson.I( json, "colorMode", -1 );
			c.NormalizeColors = LvJson.B( json, "normalizeColors", true );
			c.Color = LvJson.Color( json, "color" );
			c.SetBaseColor = LvJson.B( json, "setBaseColor", false );
			c.MaterialsIntensity = LvJson.F( json, "materialsIntensity", 2f );
			c.Enabled = LvJson.B( json, "enabled", true );
			return c;
		}

		public void Resolve( Sandbox.Component created, JsonObject json, VrcLoadContext ctx )
		{
			if ( created is not LightVolumeAudioLinkComponent c || ctx?.DecodeValue == null ) return;
			foreach ( var o in LvJson.Items( ctx.DecodeValue( json?["targetLightVolumes"] ) ) )
				if ( LvJson.AsVolume( o ) is { } v ) c.TargetLightVolumes.Add( v );
			foreach ( var o in LvJson.Items( ctx.DecodeValue( json?["targetPointLightVolumes"] ) ) )
				if ( LvJson.AsPoint( o ) is { } p ) c.TargetPointLightVolumes.Add( p );
			foreach ( var o in LvJson.Items( ctx.DecodeValue( json?["targetMeshRenderers"] ) ) )
				if ( o is UnityEngine.Renderer r ) c.TargetMeshRenderers.Add( r );
		}
	}

	public sealed class LightVolumeTVGIFactory : IVrcComponentFactory
	{
		public string Type => "LightVolumeTVGI";

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject json, VrcLoadContext ctx )
		{
			var c = go.AddComponent<LightVolumeTVGIComponent>( false );
			c.AntiFlickering = LvJson.B( json, "antiFlickering", true );
			c.ClampSampleLightness = LvJson.B( json, "clampSampleLightness", false );
			var range = LvJson.Arr( json?["sampleLightnessRange"], 2 );
			if ( json?["sampleLightnessRange"] is JsonArray ) c.SampleLightnessRange = new UnityEngine.Vector2( range[0], range[1] );
			var texPath = LvJson.S( json, "texture" );
			if ( !string.IsNullOrEmpty( texPath ) )
			{
				// s&box API: verify — Texture.Load( BaseFileSystem, path, warnOnMissing ) on a raw source image
				try { c.Texture = Sandbox.Texture.Load( Sandbox.FileSystem.Mounted, texPath, false ); }
				catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] Light Volumes TV GI: '{texPath}' not loaded ({e.Message})." ); }
			}
			c.RenderTextureName = LvJson.S( json, "renderTexture" );
			c.Enabled = LvJson.B( json, "enabled", true );
			return c;
		}

		public void Resolve( Sandbox.Component created, JsonObject json, VrcLoadContext ctx )
		{
			if ( created is not LightVolumeTVGIComponent c || ctx?.DecodeValue == null ) return;
			foreach ( var o in LvJson.Items( ctx.DecodeValue( json?["targetLightVolumes"] ) ) )
				if ( LvJson.AsVolume( o ) is { } v ) c.TargetLightVolumes.Add( v );
			foreach ( var o in LvJson.Items( ctx.DecodeValue( json?["targetPointLightVolumes"] ) ) )
				if ( LvJson.AsPoint( o ) is { } p ) c.TargetPointLightVolumes.Add( p );
		}
	}

	/// <summary>Editor-only legacy components (2.x / early 3.x migration data): nothing to create.</summary>
	public sealed class LightVolumesLegacyFactory : IVrcComponentFactory
	{
		public string Type => "LightVolumesLegacy";
		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject json, VrcLoadContext ctx ) => null;
		public void Resolve( Sandbox.Component created, JsonObject json, VrcLoadContext ctx ) { }
	}

	// ------------------------------------------------------------------------------------------------ world section

	/// <summary>world.json "extensions"["lightVolumes"]: 3D atlas, custom texture array, ambient SH (SPEC §9.5).</summary>
	public sealed class LightVolumesWorldExtension : IVrcWorldExtension
	{
		public string Key => "lightVolumes";

		public void OnWorldLoaded( JsonObject section, VrcLoadContext ctx )
		{
			LightVolumeRuntime.EnsureWorld( ctx?.Root );
			if ( section == null ) return;

			// ---- 3D atlas
			if ( section["atlas"] is JsonObject atlas )
			{
				var path = LvJson.S( atlas, "path" );
				var size = LvJson.Arr( atlas["size"], 3 );
				int w = (int)size[0], h = (int)size[1], d = (int)size[2];
				var data = ReadBytes( path );
				long expected = (long)w * h * d * 8;
				if ( data == null || w <= 0 || h <= 0 || d <= 0 || data.Length < expected )
					Log.Warning( $"[VRC2Sbox] Light Volumes: atlas '{path}' missing or truncated ({data?.Length ?? 0} / {expected} bytes): volumes disabled." );
				else
				{
					try
					{
						// s&box API: verify — Texture.CreateVolume( w, h, d, ImageFormat ).WithData( byte[] ).Finish()
						LightVolumeRuntime.Atlas = Sandbox.Texture.CreateVolume( w, h, d, Sandbox.ImageFormat.RGBA16161616F )
							.WithName( "vrc2sbox_lightvolume_atlas" )
							.WithData( data, (int)expected )
							.Finish();
					}
					catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] Light Volumes: atlas texture not created ({e.Message})." ); }
				}
			}

			// ---- cookies / LUTs / cubemaps
			LightVolumeRuntime.Sources.Clear();
			if ( section["customTextures"] is JsonObject custom )
			{
				var path = LvJson.S( custom, "path" );
				var size = LvJson.Arr( custom["size"], 2 );
				int w = (int)size[0], h = (int)size[1];
				int slices = LvJson.I( custom, "slices", 0 );
				LightVolumeRuntime.CubemapsCount = LvJson.I( custom, "cubemaps", 0 );
				LightVolumeRuntime.CustomWidth = w;
				LightVolumeRuntime.CustomHeight = h;
				if ( custom["sources"] is JsonArray sources )
				{
					foreach ( var s in sources )
					{
						if ( s is not JsonObject so ) { LightVolumeRuntime.Sources.Add( new LightVolumeRuntime.CustomSource { ResolvedId = -1 } ); continue; }
						var avg = LvJson.Arr( so["average"], 4 );
						LightVolumeRuntime.Sources.Add( new LightVolumeRuntime.CustomSource
						{
							Name = LvJson.S( so, "name" ),
							Cube = LvJson.S( so, "kind" ) == "cube",
							ResolvedId = LvJson.I( so, "resolvedId", -1 ),
							Average = so["average"] is JsonArray ? new UnityEngine.Color( avg[0], avg[1], avg[2], avg[3] ) : UnityEngine.Color.white,
						} );
					}
				}
				var data = ReadBytes( path );
				long expected = (long)w * h * slices * 8;
				if ( data == null || w <= 0 || h <= 0 || slices <= 0 || data.Length < expected )
					Log.Warning( $"[VRC2Sbox] Light Volumes: custom textures '{path}' missing or truncated: cookies / LUTs disabled." );
				else
				{
					try
					{
						// s&box API: verify — Texture.CreateArray( w, h, count, ImageFormat ).WithData( byte[] ).Finish()
						LightVolumeRuntime.CustomTextures = Sandbox.Texture.CreateArray( w, h, slices, Sandbox.ImageFormat.RGBA16161616F )
							.WithName( "vrc2sbox_lightvolume_custom" )
							.WithData( data, (int)expected )
							.Finish();
					}
					catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] Light Volumes: custom texture array not created ({e.Message})." ); }
				}
			}

			// ---- constant probe (Unity ambient probe, L1)
			if ( section["ambientSH"] is JsonObject sh )
			{
				LightVolumeRuntime.SHAr = ToV4( sh["r"] );
				LightVolumeRuntime.SHAg = ToV4( sh["g"] );
				LightVolumeRuntime.SHAb = ToV4( sh["b"] );
			}

			LightVolumeRuntime.MarkTexturesDirty();
			Log.Info( $"[VRC2Sbox] Light Volumes: atlas {(LightVolumeRuntime.Atlas != null ? "loaded" : "none")}, {LightVolumeRuntime.Sources.Count} custom texture(s)." );
		}

		static global::Vector4 ToV4( JsonNode n )
		{
			var a = LvJson.Arr( n, 4 );
			return new global::Vector4( a[0], a[1], a[2], a[3] );
		}

		static byte[] ReadBytes( string path )
		{
			if ( string.IsNullOrEmpty( path ) ) return null;
			try
			{
				if ( !Sandbox.FileSystem.Mounted.FileExists( path ) ) return null;
				// s&box API: verify — BaseFileSystem.ReadAllBytes returns Span<byte> (byte[] in older builds); both convert
				ReadOnlySpan<byte> span = Sandbox.FileSystem.Mounted.ReadAllBytes( path );
				return span.ToArray();
			}
			catch ( Exception e )
			{
				Log.Warning( $"[VRC2Sbox] Light Volumes: cannot read '{path}' ({e.Message})." );
				return null;
			}
		}
	}
}
