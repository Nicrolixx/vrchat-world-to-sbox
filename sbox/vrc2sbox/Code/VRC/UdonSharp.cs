namespace UdonSharp
{
	// usings INSIDE the namespace: take precedence over s&box's "global using Sandbox" (avoids ambiguities).
	using UnityEngine;
	using VRC.SDKBase;
	using VRC.Udon.Common;
	using VRC.Udon.Common.Enums;
	using VRC.Udon.Common.Interfaces;
	using VRC2Sbox;

	public enum UdonSyncMode { NotSynced, None, Linear, Smooth }
	public enum BehaviourSyncMode { Any, None, Continuous, Manual, NoVariableSync }

	[System.AttributeUsage( System.AttributeTargets.Field )]
	public class UdonSyncedAttribute : System.Attribute
	{
		public UdonSyncMode NetworkSyncType { get; }
		public UdonSyncedAttribute( UdonSyncMode networkSyncTypeIn = UdonSyncMode.None ) { NetworkSyncType = networkSyncTypeIn; }
	}

	[System.AttributeUsage( System.AttributeTargets.Class, Inherited = true )]
	public class UdonBehaviourSyncModeAttribute : System.Attribute
	{
		public BehaviourSyncMode behaviourSyncMode { get; }
		public UdonBehaviourSyncModeAttribute( BehaviourSyncMode behaviourSyncMode = BehaviourSyncMode.Any ) { this.behaviourSyncMode = behaviourSyncMode; }
	}

	[System.AttributeUsage( System.AttributeTargets.Field )]
	public class FieldChangeCallbackAttribute : System.Attribute
	{
		public string CallbackPropertyName { get; }
		public FieldChangeCallbackAttribute( string targetPropertyName ) { CallbackPropertyName = targetPropertyName; }
	}

	[System.AttributeUsage( System.AttributeTargets.Method )]
	public class RecursiveMethodAttribute : System.Attribute { }

	/// <summary>
	/// Base class of UdonSharp scripts. This is NOT a Sandbox.Component: the instance is hosted by a
	/// <see cref="VrcUdonHost"/> via the <see cref="UdonSharpProgram"/> adapter. gameObject/transform/GetComponent
	/// go through the host. The __* members are overridden by the generated code (.vrc2sbox.g.cs).
	/// </summary>
	public abstract class UdonSharpBehaviour : MonoBehaviour
	{
		public VrcUdonHost __Host;

		public void __Bind( VrcUdonHost host ) { __Host = host; }

		public override Sandbox.Component NativeComponent => __Host;

		static readonly string[] s_names = { "UdonSharp.UdonSharpBehaviour", "UnityEngine.MonoBehaviour", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		// ---- Members overridden by the generated code (SPEC §7) ----
		public virtual bool __HasEvent( string udonEvent ) => false;
		public virtual bool __RunEvent( string udonEvent, object[] args ) => false;
		public virtual bool __SetField( string name, object value ) => false;
		public virtual object __GetField( string name ) => null;
		public virtual bool __HasSynced => false;
		public virtual object[] __GetSynced() => null;
		public virtual void __SetSynced( object[] values ) { }
		/// <summary>Optional: field names (used to remap references and copy arrays on Instantiate).</summary>
		public virtual string[] __FieldNames => null;

		/// <summary>Shallow copy (Instantiate); the host is reassigned by Bind.</summary>
		internal UdonSharpBehaviour __CloneInstance()
		{
			var c = (UdonSharpBehaviour)MemberwiseClone();
			c.__NewInstanceId();
			c.__Host = null;
			return c;
		}

		// ---- UdonSharpBehaviour API ----
		public void SetProgramVariable( string symbolName, object value )
		{
			if ( !__SetField( symbolName, value ) )
				SboxApi.WarnOnce( "usp-set-" + symbolName, "SetProgramVariable: unknown variable '" + symbolName + "' on " + GetUdonTypeName() );
		}
		public object GetProgramVariable( string symbolName ) => __GetField( symbolName );
		public T GetProgramVariable<T>( string symbolName ) => VrcConvert.To<T>( __GetField( symbolName ) );
		public System.Type GetProgramVariableType( string symbolName )
		{
			var v = __GetField( symbolName );
			return v?.GetType();
		}

		public void SendCustomEvent( string eventName )
		{
			if ( __Host != null ) __Host.Run( eventName );
			else __RunEvent( eventName, System.Array.Empty<object>() );
		}
		public void SendCustomNetworkEvent( NetworkEventTarget target, string eventName ) => __Host?.SendCustomNetworkEvent( target, eventName, null );
		public void SendCustomNetworkEvent( NetworkEventTarget target, string eventName, params object[] parameters ) => __Host?.SendCustomNetworkEvent( target, eventName, parameters );
		public void SendCustomEventDelayedSeconds( string eventName, float delaySeconds, EventTiming eventTiming = EventTiming.Update ) => __Host?.SendCustomEventDelayedSeconds( eventName, delaySeconds, eventTiming );
		public void SendCustomEventDelayedFrames( string eventName, int delayFrames, EventTiming eventTiming = EventTiming.Update ) => __Host?.SendCustomEventDelayedFrames( eventName, delayFrames, eventTiming );
		public void RequestSerialization() => __Host?.RequestSerialization();

		public bool DisableInteractive
		{
			get => __Host != null && __Host.DisableInteractive;
			set { if ( __Host != null ) __Host.DisableInteractive = value; }
		}
		public string InteractionText
		{
			get => __Host?.InteractText ?? "Use";
			set { if ( __Host != null ) __Host.InteractText = value; }
		}
		public float proximity
		{
			get => __Host?.Proximity ?? 2f;
			set { if ( __Host != null ) __Host.Proximity = value; }
		}

		public long GetUdonTypeID() => GetUdonTypeName().GetHashCode();
		public string GetUdonTypeName() => SboxApi.TypeName( this );
		public static long GetUdonTypeID<T>() where T : UdonSharpBehaviour => GetUdonTypeName<T>().GetHashCode();
		public static string GetUdonTypeName<T>() where T : UdonSharpBehaviour => SboxApi.TypeName( typeof( T ) );

		public static GameObject VRCInstantiate( GameObject original ) => Instantiate( original );

		/// <summary>Host UdonBehaviour (VRC.Udon view).</summary>
		public VRC.Udon.UdonBehaviour __UdonBehaviour => __Host?.Behaviour;

		// ---- VRChat events (virtual as in UdonSharp) ----
		public virtual void Interact() { }
		public virtual void OnDrop() { }
		public virtual void OnPickup() { }
		public virtual void OnPickupUseDown() { }
		public virtual void OnPickupUseUp() { }
		public virtual void OnPlayerJoined( VRCPlayerApi player ) { }
		public virtual void OnPlayerLeft( VRCPlayerApi player ) { }
		public virtual void OnPlayerTriggerEnter( VRCPlayerApi player ) { }
		public virtual void OnPlayerTriggerExit( VRCPlayerApi player ) { }
		public virtual void OnPlayerTriggerStay( VRCPlayerApi player ) { }
		public virtual void OnPlayerCollisionEnter( VRCPlayerApi player ) { }
		public virtual void OnPlayerCollisionExit( VRCPlayerApi player ) { }
		public virtual void OnPlayerCollisionStay( VRCPlayerApi player ) { }
		public virtual void OnPlayerParticleCollision( VRCPlayerApi player ) { }
		public virtual void OnPlayerRespawn( VRCPlayerApi player ) { }
		public virtual void OnPlayerRestored( VRCPlayerApi player ) { }
		public virtual void OnPlayerSuspendChanged( VRCPlayerApi player ) { }
		public virtual void OnMasterTransferred( VRCPlayerApi newMaster ) { }
		public virtual void OnAvatarChanged( VRCPlayerApi player ) { }
		public virtual void OnAvatarEyeHeightChanged( VRCPlayerApi player, float prevEyeHeightAsMeters ) { }
		public virtual void OnStationEntered( VRCPlayerApi player ) { }
		public virtual void OnStationExited( VRCPlayerApi player ) { }
		public virtual void OnOwnershipTransferred( VRCPlayerApi player ) { }
		public virtual bool OnOwnershipRequest( VRCPlayerApi requestingPlayer, VRCPlayerApi requestedOwner ) => true;
		public virtual void OnPreSerialization() { }
		public virtual void OnPostSerialization( SerializationResult result ) { }
		public virtual void OnDeserialization() { }
		public virtual void OnDeserialization( DeserializationResult result ) { }
		public virtual void OnSpawn() { }
		public virtual void OnVideoEnd() { }
		public virtual void OnVideoError( VRC.SDK3.Components.Video.VideoError videoError ) { }
		public virtual void OnVideoLoop() { }
		public virtual void OnVideoPause() { }
		public virtual void OnVideoPlay() { }
		public virtual void OnVideoReady() { }
		public virtual void OnVideoStart() { }
		public virtual void MidiNoteOn( int channel, int number, int velocity ) { }
		public virtual void MidiNoteOff( int channel, int number, int velocity ) { }
		public virtual void MidiControlChange( int channel, int number, int value ) { }
		public virtual void InputJump( bool value, UdonInputEventArgs args ) { }
		public virtual void InputUse( bool value, UdonInputEventArgs args ) { }
		public virtual void InputGrab( bool value, UdonInputEventArgs args ) { }
		public virtual void InputDrop( bool value, UdonInputEventArgs args ) { }
		public virtual void InputMoveHorizontal( float value, UdonInputEventArgs args ) { }
		public virtual void InputMoveVertical( float value, UdonInputEventArgs args ) { }
		public virtual void InputLookHorizontal( float value, UdonInputEventArgs args ) { }
		public virtual void InputLookVertical( float value, UdonInputEventArgs args ) { }
		public virtual void OnLanguageChanged( string language ) { }
		public virtual void OnInputMethodChanged( VRCInputMethod inputMethod ) { }
		public virtual void OnStringLoadSuccess( VRC.SDK3.StringLoading.IVRCStringDownload result ) { }
		public virtual void OnStringLoadError( VRC.SDK3.StringLoading.IVRCStringDownload result ) { }
		public virtual void OnImageLoadSuccess( VRC.SDK3.Image.IVRCImageDownload result ) { }
		public virtual void OnImageLoadError( VRC.SDK3.Image.IVRCImageDownload result ) { }
		public virtual void PostLateUpdate() { }
	}
}
