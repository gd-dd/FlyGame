// 角色运行时诊断。输入为控制器最近一次物理采样和 F1～F3 显示开关。
// 计算：相对速度投到接触面，按状态变化和设定间隔输出；射线投影见 PlayerDiagnostics.Drawing.cs。
// 输出：返回中文触点描述与状态摘要。副作用：绘制游戏界面、加载系统字体、按需打印控制台日志。
// 位置导读：第 60 行 Update，第 75 行 FixedUpdate，第 123 行 OnGUI，第 160 行 DrawSummary，第 185 行 DrawDetails。
using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerController))]
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("FlyGame/角色/运行调试")]
    public sealed partial class PlayerDiagnostics : MonoBehaviour
    {
        [Header("游戏画面")]
        [SerializeField, InspectorName("状态面板（F1）"), Tooltip("左上角显示运动状态、相对速度、支撑和控制度。")]
        private bool showHud = true;
        [SerializeField, InspectorName("详细物理量（F3）"), Tooltip("显示世界坐标下的向量、接触面与支撑数据。")]
        private bool showDetails;
        [SerializeField, InspectorName("中文字体"), Tooltip("留空时使用本机中文字体。")]
        private Font chineseFont;

        [Header("控制台")]
        [SerializeField, InspectorName("打印状态变化"), Tooltip("进入地面、空中或失衡时记录状态与触点。")]
        private bool logChanges = true;
        [SerializeField, InspectorName("打印支点切换"), Tooltip("记录承重射线、支撑物体或回正目标变化。仅在切换时打印。")]
        private bool logContacts;
        [SerializeField, InspectorName("打印物理采样"), Tooltip("按间隔记录运动、支撑和碰撞数据，单位同详细面板。")]
        private bool logSamples;
        [SerializeField, InspectorName("采样间隔（秒）"), Tooltip("以游戏时间计。小于一个物理步时每步最多记录一次。")]
        private float sampleInterval = 0.5f;

        private static readonly Color Panel = new Color32(10, 23, 34, 231);
        private static readonly Color Muted = new Color32(172, 198, 210, 255);
        private static readonly Color Accent = new Color32(89, 232, 214, 255);
        private PlayerController player;
        private string lastState;
        private Collider lastSurface;
        private int lastProbe = -1;
        private bool wasCentering;
        private float nextSample;
        private Font fallback;
        private GUIStyle label;

        private bool Selected => player.SelectedIndex >= 0 && player.SelectedIndex < player.ProbeCount;
        private GroundProbe Contact => player.Probes[player.SelectedIndex];
        private string ContactName => Selected && Contact.Hit ? $"{ProbeName(player.SelectedIndex)}  {Contact.Surface.name}" : "无触点";
        private Vector3 RelativeVelocity => player.Velocity - player.GroundVelocity;

        private string ProbeName(int index)
        {
            if (index == 0)
                return "中心";

            int count = (player.ProbeCount - 1) / 2;
            return index <= count ? $"内圈 {index}" : $"外圈 {index - count}";
        }

        private void Awake() => player = GetComponent<PlayerController>();

        private void Update() => ReadDebugKeys();

        private void ReadDebugKeys()
        {
            if (Input.GetKeyDown(KeyCode.F1))
                showHud = !showHud;
            if (Input.GetKeyDown(KeyCode.F2))
                showLines = !showLines;
            if (Input.GetKeyDown(KeyCode.F3))
            {
                showDetails = !showDetails;
                showHud = true;
            }
        }

        private void FixedUpdate()
        {
            RecordState();
            RecordContact();
            RecordSample();
            CaptureImpact();
        }

        private void RecordContact()
        {
            if (!logContacts)
                return;

            int index = player.HasSupport ? player.SelectedIndex : -1;
            Collider surface = index >= 0 ? Contact.Surface : null;
            if (lastProbe == index && lastSurface == surface && wasCentering == player.Centering)
                return;

            lastProbe = index;
            lastSurface = surface;
            wasCentering = player.Centering;
            string contact = index < 0 ? "无主动支撑" : $"{ContactName}　位置 {Contact.End:F3}　距离 {Contact.Distance:F3} 米";
            Debug.Log($"【支点切换】{contact}　回正 {OnOff(wasCentering)}　地面速度 {player.GroundVelocity:F2} 米/秒", this);
        }

        private void RecordState()
        {
            if (lastState == player.StateName)
                return;
            if (logChanges)
                Debug.Log($"【角色状态】{lastState ?? "初始"} → {player.StateName}　{ContactName}　控制度 {player.Balance:P0}　速度 {player.Velocity:F2} 米/秒", this);
            lastState = player.StateName;
        }

        private void RecordSample()
        {
            if (!logSamples || Time.fixedTime < nextSample)
                return;

            nextSample = Time.fixedTime + Mathf.Max(Time.fixedDeltaTime, sampleInterval);
            Debug.Log($"【物理采样】{player.StateName}　{ContactName}　控制度 {player.Balance:P0}　回正 {OnOff(player.Centering)}\n" +
                $"球心 {player.Origin:F3} 米　相对速度 {RelativeVelocity:F2}　目标速度 {player.TargetVelocity:F2} 米/秒\n" +
                $"加速度 {player.Acceleration:F2} 米/秒²　角速度 {player.AngularVelocity:F2} 弧度/秒\n" +
                $"法向力 {player.NormalForce:F1}　切向力 {player.TangentForce:F1} 牛　碰撞冲量 {player.ImpactImpulse:F2} 牛秒", this);
        }

        private static string OnOff(bool value) => value ? "开" : "关";

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || player == null || !player.isActiveAndEnabled)
                return;

            Color color = GUI.color;
            Matrix4x4 matrix = GUI.matrix;
            if (showLines)
                DrawVectors(Camera.main);
            if (showHud)
                DrawHud();
            GUI.matrix = matrix;
            GUI.color = color;
        }

        private void DrawHud()
        {
            if (label == null)
            {
                if (chineseFont == null)
                    fallback = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei",
                        "DengXian", "SimHei", "SimSun", "Noto Sans CJK SC" }, 16);
                label = new GUIStyle { clipping = TextClipping.Clip };
                label.normal.textColor = Color.white;
            }
            label.font = chineseFont != null ? chineseFont : fallback;
            float fit = Mathf.Min(Screen.width / (showDetails ? 650f : 310f), Screen.height / (showDetails ? 494f : 236f));
            float scale = Mathf.Min(Mathf.Clamp(Screen.height / 900f, 0.85f, 1.5f), fit);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            DrawSummary();
            if (showDetails)
            {
                GUI.matrix *= Matrix4x4.Translate(new Vector3(Screen.width / scale - 354f, 0, 0));
                DrawDetails();
            }
        }

        private void DrawSummary()
        {
            Vector3 normal = Selected ? Contact.Normal : player.Up;
            float speed = Vector3.ProjectOnPlane(RelativeVelocity, normal).magnitude;
            string mode = player.Strafing ? "锁向横移" : "自由转向";
            if (player.State == PlayerController.MotionState.Unbalanced)
                mode = player.NeedsRecovery ? "左键恢复" : "恢复中";

            Box(18, 18, 258, 194, Panel);
            Box(18, 18, 3, 40, Accent);
            Text(34, 27, player.StateName, Color.white, 18);
            Text(260, 28, mode, Accent, 14, true);
            Box(34, 61, 226, 1, new Color(1, 1, 1, 0.16f));
            Row(69, "相对地速", $"{speed:F2} 米/秒", Color.white);
            string contact = player.HasSupport && Selected ? ProbeName(player.SelectedIndex) : "无支撑";
            Row(95, "着力射线", player.Centering ? contact + " · 回正" : contact, Accent);
            Row(121, "身体控制度", $"{player.Balance:P0}", Color.white);
            Box(34, 149, 226, 4, new Color(1, 1, 1, 0.18f));
            Box(34, 149, 226 * Mathf.Clamp01(player.Balance), 4, Accent);
            string action = player.Charge > 0 ? $"蓄力 {player.Charge:P0}" : $"支撑 {player.NormalForce.magnitude:F0} 牛";
            Text(34, 156, action, Color.white, 14);
            Text(260, 156, $"目标 {player.TargetVelocity.magnitude:F1} 米/秒", Muted, 14, true);
            Text(34, 182, "F1 面板    F2 射线    F3 详情", Muted, 13);
        }

        private void DrawDetails()
        {
            Box(0, 18, 336, 456, Panel);
            Text(16, 27, ContactName, Accent, 16, false, 305);
            Detail(59, "球心（米）", player.Origin, Color.white);
            Detail(82, "速度（米/秒）", player.Velocity, SpeedColor);
            Detail(105, "目标相对速度", player.TargetVelocity, Accent);
            Detail(128, "地面触点速度", player.GroundVelocity, Muted);
            Detail(151, "加速度（米/秒²）", player.Acceleration, AccelerationColor);
            Detail(174, "目标加速度", player.TargetAcceleration, Muted);
            Detail(197, "角速度（弧度/秒）", player.AngularVelocity, SpinColor);
            Detail(220, "角加速度", player.AngularAcceleration, Muted);
            Detail(243, "重力（米/秒²）", player.Gravity, GravityColor);
            Detail(266, "支撑力（牛）", player.NormalForce, SupportColor);
            Detail(289, "摩擦力（牛）", player.TangentForce, FrictionColor);
            Detail(312, "碰撞冲量（牛秒）", player.ImpactImpulse, ImpactColor);
            string distance = Selected ? $"{Contact.Distance:F3}" : "—";
            Text(16, 342, $"射线距离 {distance} 米     目标高度 {player.TargetHeight:F3} 米", Color.white, 14);
            Text(16, 366, $"支撑需求 {player.NormalDemand:F0} 牛     合力上限 {player.ForceLimit:F0} 牛", Color.white, 14);
            Text(16, 390, $"质量 {player.Mass:F1} 千克     刚度 {player.Stiffness:F0} 牛/米", Muted, 14);
            Text(16, 414, $"阻尼 {player.Damping:F0} 牛秒/米     射线 {player.ProbeCount} 根", Muted, 14);
            Text(16, 438, $"注视 {OnOff(player.Looking)}     左手 {OnOff(player.LeftHand)}     右手 {OnOff(player.RightHand)}", Muted, 14);
        }

        private void Row(int y, string key, string value, Color color)
        {
            Text(34, y, key, Muted);
            Text(260, y, value, color, 15, true);
        }

        private void Detail(int y, string key, Vector3 value, Color color)
        {
            Text(16, y, key, color, 14);
            Text(320, y, value.ToString("F2"), Color.white, 14, true);
        }

        private void Text(float x, float y, string text, Color color, int size = 15, bool right = false, float width = 300)
        {
            GUI.color = color;
            label.alignment = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            label.fontSize = size;
            GUI.Label(new Rect(right ? x - width : x, y, width, 25), text, label);
        }

        private static void Box(float x, float y, float width, float height, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
        }

        private void OnDestroy()
        {
            if (fallback != null)
                Destroy(fallback);
        }
    }
}
