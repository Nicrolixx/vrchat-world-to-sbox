using System;
using V3T = UnityEngine.Vector3;
using QT = UnityEngine.Quaternion;
using GOT = UnityEngine.GameObject;
using PlayerT = VRC.SDKBase.VRCPlayerApi;

namespace VRC2Sbox.Udon;

// VRChat : VRCPlayerApi, Networking, Utilities, UdonBehaviour / IUdonEventReceiver, VRCPickup, VRCObjectSync, VRCStation, VRCUrl
public static partial class UdonExterns
{
	static void RegisterVrc()
	{
		RegisterPlayerApi();
		RegisterNetworking();
		RegisterEventReceiver();
		RegisterVrcComponents();
	}

	static void RegisterPlayerApi()
	{
		const string T = Player;
		const string TD = "VRCSDKBaseVRCPlayerApiTrackingData", TDT = "VRCSDKBaseVRCPlayerApiTrackingDataType";
		const string Bones = "UnityEngineHumanBodyBones", Orient = "VRCSDKBaseVRC_SceneDescriptorSpawnOrientation";
		const string Hand = "VRCSDKBaseVRC_PickupPickupHand";

		G<PlayerT, string>( T, "displayName", Str, p => p.displayName );
		G<PlayerT, int>( T, "playerId", Int, p => p.playerId );
		G<PlayerT, bool>( T, "isLocal", Bool, p => p.isLocal );
		G<PlayerT, bool>( T, "isMaster", Bool, p => p.isMaster );
		G<PlayerT, bool>( T, "isInstanceOwner", Bool, p => p.isMaster );
		G<PlayerT, bool>( T, "isSuspended", Bool, p => false );
		F<PlayerT, bool>( T, "IsValid", T, Bool, p => p != null && p.IsValid() );
		M<PlayerT, bool>( T, "IsValid", Bool, p => p != null && p.IsValid() );
		M<PlayerT, V3T>( T, "GetPosition", V3, p => p.GetPosition() );
		M<PlayerT, QT>( T, "GetRotation", Quat, p => p.GetRotation() );
		M<PlayerT, V3T>( T, "GetVelocity", V3, p => p.GetVelocity() );
		A<PlayerT, V3T>( T, "SetVelocity", V3, ( p, v ) => p.SetVelocity( v ) );
		A<PlayerT, V3T, QT>( T, "TeleportTo", V3, Quat, ( p, pos, rot ) => p.TeleportTo( pos, rot ) );
		A<PlayerT, V3T, QT, int>( T, "TeleportTo", V3, Quat, Orient, ( p, pos, rot, o ) => p.TeleportTo( pos, rot ) );
		A<PlayerT, V3T, QT, int, bool>( T, "TeleportTo", V3, Quat, Orient, Bool, ( p, pos, rot, o, l ) => p.TeleportTo( pos, rot ) );
		M<PlayerT, int, VRC.SDKBase.VRCPlayerApi.TrackingData>( T, "GetTrackingData", TDT, TD, ( p, t ) => p.GetTrackingData( (VRC.SDKBase.VRCPlayerApi.TrackingDataType)t ) );
		G<VRC.SDKBase.VRCPlayerApi.TrackingData, V3T>( TD, "position", V3, d => d.position );
		G<VRC.SDKBase.VRCPlayerApi.TrackingData, QT>( TD, "rotation", Quat, d => d.rotation );
		M<PlayerT, int, V3T>( T, "GetBonePosition", Bones, V3, ( p, b ) => p.GetBonePosition( (UnityEngine.HumanBodyBones)b ) );
		M<PlayerT, int, QT>( T, "GetBoneRotation", Bones, Quat, ( p, b ) => p.GetBoneRotation( (UnityEngine.HumanBodyBones)b ) );
		M<PlayerT, bool>( T, "IsUserInVR", Bool, p => p.IsUserInVR() );
		M<PlayerT, bool>( T, "IsPlayerGrounded", Bool, p => p.IsPlayerGrounded() );
		A<PlayerT, float>( T, "SetWalkSpeed", Float, ( p, v ) => p.SetWalkSpeed( v ) );
		A<PlayerT, float>( T, "SetRunSpeed", Float, ( p, v ) => p.SetRunSpeed( v ) );
		A<PlayerT, float>( T, "SetStrafeSpeed", Float, ( p, v ) => p.SetStrafeSpeed( v ) );
		A<PlayerT, float>( T, "SetJumpImpulse", Float, ( p, v ) => p.SetJumpImpulse( v ) );
		A<PlayerT, float>( T, "SetGravityStrength", Float, ( p, v ) => p.SetGravityStrength( v ) );
		M<PlayerT, float>( T, "GetWalkSpeed", Float, p => p.GetWalkSpeed() );
		M<PlayerT, float>( T, "GetRunSpeed", Float, p => p.GetRunSpeed() );
		M<PlayerT, float>( T, "GetStrafeSpeed", Float, p => p.GetStrafeSpeed() );
		M<PlayerT, float>( T, "GetJumpImpulse", Float, p => p.GetJumpImpulse() );
		M<PlayerT, float>( T, "GetGravityStrength", Float, p => p.GetGravityStrength() );
		A<PlayerT, bool>( T, "Immobilize", Bool, ( p, v ) => p.Immobilize( v ) );
		A<PlayerT, bool>( T, "EnablePickups", Bool, ( p, v ) => p.EnablePickups( v ) );
		A<PlayerT, int, float, float, float>( T, "PlayHapticEventInHand", Hand, Float, Float, Float, ( p, h, d, a, f ) => { } );
		M<PlayerT, GOT, bool>( T, "IsOwner", GO, Bool, ( p, g ) => p.IsOwner( g ) );
		A<PlayerT, bool>( T, "UseLegacyLocomotion", Bool, ( p, v ) => { } );
		A<PlayerT, bool>( T, "UseAttachedStation", Bool, ( p, v ) => { } );
		// Voice / avatar: no equivalent, no-op
		foreach ( var m in new[] { "SetVoiceGain", "SetVoiceDistanceNear", "SetVoiceDistanceFar", "SetVoiceVolumetricRadius",
			"SetAvatarAudioGain", "SetAvatarAudioNearRadius", "SetAvatarAudioFarRadius", "SetAvatarAudioVolumetricRadius",
			"SetManualAvatarScalingAllowed", "SetAvatarEyeHeightByMeters", "SetAvatarEyeHeightMinimumByMeters", "SetAvatarEyeHeightMaximumByMeters" } )
			A<PlayerT, float>( T, m, Float, ( p, v ) => { } );
		A<PlayerT, bool>( T, "SetVoiceLowpass", Bool, ( p, v ) => { } );
		A<PlayerT, bool>( T, "SetAvatarAudioForceSpatial", Bool, ( p, v ) => { } );
		A<PlayerT, bool>( T, "SetAvatarAudioCustomCurve", Bool, ( p, v ) => { } );
		M<PlayerT, float>( T, "GetAvatarEyeHeightAsMeters", Float, p => 1.6f );
		M<PlayerT, float>( T, "GetVoiceGain", Float, p => 15f );
		M<PlayerT, int, object>( T, "GetPickupInHand", Hand, "VRCSDKBaseVRC_Pickup", ( p, h ) => null );
		M<PlayerT, string>( T, "ToString", Str, p => p == null ? "null" : $"[{p.playerId}] {p.displayName}" );
		// Statics
		Reg( Sig( T, "GetPlayers", PlayerArr, PlayerArr ), 2, ( vm, a ) => vm.Set( a[1], PlayerT.GetPlayers( vm.Get<PlayerT[]>( a[0] ) ) ) );
		F( T, "GetPlayerCount", Int, PlayerT.GetPlayerCount );
		F<int, PlayerT>( T, "GetPlayerById", Int, T, PlayerT.GetPlayerById );
		F<PlayerT, int>( T, "GetPlayerId", T, Int, p => p != null ? p.playerId : -1 );
	}

	static void RegisterNetworking()
	{
		const string T = Networking;
		SG( T, "LocalPlayer", Player, () => VRC.SDKBase.Networking.LocalPlayer );
		SG( T, "IsMaster", Bool, () => VRC.SDKBase.Networking.IsMaster );
		SG( T, "IsInstanceOwner", Bool, () => VRC.SDKBase.Networking.IsMaster );
		SG( T, "Master", Player, () => VRC.SDKBase.Networking.Master );
		SG( T, "IsNetworkSettled", Bool, () => VRC.SDKBase.Networking.IsNetworkSettled );
		SG( T, "IsClogged", Bool, () => VRC.SDKBase.Networking.IsClogged );
		SG( T, "SimulationTime", Float, () => (float)VRC.SDKBase.Networking.GetServerTimeInSeconds() );
		F<GOT, bool>( T, "IsOwner", GO, Bool, VRC.SDKBase.Networking.IsOwner );
		F<PlayerT, GOT, bool>( T, "IsOwner", Player, GO, Bool, VRC.SDKBase.Networking.IsOwner );
		F<GOT, PlayerT>( T, "GetOwner", GO, Player, VRC.SDKBase.Networking.GetOwner );
		SA<PlayerT, GOT>( T, "SetOwner", Player, GO, VRC.SDKBase.Networking.SetOwner );
		F( T, "GetServerTimeInSeconds", Double, () => VRC.SDKBase.Networking.GetServerTimeInSeconds() );
		F( T, "GetServerTimeInMilliseconds", Int, () => VRC.SDKBase.Networking.GetServerTimeInMilliseconds() );
		F( T, "GetNetworkDateTime", "SystemDateTime", () => DateTime.UtcNow );
		F<double, double, double>( T, "CalculateServerDeltaTime", Double, Double, Double, ( a, b ) => a - b );
		F<GOT, string>( T, "GetUniqueName", GO, Str, g => g == null ? "" : "vrcobj:" + VrcWorldRuntime.GetId( g.Native ) );
		F<GOT, bool>( T, "IsObjectReady", GO, Bool, g => true );

		const string U = "VRCSDKBaseUtilities";
		F<object, bool>( U, "IsValid", Obj, Bool, VRC.SDKBase.Utilities.IsValid );
		F<string, VRC.SDKBase.VRCUrl>( Url, "ctor", Str, Url, s => new VRC.SDKBase.VRCUrl( s ) );
		M<VRC.SDKBase.VRCUrl, string>( Url, "Get", Str, u => u.Get() );
		M<VRC.SDKBase.VRCUrl, string>( Url, "ToString", Str, u => u.ToString() );
		SG( Url, "Empty", Url, () => new VRC.SDKBase.VRCUrl( "" ) );

		// InputManager: no VR
		const string IM = "VRCSDKBaseInputManager";
		F( IM, "IsUsingHandController", Bool, () => false );
		F( IM, "GetLastUsedInputMethod", "VRCSDKBaseVRCInputMethod", () => 1 /* Keyboard */ );
		F( IM, "IsUsingKeyboard", Bool, () => true );
	}

	/// <summary>UdonBehaviour and IUdonEventReceiver (target: shim UdonBehaviour or UdonSharp instance).</summary>
	static void RegisterEventReceiver()
	{
		foreach ( var T in new[] { UB, Recv, "UdonSharpUdonSharpBehaviour" } )
		{
			Reg( Sig( T, "SendCustomEvent", Void, Str ), 2, ( vm, a ) => UdonInterop.SendCustomEvent( vm[a[0]], vm.GetString( a[1] ) ) );
			Reg( Sig( T, "SendCustomNetworkEvent", Void, NetTarget, Str ), 3, ( vm, a ) => UdonInterop.SendCustomNetworkEvent( vm[a[0]], vm.GetInt( a[1] ), vm.GetString( a[2] ) ) );
			Reg( Sig( T, "SendCustomEventDelayedSeconds", Void, Str, Float, Timing ), 4, ( vm, a ) => UdonInterop.SendCustomEventDelayedSeconds( vm[a[0]], vm.GetString( a[1] ), vm.GetFloat( a[2] ), vm.GetInt( a[3] ) ) );
			Reg( Sig( T, "SendCustomEventDelayedSeconds", Void, Str, Float ), 3, ( vm, a ) => UdonInterop.SendCustomEventDelayedSeconds( vm[a[0]], vm.GetString( a[1] ), vm.GetFloat( a[2] ), 0 ) );
			Reg( Sig( T, "SendCustomEventDelayedFrames", Void, Str, Int, Timing ), 4, ( vm, a ) => UdonInterop.SendCustomEventDelayedFrames( vm[a[0]], vm.GetString( a[1] ), vm.GetInt( a[2] ), vm.GetInt( a[3] ) ) );
			Reg( Sig( T, "SendCustomEventDelayedFrames", Void, Str, Int ), 3, ( vm, a ) => UdonInterop.SendCustomEventDelayedFrames( vm[a[0]], vm.GetString( a[1] ), vm.GetInt( a[2] ), 0 ) );
			Reg( Sig( T, "SetProgramVariable", Void, Str, Obj ), 3, ( vm, a ) => UdonInterop.SetProgramVariable( vm[a[0]], vm.GetString( a[1] ), vm[a[2]] ) );
			Reg( Sig( T, "GetProgramVariable", Obj, Str ), 3, ( vm, a ) => vm.Set( a[2], UdonInterop.GetProgramVariable( vm[a[0]], vm.GetString( a[1] ) ) ) );
			Reg( Sig( T, "GetProgramVariableType", SType, Str ), 3, ( vm, a ) => vm.Set( a[2], UdonInterop.GetProgramVariableType( vm[a[0]], vm.GetString( a[1] ) ) ) );
			Reg( Sig( T, "RequestSerialization", Void ), 1, ( vm, a ) => UdonInterop.RequestSerialization( vm[a[0]] ) );
			Reg( Sig( T, "get_enabled", Bool ), 2, ( vm, a ) => vm.Set( a[1], UdonInterop.GetEnabled( vm[a[0]] ) ) );
			Reg( Sig( T, "set_enabled", Void, Bool ), 2, ( vm, a ) => UdonInterop.SetEnabled( vm[a[0]], vm.GetBool( a[1] ) ) );
			Reg( Sig( T, "get_DisableInteractive", Bool ), 2, ( vm, a ) => vm.Set( a[1], UdonInterop.GetDisableInteractive( vm[a[0]] ) ) );
			Reg( Sig( T, "set_DisableInteractive", Void, Bool ), 2, ( vm, a ) => UdonInterop.SetDisableInteractive( vm[a[0]], vm.GetBool( a[1] ) ) );
			Reg( Sig( T, "get_InteractionText", Str ), 2, ( vm, a ) => vm.Set( a[1], UdonInterop.GetInteractionText( vm[a[0]] ) ) );
			Reg( Sig( T, "set_InteractionText", Void, Str ), 2, ( vm, a ) => UdonInterop.SetInteractionText( vm[a[0]], vm.GetString( a[1] ) ) );
			Reg( Sig( T, "get_gameObject", GO ), 2, ( vm, a ) => vm.Set( a[1], UdonInterop.AsGameObject( vm[a[0]] ) ) );
			Reg( Sig( T, "get_transform", TR ), 2, ( vm, a ) => vm.Set( a[1], UdonInterop.AsGameObject( vm[a[0]] )?.transform ) );
			Reg( Sig( T, "GetUdonTypeName", Str ), 2, ( vm, a ) => vm.Set( a[1], UdonInterop.Receiver( vm[a[0]] ) is VRC.Udon.UdonBehaviour ub ? ub.Host?.Program?.ProgramName : null ) );
		}
	}

	static void RegisterVrcComponents()
	{
		const string PK = "VRCSDK3ComponentsVRCPickup";
		P<VRC.SDK3.Components.VRCPickup, bool>( PK, "pickupable", Bool, p => p.pickupable, ( p, v ) => p.pickupable = v );
		G<VRC.SDK3.Components.VRCPickup, PlayerT>( PK, "currentPlayer", Player, p => p.currentPlayer );
		G<VRC.SDK3.Components.VRCPickup, bool>( PK, "IsHeld", Bool, p => p.IsHeld );
		G<VRC.SDK3.Components.VRCPickup, int>( PK, "currentHand", "VRCSDKBaseVRC_PickupPickupHand", p => (int)p.currentHand );
		P<VRC.SDK3.Components.VRCPickup, string>( PK, "InteractionText", Str, p => p.InteractionText, ( p, v ) => p.InteractionText = v );
		P<VRC.SDK3.Components.VRCPickup, string>( PK, "UseText", Str, p => p.UseText, ( p, v ) => p.UseText = v );
		A<VRC.SDK3.Components.VRCPickup>( PK, "Drop", p => p.Drop() );
		A<VRC.SDK3.Components.VRCPickup, PlayerT>( PK, "Drop", Player, ( p, pl ) => p.Drop() );
		A<VRC.SDK3.Components.VRCPickup>( PK, "GenerateHapticEvent", p => { } );
		A<VRC.SDK3.Components.VRCPickup, float, float, float>( PK, "GenerateHapticEvent", Float, Float, Float, ( p, d, a, f ) => { } );
		A<VRC.SDK3.Components.VRCPickup>( PK, "PlayHaptics", p => { } );

		const string OS = "VRCSDK3ComponentsVRCObjectSync";
		A<VRC.SDK3.Components.VRCObjectSync, bool>( OS, "SetKinematic", Bool, ( o, v ) => o.SetKinematic( v ) );
		A<VRC.SDK3.Components.VRCObjectSync, bool>( OS, "SetGravity", Bool, ( o, v ) => o.SetGravity( v ) );
		A<VRC.SDK3.Components.VRCObjectSync>( OS, "Respawn", o => o.Respawn() );
		A<VRC.SDK3.Components.VRCObjectSync>( OS, "FlagDiscontinuity", o => o.FlagDiscontinuity() );
		A<VRC.SDK3.Components.VRCObjectSync, UnityEngine.Transform>( OS, "TeleportTo", TR, ( o, t ) =>
		{
			if ( t == null ) return;
			o.transform.SetPositionAndRotation( t.position, t.rotation );
			o.FlagDiscontinuity();
		} );

		const string ST = "VRCSDK3ComponentsVRCStation";
		A<VRC.SDK3.Components.VRCStation, PlayerT>( ST, "UseStation", Player, ( s, p ) => s.UseStation( p ) );
		A<VRC.SDK3.Components.VRCStation, PlayerT>( ST, "ExitStation", Player, ( s, p ) => s.ExitStation( p ) );
	}
}
