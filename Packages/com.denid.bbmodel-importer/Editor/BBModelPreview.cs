using System;
using UnityEditor;
using UnityEngine;

namespace Denid.BBModel
{
    // PreviewRenderUtility wrapper used by the importer inspector's preview
    // pane: instantiates the imported prefab, frames it, samples an
    // AnimationClip onto it, and renders with orbit/zoom controls.
    public class BBModelPreview : IDisposable
    {
        public PreviewRenderUtility preview;
        public GameObject instance;
        public Vector2 orbit = new Vector2(140f, -15f);
        public float distanceFactor = 1f;
        Bounds bounds;
        bool hasBounds;

        public void Ensure()
        {
            if (preview != null) return;
            preview = new PreviewRenderUtility();
            preview.camera.fieldOfView = 30f;
            preview.camera.nearClipPlane = 0.05f;
            preview.camera.farClipPlane = 200f;
            var key = preview.lights[0];
            key.intensity = 1.2f;
            key.transform.rotation = Quaternion.Euler(50f, 140f, 0f);
            var fill = preview.lights[1];
            fill.intensity = 0.5f;
            fill.transform.rotation = Quaternion.Euler(340f, 220f, 0f);
            preview.ambientColor = new Color(0.22f, 0.22f, 0.24f, 1f);
        }

        public void SetPrefab(GameObject prefab)
        {
            ClearInstance();
            if (prefab == null) return;
            Ensure();
            instance = preview.InstantiatePrefabInScene(prefab);
            FrameInstance();
        }

        void ComputeBounds()
        {
            hasBounds = false;
            if (instance == null) return;
            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            bounds = renderers[0].bounds;
            foreach (var r in renderers)
                bounds.Encapsulate(r.bounds);
            hasBounds = true;
        }

        public void FrameInstance()
        {
            ComputeBounds();
            distanceFactor = 1f;
        }

        public void Sample(AnimationClip clip, float time)
        {
            if (instance == null || clip == null) return;
            clip.SampleAnimation(instance, time);
        }

        // Left-drag orbits, scroll zooms, double-click reframes.
        public void HandleInput(Rect rect)
        {
            var e = Event.current;
            switch (e.type)
            {
                case EventType.MouseDrag when e.button == 0 && rect.Contains(e.mousePosition):
                    orbit.x += e.delta.x;
                    orbit.y = Mathf.Clamp(orbit.y - e.delta.y, -89f, 89f);
                    e.Use();
                    break;
                case EventType.ScrollWheel when rect.Contains(e.mousePosition):
                    distanceFactor = Mathf.Clamp(distanceFactor * (1f + e.delta.y * 0.08f), 0.2f, 5f);
                    e.Use();
                    break;
                case EventType.MouseDown when e.button == 0 && e.clickCount == 2 && rect.Contains(e.mousePosition):
                    FrameInstance();
                    e.Use();
                    break;
            }
        }

        public void Render(Rect r, GUIStyle background)
        {
            if (instance == null) { GUI.Box(r, ""); return; }
            Ensure();
            if (!hasBounds) FrameInstance();

            Vector3 pivot = hasBounds ? bounds.center : Vector3.zero;
            float extent = hasBounds ? bounds.extents.magnitude : 1f;
            float camDist = Mathf.Max(0.05f, extent * 2.4f * distanceFactor);
            var rot = Quaternion.Euler(-orbit.y, orbit.x, 0f);
            var cam = preview.camera;
            cam.transform.position = pivot + rot * (Vector3.back * camDist);
            cam.transform.rotation = Quaternion.LookRotation(pivot - cam.transform.position, Vector3.up);
            cam.nearClipPlane = Mathf.Max(0.01f, camDist * 0.01f);
            cam.farClipPlane = camDist * 20f + 10f;

            preview.BeginPreview(r, background ?? GUIStyle.none);
            cam.Render();
            preview.EndAndDrawPreview(r);
        }

        void ClearInstance()
        {
            if (instance != null) { UnityEngine.Object.DestroyImmediate(instance); instance = null; }
            hasBounds = false;
        }

        public void Dispose()
        {
            ClearInstance();
            preview?.Cleanup();
            preview = null;
        }
    }
}
