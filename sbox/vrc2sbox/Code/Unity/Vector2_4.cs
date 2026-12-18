using System.Globalization;

namespace UnityEngine
{
	public struct Vector2 : System.IEquatable<Vector2>, System.IFormattable
	{
		public const float kEpsilon = 1E-05f;
		public const float kEpsilonNormalSqrt = 1E-15f;
		public float x;
		public float y;

		public Vector2( float x, float y ) { this.x = x; this.y = y; }

		public float this[int index]
		{
			get { if ( index == 0 ) return x; if ( index == 1 ) return y; throw new System.IndexOutOfRangeException( "Invalid Vector2 index!" ); }
			set { if ( index == 0 ) x = value; else if ( index == 1 ) y = value; else throw new System.IndexOutOfRangeException( "Invalid Vector2 index!" ); }
		}
		public void Set( float newX, float newY ) { x = newX; y = newY; }

		public static Vector2 zero => new Vector2( 0f, 0f );
		public static Vector2 one => new Vector2( 1f, 1f );
		public static Vector2 up => new Vector2( 0f, 1f );
		public static Vector2 down => new Vector2( 0f, -1f );
		public static Vector2 left => new Vector2( -1f, 0f );
		public static Vector2 right => new Vector2( 1f, 0f );
		public static Vector2 positiveInfinity => new Vector2( float.PositiveInfinity, float.PositiveInfinity );
		public static Vector2 negativeInfinity => new Vector2( float.NegativeInfinity, float.NegativeInfinity );

		public float magnitude => (float)System.Math.Sqrt( x * x + y * y );
		public float sqrMagnitude => x * x + y * y;
		public Vector2 normalized { get { var v = new Vector2( x, y ); v.Normalize(); return v; } }
		public void Normalize()
		{
			float mag = magnitude;
			if ( mag > kEpsilon ) this = this / mag; else this = zero;
		}

		public static float Dot( Vector2 lhs, Vector2 rhs ) => lhs.x * rhs.x + lhs.y * rhs.y;
		public static float Distance( Vector2 a, Vector2 b ) { float dx = a.x - b.x, dy = a.y - b.y; return (float)System.Math.Sqrt( dx * dx + dy * dy ); }
		public static Vector2 Lerp( Vector2 a, Vector2 b, float t ) { t = Mathf.Clamp01( t ); return new Vector2( a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t ); }
		public static Vector2 LerpUnclamped( Vector2 a, Vector2 b, float t ) => new Vector2( a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t );
		public static Vector2 MoveTowards( Vector2 current, Vector2 target, float maxDistanceDelta )
		{
			float tx = target.x - current.x, ty = target.y - current.y;
			float sq = tx * tx + ty * ty;
			if ( sq == 0 || (maxDistanceDelta >= 0 && sq <= maxDistanceDelta * maxDistanceDelta) ) return target;
			float dist = (float)System.Math.Sqrt( sq );
			return new Vector2( current.x + tx / dist * maxDistanceDelta, current.y + ty / dist * maxDistanceDelta );
		}
		public static Vector2 Scale( Vector2 a, Vector2 b ) => new Vector2( a.x * b.x, a.y * b.y );
		public void Scale( Vector2 scale ) { x *= scale.x; y *= scale.y; }
		public static Vector2 Reflect( Vector2 inDirection, Vector2 inNormal )
		{
			float factor = -2F * Dot( inNormal, inDirection );
			return new Vector2( factor * inNormal.x + inDirection.x, factor * inNormal.y + inDirection.y );
		}
		public static Vector2 Perpendicular( Vector2 inDirection ) => new Vector2( -inDirection.y, inDirection.x );
		public static float Angle( Vector2 from, Vector2 to )
		{
			float denominator = (float)System.Math.Sqrt( from.sqrMagnitude * to.sqrMagnitude );
			if ( denominator < kEpsilonNormalSqrt ) return 0F;
			float dot = Mathf.Clamp( Dot( from, to ) / denominator, -1F, 1F );
			return (float)System.Math.Acos( dot ) * Mathf.Rad2Deg;
		}
		public static float SignedAngle( Vector2 from, Vector2 to )
		{
			float unsigned = Angle( from, to );
			float sign = Mathf.Sign( from.x * to.y - from.y * to.x );
			return unsigned * sign;
		}
		public static Vector2 ClampMagnitude( Vector2 vector, float maxLength )
		{
			float sqr = vector.sqrMagnitude;
			if ( sqr > maxLength * maxLength )
			{
				float mag = (float)System.Math.Sqrt( sqr );
				return new Vector2( vector.x / mag * maxLength, vector.y / mag * maxLength );
			}
			return vector;
		}
		public static float SqrMagnitude( Vector2 a ) => a.x * a.x + a.y * a.y;
		public static Vector2 Min( Vector2 a, Vector2 b ) => new Vector2( Mathf.Min( a.x, b.x ), Mathf.Min( a.y, b.y ) );
		public static Vector2 Max( Vector2 a, Vector2 b ) => new Vector2( Mathf.Max( a.x, b.x ), Mathf.Max( a.y, b.y ) );
		public static Vector2 SmoothDamp( Vector2 current, Vector2 target, ref Vector2 currentVelocity, float smoothTime )
			=> SmoothDamp( current, target, ref currentVelocity, smoothTime, Mathf.Infinity, Time.deltaTime );
		public static Vector2 SmoothDamp( Vector2 current, Vector2 target, ref Vector2 currentVelocity, float smoothTime, float maxSpeed )
			=> SmoothDamp( current, target, ref currentVelocity, smoothTime, maxSpeed, Time.deltaTime );
		public static Vector2 SmoothDamp( Vector2 current, Vector2 target, ref Vector2 currentVelocity, float smoothTime, float maxSpeed, float deltaTime )
		{
			Vector3 v = new Vector3( currentVelocity.x, currentVelocity.y, 0f );
			Vector3 r = Vector3.SmoothDamp( new Vector3( current.x, current.y, 0f ), new Vector3( target.x, target.y, 0f ), ref v, smoothTime, maxSpeed, deltaTime );
			currentVelocity = new Vector2( v.x, v.y );
			return new Vector2( r.x, r.y );
		}

		public static Vector2 operator +( Vector2 a, Vector2 b ) => new Vector2( a.x + b.x, a.y + b.y );
		public static Vector2 operator -( Vector2 a, Vector2 b ) => new Vector2( a.x - b.x, a.y - b.y );
		public static Vector2 operator *( Vector2 a, Vector2 b ) => new Vector2( a.x * b.x, a.y * b.y );
		public static Vector2 operator /( Vector2 a, Vector2 b ) => new Vector2( a.x / b.x, a.y / b.y );
		public static Vector2 operator -( Vector2 a ) => new Vector2( -a.x, -a.y );
		public static Vector2 operator *( Vector2 a, float d ) => new Vector2( a.x * d, a.y * d );
		public static Vector2 operator *( float d, Vector2 a ) => new Vector2( a.x * d, a.y * d );
		public static Vector2 operator /( Vector2 a, float d ) => new Vector2( a.x / d, a.y / d );
		public static bool operator ==( Vector2 lhs, Vector2 rhs ) { float dx = lhs.x - rhs.x, dy = lhs.y - rhs.y; return dx * dx + dy * dy < kEpsilon * kEpsilon; }
		public static bool operator !=( Vector2 lhs, Vector2 rhs ) => !(lhs == rhs);
		public static implicit operator Vector2( Vector3 v ) => new Vector2( v.x, v.y );
		public static implicit operator Vector3( Vector2 v ) => new Vector3( v.x, v.y, 0 );

		public override bool Equals( object other ) => other is Vector2 v && Equals( v );
		public bool Equals( Vector2 other ) => x == other.x && y == other.y;
		public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2);
		public override string ToString() => ToString( null, null );
		public string ToString( string format ) => ToString( format, null );
		public string ToString( string format, System.IFormatProvider formatProvider )
		{
			if ( string.IsNullOrEmpty( format ) ) format = "F2";
			if ( formatProvider == null ) formatProvider = CultureInfo.InvariantCulture.NumberFormat;
			return "(" + x.ToString( format, formatProvider ) + ", " + y.ToString( format, formatProvider ) + ")";
		}
	}

	public struct Vector4 : System.IEquatable<Vector4>, System.IFormattable
	{
		public const float kEpsilon = 1E-05f;
		public float x, y, z, w;

		public Vector4( float x, float y, float z, float w ) { this.x = x; this.y = y; this.z = z; this.w = w; }
		public Vector4( float x, float y, float z ) { this.x = x; this.y = y; this.z = z; w = 0f; }
		public Vector4( float x, float y ) { this.x = x; this.y = y; z = 0f; w = 0f; }

		public float this[int index]
		{
			get
			{
				switch ( index ) { case 0: return x; case 1: return y; case 2: return z; case 3: return w; }
				throw new System.IndexOutOfRangeException( "Invalid Vector4 index!" );
			}
			set
			{
				switch ( index ) { case 0: x = value; break; case 1: y = value; break; case 2: z = value; break; case 3: w = value; break; default: throw new System.IndexOutOfRangeException( "Invalid Vector4 index!" ); }
			}
		}
		public void Set( float newX, float newY, float newZ, float newW ) { x = newX; y = newY; z = newZ; w = newW; }

		public static Vector4 zero => new Vector4( 0, 0, 0, 0 );
		public static Vector4 one => new Vector4( 1, 1, 1, 1 );
		public static Vector4 positiveInfinity => new Vector4( float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity );
		public static Vector4 negativeInfinity => new Vector4( float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity );

		public float magnitude => (float)System.Math.Sqrt( Dot( this, this ) );
		public float sqrMagnitude => Dot( this, this );
		public Vector4 normalized => Normalize( this );
		public void Normalize() { this = Normalize( this ); }
		public static Vector4 Normalize( Vector4 a ) { float mag = a.magnitude; return mag > kEpsilon ? a / mag : zero; }
		public static float Dot( Vector4 a, Vector4 b ) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
		public static float Distance( Vector4 a, Vector4 b ) => (a - b).magnitude;
		public static float Magnitude( Vector4 a ) => a.magnitude;
		public static float SqrMagnitude( Vector4 a ) => Dot( a, a );
		public static Vector4 Lerp( Vector4 a, Vector4 b, float t ) { t = Mathf.Clamp01( t ); return LerpUnclamped( a, b, t ); }
		public static Vector4 LerpUnclamped( Vector4 a, Vector4 b, float t ) => new Vector4( a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t );
		public static Vector4 MoveTowards( Vector4 current, Vector4 target, float maxDistanceDelta )
		{
			Vector4 d = target - current;
			float sq = d.sqrMagnitude;
			if ( sq == 0 || (maxDistanceDelta >= 0 && sq <= maxDistanceDelta * maxDistanceDelta) ) return target;
			float dist = (float)System.Math.Sqrt( sq );
			return current + d / dist * maxDistanceDelta;
		}
		public static Vector4 Scale( Vector4 a, Vector4 b ) => new Vector4( a.x * b.x, a.y * b.y, a.z * b.z, a.w * b.w );
		public void Scale( Vector4 s ) { x *= s.x; y *= s.y; z *= s.z; w *= s.w; }
		public static Vector4 Project( Vector4 a, Vector4 b ) => b * (Dot( a, b ) / Dot( b, b ));
		public static Vector4 Min( Vector4 a, Vector4 b ) => new Vector4( Mathf.Min( a.x, b.x ), Mathf.Min( a.y, b.y ), Mathf.Min( a.z, b.z ), Mathf.Min( a.w, b.w ) );
		public static Vector4 Max( Vector4 a, Vector4 b ) => new Vector4( Mathf.Max( a.x, b.x ), Mathf.Max( a.y, b.y ), Mathf.Max( a.z, b.z ), Mathf.Max( a.w, b.w ) );

		public static Vector4 operator +( Vector4 a, Vector4 b ) => new Vector4( a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w );
		public static Vector4 operator -( Vector4 a, Vector4 b ) => new Vector4( a.x - b.x, a.y - b.y, a.z - b.z, a.w - b.w );
		public static Vector4 operator -( Vector4 a ) => new Vector4( -a.x, -a.y, -a.z, -a.w );
		public static Vector4 operator *( Vector4 a, float d ) => new Vector4( a.x * d, a.y * d, a.z * d, a.w * d );
		public static Vector4 operator *( float d, Vector4 a ) => new Vector4( a.x * d, a.y * d, a.z * d, a.w * d );
		public static Vector4 operator /( Vector4 a, float d ) => new Vector4( a.x / d, a.y / d, a.z / d, a.w / d );
		public static bool operator ==( Vector4 lhs, Vector4 rhs ) => (lhs - rhs).sqrMagnitude < kEpsilon * kEpsilon;
		public static bool operator !=( Vector4 lhs, Vector4 rhs ) => !(lhs == rhs);
		public static implicit operator Vector4( Vector3 v ) => new Vector4( v.x, v.y, v.z, 0f );
		public static implicit operator Vector3( Vector4 v ) => new Vector3( v.x, v.y, v.z );
		public static implicit operator Vector4( Vector2 v ) => new Vector4( v.x, v.y, 0f, 0f );
		public static implicit operator Vector2( Vector4 v ) => new Vector2( v.x, v.y );

		public override bool Equals( object other ) => other is Vector4 v && Equals( v );
		public bool Equals( Vector4 o ) => x == o.x && y == o.y && z == o.z && w == o.w;
		public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2) ^ (w.GetHashCode() >> 1);
		public override string ToString() => ToString( null, null );
		public string ToString( string format ) => ToString( format, null );
		public string ToString( string format, System.IFormatProvider formatProvider )
		{
			if ( string.IsNullOrEmpty( format ) ) format = "F2";
			if ( formatProvider == null ) formatProvider = CultureInfo.InvariantCulture.NumberFormat;
			return "(" + x.ToString( format, formatProvider ) + ", " + y.ToString( format, formatProvider ) + ", " + z.ToString( format, formatProvider ) + ", " + w.ToString( format, formatProvider ) + ")";
		}
	}

	public struct Vector2Int : System.IEquatable<Vector2Int>
	{
		public int x, y;
		public Vector2Int( int x, int y ) { this.x = x; this.y = y; }
		public int this[int index]
		{
			get { if ( index == 0 ) return x; if ( index == 1 ) return y; throw new System.IndexOutOfRangeException(); }
			set { if ( index == 0 ) x = value; else if ( index == 1 ) y = value; else throw new System.IndexOutOfRangeException(); }
		}
		public void Set( int x, int y ) { this.x = x; this.y = y; }
		public float magnitude => (float)System.Math.Sqrt( x * x + y * y );
		public int sqrMagnitude => x * x + y * y;
		public static Vector2Int zero => new Vector2Int( 0, 0 );
		public static Vector2Int one => new Vector2Int( 1, 1 );
		public static Vector2Int up => new Vector2Int( 0, 1 );
		public static Vector2Int down => new Vector2Int( 0, -1 );
		public static Vector2Int left => new Vector2Int( -1, 0 );
		public static Vector2Int right => new Vector2Int( 1, 0 );
		public static float Distance( Vector2Int a, Vector2Int b ) => (a - b).magnitude;
		public static Vector2Int Min( Vector2Int a, Vector2Int b ) => new Vector2Int( System.Math.Min( a.x, b.x ), System.Math.Min( a.y, b.y ) );
		public static Vector2Int Max( Vector2Int a, Vector2Int b ) => new Vector2Int( System.Math.Max( a.x, b.x ), System.Math.Max( a.y, b.y ) );
		public static Vector2Int FloorToInt( Vector2 v ) => new Vector2Int( Mathf.FloorToInt( v.x ), Mathf.FloorToInt( v.y ) );
		public static Vector2Int CeilToInt( Vector2 v ) => new Vector2Int( Mathf.CeilToInt( v.x ), Mathf.CeilToInt( v.y ) );
		public static Vector2Int RoundToInt( Vector2 v ) => new Vector2Int( Mathf.RoundToInt( v.x ), Mathf.RoundToInt( v.y ) );
		public static implicit operator Vector2( Vector2Int v ) => new Vector2( v.x, v.y );
		public static explicit operator Vector3Int( Vector2Int v ) => new Vector3Int( v.x, v.y, 0 );
		public static Vector2Int operator +( Vector2Int a, Vector2Int b ) => new Vector2Int( a.x + b.x, a.y + b.y );
		public static Vector2Int operator -( Vector2Int a, Vector2Int b ) => new Vector2Int( a.x - b.x, a.y - b.y );
		public static Vector2Int operator -( Vector2Int a ) => new Vector2Int( -a.x, -a.y );
		public static Vector2Int operator *( Vector2Int a, int b ) => new Vector2Int( a.x * b, a.y * b );
		public static Vector2Int operator *( int b, Vector2Int a ) => new Vector2Int( a.x * b, a.y * b );
		public static Vector2Int operator /( Vector2Int a, int b ) => new Vector2Int( a.x / b, a.y / b );
		public static bool operator ==( Vector2Int a, Vector2Int b ) => a.x == b.x && a.y == b.y;
		public static bool operator !=( Vector2Int a, Vector2Int b ) => !(a == b);
		public override bool Equals( object o ) => o is Vector2Int v && Equals( v );
		public bool Equals( Vector2Int o ) => x == o.x && y == o.y;
		public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2);
		public override string ToString() => "(" + x + ", " + y + ")";
	}

	public struct Vector3Int : System.IEquatable<Vector3Int>
	{
		public int x, y, z;
		public Vector3Int( int x, int y, int z ) { this.x = x; this.y = y; this.z = z; }
		public Vector3Int( int x, int y ) { this.x = x; this.y = y; z = 0; }
		public int this[int index]
		{
			get { switch ( index ) { case 0: return x; case 1: return y; case 2: return z; } throw new System.IndexOutOfRangeException(); }
			set { switch ( index ) { case 0: x = value; break; case 1: y = value; break; case 2: z = value; break; default: throw new System.IndexOutOfRangeException(); } }
		}
		public void Set( int x, int y, int z ) { this.x = x; this.y = y; this.z = z; }
		public float magnitude => (float)System.Math.Sqrt( x * x + y * y + z * z );
		public int sqrMagnitude => x * x + y * y + z * z;
		public static Vector3Int zero => new Vector3Int( 0, 0, 0 );
		public static Vector3Int one => new Vector3Int( 1, 1, 1 );
		public static Vector3Int up => new Vector3Int( 0, 1, 0 );
		public static Vector3Int down => new Vector3Int( 0, -1, 0 );
		public static Vector3Int left => new Vector3Int( -1, 0, 0 );
		public static Vector3Int right => new Vector3Int( 1, 0, 0 );
		public static Vector3Int forward => new Vector3Int( 0, 0, 1 );
		public static Vector3Int back => new Vector3Int( 0, 0, -1 );
		public static float Distance( Vector3Int a, Vector3Int b ) => (a - b).magnitude;
		public static Vector3Int FloorToInt( Vector3 v ) => new Vector3Int( Mathf.FloorToInt( v.x ), Mathf.FloorToInt( v.y ), Mathf.FloorToInt( v.z ) );
		public static Vector3Int CeilToInt( Vector3 v ) => new Vector3Int( Mathf.CeilToInt( v.x ), Mathf.CeilToInt( v.y ), Mathf.CeilToInt( v.z ) );
		public static Vector3Int RoundToInt( Vector3 v ) => new Vector3Int( Mathf.RoundToInt( v.x ), Mathf.RoundToInt( v.y ), Mathf.RoundToInt( v.z ) );
		public static implicit operator Vector3( Vector3Int v ) => new Vector3( v.x, v.y, v.z );
		public static explicit operator Vector2Int( Vector3Int v ) => new Vector2Int( v.x, v.y );
		public static Vector3Int operator +( Vector3Int a, Vector3Int b ) => new Vector3Int( a.x + b.x, a.y + b.y, a.z + b.z );
		public static Vector3Int operator -( Vector3Int a, Vector3Int b ) => new Vector3Int( a.x - b.x, a.y - b.y, a.z - b.z );
		public static Vector3Int operator -( Vector3Int a ) => new Vector3Int( -a.x, -a.y, -a.z );
		public static Vector3Int operator *( Vector3Int a, int b ) => new Vector3Int( a.x * b, a.y * b, a.z * b );
		public static Vector3Int operator *( int b, Vector3Int a ) => new Vector3Int( a.x * b, a.y * b, a.z * b );
		public static Vector3Int operator /( Vector3Int a, int b ) => new Vector3Int( a.x / b, a.y / b, a.z / b );
		public static bool operator ==( Vector3Int a, Vector3Int b ) => a.x == b.x && a.y == b.y && a.z == b.z;
		public static bool operator !=( Vector3Int a, Vector3Int b ) => !(a == b);
		public override bool Equals( object o ) => o is Vector3Int v && Equals( v );
		public bool Equals( Vector3Int o ) => x == o.x && y == o.y && z == o.z;
		public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 4) ^ (y.GetHashCode() >> 28) ^ (z.GetHashCode() >> 4) ^ (z.GetHashCode() << 28);
		public override string ToString() => "(" + x + ", " + y + ", " + z + ")";
	}
}
