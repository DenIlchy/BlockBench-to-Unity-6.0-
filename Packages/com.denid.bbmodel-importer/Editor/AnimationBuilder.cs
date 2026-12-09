using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Denid.BBModel
{
    // Bakes Blockbench animations into AnimationClips by sampling each bone
    // channel at the configured rate. Keyframe values are offsets from the
    // rest pose: position added (px), rotation Euler added (degrees), scale
    // multiplied.
    public static class AnimationBuilder
    {
        const float Epsilon = 1f / 1200f;

        // ---- keyframe evaluation (Blockbench timeline semantics) ----

        // Evaluates one axis ('x'=0,'y'=1,'z'=2) of a sorted keyframe list at t.
        public static float EvaluateAxis(List<BBKeyframe> kfs, float t, int axis)
        {
            if (kfs == null || kfs.Count == 0) return float.NaN;

            BBKeyframe before = null, after = null;
            float beforeTime = 0, afterTime = 0;
            foreach (var kf in kfs)
            {
                if (kf.time < t)
                {
                    if (before == null || kf.time > beforeTime) { before = kf; beforeTime = kf.time; }
                }
                else
                {
                    if (after == null || kf.time < afterTime) { after = kf; afterTime = kf.time; }
                }
            }

            BBKeyframe result = null;
            float alpha = 0;
            if (before != null && Mathf.Abs(beforeTime - t) <= Epsilon) result = before;
            else if (after != null && Mathf.Abs(afterTime - t) <= Epsilon) result = after;
            else if (before != null && before.interpolation == "step") result = before;
            else if (before != null && after == null) result = before;
            else if (after != null && before == null) result = after;
            else if (before == null && after == null) return 0;

            if (result != null)
            {
                int dp = (result.time > t || Mathf.Abs(result.time - t) <= Epsilon)
                    ? 0 : result.dataPoints.Count - 1;
                return result.dataPoints[dp][axis];
            }

            alpha = (t - beforeTime) / (afterTime - beforeTime);

            if (before.interpolation == "linear" &&
                (after.interpolation == "linear" || after.interpolation == "step"))
            {
                float a = before.Leaving[axis];
                float b = after.Arriving[axis];
                return a + (b - a) * alpha;
            }
            if (before.interpolation == "catmullrom" || after.interpolation == "catmullrom")
            {
                int beforeIndex = kfs.IndexOf(before);
                var beforePlus = beforeIndex > 0 ? kfs[beforeIndex - 1] : null;
                var afterPlus = beforeIndex + 2 < kfs.Count ? kfs[beforeIndex + 2] : null;
                return CatmullRomLerp(beforePlus, before, after, afterPlus, axis, alpha);
            }
            // bezier (or anything else falls through to bezier handling like Blockbench)
            return BezierLerp(before, after, axis, alpha);
        }

        // Matches Keyframe.getCatmullromLerp + THREE.SplineCurve (uniform CR).
        static float CatmullRomLerp(BBKeyframe beforePlus, BBKeyframe before,
            BBKeyframe after, BBKeyframe afterPlus, int axis, float alpha)
        {
            var pts = new List<Vector2>();
            if (beforePlus != null && before.dataPoints.Count == 1)
                pts.Add(new Vector2(beforePlus.time, beforePlus.Leaving[axis]));
            pts.Add(new Vector2(before.time, before.Leaving[axis]));
            pts.Add(new Vector2(after.time, after.Arriving[axis]));
            if (afterPlus != null && after.dataPoints.Count == 1)
                pts.Add(new Vector2(afterPlus.time, afterPlus.Arriving[axis]));
            if (pts.Count < 2) return pts.Count == 1 ? pts[0].y : 0;

            float time = (alpha + (beforePlus != null && before.dataPoints.Count == 1 ? 1 : 0))
                         / (pts.Count - 1);
            return SplineCurvePoint(pts, time).y;
        }

        // THREE.SplineCurve.getPoint: uniform Catmull-Rom through all points.
        static Vector2 SplineCurvePoint(List<Vector2> pts, float t)
        {
            int n = pts.Count;
            float f = (n - 1) * Mathf.Clamp01(t);
            int i = Mathf.Min((int)f, n - 2);
            float u = f - i;
            Vector2 p0 = pts[Mathf.Max(i - 1, 0)];
            Vector2 p1 = pts[i];
            Vector2 p2 = pts[i + 1];
            Vector2 p3 = pts[Mathf.Min(i + 2, n - 1)];
            return CatmullRom(p0, p1, p2, p3, u);
        }

        static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        // Matches Keyframe.getBezierLerp: cubic bezier in (time, value) space,
        // evaluated by searching the closest sampled points.
        static float BezierLerp(BBKeyframe before, BBKeyframe after, int axis, float alpha)
        {
            float Handle(BBKeyframe kf, Vector3 v) => kf.interpolation == "bezier" ? v[axis] : 0;
            float valBefore = before.Leaving[axis];
            float valAfter = after.Arriving[axis];
            float gap = after.time - before.time;
            float thBefore = Mathf.Clamp(Handle(before, before.bezierRightTime), 0, gap);
            float thAfter = Mathf.Clamp(Handle(after, after.bezierLeftTime), -gap, 0);

            Vector2 p0 = new Vector2(before.time, valBefore);
            Vector2 p1 = new Vector2(before.time + thBefore, valBefore + Handle(before, before.bezierRightValue));
            Vector2 p2 = new Vector2(after.time + thAfter, valAfter + Handle(after, after.bezierLeftValue));
            Vector2 p3 = new Vector2(after.time, valAfter);
            float time = before.time + gap * alpha;

            // Blockbench samples the curve into 201 points and lerps the two
            // closest in x.
            Vector2 closest = p0, second = p0;
            float best = float.MaxValue, best2 = float.MaxValue;
            for (int i = 0; i <= 200; i++)
            {
                Vector2 p = Cubic(p0, p1, p2, p3, i / 200f);
                float d = Mathf.Abs(p.x - time);
                if (d < best) { best2 = best; second = closest; best = d; closest = p; }
                else if (d < best2) { best2 = d; second = p; }
            }
            if (Mathf.Approximately(closest.x, second.x)) return closest.y;
            float f = Mathf.Clamp01((time - closest.x) / (second.x - closest.x));
            return Mathf.Lerp(closest.y, second.y, f);
        }

        static Vector2 Cubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float u = 1 - t;
            return u * u * u * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t * p3;
        }

        // ---- clip baking ----

        public class BakedClip
        {
            public AnimationClip clip;
            public string uuid;
            public int effectEventCount;
        }

        public static BakedClip Bake(BBAnimation anim, BBModelFile model,
            Dictionary<string, Transform> nodeTransforms, Transform root,
            float pixelsPerUnit, float sampleRate, string assetName,
            UnityEditor.AssetImporters.AssetImportContext ctx = null,
            BBClipSettings settings = null, bool importEffectEvents = false)
        {
            void Warn(string msg)
            {
                if (ctx != null) ctx.LogImportWarning(msg);
                else Debug.LogWarning(msg);
            }

            string clipName = settings != null && !string.IsNullOrEmpty(settings.name)
                ? settings.name
                : (string.IsNullOrEmpty(anim.name) ? "animation" : anim.name);
            var clip = new AnimationClip { name = clipName };
            clip.frameRate = sampleRate;

            float length = anim.length;
            if (length <= 0)
            {
                foreach (var a in anim.animators.Values)
                    foreach (var ch in a.Values)
                        foreach (var kf in ch)
                            length = Mathf.Max(length, kf.time);
            }

            bool molangWarned = false;
            foreach (var kv in anim.animators)
            {
                if (kv.Key == "effects") continue; // handled as clip events below
                if (!nodeTransforms.TryGetValue(kv.Key, out var target) || target == null)
                {
                    Warn($"[BBModel] Animation '{clip.name}' animates unknown node {kv.Key}; skipping animator.");
                    continue;
                }
                string path = AnimationUtility.CalculateTransformPath(target, root);
                var channels = kv.Value;

                // collect sample times: uniform grid + exact keyframe times + ends
                var times = new SortedSet<float>();
                int n = Mathf.Max(1, Mathf.CeilToInt(length * sampleRate));
                for (int i = 0; i <= n; i++) times.Add(Mathf.Min(i / sampleRate, length));
                times.Add(0); times.Add(length);
                foreach (var ch in channels.Values)
                    foreach (var kf in ch)
                        if (kf.time >= 0 && kf.time <= length) times.Add(kf.time);
                var sampleTimes = new List<float>(times);

                // Rest pose: position and scale come from the transform; for
                // rotation we add the keyframe delta to the group's Blockbench
                // rest euler before conversion (matches Blockbench's additive
                // Euler animation).
                Vector3 restPos = target.localPosition;
                Vector3 restScale = target.localScale;
                Vector3 restEuler = RestEulerFor(kv.Key, model);

                foreach (var ch in channels)
                {
                    var kfs = ch.Value;
                    foreach (var kf in kfs)
                        if (kf.hasNonConstantMolang && !molangWarned)
                        {
                            molangWarned = true;
                            Warn($"[BBModel] Animation '{clip.name}' contains non-constant Molang keyframe values; they are treated as 0.");
                        }

                    if (ch.Key == "position")
                    {
                        var cx = new AnimationCurve(); var cy = new AnimationCurve(); var cz = new AnimationCurve();
                        foreach (float t in sampleTimes)
                        {
                            Vector3 dpBB = EvaluateChannel(kfs, t);
                            Vector3 pos = restPos + BBConvert.ConvertPosition(dpBB, pixelsPerUnit);
                            cx.AddKey(t, pos.x); cy.AddKey(t, pos.y); cz.AddKey(t, pos.z);
                        }
                        SetFloatCurve(clip, path, "localPosition.x", cx);
                        SetFloatCurve(clip, path, "localPosition.y", cy);
                        SetFloatCurve(clip, path, "localPosition.z", cz);
                    }
                    else if (ch.Key == "rotation")
                    {
                        var cx = new AnimationCurve(); var cy = new AnimationCurve();
                        var cz = new AnimationCurve(); var cw = new AnimationCurve();
                        Quaternion prev = Quaternion.identity; bool first = true;
                        foreach (float t in sampleTimes)
                        {
                            Vector3 dpBB = EvaluateChannel(kfs, t);
                            Quaternion q = BBConvert.ConvertRotation(restEuler + dpBB);
                            if (!first && Quaternion.Dot(prev, q) < 0)
                            { q.x = -q.x; q.y = -q.y; q.z = -q.z; q.w = -q.w; }
                            first = false; prev = q;
                            cx.AddKey(t, q.x); cy.AddKey(t, q.y); cz.AddKey(t, q.z); cw.AddKey(t, q.w);
                        }
                        SetFloatCurve(clip, path, "localRotation.x", cx);
                        SetFloatCurve(clip, path, "localRotation.y", cy);
                        SetFloatCurve(clip, path, "localRotation.z", cz);
                        SetFloatCurve(clip, path, "localRotation.w", cw);
                    }
                    else if (ch.Key == "scale")
                    {
                        var cx = new AnimationCurve(); var cy = new AnimationCurve(); var cz = new AnimationCurve();
                        foreach (float t in sampleTimes)
                        {
                            Vector3 dpBB = EvaluateChannel(kfs, t);
                            Vector3 s = new Vector3(
                                restScale.x * dpBB.x,
                                restScale.y * dpBB.y,
                                restScale.z * dpBB.z);
                            cx.AddKey(t, s.x); cy.AddKey(t, s.y); cz.AddKey(t, s.z);
                        }
                        SetFloatCurve(clip, path, "localScale.x", cx);
                        SetFloatCurve(clip, path, "localScale.y", cy);
                        SetFloatCurve(clip, path, "localScale.z", cz);
                    }
                }
            }

            var clipSettings = AnimationUtility.GetAnimationClipSettings(clip);
            clipSettings.loopTime = settings != null ? settings.loopTime : anim.loop == "loop";
            if (settings != null)
            {
                clipSettings.loopBlend = settings.loopPose;
                clipSettings.cycleOffset = settings.cycleOffset;
                clipSettings.loopBlendOrientation = settings.loopBlendOrientation;
                clipSettings.loopBlendPositionY = settings.loopBlendPositionY;
                clipSettings.loopBlendPositionXZ = settings.loopBlendPositionXZ;
                clipSettings.keepOriginalOrientation = settings.keepOriginalOrientation;
                clipSettings.keepOriginalPositionY = settings.keepOriginalPositionY;
                clipSettings.keepOriginalPositionXZ = settings.keepOriginalPositionXZ;
            }
            AnimationUtility.SetAnimationClipSettings(clip, clipSettings);

            // ---- events ----
            var evs = new List<AnimationEvent>();
            if (settings?.events != null)
            {
                foreach (var e in settings.events)
                {
                    if (e == null || string.IsNullOrEmpty(e.functionName)) continue;
                    evs.Add(new AnimationEvent
                    {
                        time = Mathf.Clamp(e.time, 0f, length),
                        functionName = e.functionName,
                        stringParameter = e.stringParameter ?? "",
                        floatParameter = e.floatParameter,
                        intParameter = e.intParameter,
                    });
                }
            }
            int effectEventCount = 0;
            if (importEffectEvents && anim.animators.TryGetValue("effects", out var effectChannels))
            {
                foreach (var ch in effectChannels)
                {
                    string fn = ch.Key == "sound" ? "OnBlockbenchSound"
                        : ch.Key == "particle" ? "OnBlockbenchParticle"
                        : ch.Key == "timeline" ? "OnBlockbenchTimeline" : null;
                    if (fn == null) continue;
                    foreach (var kf in ch.Value)
                    {
                        foreach (var dp in kf.effectPoints)
                        {
                            string param = fn == "OnBlockbenchTimeline" ? dp.script
                                : !string.IsNullOrEmpty(dp.effect) ? dp.effect
                                : Path.GetFileNameWithoutExtension(dp.file ?? "");
                            evs.Add(new AnimationEvent
                            {
                                time = Mathf.Clamp(kf.time, 0f, length),
                                functionName = fn,
                                stringParameter = param,
                            });
                            effectEventCount++;
                        }
                    }
                }
            }
            if (evs.Count > 0)
            {
                evs.Sort((a, b) => a.time.CompareTo(b.time));
                AnimationUtility.SetAnimationEvents(clip, evs.ToArray());
            }

            return new BakedClip { clip = clip, uuid = anim.uuid, effectEventCount = effectEventCount };
        }

        static void SetFloatCurve(AnimationClip clip, string path, string prop, AnimationCurve curve)
        {
            AnimationUtility.SetEditorCurve(clip,
                EditorCurveBinding.FloatCurve(path, typeof(Transform), prop), curve);
        }

        static Vector3 EvaluateChannel(List<BBKeyframe> kfs, float t)
        {
            return new Vector3(
                EvaluateAxis(kfs, t, 0), EvaluateAxis(kfs, t, 1), EvaluateAxis(kfs, t, 2));
        }

        static Vector3 RestEulerFor(string uuid, BBModelFile model)
        {
            if (model.groupsByUuid.TryGetValue(uuid, out var g)) return g.rotation;
            if (model.elementsByUuid.TryGetValue(uuid, out var e)) return e.rotation;
            return Vector3.zero;
        }
    }
}
