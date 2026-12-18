namespace VRC.SDK3.Components
{
	using UnityEngine;
	using VRC.SDKBase;
	using VRC2Sbox;

	/// <summary>VRCPickup: wrapper of <see cref="VrcPickupComponent"/>.</summary>
	public class VRCPickup : VRC_Pickup
	{
		readonly VrcPickupComponent m_P;
		public VRCPickup( VrcPickupComponent p ) { m_P = p; }
		public override Sandbox.Component NativeComponent => m_P;
		public VrcPickupComponent Native => m_P;
		static readonly string[] s_names = { "VRC.SDK3.Components.VRCPickup", "VRC.SDKBase.VRC_Pickup", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		bool Ok => SboxApi.Alive( m_P );

		public override VRCPlayerApi currentPlayer => Ok ? m_P.CurrentPlayer : null;
		public override bool IsHeld => Ok && m_P.IsHeld;
		public override PickupHand currentHand => IsHeld ? PickupHand.Right : PickupHand.None;
		public override bool pickupable { get => Ok && m_P.Pickupable; set { if ( Ok ) { m_P.Pickupable = value; if ( !value ) m_P.Drop(); } } }
		public override bool DisallowTheft { get => Ok && m_P.DisallowTheft; set { if ( Ok ) m_P.DisallowTheft = value; } }
		public override string InteractionText { get => Ok ? m_P.InteractionText : ""; set { if ( Ok ) m_P.InteractionText = value; } }
		public override string UseText { get => Ok ? m_P.UseText : ""; set { if ( Ok ) m_P.UseText = value; } }
		public override AutoHoldMode AutoHold
		{
			get
			{
				if ( !Ok ) return AutoHoldMode.AutoDetect;
				return m_P.AutoHold == "Yes" ? AutoHoldMode.Yes : m_P.AutoHold == "No" ? AutoHoldMode.No : AutoHoldMode.AutoDetect;
			}
			set { if ( Ok ) m_P.AutoHold = value.ToString(); }
		}
		public override float proximity { get => Ok ? m_P.Proximity : 2f; set { if ( Ok ) m_P.Proximity = value; } }
		public override void Drop() { if ( Ok ) m_P.Drop(); }
		public override void Drop( VRCPlayerApi instigator ) { if ( Ok ) m_P.Drop( instigator ); }
	}

	/// <summary>VRCObjectSync: wrapper of <see cref="VrcObjectSyncComponent"/>.</summary>
	public class VRCObjectSync : MonoBehaviour
	{
		readonly VrcObjectSyncComponent m_S;
		public VRCObjectSync( VrcObjectSyncComponent s ) { m_S = s; }
		public override Sandbox.Component NativeComponent => m_S;
		static readonly string[] s_names = { "VRC.SDK3.Components.VRCObjectSync", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		bool Ok => SboxApi.Alive( m_S );
		public bool AllowCollisionOwnershipTransfer { get => Ok && m_S.AllowCollisionOwnershipTransfer; set { if ( Ok ) m_S.AllowCollisionOwnershipTransfer = value; } }
		public void SetKinematic( bool value ) { if ( Ok ) m_S.SetKinematic( value ); }
		public void SetGravity( bool value ) { if ( Ok ) m_S.SetGravity( value ); }
		public void FlagDiscontinuity() { if ( Ok ) m_S.FlagDiscontinuity(); }
		public void Respawn() { if ( Ok ) m_S.Respawn(); }
		public void TeleportTo( Transform targetLocation )
		{
			if ( !Ok || targetLocation is null ) return;
			var t = transform;
			t.position = targetLocation.position;
			t.rotation = targetLocation.rotation;
			m_S.FlagDiscontinuity();
		}
	}

	/// <summary>VRCStation: wrapper of <see cref="VrcStationComponent"/>.</summary>
	public class VRCStation : VRC.SDKBase.VRCStation
	{
		readonly VrcStationComponent m_S;
		public VRCStation( VrcStationComponent s ) { m_S = s; }
		public override Sandbox.Component NativeComponent => m_S;
		static readonly string[] s_names = { "VRC.SDK3.Components.VRCStation", "VRC.SDKBase.VRCStation", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		bool Ok => SboxApi.Alive( m_S );
		public override Mobility PlayerMobility
		{
			get => !Ok ? Mobility.Immobilize : m_S.PlayerMobility == "Mobile" ? Mobility.Mobile : m_S.PlayerMobility == "ImmobilizeForVehicle" ? Mobility.ImmobilizeForVehicle : Mobility.Immobilize;
			set { if ( Ok ) m_S.PlayerMobility = value.ToString(); }
		}
		public override bool canUseStationFromStation { get => Ok && m_S.CanUseStationFromStation; set { if ( Ok ) m_S.CanUseStationFromStation = value; } }
		public override bool disableStationExit { get => Ok && m_S.DisableStationExit; set { if ( Ok ) m_S.DisableStationExit = value; } }
		public override bool seated { get => Ok && m_S.SeatedPose; set { if ( Ok ) m_S.SeatedPose = value; } }
		public override Transform stationEnterPlayerLocation
		{
			get => Ok && SboxApi.Alive( m_S.EntryTransform ) ? UnityEngine.GameObject.Wrap( m_S.EntryTransform ).transform : transform;
			set { if ( Ok ) m_S.EntryTransform = value?.gameObject?.Native; }
		}
		public override Transform stationExitPlayerLocation
		{
			get => Ok && SboxApi.Alive( m_S.ExitTransform ) ? UnityEngine.GameObject.Wrap( m_S.ExitTransform ).transform : transform;
			set { if ( Ok ) m_S.ExitTransform = value?.gameObject?.Native; }
		}
		public override void UseStation( VRCPlayerApi player ) { if ( Ok ) m_S.UseStation( player ); }
		public override void ExitStation( VRCPlayerApi player ) { if ( Ok ) m_S.ExitStation( player ); }
	}

	/// <summary>Mirror: not supported (ghost component).</summary>
	public class VRCMirrorReflection : GhostBehaviour
	{
		public LayerMask m_ReflectLayers = -1;
		public bool m_DisablePixelLights = true;
		public bool TurnOffMirrorOcclusion = true;
	}

	public class VRCSceneDescriptor : VRC_SceneDescriptor { }
}

namespace VRC.SDK3.Components.Video
{
	public enum VideoError { Unknown = 0, InvalidURL = 1, AccessDenied = 2, PlayerError = 3, RateLimited = 4 }
}

namespace VRC.SDK3.Video.Components.Base
{
	using UnityEngine;
	using VRC.SDKBase;
	using VRC2Sbox;

	/// <summary>Video player: not supported (ghost). Calls are accepted, OnVideoError(PlayerError) is sent.</summary>
	public abstract class BaseVRCVideoPlayer : GhostBehaviour
	{
		bool m_Playing;
		float m_Time;
		public bool Loop { get; set; }
		public bool EnableAutomaticResync { get; set; } = true;
		public bool IsPlaying => m_Playing;
		public bool IsReady => false;
		public bool AutoPlay { get; set; }

		void Fail()
		{
			SboxApi.WarnOnce( "video", "VRChat video players are not supported." );
			var go = __Owner?.Native;
			if ( !SboxApi.Alive( go ) ) return;
			foreach ( var h in go.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) )
				if ( h.Started && h.HasEvent( "_onVideoError" ) ) h.Run( "_onVideoError", VRC.SDK3.Components.Video.VideoError.PlayerError );
		}
		public void PlayURL( VRCUrl url ) => Fail();
		public void LoadURL( VRCUrl url ) => Fail();
		public void Play() => Fail();
		public void Pause() => m_Playing = false;
		public void Stop() { m_Playing = false; m_Time = 0f; }
		public float GetTime() => m_Time;
		public void SetTime( float value ) => m_Time = value;
		public float GetDuration() => 0f;
	}
}

namespace VRC.SDK3.Video.Components
{
	public class VRCUnityVideoPlayer : VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer { }
}

namespace VRC.SDK3.Video.Components.AVPro
{
	public class VRCAVProVideoPlayer : VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer { }
}

namespace VRC.SDK3.StringLoading
{
	using VRC.SDKBase;
	using VRC.Udon.Common.Interfaces;

	public interface IVRCStringDownload
	{
		string Result { get; }
		byte[] ResultBytes { get; }
		string Error { get; }
		int ErrorCode { get; }
		VRCUrl Url { get; }
		IUdonEventReceiver UdonBehaviour { get; }
	}

	public static class VRCStringDownloader
	{
		public static void LoadUrl( VRCUrl url, IUdonEventReceiver udonBehaviour = null )
			=> VRC2Sbox.SboxApi.WarnOnce( "stringdl", "VRCStringDownloader is not supported (" + url + ")." );
	}
}

namespace VRC.SDK3.Image
{
	using VRC.SDKBase;
	using VRC.Udon.Common.Interfaces;

	public interface IVRCImageDownload
	{
		string Error { get; }
		UnityEngine.Texture2D Result { get; }
		VRCUrl Url { get; }
		IUdonEventReceiver UdonBehaviour { get; }
	}

	public class TextureInfo
	{
		public bool GenerateMipMaps { get; set; }
		public UnityEngine.FilterMode FilterMode { get; set; }
		public UnityEngine.TextureWrapMode WrapModeU { get; set; }
		public UnityEngine.TextureWrapMode WrapModeV { get; set; }
		public string MaterialProperty { get; set; }
	}

	public class VRCImageDownloader
	{
		public IVRCImageDownload DownloadImage( VRCUrl url, UnityEngine.Material material, IUdonEventReceiver udonBehaviour, TextureInfo textureInfo = null )
		{
			VRC2Sbox.SboxApi.WarnOnce( "imagedl", "VRCImageDownloader is not supported (" + url + ")." );
			return null;
		}
		public void Dispose() { }
	}
}

namespace VRC.SDK3.UdonNetworkCalling
{
	[System.AttributeUsage( System.AttributeTargets.Method )]
	public class NetworkCallableAttribute : System.Attribute
	{
		public int MaxEventsPerSecond { get; }
		public NetworkCallableAttribute() { MaxEventsPerSecond = 5; }
		public NetworkCallableAttribute( int maxEventsPerSecond ) { MaxEventsPerSecond = maxEventsPerSecond; }
	}
}
