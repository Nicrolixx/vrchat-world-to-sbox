// VRC2Sbox — shared helpers for the VRC2Sbox shaders (SPEC §1, §9).
// s&box world space: Z up, X forward, Y left, inches. Unity space: Y up, Z forward, X right, metres.
#ifndef VRC2SBOX_COMMON_HLSL
#define VRC2SBOX_COMMON_HLSL

#define V2S_METER 39.3701

// s&box position (inches) -> Unity position (metres)
float3 V2S_ToUnityPos( float3 s ) { return float3( -s.y, s.z, s.x ) / V2S_METER; }
// Unity position (metres) -> s&box position (inches)
float3 V2S_ToSboxPos( float3 u ) { return float3( u.z, -u.x, u.y ) * V2S_METER; }
// Directions / normals (no scale)
float3 V2S_ToUnityDir( float3 s ) { return float3( -s.y, s.z, s.x ); }
float3 V2S_ToSboxDir( float3 u ) { return float3( u.z, -u.x, u.y ); }

#endif
