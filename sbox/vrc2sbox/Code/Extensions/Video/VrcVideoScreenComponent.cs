using System;

namespace VRC2Sbox.Extensions.Video
{
	/// <summary>
	/// Native VRCAVProVideoScreen: shows an AVPro player's frame on one material slot of a renderer (a private material copy,
	/// or the shared material itself when <see cref="UseSharedMaterial"/> is on, like VRChat). Without a video the slot
	/// shows black, like an idle AVPro screen.
	/// </summary>
	[Title( "VRC AVPro Video Screen (VRC2Sbox)" ), Category( "VRC2Sbox" ), Icon( "tv" )]
	public sealed class VrcVideoScreenComponent : Sandbox.Component, IUnityWrappable
	{
		[Property] public VrcVideoPlayerComponent Player { get; set; }
		/// <summary>Renderer (default: the ModelRenderer on this object).</summary>
		[Property] public Sandbox.ModelRenderer Renderer { get; set; }
		[Property] public int MaterialIndex { get; set; }
		[Property] public string TextureProperty { get; set; } = "_MainTex";
		[Property] public bool UseSharedMaterial { get; set; }
		/// <summary>Exported shader family of the slot ("poiyomi" or "lit"), picks the s&amp;box texture parameter.</summary>
		[Property] public string ShaderFamily { get; set; } = "lit";

		VideoMaterialBinding m_Binding;
		string m_Key;

		public UnityEngine.Component CreateUnityWrapper() => new VRC.SDK3.Video.Components.AVPro.VRCAVProVideoScreen( this );

		protected override void OnUpdate()
		{
			var r = SboxApi.Alive( Renderer ) ? Renderer : (SboxApi.Alive( GameObject ) ? SboxApi.GetComponent<Sandbox.ModelRenderer>( GameObject ) : null);
			if ( r == null ) return;
			string key = r.GetHashCode() + "|" + MaterialIndex + "|" + TextureProperty + "|" + UseSharedMaterial + "|" + ShaderFamily;
			if ( m_Binding == null || key != m_Key )
			{
				m_Key = key;
				m_Binding = new VideoMaterialBinding( r, Math.Max( 0, MaterialIndex ), TextureProperty, ShaderFamily, UseSharedMaterial );
			}
			Sandbox.Texture tex = SboxApi.Alive( Player ) ? Player.Texture : null;
			if ( tex == null )
			{
				try { tex = Sandbox.Texture.Black; } catch ( Exception ) { }   // s&box API: verify — Texture.Black
			}
			m_Binding.Apply( tex );
		}
	}
}
