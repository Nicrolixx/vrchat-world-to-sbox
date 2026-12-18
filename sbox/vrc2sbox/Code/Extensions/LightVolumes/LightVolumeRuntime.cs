using System;
using System.Collections.Generic;

namespace VRC2Sbox.Extensions.LightVolumes
{
	/// <summary>
	/// Native replacement of VRC Light Volumes' LightVolumeManager (SPEC §9.5): keeps the registries of volumes and point
	/// light volumes, packs them exactly like LightVolumeManager.Buffers.cs (WriteLightVolumeShaderData /
	/// WritePointLightShaderData, without shadows and clustering) and pushes the same <c>_UdonLightVolume*</c> /
	/// <c>_UdonPointLightVolume*</c> globals through <see cref="VrcShaderGlobals"/>. All data is in Unity space.
	/// Ticked once per frame by <see cref="LightVolumeFrameSystem"/>, before the globals are applied to the cameras.
	/// </summary>
	public static class LightVolumeRuntime
	{
		public const int MaxVolumes = 32;
		public const int MaxLights = 128;
		public const float ShaderVersion = 3f;
		const float DisabledShadingShadowId = 10000f;

		// ---------------------------------------------------------------- manager settings (LightVolumeManager fields)

		/// <summary>A LightVolumeManager exists in the world.</summary>
		public static bool HasManager { get; internal set; }
		/// <summary>The manager component is enabled (its GameObject active).</summary>
		public static bool ManagerActive => Manager != null && SboxApi.Alive( Manager ) && Manager.Active;
		public static LightVolumeManagerComponent Manager { get; internal set; }

		public static bool LightProbesBlending = true;
		public static bool SharpBounds = true;
		public static bool AutoUpdateVolumes = true;
		public static int AdditiveMaxOverdraw = 4;
		public static float LightsBrightnessCutoff = 0.35f;

		/// <summary>VRC2Sbox multiplier on all Light Volume lighting in the VRC2Sbox shaders (1 = VRChat brightness).</summary>
		public static float Intensity = 1f;
		/// <summary>Add Light Volume speculars in vrc2sbox_lit.shader.</summary>
		public static bool Speculars = true;

		// ---------------------------------------------------------------- textures

		public static Sandbox.Texture Atlas { get; internal set; }
		public static Sandbox.Texture CustomTextures { get; internal set; }
		public static int CustomWidth { get; internal set; }
		public static int CustomHeight { get; internal set; }
		public static int CubemapsCount { get; internal set; }

		internal sealed class CustomSource
		{
			public string Name;
			public bool Cube;
			public int ResolvedId;
			public UnityEngine.Color Average = UnityEngine.Color.white;
		}
		internal static readonly List<CustomSource> Sources = new();

		/// <summary>Source index of a texture by name (runtime SetCustomTexture), or -1.</summary>
		internal static int FindSource( string name )
		{
			for ( int i = 0; i < Sources.Count; i++ ) if ( Sources[i].Name == name ) return i;
			return -1;
		}

		// Constant light probe (_V2S_SHAr/g/b), Unity space
		internal static global::Vector4 SHAr, SHAg, SHAb;

		// ---------------------------------------------------------------- registries

		static readonly List<LightVolumeComponent> s_volumes = new();
		static readonly List<PointLightVolumeComponent> s_points = new();
		static bool s_dirty = true;
		static bool s_texturesDirty = true;
		static int s_nextOrder;

		public static int EnabledCount { get; private set; }
		public static int AdditiveCount { get; private set; }
		public static int PointLightCount { get; private set; }
		static readonly int[] s_enabledIds = new int[MaxVolumes];
		/// <summary>Like LightVolumeManager.EnabledIDs: registry index of each active volume, in shader order.</summary>
		public static int[] EnabledIDs => s_enabledIds;

		public static IReadOnlyList<LightVolumeComponent> Volumes => s_volumes;
		public static IReadOnlyList<PointLightVolumeComponent> PointLights => s_points;

		internal static int NextOrder() => s_nextOrder++;

		internal static void Register( LightVolumeComponent v )
		{
			if ( v != null && !s_volumes.Contains( v ) ) { s_volumes.Add( v ); s_dirty = true; }
		}
		internal static void Unregister( LightVolumeComponent v )
		{
			if ( s_volumes.Remove( v ) ) s_dirty = true;
		}
		internal static void Register( PointLightVolumeComponent p )
		{
			if ( p != null && !s_points.Contains( p ) ) { s_points.Add( p ); s_dirty = true; }
		}
		internal static void Unregister( PointLightVolumeComponent p )
		{
			if ( s_points.Remove( p ) ) s_dirty = true;
		}

		/// <summary>Requests a full repack at the next tick (LightVolumeManager.RequestUpdateVolumes / UpdateVolumes).</summary>
		public static void MarkDirty() => s_dirty = true;
		internal static void MarkTexturesDirty() { s_texturesDirty = true; s_dirty = true; }

		static Sandbox.GameObject s_worldRoot;

		/// <summary>Called by the factories / world extension of a world being loaded: resets the state left by a previous world.</summary>
		internal static void EnsureWorld( Sandbox.GameObject root )
		{
			if ( ReferenceEquals( root, s_worldRoot ) ) return;
			s_worldRoot = root;
			Reset();
		}

		/// <summary>Forgets everything (new world).</summary>
		public static void Reset()
		{
			s_volumes.Clear();
			s_points.Clear();
			Sources.Clear();
			Atlas = null;
			CustomTextures = null;
			CustomWidth = CustomHeight = CubemapsCount = 0;
			HasManager = false;
			Manager = null;
			LightProbesBlending = true;
			SharpBounds = true;
			AutoUpdateVolumes = true;
			AdditiveMaxOverdraw = 4;
			LightsBrightnessCutoff = 0.35f;
			SHAr = SHAg = SHAb = default;
			s_dirty = true;
			s_texturesDirty = true;
			s_nextOrder = 0;
			s_lastEnabled = -1f;
		}

		// ---------------------------------------------------------------- shader buffers (CPU side)

		static readonly global::Vector4[] s_invWorld = new global::Vector4[MaxVolumes * 4];
		static readonly global::Vector4[] s_rotation = new global::Vector4[MaxVolumes * 2];
		static readonly global::Vector4[] s_edge = new global::Vector4[MaxVolumes];
		static readonly global::Vector4[] s_uvw = new global::Vector4[MaxVolumes * 3];
		static readonly global::Vector4[] s_colors = new global::Vector4[MaxVolumes];
		static readonly global::Vector4[] s_pPosition = new global::Vector4[MaxLights];
		static readonly global::Vector4[] s_pColor = new global::Vector4[MaxLights];
		static readonly global::Vector4[] s_pExtra = new global::Vector4[MaxLights];
		static readonly global::Vector4[] s_pDirection = new global::Vector4[MaxLights];
		static readonly global::Vector4[] s_pCustomId = new global::Vector4[MaxLights];

		static readonly Dictionary<string, Sandbox.GpuBuffer<global::Vector4>> s_gpu = new();
		static float s_lastEnabled = -1f;

		// ---------------------------------------------------------------- frame

		/// <summary>Called once per frame: refreshes dynamic transforms and uploads when something changed.</summary>
		public static void Tick()
		{
			if ( !HasManager && s_volumes.Count == 0 && s_points.Count == 0 ) return;

			bool rebuild = s_dirty;
			if ( !rebuild && AutoUpdateVolumes )
			{
				foreach ( var v in s_volumes ) if ( v.IsDynamic && v.IsActive ) { rebuild = true; break; }
				if ( !rebuild ) foreach ( var p in s_points ) if ( p.IsDynamic && p.IsActive ) { rebuild = true; break; }
			}
			// Watch active-state changes of registered objects (GameObject toggled by scripts / animations)
			if ( !rebuild ) rebuild = ActiveSetChanged();
			if ( !rebuild ) return;
			s_dirty = false;

			try { Rebuild(); }
			catch ( Exception e ) { SboxApi.WarnOnce( "lv:rebuild", "[VRC2Sbox] Light Volumes: update failed (" + e.Message + ")." ); }
		}

		static int s_activeHash;
		static int ActiveHash()
		{
			int h = 17;
			foreach ( var v in s_volumes ) h = h * 31 + (v.IsActive ? 1 : 0);
			foreach ( var p in s_points ) h = h * 31 + (p.IsActive ? 1 : 0);
			return h * 31 + (ManagerActive ? 1 : 0);
		}
		static bool ActiveSetChanged()
		{
			int h = ActiveHash();
			if ( h == s_activeHash ) return false;
			s_activeHash = h;
			return true;
		}

		static int CompareByPriority( float wa, int oa, int ra, float wb, int ob, int rb )
		{
			int c = wb.CompareTo( wa );        // higher weight first
			if ( c != 0 ) return c;
			c = oa.CompareTo( ob );            // then lower registry order
			if ( c != 0 ) return c;
			return ra.CompareTo( rb );         // then manager registry index
		}

		/// <summary>Full repack, mirroring LightVolumeManager.UpdateVolumes.</summary>
		static void Rebuild()
		{
			s_activeHash = ActiveHash();
			bool enabled = HasManager ? ManagerActive : false;

			// ---- regular / additive volumes (only with an atlas)
			EnabledCount = 0;
			AdditiveCount = 0;
			if ( enabled && Atlas != null )
			{
				var selected = new List<LightVolumeComponent>();
				foreach ( var v in s_volumes ) if ( v.IsActive ) selected.Add( v );
				selected.Sort( ( a, b ) => CompareByPriority( a.Weight, a.Order, a.RegistryIndex, b.Weight, b.Order, b.RegistryIndex ) );
				if ( selected.Count > MaxVolumes ) selected.RemoveRange( MaxVolumes, selected.Count - MaxVolumes );
				for ( int pass = 0; pass < 2; pass++ )
				{
					bool additivePass = pass == 0;
					foreach ( var v in selected )
					{
						if ( v.IsAdditive != additivePass ) continue;
						if ( v.IsDynamic && AutoUpdateVolumes || !v.HasTransformData ) v.UpdateTransformData();
						s_enabledIds[EnabledCount] = s_volumes.IndexOf( v );
						if ( additivePass ) AdditiveCount++;
						WriteVolume( EnabledCount, v );
						EnabledCount++;
					}
				}
			}

			// ---- point light volumes
			PointLightCount = 0;
			if ( enabled )
			{
				var points = new List<PointLightVolumeComponent>();
				foreach ( var p in s_points ) if ( p.IsActive ) points.Add( p );
				points.Sort( ( a, b ) =>
				{
					// The manager registry array order wins when known (it is already sorted by weight / order)
					if ( a.RegistryIndex >= 0 && b.RegistryIndex >= 0 && a.RegistryIndex != b.RegistryIndex ) return a.RegistryIndex.CompareTo( b.RegistryIndex );
					return CompareByPriority( a.Weight, a.Order, a.RegistryIndex, b.Weight, b.Order, b.RegistryIndex );
				} );
				foreach ( var p in points )
				{
					if ( PointLightCount >= MaxLights ) break;
					if ( p.IsDynamic && AutoUpdateVolumes || !p.HasTransformData ) p.UpdateTransformData();
					if ( p.IsRangeDirty ) ComputePointLightRange( p );
					WritePoint( PointLightCount, p );
					PointLightCount++;
				}
			}

			Upload( enabled );
		}

		// ---------------------------------------------------------------- packing (LightVolumeManager.Buffers.cs)

		static void WriteVolume( int i, LightVolumeComponent v )
		{
			var m = v.InvWorldMatrix;
			for ( int r = 0; r < 4; r++ )
			{
				var row = m.GetRow( r );
				s_invWorld[i * 4 + r] = new global::Vector4( row.x, row.y, row.z, row.w );
			}
			var e = v.InvLocalEdgeSmoothing;
			s_edge[i] = new global::Vector4( e.x, e.y, e.z, 0f );

			var lin = v.Color.linear;
			s_colors[i] = new global::Vector4( lin.r * v.Intensity, lin.g * v.Intensity, lin.b * v.Intensity, v.IsRotated ? 1f : 0f );

			var r0 = v.RelativeRotationRow0;
			var r1 = v.RelativeRotationRow1;
			s_rotation[i * 2] = new global::Vector4( r0.x, r0.y, r0.z, 0f );
			s_rotation[i * 2 + 1] = new global::Vector4( r1.x, r1.y, r1.z, 0f );

			s_uvw[i * 3] = ToS( v.BoundsUvwMin0 );
			s_uvw[i * 3 + 1] = ToS( v.BoundsUvwMin1 );
			s_uvw[i * 3 + 2] = ToS( v.BoundsUvwMin2 );
		}

		static global::Vector4 ToS( UnityEngine.Vector4 v ) => new global::Vector4( v.x, v.y, v.z, v.w );

		/// <summary>LightVolumeManager.Core.cs ComputePointLightRange.</summary>
		internal static void ComputePointLightRange( PointLightVolumeComponent p )
		{
			float cutoff = LightsBrightnessCutoff;
			var color = p.Color;
			if ( p.LightType == 2 )
			{
				float width = MathF.Abs( p.SquaredScale / p.Width );
				float height = p.Height;
				float intensity = p.Intensity * MathF.PI;
				float minSolidAngle = Math.Clamp( cutoff / (MathF.Max( color.r, MathF.Max( color.g, color.b ) ) * intensity), -MathF.PI * 2f, MathF.PI * 2f );
				float area = width * height;
				float widthSquared = width * width;
				float heightSquared = height * height;
				float diagonalTerm = 0.25f * (widthSquared + heightSquared);
				float tangent = MathF.Tan( 0.25f * minSolidAngle );
				float tangentSquared = tangent * tangent;
				float tangentDiagonal = tangentSquared * diagonalTerm;
				float discriminant = MathF.Sqrt( tangentDiagonal * tangentDiagonal + 4.0f * tangentSquared * area * area );
				p.SquaredRange = (discriminant - tangentDiagonal) * 0.125f / tangentSquared;
			}
			else if ( p.ProjectionMode == 1 )
			{
				p.SquaredRange = MathF.Abs( p.SquaredScale / p.InverseSquaredRange );
			}
			else
			{
				float squaredSize = MathF.Abs( p.SquaredScale * p.LightSourceSize * p.LightSourceSize );
				float luminance = MathF.Max( color.r, MathF.Max( color.g, color.b ) );
				p.SquaredRange = MathF.Max( MathF.PI * 2f * luminance * MathF.Abs( p.Intensity ) / (cutoff * cutoff) - 1f, 0f ) * squaredSize;
			}
			if ( float.IsNaN( p.SquaredRange ) || float.IsInfinity( p.SquaredRange ) ) p.SquaredRange = 0f;
			p.IsRangeDirty = false;
		}

		/// <summary>LightVolumeManager.Buffers.cs WritePointLightShaderData (no shadows).</summary>
		static void WritePoint( int i, PointLightVolumeComponent p )
		{
			int lightType = p.LightType;
			int projectionMode = p.ProjectionMode;
			bool isSpot = lightType == 1;
			bool isArea = lightType == 2;
			bool isLut = projectionMode == 1;
			bool isCustomCookie = projectionMode == 2;
			float spotOuterTangent = 0f;
			float spotOuterCosine = 1f;
			float spotCookieAspect = 1f;
			global::Vector4 directionData = default;
			if ( isSpot )
			{
				spotOuterTangent = p.OuterAngleTan;
				if ( isCustomCookie )
				{
					spotCookieAspect = MathF.Max( MathF.Abs( p.SpotCookieAspect ), 0.001f );
					var q = p.Rotation;
					directionData = new global::Vector4( q.x, q.y, q.z, q.w );
				}
				else
				{
					var d = p.Direction;
					spotOuterCosine = p.OuterAngleCos;
					directionData = new global::Vector4( d.x, d.y, d.z, p.ConeFalloff );
				}
			}
			else if ( isArea || isCustomCookie )
			{
				var q = p.Rotation;
				directionData = new global::Vector4( q.x, q.y, q.z, q.w );
			}
			s_pDirection[i] = directionData;

			int resolvedCustomId = -1;
			CustomSource source = null;
			if ( projectionMode != 0 && p.CustomSource >= 0 && p.CustomSource < Sources.Count && CustomTextures != null )
			{
				source = Sources[p.CustomSource];
				resolvedCustomId = source.ResolvedId;
			}
			bool hasAreaCookie = isArea && isCustomCookie && resolvedCustomId >= 0;

			var pp = p.Position;
			float posW;
			float angleData;
			if ( isArea )
			{
				float height = MathF.Max( MathF.Abs( p.Height ), 0.001f );
				posW = MathF.Max( MathF.Abs( p.Width ), 0.001f );
				angleData = 2f + height;
			}
			else
			{
				float typeSign = isSpot ? -1f : 1f;
				if ( isLut ) posW = typeSign * p.InverseSquaredRange / MathF.Max( p.SquaredScale, 0.000001f );
				else posW = typeSign * p.LightSourceSize * p.LightSourceSize * p.SquaredScale;
				if ( isSpot && isCustomCookie ) angleData = spotOuterTangent;
				else angleData = isSpot ? spotOuterCosine : p.OuterAngleCos;
			}
			s_pPosition[i] = new global::Vector4( pp.x, pp.y, pp.z, posW );

			var lin = p.Color.linear;
			var lightColor = new global::Vector4( lin.r * p.Intensity, lin.g * p.Intensity, lin.b * p.Intensity, lin.a * p.Intensity );
			var extraData = lightColor;
			if ( isSpot && isCustomCookie ) extraData = new global::Vector4( spotCookieAspect, extraData.y, extraData.z, extraData.w );
			extraData = new global::Vector4( extraData.x, extraData.y, extraData.z, 0f ); // W = shadow near clip (no shadows)
			var color = lightColor;
			if ( isArea && isCustomCookie && resolvedCustomId >= CubemapsCount && source != null )
			{
				var avg = source.Average;
				if ( avg.a <= 0f ) avg = UnityEngine.Color.white;
				color = new global::Vector4( extraData.x * avg.r, extraData.y * avg.g, extraData.z * avg.b, color.w );
			}
			s_pColor[i] = new global::Vector4( color.x, color.y, color.z, angleData );
			s_pExtra[i] = extraData;

			float shaderCustomId = 0f;
			if ( resolvedCustomId >= 0 )
			{
				if ( isLut ) shaderCustomId = isSpot ? resolvedCustomId + 1 : resolvedCustomId;
				else if ( isCustomCookie ) shaderCustomId = -resolvedCustomId - 1;
			}
			float shadingStrength = Math.Clamp( p.ShadingStrength, 0f, 1f );
			float shadowMapId = DisabledShadingShadowId;
			if ( shadingStrength > 0f )
			{
				shadowMapId = 0f; // baked shadows are not supported: normal-mask shading only
				float shadingFade = 1f - shadingStrength;
				if ( shadingFade > 0f ) shadowMapId += shadingFade;
			}
			float customDataW = 0f;
			if ( hasAreaCookie )
			{
				float mirror = p.AreaCookieMirror;
				customDataW = MathF.Abs( mirror ) >= 0.5f ? mirror : 1f;
			}
			s_pCustomId[i] = new global::Vector4( shaderCustomId, shadowMapId, p.SquaredRange, customDataW );
		}

		// ---------------------------------------------------------------- upload

		static void SetBuffer( string name, global::Vector4[] data )
		{
			if ( !s_gpu.TryGetValue( name, out var buffer ) || buffer == null )
			{
				// s&box API: verify — GpuBuffer<T>( int elementCount, UsageFlags = Structured, string debugName )
				buffer = new Sandbox.GpuBuffer<global::Vector4>( data.Length, debugName: name );
				s_gpu[name] = buffer;
				VrcShaderGlobals.SetBuffer( name, buffer );
			}
			buffer.SetData( data.AsSpan() );
		}

		static void Upload( bool enabled )
		{
			if ( s_texturesDirty )
			{
				s_texturesDirty = false;
				if ( Atlas != null ) VrcShaderGlobals.Set( "_UdonLightVolume", Atlas );
				if ( CustomTextures != null )
				{
					VrcShaderGlobals.Set( "_UdonPointLightVolumeTexture", CustomTextures );
					VrcShaderGlobals.Set( "_UdonPointLightVolumeTextureTexelCount", (float)(CustomWidth * CustomHeight) );
					VrcShaderGlobals.Set( "_UdonPointLightVolumeTextureMaxMip", 0f );
				}
				VrcShaderGlobals.Set( "_V2S_SHAr", SHAr );
				VrcShaderGlobals.Set( "_V2S_SHAg", SHAg );
				VrcShaderGlobals.Set( "_V2S_SHAb", SHAb );
			}

			VrcShaderGlobals.Set( "_UdonLightVolumeVersion", ShaderVersion );
			VrcShaderGlobals.Set( "_UdonLightVolumeCount", (float)EnabledCount );
			VrcShaderGlobals.Set( "_UdonLightVolumeAdditiveCount", (float)AdditiveCount );
			VrcShaderGlobals.Set( "_UdonLightVolumeProbesBlend", LightProbesBlending ? 1f : 0f );
			VrcShaderGlobals.Set( "_UdonLightVolumeSharpBounds", SharpBounds ? 1f : 0f );
			VrcShaderGlobals.Set( "_UdonLightVolumeAdditiveMaxOverdraw", (float)AdditiveMaxOverdraw );
			VrcShaderGlobals.Set( "_UdonPointLightVolumeCount", (float)PointLightCount );
			VrcShaderGlobals.Set( "_UdonPointLightVolumeCubeCount", (float)CubemapsCount );
			VrcShaderGlobals.Set( "_UdonLightBrightnessCutoff", LightsBrightnessCutoff );
			VrcShaderGlobals.Set( "_V2S_LightVolumeIntensity", Intensity );
			VrcShaderGlobals.Set( "_V2S_LightVolumeSpecular", Speculars ? 1f : 0f );

			SetBuffer( "_UdonLightVolumeInvWorldMatrix", s_invWorld );
			SetBuffer( "_UdonLightVolumeRotation", s_rotation );
			SetBuffer( "_UdonLightVolumeInvLocalEdgeSmooth", s_edge );
			SetBuffer( "_UdonLightVolumeUvwScale", s_uvw );
			SetBuffer( "_UdonLightVolumeColor", s_colors );
			SetBuffer( "_UdonPointLightVolumePosition", s_pPosition );
			SetBuffer( "_UdonPointLightVolumeColor", s_pColor );
			SetBuffer( "_UdonPointLightVolumeExtraData", s_pExtra );
			SetBuffer( "_UdonPointLightVolumeDirection", s_pDirection );
			SetBuffer( "_UdonPointLightVolumeCustomID", s_pCustomId );

			// Last, like the manager: the flag only goes up once the data is in place
			float flag = enabled ? 1f : 0f;
			if ( flag != s_lastEnabled )
			{
				s_lastEnabled = flag;
				VrcShaderGlobals.Set( "_UdonLightVolumeEnabled", flag );
			}
		}
	}
}
