using System;
using System.ComponentModel;
using UnityEngine;
using UnityEngine.Serialization;

namespace FlyGame.Characters
{
    [Serializable]
    public sealed class BipedSettings
    {
        [Category("地面探测"), InspectorName("地面层"), Tooltip("足底、镜像落点和起身寻找地面时参与探测的碰撞层。")]
        public LayerMask GroundLayers = ~0;
        [InspectorName("地面射线长度（米）"), Tooltip("从盆骨或髋部发出的地面射线的最大距离。")]
        public float ProbeDistance = 10f;
        [InspectorName("落点扇形射线数（根）"), Tooltip("含落点中心的一根射线，其余射线分布在中心周围。填一只采样中心。")]
        public int ProbeCount = 7;
        [InspectorName("落点外围探测半径（米）"), Tooltip("落点外围射线的目标点到搜索中心的地面距离。")]
        public float ProbeRadius = 0.18f;
        [InspectorName("法线采样半径（米）"), Tooltip("从命中点向外围取样、平滑地面法线的距离。")]
        public float NormalSampleRadius = 0.06f;
        [InspectorName("可支撑坡度（度）"), Tooltip("以水平面为零度。坡度超过此值的命中不作为足底支撑。")]
        public float MaximumSlope = 40f;
        [InspectorName("台阶选点参考高度（米）"), Tooltip("候选高于预期落点这么多以后才开始增加选点代价。")]
        public float StepHeight = 0.18f;
        [InspectorName("足底对点容差（米）"), Tooltip("模拟足底与地面命中点的切向距离误差，供触地和位置比较使用。")]
        public float PlacementTolerance = 0.035f;

        [Category("走跑与转向"), InspectorName("步行速度（米/秒）"), Tooltip("步行档请求的地面相对速度。")]
        public float WalkSpeed = 1f;
        [InspectorName("奔跑速度（米/秒）"), Tooltip("奔跑档请求的地面相对速度。")]
        public float RunSpeed = 5f;
        [InspectorName("疾跑速度（米/秒）"), Tooltip("按住 Shift 时请求的地面相对速度。")]
        public float SprintSpeed = 10f;
        [InspectorName("单腿移动速度（米/秒）"), Tooltip("只有一条腿可用时，请求的地面相对速度。")]
        public float SingleLegSpeed = 2.21f;
        [InspectorName("速度追踪加速度上限（米/秒²）"), Tooltip("根据目标和实际地速差请求加速或减速时，使用的最大加速度绝对值。")]
        public float DriveAcceleration = 13f;
        [InspectorName("速度追踪响应时间（秒）"), Tooltip("速度误差除以该时间得到所需加速度，时间越短越积极。")]
        public float VelocityResponse = 0.20f;
        [InspectorName("移动输入死区（%）"), Tooltip("输入幅度低于该百分比时视为松开方向输入。键盘单方向为 100%。")]
        public float InputDeadZonePercent = 12f;
        [InspectorName("静止判定速度（米/秒）"), Tooltip("相对支撑面低于此速度时视为接近静止，也用于区分轻微减速。")]
        public float GroundSpeedTolerance = 0.18f;
        [InspectorName("盆骨最大转速（度/秒）"), Tooltip("足底有支撑时，盆骨追踪目标朝向的最大偏航速度。")]
        public float MaximumYawSpeed = 360f;

        [Category("落脚预测"), FormerlySerializedAs("BrakingReachRatio"), InspectorName("落脚平衡偏移上限（米/米腿长）")]
        [Tooltip("每米腿长允许的平衡偏移。预测髋位移另按实际速度、加速度和预计摆脚时间计算。")]
        public float StanceReachRatio = 0.45f;
        [InspectorName("加速度落点补偿（倍）"), Tooltip("维稳落点的反向偏移倍率，基准由期望水平加速度与重力的关系给出。")]
        public float AccelerationSupportScale = 1f;
        [InspectorName("摆脚惯性响应（秒）"), Tooltip("数值越大，髋对鞋底向后运动的制动越柔和。抬腿与向下触地仍由腿力和接触位置决定。")]
        public float SwingInertiaTime = 0.09f;

        [Category("足掌贴地"), InspectorName("离地抬跟幅度（度）"), Tooltip("后脚以前掌为支点蹬离时允许的最大抬跟角。")]
        public float ToeOffPitch = 48f;
        [InspectorName("锁足转角死区（度）"), Tooltip("脚掌着地时，身体和鞋底之间的扭角未超过该值会保持脚掌朝向。")]
        public float FootYawDeadZone = 12f;
        [InspectorName("锁足转角限位（度）"), Tooltip("足底锁定时身体相对脚掌可积累的最大扭角，超过时脚掌会跟转。")]
        public float FootYawLimit = 52f;
        [InspectorName("腾空脚掌跟随时间（秒）"), Tooltip("悬空足底追踪小腿朝向的响应时间，填零可立即对齐。")]
        public float FootRotationResponse = 0.045f;
        [InspectorName("足底接触厚度（米）"), Tooltip("脚掌离命中平面小于该厚度且正在下行时，可建立接触。也决定抬跟支点的过渡高度。")]
        public float FootContactSkin = 0.01f;
        [InspectorName("腿伸直余量（米）"), Tooltip("相对完全伸直时保留的距离，使目标站姿和摆脚留有少许屈膝空间。")]
        public float LegExtensionSlack = 0.005f;

        [Category("承重与下压"), InspectorName("速度下压系数（秒）")]
        [Tooltip("奔跑速度以内，实际地速每增加 1 米/秒，目标盆骨下降多少米。超过奔跑速度后下压逐渐趋近上限。")]
        public float SpeedCrouchPerSpeed = 0.012f;
        [InspectorName("速度下压上限（米）"), Tooltip("实际地速引起的最大目标降髋，受腿长及可达性约束。")]
        public float MaximumSpeedCrouchDepth = 0.085f;
        [InspectorName("加速度下压系数（秒²）"), Tooltip("每增加 1 米/秒² 的切向追速需求，目标盆骨下降多少米。速度下压与本项叠加，并受可用屈膝行程限制。")]
        public float AccelerationCrouchPerAcceleration = 0.006f;
        [InspectorName("左腿合力上限（牛）"), Tooltip("左腿支撑和牵引合力上限，也用于估算左足的摆动能力。")]
        public float LeftLegForce = 2300f;
        [InspectorName("右腿合力上限（牛）"), Tooltip("右腿支撑和牵引合力上限，也用于估算右足的摆动能力。")]
        public float RightLegForce = 2300f;
        [InspectorName("支撑高度响应（秒⁻²）"), Tooltip("平方根将当前和目标高度之差换算成恢复速度。上升速度仍受可用高度限制。")]
        public float HeightGain = 140f;
        [InspectorName("支撑速度响应（秒⁻¹）"), Tooltip("盆骨向安全恢复速度收敛的速率，数值越大越快，仍受腿力和上升高度限制。")]
        public float NormalDamping = 16f;
        [InspectorName("地面摩擦系数（倍）"), Tooltip("切向牵引力上限相对足底法向压力的倍数，填一时两者上限相等。")]
        public float GroundFriction = 1f;

        [Category("跳跃"), InspectorName("跳跃下压幅度（米）")]
        [Tooltip("静止满蓄力时的盆骨下压距离。与速度下压相加，并以两者较大的幅度作为总下压上限。")]
        public float JumpCrouchDepth = 0.2378f;
        [InspectorName("跳跃蓄力时长（秒）"), Tooltip("从按下空格到满蓄力经过的时间。填零时按下立即满蓄力。")]
        public float JumpChargeTime = 0.5f;
        [InspectorName("中力起跳速度（米/秒）"), Tooltip("短按空格、几乎没有蓄力时的起跳竖直速度。")]
        public float JumpMediumSpeed = 3.3f;
        [InspectorName("满力起跳速度（米/秒）"), Tooltip("达到满蓄力后，松键请求的起跳竖直速度。")]
        public float JumpFullSpeed = 6.4f;
        [InspectorName("离地起跳宽限（秒）"), Tooltip("失去足底支撑后仍可触发起跳的时间。")]
        public float JumpGrace = 0.15f;
        [InspectorName("松键起跳缓存（秒）"), Tooltip("松开空格后保留起跳请求的时间，用于即将触地时接住输入。")]
        public float JumpBuffer = 0.16f;

        [Category("姿态"), InspectorName("最大倾身（度）"), Tooltip("由水平加速度造成的上身倾斜角上限，也用于限制平衡轴的倾斜。")]
        public float MaximumLean = 30f;
        [InspectorName("实际加速度平滑时间（秒）"), Tooltip("采样盆骨实际加速度的平滑时间，影响镜像平衡轴和姿态。")]
        public float AccelerationFilter = 0.06f;

        [Category("碰撞与恢复"), InspectorName("布娃娃碰撞加速度（米/秒²）"), Tooltip("碰撞冲量换算的加速度达到该值时进入布娃娃状态。")]
        public float ImpactAccelerationThreshold = 100f;
        [InspectorName("碰撞加速度采样窗（秒）"), Tooltip("用碰撞冲量除以质量和该时长来估算冲击加速度。")]
        public float ImpactSampleWindow = 0.04f;
        [InspectorName("倒地眩晕时长（秒）"), Tooltip("进入布娃娃后，左键起身生效前的等待时间。")]
        public float StunTime = 0.7f;
        [InspectorName("起身地面搜索距离（米）"), Tooltip("倒地盆骨到可用于起身的地面的最大高度差。")]
        public float RecoveryGroundDistance = 1.4f;
        [InspectorName("空中阻力平衡速度（米/秒）"), Tooltip("速度达到该值时空气阻力与重力同量级。填零关闭模拟空气阻力。")]
        public float TerminalSpeed = 100f;

        internal float LegForce(int side) => Mathf.Max(0f, side == 0 ? LeftLegForce : RightLegForce);

        internal float RequestedSpeed(bool walking, bool sprinting, int legs)
        {
            if (legs < 2)
                return SingleLegSpeed;
            return sprinting ? SprintSpeed : walking ? WalkSpeed : RunSpeed;
        }
    }
}
