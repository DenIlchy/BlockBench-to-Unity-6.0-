using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Denid.BBModel
{
    // Parsed representation of a .bbmodel file. Handles both format_version < 5
    // (groups inline in the outliner) and >= 5 (groups in top-level "groups",
    // outliner holds {uuid, children} nodes and element uuid strings).
    public class BBModelFile
    {
        public string formatVersion;
        public Vector2 resolution = new Vector2(16, 16);
        public List<BBTexture> textures = new List<BBTexture>();
        public List<BBElement> elements = new List<BBElement>();
        public List<BBAnimation> animations = new List<BBAnimation>();
        // Root-level children of the outliner (groups or elements).
        public List<object> outlinerRoot = new List<object>();
        public Dictionary<string, BBElement> elementsByUuid = new Dictionary<string, BBElement>();
        public Dictionary<string, BBGroup> groupsByUuid = new Dictionary<string, BBGroup>();
        public List<BBGroup> allGroups = new List<BBGroup>();
        // uuid -> parent group (null = top level)
        public Dictionary<string, BBGroup> groupParents = new Dictionary<string, BBGroup>();
        // element -> containing group (null = root bone)
        public Dictionary<BBElement, BBGroup> elementParents = new Dictionary<BBElement, BBGroup>();

        public int TextureSizeForFace(BBTexture tex, out float w, out float h)
        {
            if (tex != null && tex.uvWidth > 0 && tex.uvHeight > 0)
            {
                w = tex.uvWidth;
                h = tex.uvHeight;
                return 0;
            }
            w = resolution.x > 0 ? resolution.x : 16;
            h = resolution.y > 0 ? resolution.y : 16;
            return 0;
        }
    }

    public class BBTexture
    {
        public int index;
        public string uuid;
        public string name;
        public string source;      // data URI
        public string path;        // absolute-ish path
        public string relativePath;
        public float uvWidth;      // per-texture UV space width (0 = use project resolution)
        public float uvHeight;
        public float frameTime;    // >0 => animated texture strip
        public int width, height;  // pixel size of the image if embedded
    }

    public class BBFace
    {
        public float[] uv = { 0, 0, 0, 0 }; // x1, y1, x2, y2 in texture pixels
        public int rotation;                // 0 / 90 / 180 / 270
        public int? texture;                // index into textures; null = face disabled
        public bool enabled = true;
    }

    public class BBMeshFace
    {
        public List<string> vertices = new List<string>();
        public Dictionary<string, Vector2> uv = new Dictionary<string, Vector2>();
        public int? texture;
    }

    public class BBElement
    {
        public string uuid;
        public string name;
        public string type; // cube, mesh, locator, null_object, texture_mesh, ...
        public Vector3 from, to, origin;
        public Vector3 rotation;
        public bool hasRotation;
        public float inflate;
        public bool boxUV;
        public Vector2 uvOffset;
        public bool mirrorUV;
        public bool export = true;
        public bool visibility = true;
        public int color;

        // cubes
        public Dictionary<string, BBFace> faces = new Dictionary<string, BBFace>();
        // free meshes
        public Dictionary<string, Vector3> vertices = new Dictionary<string, Vector3>();
        public Dictionary<string, BBMeshFace> meshFaces = new Dictionary<string, BBMeshFace>();
        public Vector3 GetSize()
        {
            Vector3 s = to - from;
            return new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        }
    }

    public class BBGroup
    {
        public string uuid;
        public string name;
        public Vector3 origin;
        public Vector3 rotation;
        public bool export = true;
        public List<object> children = new List<object>(); // BBGroup or BBElement
        public BBGroup parent;
    }

    // One data point of an "effects" keyframe (sound/particle/timeline
    // channels; js/animations/timeline_animators.js EffectAnimator).
    public class BBEffectPoint
    {
        public string effect = "";
        public string file = "";
        public string locator = "";
        public string script = "";
    }

    public class BBKeyframe
    {
        public string channel;       // position / rotation / scale
        public float time;
        public string interpolation = "linear"; // linear, step, catmullrom, bezier
        // Each entry: arriving/leaving data point; values may be NaN for
        // non-constant Molang (treated as 0 with a warning downstream).
        public List<Vector3> dataPoints = new List<Vector3>();
        public List<BBEffectPoint> effectPoints = new List<BBEffectPoint>();
        public bool hasNonConstantMolang;
        public Vector3 bezierLeftTime = new Vector3(-0.1f, -0.1f, -0.1f);
        public Vector3 bezierRightTime = new Vector3(0.1f, 0.1f, 0.1f);
        public Vector3 bezierLeftValue;
        public Vector3 bezierRightValue;

        public Vector3 Arriving => dataPoints.Count > 0 ? dataPoints[0] : Vector3.zero;
        public Vector3 Leaving => dataPoints.Count > 1 ? dataPoints[dataPoints.Count - 1] : Arriving;
    }

    public class BBAnimation
    {
        public string uuid;
        public string name;
        public string loop;   // once, loop, hold
        public float length;
        // animator uuid (group or element uuid) -> channel -> sorted keyframes
        public Dictionary<string, Dictionary<string, List<BBKeyframe>>> animators =
            new Dictionary<string, Dictionary<string, List<BBKeyframe>>>();
    }

    public static class BBModelParser
    {
        public static BBModelFile Load(string json, Action<string> warn = null)
        {
            warn = warn ?? (msg => Debug.LogWarning(msg));
            var root = JObject.Parse(json);
            var model = new BBModelFile();

            var meta = root["meta"] as JObject;
            string fv = meta?["format_version"]?.ToString() ?? meta?["format"]?.ToString() ?? "5.0";
            model.formatVersion = fv;
            bool v5OrNewer = CompareVersion(fv, "5.0") >= 0;
            if (CompareVersion(fv, "6.0") >= 0)
                warn($"[BBModel] format_version {fv} is newer than the versions this importer was written for; attempting import anyway.");

            var resolution = root["resolution"] as JObject;
            if (resolution != null)
                model.resolution = new Vector2((float?)resolution["width"] ?? 16, (float?)resolution["height"] ?? 16);

            // --- textures ---
            int texIndex = 0;
            foreach (var t in root["textures"] ?? new JArray())
            {
                var tex = new BBTexture
                {
                    index = texIndex++,
                    uuid = (string)t["uuid"],
                    name = (string)t["name"] ?? $"texture_{texIndex - 1}",
                    source = (string)t["source"],
                    path = (string)t["path"],
                    relativePath = (string)t["relative_path"],
                    uvWidth = (float?)t["uv_width"] ?? 0,
                    uvHeight = (float?)t["uv_height"] ?? 0,
                    frameTime = (float?)t["frame_time"] ?? 0,
                    width = (int?)t["width"] ?? 0,
                    height = (int?)t["height"] ?? 0,
                };
                model.textures.Add(tex);
            }

            // --- elements ---
            foreach (var e in root["elements"] ?? new JArray())
            {
                var el = ParseElement(e as JObject, model);
                if (el == null) continue;
                model.elements.Add(el);
                if (el.uuid != null) model.elementsByUuid[el.uuid] = el;
            }

            // --- groups (v5+: top-level "groups" array, possibly nested) ---
            var inlineGroupData = new Dictionary<string, JObject>();
            if (v5OrNewer)
            {
                foreach (var g in root["groups"] ?? new JArray())
                    CollectGroupData(g as JObject, inlineGroupData);
            }

            // --- outliner ---
            foreach (var node in root["outliner"] ?? new JArray())
            {
                object child = ParseOutlinerNode(node, model, inlineGroupData, null);
                if (child != null) model.outlinerRoot.Add(child);
            }

            // --- animations ---
            bool pre5 = CompareVersion(fv, "5.0") < 0;
            foreach (var a in root["animations"] ?? new JArray())
            {
                var anim = ParseAnimation(a as JObject, pre5);
                if (anim != null) model.animations.Add(anim);
            }

            return model;
        }

        static void CollectGroupData(JObject g, Dictionary<string, JObject> map)
        {
            if (g == null) return;
            var uuid = (string)g["uuid"];
            if (uuid != null) map[uuid] = g;
            // v5 may still nest full group objects inside a group's children
            foreach (var c in g["children"] ?? new JArray())
            {
                if (c is JObject co) CollectGroupData(co, map);
            }
        }

        static object ParseOutlinerNode(JToken node, BBModelFile model,
            Dictionary<string, JObject> groupData, BBGroup parent)
        {
            if (node is JValue || node is JToken && node.Type == JTokenType.String)
            {
                string uuid = (string)node;
                if (model.elementsByUuid.TryGetValue(uuid, out var el))
                {
                    model.elementParents[el] = parent;
                    return el;
                }
                return null;
            }
            if (node is JObject obj)
            {
                string uuid = (string)obj["uuid"];
                JObject data = obj;
                if (uuid != null && groupData.TryGetValue(uuid, out var gd))
                    data = gd;
                // A node without children/name is just a uuid reference.
                if (data == null) return null;

                var group = new BBGroup
                {
                    uuid = uuid ?? Guid.NewGuid().ToString(),
                    name = (string)data["name"] ?? "group",
                    origin = ParseVec3(data["origin"]),
                    rotation = ParseVec3(data["rotation"]),
                    export = (bool?)data["export"] ?? true,
                    parent = parent,
                };
                model.groupsByUuid[group.uuid] = group;
                model.allGroups.Add(group);
                // The outliner node is authoritative for hierarchy; the group
                // entry (v5) only carries name/origin/rotation/etc.
                foreach (var c in obj["children"] ?? new JArray())
                {
                    object child = ParseOutlinerNode(c, model, groupData, group);
                    if (child != null)
                    {
                        group.children.Add(child);
                        if (child is BBGroup cg) model.groupParents[cg.uuid] = group;
                    }
                }
                return group;
            }
            return null;
        }

        static int? ParseTextureRef(JToken token, BBModelFile model)
        {
            if (token == null || token.Type == JTokenType.Null) return null;
            if (token.Type == JTokenType.Integer) return (int)token;
            string uuid = token.ToString();
            var tex = model?.textures.Find(t => t.uuid == uuid);
            return tex?.index;
        }

        static BBElement ParseElement(JObject e, BBModelFile model)
        {
            if (e == null) return null;
            var el = new BBElement
            {
                uuid = (string)e["uuid"] ?? Guid.NewGuid().ToString(),
                name = (string)e["name"] ?? "element",
                type = (string)e["type"] ?? "cube",
                from = ParseVec3(e["from"]),
                to = ParseVec3(e["to"]),
                origin = ParseVec3(e["origin"]),
                inflate = (float?)e["inflate"] ?? 0,
                boxUV = (bool?)e["box_uv"] ?? false,
                uvOffset = new Vector2(
                    (float?)(e["uv_offset"] as JArray)?[0] ?? 0,
                    (float?)(e["uv_offset"] as JArray)?[1] ?? 0),
                mirrorUV = (bool?)e["mirror_uv"] ?? false,
                export = (bool?)e["export"] ?? true,
                visibility = (bool?)e["visibility"] ?? true,
                color = (int?)e["color"] ?? 0,
            };
            var rot = e["rotation"] as JArray;
            if (rot != null)
            {
                el.rotation = ParseVec3(rot);
                el.hasRotation = el.rotation.sqrMagnitude > 0.0001f;
            }

            if (el.type == "cube")
            {
                var faces = e["faces"] as JObject;
                if (faces != null)
                {
                    foreach (var dir in new[] { "north", "east", "south", "west", "up", "down" })
                    {
                        var f = faces[dir] as JObject;
                        var face = new BBFace();
                        if (f != null)
                        {
                            var uv = f["uv"] as JArray;
                            if (uv != null && uv.Count >= 4)
                                for (int i = 0; i < 4; i++) face.uv[i] = (float)uv[i];
                            face.rotation = (int?)f["rotation"] ?? 0;
                            face.texture = ParseTextureRef(f["texture"], model);
                            face.enabled = (bool?)f["enabled"] ?? true;
                        }
                        else
                        {
                            face.texture = null;
                        }
                        el.faces[dir] = face;
                    }
                }
            }
            else if (el.type == "mesh")
            {
                var verts = e["vertices"] as JObject;
                if (verts != null)
                    foreach (var kv in verts)
                        el.vertices[kv.Key] = ParseVec3(kv.Value);
                var faces = e["faces"] as JObject;
                if (faces != null)
                {
                    foreach (var kv in faces)
                    {
                        var f = kv.Value as JObject;
                        if (f == null) continue;
                        var mf = new BBMeshFace();
                        foreach (var v in f["vertices"] ?? new JArray())
                            mf.vertices.Add((string)v);
                        var uv = f["uv"] as JObject;
                        if (uv != null)
                            foreach (var ukv in uv)
                            {
                                var uvArr = ukv.Value as JArray;
                                if (uvArr != null && uvArr.Count >= 2)
                                    mf.uv[ukv.Key] = new Vector2((float)uvArr[0], (float)uvArr[1]);
                            }
                        mf.texture = ParseTextureRef(f["texture"], model);
                        el.meshFaces[kv.Key] = mf;
                    }
                }
            }
            return el;
        }

        static BBAnimation ParseAnimation(JObject a, bool pre5)
        {
            if (a == null) return null;
            var anim = new BBAnimation
            {
                uuid = (string)a["uuid"] ?? Guid.NewGuid().ToString(),
                name = (string)a["name"] ?? "animation",
                loop = (string)a["loop"] ?? "once",
                length = (float?)a["length"] ?? 0,
            };
            var animators = a["animators"] as JObject;
            if (animators == null) return anim;
            foreach (var kv in animators)
            {
                var animator = kv.Value as JObject;
                if (animator == null) continue;
                var channels = new Dictionary<string, List<BBKeyframe>>();
                foreach (var kfTok in animator["keyframes"] ?? new JArray())
                {
                    var kf = ParseKeyframe(kfTok as JObject, pre5);
                    if (kf == null) continue;
                    if (!channels.TryGetValue(kf.channel, out var list))
                        channels[kf.channel] = list = new List<BBKeyframe>();
                    list.Add(kf);
                }
                foreach (var list in channels.Values)
                    list.Sort((x, y) => x.time.CompareTo(y.time));
                anim.animators[kv.Key] = channels;
            }
            return anim;
        }

        static BBKeyframe ParseKeyframe(JObject k, bool pre5)
        {
            if (k == null) return null;
            var kf = new BBKeyframe
            {
                channel = (string)k["channel"] ?? "position",
                time = (float?)k["time"] ?? 0,
                interpolation = (string)k["interpolation"] ?? "linear",
            };
            foreach (var dpTok in k["data_points"] ?? new JArray())
            {
                var dp = dpTok as JObject;
                kf.effectPoints.Add(new BBEffectPoint
                {
                    effect = (string)dp?["effect"] ?? "",
                    file = (string)dp?["file"] ?? "",
                    locator = (string)dp?["locator"] ?? "",
                    script = (string)dp?["script"] ?? "",
                });
                var v = Vector3.zero;
                bool isScale = kf.channel == "scale";
                for (int i = 0; i < 3; i++)
                {
                    string axis = i == 0 ? "x" : i == 1 ? "y" : "z";
                    JToken tok = dp?[axis];
                    v[i] = ParseMolangNumber(tok, out bool nonConst);
                    if (nonConst) kf.hasNonConstantMolang = true;
                    else if (isScale && (tok == null || tok.Type == JTokenType.Null)) v[i] = 1f;
                }
                kf.dataPoints.Add(v);
            }
            if (kf.dataPoints.Count == 0)
                kf.dataPoints.Add(kf.channel == "scale" ? Vector3.one : Vector3.zero);

            kf.bezierLeftTime = ParseVec3(k["bezier_left_time"], kf.bezierLeftTime);
            kf.bezierRightTime = ParseVec3(k["bezier_right_time"], kf.bezierRightTime);
            kf.bezierLeftValue = ParseVec3(k["bezier_left_value"]);
            kf.bezierRightValue = ParseVec3(k["bezier_right_value"]);

            if (pre5)
                ApplyPre5KeyframeConversion(kf);
            return kf;
        }

        // Blockbench < 5.0 stored keyframe position X and rotation X/Y with
        // inverted sign conventions. On load Blockbench negates them
        // (js/io/formats/bbmodel.js, invertMolang). Replicate that here.
        static void ApplyPre5KeyframeConversion(BBKeyframe kf)
        {
            bool posOrRot = kf.channel == "position" || kf.channel == "rotation";
            bool rot = kf.channel == "rotation";
            for (int i = 0; i < kf.dataPoints.Count; i++)
            {
                var dp = kf.dataPoints[i];
                if (posOrRot) dp.x = -dp.x;
                if (rot) dp.y = -dp.y;
                kf.dataPoints[i] = dp;
            }
            if (kf.interpolation == "bezier")
            {
                if (posOrRot)
                {
                    kf.bezierLeftValue.x = -kf.bezierLeftValue.x;
                    kf.bezierRightValue.x = -kf.bezierRightValue.x;
                }
                if (rot)
                {
                    kf.bezierLeftValue.y = -kf.bezierLeftValue.y;
                    kf.bezierRightValue.y = -kf.bezierRightValue.y;
                }
            }
        }

        static float ParseMolangNumber(JToken token, out bool nonConstant)
        {
            nonConstant = false;
            if (token == null || token.Type == JTokenType.Null) return 0;
            if (token.Type == JTokenType.Float || token.Type == JTokenType.Integer)
                return (float)token;
            string s = token.ToString().Trim();
            if (s.Length == 0) return 0;
            if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
                return v;
            nonConstant = true; // Molang expression; importer only supports constants
            return 0;
        }

        static Vector3 ParseVec3(JToken token, Vector3 fallback = default)
        {
            if (token is JArray arr && arr.Count >= 3)
                return new Vector3((float)arr[0], (float)arr[1], (float)arr[2]);
            return fallback;
        }

        // Compare dotted version strings, e.g. "4.12" < "5.0".
        public static int CompareVersion(string a, string b)
        {
            var pa = a.Split('.'); var pb = b.Split('.');
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
            {
                int ia = i < pa.Length && int.TryParse(pa[i], out int va) ? va : 0;
                int ib = i < pb.Length && int.TryParse(pb[i], out int vb) ? vb : 0;
                if (ia != ib) return ia.CompareTo(ib);
            }
            return 0;
        }
    }
}
