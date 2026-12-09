using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Denid.BBModel
{
    // Scene-view animation scrubbing for bbmodel prefab instances (or any
    // GameObject whose Animator has usable clips).
    public class BBAnimationPreviewWindow : EditorWindow
    {
        [MenuItem("Window/Animation/Blockbench Animation Preview")]
        public static void Open() => GetWindow<BBAnimationPreviewWindow>("BBModel Preview");

        readonly BBScenePreviewController controller = new BBScenePreviewController();
        GameObject target;
        Animator targetAnimator;
        List<AnimationClip> clips = new List<AnimationClip>();
        int clipIndex;
        static readonly float[] Speeds = { 0.25f, 0.5f, 1f, 2f };
        static readonly string[] SpeedNames = { "0.25x", "0.5x", "1x", "2x" };
        int speedIndex = 2;
        double lastTick;

        void OnEnable()
        {
            Selection.selectionChanged += OnSelectionChanged;
            EditorApplication.update += OnEditorUpdate;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            OnSelectionChanged();
        }

        void OnDisable()
        {
            Selection.selectionChanged -= OnSelectionChanged;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            controller.Stop();
        }

        void OnBeforeAssemblyReload() => controller.Stop();

        void OnPlayModeChanged(PlayModeStateChange s)
        {
            controller.Stop();
            Repaint();
        }

        void OnSelectionChanged()
        {
            var go = Selection.activeGameObject;
            // Ignore project assets: only scene objects with an Animator qualify.
            if (go == null || !go.scene.IsValid() || go.GetComponent<Animator>() == null)
                go = null;
            if (go == target) return;
            controller.Stop();
            target = go;
            targetAnimator = go != null ? go.GetComponent<Animator>() : null;
            clips = CollectClips(targetAnimator);
            clipIndex = 0;
            if (controller.IsSampling == false && clips.Count > 0)
                controller.Start(target, clips[0]);
            Repaint();
        }

        static List<AnimationClip> CollectClips(Animator animator)
        {
            var result = new List<AnimationClip>();
            if (animator == null) return result;
            var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(animator.gameObject);
            string path = src != null ? AssetDatabase.GetAssetPath(src) : null;
            if (!string.IsNullOrEmpty(path) && path.EndsWith(".bbmodel"))
            {
                result.AddRange(AssetDatabase.LoadAllAssetsAtPath(path)
                    .OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")));
            }
            else if (animator.runtimeAnimatorController != null)
            {
                result.AddRange(animator.runtimeAnimatorController.animationClips.Distinct());
            }
            return result;
        }

        void OnEditorUpdate()
        {
            // A reimport of the source .bbmodel destroys the cached clips.
            if (clips.Count > 0 && clips.Any(c => c == null))
            {
                clips = CollectClips(targetAnimator);
                clipIndex = Mathf.Clamp(clipIndex, 0, clips.Count - 1);
            }
            if (controller.playback.playing)
            {
                double now = EditorApplication.timeSinceStartup;
                if (now - lastTick < 1.0 / 60.0) return;
                lastTick = now;
                controller.Tick(now);
                Repaint();
            }
        }

        void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUILayout.HelpBox("Animation preview is disabled in Play Mode.", MessageType.Info);
                return;
            }
            if (target == null)
            {
                EditorGUILayout.HelpBox("Select a GameObject with an Animator in the scene.", MessageType.Info);
                return;
            }
            if (clips.Count == 0)
            {
                EditorGUILayout.HelpBox("No AnimationClips found for this Animator.", MessageType.Info);
                return;
            }
            if (controller.BlockedByOtherDriver)
            {
                EditorGUILayout.HelpBox("AnimationMode is already in use by another editor window (e.g. the Animation window).", MessageType.Warning);
                return;
            }

            var pb = controller.playback;

            EditorGUILayout.LabelField("Target", target.name, EditorStyles.boldLabel);

            // Clip popup
            EditorGUI.BeginChangeCheck();
            clipIndex = EditorGUILayout.Popup("Clip", clipIndex,
                clips.Select(c => c.name).ToArray());
            if (EditorGUI.EndChangeCheck())
            {
                controller.Start(target, clips[clipIndex]);
                controller.SampleNow();
            }

            // Transport row
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(pb.playing ? "Pause" : "Play", EditorStyles.miniButtonLeft, GUILayout.Width(60)))
            {
                pb.playing = !pb.playing;
                if (!controller.IsSampling) controller.Start(target, clips[clipIndex]);
                controller.SampleNow();
            }
            if (GUILayout.Button("Stop", EditorStyles.miniButtonMid, GUILayout.Width(50)))
            {
                pb.ResetTime();
                controller.Stop();
            }
            pb.loop = GUILayout.Toggle(pb.loop, "Loop", EditorStyles.miniButtonMid, GUILayout.Width(50));
            float fps = pb.clip != null && pb.clip.frameRate > 0 ? pb.clip.frameRate : 60f;
            if (GUILayout.Button("|<", EditorStyles.miniButtonMid, GUILayout.Width(28))) controller.SetTime(pb.time - 1f / fps);
            if (GUILayout.Button(">|", EditorStyles.miniButtonRight, GUILayout.Width(28))) controller.SetTime(pb.time + 1f / fps);
            EditorGUILayout.EndHorizontal();

            speedIndex = EditorGUILayout.Popup("Speed", speedIndex, SpeedNames);
            pb.speed = Speeds[speedIndex];

            // Time slider
            float len = pb.Length;
            EditorGUI.BeginChangeCheck();
            float t = EditorGUILayout.Slider($"Time ({pb.time:F2}s / {len:F2}s)", pb.time, 0f, Mathf.Max(len, 0.001f));
            if (EditorGUI.EndChangeCheck())
                controller.SetTime(t);
        }
    }
}
