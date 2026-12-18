// VRC2Sbox — VRC Light Volumes sampling for s&box (SPEC §9.3, §9.5).
// Port of REDSIM's LightVolumes.cginc (VRC Light Volumes 3.x, MIT licence, https://github.com/REDSIM/VRCLightVolumes).
//
// Everything here works in UNITY space (metres, Y up), exactly like the original: convert s&box positions / normals /
// view directions with V2S_ToUnityPos / V2S_ToUnityDir (vrc2sbox_common.hlsl) before calling the public API, or use the
// V2S_* helpers at the end of this file, which take s&box-space inputs.
//
// Differences with the original:
//  * Unity's uniform arrays become StructuredBuffer<float4> globals with the same names (s&box binds buffers, not
//    uniform arrays). _UdonLightVolumeInvWorldMatrix holds 4 rows per volume, _UdonLightVolumeRotation 2 rows,
//    _UdonLightVolumeUvwScale 3 entries, every other per-volume / per-light array 1 entry (see SPEC §9.5).
//  * Unity light probes (unity_SHA*) are replaced by _V2S_SHAr/g/b (the world's ambient probe, L1). The lit shader uses
//    the s&box indirect lighting instead, through the probe weight returned by V2S_LightVolumeSHSpecularProbe.
//  * Point light volume baked shadows and froxel clustering are not ported (normal-mask shading is). Point lights are
//    iterated sequentially, which is what the original does when clustering is off.
//  * Area light cookies are sampled at mip 0 only (the custom texture array has no mip chain).
//  * Shader-feature stripping (VRCLV_DISABLE_*) is not ported: every feature is compiled in.
//
// Global declaration syntax: the current s&box Slang syntax ([Attribute( "Name" )] on module globals, as in
// core/shaders/water/water_surface_shading.slang). Define V2S_LV_LEGACY_SYNTAX before including this file to get the
// legacy "Type Name < Attribute( "Name" ); >;" annotations instead.

#ifndef VRC2SBOX_LIGHTVOLUMES_HLSL
#define VRC2SBOX_LIGHTVOLUMES_HLSL

#include "vrc2sbox/vrc2sbox_common.hlsl"

#define VRCLV_VERSION 3
#define VRCLV_MIN_SUPPORTED_VERSION 2
#define VRCLV_MAX_VOLUMES_COUNT 32u
#define VRCLV_MAX_LIGHTS_COUNT 128u
#define VRCLV_MIN_SPECULAR_PERCEPTUAL_ROUGHNESS 0.089
#define VRCLV_MIN_N_DOT_V 0.0001

// ------------------------------------------------------------------------------------------------ globals

// s&box API: verify — module-scope [Attribute] globals of type Texture3D / Texture2DArray / StructuredBuffer<float4>
// (the same syntax is used for Texture2D and StructuredBuffer<T> by s&box's terrain and water modules).
// A host shader may also predefine V2S_LV_GLOBAL / V2S_LV_SAMPLER_LINEAR_CLAMP itself.
#ifndef V2S_LV_GLOBAL
	#ifdef V2S_LV_LEGACY_SYNTAX
		#define V2S_LV_GLOBAL( T, N ) T N < Attribute( #N ); >
		#define V2S_LV_SAMPLER_LINEAR_CLAMP( N ) SamplerState N < Filter( BILINEAR ); AddressU( CLAMP ); AddressV( CLAMP ); AddressW( CLAMP ); >
	#else
		#define V2S_LV_GLOBAL( T, N ) [Attribute( #N )] T N
		#define V2S_LV_SAMPLER_LINEAR_CLAMP( N ) [Sampler( Filter.Bilinear, Address.Clamp )] SamplerState N
	#endif
#endif

// Scalars (pushed by VRC2Sbox.Extensions.LightVolumes.LightVolumeRuntime through VrcShaderGlobals)
V2S_LV_GLOBAL( float, _UdonLightVolumeEnabled );               // 0 or 1
V2S_LV_GLOBAL( float, _UdonLightVolumeVersion );               // 3
V2S_LV_GLOBAL( float, _UdonLightVolumeCount );                 // active volumes (additive first)
V2S_LV_GLOBAL( float, _UdonLightVolumeAdditiveMaxOverdraw );
V2S_LV_GLOBAL( float, _UdonLightVolumeAdditiveCount );
V2S_LV_GLOBAL( float, _UdonLightVolumeProbesBlend );
V2S_LV_GLOBAL( float, _UdonLightVolumeSharpBounds );
V2S_LV_GLOBAL( float, _UdonPointLightVolumeCount );
V2S_LV_GLOBAL( float, _UdonPointLightVolumeCubeCount );
V2S_LV_GLOBAL( float, _UdonLightBrightnessCutoff );
V2S_LV_GLOBAL( float, _UdonPointLightVolumeTextureTexelCount );
V2S_LV_GLOBAL( float, _UdonPointLightVolumeTextureMaxMip );

// Per-volume data (Unity space)
V2S_LV_GLOBAL( StructuredBuffer<float4>, _UdonLightVolumeInvWorldMatrix );     // [32 * 4] world → local (-0.5..0.5) rows
V2S_LV_GLOBAL( StructuredBuffer<float4>, _UdonLightVolumeRotation );           // [32 * 2] L1 rotation rows 0 and 1
V2S_LV_GLOBAL( StructuredBuffer<float4>, _UdonLightVolumeInvLocalEdgeSmooth ); // [32] lossyScale / smoothBlending
V2S_LV_GLOBAL( StructuredBuffer<float4>, _UdonLightVolumeUvwScale );           // [32 * 3] xyz atlas min, w scale
V2S_LV_GLOBAL( StructuredBuffer<float4>, _UdonLightVolumeColor );              // [32] rgb colour, a = rotated flag

// Per point light volume data (Unity space)
V2S_LV_GLOBAL( StructuredBuffer<float4>, _UdonPointLightVolumePosition );      // [128]
V2S_LV_GLOBAL( StructuredBuffer<float4>, _UdonPointLightVolumeColor );         // [128]
V2S_LV_GLOBAL( StructuredBuffer<float4>, _UdonPointLightVolumeExtraData );     // [128]
V2S_LV_GLOBAL( StructuredBuffer<float4>, _UdonPointLightVolumeDirection );     // [128]
V2S_LV_GLOBAL( StructuredBuffer<float4>, _UdonPointLightVolumeCustomID );      // [128]

// Textures
V2S_LV_GLOBAL( Texture3D, _UdonLightVolume );                                  // main 3D atlas (RGBA16F, linear)
V2S_LV_SAMPLER_LINEAR_CLAMP( sampler_UdonLightVolume );
V2S_LV_GLOBAL( Texture2DArray, _UdonPointLightVolumeTexture );                 // cubemap faces first, then cookies / LUTs
V2S_LV_SAMPLER_LINEAR_CLAMP( sampler_UdonPointLightVolumeTexture );

// VRC2Sbox additions
V2S_LV_GLOBAL( float4, _V2S_SHAr );               // constant light probe (world ambient probe), unity_SHAr layout
V2S_LV_GLOBAL( float4, _V2S_SHAg );
V2S_LV_GLOBAL( float4, _V2S_SHAb );
V2S_LV_GLOBAL( float, _V2S_LightVolumeIntensity ); // global multiplier applied by the VRC2Sbox shaders (1 = as in VRChat)
V2S_LV_GLOBAL( float, _V2S_LightVolumeSpecular );  // 1 = add Light Volume speculars in vrc2sbox_lit.shader

#define LV_SAMPLE( tex, uvw ) tex.SampleLevel( sampler_UdonLightVolume, uvw, 0 )
#define LV_SAMPLE_POINT( uvw ) _UdonPointLightVolumeTexture.SampleLevel( sampler_UdonPointLightVolumeTexture, uvw, 0 )
#define LV_SAMPLE_POINT_LOD( uvw, lod ) _UdonPointLightVolumeTexture.SampleLevel( sampler_UdonPointLightVolumeTexture, uvw, lod )

#define LV_PI 3.141592653589793
#define LV_INV_PI 0.3183098861837907

// ------------------------------------------------------------------------------------------------ math helpers

// Smoothstep to 0, 1 but cheaper
float LV_Smoothstep01( float x ) { return x * x * ( 3 - 2 * x ); }

// Rotates vector by Quaternion
float3 LV_MultiplyVectorByQuaternion( float3 v, float4 q )
{
	float3 t = 2 * cross( q.xyz, v );
	return v + q.w * t + cross( q.xyz, t );
}

// Builds orthonormal axes from a normalized quaternion
void LV_QuaternionAxes( float4 q, out float3 xAxis, out float3 yAxis, out float3 zAxis )
{
	float x2 = q.x + q.x, y2 = q.y + q.y, z2 = q.z + q.z;
	float xx = q.x * x2, yy = q.y * y2, zz = q.z * z2;
	float xy = q.x * y2, xz = q.x * z2, yz = q.y * z2;
	float wx = q.w * x2, wy = q.w * y2, wz = q.w * z2;
	xAxis = float3( 1 - yy - zz, xy + wz, xz - wy );
	yAxis = float3( xy - wz, 1 - xx - zz, yz + wx );
	zAxis = float3( xz + wy, yz - wx, 1 - xx - yy );
}

// Rotates vector by Matrix 3x3 with precomputed third axis
float3 LV_MultiplyVectorByMatrix3x3( float3 v, float3 r0, float3 r1, float3 r2 )
{
	return float3( dot( v, r0 ), dot( v, r1 ), dot( v, r2 ) );
}

// Fast approximate arctangent for positive values
float LV_FastAtanPositive( float x )
{
	bool small = x <= 1;
	float invX = rcp( x );
	float t = small ? x : invX;
	float atanT = t * ( LV_PI * 0.25 + 0.2730815 * ( 1 - t ) );
	return small ? atanT : LV_PI * 0.5 - atanT;
}

// GGX distribution
float LV_DistributionGGX( float NoH, float roughness )
{
	float a2 = roughness * roughness;
	float f = ( a2 - 1 ) * ( NoH * NoH ) + 1;
	return a2 * LV_INV_PI * rcp( f * f );
}

float3 LV_DistributionGGX3( float3 NoH, float roughness )
{
	float a2 = roughness * roughness;
	float3 f = ( a2 - 1 ) * ( NoH * NoH ) + 1;
	return a2 * LV_INV_PI * rcp( f * f );
}

// Fast correlated Smith visibility for GGX speculars
float LV_VisibilitySmithGGXCorrelatedFast( float roughness, float NoV, float NoL )
{
	return 0.5 * rcp( lerp( 2.0 * NoL * NoV, NoL + NoV, roughness ) );
}

// Schlick Fresnel with f90 fixed to 1
float3 LV_FresnelSchlick( float3 f0, float LoH )
{
	float f = 1.0 - LoH;
	float f2 = f * f;
	f = f2 * f2 * f;
	return f + f0 * ( 1.0 - f );
}

float3 LV_NormalizeSafe( float3 v ) { return v * rsqrt( max( dot( v, v ), 1e-6 ) ); }

// Checks if local UVW point is in bounds from -0.5 to +0.5
bool LV_PointLocalAABB( float3 localUVW ) { return all( abs( localUVW ) <= 0.5 ); }

// Local UVW from volume ID: mul(_UdonLightVolumeInvWorldMatrix[id], float4(worldPos, 1)).xyz with explicit rows
float3 LV_LocalFromVolume( uint volumeID, float3 worldPos )
{
	uint b = volumeID * 4u;
	float4 p = float4( worldPos, 1 );
	return float3( dot( _UdonLightVolumeInvWorldMatrix[b], p ), dot( _UdonLightVolumeInvWorldMatrix[b + 1u], p ), dot( _UdonLightVolumeInvWorldMatrix[b + 2u], p ) );
}

// Projects a cubemap direction into face index and face UV. (xy: uv, z: face)
float3 LV_CubemapUvFace( float3 dir )
{
	float2 uv;
	float face;
	float3 absDir = abs( dir );
	float majorAxis = max( absDir.x, max( absDir.y, absDir.z ) );
	[flatten] if ( absDir.x == majorAxis )
	{
		face = dir.x > 0 ? 0 : 1;
		uv = float2( ( dir.x > 0 ? -dir.z : dir.z ), -dir.y );
	}
	else [flatten] if ( absDir.y == majorAxis )
	{
		face = dir.y > 0 ? 2 : 3;
		uv = float2( dir.x, ( dir.y > 0 ? dir.z : -dir.z ) );
	}
	else
	{
		face = dir.z > 0 ? 4 : 5;
		uv = float2( ( dir.z > 0 ? dir.x : -dir.x ), -dir.y );
	}
	uv *= rcp( majorAxis );
	return float3( uv * 0.5 + 0.5, face );
}

// Samples a cubemap from the _UdonPointLightVolumeTexture array
float4 LV_SampleCubemapArray( uint id, float3 dir )
{
	return LV_SAMPLE_POINT( LV_CubemapUvFace( dir ) + float3( 0, 0, (float)( id * 6u ) ) );
}

// ------------------------------------------------------------------------------------------------ point light volumes

// Projects a front-facing quad light into L1 SH using a cheap solid-angle approximation
float4 LV_ProjectFastQuadLightIrradianceSH( float3 lightToWorldPos, float3 localPos, float centerSqDist, float3 xAxis, float3 yAxis, float2 size, out float3 pointLightShadingDir )
{
	float2 halfSize = size * 0.5;
	float area = max( size.x * size.y, 1e-6 );
	float extentSq = max( dot( halfSize, halfSize ), 1e-6 );

	float2 closestXY = clamp( localPos.xy, -halfSize, halfSize );
	float2 rectDelta = localPos.xy - closestXY;
	float rectDeltaSq = dot( rectDelta, rectDelta );
	float planeRectSq = rectDeltaSq + localPos.z * localPos.z;
	float closestSqDist = max( planeRectSq, 1e-6 );
	float distanceBlend = planeRectSq * rcp( planeRectSq + extentSq );
	float solidSqDist = lerp( closestSqDist, centerSqDist, distanceBlend );
	float invSolidDist = rsqrt( solidSqDist );
	float invExtendedDist = rsqrt( solidSqDist + extentSq );

	float solidAngle = LV_FastAtanPositive( area * localPos.z * invSolidDist * invSolidDist * invExtendedDist * 0.25 );
	float l0 = solidAngle * LV_INV_PI;

	float2 representativeXY = lerp( closestXY, float2( 0, 0 ), distanceBlend );
	float3 dir = xAxis * representativeXY.x + yAxis * representativeXY.y - lightToWorldPos;
	dir *= rsqrt( max( dot( dir, dir ), 1e-6 ) );
	pointLightShadingDir = dir;
	return float4( dir * saturate( 1 - l0 ), l0 );
}

// Point light attenuation
float3 LV_PointLightAttenuation( float sqdist, float sqlightSize, float3 color, float sqMaxDist )
{
	float mask = saturate( 1 - sqdist * rcp( sqMaxDist ) );
	return mask * mask * color * sqlightSize * rcp( sqdist + sqlightSize );
}

// Point light shading for the normal mask using a pre-scaled surface normal and precomputed bias
float LV_PointLightShading( float3 pointLightShadingNormal, float pointLightShadingBias, float3 lightDirNormal )
{
	float ramp = dot( pointLightShadingNormal, lightDirNormal ) + pointLightShadingBias;
	return LV_Smoothstep01( saturate( ramp ) );
}

// Spot cookie UV; returns 2 (outside) behind the projector
float2 LV_SphereSpotLightCookieUv( float3 lightDir, float4 lightRot, float tanAngle )
{
	float3 localDir = LV_MultiplyVectorByQuaternion( -lightDir, lightRot );
	if ( localDir.z <= 0 ) return float2( 2, 2 );
	return localDir.xy * rcp( localDir.z * tanAngle );
}

// Textured area emitter (prefiltered mip-chain average in the original; mip 0 only here, see header)
float4 LV_AreaLightCookie( float3 localPos, float invDist, float2 size, uint textureId )
{
	float2 safeSize = max( size, float2( 0.0001, 0.0001 ) );
	float2 halfSize = safeSize * 0.5;
	float2 closestXY = clamp( localPos.xy, -halfSize, halfSize );
	float2 rectDelta = localPos.xy - closestXY;
	float planeRectSq = dot( rectDelta, rectDelta ) + localPos.z * localPos.z;
	float lightArea = max( safeSize.x * safeSize.y, 0.000001 );
	float invLightArea = rcp( lightArea );
	float textureTexelCount = max( _UdonPointLightVolumeTextureTexelCount, 1.0 );
	float filterAreaRatio = max( planeRectSq * ( LV_PI * invLightArea ), rcp( textureTexelCount ) );
	float texelsCovered = max( filterAreaRatio * textureTexelCount, 1.0 );
	float shapeBlend = saturate( sqrt( filterAreaRatio ) );
	float2 representativeXY = closestXY * ( 1.0 - shapeBlend );

	float2 edgeUv = abs( representativeXY ) * ( 2.0 * rcp( safeSize ) );
	float edgeBlend = LV_Smoothstep01( saturate( ( max( edgeUv.x, edgeUv.y ) - 0.65 ) * 2.8571429 ) );
	float grazingBlend = saturate( 1 - abs( localPos.z ) * invDist );
	float mip = 0.5 * log2( texelsCovered ) + edgeBlend * grazingBlend * ( 1.0 - shapeBlend ) * 2.0;
	float maxMip = max( _UdonPointLightVolumeTextureMaxMip, 0.0 );
	mip = min( mip, maxMip );

	float2 uv = representativeXY * rcp( safeSize ) + 0.5;
	uv.x = 1.0 - uv.x;

	float4 tap1Cookie = LV_SAMPLE_POINT_LOD( float3( uv, (float)textureId ), mip );
	float3 emission = tap1Cookie.rgb * tap1Cookie.a;
	[branch] if ( mip < maxMip )
	{
		float mipRange = maxMip - mip;
		float4 tap2Cookie = LV_SAMPLE_POINT_LOD( float3( uv, (float)textureId ), mip + mipRange * 0.3 );
		float4 tap3Cookie = LV_SAMPLE_POINT_LOD( float3( uv, (float)textureId ), mip + mipRange * 0.5 );
		float4 tap4Cookie = LV_SAMPLE_POINT_LOD( float3( uv, (float)textureId ), maxMip );
		emission = ( emission + tap2Cookie.rgb * tap2Cookie.a * 0.75 + tap3Cookie.rgb * tap3Cookie.a * 0.55 + tap4Cookie.rgb * tap4Cookie.a * 0.45 ) * 0.36363636;
	}
	return float4( emission, 1.0 );
}

// Normal-mask shading (baked shadow maps are not ported: shadow attenuation is 1).
// Returns false only for a normal-mask rejection.
bool LV_PointLightVolumeShadowMask( float shadowIdData, float3 normalMaskLightDir, float3 pointLightShadingNormal, float pointLightShadingBias, out float shadow )
{
	float shadowIdAbs = abs( shadowIdData );
	float normalAttenuation = 1;
	[flatten] if ( pointLightShadingBias >= 0 && shadowIdAbs < 10000 )
	{
		normalAttenuation = LV_PointLightShading( pointLightShadingNormal, pointLightShadingBias, normalMaskLightDir );
	}
	float shadowVisible;
	[branch] if ( shadowIdData == 0 )
	{
		shadow = normalAttenuation;
		shadowVisible = normalAttenuation > 0 ? 1.0 : 0.0;
	}
	else
	{
		shadow = 1;
		shadowVisible = 1.0;
		[branch] if ( shadowIdAbs < 10000 )
		{
			float shadingStrength = 1 - frac( shadowIdAbs );
			shadowVisible = ( normalAttenuation > 0 || shadingStrength < 1 ) ? 1.0 : 0.0;
			float shadowAttenuation = 1;
			shadow = lerp( 1.0, saturate( normalAttenuation + shadowAttenuation - 1.0 ), shadingStrength );
		}
	}
	return shadowVisible > 0;
}

// Samples one Point Light Volume. Returns true once the light reaches contribution evaluation.
// Outputs: l0 = RGB irradiance, l1 = SH L1 direction term, lightDirNormal = centre direction, specularSpreadSq = source size, shadow = normal mask
bool LV_PointLightVolumeContribution( uint id, float3 worldPos, float3 pointLightShadingNormal, float pointLightShadingBias, out float3 l0, out float3 l1, out float3 lightDirNormal, out float specularSpreadSq, out float shadow )
{
	l0 = 0; l1 = 0; lightDirNormal = 0; specularSpreadSq = 0; shadow = 1;
	bool counted = false;

	float4 pos = _UdonPointLightVolumePosition[id];
	float3 dir = pos.xyz - worldPos;
	float distSq = max( dot( dir, dir ), 1e-6 );
	float4 customID_data = _UdonPointLightVolumeCustomID[id];
	float rangeSq = customID_data.z;

	[branch] if ( distSq <= rangeSq )
	{
		int customId = (int)customID_data.x;
		float4 color = _UdonPointLightVolumeColor[id];
		bool nonNegativeLight = pos.w >= 0;

		[branch] if ( nonNegativeLight && color.w <= 1.5 ) // Point light
		{
			float invDist = rsqrt( distSq );
			float3 lightDir = dir * invDist;
			counted = LV_PointLightVolumeShadowMask( customID_data.y, lightDir, pointLightShadingNormal, pointLightShadingBias, shadow );

			[branch] if ( shadow > 0 )
			{
				lightDirNormal = lightDir;
				[branch] if ( customId > 0 ) // baked attenuation LUT
				{
					float dirRadius = distSq * pos.w;
					uint textureId = (uint)_UdonPointLightVolumeCubeCount * 5u + (uint)customId;
					l0 = color.rgb * LV_SAMPLE_POINT( float3( 0, sqrt( dirRadius ), (float)textureId ) ).xyz;
					l1 = lightDir;
				}
				else
				{
					float invLightDist = rsqrt( distSq + pos.w );
					float invLightDistSq = invLightDist * invLightDist;
					float rangeMask = saturate( 1 - distSq * rcp( rangeSq ) );
					float3 att = color.rgb * ( rangeMask * rangeMask * pos.w * invLightDistSq );
					specularSpreadSq = pos.w * invDist * invDist;
					l1 = dir * invLightDist;
					[branch] if ( customId < 0 ) // cubemap cookie
					{
						l0 = att * LV_SampleCubemapArray( (uint)( -customId - 1 ), LV_MultiplyVectorByQuaternion( lightDir, _UdonPointLightVolumeDirection[id] ) ).xyz;
					}
					else
					{
						l0 = att;
					}
				}
			}
		}
		else if ( !nonNegativeLight ) // Spot light: negative pos.w
		{
			float invDist = rsqrt( distSq );
			float3 lightDir = dir * invDist;
			float angle = color.w;
			float spotMask = 0;
			float spotConeFalloff = 0;
			float2 cookieUv = 0;
			bool spotVisible = true;

			[branch] if ( customId >= 0 ) // parametric or LUT
			{
				float4 directionData = _UdonPointLightVolumeDirection[id];
				spotMask = dot( directionData.xyz, -lightDir ) - angle;
				spotVisible = spotMask >= 0;
				spotConeFalloff = directionData.w;
			}
			else // projected cookie
			{
				float4 directionData = _UdonPointLightVolumeDirection[id];
				cookieUv = LV_SphereSpotLightCookieUv( lightDir, directionData, angle );
				float cookieAspect = _UdonLightVolumeVersion < 3 ? 1.0 : max( _UdonPointLightVolumeExtraData[id].x, 0.001 );
				cookieUv.y *= cookieAspect;
				spotVisible = all( abs( cookieUv ) <= 1 );
			}

			[branch] if ( spotVisible )
			{
				counted = LV_PointLightVolumeShadowMask( customID_data.y, lightDir, pointLightShadingNormal, pointLightShadingBias, shadow );
				[branch] if ( shadow > 0 )
				{
					lightDirNormal = lightDir;
					[branch] if ( customId > 0 ) // LUT (includes cone attenuation)
					{
						float dirRadius = distSq * -pos.w;
						float spot = 1 - saturate( spotMask * rcp( 1 - angle ) );
						uint textureId = (uint)_UdonPointLightVolumeCubeCount * 5u + (uint)customId - 1u;
						l0 = color.rgb * LV_SAMPLE_POINT( float3( sqrt( float2( spot, dirRadius ) ), (float)textureId ) ).xyz;
						l1 = lightDir;
					}
					else
					{
						float3 att = LV_PointLightAttenuation( distSq, -pos.w, color.rgb, rangeSq );
						specularSpreadSq = -pos.w * invDist * invDist;
						float solidAngleFactor;
						[branch] if ( customId < 0 )
						{
							uint textureId = (uint)( (int)( (uint)_UdonPointLightVolumeCubeCount * 5u ) - customId - 1 );
							float4 cookie = LV_SAMPLE_POINT( float3( cookieUv * 0.5 + 0.5, (float)textureId ) );
							l0 = att * cookie.rgb * cookie.a;
							solidAngleFactor = 1 - saturate( rsqrt( 1 + angle * angle ) );
						}
						else
						{
							l0 = att * LV_Smoothstep01( saturate( spotMask * spotConeFalloff ) );
							solidAngleFactor = saturate( 1 - angle );
						}
						l1 = dir * rsqrt( distSq - pos.w * solidAngleFactor );
					}
				}
			}
		}
		else // Area light: pos.w = width, color.w = 2 + height
		{
			float4 areaRotation = _UdonPointLightVolumeDirection[id];
			float3 lightToWorldPos = worldPos - pos.xyz;
			float2 areaSize = float2( pos.w, color.w - 2 );
			float3 areaNormal, areaXAxis, areaYAxis;
			LV_QuaternionAxes( areaRotation, areaXAxis, areaYAxis, areaNormal );
			float3 areaLocalPos = float3( dot( lightToWorldPos, areaXAxis ), dot( lightToWorldPos, areaYAxis ), dot( lightToWorldPos, areaNormal ) );

			[branch] if ( areaLocalPos.z > 0 )
			{
				float3 areaPointLightShadingDir;
				float sourceSpreadSq = dot( areaSize, areaSize ) * ( 0.25 * rcp( distSq ) );
				float4 areaLightSH = LV_ProjectFastQuadLightIrradianceSH( lightToWorldPos, areaLocalPos, distSq, areaXAxis, areaYAxis, areaSize, areaPointLightShadingDir );
				counted = true;
				float areaAttenuation = saturate( 1 - distSq * rcp( rangeSq ) );

				[branch] if ( areaLightSH.w > 0 && areaAttenuation > 0 )
				{
					float invDist = rsqrt( distSq );
					float3 cookie = 1;
					bool areaVisible = true;
					[branch] if ( customID_data.w != 0 ) // textured area light
					{
						uint textureId = (uint)( (int)( (uint)_UdonPointLightVolumeCubeCount * 5u ) - customId - 1 );
						float areaCookieMirror = customID_data.w;
						areaLocalPos.xy *= float2( 2.0 * saturate( areaCookieMirror ) - 1.0, 3.0 - 2.0 * abs( areaCookieMirror ) );
						cookie = LV_AreaLightCookie( areaLocalPos, invDist, areaSize, textureId ).rgb;
						color.rgb = _UdonPointLightVolumeExtraData[id].rgb;
						areaVisible = max( max( cookie.r, cookie.g ), cookie.b ) > 0;
					}

					[branch] if ( areaVisible )
					{
						float3 lightDir = dir * invDist;
						float3 areaIrradiance = color.rgb * ( areaAttenuation * LV_PI * areaLightSH.w ) * cookie;
						[branch] if ( LV_PointLightVolumeShadowMask( customID_data.y, areaPointLightShadingDir, pointLightShadingNormal, pointLightShadingBias, shadow ) )
						{
							lightDirNormal = lightDir;
							specularSpreadSq = sourceSpreadSq;
							l0 = areaIrradiance;
							l1 = areaLightSH.xyz;
						}
					}
				}
			}
		}
	}
	return counted;
}

// ------------------------------------------------------------------------------------------------ volumes

// Samples 3 SH textures and packs them into L1 channels
void LV_SampleLightVolumeTex( float3 uvw0, float3 uvw1, float3 uvw2, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b )
{
	float4 tex0 = LV_SAMPLE( _UdonLightVolume, uvw0 );
	float4 tex1 = LV_SAMPLE( _UdonLightVolume, uvw1 );
	float4 tex2 = LV_SAMPLE( _UdonLightVolume, uvw2 );
	L0 = tex0.rgb;
	L1r = float3( tex1.r, tex2.r, tex0.a );
	L1g = float3( tex1.g, tex2.g, tex1.a );
	L1b = float3( tex1.b, tex2.b, tex2.a );
}

// Bounds mask for a volume rotated in world space, using local UVW
float LV_BoundsMask( float3 localUVW, float3 invLocalEdgeSmooth )
{
	float3 fade = saturate( ( 0.5 - abs( localUVW ) ) * invLocalEdgeSmooth );
	return fade.x * fade.y * fade.z;
}

// Light probe term: the constant probe (_V2S_SHA*) when constantProbe, and always its weight (so a caller can substitute
// its own indirect lighting for the probe share).
void LV_AddProbe( float weight, bool constantProbe, inout float probeWeight, inout float3 L0, inout float3 L1r, inout float3 L1g, inout float3 L1b )
{
	probeWeight += weight;
	[branch] if ( constantProbe )
	{
		L0 += weight * float3( _V2S_SHAr.w, _V2S_SHAg.w, _V2S_SHAb.w );
		L1r += weight * _V2S_SHAr.xyz;
		L1g += weight * _V2S_SHAg.xyz;
		L1b += weight * _V2S_SHAb.xyz;
	}
}

// Default light probes SH components (constant probe)
void LV_SampleLightProbe( inout float3 L0, inout float3 L1r, inout float3 L1g, inout float3 L1b )
{
	float unusedWeight = 0;
	LV_AddProbe( 1, true, unusedWeight, L0, L1r, L1g, L1b );
}

// Atlas UVW coordinates for a volume sample using the compact bounds layout
void LV_VolumeAtlasUVW( uint id, float3 localUVW, out float3 uvw0, out float3 uvw1, out float3 uvw2 )
{
	uint uvwID = id * 3u;
	float4 uvwPos0 = _UdonLightVolumeUvwScale[uvwID];
	float4 uvwPos1 = _UdonLightVolumeUvwScale[uvwID + 1u];
	float4 uvwPos2 = _UdonLightVolumeUvwScale[uvwID + 2u];
	float3 uvwScale = float3( uvwPos0.w, uvwPos1.w, uvwPos2.w );
	float3 uvwScaled = saturate( localUVW + 0.5 ) * uvwScale;
	uvw0 = uvwPos0.xyz + uvwScaled;
	uvw1 = uvwPos1.xyz + uvwScaled;
	uvw2 = uvwPos2.xyz + uvwScaled;
}

// Samples a Volume with ID and Local UVW
void LV_SampleVolume( uint id, float3 localUVW, inout float3 L0, inout float3 L1r, inout float3 L1g, inout float3 L1b )
{
	float3 uvw0, uvw1, uvw2;
	LV_VolumeAtlasUVW( id, localUVW, uvw0, uvw1, uvw2 );

	float3 l0, l1r, l1g, l1b;
	LV_SampleLightVolumeTex( uvw0, uvw1, uvw2, l0, l1r, l1g, l1b );

	float4 color = _UdonLightVolumeColor[id];
	L0 += l0 * color.rgb;
	l1r *= color.r;
	l1g *= color.g;
	l1b *= color.b;

	[branch] if ( color.a != 0 )
	{
		uint rotationID = id * 2u;
		float3 r0 = _UdonLightVolumeRotation[rotationID].xyz;
		float3 r1 = _UdonLightVolumeRotation[rotationID + 1u].xyz;
		float3 r2 = cross( r0, r1 );
		l1r = LV_MultiplyVectorByMatrix3x3( l1r, r0, r1, r2 );
		l1g = LV_MultiplyVectorByMatrix3x3( l1g, r0, r1, r2 );
		l1b = LV_MultiplyVectorByMatrix3x3( l1b, r0, r1, r2 );
	}

	L1r += l1r;
	L1g += l1g;
	L1b += l1b;
}

// ------------------------------------------------------------------------------------------------ speculars

// Speculars for any directional data, with provided f0. Normal and view direction must be normalized.
float3 LV_Specular( float3 f0, float smoothness, float3 worldNormal, float3 viewDir, float3 l0, float3 l1 )
{
	float3 lightDirNormal = LV_NormalizeSafe( l1 );
	float nh = saturate( dot( worldNormal, normalize( lightDirNormal + viewDir ) ) );
	float roughness = 1 - smoothness * 0.9;
	return max( LV_DistributionGGX( nh, roughness * roughness ) * l0 * f0, 0.0 ) * 1.5;
}

// Physically based GGX speculars for one normalized light direction
float3 LV_SpecularBRDFDirection( float3 f0, float roughness, float roughnessSq, float NoV, float3 worldNormal, float3 viewDir, float3 l0, float3 lightDirNormal, float lightSpreadSq )
{
	float centerNoL = dot( worldNormal, lightDirNormal );
	float lightSpread = saturate( sqrt( lightSpreadSq ) );
	float NoL = saturate( ( centerNoL + lightSpread ) * rcp( 1.0 + lightSpread ) );
	float3 specular = float3( 0.0, 0.0, 0.0 );
	[branch] if ( NoL > 0 )
	{
		float LoV = dot( lightDirNormal, viewDir );
		float centerNoV = dot( worldNormal, viewDir );
		float invHalfLen = rsqrt( max( 2.0 + 2.0 * LoV, 1e-6 ) );
		float NoH = saturate( ( centerNoL + centerNoV ) * invHalfLen );
		float LoH = saturate( ( 1.0 + LoV ) * invHalfLen );
		float wideningDenominator = max( 2.0 + 2.0 * LoV, 0.0001 );
		float effectiveRoughnessSq = ( roughnessSq * wideningDenominator + lightSpreadSq ) * rcp( wideningDenominator + lightSpreadSq );
		float f = ( effectiveRoughnessSq - 1 ) * ( NoH * NoH ) + 1;
		float D = effectiveRoughnessSq * rcp( f * f );
		float V = LV_VisibilitySmithGGXCorrelatedFast( roughness, NoV, NoL );
		float3 F = LV_FresnelSchlick( f0, LoH );
		specular = l0 * ( D * V * NoL ) * F;
	}
	return specular;
}

// Per-channel speculars for SH L1 data with provided f0
float3 LV_LightVolumeSpecular( float3 f0, float smoothness, float3 worldNormal, float3 viewDir, float3 L0, float3 L1r, float3 L1g, float3 L1b )
{
	float roughness = 1 - smoothness * 0.9;
	float roughExp = roughness * roughness;
	float3 l1LengthSq = float3( dot( L1r, L1r ), dot( L1g, L1g ), dot( L1b, L1b ) );
	float3 invL1Length = rsqrt( max( l1LengthSq, 1e-6 ) );

	float NoV = dot( worldNormal, viewDir );
	float3 rawNoL = float3( dot( worldNormal, L1r ), dot( worldNormal, L1g ), dot( worldNormal, L1b ) );
	float3 rawLoV = float3( dot( L1r, viewDir ), dot( L1g, viewDir ), dot( L1b, viewDir ) );
	float3 NoL = rawNoL * invL1Length;
	float3 LoV = rawLoV * invL1Length;
	float3 NoH = saturate( ( NoL + NoV ) * rsqrt( max( 2.0 + 2.0 * LoV, 1e-6 ) ) );
	float3 channelSpecs = LV_DistributionGGX3( NoH, roughExp );
	float3 specs = ( channelSpecs.x + channelSpecs.y + channelSpecs.z ) * f0;
	float3 reflectedWeight = max( 2.0 * rawNoL * NoV - rawLoV, 0 );
	float3 combinedWeight = lerp( reflectedWeight + L0, reflectedWeight * 3, smoothness ) * 0.5;
	return max( specs * combinedWeight, 0.0 );
}

// ------------------------------------------------------------------------------------------------ accumulation

bool LV_AccumulatePointLightVolumeSHSpecular( uint pid, float3 worldPos, float3 worldNormal, float3 specularViewDir, float3 f0, float3 pointLightShadingNormal, float pointLightShadingBias, float specularRoughness, float specularRoughnessSq, float specularNoV, inout float3 L0, inout float3 L1r, inout float3 L1g, inout float3 L1b, inout float3 specular )
{
	float3 l0, l1, lightDirNormal;
	float specularSpreadSq, shadow;
	if ( !LV_PointLightVolumeContribution( pid, worldPos, pointLightShadingNormal, pointLightShadingBias, l0, l1, lightDirNormal, specularSpreadSq, shadow ) ) return false;

	l0 *= shadow;
	[branch] if ( any( l0 ) )
	{
		L0 += l0;
		L1r += l1 * l0.r;
		L1g += l1 * l0.g;
		L1b += l1 * l0.b;
		specular += LV_SpecularBRDFDirection( f0, specularRoughness, specularRoughnessSq, specularNoV, worldNormal, specularViewDir, l0, lightDirNormal, specularSpreadSq );
	}
	return true;
}

bool LV_AccumulatePointLightVolumeSH( uint pid, float3 worldPos, float3 pointLightShadingNormal, float pointLightShadingBias, inout float3 L0, inout float3 L1r, inout float3 L1g, inout float3 L1b )
{
	float3 l0, l1, unusedLightDirNormal;
	float unusedSpecularSpreadSq, shadow;
	if ( !LV_PointLightVolumeContribution( pid, worldPos, pointLightShadingNormal, pointLightShadingBias, l0, l1, unusedLightDirNormal, unusedSpecularSpreadSq, shadow ) ) return false;

	l0 *= shadow;
	L0 += l0;
	L1r += l1 * l0.r;
	L1g += l1 * l0.g;
	L1b += l1 * l0.b;
	return true;
}

// L1 SH and individual speculars of the point light volumes only
void LV_PointLightVolumeSHSpecular( float3 worldPos, float3 worldNormal, float3 specularViewDir, float smoothness, float3 f0, float pointLightShading, inout float3 L0, inout float3 L1r, inout float3 L1g, inout float3 L1b, inout float3 specular )
{
	uint pointCount = min( (uint)_UdonPointLightVolumeCount, VRCLV_MAX_LIGHTS_COUNT );
	uint maxOverdraw = min( (uint)_UdonLightVolumeAdditiveMaxOverdraw, pointCount );
	[branch] if ( maxOverdraw == 0u ) return;

	float pointLightShadingScale = pointLightShading * 0.5;
	float3 pointLightShadingNormal = worldNormal * pointLightShadingScale;
	float pointLightShadingBias = pointLightShading > 0 ? 0.5 + 0.5 * saturate( 1 - pointLightShading ) : -1;
	float specularPerceptualRoughness = max( 1.0 - smoothness, VRCLV_MIN_SPECULAR_PERCEPTUAL_ROUGHNESS );
	float specularRoughness = specularPerceptualRoughness * specularPerceptualRoughness;
	float specularRoughnessSq = specularRoughness * specularRoughness;
	float specularNoV = max( dot( worldNormal, specularViewDir ), VRCLV_MIN_N_DOT_V );
	uint pcount = 0u;

	[loop] for ( uint pid = 0u; pid < pointCount && pcount < maxOverdraw; pid++ )
	{
		if ( LV_AccumulatePointLightVolumeSHSpecular( pid, worldPos, worldNormal, specularViewDir, f0, pointLightShadingNormal, pointLightShadingBias, specularRoughness, specularRoughnessSq, specularNoV, L0, L1r, L1g, L1b, specular ) ) pcount++;
	}
}

// L1 SH of the point light volumes only
void LV_PointLightVolumeSH( float3 worldPos, float3 worldNormal, float pointLightShading, inout float3 L0, inout float3 L1r, inout float3 L1g, inout float3 L1b )
{
	uint pointCount = min( (uint)_UdonPointLightVolumeCount, VRCLV_MAX_LIGHTS_COUNT );
	uint maxOverdraw = min( (uint)_UdonLightVolumeAdditiveMaxOverdraw, pointCount );
	[branch] if ( maxOverdraw == 0u ) return;

	float pointLightShadingScale = pointLightShading * 0.5;
	float3 pointLightShadingNormal = worldNormal * pointLightShadingScale;
	float pointLightShadingBias = pointLightShading > 0 ? 0.5 + 0.5 * saturate( 1 - pointLightShading ) : -1;
	uint pcount = 0u;

	[loop] for ( uint pid = 0u; pid < pointCount && pcount < maxOverdraw; pid++ )
	{
		if ( LV_AccumulatePointLightVolumeSH( pid, worldPos, pointLightShadingNormal, pointLightShadingBias, L0, L1r, L1g, L1b ) ) pcount++;
	}
}

// L1 SH from regular volumes only. probeWeight receives the share that comes from light probes; the constant probe
// (_V2S_SHA*) is added to the SH only when constantProbe is true.
void LV_LightVolumeRegularSHProbe( float3 worldPos, bool constantProbe, inout float probeWeight, inout float3 L0, inout float3 L1r, inout float3 L1g, inout float3 L1b )
{
	uint volumesCount = min( (uint)_UdonLightVolumeCount, VRCLV_MAX_VOLUMES_COUNT );
	uint additiveCount = min( (uint)_UdonLightVolumeAdditiveCount, volumesCount );

	[branch] if ( volumesCount <= additiveCount )
	{
		LV_AddProbe( 1, constantProbe, probeWeight, L0, L1r, L1g, L1b );
		return;
	}

	float3 localUVW = 0; // Last tested local UVW for the lowest-weight fallback

	// Dominant volume
	uint volumeID_A = additiveCount;
	[loop] for ( ; volumeID_A < volumesCount; volumeID_A++ )
	{
		localUVW = LV_LocalFromVolume( volumeID_A, worldPos );
		[branch] if ( LV_PointLocalAABB( localUVW ) ) break;
	}
	bool isNoA = volumeID_A >= volumesCount;
	float3 localUVW_A = localUVW;
	float mask = 1;
	[branch] if ( !isNoA )
	{
		mask = LV_BoundsMask( localUVW_A, _UdonLightVolumeInvLocalEdgeSmooth[volumeID_A].xyz );
	}

	// Second containing volume, only on A's blend border
	uint volumeID_B = volumesCount;
	float3 localUVW_B = 0;
	[branch] if ( mask != 1 )
	{
		volumeID_B = volumeID_A + 1u;
		[loop] for ( ; volumeID_B < volumesCount; volumeID_B++ )
		{
			localUVW = LV_LocalFromVolume( volumeID_B, worldPos );
			[branch] if ( LV_PointLocalAABB( localUVW ) ) break;
		}
		localUVW_B = localUVW;
	}
	bool isNoB = volumeID_B >= volumesCount;

	[branch] if ( isNoA )
	{
		[branch] if ( _UdonLightVolumeProbesBlend != 0 )
		{
			LV_AddProbe( 1, constantProbe, probeWeight, L0, L1r, L1g, L1b );
			return;
		}
		// Lowest weight light volume outside every volume
		volumeID_A = volumesCount - 1u;
		localUVW_A = localUVW;
	}

	float3 L0_A = 0, L1r_A = 0, L1g_A = 0, L1b_A = 0;
	LV_SampleVolume( volumeID_A, localUVW_A, L0_A, L1r_A, L1g_A, L1b_A );

	[branch] if ( mask == 1 || ( isNoB && _UdonLightVolumeSharpBounds != 0 ) )
	{
		L0 += L0_A;
		L1r += L1r_A;
		L1g += L1g_A;
		L1b += L1b_A;
		return;
	}

	float3 L0_B = 0, L1r_B = 0, L1g_B = 0, L1b_B = 0;
	[branch] if ( isNoB && _UdonLightVolumeProbesBlend != 0 )
	{
		float probeShare = 0;
		LV_AddProbe( 1, constantProbe, probeShare, L0_B, L1r_B, L1g_B, L1b_B );
		probeWeight += probeShare * ( 1 - mask );
	}
	else
	{
		[branch] if ( isNoB )
		{
			volumeID_B = volumesCount - 1u;
			localUVW_B = localUVW;
		}
		LV_SampleVolume( volumeID_B, localUVW_B, L0_B, L1r_B, L1g_B, L1b_B );
	}
	L0 += lerp( L0_B, L0_A, mask );
	L1r += lerp( L1r_B, L1r_A, mask );
	L1g += lerp( L1g_B, L1g_A, mask );
	L1b += lerp( L1b_B, L1b_A, mask );
}

void LV_LightVolumeRegularSH( float3 worldPos, inout float3 L0, inout float3 L1r, inout float3 L1g, inout float3 L1b )
{
	float unusedWeight = 0;
	LV_LightVolumeRegularSHProbe( worldPos, true, unusedWeight, L0, L1r, L1g, L1b );
}

// L1 SH from additive volumes only
void LV_LightVolumeAdditiveSH( float3 worldPos, inout float3 L0, inout float3 L1r, inout float3 L1g, inout float3 L1b )
{
	uint additiveCount = min( (uint)_UdonLightVolumeAdditiveCount, VRCLV_MAX_VOLUMES_COUNT );
	uint maxOverdraw = min( (uint)_UdonLightVolumeAdditiveMaxOverdraw, additiveCount );
	[branch] if ( maxOverdraw == 0u ) return;

	uint addVolumesCount = 0u;
	[loop] for ( uint id = 0u; id < additiveCount && addVolumesCount < maxOverdraw; id++ )
	{
		float3 localUVW = LV_LocalFromVolume( id, worldPos );
		[branch] if ( LV_PointLocalAABB( localUVW ) )
		{
			LV_SampleVolume( id, localUVW, L0, L1r, L1g, L1b );
			addVolumesCount++;
		}
	}
}

// ----------------------- VRC LIGHT VOLUMES PUBLIC API (Unity space) --------------------------
// Explicit overloads instead of default arguments (same call shapes as the original).

bool LV_Disabled() { return _UdonLightVolumeEnabled == 0 || _UdonLightVolumeVersion < VRCLV_MIN_SUPPORTED_VERSION; }

// 0 if Light Volumes are not used in this scene, 1 if enabled
float LightVolumesEnabled() { return LV_Disabled() ? 0 : 1; }

// Light Volumes system version
float LightVolumesVersion()
{
	float version = _UdonLightVolumeVersion;
	return version == 0 ? _UdonLightVolumeEnabled : version;
}

// L1 SH at a world position: regular volumes, additive volumes and point light volumes
void LightVolumeSH( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, float3 worldPosOffset, float3 worldNormal, float pointLightShading )
{
	L0 = 0; L1r = 0; L1g = 0; L1b = 0;
	[branch] if ( LV_Disabled() )
	{
		LV_SampleLightProbe( L0, L1r, L1g, L1b );
	}
	else
	{
		LV_LightVolumeRegularSH( worldPos + worldPosOffset, L0, L1r, L1g, L1b );
		LV_LightVolumeAdditiveSH( worldPos + worldPosOffset, L0, L1r, L1g, L1b );
		LV_PointLightVolumeSH( worldPos, worldNormal, pointLightShading, L0, L1r, L1g, L1b );
	}
}
void LightVolumeSH( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, float3 worldPosOffset, float3 worldNormal )
{
	LightVolumeSH( worldPos, L0, L1r, L1g, L1b, worldPosOffset, worldNormal, 3 );
}
// V2 signature: no surface normal, point-light normal shading disabled
void LightVolumeSH( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, float3 worldPosOffset )
{
	LightVolumeSH( worldPos, L0, L1r, L1g, L1b, worldPosOffset, float3( 0, 0, 0 ), 0 );
}
void LightVolumeSH( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b )
{
	LightVolumeSH( worldPos, L0, L1r, L1g, L1b, float3( 0, 0, 0 ), float3( 0, 0, 0 ), 0 );
}

// L0 only
float3 LightVolumeSH_L0( float3 worldPos, float3 worldPosOffset, float3 worldNormal, float pointLightShading )
{
	[branch] if ( LV_Disabled() ) return float3( _V2S_SHAr.w, _V2S_SHAg.w, _V2S_SHAb.w );
	float3 L0 = 0, unusedL1 = 0;
	LV_LightVolumeRegularSH( worldPos + worldPosOffset, L0, unusedL1, unusedL1, unusedL1 );
	LV_LightVolumeAdditiveSH( worldPos + worldPosOffset, L0, unusedL1, unusedL1, unusedL1 );
	LV_PointLightVolumeSH( worldPos, worldNormal, pointLightShading, L0, unusedL1, unusedL1, unusedL1 );
	return L0;
}
float3 LightVolumeSH_L0( float3 worldPos, float3 worldPosOffset ) { return LightVolumeSH_L0( worldPos, worldPosOffset, float3( 0, 0, 0 ), 0 ); }
float3 LightVolumeSH_L0( float3 worldPos ) { return LightVolumeSH_L0( worldPos, float3( 0, 0, 0 ), float3( 0, 0, 0 ), 0 ); }

// Additive volumes and point light volumes only (no probes, no regular volumes)
void LightVolumeAdditiveSH( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, float3 worldPosOffset, float3 worldNormal, float pointLightShading )
{
	L0 = 0; L1r = 0; L1g = 0; L1b = 0;
	[branch] if ( !LV_Disabled() )
	{
		LV_LightVolumeAdditiveSH( worldPos + worldPosOffset, L0, L1r, L1g, L1b );
		LV_PointLightVolumeSH( worldPos, worldNormal, pointLightShading, L0, L1r, L1g, L1b );
	}
}
void LightVolumeAdditiveSH( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, float3 worldPosOffset, float3 worldNormal )
{
	LightVolumeAdditiveSH( worldPos, L0, L1r, L1g, L1b, worldPosOffset, worldNormal, 3 );
}
void LightVolumeAdditiveSH( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, float3 worldPosOffset )
{
	LightVolumeAdditiveSH( worldPos, L0, L1r, L1g, L1b, worldPosOffset, float3( 0, 0, 0 ), 0 );
}
void LightVolumeAdditiveSH( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b )
{
	LightVolumeAdditiveSH( worldPos, L0, L1r, L1g, L1b, float3( 0, 0, 0 ), float3( 0, 0, 0 ), 0 );
}

float3 LightVolumeAdditiveSH_L0( float3 worldPos, float3 worldPosOffset, float3 worldNormal, float pointLightShading )
{
	[branch] if ( LV_Disabled() ) return float3( 0, 0, 0 );
	float3 L0 = 0, unusedL1 = 0;
	LV_LightVolumeAdditiveSH( worldPos + worldPosOffset, L0, unusedL1, unusedL1, unusedL1 );
	LV_PointLightVolumeSH( worldPos, worldNormal, pointLightShading, L0, unusedL1, unusedL1, unusedL1 );
	return L0;
}
float3 LightVolumeAdditiveSH_L0( float3 worldPos, float3 worldPosOffset ) { return LightVolumeAdditiveSH_L0( worldPos, worldPosOffset, float3( 0, 0, 0 ), 0 ); }
float3 LightVolumeAdditiveSH_L0( float3 worldPos ) { return LightVolumeAdditiveSH_L0( worldPos, float3( 0, 0, 0 ), float3( 0, 0, 0 ), 0 ); }

// Light volume colour from all SH components and the (Unity space) world normal
float3 LightVolumeEvaluate( float3 worldNormal, float3 L0, float3 L1r, float3 L1g, float3 L1b )
{
	return L0 + float3( dot( L1r, worldNormal ), dot( L1g, worldNormal ), dot( L1b, worldNormal ) );
}

// Speculars for SH L1 data with provided f0
float3 LightVolumeSpecular( float3 f0, float smoothness, float3 worldNormal, float3 viewDir, float3 L0, float3 L1r, float3 L1g, float3 L1b )
{
	return LV_LightVolumeSpecular( f0, smoothness, worldNormal, viewDir, L0, L1r, L1g, L1b );
}
float3 LightVolumeSpecular( float3 albedo, float smoothness, float metallic, float3 worldNormal, float3 viewDir, float3 L0, float3 L1r, float3 L1g, float3 L1b )
{
	return LightVolumeSpecular( lerp( float3( 0.04, 0.04, 0.04 ), albedo, metallic ), smoothness, worldNormal, viewDir, L0, L1r, L1g, L1b );
}

// Simplified speculars with one dominant direction
float3 LightVolumeSpecularDominant( float3 f0, float smoothness, float3 worldNormal, float3 viewDir, float3 L0, float3 L1r, float3 L1g, float3 L1b )
{
	return LV_Specular( f0, smoothness, worldNormal, viewDir, L0, L1r + L1g + L1b );
}
float3 LightVolumeSpecularDominant( float3 albedo, float smoothness, float metallic, float3 worldNormal, float3 viewDir, float3 L0, float3 L1r, float3 L1g, float3 L1b )
{
	return LightVolumeSpecularDominant( lerp( float3( 0.04, 0.04, 0.04 ), albedo, metallic ), smoothness, worldNormal, viewDir, L0, L1r, L1g, L1b );
}

// L1 SH and speculars (custom f0). probeWeight: probe share of the regular-volume term; constantProbe: whether
// that share is filled with _V2S_SHA* (else the caller supplies its own indirect light for it).
void LV_LightVolumeSHSpecularCore( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, out float3 specular, out float probeWeight, bool constantProbe, float3 f0, float smoothness, float3 worldNormal, float3 viewDir, float3 worldPosOffset, float pointLightShading )
{
	L0 = 0; L1r = 0; L1g = 0; L1b = 0; specular = 0; probeWeight = 0;
	bool useFallback = LV_Disabled();
	[branch] if ( useFallback )
	{
		LV_AddProbe( 1, constantProbe, probeWeight, L0, L1r, L1g, L1b );
	}
	else
	{
		LV_LightVolumeRegularSHProbe( worldPos + worldPosOffset, constantProbe, probeWeight, L0, L1r, L1g, L1b );
		LV_LightVolumeAdditiveSH( worldPos + worldPosOffset, L0, L1r, L1g, L1b );
	}
	specular = LV_Specular( f0, smoothness, worldNormal, viewDir, L0, L1r + L1g + L1b );
	[branch] if ( !useFallback )
	{
		LV_PointLightVolumeSHSpecular( worldPos, worldNormal, viewDir, smoothness, f0, pointLightShading, L0, L1r, L1g, L1b, specular );
	}
}

void LightVolumeSHSpecular( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, out float3 specular, float3 f0, float smoothness, float3 worldNormal, float3 viewDir, float3 worldPosOffset, float pointLightShading )
{
	float unusedWeight;
	LV_LightVolumeSHSpecularCore( worldPos, L0, L1r, L1g, L1b, specular, unusedWeight, true, f0, smoothness, worldNormal, viewDir, worldPosOffset, pointLightShading );
}
void LightVolumeSHSpecular( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, out float3 specular, float3 f0, float smoothness, float3 worldNormal, float3 viewDir )
{
	LightVolumeSHSpecular( worldPos, L0, L1r, L1g, L1b, specular, f0, smoothness, worldNormal, viewDir, float3( 0, 0, 0 ), 3 );
}
void LightVolumeSHSpecular( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, out float3 specular, float3 albedo, float smoothness, float metallic, float3 worldNormal, float3 viewDir, float3 worldPosOffset, float pointLightShading )
{
	LightVolumeSHSpecular( worldPos, L0, L1r, L1g, L1b, specular, lerp( float3( 0.04, 0.04, 0.04 ), albedo, metallic ), smoothness, worldNormal, viewDir, worldPosOffset, pointLightShading );
}
void LightVolumeSHSpecular( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, out float3 specular, float3 albedo, float smoothness, float metallic, float3 worldNormal, float3 viewDir )
{
	LightVolumeSHSpecular( worldPos, L0, L1r, L1g, L1b, specular, lerp( float3( 0.04, 0.04, 0.04 ), albedo, metallic ), smoothness, worldNormal, viewDir, float3( 0, 0, 0 ), 3 );
}

// Additive L1 SH and speculars (custom f0)
void LightVolumeAdditiveSHSpecular( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, out float3 specular, float3 f0, float smoothness, float3 worldNormal, float3 viewDir, float3 worldPosOffset, float pointLightShading )
{
	L0 = 0; L1r = 0; L1g = 0; L1b = 0; specular = 0;
	[branch] if ( !LV_Disabled() )
	{
		uint additiveCount = min( (uint)_UdonLightVolumeAdditiveCount, VRCLV_MAX_VOLUMES_COUNT );
		uint additiveMaxOverdraw = min( (uint)_UdonLightVolumeAdditiveMaxOverdraw, additiveCount );
		[branch] if ( additiveMaxOverdraw > 0u )
		{
			LV_LightVolumeAdditiveSH( worldPos + worldPosOffset, L0, L1r, L1g, L1b );
			specular = LV_Specular( f0, smoothness, worldNormal, viewDir, L0, L1r + L1g + L1b );
		}
		LV_PointLightVolumeSHSpecular( worldPos, worldNormal, viewDir, smoothness, f0, pointLightShading, L0, L1r, L1g, L1b, specular );
	}
}
void LightVolumeAdditiveSHSpecular( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, out float3 specular, float3 f0, float smoothness, float3 worldNormal, float3 viewDir )
{
	LightVolumeAdditiveSHSpecular( worldPos, L0, L1r, L1g, L1b, specular, f0, smoothness, worldNormal, viewDir, float3( 0, 0, 0 ), 3 );
}
void LightVolumeAdditiveSHSpecular( float3 worldPos, out float3 L0, out float3 L1r, out float3 L1g, out float3 L1b, out float3 specular, float3 albedo, float smoothness, float metallic, float3 worldNormal, float3 viewDir, float3 worldPosOffset, float pointLightShading )
{
	LightVolumeAdditiveSHSpecular( worldPos, L0, L1r, L1g, L1b, specular, lerp( float3( 0.04, 0.04, 0.04 ), albedo, metallic ), smoothness, worldNormal, viewDir, worldPosOffset, pointLightShading );
}

// ----------------------- VRC2Sbox helpers (s&box-space inputs) --------------------------

// Light Volume diffuse irradiance (to multiply by the diffuse colour) at an s&box position / normal. Includes the
// constant probe outside the volumes, and _V2S_LightVolumeIntensity.
float3 V2S_LightVolumeDiffuse( float3 positionSbox, float3 normalSbox )
{
	float3 posU = V2S_ToUnityPos( positionSbox );
	float3 nU = normalize( V2S_ToUnityDir( normalSbox ) );
	float3 L0, L1r, L1g, L1b;
	LightVolumeSH( posU, L0, L1r, L1g, L1b, float3( 0, 0, 0 ), nU, 3 );
	return max( LightVolumeEvaluate( nU, L0, L1r, L1g, L1b ), 0 ) * _V2S_LightVolumeIntensity;
}

// Full evaluation for a lit material, from s&box-space inputs:
//  diffuse  = Light Volume irradiance (before the diffuse colour), without the probe share;
//  specular = Light Volume speculars (with f0 applied);
//  returns the probe weight (0..1): the share of the regular-volume lighting that comes from light probes, which the
//  caller fills with its own indirect diffuse (s&box probes / ambient).
float V2S_LightVolumeSHSpecularProbe( float3 positionSbox, float3 normalSbox, float3 viewSbox, float3 f0, float smoothness, out float3 diffuse, out float3 specular )
{
	float3 posU = V2S_ToUnityPos( positionSbox );
	float3 nU = normalize( V2S_ToUnityDir( normalSbox ) );
	float3 vU = normalize( V2S_ToUnityDir( viewSbox ) );
	float3 L0, L1r, L1g, L1b;
	float probeWeight;
	LV_LightVolumeSHSpecularCore( posU, L0, L1r, L1g, L1b, specular, probeWeight, false, f0, smoothness, nU, vU, float3( 0, 0, 0 ), 3 );
	diffuse = max( LightVolumeEvaluate( nU, L0, L1r, L1g, L1b ), 0 ) * _V2S_LightVolumeIntensity;
	specular *= _V2S_LightVolumeIntensity;
	return saturate( probeWeight );
}

#endif // VRC2SBOX_LIGHTVOLUMES_HLSL
