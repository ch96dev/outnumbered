using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SalsuPrototype
{
    // 스테이지의 처음 카메라 시점과 움직일 수 있는 범위. 맵이 넓으면 범위만 늘린다 (GDD [확정]: 조작과 카메라는 모든 스테이지가 같다).
    // 기본값은 살수대첩: 적 진영, 둑, 숲 복병(x≈8, z≈6), 방어선(z 9)이 모두 위아래 HUD 사이에 보이도록 맞춘 값 (1600×900 기준. 화면이 더 크면 여유가 는다)
    [System.Serializable]
    public class CameraView
    {
        public Vector3 pivot = new Vector3(0.5f, -0.3f, 4f);
        public float yaw = 5f;
        public float pitch = 60f;
        public float distance = 24.75f;
        [Tooltip("확대·축소 거리 범위")]
        public float minDistance = 6f, maxDistance = 34f;
        [Tooltip("보는 지점이 맵 가운데에서 벗어날 수 있는 거리 (x, z)")]
        public Vector2 panLimit = new Vector2(18f, 11f);
    }

    // RTS식 카메라. 시점과 범위는 StageDirector가 스테이지의 CameraView로 정한다(UseView).
    // - 오른쪽 마우스 드래그: 회전 / 휠: 확대·축소 / WASD·방향키: 이동 / 화면 가장자리: 이동(옵션)
    // Input System 패키지와 기존 Input Manager 둘 다 지원한다.
    [RequireComponent(typeof(Camera))]
    public class RtsCamera : MonoBehaviour
    {
        public Vector3 pivot;
        public float yaw, pitch, distance;
        public float minDistance, maxDistance;
        public Vector2 panLimit;

        public float minPitch = 25f, maxPitch = 80f;
        public float rotateSpeed = 0.25f;
        public float zoomSpeed = 1.2f;
        public float panSpeed = 8f;
        public bool edgeScroll = false;
        [System.NonSerialized] public bool locked;   // 브리핑이나 메뉴가 떠 있는 동안 조작을 받지 않는다
        public float edgeSize = 12f;

        public void UseView(CameraView view)
        {
            pivot = view.pivot;
            yaw = view.yaw;
            pitch = view.pitch;
            distance = view.distance;
            minDistance = view.minDistance;
            maxDistance = view.maxDistance;
            panLimit = view.panLimit;
        }

        void LateUpdate()
        {
            Vector2 mouseDelta = Vector2.zero, mousePos = Vector2.zero, move = Vector2.zero;
            float scroll = 0f;
            bool rotating = false;

#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (mouse != null)
            {
                rotating = mouse.rightButton.isPressed || mouse.middleButton.isPressed;
                mouseDelta = mouse.delta.ReadValue();
                mousePos = mouse.position.ReadValue();
                scroll = mouse.scroll.ReadValue().y;
                // Input System 1.8+ 기본값(UniformAcrossAllPlatforms)은 휠 한 칸을 ±1로 준다.
                // 플랫폼 원래 범위(Windows는 한 칸에 ±120)를 쓰는 설정이면 한 칸 = 1로 맞춘다.
                if (InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange)
                    scroll /= 120f;
            }
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1;
            }
#else
            rotating = Input.GetMouseButton(1) || Input.GetMouseButton(2);
            mouseDelta = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f;
            mousePos = Input.mousePosition;
            scroll = Input.mouseScrollDelta.y;
            move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#endif

            if (locked)
            {
                rotating = false;
                scroll = 0f;
                move = Vector2.zero;
            }

            if (rotating)
            {
                yaw += mouseDelta.x * rotateSpeed;
                pitch = Mathf.Clamp(pitch - mouseDelta.y * rotateSpeed, minPitch, maxPitch);
            }

            distance = Mathf.Clamp(distance - scroll * zoomSpeed, minDistance, maxDistance);

            if (edgeScroll && !rotating && !locked)
            {
                if (mousePos.x < edgeSize) move.x -= 1;
                if (mousePos.x > Screen.width - edgeSize) move.x += 1;
                if (mousePos.y < edgeSize) move.y -= 1;
                if (mousePos.y > Screen.height - edgeSize) move.y += 1;
            }

            if (move.sqrMagnitude > 0f)
            {
                var rot = Quaternion.Euler(0f, yaw, 0f);
                var forward = rot * Vector3.back;
                var right = rot * Vector3.left;
                pivot += (right * move.x + forward * move.y) * panSpeed * Time.deltaTime * (distance / 16f);
                pivot.x = Mathf.Clamp(pivot.x, -panLimit.x, panLimit.x);
                pivot.z = Mathf.Clamp(pivot.z, -panLimit.y, panLimit.y);
            }

            var orbit = Quaternion.Euler(pitch, yaw + 180f, 0f);
            transform.position = pivot + orbit * new Vector3(0f, 0f, -distance);
            transform.LookAt(pivot);
        }
    }
}
