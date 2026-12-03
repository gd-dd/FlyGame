using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [AddComponentMenu("FlyGame/角色/双足键鼠输入")]
    public sealed class PlayerBipedInput : MonoBehaviour
    {
        [SerializeField, InspectorName("双足控制器")]
        private PlayerBipedController controller;

        [SerializeField, InspectorName("环绕相机")]
        private PlayerThirdPersonCamera orbitCamera;

        private bool walking;
        private bool strafing;
        private bool looking;
        private bool suppressLeftReach;

        public void Bind(PlayerBipedController controller, PlayerThirdPersonCamera orbitCamera)
        {
            if (this.controller != controller)
                ClearInput();

            this.controller = controller;
            this.orbitCamera = orbitCamera;
        }

        private void Update()
        {
            if (controller == null)
                return;

            if (!Input.GetMouseButton(0))
                suppressLeftReach = false;
            if (orbitCamera != null && orbitCamera.ConsumedCaptureClick)
                suppressLeftReach = true;
            if (Input.GetMouseButtonDown(0) && !suppressLeftReach)
                controller.RequestRecovery();

            if (Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.RightControl))
                walking = !walking;
            if (Input.GetKeyDown(KeyCode.Tab))
                strafing = !strafing;
            if (Input.GetKeyDown(KeyCode.R))
                looking = !looking;

            Vector3 forward = orbitCamera != null ? orbitCamera.PlanarForward
                : Vector3.ProjectOnPlane(controller.PelvisOrientation * Vector3.forward, controller.Up).normalized;
            Vector3 right = orbitCamera != null ? orbitCamera.PlanarRight : Vector3.Cross(controller.Up, forward);
            Vector3 movement = right * Input.GetAxisRaw("Horizontal") + forward * Input.GetAxisRaw("Vertical");
            bool sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            controller.SetInput(movement, walking, sprint, Input.GetKey(KeyCode.Space), strafing);
            bool captured = orbitCamera == null || Cursor.lockState == CursorLockMode.Locked;
            controller.SetHandInput(captured && !suppressLeftReach && Input.GetMouseButton(0),
                captured && Input.GetMouseButton(1), orbitCamera != null ? orbitCamera.ViewForward : forward, looking);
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
