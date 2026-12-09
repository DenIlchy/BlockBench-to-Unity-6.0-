using System;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Denid.BBModel
{
    public static class TextureBuilder
    {
        // Decodes the texture's embedded data-URI PNG, or falls back to a file
        // path relative to the .bbmodel. Missing textures produce a magenta 1x1.
        public static Texture2D BuildTexture(BBTexture tex, string assetDir,
            AssetImportContext ctx, FilterMode filterMode, Vector2? uvFallback = null)
        {
            void Warn(string msg)
            {
                if (ctx != null) ctx.LogImportWarning(msg);
                else Debug.LogWarning(msg);
            }

            byte[] bytes = null;
            if (!string.IsNullOrEmpty(tex.source) && tex.source.StartsWith("data:"))
            {
                int comma = tex.source.IndexOf(',');
                if (comma > 0)
                {
                    try { bytes = Convert.FromBase64String(tex.source.Substring(comma + 1)); }
                    catch (Exception e) { Warn($"[BBModel] Failed to decode texture '{tex.name}': {e.Message}"); }
                }
            }
            if (bytes == null)
            {
                string rel = !string.IsNullOrEmpty(tex.relativePath) ? tex.relativePath : tex.path;
                if (!string.IsNullOrEmpty(rel))
                {
                    string full = Path.GetFullPath(Path.Combine(assetDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (File.Exists(full))
                    {
                        bytes = File.ReadAllBytes(full);
                        // DependsOnSourceAsset needs a project-relative path.
                        if (ctx != null)
                        {
                            string proj = Path.GetFullPath(Directory.GetCurrentDirectory())
                                .Replace('\\', '/').TrimEnd('/') + '/';
                            string norm = full.Replace('\\', '/');
                            if (norm.StartsWith(proj))
                            {
                                string relPath = norm.Substring(proj.Length);
                                if (relPath.StartsWith("Assets/") || relPath.StartsWith("Packages/"))
                                    ctx.DependsOnSourceAsset(relPath);
                            }
                        }
                    }
                }
            }

            Texture2D t;
            if (bytes != null)
            {
                t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!t.LoadImage(bytes))
                {
                    Warn($"[BBModel] Could not decode image data for texture '{tex.name}'.");
                    UnityEngine.Object.DestroyImmediate(t);
                    t = Fallback();
                }
            }
            else
            {
                Warn($"[BBModel] Texture '{tex.name}' has no image data; using magenta fallback.");
                t = Fallback();
            }
            t.name = tex.name;
            t.filterMode = filterMode;
            t.wrapMode = TextureWrapMode.Clamp;
            // Blockbench writes frame_time:1 on every texture; only warn when the
            // image actually contains multiple frames (textures.js frameCount).
            Vector2 fb = uvFallback ?? new Vector2(16, 16);
            float uvW = tex.uvWidth > 0 ? tex.uvWidth : fb.x;
            float uvH = tex.uvHeight > 0 ? tex.uvHeight : fb.y;
            int frames = FrameCount(t.width, t.height, uvW, uvH);
            if (frames > 1)
                Warn($"[BBModel] Texture '{tex.name}' is animated ({frames} frames, frame_time={tex.frameTime}); importing the strip as-is.");
            return t;
        }

        // textures.js: frameCount = ceil((uvW/uvH) / (imgW/imgH) - 0.05) when the
        // aspect ratio differs from the UV-space ratio; 1 otherwise.
        public static int FrameCount(int imgW, int imgH, float uvW, float uvH)
        {
            if (imgW <= 0 || imgH <= 0 || uvW <= 0 || uvH <= 0) return 1;
            float ratio = (float)imgW / imgH;
            float uvRatio = uvW / uvH;
            if (Mathf.Approximately(ratio, uvRatio)) return 1;
            return Mathf.Max(1, Mathf.CeilToInt(uvRatio / ratio - 0.05f));
        }

        static Texture2D Fallback()
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, Color.magenta);
            t.Apply();
            return t;
        }
    }
}
