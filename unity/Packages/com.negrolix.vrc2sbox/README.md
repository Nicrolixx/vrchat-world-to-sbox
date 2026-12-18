# VRC2Sbox: VRChat world exporter for s&box

A Unity editor package (Unity 2022.3) that exports the currently open VRChat scene (SDK3 Worlds + Udon / UdonSharp)
to an s&box project. On the s&box side, the world is rebuilt by the `vrc2sbox` runtime library (`VrcWorldLoader` component).

## Installation

- **Package Manager**: `Window > Package Manager > + > Add package from disk...`, then select the `package.json` in this folder.
- **Or** copy the `com.negrolix.vrc2sbox` folder into the `Packages/` folder of your VRChat Unity project.

The VRChat Worlds SDK (`com.vrchat.worlds`) is detected automatically (it enables the `VRC2SBOX_UDON` define). Without the
SDK, the tool still exports geometry, materials, lights and sounds.

## Usage

1. Open the world scene.
2. Go to `Tools > VRC2Sbox > Export World`.
3. Pick the s&box project folder (the one containing the `.sbproj`), adjust the options, then click **Export world**.
4. In s&box: add the `vrc2sbox` library, create a GameObject with a `VrcWorldLoader` component
   and set `WorldJson = vrcworld/<world>/world.json`.

### Output layout (inside the s&box project)

```
Assets/vrcworld/<world>/world.json             hierarchy, transforms, components
Assets/vrcworld/<world>/models/*.obj + .vmdl   meshes (already in s&box space: inches, Z up)
Assets/vrcworld/<world>/materials/*.vmat       materials (shaders/complex.shader)
Assets/vrcworld/<world>/textures/              textures (copied or converted to PNG, *_gen = generated)
Assets/vrcworld/<world>/sounds/                sounds (wav/mp3/ogg)
Assets/vrcworld/<world>/udon/*.udonprog.json   compiled Udon programs (run by the Udon VM)
Code/VrcConverted/<world>/*.cs                 transpiled UdonSharp scripts + generated partials (*.vrc2sbox.g.cs)
Assets/vrcworld/<world>/export_report.txt      detailed report (unsupported features / approximations)
```

## Options

| Option | Effect |
|---|---|
| Include inactive objects | Exports disabled objects (often enabled later by scripts). |
| Baked lights | Also exports baked-only lights (`bakedOnly=true`). |
| LOD0 only | Skips renderers of LOD levels > 0. |
| Terrain to mesh | Converts Terrains to a mesh + collision (first texture layer). |
| Transpile UdonSharp | Converts UdonSharp source to s&box C#; otherwise (or when the source is missing) the Udon VM runs the bytecode. |
| Max texture size | Downscales larger textures. |
| Flip normal map green channel | Enable if bumps look inverted. |
| Compensate OBJ axis | Enable if models appear **lying on their side** in s&box (adds `import_rotation` to the `.vmdl` files). |
| Use VRC2Sbox shaders (Light Volumes, AudioLink, Poiyomi) | On (default): standard materials use `vrc2sbox_lit.shader`, Poiyomi materials use `vrc2sbox_poiyomi.shader`. Off: everything uses s&box's `complex.shader`. |
| Clean output folder | Deletes `Assets/vrcworld/<world>/` and `Code/VrcConverted/<world>/` before exporting. |

## Extensions

Third-party world systems are detected automatically and exported as native s&box components instead of being transpiled (see `Editor/Extensions/` and `docs/SPEC.md` §9 in the repository):

- **VRC Light Volumes**: 3D atlas (`lightvolumes/atlas.rgba16f`), volumes, point/spot/area light volumes, cookies/LUTs, AudioLink and TV GI drivers.
- **AudioLink**: AudioLink, AudioLinkController and AudioReactive* scripts (settings and audio source reference); package UI/video helpers are skipped.
- **Poiyomi**: Poiyomi Toon / Pro materials (locked or not) are mapped to `vrc2sbox_poiyomi.shader`.

To add your own, subclass `ExtensionExporter`.

## Scripts

- **UdonSharp** (source available): each script is wrapped in `namespace VrcConverted.<world> { … }`,
  classes are made `partial`, and a generated partial provides the event table, field access and network sync
  (`[UdonSynced]`, `[FieldChangeCallback]`). The classes run on the s&box Unity/VRChat shim.
- **Udon Graph / Udon Assembly / UdonSharp without source**: the compiled program (bytecode + heap) is exported
  and executed by the runtime's Udon VM.

## Known limitations

- Lightmaps, light probes, reflection probes and post-processing are not transferred (plan to light the scene in s&box).
- Animator / Animation, particle systems, UI (Canvas, TextMeshPro), video players, mirrors, portals and pedestals:
  unsupported or exported as stubs (see the report).
- Shaders are mapped to `complex.shader` (color, normal, roughness, metalness, emission, alpha test / translucent).
  Toon shaders (Poiyomi, lilToon, UTS, Silent) are approximated as PBR. Skybox: best effort.
- SkinnedMeshRenderer: exported as a static mesh (current pose).
- UdonSharp code that uses APIs missing from the shim (TMPro, UnityEngine.UI, VRC.SDK3.Data, video, ...) is flagged in
  the report and must be adapted by hand on the s&box side.
- The axis of OBJ files imported by s&box may depend on the s&box version: use the "Compensate OBJ axis" option if needed.
