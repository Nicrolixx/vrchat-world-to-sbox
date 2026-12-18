namespace VRC2Sbox
{
	/// <summary>
	/// Space conversions Unity (Y up, Z forward, left-handed, meters) ↔ s&box (Z up, X forward, Y left, inches).
	/// See SPEC §1. Assumption: the world root (VrcWorldRuntime.Root) is at the origin, with no rotation or scale.
	/// </summary>
	public static class VrcSpace
	{
		public const float Meter = 39.3701f;
		public const float InvMeter = 1f / 39.3701f;

		public static global::Vector3 ToSboxPos( UnityEngine.Vector3 u ) => new global::Vector3( u.z * Meter, -u.x * Meter, u.y * Meter );
		public static UnityEngine.Vector3 ToUnityPos( global::Vector3 s ) => new UnityEngine.Vector3( -s.y * InvMeter, s.z * InvMeter, s.x * InvMeter );

		public static global::Vector3 ToSboxDir( UnityEngine.Vector3 u ) => new global::Vector3( u.z, -u.x, u.y );
		public static UnityEngine.Vector3 ToUnityDir( global::Vector3 s ) => new UnityEngine.Vector3( -s.y, s.z, s.x );

		/// <summary>Linear velocity/force: same formula as position (m/s → inches/s).</summary>
		public static global::Vector3 ToSboxVel( UnityEngine.Vector3 u ) => ToSboxPos( u );
		public static UnityEngine.Vector3 ToUnityVel( global::Vector3 s ) => ToUnityPos( s );

		/// <summary>Pseudo-vector (angular velocity, torque): same transform as the vector part of the quaternion.</summary>
		public static global::Vector3 ToSboxAngular( UnityEngine.Vector3 u ) => new global::Vector3( -u.z, u.x, -u.y );
		public static UnityEngine.Vector3 ToUnityAngular( global::Vector3 s ) => new UnityEngine.Vector3( s.y, -s.z, -s.x );

		// s&box API: verify — Rotation(x,y,z,w) constructor and x/y/z/w properties.
		public static global::Rotation ToSboxRot( UnityEngine.Quaternion q ) => new global::Rotation( -q.z, q.x, -q.y, q.w );
		public static UnityEngine.Quaternion ToUnityRot( global::Rotation s ) => new UnityEngine.Quaternion( s.y, -s.z, -s.x, s.w );

		public static global::Vector3 ToSboxScale( UnityEngine.Vector3 u ) => new global::Vector3( u.z, u.x, u.y );
		public static UnityEngine.Vector3 ToUnityScale( global::Vector3 s ) => new UnityEngine.Vector3( s.y, s.z, s.x );

		public static float ToSboxLength( float meters ) => meters * Meter;
		public static float ToUnityLength( float units ) => units * InvMeter;

		public static global::Color ToSboxColor( UnityEngine.Color c ) => new global::Color( c.r, c.g, c.b, c.a );
		public static UnityEngine.Color ToUnityColor( global::Color c ) => new UnityEngine.Color( c.r, c.g, c.b, c.a );
	}
}
