using System.Globalization;

namespace UnityEngine
{
	/// <summary>
	/// Unity quaternion. Unity Euler convention: rotate Z, then X, then Y (extrinsic) ⇒ q = qY * qX * qZ.
	/// </summary>
	public struct Quaternion : System.IEquatable<Quaternion>, System.IFormattable
	{
		public const float kEpsilon = 1E-06f;
		public float x, y, z, w;

		public Quaternion( float x, float y, float z, float w ) { this.x = x; this.y = y; this.z = z; this.w = w; }

		public float this[int index]
		{
			get
			{
				switch ( index ) { case 0: return x; case 1: return y; case 2: return z; case 3: return w; }
				throw new System.IndexOutOfRangeException( "Invalid Quaternion index!" );
			}
			set
			{
				switch ( index ) { case 0: x = value; break; case 1: y = value; break; case 2: z = value; break; case 3: w = value; break; default: throw new System.IndexOutOfRangeException( "Invalid Quaternion index!" ); }
			}
		}
		public void Set( float newX, float newY, float newZ, float newW ) { x = newX; y = newY; z = newZ; w = newW; }

		public static Quaternion identity => new Quaternion( 0f, 0f, 0f, 1f );

		public static Quaternion operator *( Quaternion lhs, Quaternion rhs ) => new Quaternion(
			lhs.w * rhs.x + lhs.x * rhs.w + lhs.y * rhs.z - lhs.z * rhs.y,
			lhs.w * rhs.y + lhs.y * rhs.w + lhs.z * rhs.x - lhs.x * rhs.z,
			lhs.w * rhs.z + lhs.z * rhs.w + lhs.x * rhs.y - lhs.y * rhs.x,
			lhs.w * rhs.w - lhs.x * rhs.x - lhs.y * rhs.y - lhs.z * rhs.z );

		public static Vector3 operator *( Quaternion rotation, Vector3 point )
		{
			float x = rotation.x * 2F, y = rotation.y * 2F, z = rotation.z * 2F;
			float xx = rotation.x * x, yy = rotation.y * y, zz = rotation.z * z;
			float xy = rotation.x * y, xz = rotation.x * z, yz = rotation.y * z;
			float wx = rotation.w * x, wy = rotation.w * y, wz = rotation.w * z;
			Vector3 res;
			res.x = (1F - (yy + zz)) * point.x + (xy - wz) * point.y + (xz + wy) * point.z;
			res.y = (xy + wz) * point.x + (1F - (xx + zz)) * point.y + (yz - wx) * point.z;
			res.z = (xz - wy) * point.x + (yz + wx) * point.y + (1F - (xx + yy)) * point.z;
			return res;
		}

		static bool IsEqualUsingDot( float dot ) => dot > 1.0f - kEpsilon;
		public static bool operator ==( Quaternion lhs, Quaternion rhs ) => IsEqualUsingDot( Dot( lhs, rhs ) );
		public static bool operator !=( Quaternion lhs, Quaternion rhs ) => !(lhs == rhs);

		public static float Dot( Quaternion a, Quaternion b ) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;

		public static float Angle( Quaternion a, Quaternion b )
		{
			float dot = Mathf.Min( Mathf.Abs( Dot( a, b ) ), 1.0F );
			return IsEqualUsingDot( dot ) ? 0.0f : Mathf.Acos( dot ) * 2.0F * Mathf.Rad2Deg;
		}

		public static Quaternion AngleAxis( float angle, Vector3 axis )
		{
			float mag = axis.magnitude;
			if ( mag < 1e-6f ) return identity;
			axis /= mag;
			float half = angle * Mathf.Deg2Rad * 0.5f;
			float s = Mathf.Sin( half );
			return new Quaternion( axis.x * s, axis.y * s, axis.z * s, Mathf.Cos( half ) );
		}

		public void ToAngleAxis( out float angle, out Vector3 axis )
		{
			Quaternion q = this;
			if ( System.Math.Abs( q.w ) > 1.0f ) q = Normalize( q );
			angle = 2.0f * Mathf.Acos( Mathf.Clamp( q.w, -1f, 1f ) ) * Mathf.Rad2Deg;
			float den = Mathf.Sqrt( 1.0f - q.w * q.w );
			if ( den > 0.0001f ) axis = new Vector3( q.x / den, q.y / den, q.z / den );
			else axis = new Vector3( 1, 0, 0 );
		}

		public static Quaternion Inverse( Quaternion rotation )
		{
			float lengthSq = Dot( rotation, rotation );
			if ( lengthSq < 1e-12f ) return rotation;
			float inv = 1f / lengthSq;
			return new Quaternion( -rotation.x * inv, -rotation.y * inv, -rotation.z * inv, rotation.w * inv );
		}

		public static Quaternion Normalize( Quaternion q )
		{
			float mag = Mathf.Sqrt( Dot( q, q ) );
			if ( mag < Mathf.Epsilon ) return identity;
			return new Quaternion( q.x / mag, q.y / mag, q.z / mag, q.w / mag );
		}
		public void Normalize() { this = Normalize( this ); }
		public Quaternion normalized => Normalize( this );

		// ---- Euler (Unity ZXY order) ----
		public static Quaternion Euler( float x, float y, float z ) => FromEulerRad( new Vector3( x, y, z ) * Mathf.Deg2Rad );
		public static Quaternion Euler( Vector3 euler ) => FromEulerRad( euler * Mathf.Deg2Rad );

		static Quaternion FromEulerRad( Vector3 e )
		{
			float cx = (float)System.Math.Cos( e.x * 0.5f ), sx = (float)System.Math.Sin( e.x * 0.5f );
			float cy = (float)System.Math.Cos( e.y * 0.5f ), sy = (float)System.Math.Sin( e.y * 0.5f );
			float cz = (float)System.Math.Cos( e.z * 0.5f ), sz = (float)System.Math.Sin( e.z * 0.5f );
			// qY * qX * qZ
			return new Quaternion(
				cy * sx * cz + sy * cx * sz,
				sy * cx * cz - cy * sx * sz,
				cy * cx * sz - sy * sx * cz,
				cy * cx * cz + sy * sx * sz );
		}

		static float NormalizeAngle( float angle )
		{
			while ( angle > 360f ) angle -= 360f;
			while ( angle < 0f ) angle += 360f;
			return angle;
		}

		static Vector3 ToEulerDeg( Quaternion q )
		{
			q = Normalize( q );
			// Rotation matrix (columns = axes), then extraction R = Ry * Rx * Rz.
			float xx = q.x * q.x, yy = q.y * q.y, zz = q.z * q.z;
			float xy = q.x * q.y, xz = q.x * q.z, yz = q.y * q.z;
			float wx = q.w * q.x, wy = q.w * q.y, wz = q.w * q.z;
			float m00 = 1f - 2f * (yy + zz);
			float m01 = 2f * (xy - wz);
			float m02 = 2f * (xz + wy);
			float m10 = 2f * (xy + wz);
			float m11 = 1f - 2f * (xx + zz);
			float m12 = 2f * (yz - wx);
			float m22 = 1f - 2f * (xx + yy);

			float sx = Mathf.Clamp( -m12, -1f, 1f );
			float ax, ay, az;
			if ( sx > 0.9999995f )
			{
				ax = Mathf.PI * 0.5f;
				ay = Mathf.Atan2( m01, m00 );
				az = 0f;
			}
			else if ( sx < -0.9999995f )
			{
				ax = -Mathf.PI * 0.5f;
				ay = Mathf.Atan2( -m01, m00 );
				az = 0f;
			}
			else
			{
				ax = Mathf.Asin( sx );
				ay = Mathf.Atan2( m02, m22 );
				az = Mathf.Atan2( m10, m11 );
			}
			return new Vector3( NormalizeAngle( ax * Mathf.Rad2Deg ), NormalizeAngle( ay * Mathf.Rad2Deg ), NormalizeAngle( az * Mathf.Rad2Deg ) );
		}

		public Vector3 eulerAngles
		{
			get => ToEulerDeg( this );
			set => this = Euler( value );
		}

		// ---- Construction ----
		public static Quaternion FromToRotation( Vector3 fromDirection, Vector3 toDirection )
		{
			Vector3 f = fromDirection.normalized, t = toDirection.normalized;
			if ( f == Vector3.zero || t == Vector3.zero ) return identity;
			float dot = Vector3.Dot( f, t );
			if ( dot >= 1f - 1e-6f ) return identity;
			if ( dot <= -1f + 1e-6f )
			{
				Vector3 axis = Vector3.Cross( Vector3.right, f );
				if ( axis.sqrMagnitude < 1e-6f ) axis = Vector3.Cross( Vector3.up, f );
				return AngleAxis( 180f, axis.normalized );
			}
			Vector3 c = Vector3.Cross( f, t );
			float s = Mathf.Sqrt( (1f + dot) * 2f );
			float invs = 1f / s;
			return Normalize( new Quaternion( c.x * invs, c.y * invs, c.z * invs, s * 0.5f ) );
		}
		public void SetFromToRotation( Vector3 fromDirection, Vector3 toDirection ) { this = FromToRotation( fromDirection, toDirection ); }

		public static Quaternion LookRotation( Vector3 forward ) => LookRotation( forward, Vector3.up );
		public static Quaternion LookRotation( Vector3 forward, Vector3 upwards )
		{
			if ( forward.sqrMagnitude < 1e-12f )
			{
				Debug.Log( "Look rotation viewing vector is zero" );
				return identity;
			}
			Vector3 zAxis = forward.normalized;
			Vector3 xAxis = Vector3.Cross( upwards, zAxis );
			if ( xAxis.sqrMagnitude < 1e-12f )
			{
				// up collinear with forward: Unity returns a rotation that looks along forward (FromTo from the Z axis).
				return FromToRotation( Vector3.forward, zAxis );
			}
			xAxis = xAxis.normalized;
			Vector3 yAxis = Vector3.Cross( zAxis, xAxis );
			return FromBasis( xAxis, yAxis, zAxis );
		}
		public void SetLookRotation( Vector3 view ) { this = LookRotation( view ); }
		public void SetLookRotation( Vector3 view, Vector3 up ) { this = LookRotation( view, up ); }

		/// <summary>Quaternion from an orthonormal basis (columns of the rotation matrix).</summary>
		internal static Quaternion FromBasis( Vector3 xAxis, Vector3 yAxis, Vector3 zAxis )
		{
			float m00 = xAxis.x, m10 = xAxis.y, m20 = xAxis.z;
			float m01 = yAxis.x, m11 = yAxis.y, m21 = yAxis.z;
			float m02 = zAxis.x, m12 = zAxis.y, m22 = zAxis.z;
			float trace = m00 + m11 + m22;
			Quaternion q;
			if ( trace > 0f )
			{
				float s = Mathf.Sqrt( trace + 1f ) * 2f;
				q.w = 0.25f * s;
				q.x = (m21 - m12) / s;
				q.y = (m02 - m20) / s;
				q.z = (m10 - m01) / s;
			}
			else if ( m00 > m11 && m00 > m22 )
			{
				float s = Mathf.Sqrt( 1f + m00 - m11 - m22 ) * 2f;
				q.w = (m21 - m12) / s;
				q.x = 0.25f * s;
				q.y = (m01 + m10) / s;
				q.z = (m02 + m20) / s;
			}
			else if ( m11 > m22 )
			{
				float s = Mathf.Sqrt( 1f + m11 - m00 - m22 ) * 2f;
				q.w = (m02 - m20) / s;
				q.x = (m01 + m10) / s;
				q.y = 0.25f * s;
				q.z = (m12 + m21) / s;
			}
			else
			{
				float s = Mathf.Sqrt( 1f + m22 - m00 - m11 ) * 2f;
				q.w = (m10 - m01) / s;
				q.x = (m02 + m20) / s;
				q.y = (m12 + m21) / s;
				q.z = 0.25f * s;
			}
			return Normalize( q );
		}

		// ---- Interpolations ----
		public static Quaternion Lerp( Quaternion a, Quaternion b, float t ) => LerpUnclamped( a, b, Mathf.Clamp01( t ) );
		public static Quaternion LerpUnclamped( Quaternion a, Quaternion b, float t )
		{
			float sign = Dot( a, b ) < 0f ? -1f : 1f;
			Quaternion r = new Quaternion(
				a.x + (b.x * sign - a.x) * t,
				a.y + (b.y * sign - a.y) * t,
				a.z + (b.z * sign - a.z) * t,
				a.w + (b.w * sign - a.w) * t );
			return Normalize( r );
		}
		public static Quaternion Slerp( Quaternion a, Quaternion b, float t ) => SlerpUnclamped( a, b, Mathf.Clamp01( t ) );
		public static Quaternion SlerpUnclamped( Quaternion a, Quaternion b, float t )
		{
			float cosHalf = Dot( a, b );
			if ( cosHalf < 0f )
			{
				b = new Quaternion( -b.x, -b.y, -b.z, -b.w );
				cosHalf = -cosHalf;
			}
			if ( cosHalf > 0.9995f )
			{
				return Normalize( new Quaternion(
					a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t ) );
			}
			float half = (float)System.Math.Acos( cosHalf );
			float sinHalf = (float)System.Math.Sin( half );
			float ra = (float)System.Math.Sin( (1f - t) * half ) / sinHalf;
			float rb = (float)System.Math.Sin( t * half ) / sinHalf;
			return Normalize( new Quaternion( a.x * ra + b.x * rb, a.y * ra + b.y * rb, a.z * ra + b.z * rb, a.w * ra + b.w * rb ) );
		}
		public static Quaternion RotateTowards( Quaternion from, Quaternion to, float maxDegreesDelta )
		{
			float angle = Angle( from, to );
			if ( angle == 0.0f ) return to;
			return SlerpUnclamped( from, to, Mathf.Min( 1.0f, maxDegreesDelta / angle ) );
		}

		public override bool Equals( object other ) => other is Quaternion q && Equals( q );
		public bool Equals( Quaternion other ) => x.Equals( other.x ) && y.Equals( other.y ) && z.Equals( other.z ) && w.Equals( other.w );
		public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2) ^ (w.GetHashCode() >> 1);
		public override string ToString() => ToString( null, null );
		public string ToString( string format ) => ToString( format, null );
		public string ToString( string format, System.IFormatProvider formatProvider )
		{
			if ( string.IsNullOrEmpty( format ) ) format = "F5";
			if ( formatProvider == null ) formatProvider = CultureInfo.InvariantCulture.NumberFormat;
			return "(" + x.ToString( format, formatProvider ) + ", " + y.ToString( format, formatProvider ) + ", " + z.ToString( format, formatProvider ) + ", " + w.ToString( format, formatProvider ) + ")";
		}
	}
}
