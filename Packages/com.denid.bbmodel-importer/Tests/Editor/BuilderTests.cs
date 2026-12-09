using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Denid.BBModel.Tests
{
    public class ConversionTests
    {
        [Test]
        public void PositionMirrorsXAndScales()
        {
            Assert.AreEqual(new Vector3(-1, 2, 3), BBConvert.ConvertPosition(new Vector3(16, 32, 48), 16));
        }

        static Quaternion ExpectedViaMatrix(Vector3 e)
        {
            // Independent check: build the bb rotation matrix (RH, X first)
            // then conjugate by the X-mirror.
            var m = BBConvert.BBRotationMatrix(e);
            for (int i = 0; i < 3; i++) { m[0, i] = -m[0, i]; m[i, 0] = -m[i, 0]; }
            return Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1));
        }

        static void AssertQuat(Quaternion a, Quaternion b, string msg)
        {
            Assert.Less(1f - Mathf.Abs(Quaternion.Dot(a, b)), 1e-5f, msg);
        }

        [Test] public void RotationX() => AssertQuat(BBConvert.ConvertRotation(new Vector3(30, 0, 0)), ExpectedViaMatrix(new Vector3(30, 0, 0)), "x");
        [Test] public void RotationY() => AssertQuat(BBConvert.ConvertRotation(new Vector3(0, 45, 0)), ExpectedViaMatrix(new Vector3(0, 45, 0)), "y");
        [Test] public void RotationZ() => AssertQuat(BBConvert.ConvertRotation(new Vector3(0, 0, 60)), ExpectedViaMatrix(new Vector3(0, 0, 60)), "z");
        [Test] public void RotationCombinedZYX() => AssertQuat(BBConvert.ConvertRotation(new Vector3(20, 40, 70)), ExpectedViaMatrix(new Vector3(20, 40, 70)), "zyx");

        [Test]
        public void RotationYFlipsSignUnderMirror()
        {
            // bb Ry(90): x_hat -> -z_hat. In unity this is AngleAxis(-90, up).
            var q = BBConvert.ConvertRotation(new Vector3(0, 90, 0));
            AssertQuat(q, Quaternion.AngleAxis(-90, Vector3.up), "y sign");
            var qx = BBConvert.ConvertRotation(new Vector3(90, 0, 0));
            AssertQuat(qx, Quaternion.AngleAxis(90, Vector3.right), "x sign");
            var qz = BBConvert.ConvertRotation(new Vector3(0, 0, 90));
            AssertQuat(qz, Quaternion.AngleAxis(-90, Vector3.forward), "z sign");
        }
    }

    public class ParserTests
    {
        static string FixturePath(string name) => Path.Combine(Application.dataPath,
            "..", "Packages", "com.denid.bbmodel-importer", "Tests", "Editor", "Fixtures", name);

        static BBModelFile LoadFixture(string name)
        {
            string path = FixturePath(name);
            return BBModelParser.Load(File.ReadAllText(path));
        }

        [Test]
        public void V4AndV5ParseEquivalently()
        {
            var v4 = LoadFixture("nested_v4.bbmodel");
            var v5 = LoadFixture("nested_v5.bbmodel");

            Assert.AreEqual(2, v4.allGroups.Count);
            Assert.AreEqual(2, v5.allGroups.Count);
            Assert.AreEqual("g1", v5.groupsByUuid["g1uuid"].name);
            Assert.AreEqual("g2", v5.groupsByUuid["g2uuid"].name);
            Assert.AreEqual("g1", v4.groupsByUuid["g1uuid"].name);
            Assert.AreEqual("g2", v4.groupsByUuid["g2uuid"].name);

            foreach (var m in new[] { v4, v5 })
            {
                Assert.AreEqual(new Vector3(8, 0, 0), m.groupsByUuid["g1uuid"].origin);
                Assert.AreEqual(new Vector3(8, 16, 0), m.groupsByUuid["g2uuid"].origin);
                var g2 = m.groupsByUuid["g2uuid"];
                Assert.AreSame(m.groupsByUuid["g1uuid"], g2.parent);
                Assert.AreSame(m.elementsByUuid["c2uuid"], g2.children[0]);
            }
        }
    }

    public class MeshBuilderTests
    {
        GameObject root;
        BBModelFile model;
        SkeletonBuilder skeleton;
        readonly List<Mesh> meshes = new List<Mesh>();

        static string FixturePath(string name) => Path.Combine(Application.dataPath,
            "..", "Packages", "com.denid.bbmodel-importer", "Tests", "Editor", "Fixtures", name);

        void BuildFixture(string name, float ppu = 16f)
        {
            string path = FixturePath(name);
            model = BBModelParser.Load(File.ReadAllText(path));
            root = new GameObject("test_root");
            skeleton = new SkeletonBuilder(ppu);
            skeleton.Build(root.transform, model);
        }

        Transform ElementGO(string uuid) =>
            skeleton.elementObjects[model.elementsByUuid[uuid]];

        Mesh ElementMesh(string uuid, out List<int> texIndices, float ppu = 16f)
        {
            var el = model.elementsByUuid[uuid];
            var m = MeshBuilder.BuildElementMesh(el, model, ppu, out texIndices);
            meshes.Add(m);
            return m;
        }

        Vector3[] WorldVerts(string uuid, Mesh mesh)
        {
            var l2w = ElementGO(uuid).localToWorldMatrix;
            return mesh.vertices.Select(v => l2w.MultiplyPoint3x4(v)).ToArray();
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) Object.DestroyImmediate(root);
            foreach (var m in meshes) if (m != null) Object.DestroyImmediate(m);
            meshes.Clear();
        }

        [Test]
        public void UnitCubeBoundsAndNormals()
        {
            BuildFixture("unitcube_v5.bbmodel");
            var mesh = ElementMesh("cube1uuid", out var tex);
            Assert.AreEqual(new[] { 0 }, tex);
            var verts = WorldVerts("cube1uuid", mesh);
            var min = verts.Aggregate(Vector3.Min);
            var max = verts.Aggregate(Vector3.Max);
            AssertVector(min, new Vector3(-1, 0, 0));
            AssertVector(max, new Vector3(0, 1, 1));
            Assert.AreEqual(36, Enumerable.Range(0, mesh.subMeshCount).Sum(i => mesh.GetTriangles(i).Length));
            Assert.AreEqual(24, mesh.vertexCount);

            // Check each face's normal agrees with its winding and points outward.
            var l2w = ElementGO("cube1uuid").localToWorldMatrix;
            Vector3 center = (min + max) / 2f;
            var tris = mesh.GetTriangles(0);
            var normals = mesh.normals;
            var local = mesh.vertices;
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = l2w.MultiplyPoint3x4(local[tris[t]]);
                Vector3 c = l2w.MultiplyPoint3x4(local[tris[t + 1]]);
                Vector3 d = l2w.MultiplyPoint3x4(local[tris[t + 2]]);
                Vector3 wound = Vector3.Cross(c - a, d - a).normalized;
                Vector3 n = l2w.MultiplyVector(normals[tris[t]]).normalized;
                Assert.Less((wound - n).magnitude, 1e-3f, "normal/winding mismatch");
                Vector3 faceCenter = (a + c + d) / 3f;
                Assert.Greater(Vector3.Dot(n, faceCenter - center), 0, "normal points inward");
            }
        }

        [Test]
        public void NorthFaceUVs()
        {
            BuildFixture("unitcube_v5.bbmodel");
            var mesh = ElementMesh("cube1uuid", out _);
            // north face = last face in Canvas.face_order => verts 20..23
            var uv = mesh.uv;
            // uv rect [0,0,16,16] on a 16x16 texture => full [0,1]
            for (int i = 20; i < 24; i++)
            {
                Assert.That(uv[i].x, Is.InRange(0f, 1f));
                Assert.That(uv[i].y, Is.InRange(0f, 1f));
            }
            var set = new HashSet<Vector2>();
            for (int i = 20; i < 24; i++) set.Add(uv[i]);
            Assert.IsTrue(set.Contains(new Vector2(0, 1)), "top-left");
            Assert.IsTrue(set.Contains(new Vector2(1, 1)), "top-right");
            Assert.IsTrue(set.Contains(new Vector2(0, 0)), "bottom-left");
            Assert.IsTrue(set.Contains(new Vector2(1, 0)), "bottom-right");
        }

        [Test]
        public void RotatedFaceUVs()
        {
            BuildFixture("uv_v5.bbmodel");
            var m1 = ElementMesh("uvcube1", out _);
            // cube1 north (4 verts, normal -z): uv rect [2,4,10,8] rotated 90 ->
            // normalized /16, v flipped.
            var normals = m1.normals; var uvs = m1.uv;
            var northIdx = Enumerable.Range(0, m1.vertexCount)
                .Where(i => normals[i].z < -0.9f).ToArray();
            Assert.AreEqual(4, northIdx.Length);
            var expected = new[]
            {
                new Vector2(2f / 16, 1f - 8f / 16), new Vector2(2f / 16, 1f - 4f / 16),
                new Vector2(10f / 16, 1f - 8f / 16), new Vector2(10f / 16, 1f - 4f / 16),
            };
            foreach (var e in expected)
                Assert.IsTrue(northIdx.Any(i => (uvs[i] - e).magnitude < 1e-4f), $"missing uv {e}");
        }

        [Test]
        public void MirroredRectUVs()
        {
            BuildFixture("uv_v5.bbmodel");
            var m2 = ElementMesh("uvcube2", out _);
            // cube2 north face rect [10,4,2,8] mirrored in x.
            var northIdx = Enumerable.Range(0, m2.vertexCount)
                .Where(i => m2.normals[i].z < -0.9f).ToArray();
            Assert.AreEqual(4, northIdx.Length);
            var expected = new[]
            {
                new Vector2(10f / 16, 1f - 4f / 16), new Vector2(10f / 16, 1f - 8f / 16),
                new Vector2(2f / 16, 1f - 4f / 16), new Vector2(2f / 16, 1f - 8f / 16),
            };
            foreach (var e in expected)
                Assert.IsTrue(northIdx.Any(i => (m2.uv[i] - e).magnitude < 1e-4f), $"missing uv {e}");
        }

        [Test]
        public void SubmeshCountMatchesElementTextures()
        {
            BuildFixture("uv_v5.bbmodel");
            var m1 = ElementMesh("uvcube1", out var tex1);
            var m2 = ElementMesh("uvcube2", out var tex2);
            // cube1 uses textures 0 and 1; cube2 uses only texture 0.
            Assert.AreEqual(2, m1.subMeshCount);
            Assert.AreEqual(2, tex1.Count);
            Assert.AreEqual(1, m2.subMeshCount);
            Assert.AreEqual(new[] { 0 }, tex2);
        }

        [Test]
        public void RotatedCubeVerticesMatchConversion()
        {
            BuildFixture("rotated_v5.bbmodel");
            var go = ElementGO("rcuuid");
            // Element rotation is on the GameObject, not the mesh.
            AssertQuat(go.localRotation, BBConvert.ConvertRotation(new Vector3(0, 22.5f, 0)), "element rotation");
            var mesh = ElementMesh("rcuuid", out _);
            var verts = WorldVerts("rcuuid", mesh);

            // Expected: bb corner -> rotate Ry(22.5) about origin (8,8,8) -> convert.
            float rad = 22.5f * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            Vector3 o = new Vector3(8, 8, 8);
            Vector3 corner = new Vector3(0, 0, 0); // from-corner
            Vector3 rel = corner - o;
            Vector3 rotated = new Vector3(c * rel.x + s * rel.z, rel.y, -s * rel.x + c * rel.z);
            Vector3 expected = BBConvert.ConvertPosition(rotated + o, 16f);
            Assert.IsTrue(verts.Any(v => (v - expected).magnitude < 1e-4f),
                $"expected vertex {expected} not found");
        }

        [Test]
        public void QuadTriangulates()
        {
            BuildFixture("meshquad_v5.bbmodel");
            var mesh = ElementMesh("quaduuid", out _);
            Assert.AreEqual(4, mesh.vertexCount);
            Assert.AreEqual(6, mesh.GetTriangles(0).Length);
            var verts = WorldVerts("quaduuid", mesh);
            Assert.IsTrue(verts.Any(v => (v - new Vector3(-1, 1, 0)).magnitude < 1e-4f));
            Assert.IsTrue(verts.Any(v => (v - new Vector3(0, 1, 0)).magnitude < 1e-4f));
        }

        [Test]
        public void NestedGroupHierarchy()
        {
            BuildFixture("nested_v5.bbmodel");
            var g1 = skeleton.nodeTransforms["g1uuid"];
            var g2 = skeleton.nodeTransforms["g2uuid"];
            Assert.NotNull(g1); Assert.NotNull(g2);
            // Groups sit directly under the model root — no "Root" node.
            Assert.AreEqual(root.transform, g1.parent);
            Assert.AreEqual(g1, g2.parent);
            Assert.IsNull(root.transform.Find("Root"));
            // Group GameObjects are empty.
            Assert.IsNull(g1.GetComponent<MeshRenderer>());
            Assert.IsNull(g2.GetComponent<MeshRenderer>());
            AssertVector(g1.localPosition, new Vector3(-0.5f, 0, 0));
            AssertVector(g2.localPosition, new Vector3(0, 1, 0));

            // Element c2 lives under g2; its local origin delta is zero
            // (element origin == group origin).
            var c2go = ElementGO("c2uuid");
            Assert.AreEqual(g2, c2go.parent);
            AssertVector(c2go.localPosition, Vector3.zero);
            var mesh = ElementMesh("c2uuid", out _);
            var verts = WorldVerts("c2uuid", mesh);
            // bb (0,16,0) -> local (-8,0,0) -> unity (0.5,0,0); g2 world pos is
            // (-0.5,1,0), so the world vertex is (0,1,0).
            Assert.IsTrue(verts.Any(v => (v - new Vector3(0f, 1f, 0f)).magnitude < 1e-4f));
        }

        [Test]
        public void ExportFalseGroupProducesNoObjects()
        {
            BuildFixture("exportfalse_v5.bbmodel");
            // No GameObject for the group or its child element at all.
            Assert.IsNull(root.transform.Find("g1"));
            Assert.IsFalse(skeleton.nodeTransforms.ContainsKey("g1uuid"));
            Assert.IsFalse(skeleton.elementObjects.ContainsKey(model.elementsByUuid["chuuid"]));
            Assert.IsTrue(skeleton.elementObjects.ContainsKey(model.elementsByUuid["cruuid"]));
        }

        static void AssertVector(Vector3 actual, Vector3 expected, float eps = 1e-4f)
        {
            Assert.Less((actual - expected).magnitude, eps, $"expected {expected}, got {actual}");
        }

        static void AssertQuat(Quaternion a, Quaternion b, string msg)
        {
            Assert.Less(1f - Mathf.Abs(Quaternion.Dot(a, b)), 1e-5f, msg);
        }

        [Test]
        public void FrameTimeOneOnSingleFrameTextureDoesNotCount()
        {
            // Blockbench writes frame_time:1 on every texture; a square image
            // with square UV space is still one frame.
            Assert.AreEqual(1, TextureBuilder.FrameCount(16, 16, 16, 16));
            Assert.AreEqual(1, TextureBuilder.FrameCount(64, 64, 16, 16));
        }

        [Test]
        public void TallTextureCountsFrames()
        {
            // 16x48 image with 16x16 UV space = 3 stacked frames.
            Assert.AreEqual(3, TextureBuilder.FrameCount(16, 48, 16, 16));
            Assert.AreEqual(1, TextureBuilder.FrameCount(16, 48, 16, 48));
            Assert.AreEqual(2, TextureBuilder.FrameCount(32, 48, 16, 16));
            Assert.AreEqual(1, TextureBuilder.FrameCount(0, 0, 16, 16));
        }
    }
}
