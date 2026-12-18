// vrc2sbox_lit: the VRC2Sbox PBR material (SPEC §9.3, §9.5). A surface with the material parameters of the
// complex.shader .vmat files written by the VRC2Sbox exporter, so a material only has to change its "shader" line:
//
//   TextureColor, g_vColorTint, TextureNormal, TextureRoughness, TextureMetalness, F_METALNESS_TEXTURE, F_ALPHA_TEST,
//   F_TRANSLUCENT, F_SELF_ILLUM, TextureSelfIllumMask, g_vSelfIllumTint, g_flSelfIllumScale
//   (also read when present: g_vTexCoordScale, g_vTexCoordOffset, g_flAlphaTestReference, g_flOpacityScale,
//    F_RENDER_BACKFACES, TextureAmbientOcclusion)
//
// Lighting: the standard s&box lighting (lights, shadows, environment, fog). When VRC Light Volumes are present
// (_UdonLightVolumeEnabled set by VRC2Sbox.Extensions.LightVolumes), the indirect diffuse light comes from the Light
// Volumes instead (regular + additive volumes + point light volumes, sampled in Unity space), blended with the s&box
// indirect light wherever the original would have used light probes; Light Volume speculars are added to the indirect
// specular when _V2S_LightVolumeSpecular is set. Without Light Volumes it draws like a plain s&box material.
//
// Field ↔ material key convention (s&box surfaces): a Texture2D field X reads "TextureX" (g_tX), a float/floatN field X
// reads g_flX / g_vX, [Feature( "F_..." )] bools read the F_ combos.
// s&box API: verify — written against game/core/shaders/standard.shader and rock_shaded.shader of Facepunch/sbox-public
// (Borealis Slang surfaces, "import sbox.surface.v1", Shade hook); the key mapping above and the struct attributes are
// taken from those files, not tested in the engine.
import sbox.surface.v1;

#include "vrc2sbox/vrc2sbox_common.hlsl"
#include "vrc2sbox/lightvolumes.hlsl"

[Features( FeatureSet.Sbox ), VertexLayout( VertexLayout.Standard ), ShaderFlag( "NeedsLightProbe" )]
public struct Vrc2SboxLit : ISurface
{
	// ---- features (F_ combos)
	[Group( "Translucent" ), Feature( "F_ALPHA_TEST" ), AlphaTest] bool UseAlphaTest;
	[Group( "Translucent" ), Feature( "F_TRANSLUCENT" ), Blend( BlendMode.Alpha )] bool UseTranslucent;
	[Group( "PBR" ), Feature( "F_METALNESS_TEXTURE" )] bool UseMetalnessTexture;
	[Group( "PBR" ), Feature( "F_SELF_ILLUM" )] bool UseSelfIllum;
	[Group( "Rendering" ), Feature( "F_RENDER_BACKFACES" ), TwoSided] bool RenderBackfaces;

	// ---- colour: TextureColor, g_vColorTint (gamma, like complex.shader)
	[Group( "Color", 10, 10 ), Srgb, Opacity] Texture2D Color;
	[Group( "Color", 10, 20 ), Color] float3 ColorTint = float3( 1, 1, 1 );

	// ---- normal: TextureNormal (tangent-space RGB normal map, as exported)
	[Group( "Normal", 20 )] Texture2D Normal;

	// ---- roughness: TextureRoughness (red = roughness)
	[Group( "Roughness", 25 )] Texture2D Roughness;

	// ---- metalness: TextureMetalness with F_METALNESS_TEXTURE (red = metalness), else 0
	[Group( "Metalness", 27 ), Source( "g_tMetalness" ), ShowIf( "UseMetalnessTexture != 0" )] Texture2D MetalnessMap;

	// ---- self illumination: TextureSelfIllumMask, g_vSelfIllumTint (gamma), g_flSelfIllumScale
	[Group( "Self Illum", 30 ), Srgb, ShowIf( "UseSelfIllum != 0" )] Texture2D SelfIllumMask;
	[Group( "Self Illum", 30, 20 ), Color, ShowIf( "UseSelfIllum != 0" )] float3 SelfIllumTint = float3( 1, 1, 1 );
	[Group( "Self Illum", 30, 30 ), Range( 0, 16 ), ShowIf( "UseSelfIllum != 0" )] float SelfIllumScale = 1;

	// ---- other keys the exporter may write
	[Group( "Texture Coordinates", 80, 10 ), Range( 0, 100 )] float2 TexCoordScale = float2( 1, 1 );
	[Group( "Texture Coordinates", 80, 20 ), Range( -1, 1 )] float2 TexCoordOffset;
	[Group( "Translucent" ), Range( 0.01, 0.99 ), ShowIf( "UseAlphaTest != 0" )] float AlphaTestReference = 0.5;
	[Group( "Translucent" ), Range( 0, 1 ), ShowIf( "UseTranslucent != 0" )] float OpacityScale = 1;
	[Group( "Ambient Occlusion", 90 )] Texture2D AmbientOcclusion;

	// A material texture the .vmat didn't set reads the table's default slot (0 or 1), see sbox/material_textures.slang.
	// s&box API: verify — MaterialTexture2D.Slot on a surface's Texture2D field.
	static bool IsSet( MaterialTexture2D t ) { return t.Slot > 1; }

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float2 uv = i.Uv * TexCoordScale + TexCoordOffset;

		float4 color = i.Sample( Color, uv );
		float3 albedo = color.rgb * SrgbGammaToLinear( ColorTint ) * i.VertexTint.rgb;

		o.Albedo = albedo;
		o.Opacity = i.VertexTint.a;
		if ( UseAlphaTest ) o.Opacity = color.a * i.VertexTint.a;
		if ( UseTranslucent ) o.Opacity = color.a * OpacityScale * i.VertexTint.a;
		o.AlphaTestReference = AlphaTestReference;
		o.OpacityUvScale = TexCoordScale;

		if ( IsSet( Normal ) ) o.Normal = i.NormalFromMap( i.Sample( Normal, uv ).rgb );
		o.Roughness = IsSet( Roughness ) ? saturate( i.Sample( Roughness, uv ).r ) : 1.0;
		o.Metalness = UseMetalnessTexture ? saturate( i.Sample( MetalnessMap, uv ).r ) : 0.0;
		if ( IsSet( AmbientOcclusion ) ) o.AmbientOcclusion = i.Sample( AmbientOcclusion, uv ).g; // Unity occlusion maps: green

		if ( UseSelfIllum )
		{
			// complex.shader clamps the scale to 0..1 (standard.shader's saturate( SelfIllumScale )): kept for parity
			o.Emission = i.Sample( SelfIllumMask, uv ).rgb * SrgbGammaToLinear( SelfIllumTint ) * saturate( SelfIllumScale );
		}
	}

	// Lit through the engine, with the indirect diffuse taken from VRC Light Volumes where they exist
	public float4 Shade<L : ISurfaceLighting>( SurfaceInput i, L lighting, inout SurfaceOutput o )
	{
		Evaluate( i, o );
		o = lighting.ApplyDecals( o );
		SurfaceLight light = lighting.LightMaterial( o );

		[branch] if ( LightVolumesEnabled() > 0 && !o.Unlit )
		{
			float3 lvDiffuse, lvSpecular;
			// f0 = the engine's specular colour (albedo / metalness), smoothness = 1 - perceptual roughness
			float probeWeight = V2S_LightVolumeSHSpecularProbe( i.Position, o.Normal, i.View, light.SpecularColor, 1.0 - o.Roughness, lvDiffuse, lvSpecular );
			// Outside the volumes (light probe share) keep the s&box indirect light, inside use the Light Volumes
			light.IndirectDiffuse = lvDiffuse + light.IndirectDiffuse * probeWeight;
			if ( _V2S_LightVolumeSpecular != 0 && o.Specular ) light.IndirectSpecular += lvSpecular;
		}

		float3 shaded = light.Color( o );
		if ( o.Fog && lighting.FogEnabled() ) shaded = lighting.VolumetricFog( lighting.Fog( shaded ) );
		return float4( shaded, o.Opacity );
	}
}
