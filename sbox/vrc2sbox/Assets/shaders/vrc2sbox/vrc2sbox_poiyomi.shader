//=========================================================================================================================
// vrc2sbox_poiyomi.shader
//
// Poiyomi Toon / Pro, the subset used by world props and environments (SPEC §9.3, §9.7). Written by the VRC2Sbox
// exporter (Editor/Extensions/Poiyomi). Lighting is s&box's own (lights, shadows, envmaps, fog) plus:
//   - VRC Light Volumes as indirect diffuse (lightvolumes.hlsl, global _UdonLightVolumeEnabled),
//   - an optional toon diffuse (ramp texture / smooth border / flat) with shadow strength and colour,
//   - matcap, Poiyomi-style rim light, emission x2 (scroll, blink, AudioLink), one UV decal,
//   - AudioLink (audiolink.hlsl) on emission, matcap and rim.
//
// Conventions:
//   - UV maths runs in Unity's convention (v up, Poiyomi's _ST and panning as-is): the exported mesh has v' = 1 - v, so
//     uvUnity = ( u, 1 - v' ) and a texture is sampled at ( u, 1 - vUnity ).
//   - Colour parameters are written as Unity stores them (gamma) and linearised here, as complex.shader does.
//   - Panning values are Poiyomi's (UV per _Time.x, i.e. per 20 s); rotation speeds are degrees per _Time.z (2 s^-1).
//   - Spots where the s&box shader API is uncertain are marked "s&box API: verify".
//
// Legacy VFX .shader format (FEATURES / MODES / COMMON / VS / PS, Material + ShadingModelStandard helpers), as in
// sbox-public's core shaders; the engine still compiles it (Borealis converts it to a surface when it can).
//=========================================================================================================================

HEADER
{
	Description = "VRC2Sbox: Poiyomi Toon (world subset) with VRC Light Volumes and AudioLink";
	Version = 1;
}

//=========================================================================================================================

FEATURES
{
	#include "common/features.hlsl" // F_RENDER_BACKFACES, F_DO_NOT_CAST_SHADOWS, F_ADDITIVE_BLEND, F_TEXTURE_FILTERING

	Feature( F_ALPHA_TEST, 0..1, "Translucent" );
	Feature( F_TRANSLUCENT, 0..1, "Translucent" );
	FeatureRule( Allow1( F_TRANSLUCENT, F_ALPHA_TEST ), "Translucent and Alpha Test are not compatible" );
	FeatureRule( Requires1( F_ADDITIVE_BLEND, F_TRANSLUCENT ), "Requires translucency" );

	Feature( F_TOON, 0..1, "Poiyomi" );
	Feature( F_EMISSION, 0..1, "Poiyomi" );
	Feature( F_MATCAP, 0..1, "Poiyomi" );
	Feature( F_RIM, 0..1, "Poiyomi" );
	Feature( F_AUDIOLINK, 0..1, "Poiyomi" );
}

//=========================================================================================================================

MODES
{
	Forward();
	Depth( S_MODE_DEPTH );
	ToolsShadingComplexity( "tools_shading_complexity.shader" );
}

//=========================================================================================================================

COMMON
{
	#include "common/shared.hlsl"
}

//=========================================================================================================================

struct VertexInput
{
	#include "common/vertexinput.hlsl"
	// Mesh vertex colour. s&box API: verify — semantic name of the colour stream for legacy .shader vertex inputs.
	float4 vColor : COLOR0 < Semantic( Color ); >;
};

struct PixelInput
{
	#include "common/pixelinput.hlsl"
	// s&box API: verify — TEXCOORD8/9 are free in common/pixelinput.hlsl (it uses 0-4, 6, 7, 11).
	float4 vMeshColor : TEXCOORD8;
	float3 vPositionOs : TEXCOORD9;
};

//=========================================================================================================================

VS
{
	#include "common/vertex.hlsl"

	PixelInput MainVs( VertexInput i )
	{
		PixelInput o = ProcessVertex( i );
		o.vMeshColor = i.vColor;
		o.vPositionOs = i.vPositionOs.xyz;
		return FinalizeVertex( o );
	}
}

//=========================================================================================================================

PS
{
	StaticCombo( S_ALPHA_TEST, F_ALPHA_TEST, Sys( ALL ) );
	StaticCombo( S_TRANSLUCENT, F_TRANSLUCENT, Sys( ALL ) );
	StaticCombo( S_ADDITIVE_BLEND, F_ADDITIVE_BLEND, Sys( ALL ) );
	StaticCombo( S_RENDER_BACKFACES, F_RENDER_BACKFACES, Sys( ALL ) );
	StaticCombo( S_TOON, F_TOON, Sys( ALL ) );
	StaticCombo( S_EMISSION, F_EMISSION, Sys( ALL ) );
	StaticCombo( S_MATCAP, F_MATCAP, Sys( ALL ) );
	StaticCombo( S_RIM, F_RIM, Sys( ALL ) );
	StaticCombo( S_AUDIOLINK, F_AUDIOLINK, Sys( ALL ) );

	// ---------------------------------------------------------------------------------------------------- Samplers
	// s&box API: verify — AddressU/AddressV annotation values (WRAP / CLAMP) as in the legacy VFX sampler syntax.
	SamplerState g_sPoiWrap < Filter( ANISOTROPIC ); MaxAniso( 8 ); AddressU( WRAP ); AddressV( WRAP ); >;
	SamplerState g_sPoiClamp < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); >;

	// ---------------------------------------------------------------------------------------------------- Main
	CreateInputTexture2D( TextureColor, Srgb, 8, "", "_color", "Poiyomi Main,10/10", Default4( 1.0, 1.0, 1.0, 1.0 ) );
	Texture2D g_tColor < Channel( RGBA, Box( TextureColor ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
	#define MATERIAL_ALPHA_TEXTURE g_tColor
	TextureAttribute( RepresentativeTexture, g_tColor );

	float4 g_vMainColor < UiType( Color ); Default4( 1.0, 1.0, 1.0, 1.0 ); UiGroup( "Poiyomi Main,10/20" ); >;
	float4 g_vMainTex_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Main,10/30" ); >;
	float2 g_vMainTexPan < Default2( 0.0, 0.0 ); UiGroup( "Poiyomi Main,10/31" ); >;
	float g_flVertexColor < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Poiyomi Main,10/40" ); >;
	float g_flVertexColorAlpha < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Poiyomi Main,10/41" ); >;
	float g_flSaturation < Default( 0.0 ); Range( -1.0, 10.0 ); UiGroup( "Poiyomi Main,10/50" ); >;
	float g_flBrightness < Default( 0.0 ); Range( -1.0, 2.0 ); UiGroup( "Poiyomi Main,10/51" ); >;

	// ---------------------------------------------------------------------------------------------------- Alpha
	CreateInputTexture2D( TextureAlphaMask, Linear, 8, "", "_alpha", "Poiyomi Alpha,20/10", Default( 1.0 ) );
	Texture2D g_tAlphaMask < Channel( R, Box( TextureAlphaMask ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
	float g_flAlphaMaskMode < Default( 0.0 ); Range( 0.0, 4.0 ); UiGroup( "Poiyomi Alpha,20/20" ); >; // 0 off, 1 replace, 2 multiply, 3 add, 4 subtract
	float4 g_vAlphaMask_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Alpha,20/21" ); >;
	float g_flAlphaMod < Default( 0.0 ); Range( -1.0, 1.0 ); UiGroup( "Poiyomi Alpha,20/30" ); >;

	// ---------------------------------------------------------------------------------------------------- Normal
	CreateInputTexture2D( TextureNormal, Linear, 8, "NormalizeNormals", "_normal", "Poiyomi Normal,30/10", Default3( 0.5, 0.5, 1.0 ) );
	Texture2D g_tNormal < Channel( RGB, Box( TextureNormal ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
	float g_flNormalStrength < Default( 1.0 ); Range( 0.0, 10.0 ); UiGroup( "Poiyomi Normal,30/20" ); >;
	float4 g_vNormal_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Normal,30/21" ); >;
	CreateInputTexture2D( TextureDetailNormal, Linear, 8, "NormalizeNormals", "_detail", "Poiyomi Normal,30/30", Default3( 0.5, 0.5, 1.0 ) );
	Texture2D g_tDetailNormal < Channel( RGB, Box( TextureDetailNormal ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
	CreateInputTexture2D( TextureDetailMask, Linear, 8, "", "_detailmask", "Poiyomi Normal,30/40", Default( 1.0 ) );
	Texture2D g_tDetailMask < Channel( R, Box( TextureDetailMask ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
	float g_flDetailNormalStrength < Default( 0.0 ); Range( 0.0, 10.0 ); UiGroup( "Poiyomi Normal,30/31" ); >;
	float4 g_vDetailNormal_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Normal,30/32" ); >;
	float4 g_vDetailMask_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Normal,30/41" ); >;

	// ---------------------------------------------------------------------------------------------------- PBR
	CreateInputTexture2D( TextureRoughness, Linear, 8, "", "_rough", "Poiyomi PBR,40/10", Default( 1.0 ) );
	CreateInputTexture2D( TextureMetalness, Linear, 8, "", "_metal", "Poiyomi PBR,40/20", Default( 0.0 ) );
	Texture2D g_tRm < Channel( R, Box( TextureRoughness ), Linear ); Channel( G, Box( TextureMetalness ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
	float4 g_vRm_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi PBR,40/30" ); >;
	CreateInputTexture2D( TextureAmbientOcclusion, Linear, 8, "", "_ao", "Poiyomi PBR,40/40", Default( 1.0 ) );
	Texture2D g_tAmbientOcclusion < Channel( R, Box( TextureAmbientOcclusion ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
	float4 g_vAmbientOcclusion_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi PBR,40/41" ); >;
	float g_flAmbientOcclusion < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Poiyomi PBR,40/42" ); >;
	float g_flReflectionStrength < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Poiyomi PBR,40/50" ); >;
	float g_flSpecularStrength < Default( 1.0 ); Range( 0.0, 5.0 ); UiGroup( "Poiyomi PBR,40/51" ); >;

	// ---------------------------------------------------------------------------------------------------- Lighting
	float g_flLightVolumes < Default( 1.0 ); Range( 0.0, 1.0 ); UiGroup( "Poiyomi Lighting,50/10" ); >;
	float g_flLightVolumesSpecular < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Poiyomi Lighting,50/11" ); >;
	float4 g_vLightingLimits < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Lighting,50/20" ); >; // min brightness, max brightness (0 = off), monochromatic, unlit
	#if ( S_TOON )
		CreateInputTexture2D( TextureToonRamp, Srgb, 8, "", "_ramp", "Poiyomi Lighting,50/30", Default3( 1.0, 1.0, 1.0 ) );
		Texture2D g_tToonRamp < Channel( RGB, Box( TextureToonRamp ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
		float g_flToonMode < Default( 1.0 ); Range( 0.0, 2.0 ); UiGroup( "Poiyomi Lighting,50/31" ); >; // 0 ramp texture, 1 smooth border, 2 flat
		float4 g_vToonParams < Default4( 0.5, 0.1, 0.0, 1.0 ); UiGroup( "Poiyomi Lighting,50/32" ); >; // border, blur, ramp offset, shadow strength
		float4 g_vShadowColor < UiType( Color ); Default4( 1.0, 1.0, 1.0, 1.0 ); UiGroup( "Poiyomi Lighting,50/33" ); >;
	#endif

	// ---------------------------------------------------------------------------------------------------- Decal (decal 0)
	float g_flDecal < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Poiyomi Decal,60/10" ); >;
	CreateInputTexture2D( TextureDecal, Srgb, 8, "", "_decal", "Poiyomi Decal,60/20", Default4( 1.0, 1.0, 1.0, 1.0 ) );
	Texture2D g_tDecal < Channel( RGBA, Box( TextureDecal ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
	float4 g_vDecalColor < UiType( Color ); Default4( 1.0, 1.0, 1.0, 1.0 ); UiGroup( "Poiyomi Decal,60/30" ); >;
	float4 g_vDecalTransform < Default4( 0.5, 0.5, 0.0, 0.0 ); UiGroup( "Poiyomi Decal,60/40" ); >; // position xy, rotation (deg), rotation speed
	float4 g_vDecalScale < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Decal,60/41" ); >;     // scale xy, tiled
	float4 g_vDecalSideOffset < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Decal,60/42" ); >;
	float4 g_vDecalBlend < Default4( 0.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Decal,60/50" ); >;     // blend type, alpha, emission strength

	// ---------------------------------------------------------------------------------------------------- Matcap (matcap 0)
	#if ( S_MATCAP )
		CreateInputTexture2D( TextureMatcap, Srgb, 8, "", "_matcap", "Poiyomi Matcap,70/10", Default4( 1.0, 1.0, 1.0, 1.0 ) );
		Texture2D g_tMatcap < Channel( RGBA, Box( TextureMatcap ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
		CreateInputTexture2D( TextureMatcapMask, Linear, 8, "", "_matcapmask", "Poiyomi Matcap,70/20", Default( 1.0 ) );
		Texture2D g_tMatcapMask < Channel( R, Box( TextureMatcapMask ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
		float4 g_vMatcapMask_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Matcap,70/21" ); >;
		float4 g_vMatcapColor < UiType( Color ); Default4( 1.0, 1.0, 1.0, 1.0 ); UiGroup( "Poiyomi Matcap,70/30" ); >;
		float4 g_vMatcapParams < Default4( 1.0, 0.43, 1.0, 1.0 ); UiGroup( "Poiyomi Matcap,70/40" ); >;  // intensity, border, UV mode, normal strength
		float4 g_vMatcapBlend < Default4( 1.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Matcap,70/50" ); >;   // replace, multiply, add, screen
		float4 g_vMatcapBlend2 < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Matcap,70/51" ); >;  // mixed, unlit add, emission, hide in shadow
		float g_flMatcapBaseColorMix < Default( 0.0 ); Range( 0.0, 1.0 ); UiGroup( "Poiyomi Matcap,70/52" ); >;
		float4 g_vMatcapALAlpha < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Matcap,70/60" ); >;    // min, max, band, enabled
		float4 g_vMatcapALEmission < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Matcap,70/61" ); >; // min, max, band
		float4 g_vMatcapALIntensity < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Matcap,70/62" ); >;// min, max, band
	#endif

	// ---------------------------------------------------------------------------------------------------- Rim
	#if ( S_RIM )
		CreateInputTexture2D( TextureRim, Srgb, 8, "", "_rim", "Poiyomi Rim,80/10", Default4( 1.0, 1.0, 1.0, 1.0 ) );
		Texture2D g_tRim < Channel( RGBA, Box( TextureRim ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
		CreateInputTexture2D( TextureRimMask, Linear, 8, "", "_rimmask", "Poiyomi Rim,80/20", Default( 1.0 ) );
		Texture2D g_tRimMask < Channel( R, Box( TextureRimMask ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
		float4 g_vRimColor < UiType( Color ); Default4( 1.0, 1.0, 1.0, 1.0 ); UiGroup( "Poiyomi Rim,80/30" ); >;
		float4 g_vRimShape < Default4( 0.8, 0.65, 1.0, 1.0 ); UiGroup( "Poiyomi Rim,80/40" ); >;   // width, blur, power, normal strength
		float4 g_vRimBlend < Default4( 0.0, 1.0, 0.0, 1.0 ); UiGroup( "Poiyomi Rim,80/50" ); >;    // blend mode, blend strength, base colour mix, brightness
		float4 g_vRimOptions < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Rim,80/60" ); >;  // emission, invert, linear, hide in shadow
		float4 g_vRimALWidth < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Rim,80/70" ); >;      // min, max, band
		float4 g_vRimALEmission < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Rim,80/71" ); >;   // min, max, band
		float4 g_vRimALBrightness < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Rim,80/72" ); >; // min, max, band
	#endif

	// ---------------------------------------------------------------------------------------------------- Emission (slots 0 and 1)
	#if ( S_EMISSION )
		CreateInputTexture2D( TextureEmission0, Srgb, 8, "", "_emission", "Poiyomi Emission 0,90/10", Default4( 1.0, 1.0, 1.0, 1.0 ) );
		Texture2D g_tEmission0 < Channel( RGBA, Box( TextureEmission0 ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
		CreateInputTexture2D( TextureEmissionMask0, Linear, 8, "", "_emissionmask", "Poiyomi Emission 0,90/20", Default( 1.0 ) );
		Texture2D g_tEmissionMask0 < Channel( R, Box( TextureEmissionMask0 ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
		float4 g_vEmission0Color < UiType( Color ); Default4( 1.0, 1.0, 1.0, 1.0 ); UiGroup( "Poiyomi Emission 0,90/30" ); >;
		float4 g_vEmission0Params < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 0,90/31" ); >;     // strength, base colour as map, replace, AL theme (0 off, 1-4)
		float4 g_vEmission0Map_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 0,90/32" ); >;
		float4 g_vEmission0Mask_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 0,90/33" ); >;
		float4 g_vEmission0Pan < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 0,90/34" ); >;        // map pan xy, mask pan zw
		float4 g_vEmission0Scroll < Default4( 0.0, 10.0, 10.0, 20.0 ); UiGroup( "Poiyomi Emission 0,90/40" ); >;  // enabled, width, velocity, interval
		float4 g_vEmission0ScrollDir < Default4( 0.0, -10.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 0,90/41" ); >;// direction xyz (Unity object space), offset
		float4 g_vEmission0Blink < Default4( 0.0, 0.0, 1.0, 4.0 ); UiGroup( "Poiyomi Emission 0,90/50" ); >;     // enabled, min, max, velocity
		float4 g_vEmission0Blink2 < Default4( 0.0, 0.0, 0.5, 0.0 ); UiGroup( "Poiyomi Emission 0,90/51" ); >;    // mode, offset, duty, scroll uses vertex colour
		float4 g_vEmission0ALStrength < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 0,90/60" ); >; // enabled, band, add min, add max
		float4 g_vEmission0ALMult < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 0,90/61" ); >;     // mult min, mult max, band
		float4 g_vEmission0ALCenterOut < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 0,90/62" ); >;// add min, add max, band

		CreateInputTexture2D( TextureEmission1, Srgb, 8, "", "_emission1", "Poiyomi Emission 1,91/10", Default4( 1.0, 1.0, 1.0, 1.0 ) );
		Texture2D g_tEmission1 < Channel( RGBA, Box( TextureEmission1 ), Srgb ); OutputFormat( BC7 ); SrgbRead( true ); >;
		CreateInputTexture2D( TextureEmissionMask1, Linear, 8, "", "_emissionmask1", "Poiyomi Emission 1,91/20", Default( 1.0 ) );
		Texture2D g_tEmissionMask1 < Channel( R, Box( TextureEmissionMask1 ), Linear ); OutputFormat( BC7 ); SrgbRead( false ); >;
		float4 g_vEmission1Color < UiType( Color ); Default4( 1.0, 1.0, 1.0, 1.0 ); UiGroup( "Poiyomi Emission 1,91/30" ); >;
		float4 g_vEmission1Params < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 1,91/31" ); >;
		float4 g_vEmission1Map_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 1,91/32" ); >;
		float4 g_vEmission1Mask_ST < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 1,91/33" ); >;
		float4 g_vEmission1Pan < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 1,91/34" ); >;
		float4 g_vEmission1Scroll < Default4( 0.0, 10.0, 10.0, 20.0 ); UiGroup( "Poiyomi Emission 1,91/40" ); >;
		float4 g_vEmission1ScrollDir < Default4( 0.0, -10.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 1,91/41" ); >;
		float4 g_vEmission1Blink < Default4( 0.0, 0.0, 1.0, 4.0 ); UiGroup( "Poiyomi Emission 1,91/50" ); >;
		float4 g_vEmission1Blink2 < Default4( 0.0, 0.0, 0.5, 0.0 ); UiGroup( "Poiyomi Emission 1,91/51" ); >;
		float4 g_vEmission1ALStrength < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 1,91/60" ); >;
		float4 g_vEmission1ALMult < Default4( 1.0, 1.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 1,91/61" ); >;
		float4 g_vEmission1ALCenterOut < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi Emission 1,91/62" ); >;
	#endif

	// ---------------------------------------------------------------------------------------------------- AudioLink
	#if ( S_AUDIOLINK )
		float4 g_vALSmoothing < Default4( 0.0, 0.0, 0.0, 0.0 ); UiGroup( "Poiyomi AudioLink,95/10" ); >; // bass, low mid, high mid, treble
	#endif

	BoolAttribute( DoNotCastShadows, F_DO_NOT_CAST_SHADOWS ? true : false );
	BoolAttribute( renderbackfaces, F_RENDER_BACKFACES ? true : false );

	// Engine pixel code: Material, ShadingModelStandard, lighting, render states for S_TRANSLUCENT / S_ALPHA_TEST /
	// S_ADDITIVE_BLEND / S_RENDER_BACKFACES, g_flOpacityScale and g_flAlphaTestReference.
	#include "common/pixel.hlsl"

	// VRC2Sbox shared code (SPEC §9.3), same include paths as vrc2sbox_lit.shader. This file uses the legacy annotation
	// syntax, so the includes declare their globals as "Type Name < Attribute( "Name" ); >".
	#define V2S_LV_LEGACY_SYNTAX
	#define V2S_AL_LEGACY_SYNTAX
	#include "vrc2sbox/vrc2sbox_common.hlsl"
	#include "vrc2sbox/lightvolumes.hlsl"
	#include "vrc2sbox/audiolink.hlsl"

	//=====================================================================================================================
	// Helpers
	//=====================================================================================================================

	static const float V2S_PI = 3.14159265;

	float V2S_Lum( float3 c ) { return dot( c, float3( 0.2126, 0.7152, 0.0722 ) ); }
	float V2S_Max3( float3 c ) { return max( c.x, max( c.y, c.z ) ); }
	float3 V2S_Lin( float3 gammaColor ) { return SrgbGammaToLinear( max( gammaColor, 0.0 ) ); }

	// Poiyomi _Time: x = t/20, y = t, z = 2t
	float V2S_TimeX() { return g_flTime * 0.05; }

	// Unity UV (v up) of the s&box mesh UV, and back.
	float2 V2S_ToUnityUv( float2 uvSbox ) { return float2( uvSbox.x, 1.0 - uvSbox.y ); }
	float2 V2S_ToSboxUv( float2 uvUnity ) { return float2( uvUnity.x, 1.0 - uvUnity.y ); }

	// Poiyomi poiUV( uv, _ST ) + pan * _Time.x, in Unity UV space.
	float2 V2S_PoiUv( float2 uvU, float4 st, float2 pan ) { return uvU * st.xy + st.zw + pan * V2S_TimeX(); }

	float4 V2S_Sample( Texture2D tex, float2 uvU ) { return tex.Sample( g_sPoiWrap, V2S_ToSboxUv( uvU ) ); }

	float3 V2S_BlendScreen( float3 a, float3 b ) { return 1.0 - ( 1.0 - a ) * ( 1.0 - b ); }

	//---------------------------------------------------------------------------------------------------------------------
	// AudioLink (Poiyomi poiMods.audioLink[0..4]: bass, low mid, high mid, treble, volume)
	//---------------------------------------------------------------------------------------------------------------------
	#if ( S_AUDIOLINK )
		bool V2S_ALAvailable() { return AudioLinkIsAvailable(); }

		float V2S_ALBand( float bandF )
		{
			if ( !AudioLinkIsAvailable() )
				return 0.0;
			uint band = (uint)clamp( bandF, 0.0, 4.0 );
			if ( band >= 4 )
			{
				#ifdef ALPASS_GENERALVU
					return AudioLinkData( ALPASS_GENERALVU + uint2( 8, 0 ) ).x;
				#else
					return 0.25 * ( AudioLinkData( ALPASS_AUDIOLINK + uint2( 0, 0 ) ).x + AudioLinkData( ALPASS_AUDIOLINK + uint2( 0, 1 ) ).x +
					                AudioLinkData( ALPASS_AUDIOLINK + uint2( 0, 2 ) ).x + AudioLinkData( ALPASS_AUDIOLINK + uint2( 0, 3 ) ).x );
				#endif
			}
			float smoothing = g_vALSmoothing[band];
			#ifdef ALPASS_FILTEREDAUDIOLINK
				if ( smoothing > 0.0 )
					return AudioLinkData( ALPASS_FILTEREDAUDIOLINK + uint2( (uint)( ( 1.0 - smoothing ) * 15.95 ), band ) ).x;
			#endif
			return AudioLinkData( ALPASS_AUDIOLINK + uint2( 0, band ) ).x;
		}

		// Poiyomi lerp( mod.x, mod.y, audioLink[band] )
		float V2S_ALLerp( float2 minMax, float band ) { return lerp( minMax.x, minMax.y, V2S_ALBand( band ) ); }

		float3 V2S_ALTheme( float index1to4 )
		{
			if ( !AudioLinkIsAvailable() )
				return 0.0;
			return AudioLinkData( ALPASS_THEME_COLOR0 + uint2( (uint)clamp( index1to4 - 1.0, 0.0, 3.0 ), 0 ) ).rgb;
		}
	#endif

	//---------------------------------------------------------------------------------------------------------------------
	// Toon diffuse: s&box lights, Poiyomi light map = half-lambert * shadow visibility, shaped by the ramp / border.
	//---------------------------------------------------------------------------------------------------------------------
	float3 V2S_ToonShade( float lightMap )
	{
		#if ( S_TOON )
			float3 shade;
			if ( g_flToonMode < 0.5 )
			{
				// Lighting ramp texture (Poiyomi TextureRamp), sampled along u
				shade = g_tToonRamp.Sample( g_sPoiClamp, float2( saturate( lightMap + g_vToonParams.z ), 0.5 ) ).rgb;
			}
			else if ( g_flToonMode < 1.5 )
			{
				// Multilayer math / wrapped: smooth step around the border
				float border = g_vToonParams.x;
				float blur = max( g_vToonParams.y, 0.0001 );
				float s = smoothstep( border - blur, border + blur, lightMap );
				shade = lerp( V2S_Lin( g_vShadowColor.rgb ), 1.0, s );
			}
			else
			{
				shade = 1.0; // flat
			}
			return lerp( 1.0, shade, saturate( g_vToonParams.w ) );
		#else
			return saturate( lightMap );
		#endif
	}

	// Direct diffuse from every light (clustered, baked, suns). lightMap: light-weighted average of the Poiyomi light map.
	// s&box API: verify — Light::CountAll / Light::From / Light.Color, Attenuation, Visibility (sbox/classes/light.slangh).
	float3 V2S_DirectToon( Material m, out float lightMap )
	{
		float3 sum = 0.0;
		float lm = 0.0;
		float weight = 0.0;
		uint count = Light::CountAll( m.ScreenPosition );
		for ( uint n = 0; n < count; n++ )
		{
			Light l = Light::From( m.WorldPosition, m.ScreenPosition, n, m.LightmapUV );
			float3 color = l.Color * l.Attenuation;
			float w = V2S_Lum( color );
			if ( w <= 0.00001 )
				continue;
			float x = saturate( dot( m.Normal, l.Direction ) * 0.5 + 0.5 ) * saturate( l.Visibility );
			sum += color * V2S_ToonShade( x );
			lm += x * w;
			weight += w;
		}
		lightMap = weight > 0.0 ? lm / weight : 1.0;
		return sum;
	}

	//---------------------------------------------------------------------------------------------------------------------
	// Emission slot (Poiyomi applyEmission)
	//---------------------------------------------------------------------------------------------------------------------
	#if ( S_EMISSION )
		float V2S_ScrollEmission( float3 dir, float velocity, float interval, float width, float offset, float3 pos )
		{
			width = max( width, 0.0 );
			float phase = dot( pos, dir );
			phase -= ( g_flTime + offset ) * velocity;
			phase /= interval;
			phase -= floor( phase );
			phase = saturate( phase );
			return ( pow( phase, width ) + pow( 1.0 - phase, width * 4.0 ) ) * 0.5;
		}

		float V2S_BlinkEmission( float blinkMin, float blinkMax, float velocity, float offset, float mode, float duty )
		{
			if ( mode > 0.5 )
			{
				float phase = frac( ( g_flTime + offset ) * velocity / ( 2.0 * V2S_PI ) );
				return lerp( blinkMin, blinkMax, step( phase, duty ) );
			}
			float amplitude = ( blinkMax - blinkMin ) * 0.5;
			return sin( ( g_flTime + offset ) * velocity ) * amplitude + blinkMin + amplitude;
		}

		float3 V2S_EmissionSlot( Texture2D tMap, Texture2D tMask, float4 color, float4 params, float4 mapST, float4 maskST, float4 pan,
			float4 scroll, float4 scrollDir, float4 blink, float4 blink2, float4 alStrength, float4 alMult, float4 alCenterOut,
			float2 uvU, float3 posU, float3 vertexColor, float3 baseColor )
		{
			float strength = params.x;
			#if ( S_AUDIOLINK )
				if ( alStrength.x > 0.5 && AudioLinkIsAvailable() )
				{
					strength += V2S_ALLerp( alStrength.zw, alStrength.y );
					strength *= V2S_ALLerp( alMult.xy, alMult.z );
					// Center-out (history along the view angle) approximated by the current band level
					strength += V2S_ALLerp( alCenterOut.xy, alCenterOut.z );
				}
			#endif

			float3 emissionColor = V2S_Lin( color.rgb );
			#if ( S_AUDIOLINK )
				if ( params.w > 0.5 && AudioLinkIsAvailable() )
					emissionColor = V2S_ALTheme( params.w );
			#endif

			float4 tex = V2S_Sample( tMap, V2S_PoiUv( uvU, mapST, pan.xy ) );
			emissionColor *= tex.rgb * lerp( 1.0, baseColor, params.y );
			strength *= color.a * tex.a;

			if ( scroll.x > 0.5 )
			{
				float3 pos = blink2.w > 0.5 ? vertexColor : posU;
				strength *= V2S_ScrollEmission( scrollDir.xyz, scroll.z, scroll.w, scroll.y, scrollDir.w, pos );
			}
			if ( blink.x > 0.5 )
				strength *= V2S_BlinkEmission( blink.y, blink.z, blink.w, blink2.y, blink2.x, blink2.z );

			float mask = V2S_Sample( tMask, V2S_PoiUv( uvU, maskST, pan.zw ) ).r;
			return max( strength * mask * emissionColor, 0.0 );
		}
	#endif

	//=====================================================================================================================
	// Main
	//=====================================================================================================================

	float4 MainPs( PixelInput i ) : SV_Target0
	{
		float2 uvU = V2S_ToUnityUv( i.vTextureCoords.xy );
		float3 posU = V2S_ToUnityPos( i.vPositionOs.xyz ); // Unity object space (emission scrolling)

		// Missing colour stream (all zero) counts as white
		float4 meshColor = i.vMeshColor;
		if ( all( meshColor == 0.0 ) )
			meshColor = 1.0;

		//------------------------------------------------------------------------------------------------- Base colour
		float4 mainTex = V2S_Sample( g_tColor, V2S_PoiUv( uvU, g_vMainTex_ST, g_vMainTexPan ) );
		float3 baseColor = mainTex.rgb * V2S_Lin( g_vMainColor.rgb );
		float alpha = mainTex.a * g_vMainColor.a;

		baseColor *= lerp( 1.0, meshColor.rgb, g_flVertexColor );
		alpha *= lerp( 1.0, meshColor.a, g_flVertexColorAlpha );

		baseColor = lerp( V2S_Lum( baseColor ).xxx, baseColor, 1.0 + g_flSaturation );
		baseColor = max( baseColor * ( 1.0 + g_flBrightness ), 0.0 );

		//------------------------------------------------------------------------------------------------- Alpha
		#if ( S_ALPHA_TEST || S_TRANSLUCENT )
			if ( g_flAlphaMaskMode > 0.5 )
			{
				float alphaMask = V2S_Sample( g_tAlphaMask, V2S_PoiUv( uvU, g_vAlphaMask_ST, 0.0 ) ).r;
				if ( g_flAlphaMaskMode < 1.5 )      alpha = alphaMask;
				else if ( g_flAlphaMaskMode < 2.5 ) alpha *= alphaMask;
				else if ( g_flAlphaMaskMode < 3.5 ) alpha = saturate( alpha + alphaMask );
				else                                alpha = saturate( alpha - alphaMask );
			}
			alpha = saturate( alpha + g_flAlphaMod );
			#if ( S_TRANSLUCENT )
				alpha *= g_flOpacityScale;
			#endif
		#else
			alpha = 1.0;
		#endif

		//------------------------------------------------------------------------------------------------- Material
		Material m = Material::Init( i );
		float3 geometricNormal = m.Normal;

		float3 nTs = DecodeNormal( V2S_Sample( g_tNormal, V2S_PoiUv( uvU, g_vNormal_ST, 0.0 ) ).xyz );
		nTs.xy *= g_flNormalStrength;
		if ( g_flDetailNormalStrength > 0.0 )
		{
			float3 dTs = DecodeNormal( V2S_Sample( g_tDetailNormal, V2S_PoiUv( uvU, g_vDetailNormal_ST, 0.0 ) ).xyz );
			float detailMask = V2S_Sample( g_tDetailMask, V2S_PoiUv( uvU, g_vDetailMask_ST, 0.0 ) ).r;
			nTs.xy += dTs.xy * g_flDetailNormalStrength * detailMask; // whiteout blend
		}
		m.Normal = TransformNormal( normalize( nTs ), geometricNormal, i.vTangentUWs, i.vTangentVWs );

		float2 rm = V2S_Sample( g_tRm, V2S_PoiUv( uvU, g_vRm_ST, 0.0 ) ).rg;
		m.Roughness = saturate( rm.x );
		m.Metalness = saturate( rm.y );
		float ao = V2S_Sample( g_tAmbientOcclusion, V2S_PoiUv( uvU, g_vAmbientOcclusion_ST, 0.0 ) ).r;
		m.AmbientOcclusion = lerp( 1.0, ao, g_flAmbientOcclusion );
		m.Albedo = baseColor;
		m.Opacity = alpha;
		m.TextureCoords = i.vTextureCoords.xy;

		// Same order as ShadingModelStandard::Shade: world decals, alpha to coverage / clip, depth pass early out.
		#ifdef SBOX_PASS_SLANGH
			if ( !DepthNormals::WantsDepthNormals() )
		#endif
		Decals::Apply( m.WorldPosition, m );
		baseColor = m.Albedo; // keep world decals (s&box decal entities) on the colour used below

		AdjustAlphaToCoverage( m );

		if ( DepthNormals::WantsDepthNormals() )
			return DepthNormals::Output( m.Normal, m.Roughness, m.Opacity );

		//------------------------------------------------------------------------------------------------- Lighting
		LightingTerms_t lighting = InitLightingTerms();
		CombinerInput combiner = ShadingModelStandard::MaterialToCombinerInput( m );
		ComputeDirectLighting( lighting, combiner );
		CalculateIndirectLighting( lighting, combiner );

		float3 diffuseAO = CalculateDiffuseAmbientOcclusion( combiner, lighting );
		float3 specularAO = CalculateSpecularAmbientOcclusion( combiner, lighting );
		lighting.vIndirectDiffuse.rgb *= diffuseAO;
		lighting.vIndirectSpecular.rgb *= specularAO;

		float3 V = normalize( g_vCameraPositionWs - m.WorldPosition );

		// VRC Light Volumes (lightvolumes.hlsl, as vrc2sbox_lit.shader): inside the volumes their light replaces the s&box
		// indirect diffuse, which stays where the original would have used light probes (probe weight). Poiyomi's
		// "LV Specular" (_LightingLightVolumesSpecular) scales the Light Volume speculars.
		[branch] if ( g_flLightVolumes > 0.0 && LightVolumesEnabled() > 0 )
		{
			float3 lvDiffuse, lvSpecular;
			float3 f0 = lerp( float3( 0.04, 0.04, 0.04 ), m.Albedo, m.Metalness );
			float probeWeight = V2S_LightVolumeSHSpecularProbe( m.WorldPosition, m.Normal, V, f0, 1.0 - m.Roughness, lvDiffuse, lvSpecular );
			float3 lvIndirect = lvDiffuse * diffuseAO + lighting.vIndirectDiffuse.rgb * probeWeight;
			lighting.vIndirectDiffuse.rgb = lerp( lighting.vIndirectDiffuse.rgb, lvIndirect, saturate( g_flLightVolumes ) );
			lighting.vIndirectSpecular.rgb += lvSpecular * specularAO * g_flLightVolumesSpecular;
		}

		float lightMap = 1.0;
		float3 direct = lighting.vDiffuse.rgb;
		#if ( S_TOON )
			direct = V2S_DirectToon( m, lightMap );
		#else
			#if ( S_MATCAP || S_RIM )
				// Light map for "hide in shadow" options only
				float3 unused = V2S_DirectToon( m, lightMap );
			#endif
		#endif

		float3 diffuseLight = direct + lighting.vIndirectDiffuse.rgb;
		#if ( S_TOON )
			if ( g_vLightingLimits.y > 0.0 )
				diffuseLight = min( diffuseLight, g_vLightingLimits.y );
		#endif
		diffuseLight = max( diffuseLight, g_vLightingLimits.x );
		diffuseLight = lerp( diffuseLight, V2S_Lum( diffuseLight ).xxx, saturate( g_vLightingLimits.z ) );

		//------------------------------------------------------------------------------------------------- Effects on the base colour
		float3 emission = 0.0;
		float3 lightAdd = 0.0;

		// Decal 0 (Poiyomi decalUV + customBlend, best effort)
		if ( g_flDecal > 0.5 )
		{
			float2 pos = g_vDecalTransform.xy;
			float4 side = float4( -g_vDecalSideOffset.x, g_vDecalSideOffset.y, -g_vDecalSideOffset.z, g_vDecalSideOffset.w );
			float2 center = pos + float2( ( side.x + side.y ) * 0.5, ( side.z + side.w ) * 0.5 );
			float theta = radians( g_vDecalTransform.z + g_flTime * 2.0 * g_vDecalTransform.w );
			float sn, cs;
			sincos( theta, sn, cs );
			float2 d = uvU - center;
			float2 duv = float2( d.x * cs - d.y * sn, d.x * sn + d.y * cs ) + center;
			float2 lo = pos - g_vDecalScale.xy * 0.5 + side.xz;
			float2 hi = pos + g_vDecalScale.xy * 0.5 + side.yw;
			duv = ( duv - lo ) / max( hi - lo, 0.0001 );
			bool inside = all( duv >= 0.0 ) && all( duv <= 1.0 );
			if ( g_vDecalScale.z > 0.5 || inside )
			{
				float4 decal = V2S_Sample( g_tDecal, g_vDecalScale.z > 0.5 ? frac( duv ) : duv );
				decal.rgb *= V2S_Lin( g_vDecalColor.rgb );
				decal.a *= g_vDecalColor.a;
				float a = decal.a * g_vDecalBlend.y;
				float type = g_vDecalBlend.x;
				float3 blended = decal.rgb;                                          // 0 replace
				if ( abs( type - 1.0 ) < 0.5 ) blended = min( baseColor, decal.rgb );       // darken
				else if ( abs( type - 2.0 ) < 0.5 ) blended = baseColor * decal.rgb;      // multiply
				else if ( abs( type - 5.0 ) < 0.5 ) blended = max( baseColor, decal.rgb );   // lighten
				else if ( abs( type - 6.0 ) < 0.5 ) blended = V2S_BlendScreen( baseColor, decal.rgb );
				else if ( abs( type - 7.0 ) < 0.5 ) blended = max( baseColor - decal.rgb, 0.0 );
				else if ( abs( type - 8.0 ) < 0.5 ) blended = baseColor + decal.rgb;
				baseColor = lerp( baseColor, blended, a );
				emission += decal.rgb * decal.a * max( g_vDecalBlend.z, 0.0 );
			}
		}

		#if ( S_MATCAP )
		{
			// Poiyomi getMatcapUV in Unity world space; UTS (0), gradient (3) and light direction (4) use top pinch (1).
			float3 Vu = V2S_ToUnityDir( V );
			float3 Nu = V2S_ToUnityDir( normalize( lerp( geometricNormal, m.Normal, g_vMatcapParams.w ) ) );
			float border = g_vMatcapParams.y;
			float2 matcapUV;
			if ( abs( g_vMatcapParams.z - 2.0 ) < 0.5 )
			{
				float3 r = reflect( -Vu, Nu );
				matcapUV = float2( r.x, r.y ) * border + 0.5;
			}
			else
			{
				float3 up = normalize( float3( 0, 1, 0 ) - Vu * dot( Vu, float3( 0, 1, 0 ) ) );
				float3 right = normalize( cross( Vu, up ) );
				matcapUV = float2( dot( right, Nu ), dot( up, Nu ) ) * border + 0.5;
			}

			float4 matcap = g_tMatcap.Sample( g_sPoiClamp, V2S_ToSboxUv( matcapUV ) ) * float4( V2S_Lin( g_vMatcapColor.rgb ), g_vMatcapColor.a );
			float intensity = g_vMatcapParams.x;
			float matcapEmission = g_vMatcapBlend2.z;
			#if ( S_AUDIOLINK )
				if ( g_vMatcapALAlpha.w > 0.5 && AudioLinkIsAvailable() )
				{
					intensity = max( 0.0, intensity + V2S_ALLerp( g_vMatcapALIntensity.xy, g_vMatcapALIntensity.z ) );
					matcap.a = saturate( matcap.a + V2S_ALLerp( g_vMatcapALAlpha.xy, g_vMatcapALAlpha.z ) );
					matcapEmission += V2S_ALLerp( g_vMatcapALEmission.xy, g_vMatcapALEmission.z );
				}
			#endif
			matcap.rgb *= intensity;
			matcap.rgb = lerp( matcap.rgb, matcap.rgb * baseColor, g_flMatcapBaseColorMix );

			float mask = V2S_Sample( g_tMatcapMask, V2S_PoiUv( uvU, g_vMatcapMask_ST, 0.0 ) ).r;
			mask *= lerp( 1.0, lightMap, g_vMatcapBlend2.w );
			float a = matcap.a * mask;

			baseColor = lerp( baseColor, matcap.rgb, g_vMatcapBlend.x * a * 0.999999 );
			baseColor *= lerp( 1.0, matcap.rgb, g_vMatcapBlend.y * a );
			baseColor += matcap.rgb * g_vMatcapBlend.z * a;
			baseColor = lerp( baseColor, V2S_BlendScreen( baseColor, matcap.rgb ), g_vMatcapBlend.w * a );
			lightAdd += matcap.rgb * g_vMatcapBlend2.y * a;
			baseColor *= 1.0 + matcap.rgb * ( g_vMatcapBlend2.x * a );
			emission += matcap.rgb * matcapEmission * a;
		}
		#endif

		#if ( S_RIM )
		{
			float3 N = normalize( lerp( geometricNormal, m.Normal, g_vRimShape.w ) );
			float vdn = abs( dot( V, N ) );
			if ( g_vRimOptions.z > 0.5 ) vdn = 1.0 - acos( vdn ) * 0.63662;
			if ( g_vRimOptions.y > 0.5 ) vdn = 1.0 - vdn;
			vdn = pow( vdn, g_vRimShape.z );

			float width = lerp( -0.05, 1.0, g_vRimShape.x );
			float brightness = g_vRimBlend.w;
			float rimEmission = g_vRimOptions.x;
			#if ( S_AUDIOLINK )
				if ( AudioLinkIsAvailable() )
				{
					width = clamp( width + V2S_ALLerp( g_vRimALWidth.xy, g_vRimALWidth.z ), -0.05, 1.0 );
					rimEmission += V2S_ALLerp( g_vRimALEmission.xy, g_vRimALEmission.z );
					brightness += V2S_ALLerp( g_vRimALBrightness.xy, g_vRimALBrightness.z );
				}
			#endif

			float fw = fwidth( vdn );
			float borderMin = saturate( width - g_vRimShape.y );
			float range = width - borderMin;
			float rim = ( width <= 0.0 ) ? 0.0 : 1.0 - saturate( ( vdn - borderMin ) / max( range + min( fw, range ), 0.0001 ) );

			float4 rimColor = V2S_Sample( g_tRim, uvU ) * float4( V2S_Lin( g_vRimColor.rgb ), 1.0 );
			float rimMask = V2S_Sample( g_tRimMask, uvU ).r;
			rim *= g_vRimColor.a * rimColor.a * rimMask;
			rim = lerp( rim, rim * lightMap, saturate( g_vRimOptions.w ) );

			float3 finalRim = rimColor.rgb * lerp( 1.0, baseColor, g_vRimBlend.z ) * brightness;
			float k = rim * g_vRimBlend.y;
			float mode = g_vRimBlend.x;
			if ( mode < 0.5 )      baseColor += finalRim * k;
			else if ( mode < 1.5 ) baseColor = lerp( baseColor, finalRim, k );
			else if ( mode < 2.5 ) baseColor = lerp( baseColor, baseColor * finalRim, k );
			else if ( mode < 3.5 ) baseColor = lerp( baseColor, baseColor + baseColor * finalRim, k );
			else                   baseColor = lerp( baseColor, V2S_BlendScreen( baseColor, finalRim ), k );
			emission += finalRim * rim * rimEmission;
		}
		#endif

		float3 replaceEmission = 0.0;
		float replaceAmount = 0.0;
		#if ( S_EMISSION )
		{
			float3 vertexColorPos = meshColor.rgb;
			float3 e0 = V2S_EmissionSlot( g_tEmission0, g_tEmissionMask0, g_vEmission0Color, g_vEmission0Params, g_vEmission0Map_ST, g_vEmission0Mask_ST,
				g_vEmission0Pan, g_vEmission0Scroll, g_vEmission0ScrollDir, g_vEmission0Blink, g_vEmission0Blink2,
				g_vEmission0ALStrength, g_vEmission0ALMult, g_vEmission0ALCenterOut, uvU, posU, vertexColorPos, baseColor );
			float3 e1 = V2S_EmissionSlot( g_tEmission1, g_tEmissionMask1, g_vEmission1Color, g_vEmission1Params, g_vEmission1Map_ST, g_vEmission1Mask_ST,
				g_vEmission1Pan, g_vEmission1Scroll, g_vEmission1ScrollDir, g_vEmission1Blink, g_vEmission1Blink2,
				g_vEmission1ALStrength, g_vEmission1ALMult, g_vEmission1ALCenterOut, uvU, posU, vertexColorPos, baseColor );
			emission += e0 + e1;
			replaceEmission = e0 * g_vEmission0Params.z + e1 * g_vEmission1Params.z;
			replaceAmount = saturate( max( g_vEmission0Params.z * V2S_Max3( e0 ), g_vEmission1Params.z * V2S_Max3( e1 ) ) );
		}
		#endif

		//------------------------------------------------------------------------------------------------- Combine
		float3 diffuseColor = baseColor * ( 1.0 - m.Metalness );
		float3 specular = lighting.vSpecular.rgb * g_flSpecularStrength + lighting.vIndirectSpecular.rgb * g_flReflectionStrength;
		float3 color = ( diffuseLight + lightAdd ) * diffuseColor + specular + emission;

		if ( g_vLightingLimits.w > 0.5 )
			color = baseColor + emission; // shading disabled

		color = lerp( color, saturate( replaceEmission ), replaceAmount );

		if ( g_bWireframeMode )
			return g_vWireframeColor;

		float outAlpha = m.Opacity;
		if ( g_bFogEnabled )
		{
			#if ( S_ADDITIVE_BLEND )
				outAlpha *= Fog::Transmittance( m.WorldPosition, m.ScreenPosition.xy );
			#else
				color = Fog::Apply( m.WorldPosition, m.ScreenPosition.xy, color );
			#endif
		}

		#if ( !S_ALPHA_TEST && !S_TRANSLUCENT )
			outAlpha = 1.0;
		#endif
		return float4( color, outAlpha );
	}
}
