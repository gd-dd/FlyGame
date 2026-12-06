using System;
using System.Collections.Generic;
using System.IO;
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
        private const string PlayValidationPending = "FlyGame.PurpleAndroid.PlayValidationPending";
        private const float Duration = 10f;

        [MenuItem("FlyGame/紫白机器人/检查装配与标定")]
        public static void Validate()
        {
            var assembly = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyPath);
            Require(assembly != null && assembly.GetComponent<Player>() != null, "完整装配缺少玩家注册组件。");
            Require(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null, "布娃娃验收场尚未保存。");
            var oldPlayer = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            Require(oldPlayer != null, "找不到对位基准 Player.prefab。");
            Transform oldPelvis = oldPlayer.transform.Find("盆骨");
            Require(oldPelvis != null && Vector3.Distance(oldPelvis.localPosition, Pelvis) <= CalibrationTolerance,
                "旧玩家盆骨枢轴和尺寸表不一致。");

            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(assembly, preview);
                Dictionary<string, Limb> limbs = MapLimbs(instance.GetComponent<Player>());
                Require(limbs.Count == 14, $"完整装配应恰有 14 个分类部件，实测 {limbs.Count} 个。");
                foreach (PartSpec part in Parts)
                    ValidatePart(part, limbs, oldPlayer.transform);
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
                float bottom = renderers.Min(renderer => renderer.bounds.min.y);
                float top = renderers.Max(renderer => renderer.bounds.max.y);
                Require(Mathf.Abs(bottom) <= CalibrationTolerance, $"最低点 {bottom * 1000f:F2} 毫米，目标为地面零点。");
                Require(Mathf.Abs(top - bottom - 1.65f) <= CalibrationTolerance,
                    $"全高 {(top - bottom) * 1000f:F2} 毫米，目标为 1650 毫米。");
                Debug.Log($"装配检查通过。模型全高 {(top - bottom) * 1000f:F2} 毫米，足底 {bottom * 1000f:F2} 毫米，最高点 {top * 1000f:F2} 毫米。");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        private static Dictionary<string, Limb> MapLimbs(Player player) =>
            player.GetComponentsInChildren<Limb>(true).ToDictionary(limb => limb.name);

        private static void ValidatePart(PartSpec spec, Dictionary<string, Limb> limbs, Transform oldPlayer)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + spec.Name + ".prefab");
            Require(asset != null && asset.transform.localScale == Vector3.one, $"缺少独立预制体或根缩放异常：{spec.Name}。");
            Limb independent = asset.GetComponent<Limb>();
            Require(independent != null && independent.Body.isKinematic && independent.ConnectedLimb == null,
                $"独立部件未在安全的待装配状态：{spec.Name}。");
            Require(independent.Joint == null || independent.Joint.connectedBody == null,
                $"独立部件意外保存了外部刚体引用：{spec.Name}。");

            Require(limbs.TryGetValue(spec.Name, out Limb limb) && limb.transform.localScale == Vector3.one,
                $"完整装配缺少部件或根缩放异常：{spec.Name}。");
            Require(Vector3.Distance(limb.transform.position, spec.Origin) <= CalibrationTolerance,
                $"部件枢轴超出 1 毫米容差：{spec.Name}。");
            Transform oldPivot = FindOldPivot(oldPlayer, spec);
            Require(oldPivot != null, $"在旧玩家中缺少可比较的安装点：{spec.Name}。");
            Require(Vector3.Distance(oldPivot.position, spec.Origin) <= CalibrationTolerance,
                $"旧玩家与尺寸表的枢轴不一致：{spec.Name}。");
            Require(Quaternion.Angle(oldPivot.rotation, limb.transform.rotation) <= 0.1f,
                $"部件安装轴向与旧玩家不同：{spec.Name}。");
            foreach (KeyValuePair<string, Vector3> locator in spec.Sockets)
            {
                Transform point = spec.Kind == PartKind.Body
                    ? limb.GetComponentsInChildren<Transform>(true).SingleOrDefault(candidate => candidate.name == locator.Key)
                    : limb.transform.Find(locator.Key);
                Require(point != null && Vector3.Distance(point.position, locator.Value) <= CalibrationTolerance,
                    $"部件的段长或安装点超出 1 毫米容差：{spec.Name}/{locator.Key}。");
            }

            Renderer[] shell = limb.GetComponentsInChildren<Renderer>();
            Require(shell.Length > 0 && shell.All(renderer => renderer.sharedMaterials.Length > 0
                && renderer.sharedMaterials.All(material => material != null)
                && renderer.transform.localToWorldMatrix.determinant > 0f), $"部件缺少材质、网格或存在反射缩放：{spec.Name}。");
            if (spec.Kind == PartKind.UpperArm)
            {
                float side = Mathf.Sign(spec.Origin.x);
                float outward = shell.Max(renderer => side * (renderer.bounds.center.x - spec.Origin.x) + renderer.bounds.extents.x);
                Require(outward > 0.12f, $"手臂模型朝内或导入轴发生翻转：{spec.Name}。");
            }
            if (spec.Kind == PartKind.Foot)
            {
                float forward = shell.Max(renderer => renderer.bounds.max.z - spec.Origin.z);
                float backward = shell.Max(renderer => spec.Origin.z - renderer.bounds.min.z);
                Require(forward > 0.12f && forward - backward > 0.045f, $"前掌未沿角色面向伸出：{spec.Name}。");
            }
            Require(limb.GetComponentsInChildren<Collider>().Length > 0, $"部件缺少碰撞体：{spec.Name}。");
            switch (spec.Kind)
            {
                case PartKind.Body: Require(limb is BodyLimb, "身体的分类组件不符。"); break;
                case PartKind.Head: Require(limb is HeadLimb, "头的分类组件不符。"); break;
                case PartKind.Hand: Require(limb is HandLimb, "手的分类组件不符。"); break;
                case PartKind.Foot: Require(limb is FootLimb, "脚的分类组件不符。"); break;
                case PartKind.UpperArm:
                case PartKind.Forearm:
                    Require(limb is ArmLimb arm && arm.Segment == (spec.Kind == PartKind.UpperArm ? LimbSegment.Upper : LimbSegment.Lower),
                        $"手臂的分类或分段不符：{spec.Name}。");
                    break;
                case PartKind.Thigh:
                case PartKind.Shin:
                    Require(limb is LegLimb leg && leg.Segment == (spec.Kind == PartKind.Thigh ? LimbSegment.Upper : LimbSegment.Lower),
                        $"腿的分类或分段不符：{spec.Name}。");
                    break;
            }

            if (spec.Upstream == null)
            {
                Require(limb.Joint == null && limb.ConnectedLimb == null, "身体应是无上游关节的物理根。");
                return;
            }
            Limb upstream = limbs[spec.Upstream];
            CharacterJoint joint = limb.Joint;
            Require(joint != null && limb.ConnectedLimb == upstream && joint.connectedBody == upstream.Body
                && !joint.autoConfigureConnectedAnchor
                && Vector3.Distance(joint.transform.TransformPoint(joint.anchor),
                    upstream.transform.TransformPoint(joint.connectedAnchor)) <= CalibrationTolerance,
                $"完整装配的上游或物理锚点不符：{spec.Name}。");
        }

        private static Transform FindOldPivot(Transform oldPlayer, PartSpec part)
        {
            Transform pelvis = oldPlayer.Find("盆骨");
            Transform direct = pelvis.Find(part.Name);
            if (direct != null)
                return direct;
            string side = part.Name.Substring(0, 1);
            switch (part.Kind)
            {
                case PartKind.UpperArm: return pelvis.Find(side + "大臂") ?? pelvis.Find(side + "手臂");
                case PartKind.Forearm: return pelvis.Find(side + "小臂") ?? pelvis.Find(side + "手臂/肘关节");
                case PartKind.Thigh: return pelvis.Find(side + "腿");
                case PartKind.Shin: return pelvis.Find(side + "腿/膝关节");
                default: return null;
            }
        }

        public static void BuildAndValidate()
        {
            Build();
            Validate();
        }

        [MenuItem("FlyGame/紫白机器人/运行播放模式验收")]
        public static void ValidatePlayMode()
        {
            try
            {
                Validate();
                if (Application.isBatchMode)
                    EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                SessionState.SetBool(PlayValidationPending, true);
                EditorApplication.isPlaying = true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
            }
        }

        [InitializeOnLoadMethod]
        private static void BindPlayModeValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PlayValidationPending, false))
                    WaitForFirstFixedUpdate();
            };
        }

        private static void WaitForFirstFixedUpdate()
        {
            double deadline = EditorApplication.timeSinceStartup + 12d;
            void Wait()
            {
                if (Application.isPlaying && Time.fixedTime <= 0f && EditorApplication.timeSinceStartup < deadline)
                    return;
                EditorApplication.update -= Wait;
                RunPlayModeValidation();
            }
            EditorApplication.update += Wait;
        }

        private static void RunPlayModeValidation()
        {
            SessionState.EraseBool(PlayValidationPending);
            try
            {
                Require(Application.isPlaying && Time.fixedTime > 0f, "播放模式未完成固定更新。");
                var assembly = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyPath).GetComponent<Player>();
                Scene previous = SceneManager.GetActiveScene();
                if (previous.path == ScenePath)
                {
                    Player sceneActor = previous.GetRootGameObjects().Select(root => root.GetComponent<Player>())
                        .FirstOrDefault(player => player != null);
                    Require(sceneActor != null && sceneActor.Limbs.Count == 14 && sceneActor.Body != null && sceneActor.Head != null,
                        $"验收场未通过玩家的自动检索。已注册数量 {sceneActor?.Limbs.Count ?? 0}。");
                    Debug.Log("场景固定更新后已由玩家自动注册 14 个部件。");
                    if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                        ValidateChineseLabels();
                }
                Scene simulation = SceneManager.CreateScene("布娃娃自动验收", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                string imageDir = Environment.GetEnvironmentVariable("FLYGAME_PURPLE_REVIEW_DIR");
                bool capture = Application.isBatchMode && !string.IsNullOrWhiteSpace(imageDir)
                    && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
                GameObject[] stageRoots = capture ? previous.GetRootGameObjects().Where(root => root.activeSelf).ToArray()
                    : Array.Empty<GameObject>();
                try
                {
                    foreach (GameObject root in stageRoots)
                        root.SetActive(false);
                    RunCases(assembly, simulation, capture ? imageDir : null);
                }
                finally
                {
                    foreach (GameObject root in stageRoots)
                        root.SetActive(true);
                    SceneManager.SetActiveScene(previous);
                    SceneManager.UnloadSceneAsync(simulation);
                }
                Debug.Log("播放模式验收通过。14 件注册、13 处刚体连接、四项落地和手脚拆装检查均已运行。");
                FinishPlayMode(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                FinishPlayMode(1);
            }
        }

        private static void FinishPlayMode(int exitCode)
        {
            if (Application.isBatchMode)
                EditorApplication.Exit(exitCode);
            else
                EditorApplication.isPlaying = false;
        }

        private static void RunCases(Player prefab, Scene scene, string imageDir)
        {
            SceneManager.SetActiveScene(scene);
            PhysicsScene physics = scene.GetPhysicsScene();
            Debug.Log($"使用工程物理步长 {Time.fixedDeltaTime:F3} 秒，每种落地模拟 {Duration:F1} 秒。");
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "落地检查地面";
            ground.transform.position = new Vector3(0f, -0.1f, 0f);
            ground.transform.localScale = new Vector3(12f, 0.2f, 12f);
            ground.GetComponent<BoxCollider>().contactOffset = 0.025f;
            Camera camera = imageDir == null ? null : CreatePlaybackCamera(scene, imageDir);
            if (camera != null)
            {
                var properties = new MaterialPropertyBlock();
                properties.SetColor("_Color", new Color(0.33f, 0.36f, 0.42f));
                ground.GetComponent<MeshRenderer>().SetPropertyBlock(properties);
            }

            using (var instance = new ValidationInstance(prefab))
                CheckFitAndRegistration(instance.Player, camera, imageDir);
            bool passed = Drop(prefab, physics, "直立释放", Quaternion.identity, 0f, camera, imageDir);
            passed &= Drop(prefab, physics, "离地半米垂直落下", Quaternion.identity, 0.5f, camera, imageDir);
            passed &= Drop(prefab, physics, "正面落地", Quaternion.Euler(90f, 0f, 0f), 0.5f, camera, imageDir);
            passed &= Drop(prefab, physics, "侧面落地", Quaternion.Euler(0f, 0f, 90f), 0.5f, camera, imageDir);
            Require(passed, "有布娃娃落地超出验收范围。");
        }

        private static void ValidateChineseLabels()
        {
            Font font = PurpleAndroidRagdollStage.CreateChineseFont();
            string labels = "紫白机器人布娃娃验收装配待检查已注册件正面侧背环绕恢复直立释放离地半米落下左手右脚装回卸下缺0123456789 ·";
            try
            {
                Require(font != null && labels.All(font.HasCharacter), "验收界面的简体中文字体缺少字形。");
                var measure = new GUIStyle { font = font, fontSize = 15, wordWrap = true };
                float height = measure.CalcHeight(new GUIContent("离地半米落下 · 已注册 14 件"), 170f);
                Require(height <= 42f, "验收面板的中文状态行超出换行空间。");
                Debug.Log($"验收面板的简体中文、间隔号及数字字形通过，170 像素宽状态行需 {height:F0} 像素高。");
            }
            finally
            {
                if (font != null)
                    Object.Destroy(font);
            }
        }

        private static Camera CreatePlaybackCamera(Scene scene, string imageDir)
        {
            Directory.CreateDirectory(imageDir);
            AddLight(scene, "落地主灯", new Color(1f, 0.94f, 0.98f), 1.07f, new Vector3(54f, -27f, 0f), LightShadows.Soft);
            AddLight(scene, "落地补光", new Color(0.78f, 0.85f, 1f), 0.36f, new Vector3(50f, 136f, 0f), LightShadows.None);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.38f, 0.40f, 0.45f);
            Camera camera = NewObject("落地实测相机", scene).AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.26f, 0.30f, 0.37f);
            camera.allowMSAA = true;
            return camera;
        }

        private static void CheckFitAndRegistration(Player player, Camera camera, string imageDir)
        {
            player.RefreshLimbs();
            Require(!player.IsRagdoll && player.Body != null && player.Head != null && player.Limbs.Count == 14,
                $"正常状态应注册 14 个分类部件，实际注册 {player.Limbs.Count} 个。");
            Require(player.Limbs.Count(limb => limb.Joint != null && limb.Joint.connectedBody != null) == 13,
                "正常状态缺少关节的上游刚体。");
            Dictionary<string, Limb> parts = MapLimbs(player);
            Limb hand = parts["左手"];
            Limb foot = parts["右脚"];
            Transform rack = hand.transform.parent;
            Vector3 handPosition = hand.transform.localPosition;
            Vector3 footPosition = foot.transform.localPosition;
            Limb forearm = hand.ConnectedLimb;
            Limb shin = foot.ConnectedLimb;

            hand.SetConnection(null);
            hand.transform.SetParent(null, true);
            hand.gameObject.SetActive(false);
            player.RefreshLimbs();
            Require(player.Limbs.Count == 13 && hand.Joint.connectedBody == null && hand.Body.isKinematic,
                "卸下左手后注册数量、连接或待装配状态不符。");
            foot.SetConnection(null);
            foot.transform.SetParent(null, true);
            foot.gameObject.SetActive(false);
            player.SetRagdoll(true);
            Require(player.Limbs.Count == 12 && foot.Joint.connectedBody == null && foot.Body.isKinematic
                && player.Limbs.All(limb => !limb.Body.isKinematic)
                && player.Limbs.Count(limb => limb.Joint != null && limb.Joint.connectedBody != null) == 11,
                "卸下手脚后注册数量或其余接头状态不符。");
            player.SetRagdoll(false);
            if (camera != null)
                PurpleAndroidVisualReview.View(camera, Vector3.up * 0.82f, new Vector3(0.21f, 0.17f, 1f),
                    1.83f, 900, 900, imageDir, "实测缺左手和右脚");
            hand.transform.SetParent(rack, false);
            hand.transform.localPosition = handPosition;
            hand.SetConnection(forearm);
            hand.gameObject.SetActive(true);
            foot.transform.SetParent(rack, false);
            foot.transform.localPosition = footPosition;
            foot.SetConnection(shin);
            foot.gameObject.SetActive(true);
            player.RefreshLimbs();
            Require(player.Limbs.Count == 14 && hand.Joint.connectedBody == forearm.Body && foot.Joint.connectedBody == shin.Body
                && player.Limbs.All(limb => limb.Body.isKinematic), "装回手脚后注册、连接或常态状态不符。");
            Debug.Log("拆装检查通过。左手可独立卸下，同时卸下左手和右脚后保留 12 件及 11 处活动连接，装回后恢复 14 件和 13 处连接。");
        }

        private static bool Drop(Player prefab, PhysicsScene physics, string name, Quaternion orientation, float height,
            Camera camera, string imageDir)
        {
            using (var instance = new ValidationInstance(prefab))
            {
                Player player = instance.Player;
                PurpleAndroidRagdollStage.PlaceAboveFloor(player, orientation, height);
                Physics.SyncTransforms();
                player.SetRagdoll(true);
                player.GetComponent<PurpleAndroidRagdollTuning>().Apply();
                Rigidbody[] bodies = player.Limbs.Select(limb => limb.Body).ToArray();
                Collider[] surfaces = player.GetComponentsInChildren<Collider>();
                CharacterJoint[] joints = player.GetComponentsInChildren<CharacterJoint>();
                Require(bodies.Length == 14 && joints.Length == 13 && bodies.All(body => !body.isKinematic),
                    $"未完整释放到布娃娃状态：{name}。");
                foreach (Rigidbody body in bodies)
                    body.interpolation = RigidbodyInterpolation.None;
                float startHeight = player.Body.Body.position.y;
                float peakAnchor = 0f;
                float lowestY = float.PositiveInfinity;
                Collider lowestCollider = null;
                float timeStep = Time.fixedDeltaTime;
                int steps = Mathf.CeilToInt(Duration / timeStep);
                int finalWindowStart = steps - Mathf.CeilToInt(1f / timeStep);
                var finalWindowRotation = new Quaternion[bodies.Length];
                float finalWindowExcursion = 0f;
                int deepContactSteps = 0;
                for (int step = 0; step < steps; step++)
                {
                    physics.Simulate(timeStep);
                    peakAnchor = Mathf.Max(peakAnchor, AnchorError(joints));
                    float stepY = MinimumHeight(surfaces, out Collider stepCollider);
                    if (stepY < -0.05f)
                        deepContactSteps++;
                    if (stepY < lowestY)
                    {
                        lowestY = stepY;
                        lowestCollider = stepCollider;
                    }
                    if (step == finalWindowStart)
                    {
                        for (int i = 0; i < bodies.Length; i++)
                            finalWindowRotation[i] = bodies[i].rotation;
                    }
                    else if (step > finalWindowStart)
                    {
                        for (int i = 0; i < bodies.Length; i++)
                            finalWindowExcursion = Mathf.Max(finalWindowExcursion,
                                Quaternion.Angle(finalWindowRotation[i], bodies[i].rotation));
                    }
                }
                float fall = startHeight - player.Body.Body.position.y;
                float finalAnchor = AnchorError(joints);
                float finalY = MinimumHeight(surfaces, out _);
                float speed = bodies.Max(body => body.velocity.magnitude);
                Rigidbody fastestSpin = bodies.OrderByDescending(body => body.angularVelocity.sqrMagnitude).First();
                float spin = fastestSpin.angularVelocity.magnitude;
                Debug.Log($"{name}实测。身体下降 {fall * 1000f:F1} 毫米，锚点漂移峰值/末值 {peakAnchor * 1000f:F2}/{finalAnchor * 1000f:F2} 毫米，" +
                    $"碰撞体最低位置峰值/末值 {lowestY * 1000f:F2}/{finalY * 1000f:F2} 毫米（{lowestCollider.attachedRigidbody.name}/{lowestCollider.name}），" +
                    $"末速 {speed:F3} 米/秒，末角速 {spin:F3} 弧度/秒（{fastestSpin.name}），" +
                    $"最后一秒相对起始姿态的最大角偏移 {finalWindowExcursion:F2} 度，低于地面 50 毫米的模拟步数 {deepContactSteps}。");
                if (camera != null)
                {
                    Bounds bounds = player.GetComponentsInChildren<Renderer>().Select(renderer => renderer.bounds)
                        .Aggregate((result, other) => { result.Encapsulate(other); return result; });
                    PurpleAndroidVisualReview.View(camera, bounds.center, new Vector3(0.52f, 0.82f, 1f),
                        Mathf.Max(bounds.size.x, bounds.size.z) * 0.88f + 0.33f, 1040, 780, imageDir, "实测" + name);
                }
                if (bodies.All(body => body.IsSleeping()))
                {
                    player.Body.Body.AddForce(Vector3.up * 24f, ForceMode.Impulse);
                    physics.Simulate(timeStep);
                    Require(!player.Body.Body.IsSleeping() && joints.All(joint => joint.connectedBody != null),
                        $"已休眠的布娃娃未能保持关节连接并被外力唤醒：{name}。");
                    Debug.Log($"{name}的 14 个刚体可正常休眠，施加外力后保持 13 处连接并唤醒。");
                }
                return fall > 0.25f && peakAnchor <= 0.03f && finalAnchor <= 0.006f
                    && lowestY >= -0.065f && deepContactSteps <= 2 && finalY >= -0.009f
                    && speed <= 0.25f && spin <= 1f && finalWindowExcursion <= 12f;
            }
        }

        private static float AnchorError(CharacterJoint[] joints)
        {
            float worst = 0f;
            foreach (CharacterJoint joint in joints)
            {
                Require(joint != null && joint.connectedBody != null, "落地过程中出现断开的布娃娃关节。");
                Rigidbody body = joint.GetComponent<Rigidbody>();
                Rigidbody upstream = joint.connectedBody;
                float error = Vector3.Distance(body.position + body.rotation * joint.anchor,
                    upstream.position + upstream.rotation * joint.connectedAnchor);
                Require(!float.IsNaN(error), "落地过程中发现异常物理坐标。");
                worst = Mathf.Max(worst, error);
            }
            return worst;
        }

        private static float MinimumHeight(Collider[] colliders, out Collider lowestCollider)
        {
            float lowest = float.PositiveInfinity;
            lowestCollider = null;
            foreach (Collider collider in colliders)
            {
                float y = collider.bounds.min.y;
                if (y < lowest)
                {
                    lowest = y;
                    lowestCollider = collider;
                }
            }
            return lowest;
        }

        private sealed class ValidationInstance : IDisposable
        {
            public Player Player { get; }

            public ValidationInstance(Player prefab) => Player = Object.Instantiate(prefab);

            public void Dispose()
            {
                Player.gameObject.SetActive(false);
                Object.DestroyImmediate(Player.gameObject);
            }
        }
    }
}
