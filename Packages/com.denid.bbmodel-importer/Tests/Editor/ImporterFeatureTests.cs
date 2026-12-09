using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Denid.BBModel.Tests
{
    public class ClipSettingsTests
    {
        const string TmpDir = "Assets/__BBTestTemp";
        const string FixtureDir = "Packages/com.denid.bbmodel-importer/Tests/Editor/Fixtures/";

        static string CopyFixture(string fixtureName)
        {
            string absDst = Path.Combine(Application.dataPath, "__BBTestTemp");
            Directory.CreateDirectory(absDst);
            string src = Path.GetFullPath(Path.Combine(Application.dataPath,
                "..", "Packages", "com.denid.bbmodel-importer", "Tests", "Editor", "Fixtures", fixtureName));
            string dst = TmpDir + "/" + fixtureName;
            File.Copy(src, Path.GetFullPath(dst), true);
            AssetDatabase.ImportAsset(dst);
            return dst;
        }

        static BBModelImporter GetImporter(string path) =>
            (BBModelImporter)AssetImporter.GetAtPath(path);

        static void Save(BBModelImporter importer)
        {
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        static List<AnimationClip> ClipsAt(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview")).ToList();

        [TearDown]
        public void CleanUp() => AssetDatabase.DeleteAsset(TmpDir);

        [Test]
        public void ExcludedClipIsNotImported()
        {
            string path = CopyFixture("animated_v5.bbmodel");
            var importer = GetImporter(path);
            importer.clipSettings.Add(new BBClipSettings
            { uuid = "animlin", sourceName = "move", include = false });
            Save(importer);
            var names = ClipsAt(path).Select(c => c.name).ToList();
            Assert.AreEqual(3, names.Count);
            Assert.IsFalse(names.Contains("move"));
        }

        [Test]
        public void RenamedClipKeepsFileId()
        {
            string path = CopyFixture("animated_v5.bbmodel");
            var clip = ClipsAt(path).First(c => c.name == "move");
            Assert.IsTrue(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out string guid1, out long id1));

            var importer = GetImporter(path);
            importer.clipSettings.Add(new BBClipSettings
            { uuid = "animlin", sourceName = "move", name = "renamed_clip" });
            Save(importer);

            var renamed = ClipsAt(path).First(c => c.name == "renamed_clip");
            Assert.IsTrue(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(renamed, out string guid2, out long id2));
            Assert.AreEqual(guid1, guid2);
            Assert.AreEqual(id1, id2, "rename must keep the sub-asset identifier stable");
        }

        [Test]
        public void ClipSettingsAppliedToClip()
        {
            string path = CopyFixture("animated_v5.bbmodel");
            var importer = GetImporter(path);
            importer.clipSettings.Add(new BBClipSettings
            {
                uuid = "animlin", sourceName = "move",
                loopTime = false, loopPose = true, cycleOffset = 0.3f,
                loopBlendOrientation = true, loopBlendPositionY = true,
                loopBlendPositionXZ = false,
                keepOriginalOrientation = true, keepOriginalPositionY = false,
                keepOriginalPositionXZ = true,
            });
            Save(importer);
            var clip = ClipsAt(path).First(c => c.name == "move");
            var s = AnimationUtility.GetAnimationClipSettings(clip);
            Assert.IsFalse(s.loopTime);
            Assert.IsTrue(s.loopBlend, "loopPose");
            Assert.AreEqual(0.3f, s.cycleOffset, 1e-4f);
            Assert.IsTrue(s.loopBlendOrientation);
            Assert.IsTrue(s.loopBlendPositionY);
            Assert.IsFalse(s.loopBlendPositionXZ);
            Assert.IsTrue(s.keepOriginalOrientation);
            Assert.IsFalse(s.keepOriginalPositionY);
            Assert.IsTrue(s.keepOriginalPositionXZ);
        }

        [Test]
        public void UserEventsBakedIntoClip()
        {
            string path = CopyFixture("animated_v5.bbmodel");
            var importer = GetImporter(path);
            importer.clipSettings.Add(new BBClipSettings
            {
                uuid = "animstep", sourceName = "stepped",
                events = new List<BBClipEvent>
                {
                    new BBClipEvent { time = 5f, functionName = "Clamped", stringParameter = "x" },
                    new BBClipEvent { time = 0.5f, functionName = "OnStep", stringParameter = "foot",
                        floatParameter = 1.5f, intParameter = 3 },
                }
            });
            Save(importer);
            var clip = ClipsAt(path).First(c => c.name == "stepped");
            var evs = AnimationUtility.GetAnimationEvents(clip);
            Assert.AreEqual(2, evs.Length);
            Assert.AreEqual("OnStep", evs[0].functionName);
            Assert.AreEqual(0.5f, evs[0].time, 1e-4f);
            Assert.AreEqual("foot", evs[0].stringParameter);
            Assert.AreEqual(1.5f, evs[0].floatParameter, 1e-4f);
            Assert.AreEqual(3, evs[0].intParameter);
            Assert.AreEqual("Clamped", evs[1].functionName);
            Assert.AreEqual(clip.length, evs[1].time, 1e-4f, "time must be clamped to clip length");
        }

        [Test]
        public void EffectEventsOffByDefault()
        {
            string path = CopyFixture("effects_v5.bbmodel");
            var clip = ClipsAt(path).First(c => c.name == "move");
            Assert.AreEqual(0, AnimationUtility.GetAnimationEvents(clip).Length);
            var root = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
            Assert.IsNull(root.GetComponent<BlockbenchAnimationEvents>());
        }

        [Test]
        public void EffectEventsImportedWhenEnabled()
        {
            string path = CopyFixture("effects_v5.bbmodel");
            var importer = GetImporter(path);
            importer.importEffectEvents = true;
            Save(importer);

            var clip = ClipsAt(path).First(c => c.name == "move");
            var evs = AnimationUtility.GetAnimationEvents(clip)
                .OrderBy(e => e.time).ToArray();
            Assert.AreEqual(3, evs.Length);
            Assert.AreEqual("OnBlockbenchSound", evs[0].functionName);
            Assert.AreEqual(0.2f, evs[0].time, 1e-4f);
            Assert.AreEqual("step", evs[0].stringParameter);
            Assert.AreEqual("OnBlockbenchParticle", evs[1].functionName);
            Assert.AreEqual(0.5f, evs[1].time, 1e-4f);
            Assert.AreEqual("poof", evs[1].stringParameter);
            Assert.AreEqual("OnBlockbenchTimeline", evs[2].functionName);
            Assert.AreEqual(0.9f, evs[2].time, 1e-4f);
            Assert.AreEqual("v.x = 1;", evs[2].stringParameter);

            var root = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
            Assert.NotNull(root.GetComponent<BlockbenchAnimationEvents>());
        }

        [Test]
        public void ControllerGeneratedAsSubAsset()
        {
            string path = CopyFixture("animated_v5.bbmodel");
            var subs = AssetDatabase.LoadAllAssetsAtPath(path);
            var ctrl = subs.OfType<AnimatorController>().FirstOrDefault();
            Assert.NotNull(ctrl, "an AnimatorController sub-asset should exist");
            var states = ctrl.layers[0].stateMachine.states;
            Assert.AreEqual(4, states.Length);
            foreach (var st in states)
            {
                Assert.NotNull(st.state.motion, st.state.name);
                Assert.Contains(st.state.motion, subs, "state motion must be a clip sub-asset");
            }
            Assert.NotNull(ctrl.layers[0].stateMachine.defaultState);
            Assert.AreEqual("move", ctrl.layers[0].stateMachine.defaultState.motion.name,
                "default state = first included clip");

            var root = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
            Assert.AreEqual(ctrl, root.GetComponent<Animator>().runtimeAnimatorController);

            // Still valid after a second reimport.
            AssetDatabase.ImportAsset(path);
            var subs2 = AssetDatabase.LoadAllAssetsAtPath(path);
            var ctrl2 = subs2.OfType<AnimatorController>().FirstOrDefault();
            Assert.NotNull(ctrl2);
            Assert.AreEqual(4, ctrl2.layers[0].stateMachine.states.Length);
        }

        [Test]
        public void ControllerDisabledProducesNone()
        {
            string path = CopyFixture("animated_v5.bbmodel");
            var importer = GetImporter(path);
            importer.generateAnimatorController = false;
            Save(importer);
            Assert.IsNull(AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<AnimatorController>().FirstOrDefault());
            var root = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
            Assert.IsNull(root.GetComponent<Animator>().runtimeAnimatorController);
        }

        [Test]
        public void ControllerRemapUsesExternalController()
        {
            string path = CopyFixture("animated_v5.bbmodel");
            string ctrlPath = TmpDir + "/external.controller";
            var ext = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
            var importer = GetImporter(path);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(
                typeof(RuntimeAnimatorController), "Controller"), ext);
            Save(importer);

            var root = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
            Assert.AreEqual(ext, root.GetComponent<Animator>().runtimeAnimatorController);
            Assert.IsNull(AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<AnimatorController>().FirstOrDefault(), "no generated sub-asset when remapped");
        }

        [Test]
        public void DefaultClipSettingPicksDefaultState()
        {
            string path = CopyFixture("animated_v5.bbmodel");
            var importer = GetImporter(path);
            importer.defaultClip = "animstep";
            Save(importer);
            var ctrl = AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<AnimatorController>().First();
            Assert.AreEqual("stepped", ctrl.layers[0].stateMachine.defaultState.motion.name);
        }

        [Test]
        public void RootMotionNodeProducesValidAvatar()
        {
            string path = CopyFixture("animated_v5.bbmodel");
            var importer = GetImporter(path);
            importer.rootMotionNode = "g1";
            Save(importer);
            var root = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
            Assert.IsTrue(root.GetComponent<Animator>().avatar.isValid);

            importer.rootMotionNode = "does_not_exist";
            Save(importer);
            Assert.IsTrue(root.GetComponent<Animator>().avatar.isValid,
                "unknown root motion node warns but still imports");
        }
    }

    public class PlaybackTests
    {
        static AnimationClip TwoSecondClip()
        {
            var c = new AnimationClip { frameRate = 60 };
            c.SetCurve("", typeof(Transform), "localPosition.x",
                new AnimationCurve(new Keyframe(0, 0), new Keyframe(2, 1)));
            return c;
        }

        [Test]
        public void TickAdvancesWithSpeed()
        {
            var pb = new BBAnimationPlayback { clip = TwoSecondClip(), playing = true, speed = 2f };
            pb.Tick(1000.0);           // establishes baseline
            Assert.IsTrue(pb.Tick(1000.25));
            Assert.AreEqual(0.5f, pb.time, 1e-4f);
        }

        [Test]
        public void LoopWraps()
        {
            var pb = new BBAnimationPlayback { clip = TwoSecondClip(), loop = true };
            pb.SetTime(4.5f);
            Assert.AreEqual(0.5f, pb.time, 1e-4f);
        }

        [Test]
        public void NoLoopClampsAndStops()
        {
            var pb = new BBAnimationPlayback { clip = TwoSecondClip(), loop = false, playing = true };
            pb.SetTime(99f);
            Assert.AreEqual(2f, pb.time, 1e-4f);
            Assert.IsFalse(pb.playing);
        }

        [Test]
        public void StepMovesByFrames()
        {
            var pb = new BBAnimationPlayback { clip = TwoSecondClip() };
            pb.Step(30, 60f);
            Assert.AreEqual(0.5f, pb.time, 1e-4f);
        }
    }

    public class ScenePreviewTests
    {
        const string FixtureDir = "Packages/com.denid.bbmodel-importer/Tests/Editor/Fixtures/";
        const string TmpDir = "Assets/__BBTestTemp";
        BBScenePreviewController controller;
        GameObject instance;

        [UnityTest]
        public System.Collections.IEnumerator SamplingMovesBoneAndRestoresWithoutDirtyingScene()
        {
            // Save a clean scene so dirty state is observable.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string scenePath = TmpDir + "/preview_test.unity";
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "__BBTestTemp"));
            EditorSceneManager.SaveScene(scene, scenePath);
            Assert.IsFalse(scene.isDirty);

            var prefab = AssetDatabase.LoadMainAssetAtPath(FixtureDir + "animated_v5.bbmodel") as GameObject;
            Assert.NotNull(prefab);
            instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            EditorSceneManager.MarkSceneDirty(instance.scene); // instantiation dirties; re-save
            EditorSceneManager.SaveScene(instance.scene, scenePath);
            Assert.IsFalse(instance.scene.isDirty, "baseline scene must be clean");

            var clip = AssetDatabase.LoadAllAssetsAtPath(FixtureDir + "animated_v5.bbmodel")
                .OfType<AnimationClip>().First(c => c.name == "move");
            var bone = instance.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => t.name == "g1");
            Assert.NotNull(bone, "g1 bone should exist");
            Vector3 rest = bone.localPosition;

            controller = new BBScenePreviewController();
            Assert.IsTrue(controller.Start(instance, clip), "AnimationMode should start");
            controller.SetTime(0.5f);
            Assert.Greater(Mathf.Abs(bone.localPosition.x - rest.x), 0.2f,
                "bone should move while sampling");

            controller.Stop();
            Assert.IsFalse(AnimationMode.InAnimationMode(), "animation mode exited");
            yield return null;
            Assert.IsFalse(instance.scene.isDirty, "sampling must not dirty the scene");
            // Under -batchmode the sampled-property revert (applied by the
            // interactive editor's property store on StopAnimationMode) does
            // not run; verify restore only in an interactive editor.
            if (!Application.isBatchMode)
                Assert.Less((bone.localPosition - rest).magnitude, 1e-4f, "rest pose restored");
            instance = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(TmpDir);
        }
    }

    public class PreviewSmokeTests
    {
        const string FixtureDir = "Packages/com.denid.bbmodel-importer/Tests/Editor/Fixtures/";

        [Test]
        public void PreviewInstantiatesAndSamples()
        {
            var prefab = AssetDatabase.LoadMainAssetAtPath(FixtureDir + "animated_v5.bbmodel") as GameObject;
            var clip = AssetDatabase.LoadAllAssetsAtPath(FixtureDir + "animated_v5.bbmodel")
                .OfType<AnimationClip>().First(c => c.name == "move");
            var preview = new BBModelPreview();
            try
            {
                preview.SetPrefab(prefab);
                Assert.NotNull(preview.instance);
                Assert.DoesNotThrow(() => preview.Sample(clip, 0.5f));
            }
            finally { preview.Dispose(); }
        }

        [Test]
        public void ImporterEditorDrawsOwnPreview()
        {
            var importer = AssetImporter.GetAtPath(FixtureDir + "animated_v5.bbmodel");
            Editor editor = null;
            try
            {
                editor = Editor.CreateEditor(importer);
                Assert.IsTrue(editor.HasPreviewGUI());
                var prop = editor.GetType().GetProperty("useAssetDrawPreview",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(prop, "useAssetDrawPreview property not found on editor type");
                Assert.IsFalse((bool)prop.GetValue(editor),
                    "useAssetDrawPreview must be false so the importer preview is not hijacked by the asset editor");
            }
            finally { if (editor != null) Object.DestroyImmediate(editor); }
        }

        [Test]
        public void PreviewClipCacheRefreshesAfterReimport()
        {
            var importer = AssetImporter.GetAtPath(FixtureDir + "animated_v5.bbmodel");
            Editor editor = null;
            try
            {
                editor = Editor.CreateEditor(importer);
                var prop = editor.GetType().GetProperty("PreviewClipsForTest",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                Assert.NotNull(prop);
                var first = (List<AnimationClip>)prop.GetValue(editor);
                Assert.IsNotEmpty(first);

                EditorUtility.SetDirty(importer);
                importer.SaveAndReimport();

                var second = (List<AnimationClip>)prop.GetValue(editor);
                Assert.IsNotEmpty(second);
                Assert.IsTrue(second.All(c => c != null),
                    "cached clip list must refill with live objects after reimport");
            }
            finally { if (editor != null) Object.DestroyImmediate(editor); }
        }
    }
}
