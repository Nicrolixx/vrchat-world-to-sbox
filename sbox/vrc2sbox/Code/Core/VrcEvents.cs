using System.Collections.Generic;

namespace VRC2Sbox
{
	/// <summary>
	/// Udon event table (SPEC §6). Canonical names = Udon names.
	/// </summary>
	public static class VrcEvents
	{
		public const string Start = "_start";
		public const string Update = "_update";
		public const string LateUpdate = "_lateUpdate";
		public const string FixedUpdate = "_fixedUpdate";
		public const string OnEnable = "_onEnable";
		public const string OnDisable = "_onDisable";
		public const string OnDestroy = "_onDestroy";
		public const string Interact = "_interact";
		public const string OnPickup = "_onPickup";
		public const string OnDrop = "_onDrop";
		public const string OnPickupUseDown = "_onPickupUseDown";
		public const string OnPickupUseUp = "_onPickupUseUp";
		public const string OnPlayerJoined = "_onPlayerJoined";
		public const string OnPlayerLeft = "_onPlayerLeft";
		public const string OnPlayerTriggerEnter = "_onPlayerTriggerEnter";
		public const string OnPlayerTriggerExit = "_onPlayerTriggerExit";
		public const string OnPlayerTriggerStay = "_onPlayerTriggerStay";
		public const string OnPlayerCollisionEnter = "_onPlayerCollisionEnter";
		public const string OnPlayerCollisionExit = "_onPlayerCollisionExit";
		public const string OnPlayerCollisionStay = "_onPlayerCollisionStay";
		public const string OnTriggerEnter = "_onTriggerEnter";
		public const string OnTriggerExit = "_onTriggerExit";
		public const string OnTriggerStay = "_onTriggerStay";
		public const string OnCollisionEnter = "_onCollisionEnter";
		public const string OnCollisionExit = "_onCollisionExit";
		public const string OnCollisionStay = "_onCollisionStay";
		public const string OnDeserialization = "_onDeserialization";
		public const string OnPreSerialization = "_onPreSerialization";
		public const string OnPostSerialization = "_onPostSerialization";
		public const string OnOwnershipTransferred = "_onOwnershipTransferred";
		public const string OnPlayerRespawn = "_onPlayerRespawn";
		public const string OnStationEntered = "_onStationEntered";
		public const string OnStationExited = "_onStationExited";

		/// <summary>Udon event → parameter symbol names (in order).</summary>
		public static readonly Dictionary<string, string[]> Params = new()
		{
			{ Start, System.Array.Empty<string>() },
			{ Update, System.Array.Empty<string>() },
			{ LateUpdate, System.Array.Empty<string>() },
			{ FixedUpdate, System.Array.Empty<string>() },
			{ OnEnable, System.Array.Empty<string>() },
			{ OnDisable, System.Array.Empty<string>() },
			{ OnDestroy, System.Array.Empty<string>() },
			{ Interact, System.Array.Empty<string>() },
			{ OnPickup, System.Array.Empty<string>() },
			{ OnDrop, System.Array.Empty<string>() },
			{ OnPickupUseDown, System.Array.Empty<string>() },
			{ OnPickupUseUp, System.Array.Empty<string>() },
			{ OnPlayerJoined, new[] { "onPlayerJoinedPlayer" } },
			{ OnPlayerLeft, new[] { "onPlayerLeftPlayer" } },
			{ OnPlayerTriggerEnter, new[] { "onPlayerTriggerEnterPlayer" } },
			{ OnPlayerTriggerExit, new[] { "onPlayerTriggerExitPlayer" } },
			{ OnPlayerTriggerStay, new[] { "onPlayerTriggerStayPlayer" } },
			{ OnPlayerCollisionEnter, new[] { "onPlayerCollisionEnterPlayer" } },
			{ OnPlayerCollisionExit, new[] { "onPlayerCollisionExitPlayer" } },
			{ OnPlayerCollisionStay, new[] { "onPlayerCollisionStayPlayer" } },
			{ OnTriggerEnter, new[] { "onTriggerEnterOther" } },
			{ OnTriggerExit, new[] { "onTriggerExitOther" } },
			{ OnTriggerStay, new[] { "onTriggerStayOther" } },
			{ OnCollisionEnter, new[] { "onCollisionEnterOther" } },
			{ OnCollisionExit, new[] { "onCollisionExitOther" } },
			{ OnCollisionStay, new[] { "onCollisionStayOther" } },
			{ OnDeserialization, System.Array.Empty<string>() },
			{ OnPreSerialization, System.Array.Empty<string>() },
			{ OnPostSerialization, new[] { "onPostSerializationResult" } },
			{ OnOwnershipTransferred, new[] { "onOwnershipTransferredPlayer" } },
			{ OnPlayerRespawn, new[] { "onPlayerRespawnPlayer" } },
			{ OnStationEntered, new[] { "onStationEnteredPlayer" } },
			{ OnStationExited, new[] { "onStationExitedPlayer" } },
			// Video players (SPEC §9.9)
			{ "_onVideoReady", System.Array.Empty<string>() },
			{ "_onVideoStart", System.Array.Empty<string>() },
			{ "_onVideoPlay", System.Array.Empty<string>() },
			{ "_onVideoPause", System.Array.Empty<string>() },
			{ "_onVideoEnd", System.Array.Empty<string>() },
			{ "_onVideoLoop", System.Array.Empty<string>() },
			{ "_onVideoError", new[] { "onVideoErrorVideoError" } },
		};

		static readonly HashSet<string> s_builtinMethods = new()
		{
			"Start", "Update", "LateUpdate", "FixedUpdate", "OnEnable", "OnDisable", "OnDestroy",
			"Interact", "OnPickup", "OnDrop", "OnPickupUseDown", "OnPickupUseUp",
			"OnPlayerJoined", "OnPlayerLeft",
			"OnPlayerTriggerEnter", "OnPlayerTriggerExit", "OnPlayerTriggerStay",
			"OnPlayerCollisionEnter", "OnPlayerCollisionExit", "OnPlayerCollisionStay",
			"OnTriggerEnter", "OnTriggerExit", "OnTriggerStay",
			"OnCollisionEnter", "OnCollisionExit", "OnCollisionStay",
			"OnDeserialization", "OnPreSerialization", "OnPostSerialization",
			"OnOwnershipTransferred", "OnPlayerRespawn", "OnStationEntered", "OnStationExited",
			"OnVideoReady", "OnVideoStart", "OnVideoPlay", "OnVideoPause", "OnVideoEnd", "OnVideoLoop", "OnVideoError",
		};

		/// <summary>Udon name of an UdonSharp method: "_" + lowercase first letter for built-in events, raw name for custom events.</summary>
		public static string ToUdonName( string methodName )
		{
			if ( string.IsNullOrEmpty( methodName ) ) return methodName;
			if ( !s_builtinMethods.Contains( methodName ) ) return methodName;
			return "_" + char.ToLowerInvariant( methodName[0] ) + methodName.Substring( 1 );
		}

		/// <summary>Inverse of ToUdonName for built-in events ("_interact" → "Interact"); raw name otherwise.</summary>
		public static string ToMethodName( string udonEvent )
		{
			if ( string.IsNullOrEmpty( udonEvent ) || udonEvent[0] != '_' || udonEvent.Length < 2 ) return udonEvent;
			string m = char.ToUpperInvariant( udonEvent[1] ) + udonEvent.Substring( 2 );
			return s_builtinMethods.Contains( m ) ? m : udonEvent;
		}

		public static bool IsBuiltin( string udonEvent ) => Params.ContainsKey( udonEvent );

		public static string[] GetParams( string udonEvent )
			=> udonEvent != null && Params.TryGetValue( udonEvent, out var p ) ? p : System.Array.Empty<string>();
	}
}
