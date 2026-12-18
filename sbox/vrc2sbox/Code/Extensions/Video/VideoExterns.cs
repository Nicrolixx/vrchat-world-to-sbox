using System;
using VRC2Sbox.Udon;
using BasePlayer = VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer;
using ScreenT = VRC.SDK3.Video.Components.AVPro.VRCAVProVideoScreen;
using SpeakerT = VRC.SDK3.Video.Components.AVPro.VRCAVProVideoSpeaker;

namespace VRC2Sbox.Extensions.Video
{
	/// <summary>
	/// Udon VM externs of the VRChat video components (SPEC §9.8, §9.10). Every BaseVRCVideoPlayer member is registered
	/// under the three declaring types Udon may use: BaseVRCVideoPlayer, VRCUnityVideoPlayer and VRCAVProVideoPlayer.
	/// </summary>
	public sealed class VideoExternProvider : IUdonExternProvider
	{
		public const string Base = "VRCSDK3VideoComponentsBaseBaseVRCVideoPlayer";
		public const string Unity = "VRCSDK3VideoComponentsVRCUnityVideoPlayer";
		public const string AVPro = "VRCSDK3VideoComponentsAVProVRCAVProVideoPlayer";
		public const string Screen = "VRCSDK3VideoComponentsAVProVRCAVProVideoScreen";
		public const string Speaker = "VRCSDK3VideoComponentsAVProVRCAVProVideoSpeaker";
		public const string ChannelMode = "VRCSDK3VideoComponentsAVProVRCAVProVideoSpeakerChannelMode";
		public const string VideoError = "VRCSDK3ComponentsVideoVideoError";

		const string Void = UdonExterns.Void, Bool = UdonExterns.Bool, Float = UdonExterns.Float, Int = UdonExterns.Int,
			Str = UdonExterns.Str, Obj = UdonExterns.Obj, Url = UdonExterns.Url, GO = UdonExterns.GO, TR = UdonExterns.TR;

		/// <summary>Number of signatures registered by the last call (diagnostics / tests).</summary>
		public static int Count { get; private set; }

		static void Reg( string type, string method, string ret, int arity, Action<UdonVm, uint[]> fn, params string[] ps )
		{
			UdonExterns.Register( UdonExternSignature.Build( type, method, ret, ps ), arity, fn );
			Count++;
		}

		static BasePlayer P( UdonVm vm, uint a ) => vm[a] as BasePlayer ?? vm.Get<BasePlayer>( a );

		static string UrlOf( object v ) => v switch
		{
			VRC.SDKBase.VRCUrl u => u.Get(),
			string s => s,
			_ => v?.ToString(),
		};

		public void RegisterExterns()
		{
			Count = 0;
			VrcVideoPlayerComponent.EnsureEventParams();
			foreach ( var T in new[] { Base, Unity, AVPro } )
			{
				Reg( T, "LoadURL", Void, 2, ( vm, a ) => P( vm, a[0] )?.LoadURL( new VRC.SDKBase.VRCUrl( UrlOf( vm[a[1]] ) ) ), Url );
				Reg( T, "PlayURL", Void, 2, ( vm, a ) => P( vm, a[0] )?.PlayURL( new VRC.SDKBase.VRCUrl( UrlOf( vm[a[1]] ) ) ), Url );
				Reg( T, "Play", Void, 1, ( vm, a ) => P( vm, a[0] )?.Play() );
				Reg( T, "Pause", Void, 1, ( vm, a ) => P( vm, a[0] )?.Pause() );
				Reg( T, "Stop", Void, 1, ( vm, a ) => P( vm, a[0] )?.Stop() );
				Reg( T, "SetTime", Void, 2, ( vm, a ) => P( vm, a[0] )?.SetTime( vm.GetFloat( a[1] ) ), Float );
				Reg( T, "GetTime", Float, 2, ( vm, a ) => vm.Set( a[1], P( vm, a[0] )?.GetTime() ?? 0f ) );
				Reg( T, "GetDuration", Float, 2, ( vm, a ) => vm.Set( a[1], P( vm, a[0] )?.GetDuration() ?? 0f ) );
				Reg( T, "get_IsPlaying", Bool, 2, ( vm, a ) => vm.Set( a[1], P( vm, a[0] )?.IsPlaying ?? false ) );
				Reg( T, "get_IsReady", Bool, 2, ( vm, a ) => vm.Set( a[1], P( vm, a[0] )?.IsReady ?? false ) );
				Reg( T, "get_Loop", Bool, 2, ( vm, a ) => vm.Set( a[1], P( vm, a[0] )?.Loop ?? false ) );
				Reg( T, "set_Loop", Void, 2, ( vm, a ) => { var p = P( vm, a[0] ); if ( p != null ) p.Loop = vm.GetBool( a[1] ); }, Bool );
				Reg( T, "get_AutoPlay", Bool, 2, ( vm, a ) => vm.Set( a[1], P( vm, a[0] )?.AutoPlay ?? false ) );
				Reg( T, "set_AutoPlay", Void, 2, ( vm, a ) => { var p = P( vm, a[0] ); if ( p != null ) p.AutoPlay = vm.GetBool( a[1] ); }, Bool );
				Reg( T, "get_EnableAutomaticResync", Bool, 2, ( vm, a ) => vm.Set( a[1], P( vm, a[0] )?.EnableAutomaticResync ?? true ) );
				Reg( T, "set_EnableAutomaticResync", Void, 2, ( vm, a ) => { var p = P( vm, a[0] ); if ( p != null ) p.EnableAutomaticResync = vm.GetBool( a[1] ); }, Bool );
				Reg( T, "get_AutomaticResyncInterval", Float, 2, ( vm, a ) => vm.Set( a[1], P( vm, a[0] )?.AutomaticResyncInterval ?? 10f ) );
				Reg( T, "set_AutomaticResyncInterval", Void, 2, ( vm, a ) => { var p = P( vm, a[0] ); if ( p != null ) p.AutomaticResyncInterval = vm.GetFloat( a[1] ); }, Float );
				Reg( T, "get_MaximumResolution", Int, 2, ( vm, a ) => vm.Set( a[1], P( vm, a[0] )?.MaximumResolution ?? 720 ) );
				Reg( T, "set_MaximumResolution", Void, 2, ( vm, a ) => { var p = P( vm, a[0] ); if ( p != null ) p.MaximumResolution = vm.GetInt( a[1] ); }, Int );
				Reg( T, "get_UseLowLatency", Bool, 2, ( vm, a ) => vm.Set( a[1], P( vm, a[0] )?.UseLowLatency ?? false ) );
				RegisterBehaviour( T );
			}

			// VRCAVProVideoScreen / VRCAVProVideoSpeaker
			Reg( Screen, "get_VideoPlayer", AVPro, 2, ( vm, a ) => vm.Set( a[1], (vm[a[0]] as ScreenT)?.VideoPlayer ) );
			Reg( Screen, "get_MaterialIndex", Int, 2, ( vm, a ) => vm.Set( a[1], (vm[a[0]] as ScreenT)?.MaterialIndex ?? 0 ) );
			Reg( Screen, "get_TextureProperty", Str, 2, ( vm, a ) => vm.Set( a[1], (vm[a[0]] as ScreenT)?.TextureProperty ) );
			Reg( Screen, "get_UseSharedMaterial", Bool, 2, ( vm, a ) => vm.Set( a[1], (vm[a[0]] as ScreenT)?.UseSharedMaterial ?? false ) );
			RegisterBehaviour( Screen );
			Reg( Speaker, "get_VideoPlayer", AVPro, 2, ( vm, a ) => vm.Set( a[1], (vm[a[0]] as SpeakerT)?.VideoPlayer ) );
			Reg( Speaker, "get_Mode", ChannelMode, 2, ( vm, a ) => vm.Set( a[1], (int)((vm[a[0]] as SpeakerT)?.Mode ?? SpeakerT.ChannelMode.StereoMix) ) );
			RegisterBehaviour( Speaker );

			// VideoError (enums are ints in the VM)
			Reg( VideoError, "ToString", Str, 2, ( vm, a ) => vm.Set( a[1], ErrorName( vm[a[0]] ) ) );
			Reg( VideoError, "op_Equality", Bool, 3, ( vm, a ) => vm.Set( a[2], UdonNum.ToInt32Loose( vm[a[0]] ) == UdonNum.ToInt32Loose( vm[a[1]] ) ), VideoError, VideoError );
			Reg( VideoError, "op_Inequality", Bool, 3, ( vm, a ) => vm.Set( a[2], UdonNum.ToInt32Loose( vm[a[0]] ) != UdonNum.ToInt32Loose( vm[a[1]] ) ), VideoError, VideoError );
			Reg( VideoError, "Equals", Bool, 3, ( vm, a ) => vm.Set( a[2], vm[a[1]] != null && UdonNum.ToInt32Loose( vm[a[0]] ) == UdonNum.ToInt32Loose( vm[a[1]] ) ), Obj );
			Reg( VideoError, "GetHashCode", Int, 2, ( vm, a ) => vm.Set( a[1], UdonNum.ToInt32Loose( vm[a[0]] ) ) );
		}

		static string ErrorName( object v )
		{
			int i = v == null ? 0 : UdonNum.ToInt32Loose( v );
			return i >= 0 && i <= 4 ? ((VRC.SDK3.Components.Video.VideoError)i).ToString() : i.ToString();
		}

		/// <summary>Behaviour members (the VM's hierarchy walk doesn't know these declaring types).</summary>
		static void RegisterBehaviour( string T )
		{
			Reg( T, "get_enabled", Bool, 2, ( vm, a ) => vm.Set( a[1], vm[a[0]] is UnityEngine.Behaviour b && b.enabled ) );
			Reg( T, "set_enabled", Void, 2, ( vm, a ) => { if ( vm[a[0]] is UnityEngine.Behaviour b ) b.enabled = vm.GetBool( a[1] ); }, Bool );
			Reg( T, "get_gameObject", GO, 2, ( vm, a ) => vm.Set( a[1], (vm[a[0]] as UnityEngine.Component)?.gameObject ) );
			Reg( T, "get_transform", TR, 2, ( vm, a ) => vm.Set( a[1], (vm[a[0]] as UnityEngine.Component)?.transform ) );
			Reg( T, "get_name", Str, 2, ( vm, a ) => vm.Set( a[1], (vm[a[0]] as UnityEngine.Component)?.name ) );
		}
	}
}
