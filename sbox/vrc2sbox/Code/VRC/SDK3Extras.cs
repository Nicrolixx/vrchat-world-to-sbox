// VRChat SDK types used by UdonSharp video-player packages (ProTV, USharpVideo — SPEC §9.11) that the core shim
// did not provide. UI types are ghosts (state kept, nothing rendered); the TV control panel (Code/Extensions/ProTV)
// is the in-world UI that replaces them.

namespace VRC.SDK3.Components
{
	using VRC.SDKBase;

	/// <summary>URL input field (ghost). Scripts read it with GetUrl(); the TV control panel writes it with SetUrl().</summary>
	public class VRCUrlInputField : UnityEngine.UI.InputField
	{
		VRCUrl m_Url = VRCUrl.Empty;
		public VRCUrl GetUrl() => m_Url ?? VRCUrl.Empty;
		public void SetUrl( VRCUrl url )
		{
			m_Url = url ?? VRCUrl.Empty;
			SetTextWithoutNotify( m_Url.Get() );
		}
		/// <summary>Text typed in the field is the URL (VRChat only accepts typed/pasted URLs here).</summary>
		public new string text
		{
			get => base.text;
			set { base.text = value; m_Url = new VRCUrl( value ?? "" ); }
		}
	}

	/// <summary>Marks a world-space canvas as interactable in VRChat (ghost, no effect).</summary>
	public class VRCUiShape : UnityEngine.GhostBehaviour { }
}

namespace VRC.SDKBase
{
	/// <summary>Legacy name of VRCUiShape (ghost).</summary>
	public class VRC_UiShape : UnityEngine.GhostBehaviour { }
}

namespace VRC2Sbox
{
	/// <summary>
	/// Target of the transpiler rewrite of the U# idiom <c>(UdonBehaviour)(Component)usharpBehaviour</c> (and
	/// <c>(UdonSharpBehaviour)(Component)udonBehaviour</c>): in s&amp;box an UdonSharpBehaviour is hosted by a
	/// <see cref="VrcUdonHost"/> and is not itself an UdonBehaviour, so the conversion goes through the host.
	/// </summary>
	public readonly struct UdonBehaviourCast
	{
		readonly UnityEngine.Component m_C;
		UdonBehaviourCast( UnityEngine.Component c ) { m_C = c; }

		public static explicit operator UdonBehaviourCast( UnityEngine.Component c ) => new UdonBehaviourCast( c );

		public static explicit operator VRC.Udon.UdonBehaviour( UdonBehaviourCast c )
		{
			switch ( c.m_C )
			{
				case null: return null;
				case VRC.Udon.UdonBehaviour ub: return ub;
				case UdonSharp.UdonSharpBehaviour usb: return usb.__UdonBehaviour;
			}
			return c.m_C.NativeComponent is VrcUdonHost h ? h.Behaviour : null;
		}

		public static explicit operator UdonSharp.UdonSharpBehaviour( UdonBehaviourCast c )
		{
			switch ( c.m_C )
			{
				case null: return null;
				case UdonSharp.UdonSharpBehaviour usb: return usb;
				case VRC.Udon.UdonBehaviour ub: return ub.UdonSharpInstance;
			}
			return null;
		}
	}
}
