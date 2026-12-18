using System;
using System.Collections.Generic;

// Putting the video frame on materials (SPEC §9.10).
//
// The exporter maps Unity texture properties to vmat parameters (MaterialExporter / PoiyomiMapper); a RenderTexture input is
// exported as a white placeholder. At runtime the video texture replaces it with Material.Set( "g_t<Name>", texture ):
//   * per renderer (VRCUnityVideoPlayer "Material Override", VRCAVProVideoScreen without UseSharedMaterial): a copy of the
//     slot's material (Material.CreateCopy) set as that renderer's override, like Unity's Renderer.material instance;
//   * shared (VRCAVProVideoScreen.UseSharedMaterial, RenderTexture inputs listed in world.json): the loaded .vmat resource
//     itself, so every renderer using it shows the video, like a Unity shared material / RenderTexture.

namespace VRC2Sbox.Extensions.Video
{
	/// <summary>Unity texture property → s&amp;box material texture key, per exported shader family.</summary>
	public static class VideoMaterialKeys
	{
		static readonly HashSet<string> s_albedo = new( StringComparer.Ordinal )
		{ "_MainTex", "_BaseMap", "_BaseColorMap", "_MainTexture", "_Albedo", "_AlbedoMap", "_Diffuse", "_DiffuseMap", "_BaseTexture", "_Tex" };
		static readonly HashSet<string> s_emission = new( StringComparer.Ordinal )
		{ "_EmissionMap", "_Emissive_Tex", "_EmissiveMap", "_EmissionTex", "_EmissiveTex" };

		/// <summary>
		/// Keys to set for a Unity property. shader: "poiyomi" (vrc2sbox_poiyomi.shader) or anything else
		/// (vrc2sbox_lit / complex.shader, which share the complex.shader parameter names).
		/// </summary>
		public static string[] For( string unityProperty, string shader )
		{
			unityProperty ??= "_MainTex";
			bool poi = string.Equals( shader, "poiyomi", StringComparison.OrdinalIgnoreCase );
			if ( poi )
			{
				switch ( unityProperty )
				{
					case "_EmissionMap": return new[] { "g_tEmission0" };
					case "_EmissionMap1": return new[] { "g_tEmission1" };
					case "_Matcap": return new[] { "g_tMatcap" };
					case "_DecalTexture": return new[] { "g_tDecal" };
					case "_RimTex": return new[] { "g_tRim" };
					default: return new[] { "g_tColor" };
				}
			}
			if ( s_emission.Contains( unityProperty ) ) return new[] { "g_tSelfIllumMask" };
			if ( s_albedo.Contains( unityProperty ) ) return new[] { "g_tColor" };
			return new[] { "g_tColor" };   // unknown property: best guess = base colour
		}
	}

	/// <summary>Puts a texture on one material slot of a renderer (per-renderer copy) or on a shared material.</summary>
	public sealed class VideoMaterialBinding
	{
		public Sandbox.ModelRenderer Renderer;
		/// <summary>Material slot; -1 = the renderer's single material / MaterialOverride.</summary>
		public int Slot = -1;
		/// <summary>True: modify the material resource itself (shared by every renderer using it).</summary>
		public bool Shared;
		/// <summary>Material resource path (shared bindings without renderer, e.g. RenderTexture users).</summary>
		public string MaterialPath;
		public string[] Keys = { "g_tColor" };

		Sandbox.Material m_Mat;
		Sandbox.Texture m_Last;
		bool m_Failed, m_Applied;

		public VideoMaterialBinding() { }

		public VideoMaterialBinding( Sandbox.ModelRenderer renderer, int slot, string unityProperty, string shader, bool shared )
		{
			Renderer = renderer; Slot = slot; Shared = shared;
			Keys = VideoMaterialKeys.For( unityProperty, shader );
		}

		public Sandbox.Material Material => m_Mat;

		/// <summary>Sets the texture (no-op when unchanged). null clears what code set (the exported placeholder shows again).</summary>
		public void Apply( Sandbox.Texture texture )
		{
			if ( m_Applied && ReferenceEquals( texture, m_Last ) && m_Mat != null ) return;
			if ( !Ensure() ) return;
			try
			{
				// s&box API: verify — Material.Set( string, Texture ): "g_t" names are used as-is; null clears the code value.
				foreach ( var k in Keys ) m_Mat.Set( k, texture );
				m_Last = texture;
				m_Applied = true;
			}
			catch ( Exception e )
			{
				m_Failed = true;
				SboxApi.WarnOnce( "video-mat-set", "[VRC2Sbox] video: cannot set the video texture on a material (" + e.Message + ")." );
			}
		}

		bool Ensure()
		{
			if ( m_Mat != null ) return true;
			if ( m_Failed ) return false;
			try
			{
				if ( Renderer == null )
				{
					if ( string.IsNullOrEmpty( MaterialPath ) ) return false;
					m_Mat = SboxApi.LoadMaterial( MaterialPath );
					if ( m_Mat == null ) { m_Failed = true; SboxApi.WarnOnce( "video-mat:" + MaterialPath, "[VRC2Sbox] video: material not found: " + MaterialPath ); }
					return m_Mat != null;
				}
				if ( !SboxApi.Alive( Renderer ) ) return false;

				// s&box API: verify — ModelRenderer.Materials (MaterialAccessor: Count, GetOverride, GetOriginal, SetOverride)
				var acc = Renderer.Materials;
				bool single = Slot < 0 || Renderer.MaterialOverride != null || acc.Count <= 1;
				Sandbox.Material current;
				if ( single ) current = Renderer.MaterialOverride ?? (acc.Count > 0 ? acc.GetOverride( 0 ) ?? acc.GetOriginal( 0 ) : null);
				else current = Slot < acc.Count ? acc.GetOverride( Slot ) ?? acc.GetOriginal( Slot ) : null;
				if ( current == null ) { m_Failed = true; return false; }

				if ( Shared ) { m_Mat = current; return true; }

				// Renderer.material semantics: a private copy for this renderer.
				m_Mat = current.CreateCopy();
				if ( m_Mat == null ) { m_Failed = true; return false; }
				if ( single ) Renderer.MaterialOverride = m_Mat;
				else acc.SetOverride( Slot, m_Mat );
				return true;
			}
			catch ( Exception e )
			{
				m_Failed = true;
				SboxApi.WarnOnce( "video-mat", "[VRC2Sbox] video: cannot prepare the screen material (" + e.Message + ")." );
				return false;
			}
		}
	}

	/// <summary>
	/// Live textures that replace Unity RenderTextures, by RenderTexture asset name (the name the exporters write, also used
	/// by Light Volumes TV GI). Video players register their frame under their target RenderTexture's name; any extension
	/// (ProTV...) may do the same. Materials that used that RenderTexture (world.json extensions.video.renderTextures) and
	/// <see cref="global::VRC2Sbox.Extensions.LightVolumes.LightVolumeTVGIComponent"/>s that read it are updated.
	/// </summary>
	public static class VrcVideoTextures
	{
		sealed class Entry
		{
			public Sandbox.Texture Texture;
			public object Owner;
			public readonly List<VideoMaterialBinding> Uses = new();
		}

		static readonly Dictionary<string, Entry> s_entries = new( StringComparer.Ordinal );

		/// <summary>Raised after a name got a new texture (name, texture).</summary>
		public static event Action<string, Sandbox.Texture> OnTextureChanged;

		public static IEnumerable<string> Names => s_entries.Keys;

		static Entry Get( string name )
		{
			if ( !s_entries.TryGetValue( name, out var e ) ) s_entries[name] = e = new Entry();
			return e;
		}

		/// <summary>Current texture registered for a RenderTexture name, or null.</summary>
		public static Sandbox.Texture GetTexture( string renderTextureName )
			=> !string.IsNullOrEmpty( renderTextureName ) && s_entries.TryGetValue( renderTextureName, out var e ) ? e.Texture : null;

		/// <summary>Declares a material (resource path) that sampled the RenderTexture through a Unity property.</summary>
		public static void AddMaterialUse( string renderTextureName, string materialPath, string unityProperty, string shader )
		{
			if ( string.IsNullOrEmpty( renderTextureName ) || string.IsNullOrEmpty( materialPath ) ) return;
			var e = Get( renderTextureName );
			var b = new VideoMaterialBinding { MaterialPath = materialPath, Shared = true, Keys = VideoMaterialKeys.For( unityProperty, shader ) };
			e.Uses.Add( b );
			if ( e.Texture != null ) b.Apply( e.Texture );
		}

		/// <summary>Declares a renderer slot that sampled the RenderTexture (scripts / runtime setups).</summary>
		public static void AddRendererUse( string renderTextureName, Sandbox.ModelRenderer renderer, int slot, string unityProperty, string shader, bool shared )
		{
			if ( string.IsNullOrEmpty( renderTextureName ) || renderer == null ) return;
			var e = Get( renderTextureName );
			var b = new VideoMaterialBinding( renderer, slot, unityProperty, shader, shared );
			e.Uses.Add( b );
			if ( e.Texture != null ) b.Apply( e.Texture );
		}

		/// <summary>
		/// Sets the live texture of a RenderTexture name (cheap when unchanged: call it every frame). owner: who provides it
		/// (only informational; the last caller wins).
		/// </summary>
		public static void Register( string renderTextureName, Sandbox.Texture texture, object owner = null )
		{
			if ( string.IsNullOrEmpty( renderTextureName ) ) return;
			var e = Get( renderTextureName );
			e.Owner = owner;
			if ( ReferenceEquals( e.Texture, texture ) ) return;
			e.Texture = texture;
			foreach ( var b in e.Uses ) b.Apply( texture );
			PushToTvGi( renderTextureName, texture );
			try { OnTextureChanged?.Invoke( renderTextureName, texture ); }
			catch ( Exception ex ) { Log.Warning( "[VRC2Sbox] video texture listener: " + ex.Message ); }
		}

		static void PushToTvGi( string name, Sandbox.Texture texture )
		{
			try
			{
				global::VRC2Sbox.Extensions.LightVolumes.LightVolumeTVGIComponent.RegisterTexture( name, texture );
				var scene = SboxApi.Scene;
				if ( scene == null ) return;
				foreach ( var tv in scene.GetAllComponents<global::VRC2Sbox.Extensions.LightVolumes.LightVolumeTVGIComponent>() )
					if ( tv != null && tv.RenderTextureName == name ) tv.Texture = texture;
			}
			catch ( Exception ex ) { SboxApi.WarnOnce( "video-tvgi", "[VRC2Sbox] video → Light Volumes TV GI: " + ex.Message ); }
		}

		/// <summary>Forgets every name (world unload).</summary>
		public static void Reset() => s_entries.Clear();
	}
}
