using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace FlyGame.EditorTools
{
    public static class PurpleAndroidVisualReview
    {
        private const string AssemblyPath = "Assets/_FlyGame/Prefabs/肢体/紫白机器人/紫白机器人.prefab";

        public static void Capture()
        {
            string directory = Environment.GetEnvironmentVariable("FLYGAME_PURPLE_REVIEW_DIR");
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException("请通过 FLYGAME_PURPLE_REVIEW_DIR 指定验收截图目录。");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("验收截图需要可用的图形设备。");
            Directory.CreateDirectory(directory);

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyPath);
            if (prefab == null)
                throw new InvalidOperationException("缺少用于外观验收的完整装配预制体。");
            var actor = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            SetLighting();

            Camera camera = new GameObject("外观验收相机").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.76f, 0.78f, 0.83f);
            camera.nearClipPlane = 0.03f;
            camera.farClipPlane = 25f;
            camera.allowMSAA = true;
            Vector3 mid = new Vector3(0, 0.825f, 0);
            View(camera, mid, Vector3.forward, 1.84f, 840, 1000, directory, "正面");
            View(camera, mid, Vector3.right, 1.84f, 620, 1000, directory, "侧面");
            View(camera, mid, Vector3.back, 1.84f, 840, 1000, directory, "背面");
            View(camera, new Vector3(0, 1.49f, 0.015f), new Vector3(0.40f, 0.09f, 1),
                0.37f, 750, 800, directory, "发盔与面部");
            View(camera, new Vector3(0.015f, 0.89f, 0), new Vector3(0.63f, 0.39f, -1),
                1.96f, 1120, 1250, directory, "第三人称背侧");

            Pose(actor);
            View(camera, mid, new Vector3(0.62f, 0.25f, 1), 1.78f, 900, 1000, directory, "关节试摆");
            Debug.Log($"已输出紫白机器人正、侧、背、背侧、发盔及关节试摆截图。{directory}");
        }

        private static void SetLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.54f, 0.55f, 0.63f);
            RenderSettings.ambientEquatorColor = new Color(0.47f, 0.47f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.29f, 0.28f, 0.34f);
            Directional("前上主光", new Vector3(-0.46f, 0.78f, 1f), new Color(0.99f, 0.95f, 1f), 1.02f);
            Directional("后侧轮廓光", new Vector3(0.73f, 0.77f, -0.98f), new Color(0.86f, 0.90f, 1f), 1.08f);
            Directional("侧下补光", new Vector3(0.97f, 0.14f, 0.35f), new Color(0.90f, 0.94f, 1f), 0.34f);
        }

        private static void Directional(string name, Vector3 direction, Color color, float intensity)
        {
            Light light = new GameObject(name).AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.transform.rotation = Quaternion.LookRotation(-direction);
        }

        internal static void View(Camera camera, Vector3 target, Vector3 direction, float span,
            int width, int height, string directory, string file)
        {
            camera.transform.position = target + 4.5f * direction.normalized;
            camera.transform.LookAt(target);
            camera.orthographic = true;
            camera.orthographicSize = span * 0.5f;
            var texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                antiAliasing = 4
            };
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                camera.targetTexture = texture;
                camera.Render();
                RenderTexture.active = texture;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(directory, file + ".png"), image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        private static void Pose(GameObject actor)
        {
            Transform[] nodes = actor.GetComponentsInChildren<Transform>();
            Transform Part(string name) => nodes.First(node => node.name == name
                && node.GetComponent<FlyGame.Characters.Limb>() != null);
            Turn(Part("头"), Vector3.up, 28f);
            Turn(Part("右前臂"), new Vector3(-0.63f, -0.77f, 0), 47f, Part("右手"));
            foreach (string side in new[] { "左", "右" })
            {
                Transform thigh = Part(side + "大腿");
                Transform calf = Part(side + "小腿");
                Transform foot = Part(side + "脚");
                Turn(thigh, Vector3.right, -25f, calf, foot);
                Turn(calf, Vector3.right, 51f, foot);
                Turn(foot, Vector3.right, -25f);
            }
            actor.transform.position += Vector3.down * 0.085f;
        }

        private static void Turn(Transform pivot, Vector3 axis, float degrees, params Transform[] descendants)
        {
            Quaternion rotation = Quaternion.AngleAxis(degrees, axis);
            Vector3 point = pivot.position;
            pivot.rotation = rotation * pivot.rotation;
            foreach (Transform descendant in descendants)
            {
                if (!descendant.IsChildOf(pivot))
                    descendant.SetPositionAndRotation(point + rotation * (descendant.position - point),
                        rotation * descendant.rotation);
            }
        }
    }
}
