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
