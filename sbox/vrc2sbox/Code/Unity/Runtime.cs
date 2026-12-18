using System.Collections.Generic;
using VRC2Sbox;

namespace UnityEngine
{
	public static class Time
	{
		static float s_fixedDelta = 0.02f;

		/// <summary>Seconds since the world loaded (game time, time scale applied).</summary>
		public static float time => SboxApi.Now - VrcWorldRuntime.StartTime;
		public static double timeAsDouble => time;
		public static float timeSinceLevelLoad => time;
		public static double timeSinceLevelLoadAsDouble => time;
		public static float deltaTime => VrcFrameSystem.InFixedUpdate ? s_fixedDelta : SboxApi.Delta;
		public static float smoothDeltaTime => SboxApi.Delta;
		public static float unscaledTime => SboxApi.RealNow - VrcWorldRuntime.RealStartTime;
		public static double unscaledTimeAsDouble => unscaledTime;
		public static float unscaledDeltaTime => SboxApi.RealDelta;
		public static float fixedTime => time;
		public static float fixedUnscaledTime => unscaledTime;
		/// <summary>s&box: 50 Hz by default (project setting). Can be changed without affecting physics.</summary>
		public static float fixedDeltaTime { get => s_fixedDelta; set => s_fixedDelta = value > 0f ? value : s_fixedDelta; }
		public static float fixedUnscaledDeltaTime => s_fixedDelta;
		public static float maximumDeltaTime { get; set; } = 0.3333333f;
		public static float realtimeSinceStartup => SboxApi.RealNow;
		public static double realtimeSinceStartupAsDouble => SboxApi.RealNow;
		public static int frameCount => VrcFrameSystem.FrameCount;
		public static float timeScale { get => SboxApi.TimeScale; set => SboxApi.TimeScale = value; }
		public static bool inFixedTimeStep => VrcFrameSystem.InFixedUpdate;
		public static int captureFramerate { get; set; }
	}

	public static class Debug
	{
		static string Str( object message )
		{
			if ( message is null ) return "Null";
			if ( message is Object uo && !uo.__IsAlive ) return "null";
			return message.ToString();
		}

		public static void Log( object message ) => SboxApi.LogInfo( Str( message ) );
		public static void Log( object message, Object context ) => Log( message );
		public static void LogFormat( string format, params object[] args ) => Log( string.Format( format, args ) );
		public static void LogFormat( Object context, string format, params object[] args ) => Log( string.Format( format, args ) );
		public static void LogWarning( object message ) => SboxApi.LogWarning( Str( message ) );
		public static void LogWarning( object message, Object context ) => LogWarning( message );
		public static void LogWarningFormat( string format, params object[] args ) => LogWarning( string.Format( format, args ) );
		public static void LogWarningFormat( Object context, string format, params object[] args ) => LogWarning( string.Format( format, args ) );
		public static void LogError( object message ) => SboxApi.LogError( Str( message ) );
		public static void LogError( object message, Object context ) => LogError( message );
		public static void LogErrorFormat( string format, params object[] args ) => LogError( string.Format( format, args ) );
		public static void LogErrorFormat( Object context, string format, params object[] args ) => LogError( string.Format( format, args ) );
		public static void LogException( System.Exception exception ) => LogError( exception?.ToString() );
		public static void LogException( System.Exception exception, Object context ) => LogException( exception );
		public static void LogAssertion( object message ) => LogError( "Assertion failed: " + Str( message ) );

		public static void Assert( bool condition ) { if ( !condition ) LogError( "Assertion failed" ); }
		public static void Assert( bool condition, object message ) { if ( !condition ) LogError( "Assertion failed: " + Str( message ) ); }
		public static void Assert( bool condition, string message ) { if ( !condition ) LogError( "Assertion failed: " + message ); }
		public static void AssertFormat( bool condition, string format, params object[] args ) { if ( !condition ) LogError( "Assertion failed: " + string.Format( format, args ) ); }

		public static void DrawLine( Vector3 start, Vector3 end ) => DrawLine( start, end, Color.white, 0f, true );
		public static void DrawLine( Vector3 start, Vector3 end, Color color ) => DrawLine( start, end, color, 0f, true );
		public static void DrawLine( Vector3 start, Vector3 end, Color color, float duration ) => DrawLine( start, end, color, duration, true );
		public static void DrawLine( Vector3 start, Vector3 end, Color color, float duration, bool depthTest )
		{
			try { SboxApi.DebugLine( VrcSpace.ToSboxPos( start ), VrcSpace.ToSboxPos( end ), VrcSpace.ToSboxColor( color ), duration ); }
			catch ( System.Exception ) { }
		}
		public static void DrawRay( Vector3 start, Vector3 dir ) => DrawLine( start, start + dir, Color.white, 0f, true );
		public static void DrawRay( Vector3 start, Vector3 dir, Color color ) => DrawLine( start, start + dir, color, 0f, true );
		public static void DrawRay( Vector3 start, Vector3 dir, Color color, float duration ) => DrawLine( start, start + dir, color, duration, true );
		public static void DrawRay( Vector3 start, Vector3 dir, Color color, float duration, bool depthTest ) => DrawLine( start, start + dir, color, duration, depthTest );
		public static void Break() { }
		public static bool isDebugBuild => true;
	}

	public static class Random
	{
		static System.Random s_rng = new System.Random();
		static int s_seed;

		public static void InitState( int seed ) { s_seed = seed; s_rng = new System.Random( seed ); }
		public static int seed { get => s_seed; set => InitState( value ); }

		public static float value => (float)s_rng.NextDouble();
		/// <summary>Inclusive bounds for floats (like Unity).</summary>
		public static float Range( float minInclusive, float maxInclusive ) => minInclusive + (float)s_rng.NextDouble() * (maxInclusive - minInclusive);
		/// <summary>Exclusive max bound for integers (like Unity); returns min if min >= max.</summary>
		public static int Range( int minInclusive, int maxExclusive )
		{
			if ( maxExclusive <= minInclusive ) return minInclusive;
			return s_rng.Next( minInclusive, maxExclusive );
		}
		public static Vector3 insideUnitSphere
		{
			get
			{
				Vector3 d = onUnitSphere;
				return d * Mathf.Pow( value, 1f / 3f );
			}
		}
		public static Vector2 insideUnitCircle
		{
			get
			{
				float a = value * Mathf.PI * 2f;
				float r = Mathf.Sqrt( value );
				return new Vector2( Mathf.Cos( a ) * r, Mathf.Sin( a ) * r );
			}
		}
		public static Vector3 onUnitSphere
		{
			get
			{
				float z = Range( -1f, 1f );
				float a = value * Mathf.PI * 2f;
				float r = Mathf.Sqrt( 1f - z * z );
				return new Vector3( r * Mathf.Cos( a ), r * Mathf.Sin( a ), z );
			}
		}
		public static Quaternion rotation => rotationUniform;
		public static Quaternion rotationUniform
		{
			get
			{
				float u1 = value, u2 = value, u3 = value;
				float s1 = Mathf.Sqrt( 1f - u1 ), s2 = Mathf.Sqrt( u1 );
				return new Quaternion( s1 * Mathf.Sin( 2f * Mathf.PI * u2 ), s1 * Mathf.Cos( 2f * Mathf.PI * u2 ), s2 * Mathf.Sin( 2f * Mathf.PI * u3 ), s2 * Mathf.Cos( 2f * Mathf.PI * u3 ) );
			}
		}
		public static Color ColorHSV() => ColorHSV( 0f, 1f, 0f, 1f, 0f, 1f, 1f, 1f );
		public static Color ColorHSV( float hueMin, float hueMax ) => ColorHSV( hueMin, hueMax, 0f, 1f, 0f, 1f, 1f, 1f );
		public static Color ColorHSV( float hueMin, float hueMax, float saturationMin, float saturationMax ) => ColorHSV( hueMin, hueMax, saturationMin, saturationMax, 0f, 1f, 1f, 1f );
		public static Color ColorHSV( float hueMin, float hueMax, float saturationMin, float saturationMax, float valueMin, float valueMax ) => ColorHSV( hueMin, hueMax, saturationMin, saturationMax, valueMin, valueMax, 1f, 1f );
		public static Color ColorHSV( float hueMin, float hueMax, float saturationMin, float saturationMax, float valueMin, float valueMax, float alphaMin, float alphaMax )
		{
			float h = Mathf.Lerp( hueMin, hueMax, value );
			float s = Mathf.Lerp( saturationMin, saturationMax, value );
			float v = Mathf.Lerp( valueMin, valueMax, value );
			Color c = Color.HSVToRGB( h, s, v, true );
			c.a = Mathf.Lerp( alphaMin, alphaMax, value );
			return c;
		}
	}

	public static class Application
	{
		public static bool isPlaying => true;
		public static bool isEditor => false;
		public static bool isFocused => true;
		public static bool isMobilePlatform => false;
		public static bool isConsolePlatform => false;
		public static RuntimePlatform platform => RuntimePlatform.WindowsPlayer;
		public static string unityVersion => "2022.3.22f1";
		public static string version => "1.0";
		public static string productName => "VRChat";
		public static string companyName => "VRChat";
		public static string identifier => "com.vrchat.vrc2sbox";
		public static string systemLanguage => "English";
		public static int targetFrameRate { get; set; } = -1;
		public static bool runInBackground { get; set; } = true;
		public static void OpenURL( string url ) => SboxApi.WarnOnce( "openurl", "Application.OpenURL is not supported." );
		public static void Quit() { }
		public static void Quit( int exitCode ) { }
	}

	public static class Screen
	{
		public static int width => (int)SboxApi.ScreenWidth;
		public static int height => (int)SboxApi.ScreenHeight;
		public static float dpi => 96f;
		public static bool fullScreen { get; set; } = true;
	}

	public static class Cursor
	{
		public static bool visible { get; set; }
		public static CursorLockMode lockState { get; set; } = CursorLockMode.Locked;
	}

	/// <summary>
	/// Unity Input → s&box actions. Common keys go through the project's actions (forward, jump, use…),
	/// the others through Input.Keyboard (s&box key name).
	/// </summary>
	public static class Input
	{
		static string ActionFor( KeyCode key )
		{
			switch ( key )
			{
				case KeyCode.W: case KeyCode.UpArrow: return "forward";
				case KeyCode.S: case KeyCode.DownArrow: return "backward";
				case KeyCode.A: case KeyCode.LeftArrow: return "left";
				case KeyCode.D: case KeyCode.RightArrow: return "right";
				case KeyCode.Space: return "jump";
				case KeyCode.E: return "use";
				case KeyCode.LeftShift: return "run";
				case KeyCode.LeftControl: return "duck";
				case KeyCode.R: return "reload";
				case KeyCode.Mouse0: return "attack1";
				case KeyCode.Mouse1: return "attack2";
				case KeyCode.Tab: return "score";
				case KeyCode.Escape: return "menu";
			}
			return null;
		}

		static string KeyName( KeyCode key )
		{
			if ( key >= KeyCode.A && key <= KeyCode.Z ) return ((char)('a' + (key - KeyCode.A))).ToString();
			if ( key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9 ) return ((char)('0' + (key - KeyCode.Alpha0))).ToString();
			if ( key >= KeyCode.F1 && key <= KeyCode.F15 ) return "f" + (1 + (key - KeyCode.F1));
			if ( key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9 ) return "kp_" + (key - KeyCode.Keypad0);
			switch ( key )
			{
				case KeyCode.Space: return "space";
				case KeyCode.Return: return "enter";
				case KeyCode.KeypadEnter: return "kp_enter";
				case KeyCode.Escape: return "escape";
				case KeyCode.Tab: return "tab";
				case KeyCode.Backspace: return "backspace";
				case KeyCode.Delete: return "del";
				case KeyCode.Insert: return "ins";
				case KeyCode.Home: return "home";
				case KeyCode.End: return "end";
				case KeyCode.PageUp: return "pgup";
				case KeyCode.PageDown: return "pgdn";
				case KeyCode.LeftShift: return "shift";
				case KeyCode.RightShift: return "rshift";
				case KeyCode.LeftControl: return "ctrl";
				case KeyCode.RightControl: return "rctrl";
				case KeyCode.LeftAlt: return "alt";
				case KeyCode.RightAlt: return "ralt";
				case KeyCode.UpArrow: return "uparrow";
				case KeyCode.DownArrow: return "downarrow";
				case KeyCode.LeftArrow: return "leftarrow";
				case KeyCode.RightArrow: return "rightarrow";
				case KeyCode.Comma: return ",";
				case KeyCode.Period: return ".";
				case KeyCode.Slash: return "/";
				case KeyCode.Semicolon: return ";";
				case KeyCode.Quote: return "'";
				case KeyCode.LeftBracket: return "[";
				case KeyCode.RightBracket: return "]";
				case KeyCode.Backslash: return "\\";
				case KeyCode.Minus: return "-";
				case KeyCode.Equals: return "=";
				case KeyCode.BackQuote: return "`";
				case KeyCode.CapsLock: return "capslock";
				case KeyCode.Mouse0: return "mouse1";
				case KeyCode.Mouse1: return "mouse2";
				case KeyCode.Mouse2: return "mouse3";
				case KeyCode.Mouse3: return "mouse4";
				case KeyCode.Mouse4: return "mouse5";
			}
			return null;
		}

		static bool Query( KeyCode key, int mode )
		{
			try
			{
				string act = ActionFor( key );
				if ( act != null )
					return mode == 0 ? SboxApi.ActionDown( act ) : mode == 1 ? SboxApi.ActionPressed( act ) : SboxApi.ActionReleased( act );
				string k = KeyName( key );
				if ( k == null ) return false;
				return mode == 0 ? SboxApi.KeyDown( k ) : mode == 1 ? SboxApi.KeyPressed( k ) : SboxApi.KeyReleased( k );
			}
			catch ( System.Exception ) { return false; }
		}

		public static bool GetKey( KeyCode key ) => Query( key, 0 );
		public static bool GetKeyDown( KeyCode key ) => Query( key, 1 );
		public static bool GetKeyUp( KeyCode key ) => Query( key, 2 );
		public static bool GetKey( string name ) => Query( ParseKey( name ), 0 );
		public static bool GetKeyDown( string name ) => Query( ParseKey( name ), 1 );
		public static bool GetKeyUp( string name ) => Query( ParseKey( name ), 2 );

		static KeyCode ParseKey( string name )
		{
			if ( string.IsNullOrEmpty( name ) ) return KeyCode.None;
			string n = name.Trim().ToLowerInvariant();
			if ( n.Length == 1 && n[0] >= 'a' && n[0] <= 'z' ) return KeyCode.A + (n[0] - 'a');
			if ( n.Length == 1 && n[0] >= '0' && n[0] <= '9' ) return KeyCode.Alpha0 + (n[0] - '0');
			switch ( n )
			{
				case "space": return KeyCode.Space;
				case "return": case "enter": return KeyCode.Return;
				case "escape": return KeyCode.Escape;
				case "tab": return KeyCode.Tab;
				case "left shift": return KeyCode.LeftShift;
				case "right shift": return KeyCode.RightShift;
				case "left ctrl": return KeyCode.LeftControl;
				case "right ctrl": return KeyCode.RightControl;
				case "left alt": return KeyCode.LeftAlt;
				case "right alt": return KeyCode.RightAlt;
				case "up": return KeyCode.UpArrow;
				case "down": return KeyCode.DownArrow;
				case "left": return KeyCode.LeftArrow;
				case "right": return KeyCode.RightArrow;
				case "mouse 0": return KeyCode.Mouse0;
				case "mouse 1": return KeyCode.Mouse1;
				case "mouse 2": return KeyCode.Mouse2;
			}
			return KeyCode.None;
		}

		public static bool GetMouseButton( int button ) => Query( KeyCode.Mouse0 + button, 0 );
		public static bool GetMouseButtonDown( int button ) => Query( KeyCode.Mouse0 + button, 1 );
		public static bool GetMouseButtonUp( int button ) => Query( KeyCode.Mouse0 + button, 2 );

		static string ButtonAction( string buttonName )
		{
			switch ( buttonName )
			{
				case "Jump": return "jump";
				case "Fire1": return "attack1";
				case "Fire2": return "attack2";
				case "Fire3": return "duck";
				case "Submit": return "use";
				case "Cancel": return "menu";
				// VRChat input names (desktop)
				case "Oculus_CrossPlatform_PrimaryIndexTrigger": case "Oculus_CrossPlatform_SecondaryIndexTrigger": return "attack1";
			}
			return null;
		}
		public static bool GetButton( string buttonName ) { var a = ButtonAction( buttonName ); return a != null && SafeAction( a, 0 ); }
		public static bool GetButtonDown( string buttonName ) { var a = ButtonAction( buttonName ); return a != null && SafeAction( a, 1 ); }
		public static bool GetButtonUp( string buttonName ) { var a = ButtonAction( buttonName ); return a != null && SafeAction( a, 2 ); }
		static bool SafeAction( string a, int mode )
		{
			try { return mode == 0 ? SboxApi.ActionDown( a ) : mode == 1 ? SboxApi.ActionPressed( a ) : SboxApi.ActionReleased( a ); }
			catch ( System.Exception ) { return false; }
		}

		public static float GetAxis( string axisName )
		{
			try
			{
				switch ( axisName )
				{
					// s&box AnalogMove: x = forward, y = left.
					case "Horizontal": return Mathf.Clamp( -SboxApi.AnalogMove.y, -1f, 1f );
					case "Vertical": return Mathf.Clamp( SboxApi.AnalogMove.x, -1f, 1f );
					case "Mouse X": return SboxApi.MouseDelta.x * 0.1f;
					case "Mouse Y": return -SboxApi.MouseDelta.y * 0.1f;
					case "Mouse ScrollWheel": return 0f;
					case "Oculus_CrossPlatform_PrimaryIndexTrigger":
					case "Oculus_CrossPlatform_SecondaryIndexTrigger": return SboxApi.ActionDown( "attack1" ) ? 1f : 0f;
				}
			}
			catch ( System.Exception ) { }
			return 0f;
		}
		public static float GetAxisRaw( string axisName )
		{
			float v = GetAxis( axisName );
			if ( axisName == "Horizontal" || axisName == "Vertical" ) return v > 0.01f ? 1f : v < -0.01f ? -1f : 0f;
			return v;
		}

		public static Vector3 mousePosition
		{
			get
			{
				try
				{
					var p = SboxApi.MousePosition;
					return new Vector3( p.x, SboxApi.ScreenHeight - p.y, 0f );
				}
				catch ( System.Exception ) { return Vector3.zero; }
			}
		}
		public static Vector2 mouseScrollDelta => Vector2.zero;
		public static bool anyKey => GetKey( KeyCode.W ) || GetKey( KeyCode.A ) || GetKey( KeyCode.S ) || GetKey( KeyCode.D ) || GetKey( KeyCode.Space ) || GetKey( KeyCode.E ) || GetMouseButton( 0 );
		public static bool anyKeyDown => GetKeyDown( KeyCode.W ) || GetKeyDown( KeyCode.A ) || GetKeyDown( KeyCode.S ) || GetKeyDown( KeyCode.D ) || GetKeyDown( KeyCode.Space ) || GetKeyDown( KeyCode.E ) || GetMouseButtonDown( 0 );
		public static string inputString => "";
		public static int touchCount => 0;
		public static bool touchSupported => false;
		public static bool mousePresent => true;
		public static string[] GetJoystickNames() => System.Array.Empty<string>();
	}
}
