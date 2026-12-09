# Blockbench BBModel Importer

Imports [Blockbench](https://www.blockbench.net) `.bbmodel` files natively in the Unity Editor â€” the same workflow Unity gives `.blend` files. Drop a `.bbmodel` into `Assets/` and it imports as a model prefab with a skinned mesh, materials, textures, a Generic avatar, and animation clips. Saving the file in Blockbench re-imports automatically; double-clicking the asset opens it in Blockbench.

## What you get

- **GameObject root** (main asset) with an `Animator` + Generic `Avatar`.
- **Blender-style hierarchy**: Blockbench groups become empty GameObjects directly under the model root (no extra Root node); every cube/mesh element becomes its own GameObject (pivot at its Blockbench origin + rotation) with `MeshFilter` + `MeshRenderer`. Locators/null objects are empty transforms.
- **Meshes**: one `Mesh` sub-asset per element (`mesh_<uuid>`), vertices in element-local space, flat normals, one submesh per texture the element uses. Elements with no drawable faces stay empty GameObjects.
- **Textures**: embedded (`source` data URI) or file-referenced, Point filtered, clamp, uncompressed RGBA32.
- **Materials**: one URP Lit (Standard fallback) alpha-clipped material per texture, shared by all elements; faces with `texture: null` use the shared `BBModel_Default` material. Remappable in the importer inspector, with an **Extract Materials...** button.
- **Animations**: one `AnimationClip` per `animations[]` entry, baked by sampling at the configured rate. Supports linear, step, catmull-rom and bezier interpolation; `loop` maps to `loopTime`.
- **Per-clip settings** (Animation tab): include/exclude, rename, loop time/pose, cycle offset, loop-blend and keep-original flags, and custom AnimationEvents.
- **Effect events**: Blockbench `effects` keyframes (sound / particle / timeline) optionally become `AnimationEvent`s that call `OnBlockbenchSound/Particle/Timeline(string)` on the generated `BlockbenchAnimationEvents` component.
- **Animator Controller**: an `AnimatorController` sub-asset is generated automatically (one state per included clip, configurable default state), remappable/extractable like materials.
- **Previews**: a model/animation preview in the importer inspector, and a scene-view scrubbing window (**Window > Animation > Blockbench Animation Preview**).

## Settings (importer inspector)

| Setting | Default | Meaning |
|---|---|---|
| Pixels Per Unit | 16 | Blockbench px per Unity meter |
| Filter Mode | Point | Texture filtering |
| Alpha Cutoff | 0.5 | `_Cutoff` on generated materials |
| Import Animations | on | Bake `animations[]` into clips |
| Sample Rate | 60 | Bake samples per second |
| Root Motion Node | none | Bone passed to `AvatarBuilder.BuildGenericAvatar` |
| Import Effect Events | off | Turn effect keyframes into AnimationEvents |
| Generate Animator Controller | on | Auto-generate a controller sub-asset |
| Default Clip | first | Controller default state (clip uuid) |

## Double-click to edit

Set the Blockbench executable under **Edit > Preferences > BBModel Importer**. Defaults:
`%LOCALAPPDATA%\Programs\Blockbench\Blockbench.exe` (Windows), `/Applications/Blockbench.app` (macOS), `blockbench` (Linux). Falls back to the OS default handler.

## Format support

- Root motion node can be any group/locator transform name.
- `meta.format_version` **>= 5.0**: groups read from top-level `groups[]`, hierarchy from `outliner` uuid nodes.
- **< 5.0**: groups read inline from `outliner` objects; keyframe position X and rotation X/Y are sign-inverted exactly as Blockbench does when loading old files.
- Unknown newer versions: attempted with a warning.

Elements: `cube` (per-face or box UV, rotation, inflate, mirror_uv), `mesh` (tris/quads), `locator`/`null_object` (empty transforms). Elements with `export: false` are skipped. Other types (`texture_mesh`, splines, ...) are skipped with a warning.

## Limitations

- Molang expressions in keyframes are not evaluated; non-constant expressions import as 0 with a warning.
- Animated textures (`frame_time`) import as a static strip with a warning.
- Element-level animators (mesh/bone-bound elements) are ignored â€” only group and locator/null-object animators produce curves.
- No IK, state-machine behaviour, vertex colors, smooth shading, or Bedrock-specific features.
- Effect events invoke methods on `BlockbenchAnimationEvents` (root); sounds are not played and particles are not spawned automatically — subscribe to the component's UnityEvents/static events to handle them.
- The generated AnimatorController has no transitions or parameters; extract it for real gameplay use.

## Coordinate mapping

Blockbench is right-handed/Y-up in pixels; Unity is left-handed/Y-up in meters. Positions map `(-x, y, z) / pixelsPerUnit`, triangle winding is reversed, and Euler rotations (three.js `ZYX` order, X first) become `AngleAxis(-z, fwd) * AngleAxis(-y, up) * AngleAxis(x, right)`.
