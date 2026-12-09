using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Denid.BBModel.Tests
{
    public class AnimationBuilderTests
    {
        GameObject root;
        BBModelFile model;
        Dictionary<string, Transform> nodes;

        [SetUp]
        public void Setup()
        {
            string path = Path.Combine(Application.dataPath, "..", "Packages",
                "com.denid.bbmodel-importer", "Tests", "Editor", "Fixtures", "animated_v5.bbmodel");
            model = BBModelParser.Load(File.ReadAllText(path));
            root = new GameObject("anim_root");
            var skel = new SkeletonBuilder(16);
            skel.Build(root.transform, model);
            nodes = skel.nodeTransforms;
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) Object.DestroyImmediate(root);
        }

        const string TmpClipPath = "Assets/__bbmodel_test_clip.anim";

        AnimationClip BakeClip(string animName)
        {
            var anim = model.animations.First(a => a.name == animName);
            var baked = AnimationBuilder.Bake(anim, model, nodes, root.transform, 16, 60, "test");
            // Persist so editor-curve APIs (GetEditorCurve) can read the curves.
            AssetDatabase.DeleteAsset(TmpClipPath);
            AssetDatabase.CreateAsset(baked.clip, TmpClipPath);
            return AssetDatabase.LoadAssetAtPath<AnimationClip>(TmpClipPath);
        }

        [TearDown]
        public void CleanTmp() => AssetDatabase.DeleteAsset(TmpClipPath);

        static AnimationCurve GetCurve(AnimationClip clip, string prop)
        {
            foreach (var b in AnimationUtility.GetCurveBindings(clip))
                if (b.propertyName == prop) return AnimationUtility.GetEditorCurve(clip, b);
            return null;
        }

        [Test]
        public void LinearClipLengthLoopAndValues()
        {
            var clip = BakeClip("move");
            Assert.AreEqual(1f, clip.length, 1e-4f);
            Assert.IsTrue(AnimationUtility.GetAnimationClipSettings(clip).loopTime);

            var cx = GetCurve(clip, "localPosition.x");
            Assert.NotNull(cx);
            // bb position keyframes are offsets in px; unity x = -x/16
            Assert.AreEqual(0f, cx.Evaluate(0f), 1e-3f);
            Assert.AreEqual(-0.5f, cx.Evaluate(0.5f), 1e-3f);
            Assert.AreEqual(-1f, cx.Evaluate(1f), 1e-3f);
        }

        [Test]
        public void StepRotationHoldsThenArrives()
        {
            var clip = BakeClip("stepped");
            Assert.IsFalse(AnimationUtility.GetAnimationClipSettings(clip).loopTime);
            var cx = GetCurve(clip, "localRotation.x");
            var cw = GetCurve(clip, "localRotation.w");
            Assert.NotNull(cx); Assert.NotNull(cw);
            Quaternion AtFull(float t) => new Quaternion(
                cx.Evaluate(t), GetCurve(clip, "localRotation.y").Evaluate(t),
                GetCurve(clip, "localRotation.z").Evaluate(t), cw.Evaluate(t));

            Quaternion before = AtFull(0.25f);
            Assert.Less(Quaternion.Angle(before, Quaternion.identity), 2f, "t=0.25 should be rest");
            Quaternion after = AtFull(0.75f);
            var e = after.eulerAngles;
            Assert.AreEqual(90f, e.x, 2f, "t=0.75 should be x=90");
        }

        [Test]
        public void CatmullRomHitsKeysAndSmoothsBetween()
        {
            var clip = BakeClip("smooth");
            var cx = GetCurve(clip, "localPosition.x");
            Assert.AreEqual(0f, cx.Evaluate(0f), 1e-3f);
            Assert.AreEqual(-0.5f, cx.Evaluate(0.5f), 1e-3f); // keyframe value 8px
            Assert.AreEqual(-1f, cx.Evaluate(1f), 1e-3f);
            // midway between keys: catmull-rom with 3 even points gives 3.5px -> -0.21875
            Assert.AreEqual(-0.21875f, cx.Evaluate(0.25f), 1e-3f);
        }

        [Test]
        public void BezierHitsKeysAndEases()
        {
            var clip = BakeClip("eased");
            Assert.IsFalse(AnimationUtility.GetAnimationClipSettings(clip).loopTime);
            var cx = GetCurve(clip, "localPosition.x");
            Assert.AreEqual(0f, cx.Evaluate(0f), 1e-3f);
            Assert.AreEqual(-1f, cx.Evaluate(1f), 1e-3f);
            // symmetric bezier handles => midpoint is exactly halfway
            Assert.AreEqual(-0.5f, cx.Evaluate(0.5f), 5e-3f);
            // eased: quarter-point should be above linear for an ease-out-ish curve
            Assert.Greater(cx.Evaluate(0.25f), -0.4f);
        }

        [Test]
        public void CurvePathsHaveNoRootPrefixAndResolve()
        {
            var clip = BakeClip("move");
            var bindings = AnimationUtility.GetCurveBindings(clip);
            Assert.Greater(bindings.Length, 0);
            foreach (var b in bindings)
            {
                Assert.IsFalse(b.path.StartsWith("Root"), $"path {b.path} should not have a Root prefix");
                Assert.NotNull(root.transform.Find(b.path),
                    $"curve path '{b.path}' must resolve to a real transform");
            }
            // Sampling moves the group and its child element GameObject.
            var g1 = root.transform.Find("g1");
            var element = g1.Find("c1");
            Assert.NotNull(element);
            clip.SampleAnimation(root, 0.5f);
            Assert.Greater(Mathf.Abs(element.position.x - 0f), 0.2f);
        }

        [Test]
        public void Pre5KeyframeConversion()
        {
            // format <5: position.x and rotation x/y are inverted on load.
            string json = @"{""meta"":{""format_version"":""4.9""},
                ""elements"":[], ""outliner"":[], ""groups"":[],
                ""animations"":[{""name"":""a"",""loop"":""once"",""length"":1,
                ""animators"":{""g"":{""keyframes"":[
                    {""channel"":""position"",""time"":0,""data_points"":[{""x"":4,""y"":2,""z"":3}]},
                    {""channel"":""rotation"",""time"":0,""data_points"":[{""x"":10,""y"":20,""z"":30}]}
                ]}}}]}";
            var m = BBModelParser.Load(json);
            var chans = m.animations[0].animators["g"];
            var pk = chans["position"][0];
            Assert.AreEqual(-4f, pk.dataPoints[0].x);
            Assert.AreEqual(2f, pk.dataPoints[0].y);
            Assert.AreEqual(3f, pk.dataPoints[0].z);
            var rk = chans["rotation"][0];
            Assert.AreEqual(-10f, rk.dataPoints[0].x);
            Assert.AreEqual(-20f, rk.dataPoints[0].y);
            Assert.AreEqual(30f, rk.dataPoints[0].z);
        }
    }

    public class ImportTests
    {
        // AssetDatabase paths (used directly by the import test).
        const string FixtureDir = "Packages/com.denid.bbmodel-importer/Tests/Editor/Fixtures/";

        [Test]
        public void ImportProducesMeshMaterialsClipsAndAnimator()
        {
            string path = FixtureDir + "animated_v5.bbmodel";
            var root = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
            Assert.NotNull(root, "main asset should be the root GameObject");

            var animator = root.GetComponent<Animator>();
            Assert.NotNull(animator);
            Assert.NotNull(animator.avatar);
            Assert.IsTrue(animator.avatar.isValid, "avatar should be valid");

            // Blender-style hierarchy: per-element MeshRenderers, no SMR.
            Assert.IsNull(root.GetComponentInChildren<SkinnedMeshRenderer>());
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            Assert.GreaterOrEqual(renderers.Length, 1);
            Assert.NotNull(renderers[0].GetComponent<MeshFilter>().sharedMesh);
            Assert.Greater(renderers[0].GetComponent<MeshFilter>().sharedMesh.vertexCount, 0);

            var subs = AssetDatabase.LoadAllAssetsAtPath(path);
            var mats = subs.OfType<Material>().ToArray();
            Assert.GreaterOrEqual(mats.Length, 1);
            var clips = subs.OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToArray();
            Assert.AreEqual(4, clips.Length);
            var texs = subs.OfType<Texture2D>().ToArray();
            Assert.AreEqual(1, texs.Length);
            Assert.AreEqual(16, texs[0].width);
            Assert.AreEqual(FilterMode.Point, texs[0].filterMode);
            Assert.AreEqual(TextureWrapMode.Clamp, texs[0].wrapMode);
        }

        [Test]
        public void PerElementMeshesShareMaterials()
        {
            string path = FixtureDir + "uv_v5.bbmodel";
            var root = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(2, renderers.Length, "one renderer per element");
            foreach (var r in renderers)
                Assert.NotNull(r.GetComponent<MeshFilter>().sharedMesh);

            var meshes = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToArray();
            Assert.AreEqual(2, meshes.Length, "one mesh sub-asset per element");

            // Both cubes use texture 0; that material instance must be shared.
            var r1 = renderers.First(r => r.sharedMaterials.Length == 2);
            var r2 = renderers.First(r => r.sharedMaterials.Length == 1);
            Assert.AreSame(r1.sharedMaterials.First(m => m.name == "BBMat_pink"),
                r2.sharedMaterials[0]);
        }

        [Test]
        public void NullTextureFaceUsesDefaultMaterial()
        {
            string path = FixtureDir + "nullface_v5.bbmodel";
            var root = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
            var renderer = root.GetComponentInChildren<MeshRenderer>(true);
            Assert.NotNull(renderer);
            Assert.AreEqual(1, renderer.sharedMaterials.Length);
            Assert.AreEqual(BBModelImporter.DefaultMaterialName, renderer.sharedMaterials[0].name);
            // It is a real sub-asset so it can be remapped by name.
            Assert.IsTrue(AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<Material>().Any(m => m.name == BBModelImporter.DefaultMaterialName));
        }
    }
}
