// SupraNova - draggable sun / moon arc over the diorama (Play mode), like Sandcastle's photo mode.
// Drag the sun along the white arc to change the time of day; the lighting blends sunrise -> midday -> sunset.
// Drag the sun past either end of the arc to set it - the moon rises there and you keep dragging through the night.
// Clicking the sun / moon (without dragging) also swaps them instantly.
// Press H to hide / show the arc.
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SupraNova.CozyBeach
{
    public class CozySunArc : MonoBehaviour
    {
        public CozyLightingMode lighting;
        public Camera cam;
        public Vector3 center = Vector3.zero;
        public float radius = 27f;
        public float lineWidth = 0.14f;
        public bool showArc = true;
        [Range(0f, 1f)] public float startTime = 0.42f;

        const int Segments = 96;
        LineRenderer line;
        Transform sunHandle, moonHandle;
        bool dragging, moved, endLatch;
        public static bool Dragging;   // read by CozyWaterTrail so dragging the sun never splashes the water
        Vector2 pressPos;

        void Start()
        {
            if (lighting == null) lighting = FindFirstObjectByType<CozyLightingMode>();
            if (cam == null) cam = Camera.main;
            if (lighting == null || cam == null) { enabled = false; return; }

            var lineMat = new Material(Shader.Find("Sprites/Default"));
            line = new GameObject("Sun Arc Line").AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = true;
            line.positionCount = Segments + 1;
            line.widthMultiplier = lineWidth;
            line.material = lineMat;
            line.startColor = line.endColor = new Color(1f, 1f, 1f, 0.9f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 4;
            for (int i = 0; i <= Segments; i++) line.SetPosition(i, ArcPoint(i / (float)Segments));

            sunHandle = MakeHandle("Sun Handle", new Color(1f, 0.97f, 0.88f), 1.25f);
            moonHandle = MakeHandle("Moon Handle", new Color(0.82f, 0.88f, 1f), 0.95f);
            // dark disc offset over the moon makes a crescent
            var bite = MakeHandle("Moon Shadow", new Color(0.05f, 0.07f, 0.14f), 0.85f);
            bite.SetParent(moonHandle, false);
            bite.localPosition = new Vector3(0.32f, 0.12f, 0.3f);
            bite.localScale = Vector3.one * 0.9f;
            bite.GetComponent<MeshRenderer>().sharedMaterial.renderQueue = 3100;

            lighting.SetSunTime(startTime, false);
            Refresh();
        }

        Transform MakeHandle(string name, Color c, float size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * size;
            var mr = go.GetComponent<MeshRenderer>();
            var m = new Material(Shader.Find("Sprites/Default"));
            m.color = c;
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        Vector3 ArcPoint(float t) { return center + lighting.SunDirection(t) * radius; }

        void Refresh()
        {
            bool isMoon = lighting.moon;
            Vector3 p = ArcPoint(lighting.sunTime);
            sunHandle.position = p; moonHandle.position = p;
            moonHandle.rotation = Quaternion.LookRotation(cam.transform.position - p);
            sunHandle.gameObject.SetActive(showArc && !isMoon);
            moonHandle.gameObject.SetActive(showArc && isMoon);
            line.enabled = showArc;
        }

        bool Pointer(out Vector2 pos, out bool down, out bool held, out bool up, out bool toggleKey)
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            toggleKey = kb != null && kb.hKey.wasPressedThisFrame;
            if (mouse == null) { pos = Vector2.zero; down = held = up = false; return false; }
            pos = mouse.position.ReadValue();
            down = mouse.leftButton.wasPressedThisFrame;
            held = mouse.leftButton.isPressed;
            up = mouse.leftButton.wasReleasedThisFrame;
            return true;
#else
            pos = Input.mousePosition;
            down = Input.GetMouseButtonDown(0);
            held = Input.GetMouseButton(0);
            up = Input.GetMouseButtonUp(0);
            toggleKey = Input.GetKeyDown(KeyCode.H);
            return true;
#endif
        }

        float NearestT(Vector2 mouse, out float pixelDist)
        {
            float best = lighting.sunTime, bestD = float.MaxValue;
            for (int i = 0; i <= 200; i++)
            {
                float t = i / 200f;
                Vector3 sp = cam.WorldToScreenPoint(ArcPoint(t));
                if (sp.z <= 0f) continue;
                float d = Vector2.Distance(mouse, sp);
                if (d < bestD) { bestD = d; best = t; }
            }
            pixelDist = bestD;
            return best;
        }

        // true when the pointer is beyond the arc's end point (further out along the arc's direction, or below it)
        bool PastEnd(Vector2 mouse, float t)
        {
            Vector3 e = cam.WorldToScreenPoint(ArcPoint(t < 0.5f ? 0f : 1f));
            Vector3 inner = cam.WorldToScreenPoint(ArcPoint(t < 0.5f ? 0.06f : 0.94f));
            Vector2 outward = ((Vector2)e - (Vector2)inner).normalized;
            Vector2 rel = mouse - (Vector2)e;
            return Vector2.Dot(rel, outward) > 25f || rel.y < -40f;
        }

        void Update()
        {
            Vector2 mp; bool down, held, up, key;
            if (!Pointer(out mp, out down, out held, out up, out key)) return;
            if (key) { showArc = !showArc; Refresh(); }
            if (!showArc) return;

            if (down && !CozyWorldViewer.AltHeld())
            {
                Vector3 hp = cam.WorldToScreenPoint(ArcPoint(lighting.sunTime));
                float dHandle = hp.z > 0f ? Vector2.Distance(mp, hp) : float.MaxValue;
                float dArc; NearestT(mp, out dArc);
                if (dHandle < 45f || dArc < 22f) { dragging = true; moved = dHandle >= 45f; pressPos = mp; }
            }
            if (dragging && held)
            {
                if (Vector2.Distance(mp, pressPos) > 5f) moved = true;
                if (moved)
                {
                    float d;
                    float t = NearestT(mp, out d);
                    if (Mathf.Abs(t - lighting.sunTime) > 1e-4f) { lighting.SetSunTime(t, lighting.moon); Refresh(); }
                    // dragged past the end of the arc: the sun sets and the moon rises there (or the reverse)
                    bool atEnd = t <= 0.004f || t >= 0.996f;
                    if (!atEnd && t > 0.03f && t < 0.97f) endLatch = false;
                    if (atEnd && !endLatch && d > 60f && PastEnd(mp, t))
                    {
                        lighting.SetSunTime(t, !lighting.moon);
                        Refresh();
                        endLatch = true;
                    }
                }
            }
            if (dragging && up)
            {
                if (!moved) { lighting.SetSunTime(lighting.sunTime, !lighting.moon); Refresh(); }
                dragging = false;
            }
        }

        void LateUpdate()
        {
            Dragging = dragging;
            if (moonHandle != null && cam != null) moonHandle.rotation = Quaternion.LookRotation(cam.transform.position - moonHandle.position);
        }
    }
}
