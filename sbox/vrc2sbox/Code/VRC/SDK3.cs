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

// ===================================================================================== video players (SPEC §9.9, §9.10)
// Shims of the VRChat SDK3 video components. They delegate to VRC2Sbox.Extensions.Video.VrcVideoPlayerComponent /
// VrcVideoScreenComponent / VrcVideoSpeakerComponent (IUnityWrappable), so GetComponent<BaseVRCVideoPlayer>() works.
// When a world was exported without the video extension the players are "Unsupported" ghosts: the first call then
// creates a VrcVideoPlayerComponent on the owner object.

namespace VRC.SDK3.Components.Video
{
	public enum VideoError { Unknown = 0, InvalidURL = 1, AccessDenied = 2, PlayerError = 3, RateLimited = 4 }
}

namespace VRC.SDK3.Video.Components.Base
{
	using UnityEngine;
	using VRC.SDKBase;
	using VRC2Sbox;
	using VRC2Sbox.Extensions.Video;

	/// <summary>VRChat BaseVRCVideoPlayer: wrapper of <see cref="VrcVideoPlayerComponent"/>.</summary>
	public abstract class BaseVRCVideoPlayer : MonoBehaviour, IGhostComponent
	{
		VrcVideoPlayerComponent m_C;

		protected BaseVRCVideoPlayer() { }
		protected BaseVRCVideoPlayer( VrcVideoPlayerComponent native ) { m_C = native; }

		/// <summary>Kind of native player created in ghost mode.</summary>
		protected abstract VrcVideoPlayerKind __Kind { get; }

		// ---- ghost support (exports without the video extension)
		public GameObject __Owner { get; set; }
		public virtual Component __CloneGhost()
		{
			var c = (BaseVRCVideoPlayer)__ShallowCloneComponent();
			c.m_C = null;
			return c;
		}

		public override Sandbox.Component NativeComponent => SboxApi.Alive( m_C ) ? m_C : null;
		public override Sandbox.GameObject __NativeGameObject => SboxApi.Alive( m_C ) ? m_C.GameObject : __Owner?.Native;

		/// <summary>The native player (created on the owner object for ghosts).</summary>
		public VrcVideoPlayerComponent Native
		{
			get
			{
				if ( SboxApi.Alive( m_C ) ) return m_C;
				var go = __Owner?.Native;
				if ( !SboxApi.Alive( go ) ) return null;
				m_C = SboxApi.GetComponent<VrcVideoPlayerComponent>( go );
				if ( m_C == null )
				{
					m_C = go.Components.Create<VrcVideoPlayerComponent>();
					if ( m_C != null ) m_C.Kind = __Kind;
				}
				return m_C;
			}
		}

		// ---- BaseVRCVideoPlayer API
		public virtual void LoadURL( VRCUrl url ) => Native?.LoadUrl( url?.Get() );
		public virtual void PlayURL( VRCUrl url ) => Native?.PlayUrl( url?.Get() );
		public virtual void Play() => Native?.Play();
		public virtual void Pause() => Native?.Pause();
		public virtual void Stop() => Native?.Stop();
		public virtual void SetTime( float value ) => Native?.Seek( value );
		public virtual float GetTime() => Native?.Time ?? 0f;
		public virtual float GetDuration() => Native?.Duration ?? 0f;
		public virtual bool IsPlaying => Native?.IsPlaying ?? false;
		public virtual bool IsReady => Native?.IsReady ?? false;
		public virtual bool Loop { get => Native?.Loop ?? false; set { var n = Native; if ( n != null ) n.Loop = value; } }
		public virtual bool AutoPlay { get => Native?.AutoPlay ?? false; set { var n = Native; if ( n != null ) n.AutoPlay = value; } }
		public virtual bool EnableAutomaticResync { get => Native?.EnableAutomaticResync ?? true; set { var n = Native; if ( n != null ) n.EnableAutomaticResync = value; } }
		public virtual float AutomaticResyncInterval { get => Native?.AutomaticResyncInterval ?? 10f; set { var n = Native; if ( n != null ) n.AutomaticResyncInterval = value; } }
		public virtual int MaximumResolution { get => Native?.MaximumResolution ?? 720; set { var n = Native; if ( n != null ) n.MaximumResolution = value; } }
		public virtual bool UseLowLatency => Native?.UseLowLatency ?? false;
	}
}

namespace VRC.SDK3.Video.Components
{
	using VRC2Sbox.Extensions.Video;

	/// <summary>VRChat VRCUnityVideoPlayer (Unity VideoPlayer based).</summary>
	public class VRCUnityVideoPlayer : VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer
	{
		public VRCUnityVideoPlayer() { }
		public VRCUnityVideoPlayer( VrcVideoPlayerComponent native ) : base( native ) { }
		protected override VrcVideoPlayerKind __Kind => VrcVideoPlayerKind.Unity;
		static readonly string[] s_names = { "VRC.SDK3.Video.Components.VRCUnityVideoPlayer", "VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;
	}
}

namespace VRC.SDK3.Video.Components.AVPro
{
	using UnityEngine;
	using VRC2Sbox;
	using VRC2Sbox.Extensions.Video;

	/// <summary>VRChat VRCAVProVideoPlayer (AVPro based: streams, low latency).</summary>
	public class VRCAVProVideoPlayer : VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer
	{
		public VRCAVProVideoPlayer() { }
		public VRCAVProVideoPlayer( VrcVideoPlayerComponent native ) : base( native ) { }
		protected override VrcVideoPlayerKind __Kind => VrcVideoPlayerKind.AVPro;
		static readonly string[] s_names = { "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer", "VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;
	}

	/// <summary>VRChat VRCAVProVideoScreen: wrapper of <see cref="VrcVideoScreenComponent"/>.</summary>
	public class VRCAVProVideoScreen : MonoBehaviour
	{
		readonly VrcVideoScreenComponent m_S;
		public VRCAVProVideoScreen( VrcVideoScreenComponent native ) { m_S = native; }
		public override Sandbox.Component NativeComponent => m_S;
		public VrcVideoScreenComponent Native => m_S;
		static readonly string[] s_names = { "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoScreen", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		bool Ok => SboxApi.Alive( m_S );
		public VRCAVProVideoPlayer VideoPlayer => Ok && SboxApi.Alive( m_S.Player ) ? Component.WrapNative( m_S.Player ) as VRCAVProVideoPlayer : null;
		public int MaterialIndex { get => Ok ? m_S.MaterialIndex : 0; set { if ( Ok ) m_S.MaterialIndex = value; } }
		public string TextureProperty { get => Ok ? m_S.TextureProperty : "_MainTex"; set { if ( Ok ) m_S.TextureProperty = value; } }
		public bool UseSharedMaterial { get => Ok && m_S.UseSharedMaterial; set { if ( Ok ) m_S.UseSharedMaterial = value; } }
	}

	/// <summary>VRChat VRCAVProVideoSpeaker: wrapper of <see cref="VrcVideoSpeakerComponent"/>.</summary>
	public class VRCAVProVideoSpeaker : MonoBehaviour
	{
		// VRChat SDK: verify — ChannelMode member order (the exporter also writes the name, which the runtime uses).
		public enum ChannelMode { MonoLeft = 0, MonoRight = 1, StereoMix = 2, Three = 3, Four = 4, Five = 5, Six = 6, Seven = 7, Eight = 8 }

		readonly VrcVideoSpeakerComponent m_S;
		public VRCAVProVideoSpeaker( VrcVideoSpeakerComponent native ) { m_S = native; }
		public override Sandbox.Component NativeComponent => m_S;
		public VrcVideoSpeakerComponent Native => m_S;
		static readonly string[] s_names = { "VRC.SDK3.Video.Components.AVPro.VRCAVProVideoSpeaker", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		bool Ok => SboxApi.Alive( m_S );
		public VRCAVProVideoPlayer VideoPlayer => Ok && SboxApi.Alive( m_S.Player ) ? Component.WrapNative( m_S.Player ) as VRCAVProVideoPlayer : null;
		public ChannelMode Mode
		{
			get
			{
				if ( !Ok ) return ChannelMode.StereoMix;
				if ( System.Enum.TryParse<ChannelMode>( m_S.Mode, true, out var m ) ) return m;
				return m_S.ModeValue >= 0 ? (ChannelMode)m_S.ModeValue : ChannelMode.StereoMix;
			}
			set { if ( Ok ) { m_S.Mode = value.ToString(); m_S.ModeValue = (int)value; } }
		}
	}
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
