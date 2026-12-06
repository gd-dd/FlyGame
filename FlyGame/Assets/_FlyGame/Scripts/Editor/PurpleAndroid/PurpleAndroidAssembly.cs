using System;
using System.Collections.Generic;
using System.Linq;
using FlyGame.Characters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FlyGame.EditorTools
{
    public static partial class PurpleAndroidAssembly
    {
        private const string ModelDir = "Assets/_FlyGame/Art/Models/PurpleAndroid";
        private const string PrefabDir = "Assets/_FlyGame/Prefabs/肢体/紫白机器人";
        private const string SceneDir = "Assets/_FlyGame/Scenes/PurpleAndroid";
        private const string AssemblyName = "紫白机器人";
        private const string AssemblyPath = PrefabDir + "/" + AssemblyName + ".prefab";
        private const string ScenePath = SceneDir + "/布娃娃验收.scene";
        private const string PlayerPath = "Assets/_FlyGame/Prefabs/Player.prefab";
        private const float CalibrationTolerance = 0.001f;
        private static readonly Vector3 Pelvis = Mm(0f, 963.242f, 42.174f);
        private static readonly PartSpec[] Parts = CreateSpecs();

        private enum PartKind { Body, Head, UpperArm, Forearm, Hand, Thigh, Shin, Foot }

        private sealed class PartSpec
        {
            public readonly string Name;
            public readonly PartKind Kind;
            public readonly string Upstream;
            public readonly Vector3 Origin;
            public readonly float Mass;
            public readonly Dictionary<string, Vector3> Sockets = new Dictionary<string, Vector3>();

            public PartSpec(string name, PartKind kind, string upstream, Vector3 origin, float mass)
            {
                Name = name;
                Kind = kind;
                Upstream = upstream;
                Origin = origin;
                Mass = mass;
            }

            public PartSpec Socket(string name, Vector3 worldPosition)
            {
                Sockets.Add(name, worldPosition);
                return this;
            }
        }

        private static Vector3 Mm(float x, float y, float z) => new Vector3(x, y, z) * 0.001f;

        private static PartSpec[] CreateSpecs()
        {
            Vector3 neck = Mm(0f, 1401.208f, 24.436f);
            var body = new PartSpec("身体", PartKind.Body, null, Mm(0f, 1090.307f, 40.139f), 19.5f)
                .Socket("颈关节", neck);
            var parts = new List<PartSpec> { body, new PartSpec("头", PartKind.Head, "身体", neck, 4.2f) };
            foreach (int side in new[] { -1, 1 })
            {
                string prefix = side < 0 ? "左" : "右";
                Vector3 shoulder = Mm(side * 112.273f, 1321.895f, -5.562f);
                Vector3 elbow = Mm(side * 292.041f, 1174.659f, -10.438f);
                Vector3 wrist = Mm(side * 445.181f, 1049.218f, -1.393f);
                Vector3 finger = Mm(side * 572.860f, 957.913f, -3.881f);
                Vector3 hip = Mm(side * 83.352f, 963.242f, 42.174f);
                Vector3 knee = Mm(side * 56.250f, 531.267f, 25.534f);
                Vector3 ankle = Mm(side * 39.867f, 80.560f, -12.077f);

                body.Socket(prefix + "肩关节", shoulder).Socket(prefix + "髋关节", hip);
                parts.Add(new PartSpec(prefix + "上臂", PartKind.UpperArm, "身体", shoulder, 2.1f).Socket("肘关节", elbow));
                parts.Add(new PartSpec(prefix + "前臂", PartKind.Forearm, prefix + "上臂", elbow, 1.5f).Socket("腕关节", wrist));
                parts.Add(new PartSpec(prefix + "手", PartKind.Hand, prefix + "前臂", wrist, 0.8f).Socket("指尖定位点", finger));
                parts.Add(new PartSpec(prefix + "大腿", PartKind.Thigh, "身体", hip, 5.3f).Socket("膝关节", knee));
                parts.Add(new PartSpec(prefix + "小腿", PartKind.Shin, prefix + "大腿", knee, 3.4f).Socket("踝关节定位点", ankle));
                parts.Add(new PartSpec(prefix + "脚", PartKind.Foot, prefix + "小腿", ankle, 1.65f)
                    .Socket("足底定位点", Mm(side * 39.867f, 0f, -12.077f))
                    .Socket("前脚掌定位点", Mm(side * 43.565f, 27.625f, 93.822f)));
            }
            return parts.ToArray();
        }

        [MenuItem("FlyGame/紫白机器人/生成装配与验收场")]
        public static void Build()
        {
            foreach (PartSpec part in Parts)
                Require(AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "/" + part.Name + ".fbx") != null,
                    $"找不到部件“{part.Name}”的 FBX。");
            EnsureFolder(PrefabDir);
            EnsureFolder(SceneDir);
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                foreach (PartSpec part in Parts)
                    BuildPart(part, preview);
                BuildAssembly(preview);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
            BuildStage();
            AssetDatabase.SaveAssets();
            Debug.Log("紫白机器人装配已生成。独立部件 14 件，完整装配与布娃娃验收场各 1 项。");
        }

        private static void BuildPart(PartSpec spec, Scene preview)
        {
            GameObject root = NewObject(spec.Name, preview);
            try
            {
                Limb limb = AddLimb(root, spec.Kind);
                Rigidbody body = limb.Body;
                body.mass = spec.Mass;
                body.useGravity = true;
                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.drag = 0.69f;
                body.angularDrag = 8f;

                GameObject visual = InstantiateVisual(spec, root.transform);
                AddColliders(root.transform, spec);
                foreach (KeyValuePair<string, Vector3> socket in spec.Sockets)
                {
                    Transform point = NewObject(socket.Key, preview).transform;
                    point.SetParent(root.transform, false);
                    point.localPosition = socket.Value - spec.Origin;
                }
                if (spec.Kind == PartKind.Body)
                    BuildTorsoRig(root.transform, visual, spec);
                else if (spec.Kind == PartKind.Head)
                {
                    PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    Object.DestroyImmediate(NeckMesh(visual).gameObject);
                }
                foreach (Collider collider in root.GetComponentsInChildren<Collider>())
                    collider.enabled = false;
                if (spec.Upstream != null)
                    AddJoint(root, spec);
                Require(PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + spec.Name + ".prefab") != null,
                    $"无法保存部件“{spec.Name}”。");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject InstantiateVisual(PartSpec spec, Transform parent)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "/" + spec.Name + ".fbx");
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            visual.name = "外观";
            visual.transform.localPosition = Vector3.zero;
            return visual;
        }

        private static void BuildTorsoRig(Transform body, GameObject visual, PartSpec spec)
        {
            Transform leftHip = body.Find("左髋关节");
            Transform rightHip = body.Find("右髋关节");
            Transform leftShoulder = body.Find("左肩关节");
            Transform rightShoulder = body.Find("右肩关节");
            Transform neckAnchor = body.Find("颈关节");
            Vector3 hips = (leftHip.position + rightHip.position) * 0.5f;
            Vector3 shoulders = (leftShoulder.position + rightShoulder.position) * 0.5f;
            Vector3 waist = Vector3.Lerp(hips, shoulders, 0.38f);
            Transform pelvis = NewChild(body, "盆骨骨骼");
            Transform abdomen = NewChild(pelvis, "腹部骨骼");
            Transform chest = NewChild(abdomen, "胸腔骨骼");
            Transform neck = NewChild(chest, "脖子骨骼");
            pelvis.position = hips;
            abdomen.position = waist;
            chest.position = Vector3.Lerp(waist, shoulders, 0.40f);
            neck.position = neckAnchor.position;

            var regions = new Dictionary<string, Transform>
            {
                { "盆骨壳与内芯", pelvis },
                { "深色腰机构", abdomen },
                { "收腰腹壳", abdomen },
                { "背侧胸壳", chest },
                { "胸前冷白壳", chest },
                { "领口识别扣", chest },
                { "颈座外圈", chest }
            };
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (MeshRenderer renderer in visual.GetComponentsInChildren<MeshRenderer>(true))
            {
                string region = MeshRegion(renderer);
                Require(regions.TryGetValue(region, out Transform bone), $"找不到身体网格“{region}”的独立骨骼。");
                renderer.transform.SetParent(bone, true);
                regions.Remove(region);
            }
            Require(regions.Count == 0, $"身体 FBX 缺少网格：{string.Join("、", regions.Keys)}。");
            Object.DestroyImmediate(visual);

            PartSpec head = Parts.Single(part => part.Kind == PartKind.Head);
            GameObject headVisual = InstantiateVisual(head, body);
            headVisual.transform.localPosition = head.Origin - spec.Origin;
            PrefabUtility.UnpackPrefabInstance(headVisual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            NeckMesh(headVisual).transform.SetParent(neck, true);
            Object.DestroyImmediate(headVisual);

            leftHip.SetParent(pelvis, true);
            rightHip.SetParent(pelvis, true);
            leftShoulder.SetParent(chest, true);
            rightShoulder.SetParent(chest, true);
            neckAnchor.SetParent(neck, true);
            var binding = new SerializedObject(body.gameObject.AddComponent<BipedTorsoRig>());
            binding.FindProperty("pelvis").objectReferenceValue = pelvis;
            binding.FindProperty("abdomen").objectReferenceValue = abdomen;
            binding.FindProperty("chest").objectReferenceValue = chest;
            binding.FindProperty("neck").objectReferenceValue = neck;
            binding.ApplyModifiedPropertiesWithoutUndo();
        }

        private static MeshRenderer NeckMesh(GameObject head) => head.GetComponentsInChildren<MeshRenderer>(true)
            .Single(renderer => MeshRegion(renderer) == "颈部组件");

        private static string MeshRegion(MeshRenderer renderer)
        {
            const string suffix = "_网格";
            return renderer.name.EndsWith(suffix, StringComparison.Ordinal)
                ? renderer.name.Substring(0, renderer.name.Length - suffix.Length)
                : renderer.name;
        }

        private static Limb AddLimb(GameObject root, PartKind kind)
        {
            switch (kind)
            {
                case PartKind.Body: return root.AddComponent<BodyLimb>();
                case PartKind.Head: return root.AddComponent<HeadLimb>();
                case PartKind.Hand: return root.AddComponent<HandLimb>();
                case PartKind.Foot: return root.AddComponent<FootLimb>();
            }
            Limb limb = kind == PartKind.UpperArm || kind == PartKind.Forearm
                ? (Limb)root.AddComponent<ArmLimb>() : root.AddComponent<LegLimb>();
            var serialized = new SerializedObject(limb);
            SerializedProperty segment = serialized.FindProperty("segment");
            Require(segment != null, "当前肢体脚本缺少“肢体分段”字段。");
            segment.enumValueIndex = (int)(kind == PartKind.Forearm || kind == PartKind.Shin
                ? LimbSegment.Lower : LimbSegment.Upper);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return limb;
        }

        private static void AddColliders(Transform root, PartSpec spec)
        {
            float side = Mathf.Sign(spec.Origin.x);
            switch (spec.Kind)
            {
                case PartKind.Body:
                    Box(root, "胸部碰撞", Mm(0f, 158f, -8f), Mm(189f, 239f, 155f));
                    Box(root, "腰腹碰撞", Mm(0f, 4f, -2f), Mm(106f, 111f, 108f));
                    Box(root, "盆骨碰撞", Mm(0f, -153f, 2f), Mm(184f, 132f, 151f));
                    break;
                case PartKind.Head:
                    Capsule(root, "发盔碰撞", Mm(0f, 95f, -12f), Mm(0f, 162f, -12f), 82f);
                    Box(root, "脸壳碰撞", Mm(0f, 102f, 54f), Mm(136f, 126f, 76f));
                    break;
                case PartKind.UpperArm:
                    SegmentCapsule(root, spec, "肘关节", 0.20f, 0.79f, 31f);
                    break;
                case PartKind.Forearm:
                    SegmentCapsule(root, spec, "腕关节", 0.18f, 0.76f, 28f);
                    break;
                case PartKind.Hand:
                    Vector3 palm = spec.Sockets["指尖定位点"] - spec.Origin;
                    Transform palmCollider = NewChild(root, "手掌及手指碰撞");
                    palmCollider.localPosition = palm * 0.55f;
                    palmCollider.localRotation = Quaternion.FromToRotation(Vector3.up, palm.normalized);
                    var palmBox = palmCollider.gameObject.AddComponent<BoxCollider>();
                    palmBox.size = Mm(56f, 126f, 41f);
                    palmBox.contactOffset = 0.028f;
                    break;
                case PartKind.Thigh:
                    SegmentCapsule(root, spec, "膝关节", 0.22f, 0.67f, 57f, Mm(side * 7f, 0f, 1f));
                    break;
                case PartKind.Shin:
                    SegmentCapsule(root, spec, "踝关节定位点", 0.19f, 0.69f, 45f, Mm(side * 4f, 0f, 4f));
                    break;
                case PartKind.Foot:
                    Box(root, "足底碰撞", Mm(side * 13f, -58.56f, 54f), Mm(70f, 44f, 176f), 0.032f);
                    Box(root, "足跟碰撞", Mm(side * 5f, -46f, -24f), Mm(57f, 59f, 42f), 0.028f);
                    break;
            }
        }

        private static void SegmentCapsule(Transform root, PartSpec spec, string endName, float first, float second,
            float radius, Vector3 offset = default)
        {
            Vector3 end = spec.Sockets[endName] - spec.Origin;
            Capsule(root, "外壳碰撞", end * first + offset, end * second + offset, radius);
        }

        private static void Box(Transform root, string name, Vector3 center, Vector3 size, float contactOffset = 0.016f)
        {
            var box = NewChild(root, name).gameObject.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            box.contactOffset = contactOffset;
        }

        private static void Capsule(Transform root, string name, Vector3 start, Vector3 end, float radiusMm)
        {
            Transform child = NewChild(root, name);
            child.localPosition = (start + end) * 0.5f;
            child.localRotation = Quaternion.FromToRotation(Vector3.up, (end - start).normalized);
            var capsule = child.gameObject.AddComponent<CapsuleCollider>();
            capsule.radius = radiusMm * 0.001f;
            capsule.height = Vector3.Distance(start, end) + 2f * capsule.radius;
            capsule.contactOffset = 0.016f;
        }

        private static void AddJoint(GameObject root, PartSpec spec)
        {
            var joint = root.AddComponent<CharacterJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = Vector3.zero;
            joint.connectedAnchor = Vector3.zero;
            joint.enableCollision = false;
            joint.enablePreprocessing = false;
            joint.enableProjection = true;
            joint.projectionDistance = 0.005f;
            joint.projectionAngle = 10f;
            switch (spec.Kind)
            {
                case PartKind.Head:
                    SetLimits(joint, Vector3.up, Vector3.right, -53f, 53f, 25f, 28f);
                    break;
                case PartKind.UpperArm:
                    SetLimits(joint, spec.Sockets["肘关节"] - spec.Origin, Vector3.forward, -29f, 29f, 40f, 39f);
                    break;
                case PartKind.Forearm:
                    Vector3 forearm = spec.Sockets["腕关节"] - spec.Origin;
                    SetLimits(joint, Vector3.Cross(forearm, Vector3.forward), forearm, -4f, 115f, 6f, 8f);
                    break;
                case PartKind.Hand:
                    SetLimits(joint, spec.Sockets["指尖定位点"] - spec.Origin, Vector3.forward, -19f, 19f, 25f, 29f);
                    break;
                case PartKind.Thigh:
                    SetLimits(joint, Vector3.right, Vector3.up, -68f, 40f, 28f, 42f);
                    break;
                case PartKind.Shin:
                    SetLimits(joint, Vector3.right, Vector3.up, -3f, 103f, 3f, 3f);
                    break;
                case PartKind.Foot:
                    SetLimits(joint, Vector3.right, Vector3.up, -28f, 33f, 17f, 16f);
                    break;
            }
        }

        private static void SetLimits(CharacterJoint joint, Vector3 axis, Vector3 swing,
            float low, float high, float swing1, float swing2)
        {
            Vector3.OrthoNormalize(ref axis, ref swing);
            joint.axis = axis;
            joint.swingAxis = swing;
            joint.lowTwistLimit = Limit(low);
            joint.highTwistLimit = Limit(high);
            joint.swing1Limit = Limit(swing1);
            joint.swing2Limit = Limit(swing2);
        }

        private static SoftJointLimit Limit(float angle) => new SoftJointLimit { limit = angle, contactDistance = 2f };

        private static void BuildAssembly(Scene preview)
        {
            GameObject root = NewObject(AssemblyName, preview);
            try
            {
                root.AddComponent<Player>();
                root.AddComponent<PurpleAndroidRagdollTuning>();
                Transform pelvis = NewChild(root.transform, "盆骨");
                pelvis.localPosition = Pelvis;
                var limbsByName = new Dictionary<string, Limb>();
                foreach (PartSpec spec in Parts)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + spec.Name + ".prefab");
                    var part = (GameObject)PrefabUtility.InstantiatePrefab(prefab, pelvis);
                    part.transform.SetLocalPositionAndRotation(spec.Origin - Pelvis, Quaternion.identity);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(part.transform);
                    Limb limb = part.GetComponent<Limb>();
                    limbsByName.Add(spec.Name, limb);
                    if (spec.Upstream == null)
                        continue;

                    Limb upstream = limbsByName[spec.Upstream];
                    limb.SetConnection(upstream);
                    limb.Joint.connectedBody = upstream.Body;
                    limb.Joint.connectedMassScale = Mathf.Clamp(upstream.Body.mass / limb.Body.mass, 1f, 2f);
                    limb.Joint.connectedAnchor = upstream.transform.InverseTransformPoint(part.transform.position);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(limb);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(limb.Joint);
                }
                Require(PrefabUtility.SaveAsPrefabAsset(root, AssemblyPath) != null, "无法保存紫白机器人完整装配。");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void BuildStage()
        {
            Scene previous = SceneManager.GetActiveScene();
            bool batch = Application.isBatchMode;
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                batch ? NewSceneMode.Single : NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var assembly = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyPath);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(assembly, scene);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.name = "验收地面";
                ground.transform.SetPositionAndRotation(new Vector3(0f, -0.085f, 0f), Quaternion.identity);
                ground.transform.localScale = new Vector3(8f, 0.17f, 8f);
                ground.GetComponent<BoxCollider>().contactOffset = 0.025f;

                AddLight(scene, "主灯", new Color(0.90f, 0.95f, 1f), 1.3f, new Vector3(48f, -28f, 0f), LightShadows.Soft);
                AddLight(scene, "补光", new Color(0.78f, 0.84f, 1f), 0.47f, new Vector3(25f, 134f, 0f), LightShadows.None);
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.45f, 0.48f, 0.53f);
                RenderSettings.fog = false;

                var camera = NewObject("检查相机", scene).AddComponent<Camera>();
                camera.tag = "MainCamera";
                camera.orthographic = true;
                camera.orthographicSize = 0.99f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.17f, 0.19f, 0.25f);
                camera.nearClipPlane = 0.04f;
                camera.farClipPlane = 30f;
                Vector3 offset = new Vector3(0f, 0.72f, 3.1f);
                camera.transform.SetPositionAndRotation(Vector3.up * 0.73f + offset, Quaternion.LookRotation(-offset));
                var stage = NewObject("布娃娃验收操作", scene).AddComponent<PurpleAndroidRagdollStage>();
                stage.Configure(assembly.GetComponent<Player>(), instance.GetComponent<Player>(), camera);
                Require(EditorSceneManager.SaveScene(scene, ScenePath), "无法保存布娃娃验收场。");
            }
            finally
            {
                if (!batch)
                {
                    SceneManager.SetActiveScene(previous);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static void AddLight(Scene scene, string name, Color color, float intensity, Vector3 angles, LightShadows shadows)
        {
            var light = NewObject(name, scene).AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = shadows;
            light.transform.rotation = Quaternion.Euler(angles);
        }

        private static GameObject NewObject(string name, Scene scene)
        {
            var result = new GameObject(name);
            SceneManager.MoveGameObjectToScene(result, scene);
            return result;
        }

        private static Transform NewChild(Transform parent, string name)
        {
            Transform child = NewObject(name, parent.gameObject.scene).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }

        private static void Require(bool condition, string failure)
        {
            if (!condition)
                throw new InvalidOperationException(failure);
        }
    }
}
