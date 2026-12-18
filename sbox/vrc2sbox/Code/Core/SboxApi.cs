using System.Collections.Generic;

namespace VRC2Sbox
{
	/// <summary>Neutral trace result (s&box space).</summary>
	public struct SboxTraceHit
	{
		public bool Hit;
		public global::Vector3 Position;
		public global::Vector3 Normal;
		public float Distance;
		public Sandbox.GameObject GameObject;
		public Sandbox.Collider Collider;
	}

	/// <summary>
	/// All s&box API calls whose exact signature is uncertain are isolated here
	/// (marked "s&box API: verify") to make fixes easy if the API has changed.
	/// </summary>
	public static class SboxApi
	{
		// ---------------- Validity / scene ----------------
		public static bool Alive( Sandbox.GameObject go ) => go != null && go.IsValid;
		public static bool Alive( Sandbox.Component c ) => c != null && c.IsValid;

		public static Sandbox.Scene Scene => Sandbox.Game.ActiveScene;

		// ---------------- Time ----------------
		public static float Now => Sandbox.Time.Now;
		public static float Delta => Sandbox.Time.Delta;
		public static float RealNow => Sandbox.RealTime.Now;
		// s&box API: verify — RealTime.Delta
		public static float RealDelta => Sandbox.RealTime.Delta;
		public static float TimeScale
		{
			get { var s = Scene; return s != null ? s.TimeScale : 1f; }
			set { var s = Scene; if ( s != null ) s.TimeScale = value; }
		}

		// ---------------- GameObjects ----------------
		// s&box API: verify — GameObject(bool enabled, string name) constructor
		public static Sandbox.GameObject CreateGameObject( string name, bool enabled = true )
			=> new Sandbox.GameObject( enabled, name ?? "GameObject" );

		// s&box API: verify — Components.GetAll<T>(FindMode)
		public static IEnumerable<Sandbox.Component> GetComponents( Sandbox.GameObject go )
			=> go.Components.GetAll<Sandbox.Component>( Sandbox.FindMode.EverythingInSelf );

		public static T GetComponent<T>( Sandbox.GameObject go ) where T : Sandbox.Component
			=> go.Components.Get<T>( Sandbox.FindMode.EverythingInSelf );

		public static T GetOrCreate<T>( Sandbox.GameObject go ) where T : Sandbox.Component, new()
			=> go.Components.Get<T>( Sandbox.FindMode.EverythingInSelf ) ?? go.Components.Create<T>();

		// s&box API: verify — GameObject.Clone() (copies hierarchy + [Property] components)
		public static Sandbox.GameObject Clone( Sandbox.GameObject go ) => go.Clone();

		// s&box API: verify — SetParent(parent, keepWorldPosition)
		public static void SetParent( Sandbox.GameObject go, Sandbox.GameObject parent, bool keepWorld )
		{
			if ( parent == null ) parent = VrcWorldRuntime.Root ?? Scene;
			go.SetParent( parent, keepWorld );
		}

		public static int ChildIndex( Sandbox.GameObject go )
		{
			var p = go.Parent;
			if ( p == null ) return 0;
			return p.Children.IndexOf( go );
		}

		// ---------------- Types (no System.Reflection) ----------------
		public static string TypeName( object o ) => o == null ? null : o.GetType().FullName;
		public static string TypeName( System.Type t ) => t?.FullName;

		/// <summary>Creates an array of the given array type (e.g. typeof(MyClass[])) with length n, or null.</summary>
		// s&box API: verify — Type.GetElementType + Array.CreateInstance in the whitelist.
		public static object CreateArrayOfType( System.Type arrayType, int n )
		{
			var et = arrayType?.GetElementType();
			if ( et == null ) return null;
			return System.Array.CreateInstance( et, n );
		}

		// s&box API: verify — TypeLibrary.GetType(string) → TypeDescription.Create<T>()
		public static UdonSharp.UdonSharpBehaviour CreateUdonSharp( string fullName )
		{
			if ( string.IsNullOrEmpty( fullName ) ) return null;
			var td = TypeLibrary.GetType( fullName );
			if ( td == null ) return null;
			return td.Create<UdonSharp.UdonSharpBehaviour>();
		}

		// ---------------- Physics ----------------
		static Sandbox.SceneTrace BuildTrace( global::Vector3 from, global::Vector3 to, float radius, bool hitTriggers, Sandbox.GameObject ignore )
		{
			// s&box API: verify — Scene.Trace.Ray / Sphere, HitTriggers, IgnoreGameObjectHierarchy
			var tr = radius > 0f ? Scene.Trace.Sphere( radius, from, to ) : Scene.Trace.Ray( from, to );
			if ( hitTriggers ) tr = tr.HitTriggers();
			if ( ignore != null ) tr = tr.IgnoreGameObjectHierarchy( ignore );
			return tr;
		}

		static SboxTraceHit Convert( Sandbox.SceneTraceResult r )
		{
			return new SboxTraceHit
			{
				Hit = r.Hit,
				Position = r.HitPosition,
				Normal = r.Normal,
				Distance = r.Distance,
				GameObject = r.GameObject,
				// s&box API: verify — SceneTraceResult.Collider
				Collider = r.Collider,
			};
		}

		public static SboxTraceHit Trace( global::Vector3 from, global::Vector3 to, float radius = 0f, bool hitTriggers = false, Sandbox.GameObject ignore = null )
		{
			if ( Scene == null ) return default;
			return Convert( BuildTrace( from, to, radius, hitTriggers, ignore ).Run() );
		}

		public static List<SboxTraceHit> TraceAll( global::Vector3 from, global::Vector3 to, float radius = 0f, bool hitTriggers = false, Sandbox.GameObject ignore = null )
		{
			var list = new List<SboxTraceHit>();
			if ( Scene == null ) return list;
			// s&box API: verify — SceneTrace.RunAll()
			foreach ( var r in BuildTrace( from, to, radius, hitTriggers, ignore ).RunAll() )
				if ( r.Hit ) list.Add( Convert( r ) );
			list.Sort( ( a, b ) => a.Distance.CompareTo( b.Distance ) );
			return list;
		}

		// s&box API: verify — Scene.FindInPhysics(Sphere) / FindInPhysics(BBox)
		public static IEnumerable<Sandbox.GameObject> FindInSphere( global::Vector3 center, float radius )
			=> Scene.FindInPhysics( new global::Sphere( center, radius ) );
		public static IEnumerable<Sandbox.GameObject> FindInBox( global::Vector3 mins, global::Vector3 maxs )
			=> Scene.FindInPhysics( new global::BBox( mins, maxs ) );

		// s&box API: verify — Scene.PhysicsWorld.Gravity
		public static global::Vector3 Gravity
		{
			get => Scene?.PhysicsWorld != null ? Scene.PhysicsWorld.Gravity : new global::Vector3( 0, 0, -850f );
			set { if ( Scene?.PhysicsWorld != null ) Scene.PhysicsWorld.Gravity = value; }
		}

		// s&box API: verify — GameObject.GetBounds()
		public static global::BBox Bounds( Sandbox.GameObject go ) => go.GetBounds();

		// s&box API: verify — Rigidbody.LinearDamping / AngularDamping / Sleeping / PhysicsBody.Mass
		public static float GetLinearDamping( Sandbox.Rigidbody rb ) => rb.LinearDamping;
		public static void SetLinearDamping( Sandbox.Rigidbody rb, float v ) => rb.LinearDamping = v;
		public static float GetAngularDamping( Sandbox.Rigidbody rb ) => rb.AngularDamping;
		public static void SetAngularDamping( Sandbox.Rigidbody rb, float v ) => rb.AngularDamping = v;
		public static float GetMass( Sandbox.Rigidbody rb ) => rb.MassOverride > 0f ? rb.MassOverride : (rb.PhysicsBody != null ? rb.PhysicsBody.Mass : 1f);
		public static void SetMass( Sandbox.Rigidbody rb, float kg ) => rb.MassOverride = kg;
		public static bool IsSleeping( Sandbox.Rigidbody rb ) => rb.PhysicsBody != null && rb.PhysicsBody.Sleeping;
		public static void SetSleeping( Sandbox.Rigidbody rb, bool sleep ) { if ( rb.PhysicsBody != null ) rb.PhysicsBody.Sleeping = sleep; }

		// ---------------- Collisions (ICollisionListener) ----------------
		// s&box API: verify — Collision.Other.GameObject / Collider, Collision.Contact.Point / Normal / Speed
		public static Sandbox.GameObject OtherGameObject( Sandbox.Collision c ) => c.Other.GameObject;
		public static Sandbox.Collider OtherCollider( Sandbox.Collision c ) => c.Other.Collider;
		public static Sandbox.Collider SelfCollider( Sandbox.Collision c ) => c.Self.Collider;
		public static global::Vector3 ContactPoint( Sandbox.Collision c ) => c.Contact.Point;
		public static global::Vector3 ContactNormal( Sandbox.Collision c ) => c.Contact.Normal;
		public static global::Vector3 ContactSpeed( Sandbox.Collision c ) => c.Contact.Speed;
		public static Sandbox.GameObject OtherGameObject( Sandbox.CollisionStop c ) => c.Other.GameObject;
		public static Sandbox.Collider OtherCollider( Sandbox.CollisionStop c ) => c.Other.Collider;

		// ---------------- Input ----------------
		public static bool ActionDown( string action ) => Sandbox.Input.Down( action );
		public static bool ActionPressed( string action ) => Sandbox.Input.Pressed( action );
		public static bool ActionReleased( string action ) => Sandbox.Input.Released( action );
		public static global::Vector3 AnalogMove => Sandbox.Input.AnalogMove;
		// s&box API: verify — Input.MouseDelta (Vector2)
		public static global::Vector2 MouseDelta => Sandbox.Input.MouseDelta;
		// s&box API: verify — Input.Keyboard.Down/Pressed/Released(string)
		public static bool KeyDown( string key ) => Sandbox.Input.Keyboard.Down( key );
		public static bool KeyPressed( string key ) => Sandbox.Input.Keyboard.Pressed( key );
		public static bool KeyReleased( string key ) => Sandbox.Input.Keyboard.Released( key );
		// s&box API: verify — Mouse.Position, Screen.Width/Height
		public static global::Vector2 MousePosition => Sandbox.Mouse.Position;
		public static float ScreenWidth => Sandbox.Screen.Width;
		public static float ScreenHeight => Sandbox.Screen.Height;

		// ---------------- Debug ----------------
		// s&box API: verify — Scene.DebugOverlay.Line(from, to, color, duration)
		public static void DebugLine( global::Vector3 a, global::Vector3 b, global::Color color, float duration )
		{
			var s = Scene;
			if ( s == null ) return;
			s.DebugOverlay.Line( a, b, color, duration );
		}

		// ---------------- Resources ----------------
		public static Sandbox.Model LoadModel( string path ) => string.IsNullOrEmpty( path ) ? null : Sandbox.Model.Load( path );
		public static Sandbox.Material LoadMaterial( string path ) => string.IsNullOrEmpty( path ) ? null : Sandbox.Material.Load( path );
		// s&box API: verify — Texture.Load(string)
		public static Sandbox.Texture LoadTexture( string path ) => string.IsNullOrEmpty( path ) ? null : Sandbox.Texture.Load( path );
		public static Sandbox.SoundFile LoadSound( string path ) => string.IsNullOrEmpty( path ) ? null : Sandbox.SoundFile.Load( path );
		// s&box API: verify — SoundFile.Duration
		public static float SoundDuration( Sandbox.SoundFile f ) => f != null ? f.Duration : 0f;
		// s&box API: verify — Resource.ResourceName, Model.Bounds
		public static string ResourceName( Sandbox.Resource r ) => r?.ResourceName;
		public static global::BBox ModelBounds( Sandbox.Model m ) => m.Bounds;
		public static string BaseName( string path )
		{
			if ( string.IsNullOrEmpty( path ) ) return path;
			int s = System.Math.Max( path.LastIndexOf( '/' ), path.LastIndexOf( '\\' ) );
			string f = s >= 0 ? path.Substring( s + 1 ) : path;
			int d = f.LastIndexOf( '.' );
			return d > 0 ? f.Substring( 0, d ) : f;
		}
		// s&box API: verify — SpotLight.ConeOuter (assumed half-angle in degrees); Unity spotAngle = full angle.
		public static float GetSpotAngle( Sandbox.SpotLight s ) => s.ConeOuter * 2f;
		public static void SetSpotAngle( Sandbox.SpotLight s, float unityAngle )
		{
			s.ConeOuter = unityAngle * 0.5f;
			s.ConeInner = System.Math.Min( s.ConeInner, s.ConeOuter );
		}
		public static int TextureWidth( Sandbox.Texture t ) => t != null ? t.Width : 0;
		public static int TextureHeight( Sandbox.Texture t ) => t != null ? t.Height : 0;

		// ---------------- Sound ----------------
		// s&box API: verify — Sound.PlayFile(SoundFile, volume, pitch, decibels, delay) → SoundHandle
		public static Sandbox.SoundHandle PlaySound( Sandbox.SoundFile file, global::Vector3 position, float volume, float pitch )
		{
			if ( file == null ) return null;
			var h = Sandbox.Sound.PlayFile( file, volume, pitch );
			if ( h != null ) h.Position = position;
			return h;
		}
		public static bool SoundPlaying( Sandbox.SoundHandle h ) => h != null && h.IsPlaying;
		public static void SoundStop( Sandbox.SoundHandle h ) { if ( h != null && h.IsPlaying ) h.Stop(); }
		public static void SoundUpdate( Sandbox.SoundHandle h, global::Vector3 pos, float volume, float pitch )
		{
			if ( h == null ) return;
			h.Position = pos;
			h.Volume = volume;
			h.Pitch = pitch;
		}

		// ---------------- Camera ----------------
		public static global::Vector3 CameraPosition => Scene?.Camera != null ? Scene.Camera.WorldPosition : global::Vector3.Zero;
		public static global::Rotation CameraRotation => Scene?.Camera != null ? Scene.Camera.WorldRotation : global::Rotation.Identity;

		// ---------------- Networking ----------------
		public static bool NetActive => Sandbox.Networking.IsActive;
		public static bool NetIsHost => !Sandbox.Networking.IsActive || Sandbox.Networking.IsHost;
		public static Sandbox.Connection LocalConnection => Sandbox.Connection.Local;
		public static System.Guid LocalConnectionId => Sandbox.Connection.Local != null ? Sandbox.Connection.Local.Id : System.Guid.Empty;
		public static IEnumerable<Sandbox.Connection> AllConnections => Sandbox.Connection.All;

		// s&box API: verify — Networking.CreateLobby(LobbyConfig)
		public static void CreateLobby( int maxPlayers, string name )
		{
			Sandbox.Networking.CreateLobby( new Sandbox.Network.LobbyConfig() { MaxPlayers = maxPlayers, Name = name } );
		}

		// s&box API: verify — GameObject.NetworkSpawn(Connection owner), NetworkMode
		public static void NetworkSpawn( Sandbox.GameObject go, Sandbox.Connection owner ) => go.NetworkSpawn( owner );
		public static void MakeNetworkObject( Sandbox.GameObject go ) => go.NetworkMode = Sandbox.NetworkMode.Object;
		/// <summary>Strictly local object (never included in network snapshots).</summary>
		public static void MakeLocalOnly( Sandbox.GameObject go ) { if ( go != null ) go.NetworkMode = Sandbox.NetworkMode.Never; }

		public static Sandbox.Connection OwnerOf( Sandbox.GameObject go ) => go?.Network.Owner;
		public static bool IsLocallyOwned( Sandbox.GameObject go ) => go != null && (!Sandbox.Networking.IsActive || go.Network.IsOwner);

		// ---------------- Player (built-in PlayerController) ----------------
		// s&box API: verify — PlayerController.WalkSpeed/RunSpeed/JumpSpeed/EyeAngles/EyePosition/Body/UseCameraControls
		public static void SetMoveSpeeds( Sandbox.PlayerController pc, float walk, float run, float jump )
		{
			if ( pc == null ) return;
			pc.WalkSpeed = walk;
			pc.RunSpeed = run;
			pc.JumpSpeed = jump;
		}
		public static global::Angles EyeAngles( Sandbox.PlayerController pc ) => pc != null ? pc.EyeAngles : default;
		public static void SetEyeAngles( Sandbox.PlayerController pc, global::Angles a ) { if ( pc != null ) pc.EyeAngles = a; }
		public static global::Vector3 EyePosition( Sandbox.PlayerController pc ) => pc.EyePosition;
		public static Sandbox.Rigidbody Body( Sandbox.PlayerController pc ) => pc?.Body;
		public static void SetCameraControls( Sandbox.PlayerController pc, bool on ) { if ( pc != null ) pc.UseCameraControls = on; }
		public static void SetInputEnabled( Sandbox.PlayerController pc, bool on ) { if ( pc != null ) pc.UseInputControls = on; }

		public static bool IsGrounded( Sandbox.PlayerController pc ) => pc == null || pc.IsOnGround;

		/// <summary>Angle (degrees) between two rotations.</summary>
		public static float AngleBetween( global::Rotation a, global::Rotation b )
		{
			float d = System.Math.Abs( a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w );
			if ( d >= 1f ) return 0f;
			return (float)(2.0 * System.Math.Acos( d ) * 180.0 / System.Math.PI);
		}

		// ---------------- Log ----------------
		public static void LogInfo( string message ) => Log.Info( message );
		public static void LogWarning( string message ) => Log.Warning( message );
		public static void LogError( string message ) => Log.Error( message );
		static readonly HashSet<string> s_once = new();
		public static void WarnOnce( string key, string message )
		{
			if ( s_once.Add( key ) ) Log.Warning( "[VRC2Sbox] " + message );
		}
		public static void InfoOnce( string key, string message )
		{
			if ( s_once.Add( key ) ) Log.Info( "[VRC2Sbox] " + message );
		}

		// ---------------- Render attributes ----------------
		// s&box API: verify — RenderAttributes.Set( string, GpuBuffer ) exists for structured buffers
		public static void SetRenderAttributeBuffer( Sandbox.RenderAttributes ra, string name, object buffer )
		{
			if ( buffer is Sandbox.GpuBuffer gb ) ra.Set( name, gb );
			else WarnOnce( "ra:" + name, $"shader global '{name}': unsupported value type {buffer?.GetType().Name}" );
		}
	}
}
