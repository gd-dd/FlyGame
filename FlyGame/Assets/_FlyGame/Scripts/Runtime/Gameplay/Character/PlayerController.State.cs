// 角色意图、行为状态和身体控制度。读取键鼠请求、接触与外部碰撞冲量。
// 以目标速度区分停走跑冲。蓄力改变目标高度，松开后先屈膝再发力，离开支撑结束蹬地。
// 返回：向镜头、调试与后续动画提供只读状态。副作用：暂存两物理步之间的短按和撞击。
// 位置导读：第 66 行 SetInput，第 96 行 UpdateBalance，第 109 行 StepState，第 125 行 UpdateJump，第 149 行 ReadyToPush。
using UnityEngine;

namespace FlyGame.Characters
{
    public sealed partial class PlayerController
    {
        public enum MotionState { Ground, Air, Unbalanced }
        private enum JumpPhase { None, Charging, Crouching, Pushing }

        [Header("相对地面速度")]
        [SerializeField, InspectorName("行走速度（米/秒）"), Min(0)]
        [Tooltip("按 Ctrl 切换行走和奔跑。")] private float walkSpeed = 1f;
        [SerializeField, InspectorName("奔跑速度（米/秒）"), Min(0)]
        [Tooltip("默认移动速度，沿可支撑的地面计量。")] private float runSpeed = 5f;
        [SerializeField, InspectorName("疾跑速度（米/秒）"), Min(0)]
        [Tooltip("按住 Shift 临时使用的目标地速。")] private float sprintSpeed = 10f;

        [Header("跳跃")]
        [SerializeField, InspectorName("满蓄时长（秒）"), Min(0)]
        [Tooltip("按住空格从最小屈膝深度增加到最大深度所需时间。")] private float chargeTime = 0.5f;
        [SerializeField, InspectorName("最小屈膝深度（米）"), Min(0)]
        [Tooltip("轻点空格时的预备下蹲量，提供实际蹬地行程。")] private float minCrouch = 0.18f;
        [SerializeField, InspectorName("最大屈膝深度（米）"), Min(0)]
        [Tooltip("满蓄时的下蹲量，实际行程受球形碰撞体限制。")] private float maxCrouch = 0.48f;

        [Header("冲击与失衡")]
        [SerializeField, InspectorName("完全失控撞击速度差（米/秒）"), Min(0.01f)]
        [Tooltip("碰撞冲量除以质量得到速度变化。达到该值时从满控制度降至零。")]
        private float impactTolerance = 10f;
        [SerializeField, InspectorName("控制度恢复速度（每秒）"), Min(0)]
        [Tooltip("轻撞后自动恢复。失去承重能力后需按鼠标左键开始恢复。")]
        private float recoveryRate = 0.8f;

        public MotionState State { get; private set; } = MotionState.Air;
        public string StateName => State switch
        {
            MotionState.Unbalanced => "失衡",
            MotionState.Air => VelocityAlongUp > 0f ? "上升" : "下落",
            _ => GroundAction()
        };
        public float Balance { get; private set; } = 1f;
        public bool NeedsRecovery => needsRecovery;
        public float Charge { get; private set; }
        public bool Strafing { get; private set; }
        public bool Walking { get; private set; }
        public bool Looking { get; private set; }
        public bool LeftHand { get; private set; }
        public bool RightHand { get; private set; }
        public Vector3 ViewDirection { get; private set; }
        public Vector3 ImpactImpulse { get; private set; }

        private Vector3 movement;
        private Vector3 pendingImpulse;
        private bool sprinting;
        private bool jumpHeld;
        private bool jumpPressed;
        private bool needsRecovery;
        private JumpPhase jump;
        private float VelocityAlongUp => Vector3.Dot(Velocity, Up);
        private float DesiredSpeed => sprinting ? sprintSpeed : Walking ? walkSpeed : runSpeed;

        public void SetInput(Vector3 direction, bool walking, bool sprint, bool held, bool strafing)
        {
            movement = Vector3.ClampMagnitude(direction, 1f);
            Walking = walking;
            sprinting = sprint;
            Strafing = strafing;
            jumpPressed |= held && !jumpHeld;
            jumpHeld = held;
        }

        public void SetHandInput(bool left, bool right, Vector3 viewForward, bool looking)
        {
            LeftHand = left;
            RightHand = right;
            ViewDirection = viewForward;
            Looking = looking;
        }

        public void ClearInput()
        {
            SetInput(Vector3.zero, false, false, false, false);
            SetHandInput(false, false, Vector3.zero, false);
            jumpPressed = false;
            EndJump();
        }

        private void OnCollisionEnter(Collision collision) => pendingImpulse += collision.impulse;

        public void RequestRecovery() => needsRecovery = false;

        private void UpdateBalance()
        {
            ImpactImpulse = pendingImpulse;
            pendingImpulse = Vector3.zero;
            if (ImpactImpulse.sqrMagnitude > 0f)
            {
                Balance = Mathf.Max(0f, Balance - ImpactImpulse.magnitude / (Mass * impactTolerance));
                needsRecovery |= Balance == 0f || ForceLimit < Mass * Gravity.magnitude;
            }
            else if (!needsRecovery)
                Balance = Mathf.MoveTowards(Balance, 1f, recoveryRate * Time.fixedDeltaTime);
        }

        private void StepState()
        {
            bool lostControl = needsRecovery || Balance == 0f || (Balance < 1f && ForceLimit < Mass * Gravity.magnitude);
            State = lostControl ? MotionState.Unbalanced : SelectedIndex < 0 ? MotionState.Air : MotionState.Ground;

            if (State == MotionState.Ground && ForceLimit > Mass * Gravity.magnitude)
                UpdateJump();
            else
                EndJump();

            jumpPressed = false;
            SolveContact();
            if (State == MotionState.Ground && !HasSupport && jump == JumpPhase.None)
                State = MotionState.Air;
        }

        private void UpdateJump()
        {
            if (jumpPressed && jump == JumpPhase.None)
                jump = JumpPhase.Charging;
            if (jump == JumpPhase.Charging)
            {
                if (jumpHeld)
                    Charge = chargeTime > 0f ? Mathf.Min(1f, Charge + Time.fixedDeltaTime / chargeTime) : 1f;
                else
                    jump = JumpPhase.Crouching;
            }

            TargetHeight = RestHeight;
            if (jump == JumpPhase.None)
                return;

            float depth = Mathf.Lerp(minCrouch, maxCrouch, Charge);
            TargetHeight = Mathf.Max(Radius + Physics.defaultContactOffset, RestHeight - depth);
            if (jump == JumpPhase.Crouching && ReadyToPush(ground.Contact))
                jump = JumpPhase.Pushing;
            if (jump == JumpPhase.Pushing)
                TargetHeight = legLength;
        }

        private bool ReadyToPush(GroundProbe point)
        {
            float clearance = Vector3.Dot(Origin - point.End, point.Normal);
            float bottom = Mathf.Max(Radius + Physics.defaultContactOffset, TargetHeight * Vector3.Dot(Up, point.Normal));
            float descent = Mathf.Max(0f, Vector3.Dot(GroundVelocity - Velocity, point.Normal));
            float braking = ForceLimit / Mass + Vector3.Dot(Gravity, point.Normal);
            // 松键后卸力下蹲。在剩余行程刚好能刹住下降时开始蹬地，计入当前固定步的位移。
            float stopDistance = descent * descent / (2f * braking);
            return clearance - bottom <= stopDistance + descent * Time.fixedDeltaTime;
        }

        private void EndJump()
        {
            Charge = 0f;
            jump = JumpPhase.None;
            TargetHeight = core != null ? RestHeight : standingHeight;
        }

        private string GroundAction()
        {
            if (jump == JumpPhase.Pushing)
                return "蹬地";
            if (jump != JumpPhase.None)
                return "蓄力";
            if (Centering)
                return "回正";
            if (movement == Vector3.zero)
                return Vector3.ProjectOnPlane(Velocity - GroundVelocity, Up).sqrMagnitude > 0.01f ? "制动" : "站立";
            return sprinting ? "疾跑" : Walking ? "行走" : "奔跑";
        }
    }
}
