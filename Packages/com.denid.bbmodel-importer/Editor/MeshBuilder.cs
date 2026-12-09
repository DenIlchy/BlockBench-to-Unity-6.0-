using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Denid.BBModel
{
    // Builds one Mesh per Blockbench element in element-local space
    // (vertices relative to the element origin, before element rotation —
    // the element GameObject applies both). Faces are duplicated per-vertex
    // for flat shading; triangles are grouped into one submesh per texture
    // used by the element. Texture-less free-mesh faces go to submesh slot
    // -1 (shared untextured material).
    public class MeshBuilder
    {
        // Canvas.face_order in Blockbench
        static readonly string[] FaceOrder = { "east", "west", "up", "down", "south", "north" };
        public const int DefaultMaterialSlot = -1;

        class Accumulator
        {
            public List<Vector3> verts = new List<Vector3>();
            public List<Vector3> normals = new List<Vector3>();
            public List<Vector2> uvs = new List<Vector2>();
            public List<int>[] tris;
        }

        public static Mesh BuildElementMesh(BBElement el, BBModelFile model,
            float pixelsPerUnit, out List<int> submeshTextureIndices)
        {
            var texSlots = new List<int>();
            var texSlot = new Dictionary<int, int>();
            void RegisterSlot(int t)
            {
                if (!texSlot.ContainsKey(t)) { texSlot[t] = texSlots.Count; texSlots.Add(t); }
            }

            if (el.type == "cube")
            {
                EnsureBoxUV(el);
                foreach (var kv in el.faces)
                    if (kv.Value.texture.HasValue && kv.Value.enabled)
                        RegisterSlot(kv.Value.texture.Value);
            }
            else if (el.type == "mesh")
            {
                foreach (var kv in el.meshFaces)
                    if (kv.Value.vertices.Count > 2)
                        RegisterSlot(kv.Value.texture ?? DefaultMaterialSlot);
            }

            var acc = new Accumulator { tris = new List<int>[texSlots.Count] };
            for (int i = 0; i < acc.tris.Length; i++) acc.tris[i] = new List<int>();

            if (el.type == "cube") AddCube(el, model, acc, texSlot, pixelsPerUnit);
            else AddFreeMesh(el, model, acc, texSlot, pixelsPerUnit);

            var mesh = new Mesh();
            if (acc.verts.Count > 65535)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(acc.verts);
            mesh.SetNormals(acc.normals);
            mesh.SetUVs(0, acc.uvs);
            mesh.subMeshCount = texSlots.Count;
            for (int i = 0; i < texSlots.Count; i++)
                mesh.SetTriangles(acc.tris[i], i, false);
            mesh.RecalculateBounds();
            submeshTextureIndices = texSlots;
            return mesh;
        }

        // ---- cubes ----

        // Vertex positions of each face, matching three_custom.js setShape()
        // (order: east, west, up, down, south, north; 4 verts each).
        // Corners f = from (min), t = to (max), per component.
        static Vector3[] FaceCorners(string face, Vector3 f, Vector3 t)
        {
            switch (face)
            {
                case "east": return new[] {
                    new Vector3(t.x,t.y,t.z), new Vector3(t.x,t.y,f.z),
                    new Vector3(t.x,f.y,t.z), new Vector3(t.x,f.y,f.z) };
                case "west": return new[] {
                    new Vector3(f.x,t.y,f.z), new Vector3(f.x,t.y,t.z),
                    new Vector3(f.x,f.y,f.z), new Vector3(f.x,f.y,t.z) };
                case "up": return new[] {
                    new Vector3(f.x,t.y,f.z), new Vector3(t.x,t.y,f.z),
                    new Vector3(f.x,t.y,t.z), new Vector3(t.x,t.y,t.z) };
                case "down": return new[] {
                    new Vector3(f.x,f.y,t.z), new Vector3(t.x,f.y,t.z),
                    new Vector3(f.x,f.y,f.z), new Vector3(t.x,f.y,f.z) };
                case "south": return new[] {
                    new Vector3(f.x,t.y,t.z), new Vector3(t.x,t.y,t.z),
                    new Vector3(f.x,f.y,t.z), new Vector3(t.x,f.y,t.z) };
                case "north": return new[] {
                    new Vector3(t.x,t.y,f.z), new Vector3(f.x,t.y,f.z),
                    new Vector3(t.x,f.y,f.z), new Vector3(f.x,f.y,f.z) };
            }
            return null;
        }

        // Per-vertex UVs for a quad in Blockbench pixel-UV space, in the same
        // order Canvas.updateUV assigns them (v0..v3), after face.rotation.
        static Vector2[] FaceUVs(BBFace face, float w, float h)
        {
            var arr = new Vector2[4]
            {
                new Vector2(face.uv[0], face.uv[1]),
                new Vector2(face.uv[2], face.uv[1]),
                new Vector2(face.uv[0], face.uv[3]),
                new Vector2(face.uv[2], face.uv[3]),
            };
            int rot = ((face.rotation % 360) + 360) % 360;
            while (rot > 0)
            {
                var a = arr[0];
                arr[0] = arr[2]; arr[2] = arr[3]; arr[3] = arr[1]; arr[1] = a;
                rot -= 90;
            }
            for (int i = 0; i < 4; i++)
                arr[i] = BBConvert.ConvertUV(arr[i].x, arr[i].y, w, h);
            return arr;
        }

        // If a box_uv cube has no per-face UVs stored, compute them from
        // uv_offset + element size + mirror_uv, matching Canvas.updateUV.
        class FaceUVRect
        {
            public string face;
            public float[] from;
            public float[] size;
            public FaceUVRect(string face, float fx, float fy, float sx, float sy)
            {
                this.face = face; from = new[] { fx, fy }; size = new[] { sx, sy };
            }
        }

        static void EnsureBoxUV(BBElement el)
        {
            if (!el.boxUV) return;
            Vector3 s = el.GetSize();
            var faceList = new FaceUVRect[]
            {
                new FaceUVRect("east",  0f, s.z,              s.z,  s.y),
                new FaceUVRect("west",  s.z + s.x, s.z,       s.z,  s.y),
                new FaceUVRect("up",    s.z + s.x, s.z,      -s.x, -s.z),
                new FaceUVRect("down",  s.z + 2f * s.x, 0f,  -s.x,  s.z),
                new FaceUVRect("south", 2f * s.z + s.x, s.z,  s.x,  s.y),
                new FaceUVRect("north", s.z, s.z,             s.x,  s.y),
            };
            if (el.mirrorUV)
            {
                foreach (var f in faceList)
                {
                    f.from[0] += f.size[0];
                    f.size[0] *= -1;
                }
                var tmpFrom = faceList[0].from;
                var tmpSize = faceList[0].size;
                faceList[0].from = faceList[1].from; faceList[0].size = faceList[1].size;
                faceList[1].from = tmpFrom; faceList[1].size = tmpSize;
            }
            foreach (var f in faceList)
            {
                var face = el.faces[f.face];
                face.uv[0] = f.from[0] + el.uvOffset.x;
                face.uv[1] = f.from[1] + el.uvOffset.y;
                face.uv[2] = f.from[0] + f.size[0] + el.uvOffset.x;
                face.uv[3] = f.from[1] + f.size[1] + el.uvOffset.y;
            }
        }

        static void AddCube(BBElement el, BBModelFile model, Accumulator acc,
            Dictionary<int, int> texSlot, float ppu)
        {
            Vector3 f = el.from - Vector3.one * el.inflate;
            Vector3 t = el.to + Vector3.one * el.inflate;
            // from/to are absolute in group space; convert to element-relative.
            Vector3 relF = f - el.origin;
            Vector3 relT = t - el.origin;
            Vector3 min = Vector3.Min(relF, relT);
            Vector3 max = Vector3.Max(relF, relT);

            foreach (var faceName in FaceOrder)
            {
                if (!el.faces.TryGetValue(faceName, out var face) ||
                    !face.texture.HasValue || !face.enabled)
                    continue;
                var tex = face.texture.Value >= 0 && face.texture.Value < model.textures.Count
                    ? model.textures[face.texture.Value] : null;
                model.TextureSizeForFace(tex, out float uw, out float uh);
                var uvs = FaceUVs(face, uw, uh);
                var corners = FaceCorners(faceName, min, max);
                int slot = texSlot[face.texture.Value];
                AddQuad(acc, corners, uvs, ppu, slot);
            }
        }

        static void AddQuad(Accumulator acc, Vector3[] bbCorners, Vector2[] uvs,
            float ppu, int slot)
        {
            int baseIdx = acc.verts.Count;
            var verts = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = BBConvert.ConvertPosition(bbCorners[i], ppu);
                verts[i] = p;
                acc.verts.Add(verts[i]);
                acc.uvs.Add(uvs[i]);
            }
            // Blockbench emits (0,2,1),(2,3,1); the X mirror reverses winding,
            // so use (0,1,2),(2,1,3) in Unity.
            acc.tris[slot].Add(baseIdx + 0);
            acc.tris[slot].Add(baseIdx + 1);
            acc.tris[slot].Add(baseIdx + 2);
            acc.tris[slot].Add(baseIdx + 2);
            acc.tris[slot].Add(baseIdx + 1);
            acc.tris[slot].Add(baseIdx + 3);

            Vector3 n = Vector3.Cross(verts[1] - verts[0], verts[2] - verts[0]).normalized;
            for (int i = 0; i < 4; i++) acc.normals.Add(n);
        }

        // ---- free meshes ----

        // Replicates MeshFace.getSortedVertices(): reorders quad vertex keys so
        // the (0,1,2),(0,2,3) triangulation uses the correct diagonal.
        public static List<string> GetSortedVertices(BBMeshFace face, Dictionary<string, Vector3> vertices)
        {
            var v = face.vertices;
            if (v.Count < 4) return new List<string>(v);

            bool Test(Vector3 base1, Vector3 base2, Vector3 top, Vector3 check)
            {
                // Closest point on the (unclamped) line base1->base2 to top,
                // matching THREE.Line3.closestPointToPoint(target, false).
                Vector3 dir = (base2 - base1);
                float len2 = dir.sqrMagnitude;
                Vector3 onLine = len2 > 0
                    ? base1 + dir * (Vector3.Dot(top - base1, dir) / len2)
                    : base1;
                Vector3 normal = onLine - top;
                // plane through base2 with that normal; distance of check
                return Vector3.Dot(normal, check - base2) > 0;
            }
            Vector3 P(string key) => vertices.TryGetValue(key, out var p) ? p : Vector3.zero;

            if (Test(P(v[1]), P(v[2]), P(v[0]), P(v[3])))
                return new List<string> { v[2], v[0], v[1], v[3] };
            if (Test(P(v[0]), P(v[1]), P(v[2]), P(v[3])))
                return new List<string> { v[0], v[2], v[1], v[3] };
            return new List<string>(v);
        }

        static void AddFreeMesh(BBElement el, BBModelFile model, Accumulator acc,
            Dictionary<int, int> texSlot, float ppu)
        {
            foreach (var kv in el.meshFaces)
            {
                var face = kv.Value;
                if (face.vertices.Count <= 2) continue;
                int slot = texSlot[face.texture ?? DefaultMaterialSlot];

                if (face.vertices.Count == 3)
                {
                    int baseIdx = acc.verts.Count;
                    var verts = new Vector3[3];
                    for (int i = 0; i < 3; i++)
                    {
                        var vkey = face.vertices[i];
                        Vector3 bb = el.vertices.TryGetValue(vkey, out var p) ? p : Vector3.zero;
                        Vector3 pu = BBConvert.ConvertPosition(bb, ppu);
                        verts[i] = pu;
                        acc.verts.Add(verts[i]);
                        acc.uvs.Add(face.uv.TryGetValue(vkey, out var uv)
                            ? FaceUVFromPixel(uv, face.texture, model) : Vector2.zero);
                    }
                    // Reverse winding for the mirror.
                    acc.tris[slot].Add(baseIdx + 0);
                    acc.tris[slot].Add(baseIdx + 2);
                    acc.tris[slot].Add(baseIdx + 1);
                    Vector3 n = Vector3.Cross(verts[1] - verts[0], verts[2] - verts[0]).normalized;
                    for (int i = 0; i < 3; i++) acc.normals.Add(-n);
                }
                else if (face.vertices.Count == 4)
                {
                    var sorted = GetSortedVertices(face, el.vertices);
                    int baseIdx = acc.verts.Count;
                    var localIndex = new Dictionary<string, int>();
                    var verts = new Vector3[4];
                    for (int i = 0; i < 4; i++)
                    {
                        var vkey = face.vertices[i];
                        localIndex[vkey] = i;
                        Vector3 bb = el.vertices.TryGetValue(vkey, out var p) ? p : Vector3.zero;
                        Vector3 pu = BBConvert.ConvertPosition(bb, ppu);
                        verts[i] = pu;
                        acc.verts.Add(verts[i]);
                        acc.uvs.Add(face.uv.TryGetValue(vkey, out var uv)
                            ? FaceUVFromPixel(uv, face.texture, model) : Vector2.zero);
                    }
                    // Blockbench triangulates (s0,s1,s2),(s0,s2,s3); reversed for the mirror.
                    int s0 = baseIdx + localIndex[sorted[0]];
                    int s1 = baseIdx + localIndex[sorted[1]];
                    int s2 = baseIdx + localIndex[sorted[2]];
                    int s3 = baseIdx + localIndex[sorted[3]];
                    acc.tris[slot].Add(s0); acc.tris[slot].Add(s2); acc.tris[slot].Add(s1);
                    acc.tris[slot].Add(s0); acc.tris[slot].Add(s3); acc.tris[slot].Add(s2);
                    Vector3 n = Vector3.Cross(
                        verts[localIndex[sorted[1]]] - verts[localIndex[sorted[0]]],
                        verts[localIndex[sorted[2]]] - verts[localIndex[sorted[0]]]).normalized;
                    for (int i = 0; i < 4; i++) acc.normals.Add(-n);
                }
            }
        }

        static Vector2 FaceUVFromPixel(Vector2 uvPx, int? texIndex, BBModelFile model)
        {
            var tex = texIndex.HasValue && texIndex.Value >= 0 && texIndex.Value < model.textures.Count
                ? model.textures[texIndex.Value] : null;
            model.TextureSizeForFace(tex, out float w, out float h);
            return BBConvert.ConvertUV(uvPx.x, uvPx.y, w, h);
        }
    }
}
