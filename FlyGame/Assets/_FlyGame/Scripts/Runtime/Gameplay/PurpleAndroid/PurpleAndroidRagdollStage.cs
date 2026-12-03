using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [AddComponentMenu("FlyGame/验收/紫白机器人布娃娃")]
    public sealed class PurpleAndroidRagdollStage : MonoBehaviour
    {
        [SerializeField, InspectorName("完整装配预制体")]
        private Player assemblyPrefab;

        [SerializeField, InspectorName("场景装配对象")]
        private Player current;

        [SerializeField, InspectorName("检查相机")]
        private Camera inspectionCamera;

        private Font chineseFont;
        private GUIStyle buttonStyle;
        private GUIStyle labelStyle;
        private bool missingHand;
        private bool missingFoot;
        private bool orbit;
        private float azimuth;
        private string state = "装配待检查";

        public void Configure(Player prefab, Player instance, Camera camera)
        {
            assemblyPrefab = prefab;
            current = instance;
            inspectionCamera = camera;
        }

        public static void PlaceAboveFloor(Player player, Quaternion rotation, float height)
        {
            player.transform.SetPositionAndRotation(Vector3.zero, rotation);
            float minimumY = float.PositiveInfinity;
            foreach (Renderer renderer in player.GetComponentsInChildren<Renderer>())
                minimumY = Mathf.Min(minimumY, renderer.bounds.min.y);
            if (!float.IsInfinity(minimumY))
                player.transform.position = Vector3.up * (height - minimumY);
        }

        public static Font CreateChineseFont() => Font.CreateDynamicFontFromOSFont(
            new[] { "Microsoft YaHei UI", "Microsoft YaHei", "DengXian", "SimHei", "Noto Sans CJK SC" }, 15);

        private void LateUpdate()
        {
            if (orbit)
            {
                azimuth += 26f * Time.unscaledDeltaTime;
                SetView(azimuth);
            }
        }

        private void OnDestroy()
        {
            if (chineseFont != null)
                Destroy(chineseFont);
        }

        private void OnGUI()
        {
            if (assemblyPrefab == null || current == null || inspectionCamera == null)
                return;

            if (buttonStyle == null)
            {
                chineseFont = CreateChineseFont();
                buttonStyle = new GUIStyle(GUI.skin.button) { font = chineseFont, fontSize = 14 };
                labelStyle = new GUIStyle(GUI.skin.label) { font = chineseFont, fontSize = 15, wordWrap = true };
            }

            float panelWidth = Mathf.Min(300f, Mathf.Max(190f, Screen.width * 0.39f));
            GUILayout.BeginArea(new Rect(12f, 12f, panelWidth, 302f), GUI.skin.box);
            GUILayout.Label("紫白机器人布娃娃验收", labelStyle);
            GUILayout.Label($"{state} · 已注册 {current.Limbs.Count} 件", labelStyle);
            GUILayout.BeginHorizontal();
            Button("正面", () => StopOrbit(0f));
            Button("侧面", () => StopOrbit(90f));
            Button("背面", () => StopOrbit(180f));
            Button("环绕", () => orbit = !orbit);
            GUILayout.EndHorizontal();
            Button("恢复装配", ResetAssembly);
            Button("直立释放", () => Spawn("直立释放", Quaternion.identity, 0f, true));
            Button("离地半米落下", () => Spawn("离地半米落下", Quaternion.identity, 0.5f, true));
            Button("正面落地", () => Spawn("正面落地", Quaternion.Euler(90f, 0f, 0f), 0.5f, true));
            Button("侧面落地", () => Spawn("侧面落地", Quaternion.Euler(0f, 0f, 90f), 0.5f, true));
            GUILayout.BeginHorizontal();
            Button(missingHand ? "装回左手" : "卸下左手", () => ToggleMissing(true));
            Button(missingFoot ? "装回右脚" : "卸下右脚", () => ToggleMissing(false));
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void Button(string label, System.Action action)
        {
            if (GUILayout.Button(label, buttonStyle))
                action();
        }

        private void ToggleMissing(bool hand)
        {
            if (hand)
                missingHand = !missingHand;
            else
                missingFoot = !missingFoot;
            Spawn("缺件装配检查", Quaternion.identity, 0f, false);
        }

        private void ResetAssembly()
        {
            missingHand = false;
            missingFoot = false;
            Spawn("装配待检查", Quaternion.identity, 0f, false);
        }

        private void Spawn(string description, Quaternion rotation, float height, bool release)
        {
            current.gameObject.SetActive(false);
            Destroy(current.gameObject);
            current = Instantiate(assemblyPrefab);
            current.name = assemblyPrefab.name;
            current.transform.Find("盆骨/左手").gameObject.SetActive(!missingHand);
            current.transform.Find("盆骨/右脚").gameObject.SetActive(!missingFoot);
            PlaceAboveFloor(current, rotation, height);
            current.SetRagdoll(release);
            state = description;
        }

        private void StopOrbit(float angle)
        {
            orbit = false;
            azimuth = angle;
            SetView(angle);
        }

        private void SetView(float angle)
        {
            Vector3 focus = Vector3.up * 0.73f;
            Vector3 offset = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0.72f, 3.1f);
            inspectionCamera.transform.SetPositionAndRotation(focus + offset, Quaternion.LookRotation(-offset));
        }
    }
}
