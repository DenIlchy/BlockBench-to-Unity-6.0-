using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor.Animations;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Denid.BBModel
{
    [Serializable]
    public class BBClipEvent
    {
        public float time;
        public string functionName = "";
        public string stringParameter = "";
        public float floatParameter;
        public int intParameter;
    }

    [Serializable]
    public class BBClipSettings
    {
        public string uuid;
        public string sourceName; // match by uuid, fall back to sourceName
        public bool include = true;
        public string name;       // empty = use the Blockbench animation name
        public bool loopTime;
        public bool loopPose;
        public float cycleOffset;
        public bool loopBlendOrientation, loopBlendPositionY, loopBlendPositionXZ;
        public bool keepOriginalOrientation, keepOriginalPositionY = true, keepOriginalPositionXZ;
        public List<BBClipEvent> events = new List<BBClipEvent>();
    }

    [ScriptedImporter(4, "bbmodel")]
    public class BBModelImporter : ScriptedImporter
    {
        public const string DefaultMaterialName = "BBModel_Default";

        [Tooltip("Blockbench pixels per Unity meter")]
        public float pixelsPerUnit = 16f;
        public bool importAnimations = true;
        [Tooltip("Samples per second used to bake animation clips")]
        public float sampleRate = 60f;
        [Range(0f, 1f)] public float alphaCutoff = 0.5f;
        public FilterMode filterMode = FilterMode.Point;

        [Tooltip("Per-animation overrides; entries are added when a clip is edited in the inspector")]
        public List<BBClipSettings> clipSettings = new List<BBClipSettings>();
        [Tooltip("Bone used as the avatar root-motion node; empty = none")]
        public string rootMotionNode = "";
        [Tooltip("Import Blockbench effect keyframes (sound/particle/timeline) as AnimationEvents")]
        public bool importEffectEvents = false;
        public bool generateAnimatorController = true;
        [Tooltip("Clip uuid to use as the controller default state; empty = first included clip")]
        public string defaultClip = "";

        // Settings resolution: explicit entry matched by uuid (else name),
        // otherwise defaults derived from the file.
        public BBClipSettings ResolveClipSettings(BBAnimation anim)
        {
            BBClipSettings s = null;
            if (clipSettings != null)
            {
                s = clipSettings.FirstOrDefault(c => c != null && c.uuid == anim.uuid)
                    ?? clipSettings.FirstOrDefault(c => c != null && !string.IsNullOrEmpty(c.sourceName)
                        && c.sourceName == anim.name);
            }
            if (s != null) return s;
            return DefaultClipSettings(anim);
        }

        public static BBClipSettings DefaultClipSettings(BBAnimation anim)
        {
            return new BBClipSettings
            {
                uuid = anim.uuid,
                sourceName = anim.name,
                include = true,
                name = "",
                loopTime = anim.loop == "loop",
            };
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            BBModelFile model;
            try
            {
                model = BBModelParser.Load(File.ReadAllText(ctx.assetPath), msg => ctx.LogImportWarning(msg));
            }
            catch (System.Exception e)
            {
                ctx.LogImportError($"[BBModel] Failed to parse {ctx.assetPath}: {e.Message}");
                return;
            }

            string assetDir = Path.GetDirectoryName(ctx.assetPath)?.Replace('\\', '/') ?? "";
            string fileName = Path.GetFileNameWithoutExtension(ctx.assetPath);

            // --- GameObject tree: groups/elements as direct children ---
            var root = new GameObject(fileName);

            var skeleton = new SkeletonBuilder(pixelsPerUnit, ctx);
            skeleton.Build(root.transform, model);

            // --- Textures + materials ---
            var texAssets = new Dictionary<int, Texture2D>();
            foreach (var tex in model.textures)
            {
                var t = TextureBuilder.BuildTexture(tex, assetDir, ctx, filterMode, model.resolution);
                texAssets[tex.index] = t;
                ctx.AddObjectToAsset("tex_" + (tex.uuid ?? tex.index.ToString()), t);
            }

            // Materials are created lazily per texture index (shared by all
            // renderers), plus a shared untextured default for faces with
            // texture:null.
            var matByTex = new Dictionary<int, Material>();
            Material MaterialForTexture(int texIdx)
            {
                if (matByTex.TryGetValue(texIdx, out var cached)) return cached;
                var tex = texIdx >= 0 && texIdx < model.textures.Count
                    ? model.textures[texIdx] : null;
                texAssets.TryGetValue(texIdx, out var tex2d);
                string matName = MaterialBuilder.MaterialNameForTexture(
                    tex ?? new BBTexture { index = texIdx, name = "missing" });

                var remapped = MaterialBuilder.GetRemappedMaterial(this, matName);
                if (remapped != null) { matByTex[texIdx] = remapped; return remapped; }

                var mat = MaterialBuilder.BuildMaterial(
                    tex ?? new BBTexture { index = texIdx, name = "missing" }, tex2d, alphaCutoff);
                ctx.AddObjectToAsset("mat_" + (tex?.uuid ?? matName), mat);
                matByTex[texIdx] = mat;
                return mat;
            }

            Material defaultMaterial = null;
            Material DefaultMaterial()
            {
                if (defaultMaterial != null) return defaultMaterial;
                var remapped = MaterialBuilder.GetRemappedMaterial(this, DefaultMaterialName);
                if (remapped != null) { defaultMaterial = remapped; return remapped; }
                defaultMaterial = MaterialBuilder.BuildDefault(alphaCutoff);
                defaultMaterial.name = DefaultMaterialName;
                ctx.AddObjectToAsset("mat_" + DefaultMaterialName, defaultMaterial);
                return defaultMaterial;
            }

            // --- One mesh sub-asset + MeshFilter/MeshRenderer per element ---
            foreach (var kv in skeleton.elementObjects)
            {
                var el = kv.Key;
                var go = kv.Value.gameObject;
                Mesh mesh = MeshBuilder.BuildElementMesh(el, model, pixelsPerUnit,
                    out List<int> texIndices);
                if (mesh.vertexCount == 0)
                {
                    DestroyImmediate(mesh);
                    continue; // element has no drawable faces: keep the GO empty
                }
                mesh.name = go.name;
                ctx.AddObjectToAsset("mesh_" + (el.uuid ?? go.name), mesh);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                var mats = new Material[texIndices.Count];
                for (int i = 0; i < texIndices.Count; i++)
                    mats[i] = texIndices[i] == MeshBuilder.DefaultMaterialSlot
                        ? DefaultMaterial() : MaterialForTexture(texIndices[i]);
                renderer.sharedMaterials = mats;
            }

            // --- Animations (bake before the avatar so the controller exists) ---
            var baked = new List<AnimationBuilder.BakedClip>();
            int effectEventCount = 0;
            if (importAnimations && model.animations.Count > 0)
            {
                foreach (var anim in model.animations)
                {
                    var clipSet = ResolveClipSettings(anim);
                    if (!clipSet.include) continue;
                    var b = AnimationBuilder.Bake(anim, model, skeleton.nodeTransforms,
                        root.transform, pixelsPerUnit, sampleRate, fileName, ctx,
                        clipSet, importEffectEvents);
                    ctx.AddObjectToAsset("clip_" + (b.uuid ?? b.clip.name), b.clip);
                    effectEventCount += b.effectEventCount;
                    baked.Add(b);
                }
            }
            if (effectEventCount > 0)
                root.AddComponent<BlockbenchAnimationEvents>();

            // --- Avatar + Animator ---
            var animator = root.AddComponent<Animator>();
            if (!string.IsNullOrEmpty(rootMotionNode)
                && !skeleton.nodeTransforms.Values.Any(bn => bn.name == rootMotionNode))
            {
                ctx.LogImportWarning($"[BBModel] Root motion node '{rootMotionNode}' does not match any bone; using no root motion node.");
            }
            Avatar avatar = AvatarBuilder.BuildGenericAvatar(root, rootMotionNode ?? "");
            avatar.name = fileName + "_Avatar";
            ctx.AddObjectToAsset("Avatar", avatar);
            animator.avatar = avatar;

            // --- Animator controller ---
            var remap = GetExternalObjectMap();
            var controllerId = new SourceAssetIdentifier(typeof(RuntimeAnimatorController), "Controller");
            if (remap.TryGetValue(controllerId, out var extObj) && extObj is RuntimeAnimatorController extController)
            {
                animator.runtimeAnimatorController = extController;
            }
            else if (generateAnimatorController && baked.Count > 0)
            {
                var controller = new AnimatorController { name = fileName + "_Controller" };
                controller.AddLayer("Base Layer");
                ctx.AddObjectToAsset("controller", controller);

                var sm = controller.layers[0].stateMachine;
                ctx.AddObjectToAsset("controller_sm", sm);

                AnimatorState defaultState = null;
                AnimatorState firstState = null;
                var usedNames = new HashSet<string>();
                foreach (var b in baked)
                {
                    string stateName = b.clip.name;
                    int suffix = 1;
                    while (!usedNames.Add(stateName)) stateName = b.clip.name + "_" + suffix++;
                    var state = new AnimatorState
                    {
                        name = stateName,
                        motion = b.clip,
                        hideFlags = HideFlags.HideInHierarchy,
                    };
                    sm.AddState(state, Vector3.zero);
                    ctx.AddObjectToAsset("state_" + (b.uuid ?? stateName), state);
                    if (firstState == null) firstState = state;
                    if (!string.IsNullOrEmpty(defaultClip) && defaultClip == b.uuid)
                        defaultState = state;
                }
                sm.defaultState = defaultState ?? firstState;
                animator.runtimeAnimatorController = controller;
            }

            ctx.AddObjectToAsset("Root", root);
            ctx.SetMainObject(root);
        }
    }
}
