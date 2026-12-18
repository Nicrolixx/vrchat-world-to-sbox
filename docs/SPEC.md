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
