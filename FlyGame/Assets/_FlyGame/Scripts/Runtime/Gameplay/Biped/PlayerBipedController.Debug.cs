using System.Diagnostics;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.Serialization;
#endif

namespace FlyGame.Characters
{
    public sealed partial class PlayerBipedController
    {
        [Conditional("UNITY_EDITOR")]
        private void BeginDebugPhysicsStep()
        {
#if UNITY_EDITOR
            ground.BeginDebugStep(showGroundProbes);
            debugFootGoalMask = 0;
            debugLandingMask = 0;
            if (!showLandingPrediction)
                debugLandings = null;
            if (!showFootContacts)
                debugFootGoals = null;
            if (!showImpactContacts)
            {
                debugImpactContacts = null;
                nextDebugImpact = 0;
            }
#endif
        }

        [Conditional("UNITY_EDITOR")]
        private void RecordDebugFootGoal(int side, Vector3 goal)
        {
#if UNITY_EDITOR
            if (!showFootContacts)
                return;
            if (debugFootGoals == null || debugFootGoals.Length != feet.Length)
                debugFootGoals = new Vector3[feet.Length];
            debugFootGoals[side] = goal;
            debugFootGoalMask |= 1 << side;
#endif
        }

        [Conditional("UNITY_EDITOR")]
        private void RecordDebugCollision(Collision collision)
        {
#if UNITY_EDITOR
            if (!showImpactContacts)
                return;
            debugImpactContacts ??= new DebugImpactContact[64];
            float expiresAt = Time.unscaledTime + 0.15f;
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint contact = collision.GetContact(i);
                debugImpactContacts[nextDebugImpact] = new DebugImpactContact
                {
                    Point = contact.point,
                    Normal = contact.normal,
                    ExpiresAt = expiresAt
                };
                nextDebugImpact = (nextDebugImpact + 1) % debugImpactContacts.Length;
            }
#endif
        }

        [Conditional("UNITY_EDITOR")]
        private void RecordDebugLanding(int side, Vector3 predictedHip, Vector3 preferred,
            float urgency, float landingPlaneHeight)
        {
#if UNITY_EDITOR
            if (!showLandingPrediction)
                return;
            if (debugLandings == null || debugLandings.Length != feet.Length)
                debugLandings = new DebugLanding[feet.Length];
            debugLandings[side] = new DebugLanding
            {
                PredictedHip = predictedHip,
                Preferred = preferred,
                Urgency = urgency,
                PlaneHeight = landingPlaneHeight
            };
            debugLandingMask |= 1 << side;
#endif
        }

#if UNITY_EDITOR
        [Header("场景调试")]
        [SerializeField, InspectorName("显示地面探测射线")]
        [Tooltip("蓝色为髋部扇形探测，黄色为落点竖直复采，紫色为法线采样。橙色叉号表示被过滤的最近命中。")]
        private bool showGroundProbes;

        [SerializeField, InspectorName("显示脚步落点与接触")]
        [Tooltip("显示两脚的预期落点、地面候选点、锁定点和接触法线。")]
        private bool showFootContacts;

        [FormerlySerializedAs("showBalanceCone")]
        [SerializeField, InspectorName("显示落脚预测")]
        [Tooltip("显示当前全身质心、目标重心点、预测髋部、候选落脚方向与落脚触发高度。")]
        private bool showLandingPrediction;

        [SerializeField, InspectorName("显示盆骨冲击接触")]
        [Tooltip("显示盆骨发生物理碰撞时收到的接触点与法线。")]
        private bool showImpactContacts;

        [SerializeField, InspectorName("显示当前速度")]
        [Tooltip("盆骨当前世界速度，单位为米/秒。")]
        private bool showPelvisVelocity;

        [SerializeField, InspectorName("显示预期速度")]
        [Tooltip("盆骨相对地面的目标速度，单位为米/秒。")]
        private bool showTargetGroundVelocity;

        [SerializeField, InspectorName("显示当前加速度")]
        [Tooltip("盆骨当前世界加速度，单位为米/秒²。")]
        private bool showPelvisAcceleration;

        [SerializeField, InspectorName("显示预期加速度")]
        [Tooltip("速度追踪计算出的地面相对加速度，单位为米/秒²。")]
        private bool showTargetGroundAcceleration;

        [SerializeField, InspectorName("显示角速度")]
        [Tooltip("箭头指向盆骨当前旋转轴，数值为度/秒。")]
        private bool showPelvisAngularVelocity;

        private struct DebugImpactContact
        {
            internal Vector3 Point;
            internal Vector3 Normal;
            internal float ExpiresAt;
        }

        private struct DebugLanding
        {
            internal Vector3 PredictedHip;
            internal Vector3 Preferred;
            internal float Urgency;
            internal float PlaneHeight;
        }

        private Vector3[] debugFootGoals;
        private int debugFootGoalMask;
        private DebugImpactContact[] debugImpactContacts;
        private int nextDebugImpact;
        private DebugLanding[] debugLandings;
        private int debugLandingMask;
        private Rect[] debugLabelRects;
        private int debugLabelCount;
        private static readonly GUIContent DebugLabelContent = new GUIContent();
        private static GUIStyle debugLabelStyle;

        private void OnDrawGizmos()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || body == null)
                return;

            debugLabelCount = 0;
            Color previousColor = Gizmos.color;
            if (showGroundProbes)
                DrawGroundProbes();
            if (showFootContacts)
                DrawFootContacts();
            if (showLandingPrediction)
            {
                if (groundFrame.Valid && !player.IsRagdoll)
                {
                    Color balanceColor = new Color(0.36f, 0.98f, 0.82f);
                    DrawDebugMarker(CenterOfMass, 0.025f, balanceColor, "全身质心");
                    DrawDebugMarker(TargetBalancePoint, 0.030f, balanceColor,
                        $"目标重心点 · {Vector3.Angle(-Up, TargetBalanceDirection):F1}°");
                    Gizmos.DrawLine(PelvisPosition, TargetBalancePoint);
                }
                DrawLandingPrediction();
            }
            if (showImpactContacts)
                DrawImpactContacts();

            Vector3 origin = PelvisPosition;
            if (showPelvisVelocity)
                DrawDebugVector(origin, PelvisVelocity, 0.24f, new Color(0.2f, 0.95f, 1f), "当前速度", "米/秒");
            if (showTargetGroundVelocity)
                DrawDebugVector(origin + Up * 0.12f, TargetGroundVelocity, 0.24f,
                    new Color(0.2f, 1f, 0.43f), "预期速度", "米/秒");
            if (showPelvisAcceleration)
                DrawDebugVector(origin + Up * 0.24f, PelvisAcceleration, 0.075f,
                    new Color(1f, 0.53f, 0.20f), "当前加速度", "米/秒²");
            if (showTargetGroundAcceleration)
                DrawDebugVector(origin + Up * 0.36f, TargetGroundAcceleration, 0.075f,
                    new Color(1f, 0.87f, 0.25f), "预期加速度", "米/秒²");
            if (showPelvisAngularVelocity)
                DrawDebugVector(origin + Up * 0.48f, PelvisAngularVelocity * Mathf.Rad2Deg, 0.003f,
                    new Color(0.94f, 0.52f, 1f), "角速度", "度/秒");
            Gizmos.color = previousColor;
        }

        private void DrawGroundProbes()
        {
            for (int index = 0; index < ground.ProbeCount; index++)
            {
                BipedGround.Probe probe = ground.GetProbe(index);
                Color color;
                switch (probe.Kind)
                {
                    case BipedGround.ProbeKind.SupportPlane:
                        color = new Color(0.30f, 0.95f, 0.68f);
                        break;
                    case BipedGround.ProbeKind.Target:
                        color = new Color(1f, 0.79f, 0.13f);
                        break;
                    case BipedGround.ProbeKind.Normal:
                        color = new Color(0.84f, 0.54f, 1f);
                        break;
                    default:
                        color = new Color(0.28f, 0.64f, 1f);
                        break;
                }
                Gizmos.color = new Color(color.r, color.g, color.b, 0.28f);
                Gizmos.DrawLine(probe.Origin, probe.End);
                Vector3 direction = (probe.End - probe.Origin).normalized;
                if (!float.IsPositiveInfinity(probe.HitDistance))
                {
                    Vector3 hit = probe.Origin + direction * probe.HitDistance;
                    Gizmos.color = color;
                    Gizmos.DrawLine(probe.Origin, hit);
                    Gizmos.DrawWireSphere(hit, 0.012f);
                }
                if (!float.IsPositiveInfinity(probe.RejectedDistance))
                {
                    Vector3 rejected = probe.Origin + direction * probe.RejectedDistance;
                    Vector3 mark = Vector3.right * 0.018f;
                    Vector3 rise = Up * 0.018f;
                    Gizmos.color = new Color(1f, 0.50f, 0.16f);
                    Gizmos.DrawLine(rejected - mark - rise, rejected + mark + rise);
                    Gizmos.DrawLine(rejected - mark + rise, rejected + mark - rise);
                }
            }
        }

        private void DrawLandingPrediction()
        {
            for (int side = 0; side < feet.Length; side++)
            {
                if ((debugLandingMask & (1 << side)) == 0)
                    continue;

                DebugLanding landing = debugLandings[side];
                string name = side == 0 ? "左脚" : side == 1 ? "右脚" : $"第 {side + 1} 只脚";
                Color color = Color.Lerp(new Color(0.30f, 0.76f, 1f), new Color(1f, 0.53f, 0.19f),
                    landing.Urgency);
                using (new Handles.DrawingScope(color))
                    Handles.DrawDottedLine(feet[side].Hip, landing.PredictedHip, 4f);
                DrawDebugMarker(landing.PredictedHip, 0.024f, color, name + "预测髋部");
                Gizmos.DrawLine(landing.PredictedHip, landing.Preferred);
                Gizmos.DrawWireSphere(landing.Preferred, 0.018f);

                if (float.IsNaN(landing.PlaneHeight) || float.IsInfinity(landing.PlaneHeight))
                    continue;
                Vector3 threshold = landing.PredictedHip;
                threshold += Up * (landing.PlaneHeight - Vector3.Dot(threshold, Up));
                Vector3 tick = Vector3.right * 0.065f;
                Gizmos.DrawLine(threshold - tick, threshold + tick);
                Gizmos.DrawLine(landing.PredictedHip, threshold);
                DrawDebugLabel(threshold, color,
                    $"{name}落脚触发高度 {landing.PlaneHeight:F2} 米 · 紧迫度 {landing.Urgency:P0}");
            }
        }

        private void DrawFootContacts()
        {
            for (int side = 0; side < feet.Length; side++)
            {
                Foot foot = feet[side];
                if (!foot.Available)
                    continue;

                string name = side == 0 ? "左脚" : side == 1 ? "右脚" : $"第 {side + 1} 只脚";
                if ((debugFootGoalMask & (1 << side)) != 0)
                    DrawDebugMarker(debugFootGoals[side], 0.038f, new Color(0.92f, 0.49f, 1f), name + "预期落点");
                if (foot.Planted)
                {
                    DrawDebugMarker(foot.Sole, 0.032f, Color.green, name + "锁定点");
                    Gizmos.DrawLine(foot.Sole, foot.Sole + foot.Normal * 0.16f);
                }
                else if (foot.HasCandidate && (debugFootGoalMask & (1 << side)) != 0)
                {
                    DrawDebugMarker(foot.Candidate, 0.026f, new Color(0.22f, 0.95f, 1f), name + "地面候选点");
                    Gizmos.DrawLine(foot.Hip, foot.Candidate);
                    Gizmos.DrawLine(foot.Candidate, foot.Candidate + foot.Normal * 0.16f);
                }
            }
        }

        private void DrawImpactContacts()
        {
            if (debugImpactContacts == null)
                return;
            Gizmos.color = new Color(1f, 0.38f, 0.19f);
            float now = Time.unscaledTime;
            foreach (DebugImpactContact contact in debugImpactContacts)
            {
                if (contact.ExpiresAt <= now)
                    continue;
                Gizmos.DrawWireSphere(contact.Point, 0.032f);
                Gizmos.DrawLine(contact.Point, contact.Point + contact.Normal * 0.18f);
            }
        }

        private void DrawDebugMarker(Vector3 point, float radius, Color color, string label)
        {
            Gizmos.color = color;
            Gizmos.DrawWireSphere(point, radius);
            DrawDebugLabel(point + Up * radius, color, label);
        }

        private void DrawDebugVector(Vector3 origin, Vector3 vector, float scale, Color color, string title, string unit)
        {
            Gizmos.color = color;
            Vector3 end = origin + vector * scale;
            float size = Vector3.Distance(origin, end);
            if (size > 0.001f)
            {
                Gizmos.DrawLine(origin, end);
                Vector3 direction = vector.normalized;
                Vector3 side = Vector3.Cross(direction, Up).normalized;
                if (side.sqrMagnitude < 0.01f)
                    side = Vector3.right;
                float head = Mathf.Min(0.14f, size * 0.35f);
                Vector3 basePoint = end - direction * head;
                Gizmos.DrawLine(end, basePoint + side * (head * 0.5f));
                Gizmos.DrawLine(end, basePoint - side * (head * 0.5f));
            }
            else
            {
                Gizmos.DrawWireSphere(origin, 0.015f);
            }
            DrawDebugLabel(end, color, $"{title} {vector.magnitude:F2} {unit}");
        }

        private void DrawDebugLabel(Vector3 point, Color color, string caption)
        {
            if (debugLabelStyle == null)
            {
                debugLabelStyle = new GUIStyle(EditorStyles.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(5, 5, 2, 2)
                };
                debugLabelStyle.normal.background = Texture2D.blackTexture;
            }
            debugLabelStyle.normal.textColor = color;
            DebugLabelContent.text = caption;
            Camera camera = Camera.current;
            if (camera == null)
            {
                Handles.Label(point, DebugLabelContent, debugLabelStyle);
                return;
            }

            Vector3 screen = camera.WorldToScreenPoint(point);
            if (screen.z <= 0f)
                return;

            float pixelScale = EditorGUIUtility.pixelsPerPoint;
            Vector2 size = debugLabelStyle.CalcSize(DebugLabelContent) * pixelScale;
            Rect viewport = camera.pixelRect;
            float x = Mathf.Clamp(screen.x + 5f * pixelScale, viewport.xMin, Mathf.Max(viewport.xMin, viewport.xMax - size.x));
            var labelRect = new Rect(x, -screen.y, size.x, size.y);
            // 用屏幕矩形错开文字，使标签间距不随场景缩放而变化。
            debugLabelRects ??= new Rect[feet.Length * 4 + 5];
            float gap = 2f * pixelScale;
            bool stackDown = screen.y - viewport.yMin > (size.y + gap) * (debugLabelCount + 1);
            bool moved;
            do
            {
                moved = false;
                for (int i = 0; i < debugLabelCount; i++)
                {
                    Rect previous = debugLabelRects[i];
                    if (!labelRect.Overlaps(previous))
                        continue;
                    labelRect.y = stackDown ? previous.yMax + gap : previous.yMin - labelRect.height - gap;
                    moved = true;
                }
            } while (moved);
            debugLabelRects[debugLabelCount++] = labelRect;

            Vector3 anchor = camera.ScreenToWorldPoint(new Vector3(labelRect.x, -labelRect.y, screen.z));
            if (Mathf.Abs(labelRect.y + screen.y) > gap)
                Gizmos.DrawLine(point, anchor);
            Handles.Label(anchor, DebugLabelContent, debugLabelStyle);
        }
#endif
    }
}
