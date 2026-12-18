using System.Collections.Generic;

namespace VRC2Sbox
{
	/// <summary>Shared HUD state (read by VrcHud.razor).</summary>
	public static class VrcHudState
	{
		/// <summary>Interaction text shown in the center (null = nothing).</summary>
		public static string Prompt;
		/// <summary>Secondary hint (e.g. "Left click: use").</summary>
		public static string Hint;
		public static bool ShowCrosshair = true;
	}

	/// <summary>
	/// Local player interaction: traces from the eye, shows the InteractText, "use" ⇒ _interact,
	/// grabbing / dropping VRCPickups ("use"), "attack1" ⇒ _onPickupUseDown/Up.
	/// </summary>
	public sealed class VrcInteractor : Sandbox.Component
	{
		public static VrcInteractor Local { get; private set; }

		/// <summary>Maximum trace distance (meters). Each target's own proximity also applies.</summary>
		[Property] public float MaxReach { get; set; } = 10f;
		/// <summary>Hold point relative to the eye (meters, Unity: x right, y up, z forward).</summary>
		[Property] public float HoldDistance { get; set; } = 0.6f;

		VrcPickupComponent m_Held;
		bool m_UseDown;
		global::Vector3 m_LastHoldPos;
		global::Vector3 m_HoldVelocity;
		global::Rotation m_HoldRotOffset = global::Rotation.Identity;

		public VrcPickupComponent Held => m_Held;

		VrcPlayer m_Player;
		VrcPlayer Player => SboxApi.Alive( m_Player ) ? m_Player : (m_Player = SboxApi.GetComponent<VrcPlayer>( GameObject ));

		protected override void OnUpdate()
		{
			var player = Player;
			if ( player == null || !player.IsLocal ) return;
			Local = this;

			if ( m_Held != null && (!SboxApi.Alive( m_Held ) || m_Held.HolderPlayerId != VrcNet.LocalPlayerId && VrcNet.LocalPlayerId >= 0 && m_Held.HolderPlayerId >= 0) )
			{
				// Pickup stolen or destroyed
				ForceRelease( false );
			}

			if ( m_Held != null )
			{
				UpdateHeld( player );
				return;
			}

			VrcHudState.Prompt = null;
			VrcHudState.Hint = null;
			if ( player.CurrentStation != null ) return;

			var eye = player.EyePosition;
			var dir = player.EyeRotation.Forward;
			SboxTraceHit hit;
			try { hit = SboxApi.Trace( eye, eye + dir * (MaxReach * VrcSpace.Meter), 0f, true, GameObject ); }
			catch ( System.Exception ) { return; }
			if ( !hit.Hit || !SboxApi.Alive( hit.GameObject ) ) return;

			float distMeters = hit.Distance * VrcSpace.InvMeter;
			var go = hit.GameObject;

			// Pickups take priority
			var pickup = SboxApi.GetComponent<VrcPickupComponent>( go );
			if ( pickup != null && pickup.Enabled && pickup.Pickupable && player.PickupsEnabled && distMeters <= pickup.Proximity + 0.5f
				&& !(pickup.IsHeld && pickup.DisallowTheft && pickup.HolderPlayerId != VrcNet.LocalPlayerId) )
			{
				VrcHudState.Prompt = string.IsNullOrEmpty( pickup.InteractionText ) ? "Grab" : pickup.InteractionText;
				if ( SboxApi.ActionPressed( "use" ) ) Grab( pickup, player );
				return;
			}

			// Interactive Udon behaviours
			List<VrcUdonHost> targets = null;
			string text = null;
			foreach ( var h in go.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EnabledInSelf ) )
			{
				if ( !h.Started || h.DisableInteractive || !h.HasEvent( VrcEvents.Interact ) ) continue;
				if ( distMeters > h.Proximity + 0.5f ) continue;
				(targets ??= new List<VrcUdonHost>()).Add( h );
				text ??= string.IsNullOrEmpty( h.InteractText ) ? "Use" : h.InteractText;
			}
			if ( targets == null ) return;
			VrcHudState.Prompt = text;
			if ( SboxApi.ActionPressed( "use" ) )
				foreach ( var h in targets ) h.Run( VrcEvents.Interact );
		}

		// ---------------- Pickups ----------------
		void Grab( VrcPickupComponent pickup, VrcPlayer player )
		{
			m_Held = pickup;
			m_UseDown = false;
			pickup.HeldLocally = true;
			pickup.__BeginHold();
			var local = VrcNet.LocalPlayer;
			if ( local != null ) VrcNet.SetOwner( local, pickup.GameObject );
			VrcNet.SendPickup( pickup, VrcNet.LocalPlayerId );
			m_HoldRotOffset = player.EyeRotation.Inverse * pickup.WorldRotation;
			m_LastHoldPos = pickup.WorldPosition;
			RunOn( pickup.GameObject, VrcEvents.OnPickup );
		}

		void UpdateHeld( VrcPlayer player )
		{
			var p = m_Held;
			var eyeRot = player.EyeRotation;
			var target = player.EyePosition + eyeRot.Forward * (HoldDistance * VrcSpace.Meter) + eyeRot.Down * (0.2f * VrcSpace.Meter) + eyeRot.Right * (0.15f * VrcSpace.Meter);
			p.WorldPosition = target;
			p.WorldRotation = eyeRot * m_HoldRotOffset;
			float dt = System.Math.Max( SboxApi.Delta, 1e-4f );
			m_HoldVelocity = global::Vector3.Lerp( m_HoldVelocity, (target - m_LastHoldPos) / dt, 0.5f );
			m_LastHoldPos = target;

			VrcHudState.Prompt = null;
			VrcHudState.Hint = string.IsNullOrEmpty( p.UseText ) ? null : "Click: " + p.UseText;

			if ( SboxApi.ActionPressed( "attack1" ) ) { m_UseDown = true; RunOn( p.GameObject, VrcEvents.OnPickupUseDown ); }
			if ( m_UseDown && SboxApi.ActionReleased( "attack1" ) ) { m_UseDown = false; RunOn( p.GameObject, VrcEvents.OnPickupUseUp ); }

			bool autoHold = p.AutoHold != "No";
			bool release = autoHold ? SboxApi.ActionPressed( "use" ) || SboxApi.ActionPressed( "drop" ) : !SboxApi.ActionDown( "use" );
			if ( release ) DropHeld();
		}

		/// <summary>Drops the held pickup (with throw velocity).</summary>
		public void DropHeld()
		{
			if ( m_Held == null ) return;
			ForceRelease( true );
		}

		void ForceRelease( bool notifyNetwork )
		{
			var p = m_Held;
			m_Held = null;
			VrcHudState.Hint = null;
			if ( !SboxApi.Alive( p ) ) return;
			if ( m_UseDown ) { m_UseDown = false; RunOn( p.GameObject, VrcEvents.OnPickupUseUp ); }
			p.HeldLocally = false;
			p.__EndHold( m_HoldVelocity );
			if ( notifyNetwork ) VrcNet.SendPickup( p, -1 );
			RunOn( p.GameObject, VrcEvents.OnDrop );
		}

		static void RunOn( Sandbox.GameObject go, string evt )
		{
			if ( !SboxApi.Alive( go ) ) return;
			foreach ( var h in go.Components.GetAll<VrcUdonHost>( Sandbox.FindMode.EverythingInSelf ) )
				if ( h.Started ) h.Run( evt );
		}

		protected override void OnDestroy()
		{
			if ( Local == this ) { Local = null; VrcHudState.Prompt = null; VrcHudState.Hint = null; }
		}
	}
}
