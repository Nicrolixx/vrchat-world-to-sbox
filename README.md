# vrchat-world-to-sbox (VRC2Sbox)

**Convert VRChat worlds — geometry, materials, components and Udon scripts — into playable, multiplayer [s&box](https://sbox.game) scenes.**

VRC2Sbox has two halves:

1. **A Unity editor package** that you drop into a VRChat world project (SDK3 Worlds). It exports the open scene — meshes, materials, textures, sounds, lights, colliders, VRChat components and every Udon program — into an s&box project.
2. **An s&box project/library** that re-implements the parts of the Unity API and the VRChat SDK that worlds rely on (`Transform`, `Physics`, `VRCPlayerApi`, `Networking`, `SendCustomEvent`, synced variables, ownership…), plus a **Udon virtual machine** and a **world loader**. Your scripts run in s&box with little or no change.

> **Status: experimental, not yet validated in the real engines.** Every C# file compiles with 0 errors, but against hand-written stubs of the Unity, VRChat and s&box APIs (written from memory), not the real assemblies. The Unity math library and the Udon VM have been unit-tested. Expect a round of small API fixes the first time you open it in Unity and s&box. See [Verification status](#verification-status).

---

## Table of contents

- [Features](#features)
- [How it works](#how-it-works)
- [Requirements](#requirements)
- [Quick start](#quick-start)
- [Exporter options](#exporter-options)
- [Controls in s&box](#controls-in-sbox)
- [Script support](#script-support)
- [Networking](#networking)
- [Extensions: Light Volumes, AudioLink, Poiyomi](#extensions-light-volumes-audiolink-poiyomi)
- [Video players: Unity/AVPro, ProTV, USharpVideo](#video-players-unityavpro-protv-usharpvideo)
- [What is and isn't converted](#what-is-and-isnt-converted)
- [Repository layout](#repository-layout)
- [Verification status](#verification-status)
- [Troubleshooting](#troubleshooting)
- [Contributing](#contributing)
- [Legal](#legal)
- [License](#license)

---

## Features

- **One-click export** from Unity: `Tools › VRC2Sbox › Export World`.
- **Geometry**: meshes as OBJ + `.vmdl` (ModelDoc), deduplicated, sub-meshes mapped to material slots, skinned meshes baked in their current pose, terrains baked to meshes, LOD0 only (optional).
- **Materials**: Standard, Standard (Specular), Autodesk Interactive, Unlit, Legacy, Mobile, VRChat Mobile, Poiyomi, lilToon, UTS and Silent's shaders mapped to `.vmat` files using the VRC2Sbox lit shader (or s&box's `complex.shader`). Colour, normal map, roughness (generated from smoothness), metalness, emission, cutout and transparency are kept.
- **Components**: Box/Sphere/Capsule/Mesh colliders, Rigidbody, Directional/Point/Spot lights, AudioSource, VRC Pickup, VRC ObjectSync, VRC Station, scene descriptor (spawns, respawn height), ambient light, fog and skybox.
- **Scripts, two paths**:
  - **UdonSharp with source** → transpiled C# compiled by s&box against the Unity/VRChat shim.
  - **Anything else** (Udon Graph, Udon Assembly, CyanTrigger, UdonSharp whose source is lost) → the compiled Udon program (bytecode + heap) runs in the bundled **Udon VM**, with about 2,700 externs implemented.
- **Multiplayer**: network events, Manual/Continuous synced variables, ownership, late-joiner state, object sync, pickups, stations and teleports.
- **Third-party world systems** (see [Extensions](#extensions-light-volumes-audiolink-poiyomi)):
  - **VRC Light Volumes**: baked volumes, additive volumes, point/spot/area light volumes, AudioLink and TV-GI drivers.
  - **AudioLink**: native s&box re-implementation with the full 128×64 `_AudioTexture`, the shader API and the C# API for scripts.
  - **Poiyomi** (world materials): dedicated s&box shader with toon/realistic lighting, matcap, rim, emission, AudioLink and Light Volumes.
  - **Video players**: VRCUnityVideoPlayer and VRCAVProVideoPlayer on s&box's `VideoPlayer`, plus **ProTV** (2.x and 3.x) and **USharpVideo**, with a native in-world TV control panel.
- **Player**: an s&box `PlayerController` spawns at the world's spawn points, with an interact prompt, pickups and respawn below the respawn height.
- **Export report** listing everything that couldn't be converted, per object.

## How it works

```mermaid
flowchart LR
    subgraph Unity["Unity 2022.3 + VRChat SDK"]
        S[World scene] --> E[VRC2Sbox exporter]
    end
    E -->|world.json| A[(s&box Assets/vrcworld/&lt;world&gt;)]
    E -->|.obj .vmdl .vmat textures sounds| A
    E -->|.udonprog.json| A
    E -->|transpiled UdonSharp .cs| C[(s&box Code/VrcConverted/&lt;world&gt;)]
    subgraph Sbox["s&box"]
        L[VrcWorldLoader] --> H[VrcUdonHost]
        H --> VM[Udon VM]
        H --> US[UdonSharp classes]
        VM --> SH[UnityEngine + VRChat SDK shim]
        US --> SH
        SH --> N[VrcNetworkHub RPC router]
    end
    A --> L
    C --> US
```

### Coordinate spaces

Unity is Y-up, left-handed, in metres. s&box is Z-up (X forward, Y left), right-handed, in inches (1 m = 39.3701 units).

| Quantity | Unity → s&box |
|---|---|
| Position | `(u.z, -u.x, u.y) × 39.3701` |
| Direction / normal | `(u.z, -u.x, u.y)` |
| Rotation (quaternion) | `(-u.z, u.x, -u.y, u.w)` |
| Scale | `(u.z, u.x, u.y)` |
| Triangles / UVs | winding reversed, `v' = 1 − v` |

**Scripts always keep working in Unity space** (metres, Y-up). The conversion only happens at the shim boundary (`Transform`, `Rigidbody`, `Physics`, player positions…), so a script that does `transform.position += Vector3.up` behaves exactly as it did in VRChat.

The full cross-component contract (file formats, value encoding, event table, Udon bytecode format) is in **[docs/SPEC.md](docs/SPEC.md)**.

## Requirements

| Side | Requirement |
|---|---|
| Unity | Unity **2022.3** (the VRChat version) with the **VRChat SDK3 Worlds** package (`com.vrchat.worlds`, UdonSharp is included from 3.4). Without the SDK, only geometry, materials, lights and audio are exported. |
| s&box | A current s&box editor install. |

You need the **Unity project** of the world. VRC2Sbox works on scenes, not on uploaded `.vrcw` bundles. If you lost the project of a world **you made**, see [Recovering a lost project](#recovering-a-lost-project).

## Quick start

### 1. Install the Unity package

Either:
- copy `unity/Packages/com.negrolix.vrc2sbox` into your world project's `Packages/` folder, **or**
- `Window › Package Manager › + › Add package from disk…` and pick `unity/Packages/com.negrolix.vrc2sbox/package.json`.

### 2. Export the world

1. Open the world scene.
2. `Tools › VRC2Sbox › Export World`.
3. Set the **s&box project folder** to this repo's `sbox/vrc2sbox` folder (or any s&box project that contains the `Code/` folder from `sbox/vrc2sbox`).
4. Adjust the options and click **Export world**.

The exporter writes:

```
Assets/vrcworld/<world>/world.json              hierarchy, transforms, components
Assets/vrcworld/<world>/models/*.obj + *.vmdl   meshes (already in s&box space)
Assets/vrcworld/<world>/materials/*.vmat        materials
Assets/vrcworld/<world>/textures/               textures (copied, or re-encoded to PNG; *_gen = generated)
Assets/vrcworld/<world>/sounds/                 wav / mp3 / ogg
Assets/vrcworld/<world>/udon/*.udonprog.json    compiled Udon programs (run by the VM)
Assets/vrcworld/<world>/export_report.txt       everything that wasn't converted
Code/VrcConverted/<world>/*.cs                  transpiled UdonSharp + generated partials (*.vrc2sbox.g.cs)
```

### 3. Play it in s&box

1. Open `sbox/vrc2sbox/vrc2sbox.sbproj` in s&box.
2. Open `scenes/vrcworld.scene`. It contains a `VrcWorldBootstrapper` that loads the first world found under `Assets/vrcworld/`. To pick a specific world, set its `WorldJson` property (e.g. `vrcworld/myworld/world.json`).
3. Press **Play**.

To use it in your own scene, add a GameObject with a `VrcWorldBootstrapper` component. It adds the camera, `VrcWorldLoader` and `VrcNetworkBootstrap` for you.

## Exporter options

| Option | Effect |
|---|---|
| Include inactive objects | Export disabled objects too (they are often enabled by scripts). |
| Baked lights | Also export lights that were *Baked*-only in Unity, as real-time lights. |
| LOD0 only | Skip renderers of LOD levels above 0. |
| Terrain to mesh | Convert Unity terrains to a mesh + collider (first texture layer only). |
| Transpile UdonSharp | Convert UdonSharp source to C#. If off, or if the source is missing, the Udon VM runs the compiled program instead. |
| Max texture size | Downscale larger textures. |
| Flip normal map green channel | Tick if bumps look inverted. |
| Compensate OBJ axis | Tick if models appear **lying on their side** in s&box (adds `import_rotation` to the `.vmdl`). |
| Use VRC2Sbox shaders (Light Volumes, AudioLink, Poiyomi) | On (default): standard materials use `vrc2sbox_lit.shader` and Poiyomi materials use `vrc2sbox_poiyomi.shader`. Off: everything falls back to s&box's `complex.shader` (no Light Volumes or AudioLink on materials). |
| Clean output folder | Delete `Assets/vrcworld/<world>/` and `Code/VrcConverted/<world>/` before exporting. |

## Controls in s&box

| Input (s&box action) | Default | Effect |
|---|---|---|
| `use` | E | Interact (`Interact()`), pick up or drop a pickup; on a TV screen, open/close the TV control panel |
| `attack1` | Left mouse | Use the held pickup (`OnPickupUseDown/Up`) |
| `drop` | — | Drop the held pickup |
| Movement | WASD / Space / Shift | s&box `PlayerController` |

The interaction text (`InteractionText` / `interactText`) appears on the HUD when you look at an interactable within its proximity.

## Script support

### UdonSharp (source available)

The transpiler keeps your code almost untouched:
- the whole file is wrapped in `namespace VrcConverted.<world> { … }` and the `using` directives are moved inside it, so `Vector3`, `GameObject`… resolve to the shim instead of s&box's own types;
- each `UdonSharpBehaviour` class becomes `partial`;
- a generated partial (`*.vrc2sbox.g.cs`) adds the event table, field access and sync serialization, built from Unity reflection on the compiled class;
- `COMPILER_UDONSHARP`, `UDONSHARP`, `UDON` and `VRC_SDK_VRCSDK3` are defined, so `#if` blocks behave as in VRChat.

`UdonSharpBehaviour` in s&box is a **plain class hosted by a `VrcUdonHost` component**, not an s&box `Component`. That's intentional: names like `transform`, `GetComponent<T>()` and `Destroy()` keep their Unity meaning without clashing with s&box's.

### Udon VM (no source)

Udon Graph, Udon Assembly and source-less UdonSharp programs are exported as `*.udonprog.json` (bytecode, heap, symbol table, entry points, sync metadata) and interpreted by `VRC2Sbox.Udon.UdonVm`:
- full instruction set (`PUSH`, `POP`, `JUMP`, `JUMP_IF_FALSE`, `JUMP_INDIRECT`, `COPY`, `EXTERN`, `ANNOTATION`);
- bytecode pre-decoded, each extern resolved once and cached;
- **~2,700 extern signatures** implemented: all primitive operators and conversions, `System.Convert`, strings, arrays of 60 element types, `Math`, `DateTime`, most of `UnityEngine` (vectors, quaternions, `Mathf`, `Transform`, `GameObject`, physics, audio, renderers…) and the VRChat SDK;
- unknown externs log **one** warning and return a default value, and the program keeps running;
- a safety limit of 10 million instructions per event.

Both paths go through the same `IVrcProgram` interface, so they can call each other (`SendCustomEvent`, `GetProgramVariable`, `GetComponent<UdonBehaviour>()`…).

### Supported events

`Start`, `Update`, `LateUpdate`, `FixedUpdate`, `OnEnable`, `OnDisable`, `OnDestroy`, `Interact`, `OnPickup`, `OnDrop`, `OnPickupUseDown/Up`, `OnPlayerJoined/Left`, `OnPlayerTriggerEnter/Exit/Stay`, `OnPlayerCollisionEnter/Exit`, `OnTriggerEnter/Exit/Stay`, `OnCollisionEnter/Exit`, `OnDeserialization`, `OnPreSerialization`, `OnPostSerialization`, `OnOwnershipTransferred`, `OnPlayerRespawn`, `OnStationEntered/Exited`, `OnVideoReady/Start/Play/Pause/End/Loop/Error`, plus custom events, delayed events (`SendCustomEventDelayedSeconds/Frames`) and network events.

## Networking

- The loader runs on **every peer** and builds the same hierarchy, so world objects are **not** network-spawned.
- A single `VrcNetworkHub` component (a networked scene object) routes everything through broadcast RPCs, addressed by the object's export id and the component's rank on that object: network events, synced variables (`VrcSyncCodec` payloads), `VRCObjectSync` transforms (10 Hz, unreliable), pickups, stations, teleports, ownership, the player list and server time.
- **Ownership** is per GameObject, as in VRChat. A replicated table maps object → player, and the master (the host) owns everything by default.
- **Players**: the host assigns stable `playerId`s and broadcasts the list. Late joiners request the current state once their world has loaded.
- **Offline** (no lobby after 1.5 s), everything runs locally with a single local player, id 1.
- `Start` waits until the world has finished loading and the local player is known, then `OnPlayerJoined` is replayed for every present player, as in VRChat.

## Extensions: Light Volumes, AudioLink, Poiyomi

Popular VRChat world systems are handled by **extensions** ([docs/SPEC.md §9](docs/SPEC.md)). Each one claims its components before the generic Udon/UdonSharp handling, so these systems run as native s&box code instead of being transpiled or interpreted. Nothing needs to be installed: they're detected automatically when the world uses them.

### VRC Light Volumes ([REDSIM](https://github.com/REDSIM/VRCLightVolumes))

- The baked 3D atlas is exported as raw half-float data (`lightvolumes/atlas.rgba16f`) and rebuilt as an s&box volume texture.
- Every `LightVolume` / `PointLightVolume` becomes an s&box component. Dynamic ones follow their GameObject each frame, and the runtime uploads the same `_UdonLightVolume*` globals as `LightVolumeManager`.
- **Supported:** regular and additive volumes, edge blending, probe blending, sharp bounds, point/spot/area light volumes with LUTs, cookies, cubemaps and GGX speculars, `LightVolumeAudioLink`, and TV GI from a static or runtime texture.
- Scripts can still drive volumes through `VRCLightVolumes.LightVolumeInstance` / `PointLightVolumeInstance` (colour, intensity, enabled…).
- Shaders: `lightvolumes.hlsl` is a port of `LightVolumes.cginc`, and `vrc2sbox_lit.shader` (the default for standard materials) replaces s&box's indirect diffuse with Light Volumes lighting where volumes exist.
- **Not supported:** point-light shadows, froxel clustering (lights are looped instead), auto-updating cookies, interpolated Unity light probes, and the debugger/detector extras.

### AudioLink ([llealloo](https://github.com/llealloo/audiolink))

- The AudioLink CustomRenderTexture is reproduced **on the CPU**, pixel-compatible with every `ALPASS_*` section. That covers the 4-band history, DFT spectrum, waveform, VU/auto-gain, filtered bands, chronotensity, theme colours, ColorChord, autocorrelator, time/player info and global strings, in about 0.8 ms per frame with no allocations.
- The texture is uploaded each frame as the global `_AudioTexture`. `audiolink.hlsl` keeps the whole `AudioLink.cginc` API with the same names, so `AudioLinkData(ALPASS_AUDIOLINK + uint2(0, 0))` works as-is.
- Scripts: the `AudioLink.AudioLink` and `AudioLink.AudioLinkController` shims expose the same members (`audioSource`, `audioData` readback, `SetMediaPlaying`…). C# code can also use `VRC2Sbox.Extensions.AudioLink.AudioLinkRuntime` (SPEC §9.4).
- `AudioReactiveLight`, `AudioReactiveObject` and `AudioReactiveSurface` are native. The controller has no UI: its slider values are applied at start.
- **Audio input:** for a regular `AudioSource`, s&box doesn't expose the mixed output of a sound, so AudioLink analyses the **clip**, kept in sync with the playback position. When AudioLink listens to a **video player speaker**, the video's audio is captured from its dedicated mixer and fed to AudioLink directly (see [Video players](#video-players-unityavpro-protv-usharpvideo)).

### Poiyomi ([Poiyomi](https://github.com/poiyomi/PoiyomiToonShader)) for world materials

- Poiyomi Toon / Pro materials, locked or not, are exported to `vrc2sbox_poiyomi.shader`.
- **Supported:** blend modes (opaque, cutout, alpha blend, additive), cull mode, main texture with tiling, offset and panning, colour/saturation/brightness, alpha mask, normal and detail normal maps, Mochie metallic/smoothness maps, AO, realistic or toon lighting (ramp, smooth border, wrapped, flat, shadow strength/colour, min/max brightness), Light Volumes (including Poiyomi's LV speculars), matcap 0, rim light, emission 0 and 1 (map, mask, scroll, blink, theme colours) with AudioLink on emission, matcap and rim, and decal 0 (best effort).
- **Not supported** (listed per material in `export_report.txt`): outlines, fur, grab pass, dissolve, glitter, parallax, subsurface scattering, matcaps 1–3, rim 1, decals 1–3, hue shift, global masks, LTCGI, UV channels other than UV0. Vertex colours aren't exported yet (OBJ has no colour stream).

## Video players: Unity/AVPro, ProTV, USharpVideo

### VRCUnityVideoPlayer and VRCAVProVideoPlayer

- Both run on s&box's `Sandbox.VideoPlayer` through `VrcVideoPlayerComponent` ([SPEC §9.9–9.10](docs/SPEC.md)).
- **Scripts:** the VRChat API is complete (`LoadURL`, `PlayURL`, `Play`, `Pause`, `Stop`, `SetTime`, `GetTime`, `GetDuration`, `IsPlaying`, `IsReady`, `Loop`…) for transpiled UdonSharp and for the Udon VM (99 externs). Every video event (`OnVideoReady/Start/Play/Pause/End/Loop/Error`) is sent to all the scripts on the player's object, as in VRChat.
- **Picture:** material overrides on renderers, AVPro screens (`VRCAVProVideoScreen`) and RenderTexture targets. Materials that use the RenderTexture get the live video, and so does Light Volumes TV GI.
- **Audio:** the sound plays at the nearest enabled speaker (AudioSource / `VRCAVProVideoSpeaker`), with its volume and distances, on a dedicated mixer. That mixer is captured, so **AudioLink reacts to videos**.

### Links: what can be played

s&box's video player only accepts **direct http(s) media URLs** (mp4, webm, m3u8/HLS, …). It has no yt-dlp like VRChat.

| URL | Result |
|---|---|
| Direct media files and streams, known CDNs | play as-is |
| `rtspt://stream.vrcdn.live/live/KEY` | rewritten to VRCDN's HTTPS `.live.ts` stream |
| YouTube, Twitch and other web pages | need a **resolver**: set `ResolverEndpoint` on a `VrcVideoSettings` component, or in `vrc2sbox/video.json`, to a service you host (for example a small yt-dlp proxy) that returns or redirects to the direct media URL. Without one, scripts receive `OnVideoError(InvalidURL)`. |

A resolver on `localhost` only works in the s&box editor launched with `-allowlocalhttp`, or in standalone builds.

### ProTV and USharpVideo

- ProTV (**2.x and 3.x**) and USharpVideo are UdonSharp packages: the transpiler converts the copy in your Unity project, including ProTV 3's multi-file `TVManager` and its SDK helpers. No ProTV code ships in this repository.
- Their own controls are uGUI, which isn't rendered in s&box, so every converted TV gets a **native control panel**: look at a screen and press **E**.
- **Panel controls:** URL box (Enter or Play), Queue (ProTV 3 queue plugin), seek bar with time or LIVE, play/pause, stop, skip, loop, resync, lock/unlock, mute, volume, playlist and queue.
- The panel drives ProTV through its own `IN_*` variables and `_Events` (and USharpVideo through its public methods), so the TV's sync, ownership and master/authorized-user locks behave as in VRChat. A bare video player gets a local-only fallback.
- **Limits:** ProTV's blit shader effects (gamma, aspect, 3D modes, custom materials) aren't reproduced. Skybox swapping is stored but not applied. ProTV 2 has no loop toggle in the panel.

## What is and isn't converted

| Converted | Partially | Not converted (logged in the report) |
|---|---|---|
| Hierarchy, transforms, active state | Shaders: colour, normal, roughness, metalness, emission, cutout, transparency (Poiyomi: see above) | Animator / Animation |
| VRC Light Volumes, AudioLink | AudioLink: clip-based analysis only | LTCGI, other custom lighting systems |
| Meshes, sub-meshes, skinned meshes (baked pose) | Terrain: first texture layer only | Particle systems |
| Colliders, Rigidbody | Fog: exponential approximated as linear | UI (Canvas, uGUI, TextMeshPro: stub objects only, no rendering) |
| Lights (real-time) | Skybox: best effort | Mirrors, portals, avatar pedestals |
| Video players (Unity, AVPro), ProTV, USharpVideo | YouTube/Twitch links need a resolver; ProTV blit effects | Packages' own uGUI controls (replaced by the native panel) |
| Audio sources | Material changes from scripts: main colour only | Lightmaps, light/reflection probes, post-processing |
| Udon / UdonSharp scripts | | `VRC.SDK3.Data` (`DataList`, `DataDictionary`) |
| Pickups, ObjectSync, stations, spawns | | Custom shader effects |

Avatars (`.vrca`) are out of scope: this project converts **worlds**.

## Repository layout

```
docs/SPEC.md                                   cross-component contract (formats, axes, events, bytecode)
unity/Packages/com.negrolix.vrc2sbox/          Unity editor package
  Editor/Core/        SboxSpace (axis conversion), JSON writer, settings, export context and report
  Editor/Export/      scene, components, value encoder, meshes, materials, textures, audio
  Editor/Udon/        UdonBridge (all VRChat SDK access), Udon program exporter, UdonSharp transpiler
  Editor/UI/          editor window and export driver
  Editor/Export/ExtensionExporter.cs           extension plug-in point (SPEC §9)
sbox/vrc2sbox/                                 s&box project
  vrc2sbox.sbproj
  Assets/scenes/vrcworld.scene                 startup scene (VrcWorldBootstrapper)
  Code/Unity/         UnityEngine shim (math, objects, Transform, physics, rendering, audio, input, UI/TMPro stubs)
  Code/VRC/           VRChat SDK shim (VRC.SDKBase, VRC.Udon, VRC.SDK3.Components, UdonSharp)
  Code/Core/          VrcUdonHost, network hub & bootstrap, player, interactor, HUD, pickups, stations, sync codec
  Code/Udon/          Udon VM, program parser, value decoder, extern tables
  Code/Loader/        VrcWorldLoader, VrcWorldBootstrapper
  Code/Extensions/    LightVolumes/, AudioLink/, Video/, ProTV/ (native implementations and TV panel, SPEC §9)
  Assets/shaders/vrc2sbox/  vrc2sbox_lit.shader, vrc2sbox_poiyomi.shader, lightvolumes.hlsl, audiolink.hlsl, vrc2sbox_common.hlsl
unity/.../Editor/Extensions/                   LightVolumes/, AudioLink/, Poiyomi/, Video/, ProTV/ exporters
```

## Verification status

| Check | Result |
|---|---|
| Unity package compiles (C# 9) against Unity/UnityEditor stubs, with and without the VRChat SDK define | ✅ 0 errors |
| UdonSharp transpiler run on real-world-style scripts (usings under `#if`, `using static`, aliases, file-scoped namespaces, nested interpolated strings) | ✅ output compiles against the shim |
| Whole s&box project compiles (.NET 8, C# 12+) against s&box stubs | ✅ 0 errors, 0 warnings |
| Unity math (Euler/ZXY, LookRotation, Slerp, Matrix4x4…), axis conversions, sync codec | ✅ unit tests pass |
| Udon VM console tests (loops, JUMP_INDIRECT calls, COPY, structs, arrays, overflow, Convert rounding, unknown externs) | ✅ pass |
| AudioLink CPU port fed with synthetic signals (sine sweep, 120 BPM kick): bands, DFT bins, VU, auto-gain, chronotensity | ✅ pass |
| `lightvolumes.hlsl` and `vrc2sbox_lit.shader` type-checked with the Slang compiler (against mock s&box modules) | ✅ pass |
| Poiyomi mapping run on sample materials (locked toon with every feature, plain opaque) | ✅ readable `.vmat` output |
| Video: URL resolver and Udon video externs console test | ✅ 98/98 |
| ProTV 2.x, ProTV 3.0 beta and USharpVideo sources transpiled and compiled against the shim | ✅ 0 errors |
| `vrc2sbox_poiyomi.shader` and `audiolink.hlsl` compiled by s&box | ⏳ not done yet |
| Running in the real Unity editor with the VRChat SDK | ⏳ not done yet |
| Running in the real s&box engine | ⏳ not done yet |

APIs whose exact names couldn't be confirmed are isolated so they're easy to fix:
- **s&box**: `sbox/vrc2sbox/Code/Core/SboxApi.cs` and `Code/Loader/LoaderSbox.cs`. Search for `// s&box API: verify`.
- **VRChat SDK**: `unity/.../Editor/Udon/UdonBridge.cs`. Everything goes through guarded reflection with fallbacks, so a wrong member name means a report entry, not a compile error.
- **Source 2 formats**: `.vmdl` writing in `MeshExporter.cs`, `.vmat` writing in `MaterialExporter.cs`.

## Troubleshooting

| Symptom | Fix |
|---|---|
| Models lie on their side in s&box | Re-export with **Compensate OBJ axis** ticked. |
| Bumps look inverted | Re-export with **Flip normal map green channel**. |
| s&box compile error in `SboxApi.cs` / `LoaderSbox.cs` | The member was renamed in your s&box version. Fix the one-line wrapper; the rest of the code calls only these. |
| `AmbientLight` / `GradientFog` type not found | Delete that block in `LoaderSbox.ApplySceneSettings`. |
| A script does nothing | Check `export_report.txt` and the s&box console for `unsupported extern` or `unsupported component` warnings. |
| Transpiled script doesn't compile | It uses a Unity/VRChat API that isn't in the shim yet. Add it to `Code/Unity` or `Code/VRC`, or untick **Transpile UdonSharp** to run it through the VM. |
| World too dark | Lightmaps aren't converted: add an s&box environment light or tick **Baked lights**. If the world uses **Light Volumes**, its indirect light comes from the volumes instead. |
| World too bright with Light Volumes | Baked lights are counted twice (volumes + real-time copies): untick **Baked lights**, or set `IncludeBakedLights = false` on the `VrcWorldLoader`. |
| Shader compile error in `vrc2sbox_*.shader` / `*.hlsl` | Search for `s&box API: verify` in the file. As a fallback, untick **Use VRC2Sbox shaders** to export with s&box's `complex.shader`. |
| AudioLink doesn't react | With a regular AudioSource it analyses the clip: check that the source has a clip and is playing. With a video player it listens to the video speaker's mixer. |
| Video shows `OnVideoError(InvalidURL)` | The link isn't a direct media URL (YouTube, Twitch…): configure `ResolverEndpoint` (see [Links](#links-what-can-be-played)). |
| `AccessDenied` on a video | s&box refused the host (`Http.IsAllowed`): local/private addresses need `-allowlocalhttp`. |
| Can't click in the TV panel | Close it with E or Escape and reopen it while looking at the screen; report the issue (Razor input APIs are among the unverified ones). |

### Recovering a lost project

If you lost the Unity project of a world **you created**, you can rebuild a usable project from your own uploaded bundle with an asset-extraction tool such as AssetRipper, then open it in Unity 2022.3 with the VRChat SDK and export as usual. UdonSharp source can't be recovered this way, but the compiled Udon programs can, and the VM runs them.

## Contributing

Issues and pull requests are welcome, especially:
- fixes from people testing in the real s&box and Unity editors (API names, `.vmdl`/`.vmat` keys);
- more externs (unknown externs are logged with their exact signature, so they're easy to add in `Code/Udon/UdonExterns.*.cs`);
- shim coverage for Animator, UI/TextMeshPro rendering and `VRC.SDK3.Data`.

Read [docs/SPEC.md](docs/SPEC.md) before changing anything that crosses the Unity ↔ s&box boundary: both sides must stay in sync.

## Legal

Only convert worlds **you made** or have the rights to. Extracting and converting other creators' content from VRChat is against VRChat's Terms of Service and their creators' rights. VRC2Sbox is an independent project, not affiliated with or endorsed by VRChat Inc., Facepunch Studios or Unity Technologies. All trademarks belong to their owners.

## Credits

The extensions port code from [VRC Light Volumes](https://github.com/REDSIM/VRCLightVolumes) (REDSIM), [AudioLink](https://github.com/llealloo/audiolink) (llealloo, cnlohr and contributors) and the [Poiyomi Toon Shader](https://github.com/poiyomi/PoiyomiToonShader) (Poiyomi Labs), all MIT-licensed. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## License

[MIT](LICENSE) © 2026 Nicrolixx. Third-party notices: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
