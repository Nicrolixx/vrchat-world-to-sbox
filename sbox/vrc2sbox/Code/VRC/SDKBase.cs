namespace VRC.SDKBase
{
	// usings INSIDE the namespace (take precedence over s&box's global usings)
	using System.Collections.Generic;
	using UnityEngine;
	using VRC2Sbox;

	public enum VRCInputMethod
	{
		Keyboard = 0, Mouse = 1, Controller = 2, Gaze = 3, Vive = 5, Oculus = 6, ViveXr = 7, Index = 10,
		HPMotionController = 11, Osc = 12, QuestHands = 13, Generic = 14, Touch = 15, OpenXRGeneric = 16, Pico = 17, SteamVR2 = 18
	}

	public class VRCUrl
	{
		readonly string m_Url;
		public VRCUrl( string url ) { m_Url = url ?? ""; }
		public static VRCUrl Empty => new VRCUrl( "" );
		public string Get() => m_Url;
		public override string ToString() => m_Url;
		public override bool Equals( object obj ) => obj is VRCUrl u && u.m_Url == m_Url;
		public override int GetHashCode() => m_Url.GetHashCode();
		public static bool IsNullOrEmpty( VRCUrl url ) => url == null || string.IsNullOrEmpty( url.m_Url );
	}

	public static class Utilities
	{
		public static bool IsValid( object obj )
		{
			if ( obj == null ) return false;
			if ( obj is UnityEngine.Object uo ) return uo.__IsAlive;
			if ( obj is VRCPlayerApi p ) return p.IsValid();
			return true;
		}
		public static void ShuffleArray( int[] array )
		{
			if ( array == null ) return;
			for ( int i = array.Length - 1; i > 0; i-- )
			{
				int j = UnityEngine.Random.Range( 0, i + 1 );
				int t = array[i]; array[i] = array[j]; array[j] = t;
			}
		}
	}

	/// <summary>VRChat player, backed by the VrcNet registry and the matching pawn (VrcPlayer).</summary>
	public class VRCPlayerApi
	{
		public enum TrackingDataType { Head = 0, LeftHand = 1, RightHand = 2, Origin = 3, AvatarRoot = 4 }

		public struct TrackingData
		{
			public Vector3 position;
			public Quaternion rotation;
			public TrackingData( Vector3 position, Quaternion rotation ) { this.position = position; this.rotation = rotation; }
		}

		int m_Id;
		string m_Name;
		string m_Conn;
		bool m_IsLocal;
		bool m_Valid = true;
		readonly Dictionary<string, string> m_Tags = new();

		// Parameters stored for remote players / before the pawn is created
		float m_VoiceGain = 15f, m_VoiceNear = 0f, m_VoiceFar = 25f, m_VoiceVolRadius = 0f;
		float m_AvatarGain = 10f, m_AvatarNear = 40f, m_AvatarFar = 40f, m_AvatarVolRadius = 40f;
		bool m_VoiceLowpass = true;
		float m_EyeHeight = 1.6f;
		float m_MaxHp = 100f, m_Hp = 100f;

		protected VRCPlayerApi() { }

		public static VRCPlayerApi __Create( int id, string name, string conn, bool isLocal )
			=> new VRCPlayerApi { m_Id = id, m_Name = name ?? "Player", m_Conn = conn, m_IsLocal = isLocal };
		public string __ConnectionKey => m_Conn;
		public void __SetName( string n ) { if ( !string.IsNullOrEmpty( n ) ) m_Name = n; }
		public void __Invalidate() => m_Valid = false;

		public int playerId => m_Id;
		public string displayName => m_Name;
		public bool isLocal => m_IsLocal;
		public bool isMaster => m_Valid && VrcNet.MasterId == m_Id;
		public bool isInstanceOwner => isMaster;
		public bool isModerator => false;
		public bool isSuper => false;
		public bool isSuspended => false;

		public bool IsValid() => m_Valid;
		public static bool IsValid( VRCPlayerApi player ) => player != null && player.m_Valid;

		VrcPlayer Pawn => m_Valid ? VrcPlayer.Find( this ) : null;
		bool LocalPawn( out VrcPlayer p ) { p = Pawn; return m_IsLocal && p != null; }

		// ---------------- Statics ----------------
		public static List<VRCPlayerApi> AllPlayers => new List<VRCPlayerApi>( VrcNet.Players );
		public static int GetPlayerCount() => VrcNet.PlayerCount;
		public static VRCPlayerApi[] GetPlayers( VRCPlayerApi[] players )
		{
			var list = new List<VRCPlayerApi>( VrcNet.Players );
			if ( players == null ) return list.ToArray();
			int n = System.Math.Min( players.Length, list.Count );
			for ( int i = 0; i < n; i++ ) players[i] = list[i];
			return players;
		}
		public static VRCPlayerApi GetPlayerById( int playerId ) => VrcNet.GetPlayer( playerId );
		public static int GetPlayerId( VRCPlayerApi player ) => player?.playerId ?? -1;

		// ---------------- Positions ----------------
		public Vector3 GetPosition()
		{
			var p = Pawn;
			return p != null ? VrcSpace.ToUnityPos( p.WorldPosition ) : Vector3.zero;
		}
		public Quaternion GetRotation()
		{
			var p = Pawn;
			return p != null ? VrcSpace.ToUnityRot( p.YawRotation ) : Quaternion.identity;
		}
		public Vector3 GetVelocity()
		{
			var p = Pawn;
			return p != null ? VrcSpace.ToUnityVel( p.Velocity ) : Vector3.zero;
		}
		public void SetVelocity( Vector3 velocity )
		{
			if ( LocalPawn( out var p ) ) p.Velocity = VrcSpace.ToSboxVel( velocity );
		}
		public bool IsPlayerGrounded() { var p = Pawn; return p == null || p.IsGrounded; }

		public TrackingData GetTrackingData( TrackingDataType tt )
		{
			var p = Pawn;
			if ( p == null ) return new TrackingData( Vector3.zero, Quaternion.identity );
			Vector3 headPos = VrcSpace.ToUnityPos( p.EyePosition );
			Quaternion headRot = VrcSpace.ToUnityRot( p.EyeRotation );
			switch ( tt )
			{
				case TrackingDataType.Head: return new TrackingData( headPos, headRot );
				case TrackingDataType.LeftHand: return new TrackingData( headPos + headRot * new Vector3( -0.2f, -0.3f, 0.35f ), headRot );
				case TrackingDataType.RightHand: return new TrackingData( headPos + headRot * new Vector3( 0.2f, -0.3f, 0.35f ), headRot );
				default: return new TrackingData( GetPosition(), GetRotation() );
			}
		}

		public Vector3 GetBonePosition( HumanBodyBones bone )
		{
			if ( Pawn == null ) return Vector3.zero;
			switch ( bone )
			{
				case HumanBodyBones.Head: case HumanBodyBones.Neck: case HumanBodyBones.LeftEye: case HumanBodyBones.RightEye: case HumanBodyBones.Jaw:
					return GetTrackingData( TrackingDataType.Head ).position;
				case HumanBodyBones.LeftHand: case HumanBodyBones.LeftLowerArm: return GetTrackingData( TrackingDataType.LeftHand ).position;
				case HumanBodyBones.RightHand: case HumanBodyBones.RightLowerArm: return GetTrackingData( TrackingDataType.RightHand ).position;
				case HumanBodyBones.LeftFoot: case HumanBodyBones.RightFoot: case HumanBodyBones.LeftToes: case HumanBodyBones.RightToes:
					return GetPosition();
				case HumanBodyBones.Hips: return GetPosition() + Vector3.up * 0.9f;
				case HumanBodyBones.Chest: case HumanBodyBones.UpperChest: return GetPosition() + Vector3.up * 1.25f;
				case HumanBodyBones.Spine: return GetPosition() + Vector3.up * 1.05f;
			}
			return GetPosition() + Vector3.up * 1.0f;
		}
		public Quaternion GetBoneRotation( HumanBodyBones bone )
		{
			if ( bone == HumanBodyBones.Head || bone == HumanBodyBones.Neck ) return GetTrackingData( TrackingDataType.Head ).rotation;
			return GetRotation();
		}

		public void TeleportTo( Vector3 teleportPos, Quaternion teleportRot )
			=> VrcNet.Teleport( this, VrcSpace.ToSboxPos( teleportPos ), VrcSpace.ToSboxRot( teleportRot ) );
		public void TeleportTo( Vector3 teleportPos, Quaternion teleportRot, VRC_SceneDescriptor.SpawnOrientation teleportOrientation )
			=> TeleportTo( teleportPos, teleportRot );
		public void TeleportTo( Vector3 teleportPos, Quaternion teleportRot, VRC_SceneDescriptor.SpawnOrientation teleportOrientation, bool lerpOnRemote )
			=> TeleportTo( teleportPos, teleportRot );

		public void Respawn() { if ( LocalPawn( out var p ) ) p.Respawn( true ); }
		public void Respawn( int spawnIndex ) => Respawn();

		public bool IsUserInVR() => false;
		public bool IsOwner( GameObject obj ) => obj is not null && m_Valid && VrcNet.GetOwnerId( obj.Native ) == m_Id;

		// ---------------- Locomotion (local player only, like VRChat) ----------------
		public void SetWalkSpeed( float speed = 2f ) { if ( LocalPawn( out var p ) ) p.SetWalkSpeed( speed ); }
		public float GetWalkSpeed() => Pawn?.WalkSpeed ?? 2f;
		public void SetRunSpeed( float speed = 4f ) { if ( LocalPawn( out var p ) ) p.SetRunSpeed( speed ); }
		public float GetRunSpeed() => Pawn?.RunSpeed ?? 4f;
		public void SetStrafeSpeed( float speed = 2f ) { if ( LocalPawn( out var p ) ) p.SetStrafeSpeed( speed ); }
		public float GetStrafeSpeed() => Pawn?.StrafeSpeed ?? 2f;
		public void SetJumpImpulse( float impulse = 3f ) { if ( LocalPawn( out var p ) ) p.SetJumpImpulse( impulse ); }
		public float GetJumpImpulse() => Pawn?.JumpImpulse ?? 3f;
		public void SetGravityStrength( float strength = 1f ) { if ( LocalPawn( out var p ) ) p.SetGravityStrength( strength ); }
		public float GetGravityStrength() => Pawn?.GravityStrength ?? 1f;
		public void Immobilize( bool immobile ) { if ( LocalPawn( out var p ) ) p.SetImmobilized( immobile ); }
		public void UseLegacyLocomotion() { }
		public void UseAttachedStation()
			=> SboxApi.WarnOnce( "useattached", "VRCPlayerApi.UseAttachedStation: use VRCStation.UseStation." );
		public void EnablePickups( bool enable ) { if ( LocalPawn( out var p ) ) p.SetPickupsEnabled( enable ); }
		public VRC_Pickup GetPickupInHand( VRC_Pickup.PickupHand hand )
		{
			if ( hand != VRC_Pickup.PickupHand.Right ) return null;
			foreach ( var pk in VrcPickupComponent.All )
				if ( SboxApi.Alive( pk ) && pk.HolderPlayerId == m_Id ) return UnityEngine.Component.WrapNative( pk ) as VRC_Pickup;
			return null;
		}
		public void PlayHapticEventInHand( VRC_Pickup.PickupHand hand, float duration, float amplitude, float frequency ) { }

		// ---------------- Tags ----------------
		public void SetPlayerTag( string tagName, string tagValue ) { if ( tagName != null ) m_Tags[tagName] = tagValue; }
		public string GetPlayerTag( string tagName ) => tagName != null && m_Tags.TryGetValue( tagName, out var v ) ? v : null;
		public void ClearPlayerTags() => m_Tags.Clear();

		// ---------------- Audio (stored, no effect) ----------------
		public void SetVoiceGain( float gain ) => m_VoiceGain = gain;
		public float GetVoiceGain() => m_VoiceGain;
		public void SetVoiceDistanceNear( float near ) => m_VoiceNear = near;
		public float GetVoiceDistanceNear() => m_VoiceNear;
		public void SetVoiceDistanceFar( float far ) => m_VoiceFar = far;
		public float GetVoiceDistanceFar() => m_VoiceFar;
		public void SetVoiceVolumetricRadius( float radius ) => m_VoiceVolRadius = radius;
		public float GetVoiceVolumetricRadius() => m_VoiceVolRadius;
		public void SetVoiceLowpass( bool enabled ) => m_VoiceLowpass = enabled;
		public bool GetVoiceLowpass() => m_VoiceLowpass;
		public void SetAvatarAudioGain( float gain ) => m_AvatarGain = gain;
		public float GetAvatarAudioGain() => m_AvatarGain;
		public void SetAvatarAudioNearRadius( float d ) => m_AvatarNear = d;
		public float GetAvatarAudioNearRadius() => m_AvatarNear;
		public void SetAvatarAudioFarRadius( float d ) => m_AvatarFar = d;
		public float GetAvatarAudioFarRadius() => m_AvatarFar;
		public void SetAvatarAudioVolumetricRadius( float d ) => m_AvatarVolRadius = d;
		public float GetAvatarAudioVolumetricRadius() => m_AvatarVolRadius;
		public void SetAvatarAudioForceSpatial( bool force ) { }
		public bool GetAvatarAudioForceSpatial() => false;
		public void SetAvatarAudioCustomCurve( bool allow ) { }
		public bool GetAvatarAudioCustomCurve() => false;

		// ---------------- Avatar ----------------
		public float GetAvatarEyeHeightAsMeters() => m_EyeHeight;
		public void SetAvatarEyeHeightByMeters( float height ) => m_EyeHeight = height;
		public void SetAvatarEyeHeightByMultiplier( float multiplier ) => m_EyeHeight = 1.6f * multiplier;
		public float GetAvatarEyeHeightMinimumAsMeters() => 0.2f;
		public float GetAvatarEyeHeightMaximumAsMeters() => 5f;
		public void SetAvatarEyeHeightMinimumByMeters( float h ) { }
		public void SetAvatarEyeHeightMaximumByMeters( float h ) { }
		public bool GetManualAvatarScalingAllowed() => false;
		public void SetManualAvatarScalingAllowed( bool enabled ) { }

		// ---------------- Combat (legacy, stubs) ----------------
		public void CombatSetup() { }
		public void CombatSetMaxHitpoints( float maxHp ) { m_MaxHp = maxHp; m_Hp = maxHp; }
		public float CombatGetCurrentHitpoints() => m_Hp;
		public void CombatSetCurrentHitpoints( float hp ) => m_Hp = Mathf.Clamp( hp, 0f, m_MaxHp );
		public void CombatSetRespawn( bool respawnOnDeath, float respawnTimer, Transform respawnLocation ) { }
		public void CombatSetDamageGraphic( GameObject damageGraphic ) { }
		public object CombatGetDestructible() => null;

		public override string ToString() => "[" + m_Id + "] " + m_Name;
	}

	public static class Networking
	{
		public static VRCPlayerApi LocalPlayer => VrcNet.LocalPlayer;
		public static bool IsMaster => VrcNet.LocalPlayer?.isMaster ?? true;
		public static VRCPlayerApi Master => VrcNet.Master;
		public static bool IsInstanceOwner => IsMaster;
		public static bool IsNetworkSettled => VrcNet.LocalPlayerId >= 0;
		public static bool IsClogged => false;

		public static bool IsOwner( GameObject obj ) => obj is not null && VrcNet.IsLocalOwner( obj.Native );
		public static bool IsOwner( VRCPlayerApi player, GameObject obj ) => player != null && obj is not null && VrcNet.GetOwnerId( obj.Native ) == player.playerId;
		public static VRCPlayerApi GetOwner( GameObject obj ) => obj is null ? null : VrcNet.GetOwner( obj.Native );
		public static void SetOwner( VRCPlayerApi player, GameObject obj ) { if ( obj is not null ) VrcNet.SetOwner( player, obj.Native ); }
		public static bool IsObjectReady( GameObject obj ) => obj is not null;
		public static string GetUniqueName( GameObject obj )
		{
			if ( obj is null ) return "";
			var parts = new List<string>();
			var t = obj.transform;
			while ( t is not null ) { parts.Insert( 0, t.name ); t = t.parent; }
			return "/" + string.Join( "/", parts );
		}

		public static double GetServerTimeInSeconds() => VrcNet.ServerTimeSeconds;
		public static int GetServerTimeInMilliseconds() => (int)(long)(VrcNet.ServerTimeSeconds * 1000.0);
		public static System.DateTime GetNetworkDateTime() => System.DateTime.UtcNow;
		public static double CalculateServerDeltaTime( double timeInSeconds, double previousTimeInSeconds ) => timeInSeconds - previousTimeInSeconds;
		public static float SimulationTime( GameObject obj ) => UnityEngine.Time.realtimeSinceStartup;
		public static float SimulationTime( VRCPlayerApi player ) => UnityEngine.Time.realtimeSinceStartup;
	}

	/// <summary>VRC_Pickup base (SDK): the concrete implementation is VRC.SDK3.Components.VRCPickup.</summary>
	public abstract class VRC_Pickup : MonoBehaviour
	{
		public enum PickupHand { None = 0, Left = 1, Right = 2 }
		public enum AutoHoldMode { AutoDetect = 0, Yes = 1, No = 2 }
		public enum PickupOrientation { Any = 0, Grip = 1, Gun = 2 }

		public abstract VRCPlayerApi currentPlayer { get; }
		public abstract bool IsHeld { get; }
		public abstract PickupHand currentHand { get; }
		public abstract bool pickupable { get; set; }
		public abstract bool DisallowTheft { get; set; }
		public abstract string InteractionText { get; set; }
		public abstract string UseText { get; set; }
		public abstract AutoHoldMode AutoHold { get; set; }
		public abstract float proximity { get; set; }
		public PickupOrientation orientation { get; set; }
		public float ThrowVelocityBoostMinSpeed { get; set; } = 1f;
		public float ThrowVelocityBoostScale { get; set; } = 1f;
		public bool allowManipulationWhenEquipped { get; set; }
		public Transform ExactGun { get; set; }
		public Transform ExactGrip { get; set; }
		public abstract void Drop();
		public abstract void Drop( VRCPlayerApi instigator );
		public void GenerateHapticEvent( float duration = 0.25f, float strength = 0.5f, float frequency = 0.5f ) { }
		public void PlayHaptics() { }
	}

	/// <summary>VRCStation base (SDK): the concrete implementation is VRC.SDK3.Components.VRCStation.</summary>
	public abstract class VRCStation : MonoBehaviour
	{
		public enum Mobility { Mobile = 0, Immobilize = 1, ImmobilizeForVehicle = 2 }
		public abstract Mobility PlayerMobility { get; set; }
		public abstract bool canUseStationFromStation { get; set; }
		public abstract bool disableStationExit { get; set; }
		public abstract bool seated { get; set; }
		public abstract Transform stationEnterPlayerLocation { get; set; }
		public abstract Transform stationExitPlayerLocation { get; set; }
		public abstract void UseStation( VRCPlayerApi player );
		public abstract void ExitStation( VRCPlayerApi player );
	}

	public class VRC_SceneDescriptor : MonoBehaviour
	{
		public enum SpawnOrientation { Default = 0, AlignPlayerWithSpawnPoint = 1, AlignRoomWithSpawnPoint = 2 }
		public enum SpawnOrder { First = 0, Sequential = 1, Random = 2, Demo = 3 }
		public float RespawnHeightY => VrcWorldRuntime.RespawnHeight;
		public Transform[] spawns
		{
			get
			{
				var r = new List<Transform>();
				foreach ( var s in VrcWorldRuntime.Spawns ) if ( SboxApi.Alive( s ) ) r.Add( UnityEngine.GameObject.Wrap( s ).transform );
				return r.ToArray();
			}
		}
	}

	public static class InputManager
	{
		public static VRCInputMethod GetLastUsedInputMethod() => VRCInputMethod.Keyboard;
		public static bool IsUsingHandController() => false;
		public static void EnableObjectHighlight( GameObject obj, bool enable ) { }
		public static void EnableObjectHighlight( Renderer r, bool enable ) { }
		public static float GetMouseSensitivity() => 1f;
	}
}
