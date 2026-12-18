using System.Linq;

namespace VRC2Sbox;

/// <summary>
/// "Turnkey" component: placed on an object in an empty scene, it adds the <see cref="VrcWorldLoader"/>,
/// the <see cref="VrcNetworkBootstrap"/> (lobby + player pawns) and a camera if the scene has none.
/// </summary>
[Title( "VRChat World Bootstrapper" ), Category( "VRC2Sbox" ), Icon( "rocket_launch" )]
public sealed class VrcWorldBootstrapper : Sandbox.Component
{
	/// <summary>Path of the world.json relative to Assets/ (empty: first <c>vrcworld/*/world.json</c> found).</summary>
	[Property] public string WorldJson { get; set; }

	[Property] public bool IncludeBakedLights { get; set; } = true;
	[Property] public bool ApplySceneSettings { get; set; } = true;

	/// <summary>Adds the network bootstrap (lobby, player pawns, _onPlayerJoined/_onPlayerLeft events).</summary>
	[Property] public bool EnableNetworking { get; set; } = true;

	/// <summary>Creates a camera if the scene contains none.</summary>
	[Property] public bool CreateCameraIfMissing { get; set; } = true;

	protected override void OnAwake()
	{
		// Camera first: the player pawn will take it over
		if ( CreateCameraIfMissing && !Scene.GetAllComponents<Sandbox.CameraComponent>().Any() )
		{
			var camGo = new Sandbox.GameObject( true, "Camera" );
			var cam = camGo.Components.Create<Sandbox.CameraComponent>();
			// s&box API: verify — CameraComponent.IsMainCamera / FieldOfView / ZNear
			cam.IsMainCamera = true;
			cam.FieldOfView = 80f;
			cam.ZNear = 2f;
			camGo.WorldPosition = new global::Vector3( 0, 0, 64 );
		}

		var loader = Components.Get<VrcWorldLoader>();
		if ( loader == null )
		{
			loader = Components.Create<VrcWorldLoader>( false );
			loader.WorldJson = WorldJson;
			loader.IncludeBakedLights = IncludeBakedLights;
			loader.ApplySceneSettings = ApplySceneSettings;
			loader.LoadOnStart = true;
			loader.Enabled = true;
		}
		else if ( string.IsNullOrEmpty( loader.WorldJson ) )
		{
			loader.WorldJson = WorldJson;
		}

		if ( EnableNetworking && !Scene.GetAllComponents<VrcNetworkBootstrap>().Any() )
			Components.Create<VrcNetworkBootstrap>();
	}
}
