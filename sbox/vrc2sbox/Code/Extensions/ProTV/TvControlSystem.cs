using System.Collections.Generic;

// TV control panel driver and ProTV picture bridge (SPEC §9.11).
//  * Look at a TV screen (nothing else interactable there) → HUD prompt "TV controls"; "use" (E) opens TvControlPanel.
//    While it is open the player's movement/look and the interactor are disabled and the mouse is free.
//  * ProTV 3 draws its screens from TVManager.customTexture (and the global _Udon_VideoTex) through GPU blits of the
//    active video player's texture. s&box scripts cannot blit, so the frame of the active VrcVideoPlayerComponent is
//    pushed as a texture override (VrcTextureAliases) on customTexture and _internalTexture; RenderTextures that change
//    are forwarded by name to the video extension's material bindings (VrcVideoTextures, SPEC §9.10).

namespace VRC2Sbox.Extensions.Video.UI
{
	// s&box API: verify — GameObjectSystem(Scene), Listen(Stage, int, Action, string), Stage.FinishUpdate
	public sealed class TvControlSystem : Sandbox.GameObjectSystem
	{
		/// <summary>Maximum distance to a screen for the prompt (meters).</summary>
		public static float MaxDistance { get; set; } = 12f;
		/// <summary>Set false to disable the panel (e.g. a world with its own UI).</summary>
		public static bool Enabled { get; set; } = true;

		public static TvControlSystem Current { get; private set; }
		public static TvBackend OpenBackend => Current?.m_Open;

		TvBackend m_Open;
		Sandbox.GameObject m_PanelGo;
		TvControlPanel m_Panel;
		VrcInteractor m_DisabledInteractor;
		bool m_InputDisabled;
		readonly HashSet<string> m_RegisteredNames = new();

		public TvControlSystem( Sandbox.Scene scene ) : base( scene )
		{
			Current = this;
			VrcTextureAliases.OnChanged += OnAliasChanged;
			Listen( Stage.FinishUpdate, 950, Tick, "VRC2Sbox.TvControls" );
		}

		public override void Dispose()
		{
			VrcTextureAliases.OnChanged -= OnAliasChanged;
			if ( Current == this ) Current = null;
			base.Dispose();
		}

		void Tick()
		{
			try
			{
				BridgeTextures();
				if ( m_Open != null ) UpdateOpen();
				else if ( Enabled ) UpdatePrompt();
			}
			catch ( System.Exception e ) { SboxApi.WarnOnce( "tvctl", "[VRC2Sbox] TV controls: " + e.Message ); }
		}

		// ------------------------------------------------------------------ prompt / open / close

		void UpdatePrompt()
		{
			var player = VrcPlayer.Local;
			if ( !SboxApi.Alive( player ) || player.CurrentStation != null ) return;
			var interactor = VrcInteractor.Local;
			if ( interactor != null && interactor.Held != null ) return;
			if ( !string.IsNullOrEmpty( VrcHudState.Prompt ) ) return; // an interactable / pickup has priority

			var eye = player.EyePosition;
			var dir = player.EyeRotation.Forward;
			SboxTraceHit hit;
			try { hit = SboxApi.Trace( eye, eye + dir * (MaxDistance * VrcSpace.Meter), 0f, false, player.GameObject ); }
			catch ( System.Exception ) { return; }
			if ( !hit.Hit || !SboxApi.Alive( hit.GameObject ) ) return;

			var tv = TvRegistry.Find( hit.GameObject );
			if ( tv == null || !tv.IsValid ) return;
			VrcHudState.Prompt = tv.Kind == "Video player" ? "Video controls" : "TV controls";
			if ( SboxApi.ActionPressed( "use" ) ) Open( tv );
		}

		public void Open( TvBackend tv )
		{
			if ( tv == null ) return;
			m_Open = tv;
			if ( !SboxApi.Alive( m_PanelGo ) )
			{
				m_PanelGo = SboxApi.CreateGameObject( "VRC2Sbox TV Controls", true );
				var screen = m_PanelGo.Components.Create<Sandbox.ScreenPanel>();
				screen.ZIndex = 200; // above the VRC2Sbox HUD
				m_Panel = m_PanelGo.Components.Create<TvControlPanel>();
			}
			m_PanelGo.Enabled = true;
			m_Panel.Model = new TvPanelModel( tv, Close );
			VrcHudState.Prompt = null;
			VrcHudState.ShowCrosshair = false;

			// free the mouse: no movement / look / interaction while the panel is open
			var player = VrcPlayer.Local;
			if ( SboxApi.Alive( player ) && player.Controller != null ) { SboxApi.SetInputEnabled( player.Controller, false ); m_InputDisabled = true; }
			var interactor = VrcInteractor.Local;
			if ( SboxApi.Alive( interactor ) && interactor.Enabled ) { interactor.Enabled = false; m_DisabledInteractor = interactor; }
		}

		public void Close()
		{
			m_Open = null;
			if ( SboxApi.Alive( m_PanelGo ) ) m_PanelGo.Enabled = false;
			VrcHudState.ShowCrosshair = true;
			var player = VrcPlayer.Local;
			if ( m_InputDisabled && SboxApi.Alive( player ) && player.Controller != null ) SboxApi.SetInputEnabled( player.Controller, true );
			m_InputDisabled = false;
			if ( SboxApi.Alive( m_DisabledInteractor ) ) m_DisabledInteractor.Enabled = true;
			m_DisabledInteractor = null;
		}

		void UpdateOpen()
		{
			if ( !m_Open.IsValid || !SboxApi.Alive( VrcPlayer.Local ) ) { Close(); return; }
			m_Panel?.Model?.Tick();
		}

		// ------------------------------------------------------------------ ProTV picture bridge

		void BridgeTextures()
		{
			foreach ( var b in TvRegistry.All )
			{
				if ( b is not ProTv3Backend p || !p.IsValid ) continue;
				Sandbox.Texture tex = null;
				if ( p.IsPlaying || p.IsPaused )
				{
					var player = p.ActivePlayer;
					tex = player != null ? player.Texture : null;
				}
				// null = back to what ProTV's own (aliased) blits show: standby / loading / error textures
				VrcTextureAliases.SetOverride( p.Tv.Get( "customTexture" ) as UnityEngine.Texture, tex );
				VrcTextureAliases.SetOverride( p.Tv.Get( "_internalTexture" ) as UnityEngine.Texture, tex );
				if ( tex != null && p.Tv.B( "enableGSV" ) ) VrcShaderGlobals.Set( "_Udon_VideoTex", tex );
			}
		}

		/// <summary>A RenderTexture now shows another texture: update the materials that sample it (by asset name).</summary>
		void OnAliasChanged( UnityEngine.Texture dst, Sandbox.Texture tex )
		{
			if ( dst is not UnityEngine.RenderTexture rt ) return;
			string name = rt.name;
			if ( string.IsNullOrEmpty( name ) || name == "TempRT" ) return;
			if ( tex == null && !m_RegisteredNames.Contains( name ) ) return;
			m_RegisteredNames.Add( name );
			// depends on the video extension (SPEC §9.10): RenderTexture name → material bindings
			VrcVideoTextures.Register( name, tex, this );
		}
	}
}
