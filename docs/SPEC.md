# VRC2Sbox — Cross-component contract

This document is the shared contract between the two halves of VRC2Sbox. Both sides must follow it exactly: anything that crosses the Unity ↔ s&box boundary (file layout, JSON formats, value encoding, event names, bytecode) is defined here.

The project has two halves:

- **Unity** (`unity/Packages/com.negrolix.vrc2sbox/`): an editor package installed into a VRChat project (SDK3 Worlds + UdonSharp). Menu `Tools/VRC2Sbox/Export World`. It exports the open scene into an **s&box project** (folder chosen by the user).
- **s&box** (`sbox/vrc2sbox/`): an s&box library/project that recreates the Unity API + the VRChat SDK + an Udon VM, plus a `VrcWorldLoader` component that rebuilds the exported world.

Language: C#. Unity 2022.3 (C# 9). s&box: .NET 9 / C# 13 with **whitelisted code**:

- NO `System.Reflection`, NO `System.IO.File` (use `Sandbox.FileSystem.Mounted`), NO threads, NO `dynamic`, NO `unsafe`.
- Use `System.Text.Json` / `System.Text.Json.Nodes` for JSON.
- To find/instantiate a type by name: `Sandbox.TypeLibrary.GetType(string fullName)` → `TypeDescription.Create<T>()`.
- Code comments are in English and kept concise. Spots where the exact s&box API signature is uncertain are marked `// s&box API: verify`.

## 1. Coordinate spaces and units

| | Up | Forward | Right / Left | Handedness | Unit |
|---|---|---|---|---|---|
| Unity | +Y | +Z | +X = right | left-handed | meters |
| s&box | +Z | +X | +Y = left | right-handed | inches (`METER = 39.3701f`) |

Conversion formulas (`u` = Unity value, `s` = s&box value):

| Quantity | Unity → s&box | s&box → Unity |
|---|---|---|
| Position | `s = (u.z, -u.x, u.y) * METER` | `u = (-s.y, s.z, s.x) / METER` |
| Direction / normal (no scaling) | `s = (u.z, -u.x, u.y)` | `u = (-s.y, s.z, s.x)` |
| Rotation (quaternion `x,y,z,w`) | `s = (-u.z, u.x, -u.y, u.w)` | `u = (s.y, -s.z, -s.x, s.w)` |
| Local scale (magnitudes, no sign change) | `s = (u.z, u.x, u.y)` | `u = (s.y, s.z, s.x)` |
| Scalar length (radius, distance…) | `s = u * METER` | `u = s / METER` |

The quaternion inverse is the exact inverse of the forward formula. The reference implementations are `SboxSpace` (Unity side, `Editor/Core/SboxSpace.cs`) and `VRC2Sbox.VrcSpace` (s&box side, `Code/Core/VrcSpace.cs`).

- **Meshes**: vertices and normals are converted with the formulas above; **triangle winding is reversed** (`a,c,b`); UVs: `v' = 1 - v`.
- **Scripts (UdonSharp and the VM) ALWAYS work in Unity space** (meters, Y up). Conversion only happens at the shim boundary (Transform, Rigidbody, Physics, VRCPlayerApi positions, etc.). Vector3/Quaternion values stored in exported Udon variables stay in Unity space. Only object transforms and native component data in `world.json` are in s&box space (exceptions are called out explicitly, e.g. `proximity`, `respawnHeight`).

## 2. Exported file layout (inside the s&box project)

```
<sboxProject>/Assets/vrcworld/<world>/world.json
<sboxProject>/Assets/vrcworld/<world>/models/<name>_<hash>.obj + .vmdl
<sboxProject>/Assets/vrcworld/<world>/materials/<name>.vmat
<sboxProject>/Assets/vrcworld/<world>/textures/<name>.png|.tga|.jpg
<sboxProject>/Assets/vrcworld/<world>/sounds/<name>.wav|.mp3|.ogg
<sboxProject>/Assets/vrcworld/<world>/udon/<programName>_<hash>.udonprog.json
<sboxProject>/Assets/vrcworld/<world>/export_report.txt
<sboxProject>/Code/VrcConverted/<world>/<ClassName>.cs             (transpiled UdonSharp)
<sboxProject>/Code/VrcConverted/<world>/<ClassName>.vrc2sbox.g.cs  (generated partial)
```

- Resource paths inside the JSON are relative to `Assets/` and use `/`, e.g. `vrcworld/myworld/models/cube_ab12.vmdl`.
- Sounds are referenced as `.vsnd` (s&box compiles them from the wav/mp3/ogg source), models as `.vmdl`, materials as `.vmat`.
- **Textures** referenced as values (`asset` of kind `Texture`) point to the **source image** (`.png` / `.jpg` / `.tga`), not to a `.vtex`. The runtime loads the raw image.
- `<world>` = scene name (or the name typed in the export window) in lowercase, restricted to `[a-z0-9_]`.

## 3. world.json

```jsonc
{
  "format": "vrc2sbox/1",
  "name": "MyWorld",
  "units": { "meter": 39.3701 },
  "scene": {
    "ambientColor": [r, g, b],          // LINEAR color (Unity color.linear)
    "ambientIntensity": 1.0,
    "fog": { "enabled": false, "color": [r, g, b] /* linear */, "start": 0, "end": 0 },  // start/end in s&box units
    "skyboxMaterial": "vrcworld/x/materials/sky.vmat"   // or null
  },
  "descriptor": {                        // or null if the scene has no VRC_SceneDescriptor
    "spawns": [objId, ...],
    "respawnHeight": -100.0,             // Unity Y, meters
    "spawnOrder": "Sequential|Random|Demo"
  },
  "objects": [
    {
      "id": 12, "parent": 3,             // -1 = root. Parents ALWAYS appear BEFORE their children.
      "name": "Door", "active": true, "layer": 0, "tag": "Untagged",
      "pos": [x, y, z], "rot": [x, y, z, w], "scale": [x, y, z],   // LOCAL, s&box space
      "components": [ ... ]              // Unity order; the index in this array = "index" in Component references
    }
  ]
}
```

Notes:

- `ambientColor` and `fog.color` are exported as **linear** colors. The loader multiplies `ambientColor` by `ambientIntensity`.
- Exponential fog is approximated as linear fog (`start = 0`, `end` = ~90% density distance) and reported in `export_report.txt`.
- Unity's `spawnOrder = "First"` does not exist in the contract: the exporter keeps only the first spawn point and writes `"Sequential"`. If `spawns` is empty, the descriptor object itself is used.
- **Prefabs referenced by scripts** (e.g. targets of `Instantiate`) are exported as regular objects under an extra **inactive root object named `__VRC2Sbox_Prefabs`** (`parent = -1`, `active = false`). The loader never activates this root (`VrcWorldLoader.PrefabRootName`); its children act as templates for `Object.Instantiate`.

### 3.1 Components (discriminated by `"type"`)

All lengths/positions are in s&box space unless stated otherwise.

| `type` | Fields | Notes |
|---|---|---|
| `MeshRenderer` | `"model":"…vmdl"`, `"materials":["…vmat", …]`, `"castShadows":true`, `"enabled":true` | Also used for `SkinnedMeshRenderer` (mesh baked in its current pose via `BakeMesh`) and for terrains (heightmap → mesh). |
| `BoxCollider` | `"center":[..]`, `"size":[..]`, `"isTrigger":false`, `"enabled":true` | |
| `SphereCollider` | `"center":[..]`, `"radius":r`, `"isTrigger":false`, `"enabled":true` | |
| `CapsuleCollider` | `"center":[..]`, `"radius":r`, `"height":h`, `"direction":"X\|Y\|Z"`, `"isTrigger":false`, `"enabled":true` | `direction` is the **s&box** axis (Unity X → `Y`, Unity Y → `Z`, Unity Z → `X`). `height` is the total height (hemispheres included), as in Unity. |
| `MeshCollider` | `"model":"…vmdl"`, `"convex":false`, `"isTrigger":false`, `"enabled":true` | The collider's `.vmdl` contains a `PhysicsMeshFile` (`PhysicsHullFile` if convex). Terrain colliders are exported this way too. |
| `Rigidbody` | `"mass":1`, `"useGravity":true`, `"isKinematic":false`, `"drag":0`, `"angularDrag":0.05` | |
| `Light` | `"lightType":"Directional\|Point\|Spot\|Area"`, `"color":[r,g,b]`, `"intensity":1`, `"range":r`, `"spotAngle":deg`, `"shadows":true`, `"bakedOnly":false`, `"enabled":true` | `color` is linear 0..1. `Area` becomes a point light at runtime. |
| `AudioSource` | `"clip":"…vsnd"` or `null`, `"volume":1`, `"pitch":1`, `"loop":false`, `"playOnAwake":true`, `"spatialBlend":1`, `"minDistance":d`, `"maxDistance":d`, `"enabled":true` | |
| `Camera` | `"enabled":false` | Informational only. |
| `UdonBehaviour` | `"program":"…udonprog.json"`, `"syncMode":"None\|Continuous\|Manual"`, `"interactText":"Use"`, `"proximity":2.0`, `"publicVars":{ "name": VALUE, … }`, `"enabled":true` | `proximity` is the **raw VRChat value in meters** (not converted). |
| `UdonSharp` | `"class":"VrcConverted.<world>.<Namespace?>.<Class>"`, `"syncMode":"None\|Continuous\|Manual"`, `"interactText":"Use"`, `"proximity":2.0`, `"fields":{ "name": VALUE, … }`, `"enabled":true` | Emitted instead of `UdonBehaviour` when the UdonSharp source was transpiled. `proximity` in meters. |
| `VRCPickup` | `"autoHold":"AutoDetect\|Yes\|No"`, `"pickupable":true`, `"interactionText":""`, `"useText":""`, `"disallowTheft":false`, `"proximity":2.0` | `proximity` in meters (raw VRChat value). |
| `VRCObjectSync` | `"allowCollisionOwnershipTransfer":false` | |
| `VRCStation` | `"seatedPose":true`, `"disableStationExit":false`, `"entryTransform":objId\|null`, `"exitTransform":objId\|null`, `"canUseStationFromStation":true` | |
| `VRCMirror`, `VRCAvatarPedestal`, `VRCPortal` | — | Stubs (no s&box equivalent, logged once). |
| `Unsupported` | `"unityType":"UnityEngine.Animator"` | Logged once per Unity type. |

## 4. Value encoding (VALUE) — shared by publicVars, fields and the Udon heap

Every value is an object `{"t": TAG, ...}`:

| TAG | Shape | Runtime C# type |
|---|---|---|
| `null` | `{"t":"null"}` | `null` |
| `bool` `int` `uint` `long` `ulong` `short` `ushort` `byte` `sbyte` `float` `double` `char` `string` | `{"t":"float","v":1.5}` (`char` = 1-character string) | Matching .NET type |
| `Vector2` `Vector3` `Vector4` | `{"t":"Vector3","v":[x,y,z]}` (Unity space) | `UnityEngine.Vector2/3/4` |
| `Quaternion` | `{"t":"Quaternion","v":[x,y,z,w]}` (Unity space) | `UnityEngine.Quaternion` |
| `Color` | `{"t":"Color","v":[r,g,b,a]}` | `UnityEngine.Color` |
| `Color32` | `{"t":"Color32","v":[r,g,b,a]}` (0..255) | `UnityEngine.Color32` |
| `LayerMask` | `{"t":"LayerMask","v":int}` | `UnityEngine.LayerMask` |
| `enum` | `{"t":"enum","type":"UnityEngine.KeyCode","v":int}` | `int` (the runtime converts according to the expected type) |
| `GameObject` | `{"t":"GameObject","id":N}` | `UnityEngine.GameObject` |
| `Transform` | `{"t":"Transform","id":N}` | `UnityEngine.Transform` |
| `Component` | `{"t":"Component","id":N,"index":k,"ctype":"UnityEngine.AudioSource"}` | The shim wrapper of the component at that index. UdonBehaviour/UdonSharp included: `ctype` = `VRC.Udon.UdonBehaviour` or the UdonSharp class name. |
| `self` | `{"t":"self","kind":"GameObject\|Transform\|UdonBehaviour"}` | Reference to the program's owner (replaces `UdonGameObjectComponentHeapReference`). Resolved when the program is bound to its host. |
| `Type` | `{"t":"Type","v":"UnityEngine.Transform"}` | **Not** `System.Type`: `VRC2Sbox.TypeRef` (`string Name`) |
| `asset` | `{"t":"asset","kind":"AudioClip\|Material\|Texture\|Mesh","path":"…"}` | `UnityEngine.AudioClip` / `Material` / `Texture` / `Mesh`. `Texture` paths point to the source image (`.png/.jpg/.tga`); sprites are exported as their full texture. The decoder also accepts `Texture2D`. |
| `VRCUrl` | `{"t":"VRCUrl","v":"https://…"}` | `VRC.SDKBase.VRCUrl` |
| `array` | `{"t":"array","elem":"UnityEngine.Vector3","v":[VALUE, …]}` | Typed array (`float[]`, `GameObject[]`, `object[]`…) |
| `unsupported` | `{"t":"unsupported","type":"…"}` | `null` + one-time warning |

- For `array.elem` and `heap[].type`, always use the **full .NET name** (`System.Single`, `UnityEngine.Vector3`, `UnityEngine.GameObject[]`, `VRC.SDKBase.VRCPlayerApi`). Types declared in transpiled UdonSharp scripts are prefixed with `VrcConverted.<world>.`.
- References to objects/components that were not exported (excluded, destroyed, missing) are encoded as `{"t":"null"}` and noted in the export report.
- The decoder is lenient: raw JSON values (not wrapped in `{"t":…}`) are accepted, and floats may be the strings `"NaN"`, `"Infinity"`, `"-Infinity"`.

## 5. Udon program (`*.udonprog.json`)

```jsonc
{
  "format": "udonprog/1",
  "name": "DoorToggle",
  "bytecode": "<base64 of IUdonProgram.ByteCode>",
  "heapCapacity": 512,
  "heap": [ { "addr": 0, "type": "System.String", "value": VALUE }, … ],
  "symbols": { "symbolName": addr, … },          // full SymbolTable
  "exported": [ "publicName", … ],                // SymbolTable.GetExportedSymbols()
  "entryPoints": { "_start": addr, "_interact": addr, "MyCustomEvent": addr, … },
  "synced": [ { "name": "isOpen", "interp": "None|Linear|Smooth" } ]
}
```

**Heap entries.** The exporter writes every address that has a value **or** a known declared type. An address whose value is null but whose type is known is written with its type and `"value": {"t":"null"}` (e.g. `{"addr": 7, "type": "UnityEngine.GameObject", "value": {"t":"null"}}`). When the VM initializes the heap, a `null` value on a value type (e.g. `System.Int32`) becomes that type's default, like the real Udon heap. Addresses with neither type nor value are omitted.

**Bytecode.** Big-endian 4-byte words.

| Opcode | Value | Operand | Size | Semantics |
|---|---|---|---|---|
| `NOP` | 0 | — | 4 | No-op |
| `PUSH` | 1 | `<addr>` | 8 | Push a heap address onto the stack |
| `POP` | 2 | — | 4 | Pop and discard |
| `JUMP_IF_FALSE` | 4 | `<addr>` | 8 | Pop an address, read a bool at it; jump to the operand if false |
| `JUMP` | 5 | `<addr>` | 8 | Unconditional jump |
| `EXTERN` | 6 | `<addr>` | 8 | The heap address holds the extern signature string |
| `ANNOTATION` | 7 | `<addr>` | 8 | No-op |
| `JUMP_INDIRECT` | 8 | `<addr>` | 8 | Jump to the `uint` value stored at `addr` |
| `COPY` | 9 | — | 4 | `dst = Pop(); src = Pop(); heap[dst] = heap[src]` |

Running an event: `pc = entryPoint`, loop until `pc == 0xFFFFFFFC` (halt) or `pc >= length`. Safety limit: **10,000,000 instructions per event** (`UdonVm.InstructionLimit`).

**EXTERN calling convention.** Number of popped addresses = number of signature parameters (+1 for an instance call, +1 if the return type is not void). Push order = (instance, params…, return). The return value is written to the last address. Static methods push no instance. The VM pre-resolves each extern once; when the signature is unknown, its arity is inferred from the contiguous `PUSH`es that precede the `EXTERN`.

**Extern signature.** `<UdonType>.__<method>__<Param1>_<Param2>__<Return>`, for example:

```
UnityEngineTransform.__get_position__UnityEngineVector3
UnityEngineDebug.__Log__SystemObject__SystemVoid
SystemInt32.__op_Addition__SystemInt32_SystemInt32__SystemInt32
VRCUdonCommonInterfacesIUdonEventReceiver.__SendCustomEvent__SystemString__SystemVoid
UnityEngineGameObject.__SetActive__SystemBoolean__SystemVoid
```

Parameterless methods have no parameter segment: `__get_position__UnityEngineVector3`. Udon type names are the .NET full name without dots, with `Array` for `[]` (`UnityEngineVector3Array`). Legacy VRChat types keep their underscore (`VRCSDKBaseVRC_Pickup`).

## 6. Events (canonical names = Udon names)

Udon name = `"_" + lowerFirstLetter(UdonSharpMethodName)` for built-in events. Custom events keep their raw name.

| Udon | UdonSharp method | Parameters (Udon symbols, in order) |
|---|---|---|
| `_start` | `Start()` | — |
| `_update` / `_lateUpdate` / `_fixedUpdate` | `Update()` … | — |
| `_onEnable` / `_onDisable` / `_onDestroy` | … | — |
| `_interact` | `Interact()` | — |
| `_onPickup` / `_onDrop` / `_onPickupUseDown` / `_onPickupUseUp` | … | — |
| `_onPlayerJoined` | `OnPlayerJoined(VRCPlayerApi)` | `onPlayerJoinedPlayer` |
| `_onPlayerLeft` | `OnPlayerLeft(VRCPlayerApi)` | `onPlayerLeftPlayer` |
| `_onPlayerTriggerEnter` / `Exit` / `Stay` | `OnPlayerTriggerEnter(VRCPlayerApi)` … | `onPlayerTriggerEnterPlayer` / `onPlayerTriggerExitPlayer` / `onPlayerTriggerStayPlayer` |
| `_onPlayerCollisionEnter` / `Exit` / `Stay` | `OnPlayerCollisionEnter(VRCPlayerApi)` … | `onPlayerCollisionEnterPlayer` / `onPlayerCollisionExitPlayer` / `onPlayerCollisionStayPlayer` |
| `_onTriggerEnter` / `Exit` / `Stay` | `OnTriggerEnter(Collider)` … | `onTriggerEnterOther` / `onTriggerExitOther` / `onTriggerStayOther` |
| `_onCollisionEnter` / `Exit` / `Stay` | `OnCollisionEnter(Collision)` … | `onCollisionEnterOther` / `onCollisionExitOther` / `onCollisionStayOther` |
| `_onDeserialization` | `OnDeserialization()` | — |
| `_onPreSerialization` | `OnPreSerialization()` | — |
| `_onPostSerialization` | `OnPostSerialization(SerializationResult)` | `onPostSerializationResult` |
| `_onOwnershipTransferred` | `OnOwnershipTransferred(VRCPlayerApi)` | `onOwnershipTransferredPlayer` |
| `_onPlayerRespawn` | `OnPlayerRespawn(VRCPlayerApi)` | `onPlayerRespawnPlayer` |
| `_onStationEntered` / `_onStationExited` | `OnStationEntered(VRCPlayerApi)` … | `onStationEnteredPlayer` / `onStationExitedPlayer` |

This table is coded once in `VRC2Sbox.VrcEvents` (`Code/Core/VrcEvents.cs`): `public static readonly Dictionary<string, string[]> Params` (event → symbol names) and `public static string ToUdonName(string methodName)`.

Variable change callbacks: `SetProgramVariable(name, v)` and received synced state fire `_onVarChange_<name>` if the program defines it (the previous value is written to `_old_<name>` / `__old_<name>` when present). After deserialization, callbacks fire once all values have been written.

## 7. s&box runtime — layout and shared API

Files live under `sbox/vrc2sbox/Code/`. The project has implicit global usings (`global using Sandbox;` etc.), so in shim files **always qualify** `Sandbox.GameObject`, `Sandbox.Component`, `global::Vector3`, `global::Rotation` to avoid collisions with `UnityEngine.*`.

### 7.1 Unity/VRChat shim and core — `Code/Unity/` (namespace `UnityEngine`), `Code/VRC/`, `Code/Core/` (namespace `VRC2Sbox`)

**`UnityEngine` API surface:**

- `Object` (name, Destroy, Instantiate, static `==`).
- `GameObject`: wraps a `Sandbox.GameObject`; `static GameObject Wrap(Sandbox.GameObject)`, `Sandbox.GameObject Native`, `SetActive`, `activeSelf`, `activeInHierarchy`, `transform`, `GetComponent<T>()`, `GetComponent(TypeRef / string)`, `GetComponents<T>`, `GetComponentInChildren<T>`, `GetComponentsInChildren<T>`, `Find(string)`, `layer`, `tag`, `CompareTag`.
- `Component` (base of wrappers: `gameObject`, `transform`, `GetComponent…`, `virtual Sandbox.Component NativeComponent`), `Behaviour` (`enabled`).
- `Transform`: the usual full Unity API — position, localPosition, rotation, localRotation, eulerAngles, localEulerAngles, localScale, lossyScale, parent, SetParent, root, childCount, GetChild, Find, forward/right/up (get + set), TransformPoint/Direction/Vector, Inverse*, LookAt, Rotate, Translate, SetPositionAndRotation, GetSiblingIndex, IsChildOf, DetachChildren.
- Math: `Vector2/3/4`, `Quaternion` (Euler order ZXY like Unity), `Color`, `Color32`, `Mathf`, `Random`, `Time` (time, deltaTime, fixedDeltaTime, frameCount, realtimeSinceStartup, timeSinceLevelLoad).
- `Debug` (Log/LogWarning/LogError/DrawLine/DrawRay), `LayerMask`, `Ray`, `RaycastHit`, `Bounds`.
- `Physics` (Raycast, RaycastAll, SphereCast, OverlapSphere, gravity), `Collider` (+ Box/Sphere/Capsule/MeshCollider; enabled, isTrigger, bounds), `Collision`, `Rigidbody` (velocity, angularVelocity, isKinematic, useGravity, mass, AddForce, AddTorque, MovePosition, MoveRotation, Sleep, WakeUp).
- `Renderer` / `MeshRenderer` (enabled, material, materials, sharedMaterial), `Material` (color, mainTexture, SetColor/GetColor/SetFloat/SetTexture best effort), `Texture`, `Texture2D`, `Mesh`.
- `AudioClip` (length), `AudioSource` (clip, Play, Stop, Pause, PlayOneShot, isPlaying, volume, pitch, loop, time), `Light` (color, intensity, range, enabled).
- `Animator` (stub: SetBool/SetFloat/SetInteger/SetTrigger/Play are logged), `Camera` (`main` stub).
- `KeyCode`, `Input` (GetKey/GetKeyDown/GetKeyUp over a KeyCode → s&box action mapping, GetAxis), `Application`, `Screen`, `ForceMode`, `Space`, `SendMessageOptions`.
- Attributes (no-op): `HideInInspector`, `SerializeField`, `Header`, `Tooltip`, `Range`, `Space`, `TextArea`, `RequireComponent`, `AddComponentMenu`, `DefaultExecutionOrder`.

**Wrapper factory.** `UnityEngine.Component.WrapNative(Sandbox.Component)` and the reverse. Mapping:

| Unity | s&box |
|---|---|
| BoxCollider | `Sandbox.BoxCollider` |
| SphereCollider | `Sandbox.SphereCollider` |
| CapsuleCollider | `Sandbox.CapsuleCollider` |
| MeshCollider | `Sandbox.ModelCollider` |
| Rigidbody | `Sandbox.Rigidbody` |
| MeshRenderer | `Sandbox.ModelRenderer` |
| Light | `Sandbox.PointLight` / `SpotLight` / `DirectionalLight` |
| AudioSource | `VRC2Sbox.VrcAudioSource` (in-house component) |
| Animator | none (stub) |

Identity is stable: same native object ⇒ same wrapper (cached per `Sandbox.GameObject.Id` / instance).

**`Code/Core/` (namespace `VRC2Sbox`):**

- `TypeRef`: `public sealed class TypeRef { public string Name; }` (+ `FullName`, `ShortName`, value equality) and `UnityEngine.GameObject.GetComponent(TypeRef t)`.
- `VrcSpace`: `const float Meter`, `ToSboxPos` / `ToUnityPos`, `ToSboxDir` / `ToUnityDir`, `global::Rotation ToSboxRot(UnityEngine.Quaternion)` / `UnityEngine.Quaternion ToUnityRot(global::Rotation)`, `ToSboxScale` / `ToUnityScale`, `ToSboxLength` / `ToUnityLength` (formulas in §1).
- `VrcConvert`: `public static T To<T>(object v)` (numeric ↔ numeric, enum ← int, `object[]` → `T[]` element by element, null → default), `public static object ToType(object v, string fullTypeName)`.
- `VrcEvents` (see §6).
- `VrcSyncCodec`: `string Encode(object[] values)` / `object[] Decode(string)` — primitives, string, Vector2/3/4, Quaternion, Color, Color32, VRCUrl, arrays of these, null.
- `IVrcProgram`:

  ```csharp
  public interface IVrcProgram {
    string ProgramName { get; }
    void Bind(VrcUdonHost host);                    // called before any event (and again on the new host after cloning)
    bool HasEvent(string udonEvent);
    void RunEvent(string udonEvent, object[] args); // args in the order of VrcEvents.Params
    object GetVariable(string name);
    void SetVariable(string name, object value);
    bool HasSyncedVariables { get; }
    string SerializeSynced();
    void DeserializeSynced(string payload);
    IVrcProgram CloneProgram();                     // independent copy for Object.Instantiate
  }
  ```

  `CloneProgram()` returns an unbound copy of the program including its state; the host calls `Bind()` afterwards. While it runs, `VrcCloneContext.Remap(value)` remaps GameObject/Transform/Component references from the source hierarchy to the cloned hierarchy.

- `VrcUdonHost : Sandbox.Component` hosts an `IVrcProgram Program` (set with `SetProgram(program)`, which calls `Bind(host)`). Properties: `string SyncMode` (`"None"` | `"Continuous"` | `"Manual"`, the `world.json` strings; `SyncKind` exposes the enum), `InteractText`, `float Proximity` (meters), `DisableInteractive`, `ProgramSource` (informational).
  - Lifecycle → events: `OnStart` → `_onEnable` + `_start`, `OnUpdate` → `_update`, `OnFixedUpdate` → `_fixedUpdate`, `OnEnabled` / `OnDisabled` / `OnDestroy` → `_onEnable` / `_onDisable` / `_onDestroy`. `_lateUpdate` (and `EventTiming.LateUpdate` delayed events, and pending serializations) are emulated at the end of the update stage by `VrcFrameSystem`.
  - **`_start` waits** until the world has finished loading (`VrcWorldRuntime.MarkLoaded()`, or loading was never started) **and** the local player is known (`VrcNet.LocalPlayerId` assigned, with a 5 s timeout fallback). Right after `_start`, `_onPlayerJoined` is raised for every player already present (like VRChat), and any synced state received before start is applied.
  - Implements `Component.ITriggerListener` (→ `_onTriggerEnter/Exit/Stay`, or `_onPlayerTriggerEnter/Exit/Stay` if the other collider is a player) and `Component.ICollisionListener`.
  - Delayed events (`SendCustomEventDelayedSeconds/Frames`), network events and serialization (see *Networking* below).
  - Public `void Run(string udonEvent, params object[] args)` checks `HasEvent` first. It must NEVER let an exception escape (log + continue).
- `VRC.Udon.UdonBehaviour : UnityEngine.Behaviour, VRC.Udon.Common.Interfaces.IUdonEventReceiver`: wrapper of a `VrcUdonHost` (used by the VM externs and by UdonSharp code). `IUdonEventReceiver`: `SendCustomEvent(string)`, `SendCustomNetworkEvent(NetworkEventTarget, string)`, `SendCustomEventDelayedSeconds(string, float, EventTiming = Update)`, `SendCustomEventDelayedFrames(string, int, EventTiming)`, `SetProgramVariable(string, object)`, `GetProgramVariable(string)`, `RequestSerialization()`, `DisableInteractive { get; set; }`, `InteractionText { get; set; }`, `enabled`.
- `UdonSharp.UdonSharpBehaviour : UnityEngine.MonoBehaviour` — a **non-component** class hosted by `VrcUdonHost` through the `UdonSharpProgram : IVrcProgram` adapter. It provides every virtual VRChat event method (`Interact`, `OnPickup`, `OnPlayerJoined(VRCPlayerApi)`, …, `OnDeserialization`, `OnPostSerialization(SerializationResult)`, `OnOwnershipTransferred(VRCPlayerApi)`, `OnPlayerTriggerEnter(VRCPlayerApi)`…); the methods `SendCustomEvent`, `SendCustomNetworkEvent` (optionally with parameters), `SendCustomEventDelayedSeconds/Frames`, `RequestSerialization`, `SetProgramVariable/GetProgramVariable`, `DisableInteractive`, `InteractionText`, `GetUdonTypeName`; statics `Destroy`, `Instantiate`, `VRCInstantiate`. Members overridden by the generated code (`public virtual` in the base, `public override` in the generated partial):

  ```csharp
  public virtual bool __HasEvent(string udonEvent) => false;
  public virtual bool __RunEvent(string udonEvent, object[] args) => false;
  public virtual bool __SetField(string name, object value) => false;
  public virtual object __GetField(string name) => null;
  public virtual bool __HasSynced => false;
  public virtual object[] __GetSynced() => null;
  public virtual void __SetSynced(object[] values) { }
  ```

  Plus `public VrcUdonHost __Host` and `__Bind(VrcUdonHost)`.
- Attributes: `UdonSharp.UdonSyncedAttribute(UdonSyncMode mode = None)`, `UdonSyncMode`, `UdonBehaviourSyncModeAttribute(BehaviourSyncMode)`, `BehaviourSyncMode`, `FieldChangeCallbackAttribute(string)`, `RecursiveMethodAttribute`.
- `VRC.SDKBase`:
  - `VRCPlayerApi`: playerId, displayName, isLocal, isMaster, `IsValid()`, `GetPosition/GetRotation/GetVelocity/SetVelocity`, `TeleportTo(pos, rot[, orientation, lerp])`, `GetTrackingData(TrackingDataType)` → `TrackingData { position, rotation }`, `GetBonePosition` (approximate), `IsUserInVR() = false`, `SetWalkSpeed/RunSpeed/StrafeSpeed/JumpImpulse/GravityStrength` and their getters, `Immobilize`, `EnablePickups`, `PlayHapticEventInHand` (no-op), `IsOwner(GameObject)`, `static GetPlayers(VRCPlayerApi[])`, `static GetPlayerCount()`, `static GetPlayerById(int)`, `CombatSetup` stubs.
  - `Networking`: LocalPlayer, `IsOwner(GameObject)` / `IsOwner(VRCPlayerApi, GameObject)`, `GetOwner`, `SetOwner`, `IsMaster`, `Master`, `IsNetworkSettled`, `GetServerTimeInSeconds/Milliseconds`, `IsClogged`.
  - `VRCUrl`, `Utilities.IsValid(object)`, `VRC_Pickup` (enums `PickupHand`, `AutoHoldMode`), `VRCStation` base, `InputManager` stub, `VRC_SceneDescriptor` stub.
- `VRC.Udon.Common.Interfaces.NetworkEventTarget { All, Owner }`, `VRC.Udon.Common.Enums.EventTiming { Update, LateUpdate }`, `VRC.Udon.Common.SerializationResult { success, byteCount }`.
- `VRC.SDK3.Components`: `VRCPickup` (wrapper of `VRC2Sbox.VrcPickupComponent`: pickupable, currentPlayer, IsHeld, Drop(), currentHand, InteractionText, UseText), `VRCObjectSync` (wrapper: SetKinematic, SetGravity, Respawn, FlagDiscontinuity), `VRCStation` (UseStation(VRCPlayerApi), ExitStation(VRCPlayerApi)), `VRCMirrorReflection` stub.
- Players and interaction:
  - `VrcPlayer : Sandbox.Component` sits on the player's pawn, linked to a `Connection`.
  - `VrcNetworkBootstrap : Sandbox.Component, Component.INetworkListener` creates the lobby if needed, ensures a `VrcNetworkHub` exists on its object, and spawns one pawn per connection (GameObject + `Sandbox.PlayerController` + `VrcPlayer` + `VrcInteractor`, or an optional pawn prefab), plus the local HUD.
  - `VrcInteractor`: traces from the eye, shows the `InteractText` (Razor HUD `VrcHud`), the "use" action ⇒ `_interact`; grabs/drops `VrcPickupComponent`s ("use" = grab, "attack1" = `_onPickupUseDown/Up`, "use" or "drop" again = release for auto-hold pickups; otherwise releasing "use" drops).
  - In-house components: `VrcPickupComponent`, `VrcObjectSyncComponent`, `VrcStationComponent`, `VrcAudioSource` (wraps a `Sandbox.SoundHandle` via `Sound.Play(SoundFile)`).
- `VrcWorldRuntime` (static): `Dictionary<int, Sandbox.GameObject> Objects` (export id → object) and its inverse `GetId`, `Root`, `WorldName`, `RespawnHeight`, `Spawns`, `SpawnOrder`, `StartTime`, `Loading` / `Loaded`, `BeginLoad(root, name)`, `MarkLoaded()` (releases the `_start` events).
- `VrcNetworkSetup.RegisterWorldObject(Sandbox.GameObject go, int exportId)`: called by the loader for every network-bearing world object.

**Networking.** World objects are **never** `NetworkSpawn`ed. Instead:

- The loader runs on every peer and builds an identical hierarchy. Each network-bearing object is identified by its **export id** (`VrcNetworkSetup.RegisterWorldObject` / `VrcWorldRuntime.Objects`), and each network component on it (`VrcUdonHost`, `VrcObjectSyncComponent`, `VrcPickupComponent`, `VrcStationComponent`, all implementing the marker interface `IVrcNetComponent`) by its **rank** among that object's `IVrcNetComponent`s (creation order, identical everywhere).
- A single **`VrcNetworkHub`** component (a networked *scene* object, `NetworkMode = Object`, usually the same object as `VrcWorldLoader` + `VrcNetworkBootstrap`) routes **all** messages through broadcast RPCs addressed by `(objId, ordinal)`: network events (`RpcEvent`), synced variables (`RpcSync`, `VrcSyncCodec` payload), `VRCObjectSync` transforms (`RpcTransform`, 10 Hz, unreliable), pickups (`RpcPickup`), stations (`RpcStation`), teleports (`RpcTeleport`), object ownership (`RpcOwners` / `RpcSetOwner`), the player list (`RpcPlayerList`), state requests (`RpcRequestState`) and server time (`RpcServerTime`). Broadcast RPCs also run on the sender, which ignores its own messages.
- **Ownership** is per GameObject (like VRChat): an `objId → playerId` table replicated by the hub. Default owner = master (the player with the smallest id, in practice the host). Objects without an export id (created by `Instantiate`) are local and owned by the local player.
- **Players**: the host assigns `playerId`s (join order, stable) and broadcasts the list; each peer derives `_onPlayerJoined` / `_onPlayerLeft` from it.
- **Serialization**: `RequestSerialization()` (owner only) → `SerializeSynced()` → `RpcSync`, with `_onPreSerialization` / `_onPostSerialization`. In `Continuous` mode the owner checks every 0.1 s and sends when the state changed (with a refresh at least every second). Newcomers send `RpcRequestState` once their world has loaded; every peer then resends the synced variables it owns.
- **Offline** (no lobby or no hub), everything runs locally with a local player of id 1.

### 7.2 Udon VM — `Code/Udon/` (namespace `VRC2Sbox.Udon`)

- `UdonValueDecoder`: `object Decode(JsonNode value, UdonDecodeContext ctx)` per §4 (never throws; errors are logged and yield null). The context resolves `id` → `Sandbox.GameObject` through `VrcWorldRuntime.Objects` (or a loader-supplied resolver), and `(id, index, ctype)` → component wrapper. Resolution is deferred: references are decoded only AFTER all objects and components exist. `self` resolves through the current host (or yields a placeholder replaced at `Bind`). `asset` loads `AudioClip`/`Material`/`Mesh` by path and textures from the raw source image, wrapped in the shim types.
- `UdonProgramData`: parses a `.udonprog.json` (cached per path, shared by all instances) and pre-decodes the bytecode into a word-indexed instruction array; each `EXTERN` is resolved once.
- `UdonVm : IVrcProgram`: `object[]` heap, `uint` address stack, interpreter for §5. Options: `InstructionLimit` (10,000,000), `HaltOnException` (default false: log and keep running later events), `MaxReentrancy` (64 nested calls). Implements `CloneProgram()` (heap copied, arrays cloned, references remapped through `VrcCloneContext`).
- `UdonExterns`: signature → implementation table (~2,700 concrete signatures registered at startup, see `UdonExterns.DocumentedCount`), covering at least:
  - numeric operators/conversions for every primitive type, generated programmatically: `op_Addition`, `op_Subtraction`, `op_Multiply`, `op_Division`, `op_Remainder`, `op_UnaryMinus`, `op_Equality`, `op_Inequality`, `op_LessThan`, `op_LessThanOrEqual`, `op_GreaterThan`, `op_GreaterThanOrEqual`, `op_LogicalAnd/Or/Xor/Not`, `op_ConditionalAnd/Or`, `op_LeftShift/RightShift`, `op_BitwiseAnd/Or`, `op_Increment/Decrement`;
  - `SystemConvert.__To*`;
  - `SystemString` (Concat, Format, op_Equality, Length, Substring, Contains, Replace, Split, ToUpper/Lower, Trim, IndexOf, IsNullOrEmpty…), `SystemObject` (Equals, ToString, GetType, op_Equality), `SystemType`, `SystemMath`, `SystemDateTime`, `SystemTimeSpan`, `SystemTextStringBuilder`;
  - arrays, generic by suffix: `__ctor__SystemInt32__T[]`, `__Get__SystemInt32__T`, `__Set__SystemInt32_T__SystemVoid`, `__get_Length__SystemInt32`, …;
  - `UnityEngine` Vector2/3/4, Quaternion, Color, Mathf, Time, Random, Debug, Transform, GameObject, Component, Behaviour, Collider, Rigidbody, AudioSource, Light, Renderer, Material, Animator, Physics, Input, LayerMask, RaycastHit, Ray;
  - `VRCSDKBaseVRCPlayerApi`, `VRCSDKBaseNetworking`, `VRCSDKBaseUtilities`, `VRCUdonUdonBehaviour` and `VRCUdonCommonInterfacesIUdonEventReceiver` (SendCustomEvent*, Set/GetProgramVariable, RequestSerialization, enabled, DisableInteractive, InteractionText), `VRCSDK3ComponentsVRCPickup/VRCObjectSync/VRCStation`.

  Unregistered signatures are resolved dynamically (primitive operators on unusual type combinations, arrays of unknown types, walking up the type hierarchy such as `UnityEngineBoxCollider` → `UnityEngineCollider` → `UnityEngineComponent`, generic object members). A still-unknown extern logs **one warning per signature**, returns the type's default value, and execution continues.
- `UdonExternSignature`: generic signature parser used to factor the families.

### 7.3 World loader — `Code/Loader/` (namespace `VRC2Sbox`)

- `VrcWorldLoader : Sandbox.Component`: `[Property] string WorldJson` (e.g. `vrcworld/myworld/world.json`; empty = first `vrcworld/*/world.json` found), `[Property] bool IncludeBakedLights = true`, `[Property] bool ApplySceneSettings = true`, `[Property] bool LoadOnStart = true`.
- `OnStart` runs on the host **and** on every client, deterministically. It reads the file with `FileSystem.Mounted.ReadAllText`, then:
  1. creates the hierarchy as **disabled** objects (children of the loader's object) and applies local transforms, layer and tag;
  2. creates native components: `ModelRenderer` (`Model.Load` + `MaterialOverride` / `Materials.SetOverride`), colliders, `Rigidbody`, lights (`bakedOnly` lights are created when `IncludeBakedLights` is set, since baked lighting is not exported), `VrcAudioSource`, `VrcPickupComponent`, `VrcObjectSyncComponent`, `VrcStationComponent`; fills `VrcWorldRuntime`;
  3. creates the `VrcUdonHost`s (disabled) with either an `UdonVm` (program loaded from `program`) or an `UdonSharpProgram` (instance via `TypeLibrary.GetType(class).Create<UdonSharp.UdonSharpBehaviour>()`);
  4. resolves references: VM heap initialization, then `publicVars` applied to the matching symbols; UdonSharp `fields` applied with `__SetField`; station entry/exit transforms; then attaches each program to its host (`SetProgram` → `Bind`);
  5. applies the descriptor (spawns, respawn height, spawn order) and, best effort, ambient light / fog / skybox;
  6. registers networking: `VrcNetworkSetup.RegisterWorldObject(go, exportId)` for every object carrying a `VRCPickup`, `VRCObjectSync`, `VRCStation`, or an Udon host whose `syncMode` is not `None` or whose program has synced variables;
  7. activates the objects (children first, roots last; objects exported as inactive stay `Enabled = false`, and the `__VRC2Sbox_Prefabs` root is never activated);
  8. calls `VrcWorldRuntime.MarkLoaded()` — `_start` events only fire after all of the above.
- Spawn points are exposed to `VrcNetworkBootstrap` through `VrcWorldRuntime.Spawns`.
- The loader object is expected to sit at the origin with scale 1 (the space conversions assume an identity root; a warning is logged otherwise).
- `VrcWorldBootstrapper`: "turnkey" component for an empty scene. It adds the `VrcWorldLoader`, the `VrcNetworkBootstrap` (lobby, player pawns, `_onPlayerJoined/_onPlayerLeft`) and a camera if the scene has none.

## 8. Unity exporter — `unity/Packages/com.negrolix.vrc2sbox/`

**Package.** `package.json`, `Editor/VRC2Sbox.Editor.asmdef` (Editor only; references `VRC.Udon`, `VRC.Udon.Common`, `VRC.Udon.Editor`, `VRC.SDKBase`, `VRC.SDK3`, `UdonSharp.Runtime`, `UdonSharp.Editor`). VRChat-specific code is compiled under `#if VRC2SBOX_UDON` (versionDefine on `com.vrchat.worlds`) and `#if VRC2SBOX_UDONSHARP` (`com.vrchat.worlds` ≥ 3.4.0, where UdonSharp is built into the Worlds SDK, or `com.vrchat.udonsharp`). APIs whose shape varies between SDK versions are accessed through defensive reflection (`Refl`).

**Window `Tools/VRC2Sbox/Export World`.** Options: s&box project path, world name (empty = scene name), include inactive objects (default on), baked lights (on), LOD0 only (on), terrain → mesh (on, with a max resolution), transpile UdonSharp when the source is available (on; otherwise the VM runs the compiled program), max texture size, flip normal-map green channel (off), compensate OBJ axis (off), clean output folder (on).

**Modules.**

- `SceneExporter`: object hierarchy, `world.json` (§3), scene settings, descriptor, referenced prefabs under `__VRC2Sbox_Prefabs`.
- `MeshExporter`: OBJ + `.vmdl`, deduplicated by mesh + materials; submeshes → `usemtl`; `RenderMeshFile`, plus `PhysicsMeshFile` (or `PhysicsHullFile` for convex) for collision models; skinned meshes baked via `BakeMesh`; terrain heightmap → mesh.
- `MaterialExporter`: shader-family mapping (Standard, Standard Specular, Autodesk Interactive, Unlit, Legacy, Mobile, VRChat Mobile, Poiyomi, lilToon, UTS, Silent, URP, generic fallback) → `shaders/complex.shader`. Cutout → `F_ALPHA_TEST 1`; Transparent/Fade → `F_TRANSLUCENT 1`; roughness = `1 - smoothness`, generated as a PNG; metalness; emission → `F_SELF_ILLUM 1`; skybox → `shaders/sky.shader` (best effort).
- `TextureExporter`: copies the source file when readable (png/jpg/tga), otherwise blits through a RenderTexture and encodes a PNG; generated textures carry a `_gen` suffix; normal maps are unpacked and re-encoded.
- `AudioExporter`: copies wav/mp3/ogg sources (other formats are decoded through the `AudioClip` API and written as WAV) and references them as `.vsnd`.
- `ComponentExporter` (§3.1), `ValueEncoder` (§4).
- `UdonProgramExporter` (§5): program via `UdonBehaviour.programSource.SerializedProgramAsset.RetrieveProgram()`; heap via `IUdonHeap.GetHeapCapacity / GetHeapVariable / GetHeapVariableType`; symbols via `IUdonSymbolTable.GetSymbols / GetAddressFromSymbol / GetExportedSymbols`; entry points from `program.EntryPoints`; synced variables from `program.SyncMetadataTable`; public variables from `UdonBehaviour.publicVariables.VariableSymbols` + `TryGetVariableValue`.
- `UdonSharpTranspiler`: reads the source through `UdonSharpProgramAsset.sourceCsScript.text` and rewrites it:
  - the leading `using`s are removed and re-inserted INSIDE `namespace VrcConverted.<world> { … }`, which wraps the whole file; a file-scoped `namespace X;` becomes a block;
  - `partial` is added to every class deriving from `UdonSharpBehaviour`;
  - the compiled type is analysed **through reflection on the Unity side** (methods, fields, `[UdonSynced]`) to generate `<Class>.vrc2sbox.g.cs`: `__HasEvent` / `__RunEvent` (§6 events + every public parameterless method as a custom event), `__SetField` / `__GetField` (every serializable instance field, values converted with `VRC2Sbox.VrcConvert.To<T>`), `__HasSynced` / `__GetSynced` / `__SetSynced` (`[UdonSynced]` fields in declaration order);
  - type names in generated code are written as `global::` + full name; `UnityEngine.*` / `VRC.*` stay as-is (the shim provides them).
- `ExportReport`: lists everything unsupported, per object, into `export_report.txt`.

Without the VRChat SDK, the tool still exports geometry, materials and lights.

## 9. Extensions (third-party world systems)

Third-party VRChat world systems are converted by **extensions**: each one has a Unity side and an s&box side, and plugs into the core without editing it.

### 9.1 Unity side — `Editor/Extensions/<Name>/`

Subclass `VRC2Sbox.Exporter.ExtensionExporter` (`Editor/Export/ExtensionExporter.cs`); subclasses are discovered with `TypeCache` and instantiated once per export (`ExportContext.Extensions`).

| Member | Role |
|---|---|
| `Key` | name of the world-level section in `world.json` `"extensions"` |
| `BeginScene(ctx)` | before the scene is walked |
| `Claim(c, udonSharpClass, out ctype)` | return a component `"type"` to take over a component, **before** the generic Udon/UdonSharp handling (so an UdonSharp system can be replaced by a native implementation). `ctype` = full name of the s&box `UnityEngine.Component` wrapper used when scripts reference it. |
| `Export(c, udonSharpClass, ctx)` | JSON of a claimed component (`"type"` = the claimed type). Encode references with `ctx.Values` (§4). |
| `EndScene(ctx)` | JSON section written to `world.json` `"extensions"[Key]` |

Extension-specific assets go to `Assets/vrcworld/<world>/<key>/`. Use `ctx.WriteText` / `ctx.WorldDir` / `ctx.WorldRes`, `ctx.Textures`, `ctx.Report`.

### 9.2 s&box side — `Code/Extensions/<Name>/`

`Code/Core/VrcExtensions.cs`:

| Type | Role |
|---|---|
| `IVrcComponentFactory` | `Type` (world.json component type), `Create(go, json, ctx)` at load step 2 (objects disabled; return the component that references to this index resolve to), `Resolve(created, json, ctx)` once every object/host exists (`ctx.DecodeValue` decodes §4 values). Discovered with `TypeLibrary`. |
| `IVrcWorldExtension` | `Key`, `OnWorldLoaded(section, ctx)` with the `"extensions"[Key]` section, after objects, hosts and scene settings. |
| `IUnityWrappable` | implemented by a custom `Sandbox.Component` to give scripts a `UnityEngine.Component` wrapper (`GetComponent`, serialized fields, Udon heap references). |
| `VrcShaderGlobals` | global shader attributes (`Set(name, float/int/bool/Vector3/Vector4/Texture)`, `SetBuffer(name, GpuBuffer)`), applied each frame to every camera's `RenderAttributes`. |

### 9.3 Shaders — `Assets/shaders/vrc2sbox/`

`vrc2sbox_common.hlsl` gives `V2S_ToUnityPos/Dir`, `V2S_ToSboxPos/Dir`. Data computed in Unity space (Light Volumes, AudioLink) is sampled by converting the s&box world position/normal to Unity space first.

| File | Owner | Content |
|---|---|---|
| `lightvolumes.hlsl` | Light Volumes | port of `LightVolumes.cginc`: `LightVolumeSH(worldPosUnity, out L0, out L1r, out L1g, out L1b)`, `LightVolumeEvaluate(normalUnity, L0, L1r, L1g, L1b)`, additive-only variant, `_UdonLightVolumeEnabled` guard |
| `audiolink.hlsl` | AudioLink | port of `AudioLink.cginc` API (`AudioLinkData`, `AudioLinkLerp`, `AudioLinkIsAvailable`, constants `ALPASS_*`, `AUDIOLINK_*`) reading the global `_AudioTexture` |
| `vrc2sbox_lit.shader` | Light Volumes | PBR shader with the **same material parameters as `complex.shader`** used by the exporter (TextureColor, g_vColorTint, TextureNormal, TextureRoughness, TextureMetalness, F_METALNESS_TEXTURE, F_ALPHA_TEST, F_TRANSLUCENT, F_SELF_ILLUM, TextureSelfIllumMask, g_vSelfIllumTint, g_flSelfIllumScale) + Light Volumes indirect light |
| `vrc2sbox_poiyomi.shader` | Poiyomi | Poiyomi-for-worlds subset, includes both `lightvolumes.hlsl` and `audiolink.hlsl` |

Global attribute names keep the Unity/VRChat names (`_UdonLightVolume*`, `_AudioTexture`, …) so ported HLSL stays close to the original.

### 9.4 AudioLink C# API (used by other extensions)

`VRC2Sbox.Extensions.AudioLink.AudioLinkRuntime` (static, s&box side):

| Member | Meaning |
|---|---|
| `bool Available` | an AudioLink instance is running and has an audio source |
| `float Band(int band, int delay = 0)` | band 0..3 (bass, low-mid, high-mid, treble), history 0..127, 0..1 (like `AudioLinkData(ALPASS_AUDIOLINK + uint2(delay, band))`) |
| `float FilteredBand(int band, int filter)` | filtered level, filter 0..15 (`ALPASS_FILTEREDAUDIOLINK`) |
| `UnityEngine.Color ThemeColor(int index)` | theme colour 0..3 |
| `float Chronotensity(int band, int mode)` | chronotensity value, mode 0..7 |
| `float Volume` | RMS level 0..1 |

### 9.5 Light Volumes

Extension for REDSIM's [VRC Light Volumes](https://github.com/REDSIM/VRCLightVolumes) 3.x (`red.sim.lightvolumes`, UdonSharp or MonoBehaviour builds). Its behaviours are **claimed** (never transpiled nor run by the VM) and replaced by a native packer that uploads the same shader globals as `LightVolumeManager`. All Light Volumes data stays in **Unity space** (metres, Y up), like the original; shaders convert s&box positions/normals with `V2S_ToUnityPos/Dir` before sampling.

**Unity side** — `Editor/Extensions/LightVolumes/` (`LightVolumesExporter`, `LightVolumesTextures`; `Key = "lightVolumes"`, reflection only). Classes are matched by full name `VRCLightVolumes.<Class>` (or by simple name in a `*LightVolumes` namespace); values are read from the component, its UdonSharp proxy, or the Udon public variables.

| Claimed class | world.json `type` | `ctype` |
|---|---|---|
| `LightVolumeManager` | `LightVolumeManager` | `VRCLightVolumes.LightVolumeManager` |
| `LightVolumeInstance` | `LightVolumeInstance` | `VRCLightVolumes.LightVolumeInstance` |
| `PointLightVolumeInstance` | `PointLightVolumeInstance` | `VRCLightVolumes.PointLightVolumeInstance` |
| `LightVolumeAudioLink` | `LightVolumeAudioLink` | `VRCLightVolumes.LightVolumeAudioLink` |
| `LightVolumeTVGI` | `LightVolumeTVGI` | `VRCLightVolumes.LightVolumeTVGI` |
| `LightVolumeSetup`, `LightVolume`, `PointLightVolume` (editor-only 2.x migration data) | `LightVolumesLegacy` (`unityType`) | — (no s&box component) |

Component fields (colours are **as authored**, i.e. gamma `[r,g,b]` like the Unity `Color` field; the runtime applies `.linear` like the manager):

- `LightVolumeManager`: `enabled`, `lightProbesBlending`, `sharpBounds`, `autoUpdateVolumes`, `additiveMaxOverdraw`, `lightsBrightnessCutoff`.
- `LightVolumeInstance`: `enabled`, `isDynamic`, `isAdditive`, `color`, `intensity`, `smoothBlending`, `uvw` (`[[x,y,z,scaleX],[x,y,z,scaleY],[x,y,z,scaleZ]]` = `BoundsUvwMin0..2`), `invBakedRotation` (`[x,y,z,w]`, Unity), `weight` (`RegistryWeight`), `order` (`RegistryOrder`), `registryIndex` (index in the manager's `LightVolumeInstances`, -1 if absent). The volume's transform (local `-0.5..0.5` box = its scale) is NOT exported separately: the runtime rebuilds `InvWorldMatrix`, the edge smoothing and the relative L1 rotation from the object's Unity-space `localToWorldMatrix` (shim `Transform`), once for static volumes and every frame for dynamic ones (`autoUpdateVolumes`).
- `PointLightVolumeInstance`: `enabled`, `isDynamic`, `lightType` (0 point, 1 spot, 2 area), `color`, `intensity`, `shadingStrength`, `lightSourceSize`, `inverseSquaredRange`, `angle` (spot half angle, rad), `coneFalloff`, `spotCookieAspect`, `projectionMode` (0 parametric, 1 LUT, 2 cookie/cubemap; forced to 0 when the source can't be exported), `customSource` (index in `customTextures.sources`, -1), `weight`, `order`, `registryIndex`. Position / direction / rotation / scale-derived values (`SquaredScale`, area `Width`/`Height`, `AreaCookieMirror`) come from the transform at runtime; `SquaredRange` is recomputed with the manager's `ComputePointLightRange`.
- `LightVolumeAudioLink`: `enabled`, `audioBand` (0..3, 4 = volume), `delay`, `smoothingEnabled`, `smoothing`, `invert`, `minimumAdd`, `maximumAdd`, `minimumMultiply`, `maximumMultiply`, `colorMode` (-1 auto, 0..3 theme, 4 override, 5 no change), `normalizeColors`, `color` (`[r,g,b,a]`), `setBaseColor`, `materialsIntensity`, `targetLightVolumes`, `targetPointLightVolumes`, `targetMeshRenderers` (§4 values).
- `LightVolumeTVGI`: `enabled`, `antiFlickering`, `clampSampleLightness`, `sampleLightnessRange` (`[min,max]`), `texture` (source image path of a static texture, or null), `renderTexture` (name of a Unity RenderTexture — a video screen — to be supplied at runtime, or null), `targetLightVolumes`, `targetPointLightVolumes`.

World section `extensions.lightVolumes`:

```jsonc
{
  "version": 3,
  "manager": objId | null,
  "atlas": { "path": "vrcworld/<w>/lightvolumes/atlas.rgba16f", "size": [w, h, d], "format": "RGBA16F" } | null,
  "customTextures": {                                   // or null when no cookie / LUT / cubemap is used
    "path": "vrcworld/<w>/lightvolumes/custom.rgba16f", "size": [w, h], "slices": n, "cubemaps": k, "format": "RGBA16F", "mips": 1,
    "sources": [ { "name": "tex", "kind": "cube|2d", "resolvedId": id, "firstSlice": s, "average": [r, g, b, a] } ]
  },
  "ambientSH": { "r": [x, y, z, w], "g": [...], "b": [...] }   // Unity ambient probe as unity_SHA* (xyz = L1, w = L0), Unity space
}
```

Binary assets (`Assets/vrcworld/<world>/lightvolumes/`), loaded with `FileSystem.Mounted.ReadAllBytes`:

- `atlas.rgba16f`: the manager's `LightVolumeAtlas` (fallback `LightVolumeAtlasBase`), raw little-endian IEEE half RGBA, x fastest then y then z, texel (0,0,0) = uvw 0 (Unity `GetPixels` order); `w*h*d*8` bytes. s&box: `Texture.CreateVolume( w, h, d, ImageFormat.RGBA16161616F ).WithData( bytes )`.
- `custom.rgba16f`: the manager's `_UdonPointLightVolumeTexture` layout, `slices` slices of `w*h` RGBA16F (row 0 = uv v 0): 6 face slices per cubemap first (rendered with the package's `Hidden/CubeFace` shader, so `LV_CubemapUvFace` stays exact), then one slice per 2D cookie / LUT (blitted to linear float). Without cubemaps one unused slice precedes the 2D slices (v2 ABI: a point LUT id 0 would read as parametric), hence `resolvedId(cube i) = i`, `resolvedId(2d j) = cubemaps + (cubemaps == 0 ? 1 : 0) + j`. Resolution = the manager's `CustomTexturesWidth/Height` clamped to 16..1024; mip 0 only. s&box: `Texture.CreateArray( w, h, slices, ImageFormat.RGBA16161616F )`.

**s&box side** — `Code/Extensions/LightVolumes/` (namespace `VRC2Sbox.Extensions.LightVolumes`):

- Factories for every type above, `LightVolumesWorldExtension` (`Key = "lightVolumes"`: textures, sources, ambient SH), components `LightVolumeManagerComponent`, `LightVolumeComponent`, `PointLightVolumeComponent`, `LightVolumeAudioLinkComponent` (drives target colours from `AudioLinkRuntime`, §9.4, and renderers through `MaterialPropertyBlock` + `g_vSelfIllumTint`), `LightVolumeTVGIComponent` (average colour of `Texture` via `GetPixelsAsync` on its last mip; `LightVolumeTVGIComponent.RegisterTexture( renderTextureName, texture )` lets a video player provide the screen texture).
- `LightVolumeRuntime` (static): registries, manager settings (+ VRC2Sbox `Intensity` multiplier and `Speculars` switch), `MarkDirty()`, `EnabledCount`, `EnabledIDs`; `Tick()` runs from `LightVolumeFrameSystem` (`Stage.FinishUpdate`, order 900, before `VrcFrameSystem` applies `VrcShaderGlobals`). It repacks when something changed, every frame while a dynamic volume / light is active, and when an object's active state changes. Packing = `LightVolumeManager.UpdateVolumes`: active volumes sorted by weight (desc), order, registry index; additive first; max 32; point lights in manager registry order, max 128.
- Script wrappers in namespace **`VRCLightVolumes`**: `LightVolumeManager`, `LightVolumeInstance`, `PointLightVolumeInstance`, `LightVolumeAudioLink`, `LightVolumeTVGI` (+ enums `AudioLinkBand`, `AudioLinkColor`) with the public fields as properties and the runtime methods (`SetColor`, `SetIntensity`, `SetColorAndIntensity`, `SetDynamic`, `SetAdditive`, `SetWeight`, `SetSmoothBlending`, `UpdateTransform`, `SetSpotLight`, `SetPointLight`, `SetAreaLight`, `SetParametric`, `SetLut`, `SetCustomTexture` (exported textures only, matched by name), `SetShadingStrength`, `SetLightSourceSize`, `UpdateVolumes`…). They implement `IUdonEventReceiver` (fields by name with their change logic, parameterless methods by name), so VM programs work through the existing externs. The transpiler treats `VRCLightVolumes` as a shim namespace (the package sources are never transpiled).

Shader globals (all through `VrcShaderGlobals`; names = the original ones):

| Name | Type | Content |
|---|---|---|
| `_UdonLightVolumeEnabled`, `_UdonLightVolumeVersion` (3), `_UdonLightVolumeCount`, `_UdonLightVolumeAdditiveCount`, `_UdonLightVolumeAdditiveMaxOverdraw`, `_UdonLightVolumeProbesBlend`, `_UdonLightVolumeSharpBounds`, `_UdonPointLightVolumeCount`, `_UdonPointLightVolumeCubeCount`, `_UdonLightBrightnessCutoff`, `_UdonPointLightVolumeTextureTexelCount`, `_UdonPointLightVolumeTextureMaxMip` (0) | float | as the manager |
| `_UdonLightVolumeInvWorldMatrix` | `StructuredBuffer<float4>` [32×4] | rows 0..3 of each world→local matrix |
| `_UdonLightVolumeRotation` | `StructuredBuffer<float4>` [32×2] | rows 0 and 1 of the relative L1 rotation |
| `_UdonLightVolumeInvLocalEdgeSmooth`, `_UdonLightVolumeColor` | `StructuredBuffer<float4>` [32] | as the manager (colour rgb = linear × intensity, a = rotated flag) |
| `_UdonLightVolumeUvwScale` | `StructuredBuffer<float4>` [32×3] | `BoundsUvwMin0..2` |
| `_UdonPointLightVolumePosition/Color/ExtraData/Direction/CustomID` | `StructuredBuffer<float4>` [128] | as `WritePointLightShaderData` (no shadow ids: `CustomID.y` = 0 + (1 − shading) or 10000) |
| `_UdonLightVolume` | `Texture3D` | atlas |
| `_UdonPointLightVolumeTexture` | `Texture2DArray` | custom textures |
| `_V2S_SHAr/g/b` | float4 | constant light probe (from `ambientSH`) |
| `_V2S_LightVolumeIntensity`, `_V2S_LightVolumeSpecular` | float | VRC2Sbox multiplier, specular switch |

**Shaders** — `lightvolumes.hlsl` ports `LightVolumes.cginc` (regular volume selection + edge blending + probe blending + sharp bounds, additive volumes with overdraw limit, point / spot / area light volumes with LUTs, cookies, cubemaps, normal-mask shading, GGX speculars) with the same public functions (`LightVolumeSH`, `LightVolumeSH_L0`, `LightVolumeAdditiveSH(_L0)`, `LightVolumeEvaluate`, `LightVolumeSpecular(Dominant)`, `LightVolumeSHSpecular`, `LightVolumeAdditiveSHSpecular`, `LightVolumesEnabled`, `LightVolumesVersion`; explicit overloads instead of default arguments), Unity-space inputs, plus `V2S_LightVolumeDiffuse( posSbox, normalSbox )` and `V2S_LightVolumeSHSpecularProbe( posSbox, normalSbox, viewSbox, f0, smoothness, out diffuse, out specular )` which returns the light-probe share so a material keeps the s&box indirect light there. Globals use `[Attribute( "Name" )]`; define `V2S_LV_LEGACY_SYNTAX` for `< Attribute( "Name" ); >`, or predefine `V2S_LV_GLOBAL( T, N )` / `V2S_LV_SAMPLER_LINEAR_CLAMP( N )`. `vrc2sbox_lit.shader` is a surface (`import sbox.surface.v1`) with the complex.shader parameters of §9.3 (+ `g_vTexCoordScale/Offset`, `g_flAlphaTestReference`, `g_flOpacityScale`, `F_RENDER_BACKFACES`, `TextureAmbientOcclusion`); its `Shade` hook replaces the engine's indirect diffuse with the Light Volumes (probe share kept) and adds their speculars.

**Not supported**: point light baked / runtime shadows (normal-mask shading is kept), froxel clustering (sequential light loop instead), material-driven (`CustomTextureMaterial`) or auto-updated cookies (static snapshot), area-cookie mip prefiltering (mip 0), Unity light-probe interpolation (constant ambient probe for `LightVolumeSH`; the engine's indirect light in `vrc2sbox_lit`), `ForceSceneLighting`, Bakery / in-editor baking, the debugger and detector extras. Baked lights should not also be recreated as realtime s&box lights in worlds lit by volumes (`IncludeBakedLights` off) or their light is counted twice.

### 9.6 AudioLink

Extension for llealloo's [AudioLink](https://github.com/llealloo/audiolink) (2.x/1.x, UdonSharp or MonoBehaviour builds; 0.2.x `VRCAudioLink` namespace is claimed too). The UdonSharp scripts of the package are **not** transpiled: they are claimed by the extension and replaced by native s&box components.

**Unity side** — `Editor/Extensions/AudioLink/AudioLinkExporter.cs` (`Key = "audioLink"`, reflection only, AudioLink is not a compile dependency). Values are read from the UdonSharp proxy (falling back to the Udon public variables) or from the MonoBehaviour.

| Claimed class (namespace `AudioLink`) | world.json `type` | `ctype` | Fields |
|---|---|---|---|
| `AudioLink` | `AudioLink` | `AudioLink.AudioLink` | `audioSource`, `optionalRightAudioSource` (§4 `Component` refs), `gain`, `bass`, `treble`, `x0..x3`, `threshold0..3`, `fadeLength`, `fadeExpFalloff`, `autogain`, `autogainDerate`, `themeColorMode`, `customThemeColor0..3` (`[r,g,b,a]`, gamma, as in the inspector), `customString1/2`, `autoSetMediaState`, `audioDataToggle`, `enabled` |
| `AudioLinkController` | `AudioLinkController` | `AudioLink.AudioLinkController` | `audioLink` (§4 ref), `controllerSyncMode`, and when its UI is readable the slider/toggle values `gain`, `fadeLength`, `fadeExpFalloff`, `autogain`, `x0..x3`, `threshold0..3`, `power` |
| `AudioReactiveLight` | `AudioReactiveLight` | `AudioLink.AudioReactiveLight` | `audioLink`, `band`, `smooth`, `delay`, `colorMode`, `affectIntensity`, `intensityMultiplier`, `hueShift` |
| `AudioReactiveObject` | `AudioReactiveObject` | `AudioLink.AudioReactiveObject` | `audioLink`, `band`, `smooth`, `delay`, `position`, `rotation`, `scale` (`[x,y,z]`, **Unity space**: applied through the Unity `Transform` shim) |
| `AudioReactiveSurface` | `AudioReactiveSurface` | `AudioLink.AudioReactiveSurface` | `band`, `smooth`, `delay`, `color` (linear `[r,g,b,a]`), `intensity`, `hueShift`, `pulseLength`, `pulseRotation` |
| `ThemeColorController(V0)`, `AudioLinkControllerV0`, `AudioLinkControllerHandle`, `GlobalSlider`, `GlobalToggle`, `AudioReactiveBlendshapes`, `AudioReactiveSurfaceArray`, `AudioLinkZone`, `AudioLinkMiniPlayer(Controller)` | `AudioLinkInert` | `AudioLink.<Class>` | `class` (no s&box component; references resolve to null) |

World section `extensions.audioLink` = `{ "audioLinks": n, "reactives": n, "notConverted": n }` (informational).

**s&box side** — `Code/Extensions/AudioLink/` (namespace `VRC2Sbox.Extensions.AudioLink`, factories discovered through `IVrcComponentFactory`):

- `AudioLinkComponent : Sandbox.Component, IUnityWrappable` — every frame: reads the output of its `VrcAudioSource` (the clip is decoded once with `SoundFile.GetSamplesInterleavedAsync()` and cached; the last 4092 samples at 48 kHz before `VrcAudioSource.Time` are rebuilt, pitch and loop included; s&box exposes no per-voice output buffer), runs `AudioLinkCrt` and uploads the texture. `IAudioLinkInput ExternalInput` replaces the clip reader (video players, streams). Only the last enabled instance (`AudioLinkRuntime.Active`) publishes the globals.
- `AudioLinkCrt` — engine-independent CPU port of `AudioLink.shader`, same 128×64 layout and maths: waveform (24k/48k/12k/differential), DFT (240 quarter-tone bins + 16 spare, triangular window, treble LUT), 4-band history at 90 Hz, general VU + autogain + info pixels (version 3.02/3.00/1.02, FPS, instance/local/network/UTC time, media state, player count/master, theme colours, source position in Unity space), ColorChord notes/colours/strip/lights, autocorrelator, filtered 4-band, chronotensity, filtered VU, global strings (local player, master, custom 1/2). The Unity zone order and double-buffer swaps are reproduced with 4 commit groups. ~1 ms per frame, no per-frame allocation.
- Shader globals (through `VrcShaderGlobals`): `_AudioTexture` (`Sandbox.Texture`, RGBA32323232F, 128×64, row 0 = AudioLink y 0) and `_AudioTexture_TexelSize` = `(1/128, 1/64, 128, 64)`, or `(0,0,0,0)` with `_AudioTexture` removed when AudioLink is off.
- `AudioLinkRuntime` (§9.4) also offers `Active`, `Data(x, y)`, `BandAsSmooth(band, delay, smooth)`, `AmplitudeAtFrequency(hz)`, `Texture`.
- `AudioLinkControllerComponent` (no UI: applies the exported slider values at start), `AudioReactiveLightComponent` (drives the Unity `Light` shim), `AudioReactiveObjectComponent` (Unity `Transform` shim), `AudioReactiveSurfaceComponent` (per-object attributes `_Band`, `_Delay`, `_HueShift`, `_EmissionColor`, `_Emission`, `_Pulse`, `_PulseRotation`, plus a fallback on `g_vSelfIllumTint` / `g_flSelfIllumScale`).
- Script shim, namespace **`AudioLink`** (like the original): `AudioLink`, `AudioLinkController`, `AudioReactive`, `AudioReactiveLight/Object/Surface`, `ThemeColorController` (script-only), enums `AudioLinkBand`, `AudioReactiveLightColorMode`, `MediaPlaying`, `MediaLoop`, `ControllerSyncMode`. The original public fields are properties with the same names (`audioSource`, `gain`, `audioData`, `themeColorMode`, `customThemeColor0..3`…); the whole `AudioLink.DataAPI` / `PlayerAPI` is provided (`GetALPass*()`, constants, `GetDataAtPixel`, `GetBandAsSmooth`, `EnableReadback`, `SetMediaPlaying/Volume/Time/Loop`, …). Settings apply immediately (`UpdateSettings()` is a no-op). `GetDataAtPixel` reads the live texture; `audioData` is filled only while readback is enabled, like the original. The custom strings and instance time are not network-synced (instance time = `Networking.GetServerTimeInSeconds()`).
- Every shim implements `IUdonEventReceiver`, so Udon VM programs reach them with the existing `SendCustomEvent` / `SetProgramVariable` / `GetProgramVariable` externs: fields by name, parameterless methods by name, and methods with parameters through UdonSharp-mangled parameter variables (`__0_x__param`) and return variables (any name ending in `__ret`).

**Shader** — `Assets/shaders/vrc2sbox/audiolink.hlsl`: the full public API of `AudioLink.cginc` with the same names (`ALPASS_*`, `AUDIOLINK_*`, `COLORCHORD_*`, `AudioLinkData`, `AudioLinkLerp(Multiline)`, `AudioLinkIsAvailable`, `AudioLinkGetVersion*`, `AudioLinkDecodeDataAs*`, `AudioLinkCCtoRGB`, `AudioLinkGetAmplitude*`, `AudioLinkGetChronoTime*`, `AudioLinkGetTimeOfDay`, global string accessors, `AudioLinkGetAudioSourcePosition` — Unity space) plus `V2S_AudioLinkBand` / `V2S_AudioLinkFilteredBand`. `AudioLinkIsAvailable()` is true only when the texture is wider than 16 **and** `_AudioTexture_TexelSize.z > 16`. Globals use the `[Attribute( "Name" )]` syntax; define `V2S_AL_LEGACY_SYNTAX` for the `< Attribute( "Name" ); >` form.

**Transpiler** — user scripts that use AudioLink must compile against the shim: `AudioLink` is a shim namespace and scripts declared in namespace `AudioLink` / `VRCAudioLink` (the package itself) are never selected as transpilation dependencies.

### 9.7 Poiyomi

Poiyomi Toon / Pro materials (7.x–10.x, including locked `Hidden/Locked/.poiyomi/...` shaders, whose values are still on the Material) are written for `shaders/vrc2sbox/vrc2sbox_poiyomi.shader` by `Editor/Extensions/Poiyomi/` (`PoiyomiMapper`, pure logic; `PoiyomiUnity`, Unity adapter), called from `MaterialExporter`. With `ExportSettings.useVrc2SboxShaders` off, Poiyomi falls back to the `complex.shader` mapping (§8) and every other material uses `complex.shader` instead of `vrc2sbox_lit.shader`. REDSIM's "Light Volume Samples/Light Volume PBR[ Cutout| Transparent]" materials map like Standard (R = metallic × `_Metallic`, A = smoothness × `_Glossiness`, G = AO lerped by `_OcclusionStrength`, `_Culling`).

Conventions: colours are written as Unity stores them (gamma) and linearised by the shader; `_ST` values are written as-is and applied in Unity UV space (`uvUnity = (u, 1 − v')`); pans are Poiyomi's (UV per `_Time.x` = t/20); generated masks (`_gen` PNG) are grayscale, one channel of the source with Poiyomi's channel/invert applied. "AL" = AudioLink, bands 0–3 = bass…treble, 4 = volume.

| Poiyomi property | vmat parameter | Notes |
|---|---|---|
| `_Mode` 0 / 1 / 2, 3, 6, 7, 9 / 4, 5 (or `_SrcBlend`/`_DstBlend`/queue/RenderType when absent) | — / `F_ALPHA_TEST 1` / `F_TRANSLUCENT 1` / `F_TRANSLUCENT 1` + `F_ADDITIVE_BLEND 1` | premultiplied, multiplicative and TransClipping become alpha blend |
| `_Cutoff` | `g_flAlphaTestReference` | clamped 0.01–0.99 |
| (translucent) | `g_flOpacityScale` = 1 | |
| `_Cull` 0 (1) | `F_RENDER_BACKFACES 1` | front culling unsupported → double-sided |
| `_MainTex`, `_MainTex_ST`, `_MainTexPan` | `TextureColor`, `g_vMainTex_ST`, `g_vMainTexPan` | RGBA, sRGB |
| `_Color` | `g_vMainColor` (rgba) | |
| `_MainVertexColoring`, `_MainUseVertexColorAlpha` | `g_flVertexColor`, `g_flVertexColorAlpha` | needs a mesh colour stream (missing = white) |
| `_MainColorAdjustToggle` → `_Saturation`, `_MainBrightness` | `g_flSaturation`, `g_flBrightness` | hue shift unsupported |
| `_AlphaMask` (R, `_AlphaMaskInvert`), `_MainAlphaMaskMode`, `_AlphaMask_ST` | `TextureAlphaMask`, `g_flAlphaMaskMode` (1 replace, 2 multiply, 3 add, 4 subtract), `g_vAlphaMask_ST` | strength/offset ignored |
| `_AlphaMod` | `g_flAlphaMod` | |
| `_BumpMap`, `_BumpScale`, `_BumpMap_ST` | `TextureNormal`, `g_flNormalStrength`, `g_vNormal_ST` | |
| `_DetailNormalMap`, `_DetailNormalMapScale`, `_ST` (if `_DetailEnabled`) | `TextureDetailNormal`, `g_flDetailNormalStrength`, `g_vDetailNormal_ST` | whiteout blend |
| `_DetailMask` (G) | `TextureDetailMask`, `g_vDetailMask_ST` | |
| `_MochieBRDF` off | `TextureRoughness` = 1, `g_flReflectionStrength` = 0, `g_flSpecularStrength` = 0 | Poiyomi without reflections/specular |
| `_MochieMetallicMaps` (+ `…RoughnessChannel`, `_MochieRoughnessMultiplier`, `_MochieRoughnessMapInvert`) | `TextureRoughness` = 1 − smoothness | constant map when no texture / channel 4 |
| `_MochieMetallicMaps` (+ `…MetallicChannel`, `_MochieMetallicMultiplier`, `_MochieMetallicMapInvert`) | `TextureMetalness` | |
| `_MochieMetallicMaps_ST` | `g_vRm_ST` | |
| `_MochieReflectionStrength`, `_MochieSpecularStrength` | `g_flReflectionStrength`, `g_flSpecularStrength` | reflection/specular mask channels ignored |
| `_LightingAOMaps` (R), `_LightDataAOStrengthR`, `_ST` | `TextureAmbientOcclusion`, `g_flAmbientOcclusion`, `g_vAmbientOcclusion_ST` | |
| `_LightingEnableLightVolumes` (absent = on) | `g_flLightVolumes` | LV replace the indirect diffuse inside the volumes (s&box indirect kept for the probe share, as `vrc2sbox_lit`) |
| `_LightingLightVolumesSpecular` | `g_flLightVolumesSpecular` | scales the Light Volume speculars |
| `_LightingMinLightBrightness`, `_LightingCapEnabled`/`_LightingCap`, `_LightingMonochromatic`, `_ShadingEnabled` = 0 | `g_vLightingLimits` (min, max or 0, monochromatic, unlit) | max applies to toon only |
| `_LightingMode` 6 (Realistic) | — | s&box PBR lighting |
| `_LightingMode` ≠ 6 | `F_TOON 1`, `g_flToonMode` (0 ramp, 1 smooth border, 2 flat) | per-light half-lambert × shadow visibility |
| 0 TextureRamp: `_ToonRamp`, `_ShadowOffset` | `TextureToonRamp`, `g_vToonParams.z` | no ramp texture → flat |
| 1 Multilayer: `_ShadowBorder`, `_ShadowBlur`, `_ShadowColor` | `g_vToonParams.xy`, `g_vShadowColor` | |
| 2 Wrapped: `_LightingGradientStart/End` | `g_vToonParams.xy` = (mid, half range) | |
| 5 Flat | `g_flToonMode` = 2 | 3, 4, 7, 8 → smooth border 0.5/0.1 |
| `_ShadowStrength`, `_LightingShadowColor` | `g_vToonParams.w`, `g_vShadowColor` | |
| `_DecalEnabled`, `_DecalTexture`, `_DecalColor` | `g_flDecal`, `TextureDecal`, `g_vDecalColor` | decal 0 only |
| `_DecalPosition`, `_DecalRotation`, `_DecalRotationSpeed` | `g_vDecalTransform` (pos xy, deg, speed) | |
| `_DecalScale`, `_DecalTiled`, `_DecalSideOffset` | `g_vDecalScale` (xy, tiled), `g_vDecalSideOffset` | |
| `_DecalBlendType`, `_DecalBlendAlpha`, `_DecalEmissionStrength` | `g_vDecalBlend` | overlay/mixed → replace; decal mask unsupported |
| `_MatcapEnable` | `F_MATCAP 1` | matcap 0 only |
| `_Matcap`, `_MatcapColor` | `TextureMatcap`, `g_vMatcapColor` | |
| `_MatcapIntensity`, `_MatcapBorder`, `_MatcapUVMode`, `_MatcapNormal` | `g_vMatcapParams` | UV modes 1 (top pinch) and 2 (double sided); others → 1 |
| `_MatcapReplace`, `_MatcapMultiply`, `_MatcapAdd`, `_MatcapScreen` | `g_vMatcapBlend` | |
| `_MatcapMixed`, `_MatcapAddToLight`, `_MatcapEmissionStrength`, `_MatcapLightMask` | `g_vMatcapBlend2` | |
| `_MatcapBaseColorMix` | `g_flMatcapBaseColorMix` | |
| `_MatcapMask` (+ `Channel`, `Invert`), `_ST` | `TextureMatcapMask`, `g_vMatcapMask_ST` | |
| `_Matcap0ALEnabled`, `_Matcap0ALAlphaAdd(Band)`, `…EmissionAdd(Band)`, `…IntensityAdd(Band)` | `g_vMatcapALAlpha` (min, max, band, enabled), `g_vMatcapALEmission`, `g_vMatcapALIntensity` | |
| `_EnableRimLighting` | `F_RIM 1` | Poiyomi style; UTS2/lilToon styles approximated |
| `_RimTex`, `_RimLightColor`, `_RimMask` (+ `Channel`, `Invert`) | `TextureRim`, `g_vRimColor`, `TextureRimMask` | |
| `_RimWidth`, `_RimBlur` (or 1 − `_RimSharpness`), `_RimPower`, `_Is_NormalMapToRimLight` | `g_vRimShape` | |
| `_RimPoiBlendMode`, `_RimBlendStrength`, `_RimBaseColorMix`, `_RimBrightness` | `g_vRimBlend` | |
| `_RimStrength`, `_RimLightingInvert`, `_RimLinear`, `_RimShadowToggle`×`_RimShadowMaskStrength` | `g_vRimOptions` | |
| `_AudioLinkRimWidthAdd/Band`, `…EmissionAdd/Band`, `…BrightnessAdd/Band` | `g_vRimALWidth`, `g_vRimALEmission`, `g_vRimALBrightness` (min, max, band) | |
| `_EnableEmission` / `_EnableEmission1` (or `_EMISSION`) | `F_EMISSION 1`; slot `N` = 0 / 1 | written only if strength > 0 or AL |
| `_EmissionMap{,1}`, `_EmissionColor{,1}` | `TextureEmissionN`, `g_vEmissionNColor` | |
| `_EmissionMask{,1}` (+ `Channel`, `Invert`) | `TextureEmissionMaskN` | |
| `_EmissionStrength`, `_EmissionBaseColorAsMap`, `_EmissionReplace0/1`, `_EmissionColorThemeIndex` | `g_vEmissionNParams` (strength, base colour as map, replace, AL theme 0–4) | themes 1–4 resolved from `_GlobalThemeColorN`; ColorChord/AL themes → AL theme colour |
| `_EmissionMap_ST`, `_EmissionMask_ST`, `_EmissionMapPan`, `_EmissionMaskPan` | `g_vEmissionNMap_ST`, `g_vEmissionNMask_ST`, `g_vEmissionNPan` (map xy, mask zw) | |
| `_ScrollingEmission`, `_EmissiveScroll_Width/Velocity/Interval` | `g_vEmissionNScroll` (enabled, width, velocity, interval) | position = Unity object space |
| `_EmissiveScroll_Direction`, `_EmissionScrollingOffset` | `g_vEmissionNScrollDir` (xyz, offset) | scroll curve unsupported |
| `_EmissionBlinkingEnabled`, `_EmissiveBlink_Min/Max/Velocity` | `g_vEmissionNBlink` (enabled, min, max, velocity) | |
| `_EmissiveBlink_Mode`, `_EmissionBlinkingOffset`, `_EmissiveBlink_Duty`, `_EmissionScrollingVertexColor` | `g_vEmissionNBlink2` | |
| `_EmissionAL{N}Enabled`, `…StrengthBand`, `…StrengthMod` | `g_vEmissionNALStrength` (enabled, band, add min, add max) | |
| `_EmissionAL{N}Multipliers(Band)` | `g_vEmissionNALMult` (min, max, band) | |
| `_AudioLinkEmission{N}CenterOut(Band)` | `g_vEmissionNALCenterOut` | approximated by the current band level |
| `_EnableAudioLink` (+ any AL feature above) | `F_AUDIOLINK 1` | |
| `_AudioLinkSmoothingBass/LowMid/HighMid/Treble` | `g_vALSmoothing` | > 0 reads `ALPASS_FILTEREDAUDIOLINK` |

Not converted (listed in `export_report.txt` per material): outlines, fur, grab pass, dissolve, glitter, flipbook, parallax, subsurface, backlight, environmental/depth rim, cubemap, rim 1, matcaps 1–3, decals 1–3, decal mask, vertex options/glitching/look-at, LTCGI, video effects, pathing, voronoi, truchet, anisotropic/stylized/clear-coat specular, bent normals, second normal map, global masks, RGBA masking, hue shifts, colour themes outside emission, AL colour overrides and chronotensity, UV channels other than UV0 (and panosphere/world/polar UV modes), shadow colour/strength textures, emission light-based/fluorescence/center-out (non-AL).

### 9.8 Udon externs from extensions

An extension adds Udon VM externs by implementing `VRC2Sbox.Udon.IUdonExternProvider` (`RegisterExterns()`), discovered through `TypeLibrary`, and calling `UdonExterns.Register(signature, arity, (vm, addrs) => …)` (read/write heap values with `vm.Get` / `vm.Set`, see `Code/Udon/UdonExterns*.cs` for examples).

### 9.9 Video players (contract shared by the video extensions)

s&box plays video with `Sandbox.VideoPlayer` (`Play(url)`, `Pause`, `Resume`, `Stop`, `Seek`, `Duration`, `PlaybackTime`, `Texture`, `Audio.Position/Volume/Distance/TargetMixer`, `OnLoaded/OnFinished/OnRepeated`). It only accepts **direct http(s) media URLs**; YouTube/Twitch pages need a resolver.

`VRC2Sbox.Extensions.Video.VrcVideoPlayerComponent : Sandbox.Component` (one per VRCUnityVideoPlayer / VRCAVProVideoPlayer) — public API used by UIs and other extensions:

| Member | Meaning |
|---|---|
| `string CurrentUrl` | URL requested by scripts (before resolution) |
| `bool IsReady`, `IsPlaying`, `IsPaused`, `Loop` | state |
| `float Time`, `Duration` | seconds |
| `float Volume` (0..1), `bool Muted` | local audio |
| `void LoadUrl(string)`, `PlayUrl(string)`, `Play()`, `Pause()`, `Stop()`, `Seek(float)` | control — exactly what the VRChat `BaseVRCVideoPlayer` API does, including sending video events |
| `Sandbox.Texture Texture` | current frame (null when nothing plays) |
| `event Action<string> OnVideoEvent` | Udon event names below, after they were sent to the scripts |
| `static IReadOnlyList<VrcVideoPlayerComponent> All` | every player in the scene |

Udon video events (sent to every `VrcUdonHost` on the player's GameObject, like VRChat): `_onVideoReady`, `_onVideoStart`, `_onVideoPlay`, `_onVideoPause`, `_onVideoEnd`, `_onVideoLoop`, `_onVideoError` (symbol `onVideoErrorVideoError`, `VRC.SDK3.Components.Video.VideoError`).

URL resolution: `VRC2Sbox.Extensions.Video.VideoUrlResolver` — direct media URLs pass through; for other URLs a configurable resolver endpoint (`ResolverEndpoint`, e.g. a self-hosted yt-dlp proxy returning a direct URL or redirecting to it) is used; without one, `_onVideoError(InvalidURL)` is sent and a warning explains why.

### 9.10 VRChat video players

Extension for the VRChat SDK3 video components (`VRCUnityVideoPlayer`, `VRCAVProVideoPlayer`, `VRCAVProVideoScreen`, `VRCAVProVideoSpeaker`). It implements the §9.9 contract on top of `Sandbox.VideoPlayer`.

**Unity side.** `Editor/Extensions/Video/VideoExporter.cs` (`Key = "video"`). It reads the SDK components through reflection only, so the SDK is not a compile dependency. Components driven by UdonSharp are never claimed. `ctype` is the VRChat full name, because the s&box shims keep the VRChat names.

| Claimed class | world.json `type` | Fields |
|---|---|---|
| `VRC.SDK3.Video.Components.VRCUnityVideoPlayer` | `VRCUnityVideoPlayer` | Common fields: `enabled`, `url` (inspector URL), `autoPlay`, `loop`, `maxResolution`, `enableAutomaticResync`. Also `renderMode` (`"RenderTexture"` or `"MaterialOverride"`), `targetTexture` (RenderTexture asset name or null), `targetTextureSize` (`[w,h]`), `targetRenderer` (§4 ref), `targetMaterialProperty`, `targetSlots` (`[{index, shader}]`: the slots of the target renderer whose material has the property), `aspectRatio` (VideoAspectRatio name), `audioSources` (JSON array of §4 refs) |
| `VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer` | `VRCAVProVideoPlayer` | Common fields + `lowLatency` |
| `VRC.SDK3.Video.Components.AVPro.VRCAVProVideoScreen` | `VRCAVProVideoScreen` | `enabled`, `videoPlayer` (§4 ref), `renderer` (§4 ref to the renderer on the same object), `materialIndex`, `textureProperty`, `useSharedMaterial`, `shader`, `materialPath` (vmat of that slot) |
| `VRC.SDK3.Video.Components.AVPro.VRCAVProVideoSpeaker` | `VRCAVProVideoSpeaker` | `enabled`, `videoPlayer` (§4 ref), `mode` (ChannelMode name), `modeValue` (int), `audioSource` (§4 ref to the AudioSource on the same object) |

`shader` is the shader family the MaterialExporter uses for that material. It is `"poiyomi"` for `vrc2sbox_poiyomi.shader`. Otherwise it is `"lit"` (the `complex.shader` parameter names).

The world section `extensions.video` lists every RenderTexture that an exported material samples, by **RenderTexture asset name**. Light Volumes TV GI uses the same name (§9.5, `renderTexture`). A warning is reported when two RenderTextures share a name.

```jsonc
{ "version": 1, "players": n, "screens": n, "speakers": n,
  "renderTextures": [ { "name": "VideoRT", "size": [w, h], "videoTarget": true,
      "materials": [ { "path": "vrcworld/<w>/materials/screen.vmat", "shader": "lit", "properties": ["_MainTex", "_EmissionMap"] } ] } ] }
```

The MaterialExporter is unchanged. A RenderTexture input is still exported as the white placeholder (`TextureColor`, or `TextureSelfIllumMask` with `F_SELF_ILLUM 1`), and the runtime replaces it.

**s&box side.** The code is in `Code/Extensions/Video/`, namespace `VRC2Sbox.Extensions.Video`. The factories for the four types above are in `VideoFactories.cs`, and `VideoWorldExtension` reads the `"video"` section.

- `VrcVideoPlayerComponent` (§9.9 API, plus `Kind`, `InitialUrl`, `AutoPlay`, `MaximumResolution`, `UseLowLatency`, `EnableAutomaticResync`, `AutomaticResyncInterval`, `ResolvedUrl`, `IsLoading`, `LastError`, `Mixer`, `AudioTap`, `AudioLinkInput`, `static Rolloff`). Each load creates a new `Sandbox.VideoPlayer`. `Present()` runs every frame.
  - **LoadURL** sends `_onVideoReady` and holds the video paused at 0 s. It plays only if `AutoPlay` is on, and then sends `_onVideoStart`.
  - **PlayURL** sends `_onVideoReady`, then `_onVideoStart`.
  - **Play** sends `_onVideoPlay`. It also sends `_onVideoStart` when playback starts from the beginning: after a load, Stop or end.
  - **Pause** sends `_onVideoPause`.
  - **Stop** pauses and rewinds to 0. The video stays loaded (IsReady stays true) and no event is sent. Stop also cancels a load in progress.
  - **SetTime** seeks. Before a load, the value is kept and applied on load. `GetTime` returns the seek target for 0.5 s, because the decoder may lag behind a seek.
  - **End**: `_onVideoEnd`. With `Loop` on, `_onVideoLoop` is sent instead.
  - **Errors** send `_onVideoError` with an int `VideoError`:
    - `InvalidURL`: the URL is not http(s), or it is a web page and no resolver is configured.
    - `AccessDenied`: `Http.IsAllowed` refused the host, so `VideoPlayer.Play` threw.
    - `PlayerError`: the resolver failed, or nothing loaded before `LoadTimeout`, because `Sandbox.VideoPlayer` has no error callback.
  - **Not emulated**: the VRChat rate limit, and the "Allow Untrusted URLs" allowlist.
  - **Event delivery**: events go to every `VrcUdonHost` on the player's GameObject through `host.Run`. An event raised before those hosts ran `_start` (for example AutoPlay) is queued until they have started, and dropped after 15 s.
  - **AutoPlay** also plays `InitialUrl` at start.
  - **`VrcEvents.Params` registration**: the extension adds the video events to `VrcEvents.Params` at runtime, with `_onVideoError` mapped to `onVideoErrorVideoError`.
- **Picture.** Without a video, every target shows `Texture.Black`, like an empty VRChat RenderTexture. The frame reaches each target in one of these ways:
  - **Unity player, "Material Override"**: `Material.Set( "g_t…", texture )` on a copy of each slot listed in `targetSlots`, set as that renderer's override. This matches Unity's `Renderer.material`.
  - **Unity player, "RenderTexture"**: `VrcVideoTextures.Register( targetTexture, texture )`.
  - **AVPro**: `VrcVideoScreenComponent`. It writes to a per-renderer copy, or to the shared `.vmat` resource when `UseSharedMaterial` is on.
  - **Parameter mapping** (`VideoMaterialKeys`). For `lit`: `_MainTex`-like properties go to `g_tColor`, and emission maps go to `g_tSelfIllumMask`. For `poiyomi`: `_MainTex` goes to `g_tColor`, and `_EmissionMap` / `_EmissionMap1` go to `g_tEmission0` / `g_tEmission1`.
  - **Aspect ratio**: not applied. The frame is stretched over the UVs, like `Stretch`.
- **`VrcVideoTextures`** is a public registry that maps RenderTexture names to live textures. Other extensions can use it (ProTV, §9.11).
  - `Register( name, texture, owner )` is cheap when the texture is unchanged.
  - `GetTexture`, `AddMaterialUse`, `AddRendererUse`, and the `OnTextureChanged` event.
  - Registering a texture sets it on the shared materials listed in world.json, and calls `LightVolumeTVGIComponent.RegisterTexture`. It also assigns `Texture` on the TV GI components that read that name.
- **Audio.**
  - **Output**: the video sound plays at the enabled speaker nearest to the camera. A speaker is a `VrcVideoSpeakerComponent` (AVPro) or an entry of `audioSources` (Unity player).
  - **Speaker settings used**: the AudioSource's `Volume` and `Mute` (scripts' volume sliders work), `SpatialBlend` (below 0.5 the sound is 2D), and `MinDistance` / `MaxDistance` (Unity logarithmic rolloff, computed by the extension).
  - **No speaker**: the sound is 2D.
  - **Channel modes** (MonoLeft, MonoRight…) are not applied. The stream plays as authored.
  - **Mixer**: the sound goes to a child of `Mixer.Default` named `VRC2Sbox Video <object>`. Its `DistanceAttenuation` is 0, because the falloff is already in the volume.
  - **Capture**: the `VideoAudioTap` processor on that mixer copies channels 0 and 1 into a ring buffer, through the public `AudioProcessor.ProcessSingleChannel` hook. The audio is not changed. The samples are post-spatialization (panned for the listener) and divided by the applied volume.
  - **AudioLink hookup**: an `AudioLinkComponent` whose `Source` or `RightSource` is one of the player's speakers gets `ExternalInput = VideoAudioLinkInput`. `VideoAudioLinkInput` resamples 44.1 kHz to 48 kHz. Its `AutoSetMediaState` is then driven by the player: `MediaPlaying`, `MediaTime`, `MediaVolume` and `MediaLoop`.
- **URL resolution** (`VideoUrlResolver`, `VrcVideoConfig`, `VrcVideoSettings`).
  - **Classify** sorts URLs into `Invalid`, `Direct`, `Page` and `Unknown`. `Direct` means a media extension (`mp4`, `webm`, `m3u8`, `mkv`, `mov`, `ts`…) or a CDN or manifest pattern. `Page` means a known page host (YouTube, Twitch…).
  - **Normalize** rewrites `rtspt://stream.vrcdn.live/live/KEY` to `https://stream.vrcdn.live/live/KEY.live.ts`.
  - **Direct URLs** are played as-is.
  - **Page and unknown URLs** go through `ResolverEndpoint`. In the endpoint, `{url}` becomes the escaped URL and `{height}` becomes `MaximumResolution`. Without `{url}`, `?url=<escaped>` is appended.
  - **`Redirect` mode** (default): the player opens the endpoint URL itself.
  - **`Text` mode**: `Http.RequestStringAsync` fetches the endpoint. The answer is a bare URL or JSON with `url`.
  - **No resolver configured**: page URLs fail with `InvalidURL`, and unknown URLs are tried directly.
  - **Settings precedence**: `VrcVideoConfig.Override`, then the scene's `VrcVideoSettings`, then the file `vrc2sbox/video.json` (`FileSystem.Data`, then `FileSystem.Mounted`). Example file: `{ "resolverEndpoint": "...", "resolverMode": "redirect|text", "loadTimeout": 30 }`.
  - **Host rules** (`Http.IsAllowed`): hosts that resolve to private or loopback addresses are refused, and so are IP-literal hosts. Exceptions: the editor with `-allowlocalhttp`, and standalone builds. So a resolver on `localhost` only works there.
- **Script shims** (`Code/VRC/SDK3.cs`).
  - `VRC.SDK3.Video.Components.Base.BaseVRCVideoPlayer` is the full API: `LoadURL`, `PlayURL`, `Play`, `Pause`, `Stop`, `SetTime`, `GetTime`, `GetDuration`, `IsPlaying`, `IsReady`, `Loop`, `AutoPlay`, `EnableAutomaticResync`, `AutomaticResyncInterval`, `MaximumResolution`, `UseLowLatency`.
  - `VRCUnityVideoPlayer` and `AVPro.VRCAVProVideoPlayer` derive from it.
  - `AVPro.VRCAVProVideoScreen` exposes `VideoPlayer`, `MaterialIndex`, `TextureProperty` and `UseSharedMaterial`.
  - `AVPro.VRCAVProVideoSpeaker` exposes `VideoPlayer` and `Mode` (`ChannelMode`).
  - `VRC.SDK3.Components.Video.VideoError` has the values Unknown 0, InvalidURL 1, AccessDenied 2, PlayerError 3, RateLimited 4.
  - The components implement `IUnityWrappable`, so `GetComponent<BaseVRCVideoPlayer>()` works.
  - Players exported as `Unsupported` (older exports) become ghosts. Their first call creates a `VrcVideoPlayerComponent` on the object.
- **Udon VM** (`VideoExternProvider`, §9.8).
  - Every member above is registered for `VRCSDK3VideoComponentsBaseBaseVRCVideoPlayer`, `VRCSDK3VideoComponentsVRCUnityVideoPlayer` and `VRCSDK3VideoComponentsAVProVRCAVProVideoPlayer`. Examples: `__PlayURL__VRCSDKBaseVRCUrl__SystemVoid`, `__GetTime__SystemSingle`, `__SetTime__SystemSingle__SystemVoid`, `__get_IsPlaying__SystemBoolean`, `__set_Loop__SystemBoolean__SystemVoid`.
  - The same goes for the Behaviour members `enabled`, `gameObject`, `transform` and `name`.
  - Also registered: the screen and speaker getters (`VRCSDK3VideoComponentsAVProVRCAVProVideoScreen/Speaker`), and `VRCSDK3ComponentsVideoVideoError` `ToString`, `op_Equality`, `op_Inequality`, `Equals` and `GetHashCode`. Enums are ints in the VM.
  - `UdonTypes` knows these 5 component types, `VideoError` and `VRCAVProVideoSpeaker+ChannelMode`.
- **Networking**: none. As in VRChat, scripts sync players. `GetTime` and `SetTime` are exact, so time-based sync scripts work.

### 9.11 ProTV, USharpVideo and the TV control panel

[ProTV](https://protv.dev) (ArchiTechVR, 2.x and 3.x, ISC-based licence) and [USharpVideo](https://github.com/MerlinVR/USharpVideo) (MerlinVR, MIT) are UdonSharp packages, so they are **not claimed**: their scripts are transpiled (§8) or run by the VM and drive the VRChat players of §9.9/§9.10. No ProTV or USharpVideo code is shipped in this repository. Their uGUI/TextMeshPro UI is not rendered in s&box, so every converted TV gets a native control panel instead. Verified: USharpVideo (master), ProTV 2.x (TVManagerV2 + plugins) and ProTV 3.0.0-beta.29 (+ `dev.architech.sdk` 0.22) transpile and compile against the shim with 0 errors.

**Transpiler** (`UdonSharpTranspiler`, generic):

- Support scripts are also taken from `Packages/` (VPM packages): a non-UdonSharp script is transpiled when a selected script references it and all its top-level declarations are enums, static classes (`ATUtility`), or other parts of a **partial** UdonSharp class (ProTV 3 splits `TVManager` over `TVManager*.cs`; UdonSharp 1.x supports partial classes). Package scripts declaring anything in a shim or extension namespace are never taken. The generated partial is still written once, for the file Unity maps to the class.
- `(UdonBehaviour)(Component)x` and `(UdonSharpBehaviour)(Component)x` become `(…)(global::VRC2Sbox.UdonBehaviourCast)x`: an UdonSharpBehaviour is hosted by a `VrcUdonHost` and is not itself an UdonBehaviour, so the conversion goes through the host (`__UdonBehaviour` / `UdonSharpInstance`). ProTV 2 uses it to register plugins.

**Shim additions** (all additive):

| Where | What |
|---|---|
| `Code/Unity/UiExtras.cs` | `RectTransform : Transform` — **every shim GameObject's `transform` is a `RectTransform`**, so `(RectTransform)t`, `GetComponent<RectTransform>()` and `RectTransform[]`→`Transform[]` work; layout members (`sizeDelta`, `rect`, `anchoredPosition`, `SetSizeWithCurrentAnchors`…) are stored only. Its `__UnityTypeNames` keep `UnityEngine.Transform` first (VM `GetType()` now names `UnityEngine.RectTransform`). Also `RectTransformUtility`, `TextAsset`, `ScriptableObject`, `CustomRenderTexture`, `SystemLanguage`, `UI.ColorBlock`, `JetBrains.Annotations` (`PublicAPI`, `NotNull`, `UsedImplicitly`…). |
| `Code/VRC/SDK3Extras.cs` | `VRC.SDK3.Components.VRCUrlInputField` (ghost `InputField` with `GetUrl`/`SetUrl`), `VRCUiShape`, `VRC.SDKBase.VRC_UiShape`, `VRC2Sbox.UdonBehaviourCast`. |
| `Code/VRC/VRCRendering.cs` | `VRCShader` (`PropertyToID`, `SetGlobalFloat/Integer/Vector/Color/Texture/Matrix` → `VrcShaderGlobals`, matrices as `<name>_Row0..3`), `VRCGraphics.Blit`, `VRCRenderTexture.GetTemporary/ReleaseTemporary`, `RenderTextureFormat`, `RenderTextureReadWrite`, `Rendering.TextureDimension`, `RenderSettings` (stored), `RendererExtensions.UpdateGIMaterials`, `DynamicGI`, `UI.GraphicRaycaster`, and **`VRC2Sbox.VrcTextureAliases`**. |
| `Code/Unity/Rendering.cs` | `MaterialPropertyBlock` stores floats/vectors/textures (+ getters and int overloads); `Material.SetMatrix/GetMatrix`, `SetInteger(int)`, `HasTexture(int)`…; `RenderTexture.IsCreated`, `format`, `dimension`, `useMipMap`, `autoGenerateMips`, `antiAliasing`, extra constructors. |
| `Code/Unity/Ghosts.cs` | `Selectable.image/colors/IsActive`, `Graphic.IsActive`, `ScrollRect.content/viewport/verticalScrollbar/horizontalScrollbar`, `Slider.handleRect/fillRect`, `Dropdown`/`TMP_Dropdown.captionText/itemText/template/Show/Hide`; ghost factory entries for `VRCUrlInputField`, `VRCUiShape`, `VRC_UiShape`. |
| `Code/Unity/GameObject.cs`, `Component.cs` | `transform` creates a `RectTransform`; `GetComponentsInChildren(System.Type[, bool])`. |
| `Code/Extensions/ProTV/ArchiTechSdkShim.cs` | `I18nTooltipAttribute` / `I18nInspectorNameAttribute` in the **global** namespace (their sources use `UnityEditor`/reflection and are not transpiled; C# lookup from `VrcConverted.<world>.ArchiTech.*` always reaches the global namespace). |

**Texture aliases.** Scripts cannot blit in s&box. `VRCGraphics.Blit(src, dst, …)` records that `dst` now shows `src` (`VrcTextureAliases.Resolve(t)` = override ?? last blit source ?? `t.Native`; blit materials/shader passes are not applied). `SetOverride(dst, texture)` lets native code force what a RenderTexture shows; `OnChanged(dst, texture)` is raised on every change. `VRCShader.SetGlobalTexture` resolves aliases.

**ProTV 3 picture bridge** (`TvControlSystem`, every frame at `Stage.FinishUpdate` 950): for each TVManager, while it plays or is paused, the frame of its active VPManager's player (`activeManager.videoPlayer` → `VrcVideoPlayerComponent.Texture`) overrides `customTexture` and `_internalTexture`; `_Udon_VideoTex` is set when `enableGSV`. Otherwise ProTV's own (aliased) blits show its standby / loading / error textures. Every named RenderTexture whose alias changes is forwarded to `VrcVideoTextures.Register(name, texture)` (§9.10), so the materials sampling ProTV's output texture show the video. USharpVideo and ProTV 2 render through the players' own outputs (§9.10).

**Unity side** — `Editor/Extensions/ProTV/TvControlsExporter.cs` (`Key = "tvControls"`, claims nothing, names/reflection only). It observes `Claim()` calls to collect controllers (UdonSharp class `TVManager` in a `*ProTV*` namespace, `TVManagerV2`, `USharpVideoPlayer`; backing UdonBehaviour or proxy) and bare `VRCUnityVideoPlayer` / `VRCAVProVideoPlayer` outside those prefabs. Screens: renderers under the TV root (the controller object, or its parent when the controller holds no renderer) that sample a RenderTexture, use a shader whose name contains `video`/`protv`/`screen`, or carry `VRCAVProVideoScreen` / `VideoScreenHandler`; plus every scene renderer sampling ProTV's `customTexture`. Bare players: renderers sampling `targetTexture`, `targetMaterialRenderer`, and the `VRCAVProVideoScreen`s pointing at them.

```jsonc
"extensions": { "tvControls": { "version": 1, "tvs": [
  { "controller": objId, "kind": "ProTV3|ProTV2|USharpVideo|VideoPlayer", "screens": [objId, …] } ] } }
```

**s&box side** — `Code/Extensions/ProTV/` (namespace `VRC2Sbox.Extensions.Video.UI`):

- `TvRegistry` + `TvControlsWorldExtension` (`Key = "tvControls"`): screen → controller map. Without the section (older exports) a looked-at object is a screen when a known controller or a `VrcVideoPlayerComponent` is in its own subtree (depth 2) or in the subtree (depth 4) of one of its two closest ancestors whose name looks like a screen (`screen`, `video`, `tv`, `display`, `monitor`, `player`); a raw player inside a ProTV/USharpVideo prefab resolves to that controller.
- `TvControlSystem` (GameObjectSystem): when nothing else is interactable under the crosshair (`VrcHudState.Prompt` empty, nothing held, not seated) and a screen is within `MaxDistance` (12 m), the HUD shows "TV controls" and `use` (E) opens the panel. While open, the `PlayerController` input and the `VrcInteractor` are disabled and the mouse is free; the close button or a click outside closes it. `TvControlSystem.Enabled = false` turns the feature off.
- `TvControlPanel.razor` (+ `.razor.scss`, `.razor.cs`) on a `ScreenPanel` (ZIndex 200) renders `TvPanelModel`: title / URL / status, URL box (Enter or "Play"), "Queue" (ProTV 3 queue plugin), seek bar with time (`m:ss / m:ss`, LIVE for streams), play/pause, stop, skip, loop, resync, lock/unlock, mute + volume, and the playlist / queue lists (click a playlist entry to play it, delete queue entries). Seek and volume drags are rate-limited (0.35 s / 0.15 s).
- Back-ends (`TvBackend`), all through the `VrcUdonHost` (`GetProgramVariable` / `SetProgramVariable` / `Run`) so the package's own ownership, sync and authorization logic runs; methods with parameters are called on transpiled classes with `TypeLibrary` (`UdonMethods.TryInvoke`; not available for VM programs, which use the fallbacks below):

| Back-end | State read | Actions |
|---|---|---|
| `ProTv3Backend` (`TVManager`) | `state` (TVPlayState), `currentTime`, `endTime`/`videoDuration`, `isLive`, `loading`, `errorState`, `url`, `title`, `volume`, `mute`, `loop`, `locked`; `_IsAuthorized()` / `_IsSuperAuthorized()` (fallback: unlocked or master) | `IN_MAINURL`/`IN_ALTURL`/`IN_TITLE` + `_ChangeMedia`, `_Play`, `_Pause`, `_Stop`, `_Skip`, `_ReSync`, `IN_SEEK` + `_ChangeSeekTime` (takes ownership of the TV and its `syncData` first, as ProTV requires the owner), `IN_VOLUME` + `_ChangeVolume`, `_Mute`/`_UnMute`, `_LoopStart`/`_LoopStop`, `_Lock`/`_UnLock`. Plugins whose `tv` field is this TV: `Playlist` (`mainUrls`, `titles`; `IN_INDEX` + `SwitchEntry`), `Queue` (`mainUrls`, `titles`, `addedBy`, `currentQueueLength`; `IN_MAINURL`/`IN_TITLE` + `_AddEntry`, `IN_INDEX` + `_RemoveEntry`). |
| `ProTv2Backend` (`TVManagerV2`) | `state` (-1..2), `currentTime`, `endTime`, `isLive`, `loading`, `url`, `volume`, `mute`, `loop`, `locked`; `_CanTakeControl()` | `IN_URL`/`IN_ALT` + `_ChangeMedia`, `_Play`, `_Pause`, `_Stop`, `_Skip`, `_ReSync`, `IN_SEEK` + `_ChangeSeekTime`, `IN_VOLUME` + `_ChangeVolume`, `_Mute`/`_UnMute`, `_Lock`/`_UnLock`; `Playlist` plugin entries (`urls`, `titles`) are played through the TV. |
| `USharpVideoBackend` (`USharpVideoPlayer`) | `_syncedURL`, `_isMasterOnly`, `_loadingVideo`, `_locallyPaused`, `_loopVideo`, `playlist`, active player (`_videoPlayerManager.unityVideoPlayer/avProPlayer`); `CanControlVideoPlayer()`, `IsPrivilegedUser(local)`, `GetVolume()`, `IsMuted()` | `PlayVideo(VRCUrl)` (VM fallback: a `VideoControlHandler`'s `urlField.SetUrl` + `OnURLInput`), `TakeOwnership` then `SetPaused`, `StopVideo`, `SeekTo(progress)`, `SetLooping`, `PlayNextVideoFromPlaylist`, `ForceSyncVideo`, `SetVolume`, `SetMuted`, `SetLocked`. |
| `RawPlayerBackend` | `VrcVideoPlayerComponent` (§9.9) | `PlayUrl`, `Play`, `Pause`, `Stop`, `Seek`, `Volume`, `Muted`, `Loop` — local only (like a script calling the player; nothing is synced). |

Locking: actions that change the media are refused by the panel (message) when the back-end says the local player cannot control the TV, and the TV's own checks still apply (master-locked ProTV / USharpVideo).

**Limits.** ProTV's blit shader effects (gamma zone / aspect / 3D / brightness / custom material targets with `_VideoData` matrices) and pixel extraction are not reproduced; skybox swapping (`RenderSettings.skybox`) is stored only; the in-world uGUI controls of the packages stay invisible (the panel replaces them); ProTV 2 has no loop toggle and its queue plugin is not listed; USharpVideo's AVPro-mode screen copy (`VideoScreenHandler` reading the AVPro material) relies on the players' outputs (§9.10); methods with parameters and authorization queries need the transpiled UdonSharp path (VM programs fall back to the rules above).
