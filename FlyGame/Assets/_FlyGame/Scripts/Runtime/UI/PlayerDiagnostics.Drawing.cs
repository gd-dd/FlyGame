// 将真实采样的射线和运动向量投影到游戏画面，每种线条均可单独开关。
// 输入：主相机、核心采样位置、射线终点、控制器向量与显示设置。计算：投影至屏幕并生成箭头。
// 输出：Project 返回屏幕坐标及可见性。副作用：只在重绘时画线，不进行物理查询或施力。
// 位置导读：第 68 行 DrawVectors，第 85 行 DrawProbes，第 119 行 Project，第 126 行 Arrow，第 142 行 Line。
using UnityEngine;

namespace FlyGame.Characters
{
    public sealed partial class PlayerDiagnostics
    {
        [Header("运行时调试线")]
        [SerializeField, InspectorName("绘制调试线（F2）"), Tooltip("在游戏画面投影物理采样，独立于编辑器辅助图标。")]
        private bool showLines = true;
        [SerializeField, InspectorName("中心射线"), Tooltip("白色表示中心，灰色表示未命中，红色表示不可支撑。")]
        private bool showCenter = true;
        [SerializeField, InspectorName("内圈射线"), Tooltip("青色表示内圈候选，灰色表示未命中。")]
        private bool showInner = true;
        [SerializeField, InspectorName("外圈射线"), Tooltip("蓝色表示外圈候选，灰色表示未命中。")]
        private bool showOuter = true;
        [SerializeField, InspectorName("当前着力射线"), Tooltip("用绿色粗线标记本步唯一承重的射线和支点。")]
        private bool showSupportRay = true;
        [SerializeField, InspectorName("地面法线"), Tooltip("从选中触点沿地面法线绘制黄色箭头。")]
        private bool showNormal;
        [SerializeField, InspectorName("回正目标"), Tooltip("紫色十字表示已锁定的地面目标，随平台移动。")]
        private bool showCenterTarget = true;

        [Header("物理向量")]
        [SerializeField, InspectorName("支撑力"), Tooltip("橙色箭头从核心指出法向支撑力。")]
        private bool showSupport = true;
        [SerializeField, InspectorName("摩擦力"), Tooltip("金色箭头表示实际切向施力。")]
        private bool showFriction = true;
        [SerializeField, InspectorName("当前速度"), Tooltip("蓝色箭头表示核心的世界速度。")]
        private bool showSpeed = true;
        [SerializeField, InspectorName("目标速度"), Tooltip("青色箭头表示相对地面的期望速度。")]
        private bool showTarget;
        [SerializeField, InspectorName("当前加速度"), Tooltip("粉色箭头表示相邻物理步的速度变化率。")]
        private bool showAcceleration;
        [SerializeField, InspectorName("角速度"), Tooltip("紫色箭头指向核心的世界旋转轴。")]
        private bool showSpin;
        [SerializeField, InspectorName("重力"), Tooltip("浅紫色箭头指向当前重力方向。")]
        private bool showGravity;
        [SerializeField, InspectorName("碰撞冲量"), Tooltip("红色箭头表示核心收到的碰撞冲量。")]
        private bool showImpact = true;

        private static readonly Color SpeedColor = new Color32(83, 177, 255, 255);
        private static readonly Color SupportColor = new Color32(255, 151, 60, 255);
        private static readonly Color FrictionColor = new Color32(255, 210, 71, 255);
        private static readonly Color AccelerationColor = new Color32(255, 126, 195, 255);
        private static readonly Color SpinColor = new Color32(204, 137, 255, 255);
        private static readonly Color GravityColor = new Color32(162, 152, 255, 255);
        private static readonly Color ImpactColor = new Color32(255, 88, 92, 255);
        private static readonly Color SelectedColor = new Color32(67, 250, 129, 255);
        private static readonly Color Outline = new Color32(6, 23, 31, 198);
        private Vector3 impactOrigin;
        private Vector3 impact;
        private float impactEnd;

        // 碰撞可能只持续一个物理步，短暂保留冲量箭头供渲染帧查看。
        private void CaptureImpact()
        {
            if (player.ImpactImpulse == Vector3.zero)
                return;
            impactOrigin = player.Origin;
            impact = player.ImpactImpulse;
            impactEnd = Time.fixedTime + 0.25f;
        }

        private void DrawVectors(Camera camera)
        {
            if (camera == null || !Project(camera, player.Origin, out Vector2 origin))
                return;

            DrawProbes(camera, origin);
            // 各向量仅在显示时换算为米，详细面板保留原始物理单位。
            if (showGravity) Arrow(camera, player.Origin, player.Gravity * 0.1f, GravityColor);
            if (showSupport) Arrow(camera, player.Origin, player.NormalForce * 0.001f, SupportColor);
            if (showFriction) Arrow(camera, player.Origin, player.TangentForce * 0.001f, FrictionColor);
            if (showAcceleration) Arrow(camera, player.Origin, player.Acceleration * 0.1f, AccelerationColor);
            if (showSpin) Arrow(camera, player.Origin, player.AngularVelocity * 0.15f, SpinColor);
            if (showTarget) Arrow(camera, player.Origin, player.TargetVelocity * 0.2f, Accent);
            if (showSpeed) Arrow(camera, player.Origin, player.Velocity * 0.2f, SpeedColor);
            if (showImpact && Time.time < impactEnd) Arrow(camera, impactOrigin, impact * 0.01f, ImpactColor);
        }

        private void DrawProbes(Camera camera, Vector2 origin)
        {
            int innerCount = (player.ProbeCount - 1) / 2;
            for (int i = 0; i < player.ProbeCount; i++)
            {
                bool visible = i == 0 ? showCenter : i <= innerCount ? showInner : showOuter;
                GroundProbe ray = player.Probes[i];
                if (!visible || !Project(camera, ray.End, out Vector2 end))
                    continue;

                Color color = i == 0 ? Color.white : i <= innerCount ? Accent : SpeedColor;
                if (!ray.Hit)
                    color = new Color32(69, 94, 117, 175);
                else if (!ray.Valid)
                    color = ImpactColor;
                Line(origin, end, 1.5f, color);
                Box(end.x - 2, end.y - 2, 4, 4, color);
            }

            if (Selected && showSupportRay && player.HasSupport && Project(camera, Contact.End, out Vector2 point))
            {
                Line(origin, point, 6, Outline);
                Line(origin, point, 3, SelectedColor);
                Box(point.x - 4, point.y - 4, 8, 8, SelectedColor);
            }
            if (Selected && showNormal)
                Arrow(camera, Contact.End, Contact.Normal * 0.4f, Color.yellow);
            if (showCenterTarget && player.Centering && Project(camera, player.CenterTarget, out Vector2 target))
            {
                Box(target.x - 8, target.y - 2, 16, 4, SpinColor);
                Box(target.x - 2, target.y - 8, 4, 16, SpinColor);
            }
        }

        private static bool Project(Camera camera, Vector3 world, out Vector2 screen)
        {
            Vector3 point = camera.WorldToScreenPoint(world);
            screen = new Vector2(point.x, Screen.height - point.y);
            return point.z >= camera.nearClipPlane;
        }

        private static void Arrow(Camera camera, Vector3 start, Vector3 vector, Color color)
        {
            if (vector == Vector3.zero || !Project(camera, start, out Vector2 a) || !Project(camera, start + vector, out Vector2 b))
                return;

            Vector2 delta = b - a;
            if (delta.sqrMagnitude < 4f)
                return;
            Vector2 head = Vector2.ClampMagnitude(delta * 0.4f, 10f);
            Vector2 side = new Vector2(-head.y, head.x) * 0.55f;
            Line(a, b, 5f, Outline);
            Line(a, b, 2.5f, color);
            Line(b, b - head + side, 2.5f, color);
            Line(b, b - head - side, 2.5f, color);
        }

        private static void Line(Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 delta = b - a;
            Matrix4x4 previous = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, a);
            Box(a.x, a.y - width * 0.5f, delta.magnitude, width, color);
            GUI.matrix = previous;
        }
    }
}
