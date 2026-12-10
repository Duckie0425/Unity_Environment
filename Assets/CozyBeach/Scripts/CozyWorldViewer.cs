// SupraNova - free "world viewer" camera for Play mode, with the same controls as Unity's Scene view:
//   Right mouse + drag        look around
//   Right mouse + W A S D     fly   (Q / E = down / up, Shift = faster, scroll while flying = change fly speed)
//   Middle mouse + drag       pan
//   Alt + left mouse drag     orbit around the point you're looking at
//   Alt + right mouse drag    zoom (dolly)
//   Scroll wheel              zoom toward the view centre
//   F                         reset to the starting view
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SupraNova.CozyBeach
{
    [RequireComponent(typeof(Camera))]
    public class CozyWorldViewer : MonoBehaviour
    {
        public float lookSpeed = 0.18f;
        public float flySpeed = 12f;
        public float fastMultiplier = 3f;
        public float panSpeed = 0.0025f;
        public float zoomSpeed = 0.12f;
        public float minHeight = 0.6f;
        public float smoothing = 14f;

        Vector3 startPos; Quaternion startRot;
        Vector3 targetPos; float yaw, pitch;
        float pivotDist = 35f;

        public static bool AltHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; return kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
#else
            return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
#endif
        }

        void Start()
        {
            startPos = transform.position; startRot = transform.rotation;
            ResetView();
        }

        void ResetView()
        {
            transform.SetPositionAndRotation(startPos, startRot);
            targetPos = startPos;
            Vector3 e = startRot.eulerAngles; yaw = e.y; pitch = e.x > 180f ? e.x - 360f : e.x;
            // pivot = where the view centre hits the ground plane
            Vector3 f = transform.forward;
            pivotDist = f.y < -0.05f ? -startPos.y / f.y : 35f;
        }

        void Update()
        {
            Vector2 delta = Vector2.zero; float scroll = 0f;
            bool rmb = false, mmb = false, lmb = false, fast = false, reset = false;
            float fx = 0f, fy = 0f, fz = 0f;
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current; var kb = Keyboard.current;
            if (mouse == null) return;
            delta = mouse.delta.ReadValue();
            float rawScroll = mouse.scroll.ReadValue().y;
            scroll = Mathf.Abs(rawScroll) >= 20f ? rawScroll / 120f : rawScroll; // works whether the Input System reports 120 or 1 per notch
            rmb = mouse.rightButton.isPressed; mmb = mouse.middleButton.isPressed; lmb = mouse.leftButton.isPressed;
            if (kb != null)
            {
                fast = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                reset = kb.fKey.wasPressedThisFrame;
                fx = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                fz = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                fy = (kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f);
            }
#else
            delta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
            scroll = Input.mouseScrollDelta.y;
            rmb = Input.GetMouseButton(1); mmb = Input.GetMouseButton(2); lmb = Input.GetMouseButton(0);
            fast = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            reset = Input.GetKeyDown(KeyCode.F);
            fx = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
            fz = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
            fy = (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f);
#endif
            if (reset) { ResetView(); return; }
            bool alt = AltHeld();
            float speedMul = fast ? fastMultiplier : 1f;
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);

            if (alt && lmb)
            {
                // orbit around the pivot in front of the camera
                Vector3 pivot = targetPos + rot * Vector3.forward * pivotDist;
                yaw += delta.x * lookSpeed; pitch = Mathf.Clamp(pitch - delta.y * lookSpeed, -5f, 89f);
                rot = Quaternion.Euler(pitch, yaw, 0f);
                targetPos = pivot - rot * Vector3.forward * pivotDist;
            }
            else if (alt && rmb)
            {
                float d = (delta.x - delta.y) * zoomSpeed * 0.1f * pivotDist * 0.1f;
                Dolly(rot, d);
            }
            else if (rmb)
            {
                yaw += delta.x * lookSpeed; pitch = Mathf.Clamp(pitch - delta.y * lookSpeed, -89f, 89f);
                rot = Quaternion.Euler(pitch, yaw, 0f);
                Vector3 move = new Vector3(fx, 0f, fz);
                if (move.sqrMagnitude > 1f) move.Normalize();
                targetPos += (rot * move + Vector3.up * fy) * flySpeed * speedMul * Time.unscaledDeltaTime;
                if (Mathf.Abs(scroll) > 0.01f) flySpeed = Mathf.Clamp(flySpeed * (1f + 0.15f * scroll), 1f, 80f);
                scroll = 0f;
            }
            else if (mmb)
            {
                float k = panSpeed * pivotDist * speedMul;
                targetPos += (rot * Vector3.right) * (-delta.x * k) + (rot * Vector3.up) * (-delta.y * k);
            }
            if (Mathf.Abs(scroll) > 0.01f) Dolly(rot, scroll * zoomSpeed * pivotDist * speedMul);

            if (targetPos.y < minHeight) targetPos.y = minHeight;
            float a = 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime);
            transform.position = Vector3.Lerp(transform.position, targetPos, a);
            transform.rotation = Quaternion.Slerp(transform.rotation, rot, a);
        }

        void Dolly(Quaternion rot, float amount)
        {
            float d = Mathf.Min(amount, pivotDist - 2f);
            targetPos += rot * Vector3.forward * d;
            pivotDist = Mathf.Max(2f, pivotDist - d);
        }
    }
}
