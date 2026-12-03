using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [AddComponentMenu("FlyGame/角色/双足状态显示")]
    public sealed class BipedStatusHud : MonoBehaviour
    {
        private static readonly string[] ChineseFonts =
        {
            "Microsoft YaHei UI", "Microsoft YaHei", "DengXian", "SimHei", "SimSun", "Noto Sans CJK SC"
        };
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.85f);

        [SerializeField, InspectorName("双足控制器")]
        [Tooltip("用于读取运动、蓄力和起身状态。留空时查找同一物体上的双足控制器。")]
        private PlayerBipedController controller;

        [SerializeField, InspectorName("中文字体")]
        [Tooltip("用于绘制状态文字的项目字体。留空时尝试使用本机安装的中文字体。")]
        private Font projectFont = null;

        [SerializeField, InspectorName("字号（像素）")]
        [Tooltip("状态文字的字号。绘制时至少使用 10 像素，保持文字可读。")]
        private int fontSize = 21;

        [SerializeField, InspectorName("左上边距（像素）")]
        [Tooltip("状态文字相对画面左上角的位置。X 是左边距，Y 是上边距。")]
        private Vector2 margin = new Vector2(20f, 18f);

        private readonly GUIContent content = new GUIContent();
        private Font systemFont;
        private bool triedSystemFont;
        private GUIStyle label;

        public string StatusText
        {
            get
            {
                if (controller == null)
                    return string.Empty;
                if (controller.Motion == BipedMotion.Ragdoll)
                    return controller.IsRecovering ? "布娃娃 · 托地起身"
                        : controller.CanRecover ? "布娃娃 · 左键起身" : "布娃娃 · 眩晕";
                if (controller.IsJumping)
                    return "跳跃";

                string status = MotionLabel();
                if (controller.IsStrafing)
                    status += " · 锁向横移";
                if (controller.HandContactCount > 0)
                    status += " · 抓握";

                float charge = controller.JumpCharge;
                if (charge > 0f)
                    status += $" · 蓄力 {Mathf.CeilToInt(charge * 100f)}%";

                return status;
            }
        }

        private void Awake()
        {
            if (controller == null)
                controller = GetComponent<PlayerBipedController>();
        }

        public void Bind(PlayerBipedController target)
        {
            controller = target;
        }

        private string MotionLabel()
        {
            switch (controller.Motion)
            {
                case BipedMotion.Walking:
                    return "行走";
                case BipedMotion.Running:
                    string run = controller.IsSprinting ? "疾跑" : "奔跑";
                    return controller.SupportCount == 0 ? run + " · 腾空" : run;
                case BipedMotion.Stabilizing:
                    return "维稳";
                case BipedMotion.Airborne:
                    return "空中";
                default:
                    return "站立";
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || controller == null)
                return;

            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperLeft,
                    wordWrap = false,
                    richText = false,
                    padding = new RectOffset()
                };
            }
            int displayFontSize = Mathf.Max(10, fontSize);
            if (projectFont == null && !triedSystemFont)
            {
                systemFont = Font.CreateDynamicFontFromOSFont(ChineseFonts, displayFontSize);
                triedSystemFont = true;
            }
            label.font = projectFont != null ? projectFont : systemFont;
            label.fontSize = displayFontSize;

            content.text = StatusText;
            Vector2 size = label.CalcSize(content);
            Vector2 position = Vector2.Max(margin, Vector2.zero);
            var bounds = new Rect(position, size + new Vector2(3f, 3f));

            label.normal.textColor = ShadowColor;
            GUI.Label(new Rect(bounds.position + Vector2.one, bounds.size), content, label);
            label.normal.textColor = Color.white;
            GUI.Label(bounds, content, label);
        }

        private void OnDestroy()
        {
            if (systemFont != null)
                Destroy(systemFont);
        }
    }
}
