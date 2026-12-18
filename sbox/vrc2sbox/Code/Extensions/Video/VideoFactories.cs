using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

// world.json component types written by Editor/Extensions/Video (SPEC §9.10):
//   "VRCUnityVideoPlayer", "VRCAVProVideoPlayer", "VRCAVProVideoScreen", "VRCAVProVideoSpeaker"
// and the world section extensions.video (RenderTexture users).

namespace VRC2Sbox.Extensions.Video
{
	static class VJson
	{
		public static float F( JsonObject j, string k, float def )
		{
			try
			{
				if ( j?[k] is JsonValue v )
				{
					if ( v.TryGetValue<double>( out var d ) ) return (float)d;
					if ( v.TryGetValue<bool>( out var b ) ) return b ? 1f : 0f;
				}
			}
			catch ( Exception ) { }
			return def;
		}

		public static int I( JsonObject j, string k, int def ) => (int)MathF.Round( F( j, k, def ) );

		public static bool B( JsonObject j, string k, bool def )
		{
			try
			{
				if ( j?[k] is JsonValue v )
				{
					if ( v.TryGetValue<bool>( out var b ) ) return b;
					if ( v.TryGetValue<double>( out var d ) ) return d != 0;
				}
			}
			catch ( Exception ) { }
			return def;
		}

		public static string S( JsonObject j, string k, string def )
		{
			try { if ( j?[k] is JsonValue v && v.TryGetValue<string>( out var s ) ) return s; }
			catch ( Exception ) { }
			return def;
		}

		/// <summary>Native component of type T behind a decoded §4 value (component wrapper, GameObject or native).</summary>
		public static T Native<T>( object v ) where T : Sandbox.Component
		{
			switch ( v )
			{
				case T t: return t;
				case UnityEngine.Component c: return c.NativeComponent as T;
				case UnityEngine.GameObject go: return go.Native != null ? SboxApi.GetComponent<T>( go.Native ) : null;
			}
			return null;
		}

		public static T Ref<T>( JsonObject j, string k, VrcLoadContext ctx ) where T : Sandbox.Component
		{
			var node = j?[k];
			if ( node == null || ctx?.DecodeValue == null ) return null;
			try { return Native<T>( ctx.DecodeValue( node ) ); }
			catch ( Exception ) { return null; }
		}

		/// <summary>Array of §4 values (plain JSON array, or a §4 "array" value).</summary>
		public static List<T> Refs<T>( JsonObject j, string k, VrcLoadContext ctx ) where T : Sandbox.Component
		{
			var list = new List<T>();
			var node = j?[k];
			if ( node == null || ctx?.DecodeValue == null ) return list;
			try
			{
				if ( node is JsonArray arr )
				{
					foreach ( var e in arr ) { var c = e == null ? null : Native<T>( ctx.DecodeValue( e ) ); if ( c != null ) list.Add( c ); }
				}
				else if ( ctx.DecodeValue( node ) is Array a )
				{
					foreach ( var e in a ) { var c = Native<T>( e ); if ( c != null ) list.Add( c ); }
				}
			}
			catch ( Exception ) { }
			return list;
		}
	}

	public abstract class VideoPlayerFactoryBase : IVrcComponentFactory
	{
		public abstract string Type { get; }
		protected abstract VrcVideoPlayerKind Kind { get; }

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject j, VrcLoadContext ctx )
		{
			var c = go.Components.Create<VrcVideoPlayerComponent>();
			c.Kind = Kind;
			c.InitialUrl = VJson.S( j, "url", "" ) ?? "";
			c.AutoPlay = VJson.B( j, "autoPlay", false );
			c.Loop = VJson.B( j, "loop", false );
			c.MaximumResolution = VJson.I( j, "maxResolution", 720 );
			c.UseLowLatency = VJson.B( j, "lowLatency", false );
			c.EnableAutomaticResync = VJson.B( j, "enableAutomaticResync", true );
			c.RenderMode = VJson.S( j, "renderMode", "RenderTexture" );
			c.TargetRenderTexture = VJson.S( j, "targetTexture", null );
			c.TargetMaterialProperty = VJson.S( j, "targetMaterialProperty", "_MainTex" ) ?? "_MainTex";
			c.AspectRatio = VJson.S( j, "aspectRatio", "FitInside" );
			if ( j?["targetSlots"] is JsonArray slots )
			{
				foreach ( var s in slots )
					if ( s is JsonObject so ) c.TargetSlots.Add( (VJson.I( so, "index", 0 ), VJson.S( so, "shader", "lit" )) );
			}
			c.Enabled = VJson.B( j, "enabled", true );
			return c;
		}

		public void Resolve( Sandbox.Component created, JsonObject j, VrcLoadContext ctx )
		{
			if ( created is not VrcVideoPlayerComponent c ) return;
			c.TargetRenderer = VJson.Ref<Sandbox.ModelRenderer>( j, "targetRenderer", ctx );
			c.TargetAudioSources.Clear();
			c.TargetAudioSources.AddRange( VJson.Refs<VrcAudioSource>( j, "audioSources", ctx ) );
			c.RefreshOutputs();
		}
	}

	public sealed class VRCUnityVideoPlayerFactory : VideoPlayerFactoryBase
	{
		public override string Type => "VRCUnityVideoPlayer";
		protected override VrcVideoPlayerKind Kind => VrcVideoPlayerKind.Unity;
	}

	public sealed class VRCAVProVideoPlayerFactory : VideoPlayerFactoryBase
	{
		public override string Type => "VRCAVProVideoPlayer";
		protected override VrcVideoPlayerKind Kind => VrcVideoPlayerKind.AVPro;
	}

	public sealed class VRCAVProVideoScreenFactory : IVrcComponentFactory
	{
		public string Type => "VRCAVProVideoScreen";

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject j, VrcLoadContext ctx )
		{
			var c = go.Components.Create<VrcVideoScreenComponent>();
			c.MaterialIndex = VJson.I( j, "materialIndex", 0 );
			c.TextureProperty = VJson.S( j, "textureProperty", "_MainTex" ) ?? "_MainTex";
			c.UseSharedMaterial = VJson.B( j, "useSharedMaterial", false );
			c.ShaderFamily = VJson.S( j, "shader", "lit" ) ?? "lit";
			c.Enabled = VJson.B( j, "enabled", true );
			return c;
		}

		public void Resolve( Sandbox.Component created, JsonObject j, VrcLoadContext ctx )
		{
			if ( created is not VrcVideoScreenComponent c ) return;
			c.Player = VJson.Ref<VrcVideoPlayerComponent>( j, "videoPlayer", ctx );
			c.Renderer = VJson.Ref<Sandbox.ModelRenderer>( j, "renderer", ctx ) ?? SboxApi.GetComponent<Sandbox.ModelRenderer>( c.GameObject );
			if ( c.Player == null ) Log.Warning( $"[VRC2Sbox] VRCAVProVideoScreen on '{c.GameObject?.Name}': no video player." );
		}
	}

	public sealed class VRCAVProVideoSpeakerFactory : IVrcComponentFactory
	{
		public string Type => "VRCAVProVideoSpeaker";

		public Sandbox.Component Create( Sandbox.GameObject go, JsonObject j, VrcLoadContext ctx )
		{
			var c = go.Components.Create<VrcVideoSpeakerComponent>();
			c.Mode = VJson.S( j, "mode", "StereoMix" ) ?? "StereoMix";
			c.ModeValue = VJson.I( j, "modeValue", -1 );
			c.Enabled = VJson.B( j, "enabled", true );
			return c;
		}

		public void Resolve( Sandbox.Component created, JsonObject j, VrcLoadContext ctx )
		{
			if ( created is not VrcVideoSpeakerComponent c ) return;
			c.Player = VJson.Ref<VrcVideoPlayerComponent>( j, "videoPlayer", ctx );
			c.Source = VJson.Ref<VrcAudioSource>( j, "audioSource", ctx ) ?? SboxApi.GetComponent<VrcAudioSource>( c.GameObject );
			if ( c.Player == null ) Log.Warning( $"[VRC2Sbox] VRCAVProVideoSpeaker on '{c.GameObject?.Name}': no video player." );
		}
	}

	/// <summary>
	/// world.json extensions.video: materials that sampled a Unity RenderTexture, so the texture later registered under that
	/// name (by a video player or another extension, <see cref="VrcVideoTextures.Register"/>) shows on them.
	/// </summary>
	public sealed class VideoWorldExtension : IVrcWorldExtension
	{
		public string Key => "video";

		public void OnWorldLoaded( JsonObject section, VrcLoadContext ctx )
		{
			if ( section?["renderTextures"] is not JsonArray rts ) return;
			int uses = 0;
			foreach ( var n in rts )
			{
				if ( n is not JsonObject rt ) continue;
				string name = VJson.S( rt, "name", null );
				if ( string.IsNullOrEmpty( name ) || rt["materials"] is not JsonArray mats ) continue;
				foreach ( var m in mats )
				{
					if ( m is not JsonObject mo ) continue;
					string path = VJson.S( mo, "path", null );
					string shader = VJson.S( mo, "shader", "lit" );
					if ( mo["properties"] is JsonArray props )
					{
						foreach ( var p in props )
						{
							if ( p is JsonValue pv && pv.TryGetValue<string>( out var prop ) )
							{
								VrcVideoTextures.AddMaterialUse( name, path, prop, shader );
								uses++;
							}
						}
					}
				}
			}
			if ( uses > 0 ) Log.Info( $"[VRC2Sbox] video: {uses} material input(s) bound to RenderTextures." );
		}
	}
}
