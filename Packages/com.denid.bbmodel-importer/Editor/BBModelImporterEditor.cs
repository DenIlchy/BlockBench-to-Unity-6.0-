using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEditor.Animations;
using UnityEngine;

namespace Denid.BBModel
{
    [CustomEditor(typeof(BBModelImporter))]
    public class BBModelImporterEditor : ScriptedImporterEditor
    {
        SerializedProperty pixelsPerUnit, importAnimations, sampleRate, alphaCutoff, filterMode,
            clipSettings, rootMotionNode, importEffectEvents,
            generateAnimatorController, defaultClip;

        static readonly string[] TabNames = { "Model", "Materials", "Animation" };
        static readonly float[] Speeds = { 0.25f, 0.5f, 1f, 2f };
        static readonly string[] SpeedNames = { "0.25x", "0.5x", "1x", "2x" };

        int tab;
        List<Material> materialSlots = new List<Material>();
        List<string> materialNames = new List<string>();
        List<BBAnimation> anims = new List<BBAnimation>();
        List<string> boneNames = new List<string>();
        int selectedAnim = -1; // index into anims
        Vector2 clipScroll, eventScroll;

        // preview
        BBModelPreview modelPreview;
        readonly BBAnimationPlayback playback = new BBAnimationPlayback();
        int previewClipIndex;
        int speedIndex = 2;
        List<AnimationClip> clipCache;
        string[] clipNames;
        GameObject previewPrefab;
        double lastPreviewRepaint;
        AnimationClip lastSampledClip;
        float lastSampledTime = -1f;

        public override void OnEnable()
        {
            base.OnEnable();
            pixelsPerUnit = serializedObject.FindProperty("pixelsPerUnit");
            importAnimations = serializedObject.FindProperty("importAnimations");
            sampleRate = serializedObject.FindProperty("sampleRate");
            alphaCutoff = serializedObject.FindProperty("alphaCutoff");
            filterMode = serializedObject.FindProperty("filterMode");
            clipSettings = serializedObject.FindProperty("clipSettings");
            rootMotionNode = serializedObject.FindProperty("rootMotionNode");
            importEffectEvents = serializedObject.FindProperty("importEffectEvents");
            generateAnimatorController = serializedObject.FindProperty("generateAnimatorController");
            defaultClip = serializedObject.FindProperty("defaultClip");
            RebuildMeta();
            EditorApplication.update += OnPreviewTick;
        }

        public override void OnDisable()
        {
            base.OnDisable();
            EditorApplication.update -= OnPreviewTick;
            modelPreview?.Dispose();
            modelPreview = null;
        }

        BBModelImporter Importer => (BBModelImporter)target;

        void RebuildMeta()
        {
            materialNames.Clear();
            materialSlots.Clear();
            anims.Clear();
            boneNames.Clear();
            var importer = Importer;
            clipCache = null;
            clipNames = null;
            var main = AssetDatabase.LoadMainAssetAtPath(importer.assetPath);
            previewPrefab = main as GameObject;

            try
            {
                var model = BBModelParser.Load(File.ReadAllText(importer.assetPath));
                anims.AddRange(model.animations);
            }
            catch { /* parse errors reported by the importer itself */ }

            if (main is GameObject root)
            {
                // Groups/locators only: skip renderer-only element GameObjects.
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t != root.transform && t.GetComponent<MeshFilter>() == null)
                        boneNames.Add(t.name);
                modelPreview?.SetPrefab(root);
            }
            else modelPreview?.SetPrefab(null);

            if (main == null) return;
            var remap = importer.GetExternalObjectMap();
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(importer.assetPath))
            {
                if (sub is Material m)
                {
                    materialNames.Add(m.name);
                    materialSlots.Add(remap.TryGetValue(
                        new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name),
                        out var ext) ? ext as Material : m);
                }
            }
            foreach (var kv in remap)
            {
                if (kv.Key.type == typeof(Material) && !materialNames.Contains(kv.Key.name))
                {
                    materialNames.Add(kv.Key.name);
                    materialSlots.Add(kv.Value as Material);
                }
            }
        }

        // ---------- clip settings helpers (entries created only on edit) ----------

        int SettingsIndex(BBAnimation anim)
        {
            var list = Importer.clipSettings;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i].uuid == anim.uuid) return i;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i].sourceName == anim.name
                    && !string.IsNullOrEmpty(list[i].sourceName)) return i;
            return -1;
        }

        SerializedProperty ClipProp(BBAnimation anim)
        {
            int i = SettingsIndex(anim);
            if (i >= 0) return clipSettings.GetArrayElementAtIndex(i);
            // Create an entry initialized from file defaults.
            var def = BBModelImporter.DefaultClipSettings(anim);
            clipSettings.arraySize++;
            var el = clipSettings.GetArrayElementAtIndex(clipSettings.arraySize - 1);
            el.FindPropertyRelative("uuid").stringValue = def.uuid;
            el.FindPropertyRelative("sourceName").stringValue = def.sourceName;
            el.FindPropertyRelative("include").boolValue = def.include;
            el.FindPropertyRelative("name").stringValue = "";
            el.FindPropertyRelative("loopTime").boolValue = def.loopTime;
            el.FindPropertyRelative("loopPose").boolValue = false;
            el.FindPropertyRelative("cycleOffset").floatValue = 0f;
            el.FindPropertyRelative("keepOriginalPositionY").boolValue = true;
            return el;
        }

        SerializedProperty ExistingClipProp(BBAnimation anim)
        {
            int i = SettingsIndex(anim);
            return i >= 0 ? clipSettings.GetArrayElementAtIndex(i) : null;
        }

        // Draws a bool field: reads from resolved settings, writes via a
        // lazily-created serialized entry so Apply/Revert tracks the change.
        void ClipBoolField(GUIContent label, bool value, BBAnimation anim, string propName)
        {
            EditorGUI.BeginChangeCheck();
            bool v = EditorGUILayout.Toggle(label, value);
            if (EditorGUI.EndChangeCheck())
                ClipProp(anim).FindPropertyRelative(propName).boolValue = v;
        }

        // ---------- inspector ----------

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            tab = GUILayout.Toolbar(tab, TabNames, EditorStyles.toolbarButton);
            EditorGUILayout.Space();

            switch (tab)
            {
                case 0: DrawModelTab(); break;
                case 1: DrawMaterialsTab(); break;
                case 2: DrawAnimationTab(); break;
            }

            serializedObject.ApplyModifiedProperties();
            ApplyRevertGUI();
        }

        void DrawModelTab()
        {
            EditorGUILayout.PropertyField(pixelsPerUnit);
            EditorGUILayout.PropertyField(filterMode);
            EditorGUILayout.PropertyField(alphaCutoff);
        }

        void DrawMaterialsTab()
        {
            var importer = Importer;
            for (int i = 0; i < materialNames.Count; i++)
            {
                EditorGUI.BeginChangeCheck();
                var newMat = (Material)EditorGUILayout.ObjectField(materialNames[i], materialSlots[i], typeof(Material), false);
                if (EditorGUI.EndChangeCheck())
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), materialNames[i]);
                    if (newMat != null) importer.AddRemap(id, newMat);
                    else importer.RemoveRemap(id);
                    materialSlots[i] = newMat;
                    // ApplyRevertGUI doesn't track remaps; persist + reimport.
                    EditorUtility.SetDirty(importer);
                    importer.SaveAndReimport();
                    RebuildMeta();
                }
            }
            if (GUILayout.Button("Extract Materials..."))
                ExtractMaterials(importer);
        }

        void DrawAnimationTab()
        {
            var importer = Importer;
            EditorGUILayout.PropertyField(importAnimations);
            using (new EditorGUI.DisabledScope(!importAnimations.boolValue))
            {
                EditorGUILayout.PropertyField(sampleRate);

                // Root motion node: popup of bone names from the prefab.
                var boneChoices = new List<string> { "None" };
                boneChoices.AddRange(boneNames);
                int rmIndex = Mathf.Max(0, boneChoices.IndexOf(rootMotionNode.stringValue));
                EditorGUI.BeginChangeCheck();
                rmIndex = EditorGUILayout.Popup("Root Motion Node", rmIndex, boneChoices.ToArray());
                if (EditorGUI.EndChangeCheck())
                    rootMotionNode.stringValue = rmIndex == 0 ? "" : boneChoices[rmIndex];

                EditorGUILayout.PropertyField(generateAnimatorController);
                if (generateAnimatorController.boolValue)
                {
                    // Default clip popup (stores the clip uuid).
                    var included = anims.Where(a => importer.ResolveClipSettings(a).include).ToList();
                    var clipChoices = new List<string> { "First included" };
                    var clipUuids = new List<string> { "" };
                    foreach (var a in included)
                    {
                        clipChoices.Add(a.name);
                        clipUuids.Add(a.uuid);
                    }
                    int dcIndex = Mathf.Max(0, clipUuids.IndexOf(defaultClip.stringValue));
                    EditorGUI.BeginChangeCheck();
                    dcIndex = EditorGUILayout.Popup("Default Clip", dcIndex, clipChoices.ToArray());
                    if (EditorGUI.EndChangeCheck())
                        defaultClip.stringValue = clipUuids[dcIndex];
                }

                DrawControllerRemap(importer);
                EditorGUILayout.PropertyField(importEffectEvents);

                if (GUILayout.Button("Open Scene Preview"))
                    BBAnimationPreviewWindow.Open();

                DrawClipList(importer);
            }
        }

        void DrawControllerRemap(BBModelImporter importer)
        {
            var remap = importer.GetExternalObjectMap();
            var id = new AssetImporter.SourceAssetIdentifier(typeof(RuntimeAnimatorController), "Controller");
            remap.TryGetValue(id, out var current);

            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginChangeCheck();
            var newCtrl = (RuntimeAnimatorController)EditorGUILayout.ObjectField(
                "Animator Controller", current, typeof(RuntimeAnimatorController), false);
            if (EditorGUI.EndChangeCheck())
            {
                if (newCtrl != null) importer.AddRemap(id, newCtrl);
                else importer.RemoveRemap(id);
                EditorUtility.SetDirty(importer);
                importer.SaveAndReimport();
                RebuildMeta();
            }
            if (GUILayout.Button("Extract...", GUILayout.Width(70)))
                ExtractController(importer);
            EditorGUILayout.EndHorizontal();
        }

        void DrawClipList(BBModelImporter importer)
        {
            if (anims.Count == 0) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Clips", EditorStyles.boldLabel);

            clipScroll = EditorGUILayout.BeginScrollView(clipScroll, GUILayout.MaxHeight(140));
            for (int i = 0; i < anims.Count; i++)
            {
                var anim = anims[i];
                var resolved = importer.ResolveClipSettings(anim);
                EditorGUILayout.BeginHorizontal();
                ClipBoolField(GUIContent.none, resolved.include, anim, "include");
                string label = string.IsNullOrEmpty(resolved.name) ? anim.name : resolved.name;
                bool sel = i == selectedAnim;
                bool newSel = GUILayout.Toggle(sel, $" {label}  ({anim.length:F2}s)",
                    sel ? EditorStyles.boldLabel : EditorStyles.label);
                if (newSel && !sel) { selectedAnim = i; SetPreviewClip(IncludedIndexFor(anim)); }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();

            if (selectedAnim >= 0 && selectedAnim < anims.Count)
                DrawClipSettings(anims[selectedAnim], importer);
        }

        void DrawClipSettings(BBAnimation anim, BBModelImporter importer)
        {
            var resolved = importer.ResolveClipSettings(anim);
            EditorGUILayout.LabelField("Clip: " + anim.name, EditorStyles.boldLabel);
            EditorGUI.indentLevel++;

            EditorGUI.BeginChangeCheck();
            string newName = EditorGUILayout.TextField("Name", resolved.name ?? "");
            if (EditorGUI.EndChangeCheck())
                ClipProp(anim).FindPropertyRelative("name").stringValue = newName;

            ClipBoolField(new GUIContent("Loop Time"), resolved.loopTime, anim, "loopTime");
            ClipBoolField(new GUIContent("Loop Pose"), resolved.loopPose, anim, "loopPose");

            EditorGUI.BeginChangeCheck();
            float co = EditorGUILayout.FloatField("Cycle Offset", resolved.cycleOffset);
            if (EditorGUI.EndChangeCheck())
                ClipProp(anim).FindPropertyRelative("cycleOffset").floatValue = Mathf.Clamp01(co);

            EditorGUILayout.LabelField("Loop Blend", EditorStyles.miniBoldLabel);
            ClipBoolField(new GUIContent("Orientation"), resolved.loopBlendOrientation, anim, "loopBlendOrientation");
            ClipBoolField(new GUIContent("Position Y"), resolved.loopBlendPositionY, anim, "loopBlendPositionY");
            ClipBoolField(new GUIContent("Position XZ"), resolved.loopBlendPositionXZ, anim, "loopBlendPositionXZ");
            EditorGUILayout.LabelField("Keep Original", EditorStyles.miniBoldLabel);
            ClipBoolField(new GUIContent("Orientation"), resolved.keepOriginalOrientation, anim, "keepOriginalOrientation");
            ClipBoolField(new GUIContent("Position Y"), resolved.keepOriginalPositionY, anim, "keepOriginalPositionY");
            ClipBoolField(new GUIContent("Position XZ"), resolved.keepOriginalPositionXZ, anim, "keepOriginalPositionXZ");

            DrawEvents(anim);
            EditorGUI.indentLevel--;
        }

        void DrawEvents(BBAnimation anim)
        {
            var prop = ExistingClipProp(anim);
            var events = prop?.FindPropertyRelative("events");
            int count = events?.arraySize ?? 0;

            EditorGUILayout.LabelField($"Events ({count})", EditorStyles.miniBoldLabel);
            EditorGUI.indentLevel++;
            eventScroll = EditorGUILayout.BeginScrollView(eventScroll, GUILayout.MaxHeight(160));
            for (int i = 0; i < count; i++)
            {
                var ev = events.GetArrayElementAtIndex(i);
                EditorGUILayout.BeginVertical("box");
                EditorGUILayout.BeginHorizontal();
                var timeProp = ev.FindPropertyRelative("time");
                timeProp.floatValue = EditorGUILayout.Slider("Time", timeProp.floatValue, 0f, Mathf.Max(anim.length, 0.001f));
                if (GUILayout.Button("X", GUILayout.Width(22)))
                {
                    events.DeleteArrayElementAtIndex(i);
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                    break;
                }
                EditorGUILayout.EndHorizontal();
                ev.FindPropertyRelative("functionName").stringValue =
                    EditorGUILayout.TextField("Function", ev.FindPropertyRelative("functionName").stringValue);
                ev.FindPropertyRelative("stringParameter").stringValue =
                    EditorGUILayout.TextField("String", ev.FindPropertyRelative("stringParameter").stringValue);
                ev.FindPropertyRelative("floatParameter").floatValue =
                    EditorGUILayout.FloatField("Float", ev.FindPropertyRelative("floatParameter").floatValue);
                ev.FindPropertyRelative("intParameter").intValue =
                    EditorGUILayout.IntField("Int", ev.FindPropertyRelative("intParameter").intValue);
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndScrollView();
            if (GUILayout.Button("Add Event", GUILayout.Width(90)))
            {
                var eventsProp = ClipProp(anim).FindPropertyRelative("events");
                eventsProp.arraySize++;
                var ev = eventsProp.GetArrayElementAtIndex(eventsProp.arraySize - 1);
                ev.FindPropertyRelative("functionName").stringValue = "";
                ev.FindPropertyRelative("stringParameter").stringValue = "";
                ev.FindPropertyRelative("floatParameter").floatValue = 0f;
                ev.FindPropertyRelative("intParameter").intValue = 0;
                ev.FindPropertyRelative("time").floatValue = 0f;
            }
            EditorGUI.indentLevel--;
        }

        int IncludedIndexFor(BBAnimation anim)
        {
            var importer = Importer;
            int k = 0;
            foreach (var a in anims)
            {
                if (!importer.ResolveClipSettings(a).include) continue;
                if (a == anim) return k;
                k++;
            }
            return 0;
        }

        // ---------- extraction ----------

        void ExtractMaterials(BBModelImporter importer)
        {
            string folder = EditorUtility.OpenFolderPanel("Extract materials to", "Assets", "");
            if (string.IsNullOrEmpty(folder)) return;
            if (!folder.StartsWith(Application.dataPath))
            {
                EditorUtility.DisplayDialog("Extract Materials", "Please choose a folder inside Assets.", "OK");
                return;
            }
            string rel = "Assets" + folder.Substring(Application.dataPath.Length);
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(importer.assetPath))
            {
                if (!(sub is Material mat)) continue;
                string path = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(rel, mat.name + ".mat"));
                var copy = new Material(mat);
                AssetDatabase.CreateAsset(copy, path);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), mat.name),
                    AssetDatabase.LoadAssetAtPath<Material>(path));
            }
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
            RebuildMeta();
        }

        void ExtractController(BBModelImporter importer)
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "Extract Animator Controller", Path.GetFileNameWithoutExtension(importer.assetPath) + ".controller",
                "controller", "Choose a location for the Animator Controller");
            if (string.IsNullOrEmpty(path)) return;

            var clips = AssetDatabase.LoadAllAssetsAtPath(importer.assetPath)
                .OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToList();
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            var usedNames = new HashSet<string>();
            AnimatorState defState = null, first = null;
            int i = 0;
            foreach (var clip in clips)
            {
                string n = clip.name;
                int suffix = 1;
                while (!usedNames.Add(n)) n = clip.name + "_" + suffix++;
                var st = sm.AddState(n, new Vector3(300, 60 * i++, 0));
                st.motion = clip;
                if (first == null) first = st;
                var anim = anims.FirstOrDefault(a => a.uuid == importer.defaultClip);
                string defName = anim != null
                    ? (string.IsNullOrEmpty(importer.ResolveClipSettings(anim).name) ? anim.name : importer.ResolveClipSettings(anim).name)
                    : null;
                if (defName != null && clip.name == defName) defState = st;
            }
            sm.defaultState = defState ?? first;

            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(RuntimeAnimatorController), "Controller"), ctrl);
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
            RebuildMeta();
        }

        // ---------- preview ----------

        // Cached: LoadAllAssetsAtPath is too expensive to run per repaint.
        // Stale entries (destroyed sub-assets after an external reimport)
        // force a refill.
        List<AnimationClip> IncludedClips()
        {
            if (clipCache == null || clipCache.Count == 0 || clipCache.Any(c => c == null))
            {
                clipCache = AssetDatabase.LoadAllAssetsAtPath(Importer.assetPath)
                    .OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToList();
                clipNames = null;
            }
            return clipCache;
        }

        string[] ClipNames() =>
            clipNames ??= IncludedClips().Select(c => c.name).ToArray();

        internal List<AnimationClip> PreviewClipsForTest => IncludedClips();

        AnimationClip SelectedPreviewClip()
        {
            var clips = IncludedClips();
            if (clips.Count == 0) return null;
            return clips[Mathf.Clamp(previewClipIndex, 0, clips.Count - 1)];
        }

        // previewClipIndex is the single authority for which clip previews;
        // both the toolbar popup and the Animation-tab list go through here.
        void SetPreviewClip(int index)
        {
            var clips = IncludedClips();
            if (clips.Count == 0) return;
            index = Mathf.Clamp(index, 0, clips.Count - 1);
            if (previewClipIndex == index && playback.clip == clips[index]) return;
            previewClipIndex = index;
            bool wasPlaying = playback.playing;
            playback.clip = clips[index];
            playback.ResetTime();
            playback.playing = wasPlaying;
        }

        // Our own preview draws the model; don't let the imported prefab's
        // editor hijack DrawPreview with its static thumbnail.
        protected override bool useAssetDrawPreview => false;

        public override bool HasPreviewGUI() => true;

        public override GUIContent GetPreviewTitle() => new GUIContent("BBModel Preview");

        void OnPreviewTick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (!playback.Tick(now)) return;
            if (now - lastPreviewRepaint < 1.0 / 60.0) return;
            lastPreviewRepaint = now;
            Repaint();
        }

        public override void OnPreviewSettings()
        {
            var clips = IncludedClips();
            if (clips.Count == 0) return;

            EditorGUI.BeginChangeCheck();
            int idx = Mathf.Clamp(previewClipIndex, 0, clips.Count - 1);
            idx = EditorGUILayout.Popup(idx, ClipNames(),
                GUILayout.Width(140));
            if (EditorGUI.EndChangeCheck())
                SetPreviewClip(idx);

            var pb = playback;
            bool playing = GUILayout.Toggle(pb.playing, pb.playing ? "❚❚" : "▶",
                EditorStyles.miniButton, GUILayout.Width(24));
            if (playing != pb.playing) pb.playing = playing;
            pb.loop = GUILayout.Toggle(pb.loop, "Loop", EditorStyles.miniButton, GUILayout.Width(40));
            speedIndex = EditorGUILayout.Popup(speedIndex, SpeedNames, GUILayout.Width(55));
            pb.speed = Speeds[speedIndex];
        }

        public override void OnInteractivePreviewGUI(Rect r, GUIStyle background)
        {
            var clip = SelectedPreviewClip();
            if (playback.clip != clip) playback.clip = clip;

            if (modelPreview == null) modelPreview = new BBModelPreview();
            if (modelPreview.instance == null)
            {
                if (previewPrefab == null)
                    previewPrefab = AssetDatabase.LoadMainAssetAtPath(Importer.assetPath) as GameObject;
                modelPreview.SetPrefab(previewPrefab);
            }

            modelPreview.HandleInput(r);
            if (Event.current.type == EventType.Repaint)
            {
                bool changed = clip != lastSampledClip
                    || !Mathf.Approximately(playback.time, lastSampledTime);
                if (clip != null && (changed || playback.playing))
                    modelPreview.Sample(clip, playback.time);
                lastSampledClip = clip;
                lastSampledTime = playback.time;
                modelPreview.Render(r, background);
            }

            // Time slider under the render.
            var sliderRect = new Rect(r.x + 4, r.yMax - 22, r.width - 8, 18);
            float len = clip != null ? clip.length : 0f;
            EditorGUI.BeginChangeCheck();
            float t = GUI.HorizontalSlider(sliderRect, playback.time, 0f, Mathf.Max(len, 0.001f));
            if (EditorGUI.EndChangeCheck()) playback.SetTime(t);
            GUI.Label(new Rect(r.x + 4, r.yMax - 40, r.width - 8, 16),
                $"{playback.time:F2}s / {len:F2}s", EditorStyles.miniLabel);
        }
    }
}
