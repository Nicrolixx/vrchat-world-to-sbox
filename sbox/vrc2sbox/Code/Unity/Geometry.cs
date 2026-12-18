namespace UnityEngine
{
	public struct Ray
	{
		Vector3 m_Origin;
		Vector3 m_Direction;
		public Ray( Vector3 origin, Vector3 direction ) { m_Origin = origin; m_Direction = direction.normalized; }
		public Vector3 origin { get => m_Origin; set => m_Origin = value; }
		public Vector3 direction { get => m_Direction; set => m_Direction = value.normalized; }
		public Vector3 GetPoint( float distance ) => m_Origin + m_Direction * distance;
		public override string ToString() => "Origin: " + m_Origin + ", Dir: " + m_Direction;
	}

	public struct Bounds : System.IEquatable<Bounds>
	{
		Vector3 m_Center;
		Vector3 m_Extents;
		public Bounds( Vector3 center, Vector3 size ) { m_Center = center; m_Extents = size * 0.5f; }

		public Vector3 center { get => m_Center; set => m_Center = value; }
		public Vector3 size { get => m_Extents * 2f; set => m_Extents = value * 0.5f; }
		public Vector3 extents { get => m_Extents; set => m_Extents = value; }
		public Vector3 min { get => m_Center - m_Extents; set => SetMinMax( value, max ); }
		public Vector3 max { get => m_Center + m_Extents; set => SetMinMax( min, value ); }

		public void SetMinMax( Vector3 min, Vector3 max ) { m_Extents = (max - min) * 0.5f; m_Center = min + m_Extents; }
		public void Encapsulate( Vector3 point ) => SetMinMax( Vector3.Min( min, point ), Vector3.Max( max, point ) );
		public void Encapsulate( Bounds bounds ) { Encapsulate( bounds.center - bounds.extents ); Encapsulate( bounds.center + bounds.extents ); }
		public void Expand( float amount ) { amount *= 0.5f; m_Extents += new Vector3( amount, amount, amount ); }
		public void Expand( Vector3 amount ) { m_Extents += amount * 0.5f; }
		public bool Intersects( Bounds bounds )
		{
			Vector3 mn = min, mx = max, bmn = bounds.min, bmx = bounds.max;
			return mn.x <= bmx.x && mx.x >= bmn.x && mn.y <= bmx.y && mx.y >= bmn.y && mn.z <= bmx.z && mx.z >= bmn.z;
		}
		public bool Contains( Vector3 point )
		{
			Vector3 mn = min, mx = max;
			return point.x >= mn.x && point.x <= mx.x && point.y >= mn.y && point.y <= mx.y && point.z >= mn.z && point.z <= mx.z;
		}
		public Vector3 ClosestPoint( Vector3 point ) => Vector3.Min( Vector3.Max( point, min ), max );
		public float SqrDistance( Vector3 point ) => (ClosestPoint( point ) - point).sqrMagnitude;
		public bool IntersectRay( Ray ray ) => IntersectRay( ray, out _ );
		public bool IntersectRay( Ray ray, out float distance )
		{
			Vector3 mn = min, mx = max;
			float tmin = float.NegativeInfinity, tmax = float.PositiveInfinity;
			for ( int i = 0; i < 3; i++ )
			{
				float o = ray.origin[i], d = ray.direction[i];
				if ( Mathf.Abs( d ) < 1e-8f )
				{
					if ( o < mn[i] || o > mx[i] ) { distance = 0; return false; }
					continue;
				}
				float t1 = (mn[i] - o) / d, t2 = (mx[i] - o) / d;
				if ( t1 > t2 ) { float tmp = t1; t1 = t2; t2 = tmp; }
				if ( t1 > tmin ) tmin = t1;
				if ( t2 < tmax ) tmax = t2;
				if ( tmin > tmax ) { distance = 0; return false; }
			}
			if ( tmax < 0 ) { distance = 0; return false; }
			distance = tmin < 0 ? 0 : tmin;
			return true;
		}

		public static bool operator ==( Bounds lhs, Bounds rhs ) => lhs.center == rhs.center && lhs.extents == rhs.extents;
		public static bool operator !=( Bounds lhs, Bounds rhs ) => !(lhs == rhs);
		public override bool Equals( object other ) => other is Bounds b && Equals( b );
		public bool Equals( Bounds other ) => m_Center.Equals( other.m_Center ) && m_Extents.Equals( other.m_Extents );
		public override int GetHashCode() => m_Center.GetHashCode() ^ (m_Extents.GetHashCode() << 2);
		public override string ToString() => "Center: " + m_Center + ", Extents: " + m_Extents;
	}

	public struct Plane
	{
		Vector3 m_Normal;
		float m_Distance;
		public Plane( Vector3 inNormal, Vector3 inPoint ) { m_Normal = inNormal.normalized; m_Distance = -Vector3.Dot( m_Normal, inPoint ); }
		public Plane( Vector3 inNormal, float d ) { m_Normal = inNormal.normalized; m_Distance = d; }
		public Plane( Vector3 a, Vector3 b, Vector3 c ) { m_Normal = Vector3.Normalize( Vector3.Cross( b - a, c - a ) ); m_Distance = -Vector3.Dot( m_Normal, a ); }
		public Vector3 normal { get => m_Normal; set => m_Normal = value; }
		public float distance { get => m_Distance; set => m_Distance = value; }
		public Plane flipped => new Plane( -m_Normal, -m_Distance );
		public void SetNormalAndPosition( Vector3 inNormal, Vector3 inPoint ) { m_Normal = inNormal.normalized; m_Distance = -Vector3.Dot( m_Normal, inPoint ); }
		public void Flip() { m_Normal = -m_Normal; m_Distance = -m_Distance; }
		public float GetDistanceToPoint( Vector3 point ) => Vector3.Dot( m_Normal, point ) + m_Distance;
		public bool GetSide( Vector3 point ) => Vector3.Dot( m_Normal, point ) + m_Distance > 0.0F;
		public bool SameSide( Vector3 a, Vector3 b ) { float da = GetDistanceToPoint( a ), db = GetDistanceToPoint( b ); return (da > 0 && db > 0) || (da <= 0 && db <= 0); }
		public Vector3 ClosestPointOnPlane( Vector3 point ) => point - m_Normal * GetDistanceToPoint( point );
		public bool Raycast( Ray ray, out float enter )
		{
			float vdot = Vector3.Dot( ray.direction, m_Normal );
			float ndot = -Vector3.Dot( ray.origin, m_Normal ) - m_Distance;
			if ( Mathf.Approximately( vdot, 0.0f ) ) { enter = 0.0F; return false; }
			enter = ndot / vdot;
			return enter > 0.0F;
		}
	}

	public struct Rect : System.IEquatable<Rect>
	{
		float m_XMin, m_YMin, m_Width, m_Height;
		public Rect( float x, float y, float width, float height ) { m_XMin = x; m_YMin = y; m_Width = width; m_Height = height; }
		public Rect( Vector2 position, Vector2 size ) { m_XMin = position.x; m_YMin = position.y; m_Width = size.x; m_Height = size.y; }
		public static Rect zero => new Rect( 0, 0, 0, 0 );
		public float x { get => m_XMin; set => m_XMin = value; }
		public float y { get => m_YMin; set => m_YMin = value; }
		public float width { get => m_Width; set => m_Width = value; }
		public float height { get => m_Height; set => m_Height = value; }
		public Vector2 position { get => new Vector2( m_XMin, m_YMin ); set { m_XMin = value.x; m_YMin = value.y; } }
		public Vector2 size { get => new Vector2( m_Width, m_Height ); set { m_Width = value.x; m_Height = value.y; } }
		public Vector2 center { get => new Vector2( x + m_Width / 2f, y + m_Height / 2f ); set { m_XMin = value.x - m_Width / 2f; m_YMin = value.y - m_Height / 2f; } }
		public float xMin { get => m_XMin; set { float old = xMax; m_XMin = value; m_Width = old - m_XMin; } }
		public float yMin { get => m_YMin; set { float old = yMax; m_YMin = value; m_Height = old - m_YMin; } }
		public float xMax { get => m_Width + m_XMin; set => m_Width = value - m_XMin; }
		public float yMax { get => m_Height + m_YMin; set => m_Height = value - m_YMin; }
		public Vector2 min { get => new Vector2( xMin, yMin ); set { xMin = value.x; yMin = value.y; } }
		public Vector2 max { get => new Vector2( xMax, yMax ); set { xMax = value.x; yMax = value.y; } }
		public bool Contains( Vector2 point ) => point.x >= xMin && point.x < xMax && point.y >= yMin && point.y < yMax;
		public bool Contains( Vector3 point ) => point.x >= xMin && point.x < xMax && point.y >= yMin && point.y < yMax;
		public bool Overlaps( Rect other ) => other.xMax > xMin && other.xMin < xMax && other.yMax > yMin && other.yMin < yMax;
		public static bool operator ==( Rect a, Rect b ) => a.x == b.x && a.y == b.y && a.width == b.width && a.height == b.height;
		public static bool operator !=( Rect a, Rect b ) => !(a == b);
		public override bool Equals( object o ) => o is Rect r && Equals( r );
		public bool Equals( Rect o ) => this == o;
		public override int GetHashCode() => x.GetHashCode() ^ (width.GetHashCode() << 2) ^ (y.GetHashCode() >> 2) ^ (height.GetHashCode() >> 1);
		public override string ToString() => "(x:" + x.ToString( "F2" ) + ", y:" + y.ToString( "F2" ) + ", width:" + width.ToString( "F2" ) + ", height:" + height.ToString( "F2" ) + ")";
	}

	/// <summary>Column-major 4x4 matrix like Unity (m[row][column] = mRC).</summary>
	public struct Matrix4x4 : System.IEquatable<Matrix4x4>
	{
		public float m00, m10, m20, m30;
		public float m01, m11, m21, m31;
		public float m02, m12, m22, m32;
		public float m03, m13, m23, m33;

		public Matrix4x4( Vector4 column0, Vector4 column1, Vector4 column2, Vector4 column3 )
		{
			m00 = column0.x; m01 = column1.x; m02 = column2.x; m03 = column3.x;
			m10 = column0.y; m11 = column1.y; m12 = column2.y; m13 = column3.y;
			m20 = column0.z; m21 = column1.z; m22 = column2.z; m23 = column3.z;
			m30 = column0.w; m31 = column1.w; m32 = column2.w; m33 = column3.w;
		}

		public float this[int row, int column]
		{
			get => this[row + column * 4];
			set => this[row + column * 4] = value;
		}
		public float this[int index]
		{
			get
			{
				switch ( index )
				{
					case 0: return m00; case 1: return m10; case 2: return m20; case 3: return m30;
					case 4: return m01; case 5: return m11; case 6: return m21; case 7: return m31;
					case 8: return m02; case 9: return m12; case 10: return m22; case 11: return m32;
					case 12: return m03; case 13: return m13; case 14: return m23; case 15: return m33;
				}
				throw new System.IndexOutOfRangeException( "Invalid matrix index!" );
			}
			set
			{
				switch ( index )
				{
					case 0: m00 = value; break; case 1: m10 = value; break; case 2: m20 = value; break; case 3: m30 = value; break;
					case 4: m01 = value; break; case 5: m11 = value; break; case 6: m21 = value; break; case 7: m31 = value; break;
					case 8: m02 = value; break; case 9: m12 = value; break; case 10: m22 = value; break; case 11: m32 = value; break;
					case 12: m03 = value; break; case 13: m13 = value; break; case 14: m23 = value; break; case 15: m33 = value; break;
					default: throw new System.IndexOutOfRangeException( "Invalid matrix index!" );
				}
			}
		}

		public static Matrix4x4 zero => new Matrix4x4();
		public static Matrix4x4 identity
		{
			get { var m = new Matrix4x4(); m.m00 = 1; m.m11 = 1; m.m22 = 1; m.m33 = 1; return m; }
		}

		public Vector4 GetColumn( int index ) => new Vector4( this[0, index], this[1, index], this[2, index], this[3, index] );
		public Vector4 GetRow( int index ) => new Vector4( this[index, 0], this[index, 1], this[index, 2], this[index, 3] );
		public void SetColumn( int index, Vector4 c ) { this[0, index] = c.x; this[1, index] = c.y; this[2, index] = c.z; this[3, index] = c.w; }
		public void SetRow( int index, Vector4 r ) { this[index, 0] = r.x; this[index, 1] = r.y; this[index, 2] = r.z; this[index, 3] = r.w; }

		public static Matrix4x4 operator *( Matrix4x4 lhs, Matrix4x4 rhs )
		{
			Matrix4x4 res = new Matrix4x4();
			for ( int r = 0; r < 4; r++ )
				for ( int c = 0; c < 4; c++ )
				{
					float s = 0;
					for ( int k = 0; k < 4; k++ ) s += lhs[r, k] * rhs[k, c];
					res[r, c] = s;
				}
			return res;
		}
		public static Vector4 operator *( Matrix4x4 lhs, Vector4 v ) => new Vector4(
			lhs.m00 * v.x + lhs.m01 * v.y + lhs.m02 * v.z + lhs.m03 * v.w,
			lhs.m10 * v.x + lhs.m11 * v.y + lhs.m12 * v.z + lhs.m13 * v.w,
			lhs.m20 * v.x + lhs.m21 * v.y + lhs.m22 * v.z + lhs.m23 * v.w,
			lhs.m30 * v.x + lhs.m31 * v.y + lhs.m32 * v.z + lhs.m33 * v.w );

		public Vector3 MultiplyPoint( Vector3 point )
		{
			Vector3 res;
			float w;
			res.x = m00 * point.x + m01 * point.y + m02 * point.z + m03;
			res.y = m10 * point.x + m11 * point.y + m12 * point.z + m13;
			res.z = m20 * point.x + m21 * point.y + m22 * point.z + m23;
			w = m30 * point.x + m31 * point.y + m32 * point.z + m33;
			w = 1F / w;
			res.x *= w; res.y *= w; res.z *= w;
			return res;
		}
		public Vector3 MultiplyPoint3x4( Vector3 point ) => new Vector3(
			m00 * point.x + m01 * point.y + m02 * point.z + m03,
			m10 * point.x + m11 * point.y + m12 * point.z + m13,
			m20 * point.x + m21 * point.y + m22 * point.z + m23 );
		public Vector3 MultiplyVector( Vector3 v ) => new Vector3(
			m00 * v.x + m01 * v.y + m02 * v.z,
			m10 * v.x + m11 * v.y + m12 * v.z,
			m20 * v.x + m21 * v.y + m22 * v.z );

		public static Matrix4x4 Translate( Vector3 v ) { var m = identity; m.m03 = v.x; m.m13 = v.y; m.m23 = v.z; return m; }
		public static Matrix4x4 Scale( Vector3 v ) { var m = identity; m.m00 = v.x; m.m11 = v.y; m.m22 = v.z; return m; }
		public static Matrix4x4 Rotate( Quaternion q )
		{
			float x = q.x * 2.0F, y = q.y * 2.0F, z = q.z * 2.0F;
			float xx = q.x * x, yy = q.y * y, zz = q.z * z;
			float xy = q.x * y, xz = q.x * z, yz = q.y * z;
			float wx = q.w * x, wy = q.w * y, wz = q.w * z;
			Matrix4x4 m = new Matrix4x4();
			m.m00 = 1.0f - (yy + zz); m.m10 = xy + wz; m.m20 = xz - wy; m.m30 = 0.0F;
			m.m01 = xy - wz; m.m11 = 1.0f - (xx + zz); m.m21 = yz + wx; m.m31 = 0.0F;
			m.m02 = xz + wy; m.m12 = yz - wx; m.m22 = 1.0f - (xx + yy); m.m32 = 0.0F;
			m.m03 = 0.0F; m.m13 = 0.0F; m.m23 = 0.0F; m.m33 = 1.0F;
			return m;
		}
		public static Matrix4x4 TRS( Vector3 pos, Quaternion q, Vector3 s ) => Translate( pos ) * Rotate( q ) * Scale( s );
		public void SetTRS( Vector3 pos, Quaternion q, Vector3 s ) { this = TRS( pos, q, s ); }

		public Vector3 lossyScale => new Vector3( GetColumn( 0 ).magnitude, GetColumn( 1 ).magnitude, GetColumn( 2 ).magnitude );
		public Quaternion rotation
		{
			get
			{
				Vector3 c0 = ((Vector3)GetColumn( 0 )).normalized, c1 = ((Vector3)GetColumn( 1 )).normalized, c2 = ((Vector3)GetColumn( 2 )).normalized;
				return Quaternion.FromBasis( c0, c1, c2 );
			}
		}
		public bool isIdentity => this == identity;
		public Matrix4x4 transpose
		{
			get
			{
				Matrix4x4 r = new Matrix4x4();
				for ( int i = 0; i < 4; i++ ) for ( int j = 0; j < 4; j++ ) r[i, j] = this[j, i];
				return r;
			}
		}
		public float determinant => Determinant( this );
		public static float Determinant( Matrix4x4 m )
		{
			float[] a = new float[16];
			for ( int i = 0; i < 16; i++ ) a[i] = m[i % 4, i / 4];
			return Det4( a );
		}
		static float Det4( float[] a )
		{
			// a[row*4+col]
			float s0 = a[0] * a[5] - a[4] * a[1];
			float s1 = a[0] * a[6] - a[4] * a[2];
			float s2 = a[0] * a[7] - a[4] * a[3];
			float s3 = a[1] * a[6] - a[5] * a[2];
			float s4 = a[1] * a[7] - a[5] * a[3];
			float s5 = a[2] * a[7] - a[6] * a[3];
			float c5 = a[10] * a[15] - a[14] * a[11];
			float c4 = a[9] * a[15] - a[13] * a[11];
			float c3 = a[9] * a[14] - a[13] * a[10];
			float c2 = a[8] * a[15] - a[12] * a[11];
			float c1 = a[8] * a[14] - a[12] * a[10];
			float c0 = a[8] * a[13] - a[12] * a[9];
			return s0 * c5 - s1 * c4 + s2 * c3 + s3 * c2 - s4 * c1 + s5 * c0;
		}
		public Matrix4x4 inverse => Inverse( this );
		public static Matrix4x4 Inverse( Matrix4x4 m )
		{
			float[] a = new float[16];
			for ( int r = 0; r < 4; r++ ) for ( int c = 0; c < 4; c++ ) a[r * 4 + c] = m[r, c];
			float s0 = a[0] * a[5] - a[4] * a[1];
			float s1 = a[0] * a[6] - a[4] * a[2];
			float s2 = a[0] * a[7] - a[4] * a[3];
			float s3 = a[1] * a[6] - a[5] * a[2];
			float s4 = a[1] * a[7] - a[5] * a[3];
			float s5 = a[2] * a[7] - a[6] * a[3];
			float c5 = a[10] * a[15] - a[14] * a[11];
			float c4 = a[9] * a[15] - a[13] * a[11];
			float c3 = a[9] * a[14] - a[13] * a[10];
			float c2 = a[8] * a[15] - a[12] * a[11];
			float c1 = a[8] * a[14] - a[12] * a[10];
			float c0 = a[8] * a[13] - a[12] * a[9];
			float det = s0 * c5 - s1 * c4 + s2 * c3 + s3 * c2 - s4 * c1 + s5 * c0;
			if ( Mathf.Abs( det ) < 1e-12f ) return zero;
			float inv = 1f / det;
			float[] b = new float[16];
			b[0] = (a[5] * c5 - a[6] * c4 + a[7] * c3) * inv;
			b[1] = (-a[1] * c5 + a[2] * c4 - a[3] * c3) * inv;
			b[2] = (a[13] * s5 - a[14] * s4 + a[15] * s3) * inv;
			b[3] = (-a[9] * s5 + a[10] * s4 - a[11] * s3) * inv;
			b[4] = (-a[4] * c5 + a[6] * c2 - a[7] * c1) * inv;
			b[5] = (a[0] * c5 - a[2] * c2 + a[3] * c1) * inv;
			b[6] = (-a[12] * s5 + a[14] * s2 - a[15] * s1) * inv;
			b[7] = (a[8] * s5 - a[10] * s2 + a[11] * s1) * inv;
			b[8] = (a[4] * c4 - a[5] * c2 + a[7] * c0) * inv;
			b[9] = (-a[0] * c4 + a[1] * c2 - a[3] * c0) * inv;
			b[10] = (a[12] * s4 - a[13] * s2 + a[15] * s0) * inv;
			b[11] = (-a[8] * s4 + a[9] * s2 - a[11] * s0) * inv;
			b[12] = (-a[4] * c3 + a[5] * c1 - a[6] * c0) * inv;
			b[13] = (a[0] * c3 - a[1] * c1 + a[2] * c0) * inv;
			b[14] = (-a[12] * s3 + a[13] * s1 - a[14] * s0) * inv;
			b[15] = (a[8] * s3 - a[9] * s1 + a[10] * s0) * inv;
			Matrix4x4 res = new Matrix4x4();
			for ( int r = 0; r < 4; r++ ) for ( int c = 0; c < 4; c++ ) res[r, c] = b[r * 4 + c];
			return res;
		}

		public static bool operator ==( Matrix4x4 lhs, Matrix4x4 rhs ) => lhs.GetColumn( 0 ) == rhs.GetColumn( 0 ) && lhs.GetColumn( 1 ) == rhs.GetColumn( 1 ) && lhs.GetColumn( 2 ) == rhs.GetColumn( 2 ) && lhs.GetColumn( 3 ) == rhs.GetColumn( 3 );
		public static bool operator !=( Matrix4x4 lhs, Matrix4x4 rhs ) => !(lhs == rhs);
		public override bool Equals( object o ) => o is Matrix4x4 m && Equals( m );
		public bool Equals( Matrix4x4 o ) => GetColumn( 0 ).Equals( o.GetColumn( 0 ) ) && GetColumn( 1 ).Equals( o.GetColumn( 1 ) ) && GetColumn( 2 ).Equals( o.GetColumn( 2 ) ) && GetColumn( 3 ).Equals( o.GetColumn( 3 ) );
		public override int GetHashCode() => GetColumn( 0 ).GetHashCode() ^ (GetColumn( 1 ).GetHashCode() << 2) ^ (GetColumn( 2 ).GetHashCode() >> 2) ^ (GetColumn( 3 ).GetHashCode() >> 1);
		public override string ToString() => GetRow( 0 ).ToString( "F5" ) + "\n" + GetRow( 1 ).ToString( "F5" ) + "\n" + GetRow( 2 ).ToString( "F5" ) + "\n" + GetRow( 3 ).ToString( "F5" );
	}
}
