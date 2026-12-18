namespace VRC.Udon.Common.Interfaces
{
	public enum NetworkEventTarget { All = 0, Owner = 1, Others = 2, Self = 3 }

	public interface IUdonEventReceiver
	{
		void SendCustomEvent( string eventName );
		void SendCustomNetworkEvent( NetworkEventTarget target, string eventName );
		void SendCustomEventDelayedSeconds( string eventName, float delaySeconds, VRC.Udon.Common.Enums.EventTiming eventTiming = VRC.Udon.Common.Enums.EventTiming.Update );
		void SendCustomEventDelayedFrames( string eventName, int delayFrames, VRC.Udon.Common.Enums.EventTiming eventTiming = VRC.Udon.Common.Enums.EventTiming.Update );
		void SetProgramVariable( string symbolName, object value );
		object GetProgramVariable( string symbolName );
		void RequestSerialization();
		bool DisableInteractive { get; set; }
		string InteractionText { get; set; }
		bool enabled { get; set; }
	}

	public interface IUdonBehaviour : IUdonEventReceiver { }
}

namespace VRC.Udon.Common.Enums
{
	public enum EventTiming { Update = 0, LateUpdate = 1 }
}

namespace VRC.Udon.Common
{
	public struct SerializationResult
	{
		public bool success;
		public int byteCount;
		public SerializationResult( bool success, int byteCount ) { this.success = success; this.byteCount = byteCount; }
	}

	public struct DeserializationResult
	{
		public float sendTime;
		public float receiveTime;
		public bool isFromStorage;
		public DeserializationResult( float sendTime, float receiveTime, bool isFromStorage = false ) { this.sendTime = sendTime; this.receiveTime = receiveTime; this.isFromStorage = isFromStorage; }
	}

	public enum UdonInputEventType { BUTTON = 0, AXIS = 1 }
	public enum HandType { RIGHT = 0, LEFT = 1 }

	public struct UdonInputEventArgs
	{
		public UdonInputEventType eventType;
		public bool boolValue;
		public float floatValue;
		public HandType handType;
		public UdonInputEventArgs( bool value, HandType hand ) { eventType = UdonInputEventType.BUTTON; boolValue = value; floatValue = value ? 1f : 0f; handType = hand; }
		public UdonInputEventArgs( float value, HandType hand ) { eventType = UdonInputEventType.AXIS; boolValue = value != 0f; floatValue = value; handType = hand; }
	}
}

namespace VRC.Udon
{
	using VRC.Udon.Common.Enums;
	using VRC.Udon.Common.Interfaces;
	using VRC2Sbox;

	/// <summary>Unity wrapper of a <see cref="VrcUdonHost"/> (used by the VM externs and by UdonSharp).</summary>
	public class UdonBehaviour : UnityEngine.Behaviour, IUdonBehaviour
	{
		readonly VrcUdonHost m_Host;
		public UdonBehaviour( VrcUdonHost host ) { m_Host = host; }

		public VrcUdonHost Host => m_Host;
		public override Sandbox.Component NativeComponent => m_Host;

		static readonly string[] s_names = { "VRC.Udon.UdonBehaviour", "VRC.Udon.Common.Interfaces.IUdonEventReceiver", "UnityEngine.Behaviour", "UnityEngine.Component", "UnityEngine.Object" };
		public override string[] __UnityTypeNames => s_names;

		bool Ok => SboxApi.Alive( m_Host );

		public void SendCustomEvent( string eventName ) { if ( Ok ) m_Host.Run( eventName ); }
		public void RunProgram( string eventName ) => SendCustomEvent( eventName );
		public void SendCustomNetworkEvent( NetworkEventTarget target, string eventName ) { if ( Ok ) m_Host.SendCustomNetworkEvent( target, eventName, null ); }
		public void SendCustomNetworkEvent( NetworkEventTarget target, string eventName, params object[] parameters ) { if ( Ok ) m_Host.SendCustomNetworkEvent( target, eventName, parameters ); }
		public void SendCustomEventDelayedSeconds( string eventName, float delaySeconds, EventTiming eventTiming = EventTiming.Update ) { if ( Ok ) m_Host.SendCustomEventDelayedSeconds( eventName, delaySeconds, eventTiming ); }
		public void SendCustomEventDelayedFrames( string eventName, int delayFrames, EventTiming eventTiming = EventTiming.Update ) { if ( Ok ) m_Host.SendCustomEventDelayedFrames( eventName, delayFrames, eventTiming ); }
		public void SetProgramVariable( string symbolName, object value ) { if ( Ok ) m_Host.SetProgramVariable( symbolName, value ); }
		public object GetProgramVariable( string symbolName ) => Ok ? m_Host.GetProgramVariable( symbolName ) : null;
		public T GetProgramVariable<T>( string symbolName ) => VrcConvert.To<T>( GetProgramVariable( symbolName ) );
		public bool TryGetProgramVariable<T>( string symbolName, out T value )
		{
			var v = GetProgramVariable( symbolName );
			value = VrcConvert.To<T>( v );
			return v != null;
		}
		public void RequestSerialization() { if ( Ok ) m_Host.RequestSerialization(); }

		public bool DisableInteractive
		{
			get => Ok && m_Host.DisableInteractive;
			set { if ( Ok ) m_Host.DisableInteractive = value; }
		}
		public string InteractionText
		{
			get => Ok ? m_Host.InteractText : "Use";
			set { if ( Ok ) m_Host.InteractText = value; }
		}
		public float proximity
		{
			get => Ok ? m_Host.Proximity : 2f;
			set { if ( Ok ) m_Host.Proximity = value; }
		}
		public bool IsNetworkingSupported => Ok && m_Host.SyncKind != VrcSyncKind.None;
		public string ProgramName => Ok && m_Host.Program != null ? m_Host.Program.ProgramName : "";

		/// <summary>Hosted UdonSharp instance, if the program is a transpiled UdonSharp.</summary>
		public UdonSharp.UdonSharpBehaviour UdonSharpInstance => Ok && m_Host.Program is UdonSharpProgram p ? p.Behaviour : null;
	}
}
