using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

// URL resolution for the VRChat video players (SPEC §9.9 / §9.10).
//
// s&box's VideoPlayer only plays direct http(s) media URLs, and Sandbox.Http / VideoPlayer.Play refuse hosts that resolve
// to private or loopback addresses and raw IP hosts (Http.IsAllowed), except in the editor with -allowlocalhttp or in a
// standalone build. VRChat sends every URL through yt-dlp; here page URLs (YouTube, Twitch...) need a resolver endpoint
// (e.g. a self-hosted yt-dlp proxy) configured on VrcVideoSettings or in the project config file.

namespace VRC2Sbox.Extensions.Video
{
	/// <summary>How the resolver endpoint is used.</summary>
	public enum VideoResolverMode
	{
		/// <summary>The endpoint answers with an HTTP redirect to the media: the player opens the endpoint URL itself.</summary>
		Redirect,
		/// <summary>The endpoint answers with the direct URL as plain text, or JSON with a "url" member.</summary>
		Text,
	}

	/// <summary>Result of <see cref="VideoUrlResolver.ResolveAsync"/>.</summary>
	public struct VideoResolveResult
	{
		/// <summary>URL to give to Sandbox.VideoPlayer (null on error).</summary>
		public string Url;
		/// <summary>VideoError value (VRC.SDK3.Components.Video.VideoError) when <see cref="Url"/> is null.</summary>
		public int Error;
		public string Message;
		public bool Ok => !string.IsNullOrEmpty( Url );

		public static VideoResolveResult Success( string url ) => new VideoResolveResult { Url = url };
		public static VideoResolveResult Fail( VRC.SDK3.Components.Video.VideoError e, string message ) => new VideoResolveResult { Error = (int)e, Message = message };
	}

	/// <summary>Classification of a URL requested by a script.</summary>
	public enum VideoUrlKind
	{
		/// <summary>Empty, not absolute, or a scheme s&amp;box can't open (rtmp, rtsp, file...).</summary>
		Invalid,
		/// <summary>Looks like a media file / stream (extension, CDN pattern): played as-is.</summary>
		Direct,
		/// <summary>A known web page (YouTube, Twitch...) that needs the resolver.</summary>
		Page,
		/// <summary>Anything else: sent to the resolver when one is configured, else tried as a direct URL.</summary>
		Unknown,
	}

	public static class VideoUrlResolver
	{
		/// <summary>Media file extensions s&amp;box's player (ffmpeg) is expected to open.</summary>
		public static readonly HashSet<string> MediaExtensions = new( StringComparer.OrdinalIgnoreCase )
		{
			"mp4", "m4v", "webm", "mkv", "mov", "m3u8", "m3u", "mpd", "ts", "mts", "m2ts", "flv", "avi", "ogv", "ogg", "ogm",
			"wmv", "3gp", "mpg", "mpeg", "mp3", "wav", "aac", "m4a", "flac", "opus", "weba",
		};

		/// <summary>Hosts (and their subdomains) of web pages that need yt-dlp-like resolution.</summary>
		public static readonly string[] PageHosts =
		{
			"youtube.com", "youtu.be", "youtube-nocookie.com", "twitch.tv", "vimeo.com", "dailymotion.com", "dai.ly",
			"soundcloud.com", "nicovideo.jp", "nico.ms", "bilibili.com", "b23.tv", "tiktok.com", "twitter.com", "x.com",
			"streamable.com", "facebook.com", "fb.watch", "instagram.com", "reddit.com", "drive.google.com", "kick.com",
			"bandcamp.com", "mixcloud.com", "rumble.com", "odysee.com", "vk.com", "music.youtube.com",
		};

		/// <summary>Substrings of direct media URLs without a file extension (CDNs, manifests).</summary>
		public static readonly string[] DirectPatterns =
		{
			"googlevideo.com/videoplayback", "/videoplayback?", "mime=video", "mime=audio", "mime%3dvideo", "mime%3daudio",
			"/manifest/hls", "/manifest/dash", "format=m3u8", ".m3u8?", ".mp4?", ".webm?", "/hls/", "/playlist.m3u8",
			"ttvnw.net", "akamaized.net/", "cloudfront.net/", "b-cdn.net/", "vrcdn.live/", "vrcdn.video/", "/live/",
		};

		/// <summary>Classifies a URL (pure function, no network).</summary>
		public static VideoUrlKind Classify( string url )
		{
			if ( string.IsNullOrWhiteSpace( url ) ) return VideoUrlKind.Invalid;
			url = url.Trim();
			if ( !Uri.TryCreate( url, UriKind.Absolute, out var uri ) ) return VideoUrlKind.Invalid;
			if ( uri.Scheme != "http" && uri.Scheme != "https" ) return VideoUrlKind.Invalid;
			if ( IsDirectMediaUrl( url ) ) return VideoUrlKind.Direct;
			if ( IsPageHost( uri.Host ) ) return VideoUrlKind.Page;
			return VideoUrlKind.Unknown;
		}

		/// <summary>True for http(s) URLs whose path has a media extension or that match a known CDN / manifest pattern.</summary>
		public static bool IsDirectMediaUrl( string url )
		{
			if ( string.IsNullOrWhiteSpace( url ) ) return false;
			if ( !Uri.TryCreate( url.Trim(), UriKind.Absolute, out var uri ) ) return false;
			if ( uri.Scheme != "http" && uri.Scheme != "https" ) return false;
			if ( IsPageHost( uri.Host ) ) return false;
			string ext = Extension( uri.AbsolutePath );
			if ( ext != null && MediaExtensions.Contains( ext ) ) return true;
			string lower = url.ToLowerInvariant();
			foreach ( var p in DirectPatterns )
				if ( lower.Contains( p ) ) return true;
			return false;
		}

		public static bool IsPageHost( string host )
		{
			if ( string.IsNullOrEmpty( host ) ) return false;
			host = host.ToLowerInvariant().TrimEnd( '.' );
			foreach ( var h in PageHosts )
				if ( host == h || host.EndsWith( "." + h, StringComparison.Ordinal ) ) return true;
			return false;
		}

		/// <summary>Extension of a URL path (no dot, lower case), or null.</summary>
		public static string Extension( string path )
		{
			if ( string.IsNullOrEmpty( path ) ) return null;
			int slash = path.LastIndexOf( '/' );
			int dot = path.LastIndexOf( '.' );
			if ( dot < 0 || dot < slash || dot == path.Length - 1 ) return null;
			return path.Substring( dot + 1 ).ToLowerInvariant();
		}

		/// <summary>
		/// Rewrites URL forms VRChat accepts but s&amp;box can't open into an http(s) equivalent when one exists:
		/// <c>rtspt://stream.vrcdn.live/live/KEY</c> → <c>https://stream.vrcdn.live/live/KEY.live.ts</c> (VRCDN's MPEG-TS output).
		/// Returns the URL unchanged otherwise.
		/// </summary>
		public static string Normalize( string url )
		{
			if ( string.IsNullOrWhiteSpace( url ) ) return "";
			url = url.Trim();
			// VRChat SDK: verify — VRCDN's HTTP MPEG-TS endpoint naming (".live.ts").
			const string vrcdn = "stream.vrcdn.live/live/";
			foreach ( var scheme in new[] { "rtspt://", "rtsp://", "rtmp://" } )
			{
				if ( !url.StartsWith( scheme + vrcdn, StringComparison.OrdinalIgnoreCase ) ) continue;
				string key = url.Substring( scheme.Length + vrcdn.Length ).Trim( '/' );
				if ( key.Length == 0 ) return url;
				return "https://" + vrcdn + key + (key.EndsWith( ".ts", StringComparison.OrdinalIgnoreCase ) ? "" : ".live.ts");
			}
			return url;
		}

		/// <summary>
		/// Endpoint URL for a page URL. "{url}" in the endpoint is replaced by the escaped URL ("{height}" by the max
		/// resolution); otherwise "?url=&lt;escaped&gt;" (or "&amp;url=") is appended.
		/// </summary>
		public static string BuildResolverUrl( string endpoint, string url, int maxHeight = 0 )
		{
			if ( string.IsNullOrWhiteSpace( endpoint ) ) return null;
			endpoint = endpoint.Trim();
			string esc = Uri.EscapeDataString( url ?? "" );
			string h = (maxHeight > 0 ? maxHeight : 1080).ToString( System.Globalization.CultureInfo.InvariantCulture );
			if ( endpoint.Contains( "{url}" ) ) return endpoint.Replace( "{url}", esc ).Replace( "{height}", h );
			return endpoint + (endpoint.Contains( '?' ) ? "&" : "?") + "url=" + esc;
		}

		/// <summary>Reads a direct URL from a resolver's text answer: a bare URL, or JSON with "url" / "directUrl" / "stream_url".</summary>
		public static string ExtractUrl( string body )
		{
			if ( string.IsNullOrWhiteSpace( body ) ) return null;
			body = body.Trim();
			if ( body.StartsWith( "{" ) )
			{
				try
				{
					var o = JsonNode.Parse( body ) as JsonObject;
					foreach ( var k in new[] { "url", "directUrl", "direct_url", "stream_url", "streamUrl", "result" } )
						if ( o?[k] is JsonValue v && v.TryGetValue<string>( out var s ) && IsHttp( s ) ) return s.Trim();
					// yt-dlp -J output: requested_formats / formats[-1]
					if ( o?["requested_formats"] is JsonArray rf && rf.Count > 0 && rf[0]?["url"] is JsonValue rv && rv.TryGetValue<string>( out var rs ) && IsHttp( rs ) ) return rs;
				}
				catch ( Exception ) { }
				return null;
			}
			// First line that looks like a URL (yt-dlp -g prints one per stream)
			foreach ( var line in body.Split( '\n' ) )
			{
				var l = line.Trim();
				if ( IsHttp( l ) ) return l;
			}
			return null;
		}

		static bool IsHttp( string s ) => !string.IsNullOrEmpty( s ) && (s.StartsWith( "http://", StringComparison.OrdinalIgnoreCase ) || s.StartsWith( "https://", StringComparison.OrdinalIgnoreCase ));

		/// <summary>True if Http.IsAllowed is expected to refuse the host (IP literal or localhost), outside the editor's -allowlocalhttp.</summary>
		public static bool IsLikelyBlockedHost( string url )
		{
			if ( !Uri.TryCreate( url ?? "", UriKind.Absolute, out var uri ) ) return false;
			return uri.IsLoopback || uri.HostNameType == UriHostNameType.IPv4 || uri.HostNameType == UriHostNameType.IPv6
				|| uri.Host.EndsWith( ".local", StringComparison.OrdinalIgnoreCase );
		}

		/// <summary>
		/// Resolves a script-supplied URL into something Sandbox.VideoPlayer can open. Direct URLs return synchronously
		/// (completed task). Never throws.
		/// </summary>
		public static Task<VideoResolveResult> ResolveAsync( string url, int maxHeight = 0 )
		{
			var cfg = VrcVideoConfig.Current;
			url = Normalize( url );
			var kind = Classify( url );
			switch ( kind )
			{
				case VideoUrlKind.Invalid:
					return Task.FromResult( VideoResolveResult.Fail( VRC.SDK3.Components.Video.VideoError.InvalidURL,
						$"'{url}' is not an http(s) URL (s&box video players only open http/https)." ) );
				case VideoUrlKind.Direct:
					return Task.FromResult( VideoResolveResult.Success( url ) );
			}

			string endpoint = cfg.ResolverEndpoint;
			if ( string.IsNullOrWhiteSpace( endpoint ) )
			{
				if ( kind == VideoUrlKind.Unknown ) return Task.FromResult( VideoResolveResult.Success( url ) ); // maybe a stream: try it
				return Task.FromResult( VideoResolveResult.Fail( VRC.SDK3.Components.Video.VideoError.InvalidURL,
					$"'{url}' is a web page, not a media URL: set a resolver endpoint (VrcVideoSettings.ResolverEndpoint or {VrcVideoConfig.ConfigPath}) to play it." ) );
			}

			string request = BuildResolverUrl( endpoint, url, maxHeight );
			if ( cfg.ResolverMode == VideoResolverMode.Redirect ) return Task.FromResult( VideoResolveResult.Success( request ) );
			return FetchAsync( request, url );
		}

		static async Task<VideoResolveResult> FetchAsync( string request, string original )
		{
			try
			{
				// s&box API: verify — Http.RequestStringAsync( url, method, content, headers, token ); refused hosts throw.
				string body = await Sandbox.Http.RequestStringAsync( request );
				var direct = ExtractUrl( body );
				if ( direct == null )
					return VideoResolveResult.Fail( VRC.SDK3.Components.Video.VideoError.PlayerError, $"resolver returned no URL for '{original}'." );
				return VideoResolveResult.Success( direct );
			}
			catch ( Exception e )
			{
				return VideoResolveResult.Fail( VRC.SDK3.Components.Video.VideoError.PlayerError, $"resolver request failed for '{original}': {e.Message}" );
			}
		}
	}

	/// <summary>
	/// Effective video settings: the scene's <see cref="VrcVideoSettings"/> component when present, else the project config
	/// file <see cref="ConfigPath"/> (FileSystem.Data first, then FileSystem.Mounted), e.g.
	/// <c>{ "resolverEndpoint": "https://my-resolver.example/resolve?url={url}", "resolverMode": "redirect", "loadTimeout": 30 }</c>.
	/// </summary>
	public sealed class VrcVideoConfig
	{
		public const string ConfigPath = "vrc2sbox/video.json";

		public string ResolverEndpoint = "";
		public VideoResolverMode ResolverMode = VideoResolverMode.Redirect;
		public float LoadTimeout = 30f;

		static VrcVideoConfig s_file;

		/// <summary>Settings from the config file (read once; <see cref="Reload"/> to re-read).</summary>
		public static VrcVideoConfig File => s_file ??= ReadFile();

		public static void Reload() => s_file = null;

		/// <summary>Settings forced by code (menus, tools, tests); null = scene component / file.</summary>
		public static VrcVideoConfig Override { get; set; }

		/// <summary><see cref="Override"/>, else the scene component when one exists, else the file.</summary>
		public static VrcVideoConfig Current
		{
			get
			{
				if ( Override != null ) return Override;
				var s = VrcVideoSettings.Instance;
				var f = File;
				if ( s == null ) return f;
				return new VrcVideoConfig
				{
					ResolverEndpoint = string.IsNullOrWhiteSpace( s.ResolverEndpoint ) ? f.ResolverEndpoint : s.ResolverEndpoint,
					ResolverMode = string.IsNullOrWhiteSpace( s.ResolverEndpoint ) ? f.ResolverMode : s.ResolverMode,
					LoadTimeout = s.LoadTimeout > 0 ? s.LoadTimeout : f.LoadTimeout,
				};
			}
		}

		/// <summary>Parses the config JSON (public for tests).</summary>
		public static VrcVideoConfig Parse( string json )
		{
			var c = new VrcVideoConfig();
			if ( string.IsNullOrWhiteSpace( json ) ) return c;
			try
			{
				if ( JsonNode.Parse( json ) is not JsonObject o ) return c;
				if ( o["resolverEndpoint"] is JsonValue e && e.TryGetValue<string>( out var es ) ) c.ResolverEndpoint = es ?? "";
				if ( o["resolverMode"] is JsonValue m && m.TryGetValue<string>( out var ms ) )
					c.ResolverMode = string.Equals( ms, "text", StringComparison.OrdinalIgnoreCase ) || string.Equals( ms, "json", StringComparison.OrdinalIgnoreCase )
						? VideoResolverMode.Text : VideoResolverMode.Redirect;
				if ( o["loadTimeout"] is JsonValue t && t.TryGetValue<double>( out var td ) && td > 0 ) c.LoadTimeout = (float)td;
			}
			catch ( Exception ex ) { Log.Warning( $"[VRC2Sbox] video config: {ex.Message}" ); }
			return c;
		}

		static VrcVideoConfig ReadFile()
		{
			try
			{
				foreach ( var fs in new[] { Sandbox.FileSystem.Data, Sandbox.FileSystem.Mounted } )
					if ( fs != null && fs.FileExists( ConfigPath ) ) return Parse( fs.ReadAllText( ConfigPath ) );
			}
			catch ( Exception e ) { Log.Warning( $"[VRC2Sbox] video config {ConfigPath}: {e.Message}" ); }
			return new VrcVideoConfig();
		}
	}

	/// <summary>Scene-level settings of the VRChat video players (one per scene, e.g. on the world loader object).</summary>
	[Title( "VRChat Video Settings (VRC2Sbox)" ), Category( "VRC2Sbox" ), Icon( "settings" )]
	public sealed class VrcVideoSettings : Sandbox.Component
	{
		/// <summary>Resolver for page URLs (YouTube, Twitch...). "{url}" / "{height}" placeholders, else "?url=" is appended.</summary>
		[Property] public string ResolverEndpoint { get; set; } = "";
		[Property] public VideoResolverMode ResolverMode { get; set; } = VideoResolverMode.Redirect;
		/// <summary>Seconds before a load that never completes raises OnVideoError(PlayerError).</summary>
		[Property] public float LoadTimeout { get; set; } = 30f;

		static VrcVideoSettings s_instance;

		public static VrcVideoSettings Instance
		{
			get
			{
				if ( SboxApi.Alive( s_instance ) ) return s_instance;
				s_instance = null;
				var scene = SboxApi.Scene;
				if ( scene == null ) return null;
				try
				{
					foreach ( var s in scene.GetAllComponents<VrcVideoSettings>() ) { s_instance = s; break; }
				}
				catch ( Exception ) { }
				return s_instance;
			}
		}

		protected override void OnEnabled() => s_instance = this;
		protected override void OnDisabled() { if ( s_instance == this ) s_instance = null; }
	}
}
