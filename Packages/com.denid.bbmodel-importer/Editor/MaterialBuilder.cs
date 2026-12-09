using System.Collections.Generic;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Denid.BBModel
{
    public static class MaterialBuilder
    {
        public const string BaseMapProperty = "_BaseMap";
        public const string MainTexProperty = "_MainTex";

        public static string MaterialNameForTexture(BBTexture tex)
        {
            return "BBMat_" + (string.IsNullOrEmpty(tex.name) ? $"tex{tex.index}" : tex.name);
        }

        // Creates a URP Lit material (Standard fallback) for a texture.
        public static Material BuildMaterial(BBTexture tex, Texture2D texture, float alphaCutoff)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            bool urp = shader != null;
            if (!urp) shader = Shader.Find("Standard");
            var mat = new Material(shader) { name = MaterialNameForTexture(tex) };

            if (urp)
            {
                mat.SetTexture(BaseMapProperty, texture);
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", alphaCutoff);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetFloat("_Smoothness", 0f);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            else
            {
                mat.SetTexture(MainTexProperty, texture);
                mat.SetFloat("_Mode", 1f); // cutout
                mat.SetFloat("_Cutoff", alphaCutoff);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetFloat("_Glossiness", 0f);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            // Set both texture properties regardless so a swapped shader pipeline
            // still finds the map.
            if (mat.HasProperty(MainTexProperty)) mat.SetTexture(MainTexProperty, texture);
            if (mat.HasProperty(BaseMapProperty)) mat.SetTexture(BaseMapProperty, texture);
            return mat;
        }

        // White untextured material for faces with texture:null.
        public static Material BuildDefault(float alphaCutoff)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            bool urp = shader != null;
            if (!urp) shader = Shader.Find("Standard");
            var mat = new Material(shader) { name = "BBModel_Default" };
            mat.color = Color.white;
            if (urp)
            {
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", alphaCutoff);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetFloat("_Smoothness", 0f);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            else
            {
                mat.SetFloat("_Mode", 1f);
                mat.SetFloat("_Cutoff", alphaCutoff);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetFloat("_Glossiness", 0f);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            return mat;
        }

        // Returns externally remapped material for this texture material name,
        // or null when the generated material should be used.
        public static Material GetRemappedMaterial(UnityEditor.AssetImporter importer, string materialName)
        {
            foreach (var kv in importer.GetExternalObjectMap())
            {
                if (kv.Key.type == typeof(Material) && kv.Key.name == materialName
                    && kv.Value is Material m)
                    return m;
            }
            return null;
        }
    }
}
