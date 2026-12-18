using System.Collections.Generic;
using VRC2Sbox;

// VRChat rendering helpers (VRCShader, VRCGraphics, VRCRenderTexture) and related Unity types, used by video players
// such as ProTV (SPEC §9.11). There is no GPU blit from scripts in s&box: VRCGraphics.Blit records that the destination
// now shows the source (a texture alias, see VrcTextureAliases), which is enough for the usual "copy the video frame into
// a RenderTexture / global texture" pattern. Shader effects of the blit material are not applied.

namespace VRC2Sbox
{
	/// <summary>
	/// Live texture behind a shim texture: a RenderTexture that received a VRCGraphics.Blit (or a video override set by an
	/// extension) resolves to the s&amp;box texture of its source. Extensions listen to <see cref="OnChanged"/> to push the
	/// texture to materials (e.g. a RenderTexture asset used by screens).
	/// </summary>
	public static class VrcTextureAliases
	{
		static readonly Dictionary<UnityEngine.Texture, Sandbox.Texture> s_blit = new();
		static readonly Dictionary<UnityEngine.Texture, Sandbox.Texture> s_override = new();

		/// <summary>(destination, resolved texture or null) after a blit or an override change.</summary>
		public static event System.Action<UnityEngine.Texture, Sandbox.Texture> OnChanged;

		/// <summary>The s&amp;box texture currently shown by <paramref name="t"/> (override, blit alias, or its own native).</summary>
		public static Sandbox.Texture Resolve( UnityEngine.Texture t )
		{
			if ( t is null ) return null;
			if ( s_override.TryGetValue( t, out var o ) && o != null ) return o;
			if ( s_blit.TryGetValue( t, out var b ) ) return b;
			return t.Native;
		}

		/// <summary>Called by VRCGraphics.Blit: dst now shows src.</summary>
		public static void Blit( UnityEngine.Texture src, UnityEngine.Texture dst )
		{
			if ( dst is null ) return;
			var tex = Resolve( src );
			if ( s_blit.TryGetValue( dst, out var cur ) && cur == tex ) return;
			s_blit[dst] = tex;
			Notify( dst );
		}

		/// <summary>Forces what <paramref name="dst"/> shows (null = back to blits), e.g. the frame of a native video player.</summary>
		public static void SetOverride( UnityEngine.Texture dst, Sandbox.Texture tex )
		{
			if ( dst is null ) return;
			s_override.TryGetValue( dst, out var cur );
			if ( cur == tex ) return;
			if ( tex == null ) s_override.Remove( dst ); else s_override[dst] = tex;
			Notify( dst );
		}

		public static void Clear( UnityEngine.Texture dst )
		{
			if ( dst is null ) return;
			bool a = s_blit.Remove( dst ), b = s_override.Remove( dst );
			if ( a || b ) Notify( dst );
		}

		static void Notify( UnityEngine.Texture dst )
		{
			try { OnChanged?.Invoke( dst, Resolve( dst ) ); }
			catch ( System.Exception e ) { SboxApi.WarnOnce( "texalias", "VrcTextureAliases listener failed: " + e.Message ); }
		}
	}
}

namespace VRC.SDKBase
{
	using UnityEngine;

	/// <summary>VRChat's whitelisted Shader API: global values go to <see cref="VrcShaderGlobals"/> (same names).</summary>
	public static class VRCShader
	{
		public static int PropertyToID( string name ) => Shader.PropertyToID( name );
		static string N( int id ) => Shader.IdToName( id );

		public static void SetGlobalFloat( int id, float value ) => VrcShaderGlobals.Set( N( id ), value );
		public static void SetGlobalInteger( int id, int value ) => VrcShaderGlobals.Set( N( id ), value );
		public static void SetGlobalInt( int id, int value ) => VrcShaderGlobals.Set( N( id ), value );
		public static void SetGlobalVector( int id, Vector4 value ) => VrcShaderGlobals.Set( N( id ), new global::Vector4( value.x, value.y, value.z, value.w ) );
		public static void SetGlobalColor( int id, Color value ) => VrcShaderGlobals.Set( N( id ), new global::Vector4( value.r, value.g, value.b, value.a ) );
		public static void SetGlobalTexture( int id, Texture value )
		{
			var tex = VrcTextureAliases.Resolve( value );
			if ( tex == null ) VrcShaderGlobals.Remove( N( id ) );
			else VrcShaderGlobals.Set( N( id ), tex );
		}
		/// <summary>Matrices are stored as 4 row vectors: name + "_Row0".."_Row3" (no float4x4 global in VrcShaderGlobals).</summary>
		public static void SetGlobalMatrix( int id, Matrix4x4 m )
		{
			string n = N( id );
			for ( int r = 0; r < 4; r++ )
			{
				var row = m.GetRow( r );
				VrcShaderGlobals.Set( n + "_Row" + r, new global::Vector4( row.x, row.y, row.z, row.w ) );
			}
		}
	}

	/// <summary>VRChat's whitelisted Graphics API (see the file comment: blits are texture aliases).</summary>
	public static class VRCGraphics
	{
		public static void Blit( Texture source, RenderTexture dest ) => VrcTextureAliases.Blit( source, dest );
		public static void Blit( Texture source, RenderTexture dest, Material mat ) => VrcTextureAliases.Blit( source, dest );
		public static void Blit( Texture source, RenderTexture dest, Material mat, int pass ) => VrcTextureAliases.Blit( source, dest );
		public static void Blit( Texture source, RenderTexture dest, Vector2 scale, Vector2 offset ) => VrcTextureAliases.Blit( source, dest );
		public static void Blit( Texture source, RenderTexture dest, int sourceDepthSlice, int destDepthSlice ) => VrcTextureAliases.Blit( source, dest );
		public static void Blit( Texture source, Material mat ) { }
		public static void Blit( Texture source, Material mat, int pass ) { }
		public static void DrawMeshInstanced( Mesh mesh, int submeshIndex, Material material, Matrix4x4[] matrices ) { }
	}

	public static class VRCRenderTexture
	{
		public static RenderTexture GetTemporary( int width, int height ) => new RenderTexture( width, height, 0 ) { name = "TempRT" };
		public static RenderTexture GetTemporary( int width, int height, int depthBuffer ) => new RenderTexture( width, height, depthBuffer ) { name = "TempRT" };
		public static RenderTexture GetTemporary( int width, int height, int depthBuffer, RenderTextureFormat format )
			=> new RenderTexture( width, height, depthBuffer, format ) { name = "TempRT" };
		public static RenderTexture GetTemporary( int width, int height, int depthBuffer, RenderTextureFormat format, RenderTextureReadWrite readWrite )
			=> new RenderTexture( width, height, depthBuffer, format ) { name = "TempRT" };
		public static RenderTexture GetTemporary( int width, int height, int depthBuffer, RenderTextureFormat format, RenderTextureReadWrite readWrite, int antiAliasing )
			=> new RenderTexture( width, height, depthBuffer, format ) { name = "TempRT", antiAliasing = antiAliasing };
		public static void ReleaseTemporary( RenderTexture temp ) { VrcTextureAliases.Clear( temp ); temp?.Release(); }
	}
}

namespace UnityEngine
{
	public enum RenderTextureFormat
	{
		ARGB32 = 0, Depth = 1, ARGBHalf = 2, Shadowmap = 3, RGB565 = 4, ARGB4444 = 5, ARGB1555 = 6, Default = 7, ARGB2101010 = 8,
		DefaultHDR = 9, ARGB64 = 10, ARGBFloat = 11, RGFloat = 12, RGHalf = 13, RFloat = 14, RHalf = 15, R8 = 16, ARGBInt = 17,
		RGInt = 18, RInt = 19, BGRA32 = 20, RGB111110Float = 22, RG32 = 23, RGBAUShort = 24, RG16 = 25, BGRA10101010_XR = 26,
		BGR101010_XR = 27, R16 = 28
	}
	public enum RenderTextureReadWrite { Default = 0, Linear = 1, sRGB = 2 }

	/// <summary>Scene render settings: the skybox material is stored (swapping skyboxes at runtime is not applied).</summary>
	public static class RenderSettings
	{
		public static Material skybox { get; set; }
		public static Color ambientLight { get; set; } = Color.gray;
		public static Color ambientSkyColor { get; set; } = Color.gray;
		public static float ambientIntensity { get; set; } = 1f;
		public static bool fog { get; set; }
		public static Color fogColor { get; set; } = Color.gray;
		public static float fogDensity { get; set; } = 0.01f;
		public static float fogStartDistance { get; set; }
		public static float fogEndDistance { get; set; } = 300f;
		public static float reflectionIntensity { get; set; } = 1f;
		public static Light sun { get; set; }
	}

	public static class RendererExtensions
	{
		public static void UpdateGIMaterials( this Renderer renderer ) { }
	}

	public static class DynamicGI
	{
		public static void UpdateEnvironment() { }
		public static void SetEmissive( Renderer renderer, Color color ) { }
	}
}

namespace UnityEngine.Rendering
{
	public enum TextureDimension { Unknown = -1, None = 0, Any = 1, Tex2D = 2, Tex3D = 3, Cube = 4, Tex2DArray = 5, CubeArray = 6 }
}

namespace UnityEngine.UI
{
	public class GraphicRaycaster : GhostBehaviour
	{
		public bool ignoreReversedGraphics { get; set; } = true;
	}
}
