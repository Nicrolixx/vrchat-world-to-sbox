using System.Globalization;

namespace UnityEngine
{
	public struct Vector3 : System.IEquatable<Vector3>, System.IFormattable
	{
		public const float kEpsilon = 1E-05f;
		public const float kEpsilonNormalSqrt = 1E-15f;

		public float x;
		public float y;
		public float z;

		public Vector3( float x, float y, float z ) { this.x = x; this.y = y; this.z = z; }
		public Vector3( float x, float y ) { this.x = x; this.y = y; z = 0f; }

		public float this[int index]
		{
			get
			{
				switch ( index )
				{
					case 0: return x;
					case 1: return y;
					case 2: return z;
					default: throw new System.IndexOutOfRangeException( "Invalid Vector3 index!" );
				}
			}
			set
			{
				switch ( index )
				{
					case 0: x = value; break;
					case 1: y = value; break;
					case 2: z = value; break;
					default: throw new System.IndexOutOfRangeException( "Invalid Vector3 index!" );
				}
			}
		}

		public void Set( float newX, float newY, float newZ ) { x = newX; y = newY; z = newZ; }

		public static Vector3 zero => new Vector3( 0f, 0f, 0f );
		public static Vector3 one => new Vector3( 1f, 1f, 1f );
		public static Vector3 up => new Vector3( 0f, 1f, 0f );
		public static Vector3 down => new Vector3( 0f, -1f, 0f );
		public static Vector3 left => new Vector3( -1f, 0f, 0f );
		public static Vector3 right => new Vector3( 1f, 0f, 0f );
		public static Vector3 forward => new Vector3( 0f, 0f, 1f );
		public static Vector3 back => new Vector3( 0f, 0f, -1f );
		public static Vector3 positiveInfinity => new Vector3( float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity );
		public static Vector3 negativeInfinity => new Vector3( float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity );

		public float magnitude => (float)System.Math.Sqrt( x * x + y * y + z * z );
		public float sqrMagnitude => x * x + y * y + z * z;
		public Vector3 normalized => Normalize( this );
		public void Normalize()
		{
			float mag = Magnitude( this );
			if ( mag > kEpsilon ) this = this / mag;
			else this = zero;
		}

		public static Vector3 Normalize( Vector3 value )
		{
			float mag = Magnitude( value );
			if ( mag > kEpsilon ) return value / mag;
			return zero;
		}
		public static float Magnitude( Vector3 v ) => (float)System.Math.Sqrt( v.x * v.x + v.y * v.y + v.z * v.z );
		public static float SqrMagnitude( Vector3 v ) => v.x * v.x + v.y * v.y + v.z * v.z;

		public static float Dot( Vector3 lhs, Vector3 rhs ) => lhs.x * rhs.x + lhs.y * rhs.y + lhs.z * rhs.z;
		public static Vector3 Cross( Vector3 lhs, Vector3 rhs ) => new Vector3(
			lhs.y * rhs.z - lhs.z * rhs.y,
			lhs.z * rhs.x - lhs.x * rhs.z,
			lhs.x * rhs.y - lhs.y * rhs.x );

		public static float Distance( Vector3 a, Vector3 b )
		{
			float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
			return (float)System.Math.Sqrt( dx * dx + dy * dy + dz * dz );
		}

		public static Vector3 Lerp( Vector3 a, Vector3 b, float t )
		{
			t = Mathf.Clamp01( t );
			return new Vector3( a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t );
		}
		public static Vector3 LerpUnclamped( Vector3 a, Vector3 b, float t )
			=> new Vector3( a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t );

		public static Vector3 MoveTowards( Vector3 current, Vector3 target, float maxDistanceDelta )
		{
			float tx = target.x - current.x, ty = target.y - current.y, tz = target.z - current.z;
			float sq = tx * tx + ty * ty + tz * tz;
			if ( sq == 0 || (maxDistanceDelta >= 0 && sq <= maxDistanceDelta * maxDistanceDelta) ) return target;
			float dist = (float)System.Math.Sqrt( sq );
			return new Vector3( current.x + tx / dist * maxDistanceDelta, current.y + ty / dist * maxDistanceDelta, current.z + tz / dist * maxDistanceDelta );
		}

		public static Vector3 SmoothDamp( Vector3 current, Vector3 target, ref Vector3 currentVelocity, float smoothTime, float maxSpeed )
			=> SmoothDamp( current, target, ref currentVelocity, smoothTime, maxSpeed, Time.deltaTime );
		public static Vector3 SmoothDamp( Vector3 current, Vector3 target, ref Vector3 currentVelocity, float smoothTime )
			=> SmoothDamp( current, target, ref currentVelocity, smoothTime, Mathf.Infinity, Time.deltaTime );
		public static Vector3 SmoothDamp( Vector3 current, Vector3 target, ref Vector3 currentVelocity, float smoothTime, float maxSpeed, float deltaTime )
		{
			smoothTime = Mathf.Max( 0.0001F, smoothTime );
			float omega = 2F / smoothTime;
			float x = omega * deltaTime;
			float exp = 1F / (1F + x + 0.48F * x * x + 0.235F * x * x * x);
			float changeX = current.x - target.x;
			float changeY = current.y - target.y;
			float changeZ = current.z - target.z;
			Vector3 originalTo = target;
			float maxChange = maxSpeed * smoothTime;
			float maxChangeSq = maxChange * maxChange;
			float sqrmag = changeX * changeX + changeY * changeY + changeZ * changeZ;
			if ( sqrmag > maxChangeSq )
			{
				float mag = (float)System.Math.Sqrt( sqrmag );
				changeX = changeX / mag * maxChange;
				changeY = changeY / mag * maxChange;
				changeZ = changeZ / mag * maxChange;
			}
			target.x = current.x - changeX;
			target.y = current.y - changeY;
			target.z = current.z - changeZ;
			float tempX = (currentVelocity.x + omega * changeX) * deltaTime;
			float tempY = (currentVelocity.y + omega * changeY) * deltaTime;
			float tempZ = (currentVelocity.z + omega * changeZ) * deltaTime;
			currentVelocity.x = (currentVelocity.x - omega * tempX) * exp;
			currentVelocity.y = (currentVelocity.y - omega * tempY) * exp;
			currentVelocity.z = (currentVelocity.z - omega * tempZ) * exp;
			float outputX = target.x + (changeX + tempX) * exp;
			float outputY = target.y + (changeY + tempY) * exp;
			float outputZ = target.z + (changeZ + tempZ) * exp;
			float origMinusCurrentX = originalTo.x - current.x;
			float origMinusCurrentY = originalTo.y - current.y;
			float origMinusCurrentZ = originalTo.z - current.z;
			float outMinusOrigX = outputX - originalTo.x;
			float outMinusOrigY = outputY - originalTo.y;
			float outMinusOrigZ = outputZ - originalTo.z;
			if ( origMinusCurrentX * outMinusOrigX + origMinusCurrentY * outMinusOrigY + origMinusCurrentZ * outMinusOrigZ > 0 )
			{
				outputX = originalTo.x;
				outputY = originalTo.y;
				outputZ = originalTo.z;
				currentVelocity.x = (outputX - originalTo.x) / deltaTime;
				currentVelocity.y = (outputY - originalTo.y) / deltaTime;
				currentVelocity.z = (outputZ - originalTo.z) / deltaTime;
			}
			return new Vector3( outputX, outputY, outputZ );
		}

		public static Vector3 Scale( Vector3 a, Vector3 b ) => new Vector3( a.x * b.x, a.y * b.y, a.z * b.z );
		public void Scale( Vector3 scale ) { x *= scale.x; y *= scale.y; z *= scale.z; }

		public static Vector3 Reflect( Vector3 inDirection, Vector3 inNormal )
		{
			float factor = -2F * Dot( inNormal, inDirection );
			return new Vector3( factor * inNormal.x + inDirection.x, factor * inNormal.y + inDirection.y, factor * inNormal.z + inDirection.z );
		}

		public static Vector3 Project( Vector3 vector, Vector3 onNormal )
		{
			float sqrMag = Dot( onNormal, onNormal );
			if ( sqrMag < Mathf.Epsilon ) return zero;
			float dot = Dot( vector, onNormal );
			return new Vector3( onNormal.x * dot / sqrMag, onNormal.y * dot / sqrMag, onNormal.z * dot / sqrMag );
		}
		public static Vector3 ProjectOnPlane( Vector3 vector, Vector3 planeNormal )
		{
			float sqrMag = Dot( planeNormal, planeNormal );
			if ( sqrMag < Mathf.Epsilon ) return vector;
			float dot = Dot( vector, planeNormal );
			return new Vector3( vector.x - planeNormal.x * dot / sqrMag, vector.y - planeNormal.y * dot / sqrMag, vector.z - planeNormal.z * dot / sqrMag );
		}

		public static float Angle( Vector3 from, Vector3 to )
		{
			float denominator = (float)System.Math.Sqrt( from.sqrMagnitude * to.sqrMagnitude );
			if ( denominator < kEpsilonNormalSqrt ) return 0F;
			float dot = Mathf.Clamp( Dot( from, to ) / denominator, -1F, 1F );
			return ((float)System.Math.Acos( dot )) * Mathf.Rad2Deg;
		}
		public static float SignedAngle( Vector3 from, Vector3 to, Vector3 axis )
		{
			float unsignedAngle = Angle( from, to );
			float crossX = from.y * to.z - from.z * to.y;
			float crossY = from.z * to.x - from.x * to.z;
			float crossZ = from.x * to.y - from.y * to.x;
			float sign = Mathf.Sign( axis.x * crossX + axis.y * crossY + axis.z * crossZ );
			return unsignedAngle * sign;
		}

		public static Vector3 ClampMagnitude( Vector3 vector, float maxLength )
		{
			float sqrmag = vector.sqrMagnitude;
			if ( sqrmag > maxLength * maxLength )
			{
				float mag = (float)System.Math.Sqrt( sqrmag );
				return new Vector3( vector.x / mag * maxLength, vector.y / mag * maxLength, vector.z / mag * maxLength );
			}
			return vector;
		}

		public static Vector3 Min( Vector3 lhs, Vector3 rhs ) => new Vector3( Mathf.Min( lhs.x, rhs.x ), Mathf.Min( lhs.y, rhs.y ), Mathf.Min( lhs.z, rhs.z ) );
		public static Vector3 Max( Vector3 lhs, Vector3 rhs ) => new Vector3( Mathf.Max( lhs.x, rhs.x ), Mathf.Max( lhs.y, rhs.y ), Mathf.Max( lhs.z, rhs.z ) );

		// Slerp of directions (equivalent to Unity's native implementation: interpolates angle and magnitude).
		public static Vector3 Slerp( Vector3 a, Vector3 b, float t ) => SlerpUnclamped( a, b, Mathf.Clamp01( t ) );
		public static Vector3 SlerpUnclamped( Vector3 a, Vector3 b, float t )
		{
			float magA = a.magnitude, magB = b.magnitude;
			if ( magA < kEpsilon || magB < kEpsilon ) return LerpUnclamped( a, b, t );
			Vector3 na = a / magA, nb = b / magB;
			float dot = Mathf.Clamp( Dot( na, nb ), -1f, 1f );
			float mag = Mathf.LerpUnclamped( magA, magB, t );
			if ( dot > 1f - kEpsilon ) return LerpUnclamped( a, b, t );
			Vector3 axis;
			if ( dot < -1f + kEpsilon )
			{
				axis = Cross( na, Vector3.right );
				if ( axis.sqrMagnitude < kEpsilon ) axis = Cross( na, Vector3.up );
				axis = axis.normalized;
			}
			else axis = Cross( na, nb ).normalized;
			float angle = (float)System.Math.Acos( dot ) * t;
			Vector3 dir = Quaternion.AngleAxis( angle * Mathf.Rad2Deg, axis ) * na;
			return dir * mag;
		}

		public static Vector3 RotateTowards( Vector3 current, Vector3 target, float maxRadiansDelta, float maxMagnitudeDelta )
		{
			float magC = current.magnitude, magT = target.magnitude;
			if ( magC > kEpsilon && magT > kEpsilon )
			{
				Vector3 nc = current / magC, nt = target / magT;
				float dot = Mathf.Clamp( Dot( nc, nt ), -1f, 1f );
				float angle = (float)System.Math.Acos( dot );
				float newMag = Mathf.MoveTowards( magC, magT, maxMagnitudeDelta );
				if ( angle <= maxRadiansDelta || angle < 1e-6f ) return nt * newMag;
				Vector3 axis = Cross( nc, nt );
				if ( axis.sqrMagnitude < 1e-12f )
				{
					axis = Cross( nc, Vector3.right );
					if ( axis.sqrMagnitude < 1e-12f ) axis = Cross( nc, Vector3.up );
				}
				axis = axis.normalized;
				Vector3 dir = Quaternion.AngleAxis( maxRadiansDelta * Mathf.Rad2Deg, axis ) * nc;
				return dir * newMag;
			}
			return MoveTowards( current, target, maxMagnitudeDelta );
		}

		public static void OrthoNormalize( ref Vector3 normal, ref Vector3 tangent )
		{
			normal = Normalize( normal );
			if ( normal == zero ) normal = Vector3.right;
			tangent = ProjectOnPlane( tangent, normal );
			if ( tangent.sqrMagnitude < kEpsilon * kEpsilon )
			{
				tangent = Cross( normal, Vector3.up );
				if ( tangent.sqrMagnitude < kEpsilon * kEpsilon ) tangent = Cross( normal, Vector3.right );
			}
			tangent = Normalize( tangent );
		}
		public static void OrthoNormalize( ref Vector3 normal, ref Vector3 tangent, ref Vector3 binormal )
		{
			OrthoNormalize( ref normal, ref tangent );
			binormal = binormal - Project( binormal, normal ) - Project( binormal, tangent );
			if ( binormal.sqrMagnitude < kEpsilon * kEpsilon ) binormal = Cross( normal, tangent );
			binormal = Normalize( binormal );
		}

		public static Vector3 operator +( Vector3 a, Vector3 b ) => new Vector3( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new Vector3( a.x - b.x, a.y - b.y, a.z - b.z );
		public static Vector3 operator -( Vector3 a ) => new Vector3( -a.x, -a.y, -a.z );
		public static Vector3 operator *( Vector3 a, float d ) => new Vector3( a.x * d, a.y * d, a.z * d );
		public static Vector3 operator *( float d, Vector3 a ) => new Vector3( a.x * d, a.y * d, a.z * d );
		public static Vector3 operator /( Vector3 a, float d ) => new Vector3( a.x / d, a.y / d, a.z / d );

		public static bool operator ==( Vector3 lhs, Vector3 rhs )
		{
			float dx = lhs.x - rhs.x, dy = lhs.y - rhs.y, dz = lhs.z - rhs.z;
			return dx * dx + dy * dy + dz * dz < kEpsilon * kEpsilon;
		}
		public static bool operator !=( Vector3 lhs, Vector3 rhs ) => !(lhs == rhs);

		public override bool Equals( object other ) => other is Vector3 v && Equals( v );
		public bool Equals( Vector3 other ) => x == other.x && y == other.y && z == other.z;
		public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2);

		public override string ToString() => ToString( null, null );
		public string ToString( string format ) => ToString( format, null );
		public string ToString( string format, System.IFormatProvider formatProvider )
		{
			if ( string.IsNullOrEmpty( format ) ) format = "F2";
			if ( formatProvider == null ) formatProvider = CultureInfo.InvariantCulture.NumberFormat;
			return "(" + x.ToString( format, formatProvider ) + ", " + y.ToString( format, formatProvider ) + ", " + z.ToString( format, formatProvider ) + ")";
		}
	}
}
