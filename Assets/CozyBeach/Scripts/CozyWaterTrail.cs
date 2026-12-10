// SupraNova - run your finger through the water (Play mode).
//   Click on water          -> splash: droplets fly up + a big ripple ring
//   Click and hold / drag   -> a foamy wake trails behind the pointer, with ripple rings spreading out
// Works only over water (it checks the sand underneath). Alt+drag (camera orbit) and the sun arc are left alone.
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SupraNova.CozyBeach
{
    public class CozyWaterTrail : MonoBehaviour
    {
        public Camera cam;
        public float waterLevel = 0f;
        public float spacing = 0.22f;      // distance between wake points while dragging
        public float restInterval = 0.3f;  // new ring this often while holding still
        const int Max = 48;
        readonly Vector4[] pts = new Vector4[Max];
        int head;
        Vector3 last; float lastTime; bool holding;
        ParticleSystem splash;

        void Start()
        {
            if (cam == null) cam = Camera.main;
            for (int i = 0; i < Max; i++) pts[i] = new Vector4(0f, 0f, -100f, 0f);
            BuildSplash();
        }

        void OnDisable() { Shader.SetGlobalFloat("_CozyTrailOn", 0f); }

        bool Pointer(out Vector2 pos, out bool down, out bool held)
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current;
            if (m == null) { pos = Vector2.zero; down = held = false; return false; }
            pos = m.position.ReadValue(); down = m.leftButton.wasPressedThisFrame; held = m.leftButton.isPressed;
#else
            pos = Input.mousePosition; down = Input.GetMouseButtonDown(0); held = Input.GetMouseButton(0);
#endif
            return true;
        }

        // point on the water surface under the pointer, only if there is actually water there
        bool WaterPoint(Vector2 screen, out Vector3 p)
        {
            p = Vector3.zero;
            if (cam == null) return false;
            Ray ray = cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, new Vector3(0f, waterLevel, 0f));
            float d;
            if (!plane.Raycast(ray, out d)) return false;
            p = ray.GetPoint(d);
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(p.x, 50f, p.z), Vector3.down, out hit, 100f) && hit.point.y > waterLevel - 0.02f) return false;   // sand is above water here
            return Physics.Raycast(new Vector3(p.x, 50f, p.z), Vector3.down, out hit, 100f);   // inside the tile
        }

        void Add(Vector3 p, float kind)
        {
            pts[head] = new Vector4(p.x, p.z, Time.time, kind);
            head = (head + 1) % Max;
            last = p; lastTime = Time.time;
        }

        void Update()
        {
            Vector2 mp; bool down, held;
            bool ok = Pointer(out mp, out down, out held);
            if (ok && !CozyWorldViewer.AltHeld() && !CozySunArc.Dragging)
            {
                Vector3 p;
                bool onWater = WaterPoint(mp, out p);
                if (down && onWater) { Add(p, 2f); Splash(p); holding = true; }
                else if (held && holding && onWater)
                {
                    if (Vector3.Distance(p, last) > spacing || Time.time - lastTime > restInterval) Add(p, 1f);
                }
                else if (held && !holding && onWater && down == false) { holding = true; Add(p, 1f); }
                if (!held) holding = false;
            }
            Shader.SetGlobalVectorArray("_CozyTrail", pts);
            Shader.SetGlobalFloat("_CozyTrailOn", 1f);
        }

        void BuildSplash()
        {
            var go = new GameObject("Splash Particles");
            go.transform.SetParent(transform, false);
            splash = go.AddComponent<ParticleSystem>();
            splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = splash.main;
            main.playOnAwake = false; main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 3.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
            main.gravityModifier = 0.9f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            main.startColor = new Color(0.94f, 0.99f, 1f, 0.95f);
            var em = splash.emission; em.enabled = false;
            var sh = splash.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 28f; sh.radius = 0.12f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var col = splash.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.95f, 1f), 1f) },
                      new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = splash.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.4f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            Shader sh2 = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (sh2 == null) sh2 = Shader.Find("Sprites/Default");
            var mat = new Material(sh2);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
        }

        void Splash(Vector3 p)
        {
            if (splash == null) return;
            splash.transform.position = p + Vector3.up * 0.02f;
            splash.Emit(Random.Range(28, 42));
            // a ring of low, fast spray close to the surface
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * Mathf.PI * 2f;
                ep.position = p + new Vector3(Mathf.Cos(a), 0.2f, Mathf.Sin(a)) * 0.12f;
                ep.velocity = new Vector3(Mathf.Cos(a) * 1.6f, 1.2f + Random.value * 0.8f, Mathf.Sin(a) * 1.6f);
                ep.startSize = Random.Range(0.04f, 0.08f);
                ep.startLifetime = Random.Range(0.35f, 0.6f);
                splash.Emit(ep, 1);
            }
        }
    }
}
