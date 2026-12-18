using System.Collections.Generic;
using VRC2Sbox;

namespace UnityEngine
{
	public class Shader : Object
	{
		static readonly Dictionary<string, int> s_ids = new();
		static readonly Dictionary<int, string> s_names = new();

		public Shader( string name ) { this.name = name; }
		public static Shader Find( string name ) => new Shader( name );
		public static int PropertyToID( string name )
		{
			if ( name == null ) return 0;
			if ( s_ids.TryGetValue( name, out var id ) ) return id;
			id = s_ids.Count + 1;
			s_ids[name] = id;
			s_names[id] = name;
			return id;
		}
		internal static string IdToName( int id ) => s_names.TryGetValue( id, out var n ) ? n : "#" + id;
		public bool isSupported => true;
		public int renderQueue => 2000;
		public static void SetGlobalFloat( string name, float value ) { }
		public static void SetGlobalColor( string name, Color value ) { }
		public static void SetGlobalVector( string name, Vector4 value ) { }
		public static void SetGlobalTexture( string name, Texture value ) { }
		public static void SetGlobalFloat( int id, float value ) { }
		public static void SetGlobalColor( int id, Color value ) { }
		public static void SetGlobalVector( int id, Vector4 value ) { }
	}

	/// <summary>
	/// Material: wraps a Sandbox.Material. Only the main color (_Color/_BaseColor…) is applied
	/// visually (via ModelRenderer.Tint of the user renderers); other properties are stored.
	/// </summary>
	public class Material : Object
	{
		Sandbox.Material m_Native;
		string m_Path;
		readonly Dictionary<string, Color> m_Colors = new();
		readonly Dictionary<string, float> m_Floats = new();
		readonly Dictionary<string, Vector4> m_Vectors = new();
		readonly Dictionary<string, Texture> m_Textures = new();
		readonly HashSet<string> m_Keywords = new();
		internal readonly List<Renderer> m_Users = new();

		public Material( Sandbox.Material native ) { m_Native = native; name = native != null ? SboxApi.ResourceName( native ) : "Material"; }
		public Material( string resourcePath ) { m_Path = resourcePath; name = SboxApi.BaseName( resourcePath ?? "Material" ); }
		public Material( Material source )
		{
			if ( source is null ) return;
			m_Native = source.m_Native; m_Path = source.m_Path; name = source.name;
			foreach ( var kv in source.m_Colors ) m_Colors[kv.Key] = kv.Value;
			foreach ( var kv in source.m_Floats ) m_Floats[kv.Key] = kv.Value;
			foreach ( var kv in source.m_Vectors ) m_Vectors[kv.Key] = kv.Value;
			foreach ( var kv in source.m_Textures ) m_Textures[kv.Key] = kv.Value;
			foreach ( var k in source.m_Keywords ) m_Keywords.Add( k );
			shader = source.shader;
		}
		public Material( Shader shader ) { this.shader = shader; name = shader?.name ?? "Material"; }

		public Sandbox.Material Native
		{
			get
			{
				if ( m_Native == null && !string.IsNullOrEmpty( m_Path ) )
				{
					try { m_Native = SboxApi.LoadMaterial( m_Path ); } catch ( System.Exception ) { }
					m_Path = null;
				}
				return m_Native;
			}
		}

		protected internal override Object __CloneAsset() => new Material( this );

		public Shader shader { get; set; }
		public int renderQueue { get; set; } = -1;
		public string[] shaderKeywords { get => new List<string>( m_Keywords ).ToArray(); set { m_Keywords.Clear(); if ( value != null ) foreach ( var k in value ) m_Keywords.Add( k ); } }
		public bool enableInstancing { get; set; }
		public int passCount => 1;

		static bool IsMainColor( string n ) => n == "_Color" || n == "_BaseColor" || n == "_MainColor" || n == "_TintColor";

		public Color color { get => GetColor( "_Color" ); set => SetColor( "_Color", value ); }
		public Texture mainTexture { get => GetTexture( "_MainTex" ); set => SetTexture( "_MainTex", value ); }
		public Vector2 mainTextureOffset { get => GetTextureOffset( "_MainTex" ); set => SetTextureOffset( "_MainTex", value ); }
		public Vector2 mainTextureScale { get => GetTextureScale( "_MainTex" ); set => SetTextureScale( "_MainTex", value ); }

		public void SetColor( string n, Color value )
		{
			m_Colors[n] = value;
			if ( IsMainColor( n ) ) { m_Colors["_Color"] = value; ApplyTint(); }
			else SboxApi.InfoOnce( "mat-prop-" + n, "Material.SetColor(" + n + ") stored with no visual effect." );
		}
		public Color GetColor( string n )
		{
			if ( m_Colors.TryGetValue( n, out var c ) ) return c;
			return IsMainColor( n ) ? Color.white : Color.black;
		}
		public void SetFloat( string n, float value ) => m_Floats[n] = value;
		public float GetFloat( string n ) => m_Floats.TryGetValue( n, out var f ) ? f : 0f;
		public void SetInt( string n, int value ) => m_Floats[n] = value;
		public int GetInt( string n ) => (int)GetFloat( n );
		public void SetInteger( string n, int value ) => SetInt( n, value );
		public int GetInteger( string n ) => GetInt( n );
		public void SetVector( string n, Vector4 value ) => m_Vectors[n] = value;
		public Vector4 GetVector( string n ) => m_Vectors.TryGetValue( n, out var v ) ? v : Vector4.zero;
		public void SetTexture( string n, Texture value ) => m_Textures[n] = value;
		public Texture GetTexture( string n ) => m_Textures.TryGetValue( n, out var t ) ? t : null;
		public void SetTextureOffset( string n, Vector2 value ) { var v = GetVector( n + "_ST" ); if ( v == Vector4.zero ) v = new Vector4( 1, 1, 0, 0 ); v.z = value.x; v.w = value.y; m_Vectors[n + "_ST"] = v; }
		public Vector2 GetTextureOffset( string n ) { var v = GetVector( n + "_ST" ); return new Vector2( v.z, v.w ); }
		public void SetTextureScale( string n, Vector2 value ) { var v = GetVector( n + "_ST" ); if ( v == Vector4.zero ) v = new Vector4( 1, 1, 0, 0 ); v.x = value.x; v.y = value.y; m_Vectors[n + "_ST"] = v; }
		public Vector2 GetTextureScale( string n ) { var v = GetVector( n + "_ST" ); return v == Vector4.zero ? Vector2.one : new Vector2( v.x, v.y ); }
		public bool HasProperty( string n ) => m_Colors.ContainsKey( n ) || m_Floats.ContainsKey( n ) || m_Vectors.ContainsKey( n ) || m_Textures.ContainsKey( n ) || IsMainColor( n ) || n == "_MainTex";
		public bool HasColor( string n ) => m_Colors.ContainsKey( n ) || IsMainColor( n );
		public bool HasFloat( string n ) => m_Floats.ContainsKey( n );
		public bool HasTexture( string n ) => m_Textures.ContainsKey( n ) || n == "_MainTex";

		public void SetColor( int id, Color value ) => SetColor( Shader.IdToName( id ), value );
		public Color GetColor( int id ) => GetColor( Shader.IdToName( id ) );
		public void SetFloat( int id, float value ) => SetFloat( Shader.IdToName( id ), value );
		public float GetFloat( int id ) => GetFloat( Shader.IdToName( id ) );
		public void SetInt( int id, int value ) => SetInt( Shader.IdToName( id ), value );
		public int GetInt( int id ) => GetInt( Shader.IdToName( id ) );
		public void SetVector( int id, Vector4 value ) => SetVector( Shader.IdToName( id ), value );
		public Vector4 GetVector( int id ) => GetVector( Shader.IdToName( id ) );
		public void SetTexture( int id, Texture value ) => SetTexture( Shader.IdToName( id ), value );
		public Texture GetTexture( int id ) => GetTexture( Shader.IdToName( id ) );
		public bool HasProperty( int id ) => HasProperty( Shader.IdToName( id ) );
		// Extra overloads used by ProTV (SPEC §9.11): stored, not rendered.
		readonly Dictionary<string, Matrix4x4> m_Matrices = new();
		public void SetInteger( int id, int value ) => SetInt( id, value );
		public int GetInteger( int id ) => GetInt( id );
		public bool HasTexture( int id ) => HasTexture( Shader.IdToName( id ) );
		public bool HasFloat( int id ) => HasFloat( Shader.IdToName( id ) );
		public bool HasVector( string n ) => m_Vectors.ContainsKey( n );
		public bool HasVector( int id ) => HasVector( Shader.IdToName( id ) );
		public void SetMatrix( string n, Matrix4x4 value ) => m_Matrices[n] = value;
		public void SetMatrix( int id, Matrix4x4 value ) => SetMatrix( Shader.IdToName( id ), value );
		public Matrix4x4 GetMatrix( string n ) => m_Matrices.TryGetValue( n, out var m ) ? m : Matrix4x4.identity;
		public Matrix4x4 GetMatrix( int id ) => GetMatrix( Shader.IdToName( id ) );
		public void SetTextureOffset( int id, Vector2 value ) => SetTextureOffset( Shader.IdToName( id ), value );
		public void SetTextureScale( int id, Vector2 value ) => SetTextureScale( Shader.IdToName( id ), value );

		public void EnableKeyword( string keyword ) => m_Keywords.Add( keyword );
		public void DisableKeyword( string keyword ) => m_Keywords.Remove( keyword );
		public bool IsKeywordEnabled( string keyword ) => m_Keywords.Contains( keyword );
		public void CopyPropertiesFromMaterial( Material mat )
		{
			if ( mat is null ) return;
			foreach ( var kv in mat.m_Colors ) m_Colors[kv.Key] = kv.Value;
			foreach ( var kv in mat.m_Floats ) m_Floats[kv.Key] = kv.Value;
			foreach ( var kv in mat.m_Vectors ) m_Vectors[kv.Key] = kv.Value;
			foreach ( var kv in mat.m_Textures ) m_Textures[kv.Key] = kv.Value;
			ApplyTint();
		}
		public void Lerp( Material start, Material end, float t ) => color = Color.Lerp( start.color, end.color, t );

		internal void ApplyTint()
		{
			Color c = GetColor( "_Color" );
			for ( int i = m_Users.Count - 1; i >= 0; i-- )
			{
				var r = m_Users[i];
				if ( r is null || !r.__IsAlive ) { m_Users.RemoveAt( i ); continue; }
				r.__SetTint( c );
			}
		}
	}

	public class MaterialPropertyBlock
	{
		readonly Dictionary<string, Color> m_Colors = new();
		public void SetColor( string n, Color c ) => m_Colors[n] = c;
		public void SetColor( int id, Color c ) => m_Colors[Shader.IdToName( id )] = c;
		public Color GetColor( string n ) => m_Colors.TryGetValue( n, out var c ) ? c : Color.white;
		public void SetFloat( string n, float v ) => m_Floats[n] = v;
		public void SetFloat( int id, float v ) => SetFloat( Shader.IdToName( id ), v );
		public void SetVector( string n, Vector4 v ) => m_Vectors[n] = v;
		public void SetTexture( string n, Texture t ) => m_Textures[n] = t;
		// Stored values (read back by scripts such as ProTV's VPManager; SPEC §9.11). Rendering still uses colours only.
		readonly Dictionary<string, float> m_Floats = new();
		readonly Dictionary<string, Vector4> m_Vectors = new();
		readonly Dictionary<string, Texture> m_Textures = new();
		public void SetInt( string n, int v ) => SetFloat( n, v );
		public void SetInt( int id, int v ) => SetFloat( id, v );
		public void SetInteger( string n, int v ) => SetFloat( n, v );
		public void SetInteger( int id, int v ) => SetFloat( id, v );
		public void SetVector( int id, Vector4 v ) => SetVector( Shader.IdToName( id ), v );
		public void SetTexture( int id, Texture t ) => SetTexture( Shader.IdToName( id ), t );
		public float GetFloat( string n ) => m_Floats.TryGetValue( n, out var f ) ? f : 0f;
		public float GetFloat( int id ) => GetFloat( Shader.IdToName( id ) );
		public int GetInt( string n ) => (int)GetFloat( n );
		public int GetInt( int id ) => (int)GetFloat( id );
		public Vector4 GetVector( string n ) => m_Vectors.TryGetValue( n, out var v ) ? v : Vector4.zero;
		public Vector4 GetVector( int id ) => GetVector( Shader.IdToName( id ) );
		public Texture GetTexture( string n ) => m_Textures.TryGetValue( n, out var t ) ? t : null;
		public Texture GetTexture( int id ) => GetTexture( Shader.IdToName( id ) );
		public Color GetColor( int id ) => GetColor( Shader.IdToName( id ) );
		public bool HasTexture( string n ) => m_Textures.ContainsKey( n );
		public bool HasTexture( int id ) => HasTexture( Shader.IdToName( id ) );
		public void Clear() { m_Colors.Clear(); m_Floats.Clear(); m_Vectors.Clear(); m_Textures.Clear(); }
		public bool isEmpty => m_Colors.Count == 0;
		internal bool TryMainColor( out Color c )
		{
			foreach ( var k in new[] { "_Color", "_BaseColor", "_MainColor", "_TintColor" } )
				if ( m_Colors.TryGetValue( k, out c ) ) return true;
			c = Color.white;
			return false;
		}
	}

	public class Texture : Object
	{
		protected Sandbox.Texture m_Native;
		string m_Path;
		public Texture( Sandbox.Texture native ) { m_Native = native; name = native != null ? SboxApi.ResourceName( native ) : "Texture"; }
		public Texture( string resourcePath ) { m_Path = resourcePath; name = SboxApi.BaseName( resourcePath ?? "Texture" ); }
		protected Texture() { }
		public Sandbox.Texture Native
		{
			get
			{
				if ( m_Native == null && !string.IsNullOrEmpty( m_Path ) )
				{
					try { m_Native = SboxApi.LoadTexture( m_Path ); } catch ( System.Exception ) { }
					m_Path = null;
				}
				return m_Native;
			}
		}
		public virtual int width { get => SboxApi.TextureWidth( Native ); set { } }
		public virtual int height { get => SboxApi.TextureHeight( Native ); set { } }
		public FilterMode filterMode { get; set; } = FilterMode.Bilinear;
		public TextureWrapMode wrapMode { get; set; }
		public int anisoLevel { get; set; } = 1;
		public float mipMapBias { get; set; }
		public int mipmapCount => 1;
		public Vector2 texelSize => new Vector2( width > 0 ? 1f / width : 0f, height > 0 ? 1f / height : 0f );
	}

	public class Texture2D : Texture
	{
		readonly int m_W, m_H;
		Color[] m_Pixels;
		public Texture2D( Sandbox.Texture native ) : base( native ) { }
		public Texture2D( string resourcePath ) : base( resourcePath ) { }
		public Texture2D( int width, int height ) { m_W = width; m_H = height; }
		public Texture2D( int width, int height, TextureFormat textureFormat, bool mipChain ) { m_W = width; m_H = height; }
		public override int width { get => m_W > 0 ? m_W : base.width; set { } }
		public override int height { get => m_H > 0 ? m_H : base.height; set { } }
		public static Texture2D whiteTexture => new Texture2D( 4, 4 );
		public static Texture2D blackTexture => new Texture2D( 4, 4 );

		Color[] Pixels => m_Pixels ??= InitPixels();
		Color[] InitPixels()
		{
			int n = System.Math.Max( 1, width * height );
			var p = new Color[n];
			for ( int i = 0; i < n; i++ ) p[i] = Color.white;
			return p;
		}
		/// <summary>CPU readback not available for loaded textures: returns the written value or white.</summary>
		public Color GetPixel( int x, int y )
		{
			int w = System.Math.Max( 1, width ), h = System.Math.Max( 1, height );
			x = Mathf.Clamp( x, 0, w - 1 ); y = Mathf.Clamp( y, 0, h - 1 );
			int i = y * w + x;
			return i < Pixels.Length ? Pixels[i] : Color.white;
		}
		public Color GetPixelBilinear( float u, float v ) => GetPixel( (int)(u * width), (int)(v * height) );
		public void SetPixel( int x, int y, Color color )
		{
			int w = System.Math.Max( 1, width );
			int i = y * w + x;
			if ( i >= 0 && i < Pixels.Length ) Pixels[i] = color;
		}
		public Color[] GetPixels() => (Color[])Pixels.Clone();
		public void SetPixels( Color[] colors ) { if ( colors != null ) m_Pixels = (Color[])colors.Clone(); }
		public Color32[] GetPixels32()
		{
			var p = Pixels;
			var r = new Color32[p.Length];
			for ( int i = 0; i < p.Length; i++ ) r[i] = p[i];
			return r;
		}
		public void SetPixels32( Color32[] colors )
		{
			if ( colors == null ) return;
			m_Pixels = new Color[colors.Length];
			for ( int i = 0; i < colors.Length; i++ ) m_Pixels[i] = colors[i];
		}
		public void Apply() { }
		public void Apply( bool updateMipmaps ) { }
		public void Apply( bool updateMipmaps, bool makeNoLongerReadable ) { }
		public bool isReadable => true;
	}

	public class RenderTexture : Texture
	{
		readonly int m_W, m_H;
		public RenderTexture( int width, int height, int depth ) { m_W = width; m_H = height; }
		public override int width { get => m_W; set { } }
		public override int height { get => m_H; set { } }
		public bool Create() { m_Created = true; return true; }
		public void Release() { m_Created = false; }
		public static RenderTexture active { get; set; }
		// Descriptor values used by ProTV / USharpVideo (SPEC §9.11): stored only.
		bool m_Created;
		public bool IsCreated() => m_Created;
		public RenderTexture( int width, int height, int depth, RenderTextureFormat format ) : this( width, height, depth ) { this.format = format; }
		public RenderTexture( int width, int height, int depth, RenderTextureFormat format, RenderTextureReadWrite readWrite ) : this( width, height, depth ) { this.format = format; }
		public RenderTextureFormat format { get; set; }
		public UnityEngine.Rendering.TextureDimension dimension { get; set; } = UnityEngine.Rendering.TextureDimension.Tex2D;
		public bool useMipMap { get; set; }
		public bool autoGenerateMips { get; set; } = true;
		public int depth { get; set; }
		public int antiAliasing { get; set; } = 1;
		public bool enableRandomWrite { get; set; }
		public void GenerateMips() { }
		public void DiscardContents() { }
	}

	public class Sprite : Object
	{
		public Texture2D texture { get; internal set; }
		public Rect rect => new Rect( 0, 0, texture?.width ?? 0, texture?.height ?? 0 );
		public static Sprite Create( Texture2D texture, Rect rect, Vector2 pivot ) => new Sprite { texture = texture };
	}

	public class Mesh : Object
	{
		public Sandbox.Model Native { get; private set; }
		public Mesh() { name = "Mesh"; }
		public Mesh( Sandbox.Model model ) { Native = model; name = model != null ? SboxApi.ResourceName( model ) : "Mesh"; }
		public Mesh( string resourcePath ) : this( SafeLoad( resourcePath ) ) { }
		static Sandbox.Model SafeLoad( string p ) { try { return SboxApi.LoadModel( p ); } catch ( System.Exception ) { return null; } }

		public Bounds bounds
		{
			get
			{
				if ( Native == null ) return default;
				var bb = SboxApi.ModelBounds( Native );
				var a = VrcSpace.ToUnityPos( bb.Mins );
				var b = new Bounds( a, Vector3.zero );
				b.Encapsulate( VrcSpace.ToUnityPos( bb.Maxs ) );
				return b;
			}
		}
		public int vertexCount => 0;
		public int subMeshCount => 1;
		public bool isReadable => false;
		public Vector3[] vertices { get => System.Array.Empty<Vector3>(); set { } }
		public Vector3[] normals { get => System.Array.Empty<Vector3>(); set { } }
		public int[] triangles { get => System.Array.Empty<int>(); set { } }
		public Vector2[] uv { get => System.Array.Empty<Vector2>(); set { } }
		public Color[] colors { get => System.Array.Empty<Color>(); set { } }
		public void RecalculateNormals() { }
		public void RecalculateBounds() { }
		public void Clear() { }
	}

	/// <summary>Unity Renderer. Native = Sandbox.ModelRenderer; can also be a "ghost" (LineRenderer…).</summary>
	public class Renderer : Component
	{
		protected readonly Sandbox.ModelRenderer m_Mr;
		Material m_Instance;
		Material m_Shared;
		bool m_GhostEnabled = true;

		internal Renderer( Sandbox.ModelRenderer native ) { m_Mr = native; }
		public override Sandbox.Component NativeComponent => m_Mr;
		static readonly string[] s_names = { "UnityEngine.Renderer", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		bool Ok => SboxApi.Alive( m_Mr );

		public bool enabled
		{
			get => m_Mr != null ? Ok && m_Mr.Enabled : m_GhostEnabled;
			set { if ( m_Mr != null ) { if ( Ok ) m_Mr.Enabled = value; } else m_GhostEnabled = value; }
		}
		public bool isVisible => enabled && gameObject is not null && gameObject.activeInHierarchy;

		internal void __SetTint( Color c ) { if ( Ok ) m_Mr.Tint = VrcSpace.ToSboxColor( c ); }

		Material CurrentShared()
		{
			if ( m_Shared is not null ) return m_Shared;
			if ( !Ok ) return null;
			var native = m_Mr.MaterialOverride;
			m_Shared = new Material( native );
			if ( native == null ) m_Shared.name = (m_Mr.Model != null ? SboxApi.ResourceName( m_Mr.Model ) : "Default") + " (Material)";
			m_Shared.m_Users.Add( this );
			return m_Shared;
		}

		public Material sharedMaterial
		{
			get => CurrentShared();
			set => SetMaterial( value, false );
		}
		/// <summary>Instance owned by this renderer (created on first access, like Unity).</summary>
		public Material material
		{
			get
			{
				if ( m_Instance is not null ) return m_Instance;
				var shared = CurrentShared();
				m_Instance = shared is null ? new Material( (Sandbox.Material)null ) : new Material( shared );
				m_Instance.name = (shared?.name ?? "Material") + " (Instance)";
				m_Instance.m_Users.Add( this );
				return m_Instance;
			}
			set => SetMaterial( value, true );
		}
		public Material[] materials { get => new[] { material }; set { if ( value != null && value.Length > 0 ) material = value[0]; if ( value != null && value.Length > 1 ) WarnSlots(); } }
		public Material[] sharedMaterials { get => new[] { sharedMaterial }; set { if ( value != null && value.Length > 0 ) sharedMaterial = value[0]; if ( value != null && value.Length > 1 ) WarnSlots(); } }
		static void WarnSlots() => SboxApi.WarnOnce( "mat-slots", "Renderer.materials: only the first material is applied (MaterialOverride)." );

		void SetMaterial( Material m, bool instance )
		{
			if ( !Ok ) return;
			if ( instance ) m_Instance = m; else { m_Shared = m; m_Instance = null; }
			if ( m is null ) { m_Mr.MaterialOverride = null; return; }
			if ( !m.m_Users.Contains( this ) ) m.m_Users.Add( this );
			m_Mr.MaterialOverride = m.Native;
			m_Mr.Tint = VrcSpace.ToSboxColor( m.GetColor( "_Color" ) );
		}

		public void SetPropertyBlock( MaterialPropertyBlock properties )
		{
			if ( properties != null && properties.TryMainColor( out var c ) ) __SetTint( c );
		}
		public void SetPropertyBlock( MaterialPropertyBlock properties, int materialIndex ) => SetPropertyBlock( properties );
		public void GetPropertyBlock( MaterialPropertyBlock dest ) { }
		public bool HasPropertyBlock() => false;

		public Bounds bounds
		{
			get
			{
				try
				{
					var bb = SboxApi.Bounds( m_Mr.GameObject );
					var b = new Bounds( VrcSpace.ToUnityPos( bb.Mins ), Vector3.zero );
					b.Encapsulate( VrcSpace.ToUnityPos( bb.Maxs ) );
					return b;
				}
				catch ( System.Exception ) { return new Bounds( transform?.position ?? Vector3.zero, Vector3.zero ); }
			}
		}
		public Rendering.ShadowCastingMode shadowCastingMode { get; set; } = Rendering.ShadowCastingMode.On;
		public bool receiveShadows { get; set; } = true;
		public int sortingOrder { get; set; }
		public int sortingLayerID { get; set; }
		public string sortingLayerName { get; set; } = "Default";
		public int lightmapIndex { get; set; } = -1;
		public Vector4 lightmapScaleOffset { get; set; }
		public bool forceRenderingOff { get => !enabled; set => enabled = !value; }
	}

	public class MeshRenderer : Renderer
	{
		internal MeshRenderer( Sandbox.ModelRenderer native ) : base( native ) { }
		static readonly string[] s_names = { "UnityEngine.MeshRenderer", "UnityEngine.SkinnedMeshRenderer", "UnityEngine.Renderer", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;
		public Sandbox.ModelRenderer Native => m_Mr;
		public Mesh additionalVertexStreams { get; set; }
	}

	public class MeshFilter : Component, IGhostComponent
	{
		public GameObject __Owner { get; set; }
		public Component __CloneGhost() => new MeshFilter();
		public override Sandbox.GameObject __NativeGameObject => __Owner?.Native;
		public Mesh sharedMesh
		{
			get
			{
				var mr = __Owner?.GetComponent<MeshRenderer>();
				return mr is not null && mr.Native.Model != null ? new Mesh( mr.Native.Model ) : null;
			}
			set
			{
				var mr = __Owner?.GetComponent<MeshRenderer>();
				if ( mr is not null && value is not null ) mr.Native.Model = value.Native;
			}
		}
		public Mesh mesh { get => sharedMesh; set => sharedMesh = value; }
	}

	/// <summary>Light: wraps PointLight / SpotLight / DirectionalLight. color × intensity → LightColor.</summary>
	public class Light : Behaviour
	{
		readonly Sandbox.Component m_Native;
		Color m_Color;
		float m_Intensity = 1f;
		bool m_Init;

		internal Light( Sandbox.Component native ) { m_Native = native; }
		public override Sandbox.Component NativeComponent => m_Native;
		static readonly string[] s_names = { "UnityEngine.Light", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		void Init()
		{
			if ( m_Init ) return;
			m_Init = true;
			global::Color c = global::Color.White;
			switch ( m_Native )
			{
				case Sandbox.SpotLight s: c = s.LightColor; break;
				case Sandbox.PointLight p: c = p.LightColor; break;
				case Sandbox.DirectionalLight d: c = d.LightColor; break;
			}
			m_Color = new Color( c.r, c.g, c.b, 1f );
		}
		void Apply()
		{
			if ( !SboxApi.Alive( m_Native ) ) return;
			var c = new global::Color( m_Color.r * m_Intensity, m_Color.g * m_Intensity, m_Color.b * m_Intensity, 1f );
			switch ( m_Native )
			{
				case Sandbox.SpotLight s: s.LightColor = c; break;
				case Sandbox.PointLight p: p.LightColor = c; break;
				case Sandbox.DirectionalLight d: d.LightColor = c; break;
			}
		}

		public LightType type
		{
			get => m_Native is Sandbox.SpotLight ? LightType.Spot : m_Native is Sandbox.DirectionalLight ? LightType.Directional : LightType.Point;
			set { }
		}
		public Color color { get { Init(); return m_Color; } set { Init(); m_Color = value; Apply(); } }
		public float intensity { get { Init(); return m_Intensity; } set { Init(); m_Intensity = value; Apply(); } }
		public float range
		{
			get
			{
				switch ( m_Native )
				{
					case Sandbox.SpotLight s: return s.Radius * VrcSpace.InvMeter;
					case Sandbox.PointLight p: return p.Radius * VrcSpace.InvMeter;
				}
				return 0f;
			}
			set
			{
				switch ( m_Native )
				{
					case Sandbox.SpotLight s: s.Radius = value * VrcSpace.Meter; break;
					case Sandbox.PointLight p: p.Radius = value * VrcSpace.Meter; break;
				}
			}
		}
		public float spotAngle
		{
			get => m_Native is Sandbox.SpotLight s ? SboxApi.GetSpotAngle( s ) : 30f;
			set { if ( m_Native is Sandbox.SpotLight s ) SboxApi.SetSpotAngle( s, value ); }
		}
		public float innerSpotAngle { get; set; } = 21.8f;
		public LightShadows shadows
		{
			get
			{
				switch ( m_Native )
				{
					case Sandbox.SpotLight s: return s.Shadows ? LightShadows.Soft : LightShadows.None;
					case Sandbox.PointLight p: return p.Shadows ? LightShadows.Soft : LightShadows.None;
					case Sandbox.DirectionalLight d: return d.Shadows ? LightShadows.Soft : LightShadows.None;
				}
				return LightShadows.None;
			}
			set
			{
				bool on = value != LightShadows.None;
				switch ( m_Native )
				{
					case Sandbox.SpotLight s: s.Shadows = on; break;
					case Sandbox.PointLight p: p.Shadows = on; break;
					case Sandbox.DirectionalLight d: d.Shadows = on; break;
				}
			}
		}
		public float shadowStrength { get; set; } = 1f;
		public float bounceIntensity { get; set; } = 1f;
		public int cullingMask { get; set; } = -1;
		public float colorTemperature { get; set; } = 6570f;
		public bool useColorTemperature { get; set; }
		public Texture cookie { get; set; }
	}

	public class Camera : Behaviour
	{
		readonly Sandbox.CameraComponent m_Cam;
		internal Camera( Sandbox.CameraComponent cam ) { m_Cam = cam; }
		public override Sandbox.Component NativeComponent => m_Cam;
		static readonly string[] s_names = { "UnityEngine.Camera", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		public static Camera main
		{
			get
			{
				var s = SboxApi.Scene;
				if ( s == null || s.Camera == null ) return null;
				return WrapNative( s.Camera ) as Camera;
			}
		}
		public static Camera current => main;
		public float fieldOfView
		{
			get => SboxApi.Alive( m_Cam ) ? m_Cam.FieldOfView : 60f;
			set { if ( SboxApi.Alive( m_Cam ) ) m_Cam.FieldOfView = value; }
		}
		public float nearClipPlane { get; set; } = 0.01f;
		public float farClipPlane { get; set; } = 1000f;
		public float aspect => Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
		public int cullingMask { get; set; } = -1;
		public Color backgroundColor { get; set; } = Color.black;
		public RenderTexture targetTexture { get; set; }
		public bool orthographic { get; set; }
		public float orthographicSize { get; set; } = 5f;
		public int pixelWidth => Screen.width;
		public int pixelHeight => Screen.height;
		public float depth { get; set; }
		public void Render() => SboxApi.WarnOnce( "cam-render", "Camera.Render is not supported." );

		public Ray ScreenPointToRay( Vector3 pos )
		{
			var t = transform;
			if ( t is null ) return new Ray( Vector3.zero, Vector3.forward );
			float fovY = fieldOfView * Mathf.Deg2Rad;
			float h = Mathf.Tan( fovY * 0.5f );
			float nx = (pos.x / Mathf.Max( 1, pixelWidth )) * 2f - 1f;
			float ny = (pos.y / Mathf.Max( 1, pixelHeight )) * 2f - 1f;
			Vector3 dir = new Vector3( nx * h * aspect, ny * h, 1f );
			return new Ray( t.position, t.rotation * dir );
		}
		public Ray ViewportPointToRay( Vector3 pos ) => ScreenPointToRay( new Vector3( pos.x * pixelWidth, pos.y * pixelHeight, pos.z ) );
		public Vector3 WorldToViewportPoint( Vector3 position )
		{
			var t = transform;
			if ( t is null ) return Vector3.zero;
			Vector3 local = Quaternion.Inverse( t.rotation ) * (position - t.position);
			float h = Mathf.Tan( fieldOfView * Mathf.Deg2Rad * 0.5f );
			if ( Mathf.Abs( local.z ) < 1e-6f ) return new Vector3( 0.5f, 0.5f, local.z );
			return new Vector3( local.x / (local.z * h * aspect) * 0.5f + 0.5f, local.y / (local.z * h) * 0.5f + 0.5f, local.z );
		}
		public Vector3 WorldToScreenPoint( Vector3 position )
		{
			var v = WorldToViewportPoint( position );
			return new Vector3( v.x * pixelWidth, v.y * pixelHeight, v.z );
		}
	}
}
