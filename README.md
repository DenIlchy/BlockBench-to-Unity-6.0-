# Blockbench to Unity 6 — BBModel Importer

Use [Blockbench](https://www.blockbench.net) `.bbmodel` files **directly** in Unity, the same way Unity handles `.blend` files.

No exporting, no FBX/glTF round-trip: drop a `.bbmodel` into your project and it imports as a ready-to-use model prefab with meshes, textures, materials and animations. Save in Blockbench and Unity reimports automatically. Double-click the asset in Unity and it opens in Blockbench.

## Features

- **Native `.bbmodel` import** via a `ScriptedImporter`. No external tools needed.
- **Blender-style hierarchy**: Blockbench groups become empty GameObjects, and every cube/mesh becomes its own GameObject with a `MeshFilter` + `MeshRenderer`, pivoted at its Blockbench origin.
- **Cubes and free meshes**: per-face and box UV, rotation, inflate, mirrored UVs, tris/quads. Locators and null objects become empty transforms.
- **Textures and materials**: embedded or file-referenced textures (pixel-perfect Point filtering), URP Lit alpha-clipped materials (Standard fallback). Remap to your own materials or **Extract Materials...** like an FBX.
- **Animations**: every Blockbench animation becomes an `AnimationClip` (linear, step, catmull-rom, bezier; loop/once/hold), with a Generic `Avatar` and an auto-generated `AnimatorController`.
- **FBX-style Animation tab**: per-clip include/rename, loop time/pose, cycle offset, root motion node, custom AnimationEvents. Blockbench sound/particle/timeline keyframes can optionally become events.
- **Animation previews**: animated preview in the importer inspector, plus a scene-view scrubbing window (**Window > Animation > Blockbench Animation Preview**) that works without entering Play mode.
- **Blockbench 4.x and 5.x files** (`format_version` < 5.0 and >= 5.0).

## Requirements

- Unity **6000.0** or newer (developed on 6000.3).
- Universal Render Pipeline recommended. Built-in pipeline falls back to the Standard shader.
- `com.unity.nuget.newtonsoft-json` (installed automatically as a dependency).

## Installation

### Option A — Package Manager (git URL)

1. In Unity open **Window > Package Manager**.
2. Click **+ > Install package from git URL...**
3. Paste:

```
https://github.com/DenIlchy/BlockBench-to-Unity-6.0-.git?path=/Packages/com.denid.bbmodel-importer#v0.3.0
```

Drop `#v0.3.0` to always track the latest `main` (not recommended for production).

### Option B — manifest.json

Add this line to `Packages/manifest.json` in your project:

```json
"com.denid.bbmodel-importer": "https://github.com/DenIlchy/BlockBench-to-Unity-6.0-.git?path=/Packages/com.denid.bbmodel-importer#v0.3.0"
```

### Option C — copy the folder

Copy `Packages/com.denid.bbmodel-importer` from this repo into your project's `Packages/` folder.

## Quick start

1. Drag a `.bbmodel` file into your `Assets/` folder.
2. Drag the imported asset into a scene. It already has an `Animator` with all clips.
3. Select the asset to tweak import settings in the inspector (**Model / Materials / Animation** tabs) and preview animations.
4. Double-click the asset to edit it in Blockbench. Saving reimports it in Unity.

Set the Blockbench executable path under **Edit > Preferences > BBModel Importer** if it isn't installed in the default location.

## Import settings

| Setting | Default | Meaning |
|---|---|---|
| Pixels Per Unit | 16 | Blockbench pixels per Unity meter |
| Filter Mode | Point | Texture filtering |
| Alpha Cutoff | 0.5 | Alpha clip threshold on generated materials |
| Import Animations | on | Bake Blockbench animations into clips |
| Sample Rate | 60 | Animation bake samples per second |
| Root Motion Node | none | Group used as the avatar root-motion node |
| Import Effect Events | off | Turn sound/particle/timeline keyframes into AnimationEvents |
| Generate Animator Controller | on | Auto-generate a controller with one state per clip |

See the [package README](Packages/com.denid.bbmodel-importer/README.md) for full details on format support and coordinate mapping.

## Limitations

- Molang expressions in keyframes are not evaluated (non-constant values import as 0, with a warning).
- Animated textures import as a static strip.
- Animation controllers from Blockbench, IK and Bedrock-specific features are not imported.
- The generated AnimatorController has no transitions or parameters. Extract it to build your own state machine.

## Repository layout

```
Packages/com.denid.bbmodel-importer/   the package (Editor, Runtime, Tests)
Assets/                                 Unity 6 test project content
```

Open the repo folder as a Unity project to develop or run the tests (**Window > General > Test Runner > EditMode**).

## Contributing

Issues and pull requests are welcome. Please include a small `.bbmodel` that reproduces the problem when reporting import bugs.

## License

[MIT](LICENSE). Blockbench is a separate project by JannisX11 and is not affiliated with this package.
