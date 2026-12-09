using System.Collections.Generic;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Denid.BBModel
{
    // Builds the GameObject hierarchy from Blockbench: groups become empty
    // GameObjects directly under the model root (no extra Root node), each
    // cube/mesh element gets its own child GameObject (pivot = element
    // origin + rotation), locators/null_objects stay empty transforms.
    public class SkeletonBuilder
    {
        // node uuid (group, locator, null_object) -> transform
        public Dictionary<string, Transform> nodeTransforms = new Dictionary<string, Transform>();
        // cube/mesh element -> its GameObject transform (outliner order)
        public Dictionary<BBElement, Transform> elementObjects = new Dictionary<BBElement, Transform>();
        readonly HashSet<string> usedNames = new HashSet<string>();
        readonly float pixelsPerUnit;
        readonly AssetImportContext ctx;

        public SkeletonBuilder(float pixelsPerUnit, AssetImportContext ctx = null)
        {
            this.pixelsPerUnit = pixelsPerUnit;
            this.ctx = ctx;
        }

        void Warn(string msg)
        {
            if (ctx != null) ctx.LogImportWarning(msg);
            else Debug.LogWarning(msg);
        }

        string UniqueName(string name)
        {
            if (string.IsNullOrEmpty(name)) name = "node";
            string candidate = name;
            int i = 1;
            while (usedNames.Contains(candidate))
                candidate = name + "_" + i++;
            usedNames.Add(candidate);
            return candidate;
        }

        public void Build(Transform rootGo, BBModelFile model)
        {
            foreach (var child in model.outlinerRoot)
                BuildNode(child, rootGo, model);
        }

        Transform CreateNode(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        void BuildNode(object node, Transform parent, BBModelFile model)
        {
            if (node is BBGroup group)
            {
                if (!group.export) return;
                var t = CreateNode(parent, UniqueName(group.name));
                Vector3 parentOrigin = group.parent != null ? group.parent.origin : Vector3.zero;
                t.localPosition = BBConvert.ConvertPosition(group.origin - parentOrigin, pixelsPerUnit);
                t.localRotation = BBConvert.ConvertRotation(group.rotation);
                nodeTransforms[group.uuid] = t;

                foreach (var child in group.children)
                    BuildNode(child, t, model);
            }
            else if (node is BBElement el)
            {
                if (!el.export) return;
                if (el.type == "locator" || el.type == "null_object")
                {
                    var t = CreateNode(parent, UniqueName(el.name));
                    t.localPosition = BBConvert.ConvertPosition(el.origin - ParentOriginOf(el, model), pixelsPerUnit);
                    t.localRotation = BBConvert.ConvertRotation(el.rotation);
                    nodeTransforms[el.uuid] = t;
                }
                else if (el.type == "cube" || el.type == "mesh")
                {
                    var t = CreateNode(parent, UniqueName(el.name));
                    t.localPosition = BBConvert.ConvertPosition(el.origin - ParentOriginOf(el, model), pixelsPerUnit);
                    t.localRotation = BBConvert.ConvertRotation(el.rotation);
                    elementObjects[el] = t;
                }
                else
                {
                    Warn($"[BBModel] Unsupported element type '{el.type}' on '{el.name}', skipping.");
                }
            }
        }

        Vector3 ParentOriginOf(BBElement el, BBModelFile model)
        {
            return model.elementParents.TryGetValue(el, out var g) && g != null ? g.origin : Vector3.zero;
        }
    }
}
