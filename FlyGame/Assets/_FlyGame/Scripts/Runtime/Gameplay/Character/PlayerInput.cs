// 将键鼠操作转换为角色的移动、起跳、朝向与手部意图。
// 输入：键鼠、相机朝向、核心上方向。计算：更新开关，把输入轴投影到当前重力的水平面。
// 返回：各帧入口无返回值。控制器持有最新意图，并记录空格按下和松开的顺序。
// 副作用：首次捕获光标的左键会被消耗，窗口失焦或组件禁用时清空输入。
// 位置导读：第 28 行 Start，第 38 行 Update，第 48 行 UpdateInputModes，第 61 行 SendMovement，第 75 行 SendHandInput，第 91 行 ClearInput。
using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController))]
    [AddComponentMenu("FlyGame/角色/玩家键鼠输入")]
    public sealed class PlayerInput : MonoBehaviour
    {
        [SerializeField, InspectorName("角色控制器")]
        [Tooltip("接收玩家意图的控制器。留空时自动读取本物体上的角色控制器。")]
        private PlayerController controller;

        [SerializeField, InspectorName("环绕相机")]
        [Tooltip("移动使用镜头的水平前方和右方。留空时使用主摄像机上的第三人称相机。")]
        private PlayerThirdPersonCamera orbitCamera;

        private bool walking;
        private bool strafing;
        private bool looking;
        private bool suppressLeftReach;

        private void Start()
        {
            if (controller == null)
                controller = GetComponent<PlayerController>();
            if (orbitCamera == null && Camera.main != null)
                orbitCamera = Camera.main.GetComponent<PlayerThirdPersonCamera>();
            if (orbitCamera != null && orbitCamera.Target == null)
                orbitCamera.Follow(controller);
        }

        private void Update()
        {
            if (controller == null || !Application.isFocused)
                return;

            UpdateInputModes();
            SendMovement();
            SendHandInput();
        }

        private void UpdateInputModes()
        {
            if (Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.RightControl))
                walking = !walking;
            if (Input.GetKeyDown(KeyCode.Tab))
                strafing = !strafing;
            if (Input.GetKeyDown(KeyCode.R))
                looking = !looking;
        }

        private Vector3 Forward => orbitCamera != null ? orbitCamera.PlanarForward
            : PlayerThirdPersonCamera.PlanarHeading(controller.transform.forward, controller.Up);

        private void SendMovement()
        {
            Vector3 forward = Forward;
            Vector3 right = orbitCamera != null ? orbitCamera.PlanarRight : Vector3.Cross(controller.Up, forward);
            Vector3 movement = right * Input.GetAxisRaw("Horizontal") + forward * Input.GetAxisRaw("Vertical");
            bool sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool jumpHeld = Input.GetKey(KeyCode.Space);

            // 短按可能在同一渲染帧内按下并松开。让控制器先收到按下，再收到释放。
            if (Input.GetKeyDown(KeyCode.Space) && !jumpHeld)
                controller.SetInput(movement, walking, sprint, true, strafing);
            controller.SetInput(movement, walking, sprint, jumpHeld, strafing);
        }

        private void SendHandInput()
        {
            if (!Input.GetMouseButton(0))
                suppressLeftReach = false;
            if (orbitCamera != null && orbitCamera.ConsumedCaptureClick)
                suppressLeftReach = true;

            bool captured = orbitCamera == null || Cursor.lockState == CursorLockMode.Locked;
            if (captured && !suppressLeftReach && Input.GetMouseButtonDown(0))
                controller.RequestRecovery();

            bool left = captured && !suppressLeftReach && Input.GetMouseButton(0);
            bool right = captured && Input.GetMouseButton(1);
            controller.SetHandInput(left, right, orbitCamera != null ? orbitCamera.ViewForward : Forward, looking);
        }

        private void OnDisable() => ClearInput();

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                ClearInput();
        }

        private void ClearInput()
        {
            if (controller != null)
                controller.ClearInput();
        }
    }
}
