# Changelog

## [0.1.0] - 2026-12-09
### Added
- ScriptedImporter for `.bbmodel` files (format_version < 5.0 and >= 5.0).
- Skinned mesh generation from cubes and free meshes with per-texture submeshes.
- Embedded/path texture decoding, URP Lit alpha-clipped materials with remap and "Extract Materials" support.
- Animation baking (linear, step, catmull-rom, bezier; loop/once/hold).
- Generic avatar generation, double-click-to-open-in-Blockbench, preferences page.

## [0.2.0] - 2026-12-09
### Added
- Per-clip import settings (include, rename, loop, cycle offset, loop-blend/keep-original flags) and custom AnimationEvents, editable in a new tabbed inspector (Model / Materials / Animation).
- Blockbench `effects` animator keyframes (sound/particle/timeline) optionally imported as AnimationEvents calling `OnBlockbenchSound`/`OnBlockbenchParticle`/`OnBlockbenchTimeline` on the new `BlockbenchAnimationEvents` runtime component.
- Auto-generated `AnimatorController` sub-asset (one state per included clip, configurable default state) with remap and "Extract Animator Controller" support.
- Importer inspector preview: model orbit/zoom rendering with clip sampling, transport controls, and time slider.
- `Window > Animation > Blockbench Animation Preview` scene-view scrubbing window (AnimationMode-based, does not dirty the scene).
- Root motion node setting.
### Changed
- ScriptedImporter version bumped to 2 (reimports on update).

## [0.3.0] - 2026-12-09
### Changed (breaking)
- Blender-style hierarchy replaces the single skinned mesh: groups become empty GameObjects directly under the model root, every cube/mesh element becomes its own GameObject (pivot at its Blockbench origin + rotation) with `MeshFilter` + `MeshRenderer` and its own `mesh_<uuid>` sub-asset.
- Removed the `SkinnedMeshRenderer`, the `Mesh` sub-asset, the `Root` bone and the `rootBoneName` setting; animation curve paths no longer start with `Root/`.
### Added
- Shared `BBModel_Default` material for free-mesh faces without a texture (remappable).
### Fixed
- Inspector preview now renders and plays animations (it was showing the static prefab preview).
- Preview clip popup works on every inspector tab.
- Animated-texture warning only fires for real multi-frame textures (Blockbench writes `frame_time: 1` on every texture).
- Inspector preview and scene preview window no longer slow the Editor down (cached asset lookups, repaint throttled to ~60 Hz, render only on repaint).
- ScriptedImporter version bumped to 4 so existing assets reimport.
