// SupraNova - CozyFluidSim: runs the GPU water + sand simulation (Shaders/CozyFluid.compute)
// and feeds it to the CozyFluidSand / CozyFluidWater shaders.
//
// Play mode controls (WaterLab):
//   LMB drag        use the current tool on the sand / water under the pointer
//   1 Push water  2 Draw lines in the sand  3 Dig  4 Pile  5 Smooth (sand roller)  6 Pour water  7 Drain water
//   - / =           brush smaller / bigger
//   B               call a big wave        R  reset the beach        Tab  show / hide the panel
// Alt+drag, RMB and MMB stay with the camera (CozyWorldViewer), and the sun arc keeps its handles.
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SupraNova.CozyBeach
{
    [ExecuteAlways]
    public class CozyFluidSim : MonoBehaviour
    {
        public enum Tool { Push, Draw, Dig, Pile, Smooth, Pour, Drain }

        [Header("Setup (filled by the builder)")]
        public ComputeShader compute;
        public Texture2D initHeight;     // RFloat sand height, one texel per cell
        public Texture2D hardMask;       // RFloat 1 = rock
        public Vector4 rect = new Vector4(-21f, -12f, 42f, 24f);   // x0, z0, sizeX, sizeZ
        public float baseY = -3f;
        public MeshFilter sandFilter, waterFilter;
        public Camera cam;

        [Header("Water")]
        public float gravity = 28f;               // toy-scale: waves rush up fast like Sandcastle's
        [Range(0f, 1f)] public float backwashDrag = 0.15f;   // slow drain back to sea
        [Range(0f, 0.6f)] public float waveMean = 0.35f;
        [Range(0f, 1f)] public float waveAngle = 0f;
        [Range(0f, 0.3f)] public float wavePulse = 0.1f;
        public float friction = 0.04f;
        public float thinFriction = 0.006f;
        [Range(0f, 0.5f)] public float smoothing = 0.25f;
        [Range(-0.4f, 0.4f)] public float tide = 0f;
        [Range(0f, 2.5f)] public float waveHeight = 1.7f;
        [Range(2f, 12f)] public float wavePeriod = 5f;
        [Range(0.05f, 0.6f)] public float waveSkew = 0.06f;
        public float spongeCells = 14f;
        [Range(0f, 3f)] public float simSpeed = 1f;

        [Header("Sand")]
        public float dryTalus = 0.75f;
        [Range(0.5f, 8f)] public float wetTalus = 4f;
        public float underTalus = 0.45f;
        public float slumpRate = 0.2f;
        [Range(0f, 0.3f)] public float erosion = 0.05f;
        public float dryTime = 9f;

        [Header("Foam")]
        [Range(0f, 4f)] public float foamGen = 0.25f;
        [Range(0f, 30f)] public float foamFront = 11f;
        [Range(0.2f, 8f)] public float foamLife = 0.55f;

        [Header("Tools")]
        public Tool tool = Tool.Push;
        [Range(0.2f, 3f)] public float brushRadius = 1.0f;
        [Range(0.5f, 12f)] public float brushStrength = 5f;
        public bool showPanel = true;

        public int NX { get { return initHeight != null ? initHeight.width : 0; } }
        public int NY { get { return initHeight != null ? initHeight.height : 0; } }

        const float Dt = 1f / 120f;
        RenderTexture T, T2, W, F, F2, V, Wet, FoamA, FoamB, Out, OutV;
        Texture2D zeroHard;
        int kInit, kFlux, kSmooth, kDepth, kSand, kFoam, kPack;
        float simTime, acc, bigWaveUntil;
        Vector4 brush; int brushMode;
        Vector2 brushDir; Vector3 lastCursor; bool hadCursor;
        float[] cpuT; float[] cpuW; float lastReadback; bool readbackPending;
        Vector3 cursorWorld; bool cursorValid;
        bool ready;

        void OnEnable() { Init(); }
        void OnDisable() { Release(); Shader.SetGlobalFloat("_CozyFluidOn", 0f); Shader.SetGlobalVector("_FluidCursor", Vector4.zero); }

        public bool Ready { get { return ready; } }

        RenderTexture Make(RenderTextureFormat f)
        {
            var rt = new RenderTexture(NX, NY, 0, f, RenderTextureReadWrite.Linear);
            rt.enableRandomWrite = true; rt.filterMode = FilterMode.Bilinear; rt.wrapMode = TextureWrapMode.Clamp;
            rt.hideFlags = HideFlags.DontSave;
            rt.Create();
            return rt;
        }

        public void Init()
        {
            Release();
            if (compute == null || initHeight == null || !SystemInfo.supportsComputeShaders) return;
            kInit = compute.FindKernel("KInit"); kFlux = compute.FindKernel("KFlux"); kSmooth = compute.FindKernel("KSmooth"); kDepth = compute.FindKernel("KDepth");
            kSand = compute.FindKernel("KSand"); kFoam = compute.FindKernel("KFoam"); kPack = compute.FindKernel("KPack");
            T = Make(RenderTextureFormat.RFloat); T2 = Make(RenderTextureFormat.RFloat); W = Make(RenderTextureFormat.RFloat);
            F = Make(RenderTextureFormat.ARGBFloat); F2 = Make(RenderTextureFormat.ARGBFloat); V = Make(RenderTextureFormat.ARGBFloat); Wet = Make(RenderTextureFormat.RFloat);
            FoamA = Make(RenderTextureFormat.RFloat); FoamB = Make(RenderTextureFormat.RFloat);
            Out = Make(RenderTextureFormat.ARGBHalf); OutV = Make(RenderTextureFormat.ARGBHalf);
            if (hardMask == null)
            {
                zeroHard = new Texture2D(1, 1, TextureFormat.RFloat, false, true) { hideFlags = HideFlags.DontSave };
                zeroHard.SetPixel(0, 0, Color.clear); zeroHard.Apply();
            }
            BuildMeshes();
            simTime = 0f; acc = 0f;
            SetParams(0f);
            Bind();
            Dispatch(kInit);
            var fz = FoamA; FoamA = FoamB; FoamB = fz;   // clear both foam buffers
            Bind();
            Dispatch(kInit);
            Pack();
            ready = true;
        }

        void Release()
        {
            ready = false;
            foreach (var rt in new[] { T, T2, W, F, F2, V, Wet, FoamA, FoamB, Out, OutV })
                if (rt != null) { rt.Release(); DestroyImmediate(rt); }
            T = T2 = W = F = F2 = V = Wet = FoamA = FoamB = Out = OutV = null;
            if (zeroHard != null) DestroyImmediate(zeroHard);
        }

        void Bind()
        {
            foreach (int k in new[] { kInit, kFlux, kSmooth, kDepth, kSand, kFoam, kPack })
            {
                compute.SetTexture(k, "_T", T); compute.SetTexture(k, "_T2", T2); compute.SetTexture(k, "_W", W);
                compute.SetTexture(k, "_F", F); compute.SetTexture(k, "_F2", F2); compute.SetTexture(k, "_V", V); compute.SetTexture(k, "_Wet", Wet);
                compute.SetTexture(k, "_FoamIn", FoamA); compute.SetTexture(k, "_FoamOut", FoamB);
                compute.SetTexture(k, "_Hard", hardMask != null ? (Texture)hardMask : zeroHard);
                compute.SetTexture(k, "_TInit", initHeight);
                compute.SetTexture(k, "_Out", Out); compute.SetTexture(k, "_OutV", OutV);
            }
        }

        void Dispatch(int k) { compute.Dispatch(k, (NX + 7) / 8, (NY + 7) / 8, 1); }

        void SetParams(float t)
        {
            compute.SetInt("_NX", NX); compute.SetInt("_NY", NY);
            compute.SetFloat("_Cell", rect.z / NX); compute.SetFloat("_Dt", Dt); compute.SetFloat("_Time", t);
            compute.SetFloat("_G", gravity); compute.SetFloat("_Friction", friction); compute.SetFloat("_ThinFriction", thinFriction); compute.SetFloat("_BackFriction", backwashDrag); compute.SetFloat("_WaveMean", waveMean); compute.SetFloat("_WaveAngle", waveAngle); compute.SetFloat("_WavePulse", wavePulse); compute.SetFloat("_Vis", smoothing);
            compute.SetFloat("_SeaLevel", tide); compute.SetFloat("_WaveAmp", waveHeight); compute.SetFloat("_WavePeriod", wavePeriod);
            compute.SetFloat("_WaveSkew", waveSkew); compute.SetFloat("_SpongeCells", spongeCells);
            float big = t < bigWaveUntil ? Mathf.Sin(Mathf.Clamp01((bigWaveUntil - t) / wavePeriod) * Mathf.PI) * 2.2f : 0f;
            compute.SetFloat("_BigWave", big);
            compute.SetFloat("_DryTalus", dryTalus); compute.SetFloat("_WetTalus", wetTalus); compute.SetFloat("_UnderTalus", underTalus);
            compute.SetFloat("_SlumpRate", slumpRate); compute.SetFloat("_Erode", erosion); compute.SetFloat("_DryTime", dryTime);
            compute.SetFloat("_FoamGen", foamGen); compute.SetFloat("_FoamFront", foamFront); compute.SetFloat("_FoamLife", foamLife);
            compute.SetVector("_Brush", brush); compute.SetInt("_BrushMode", brushMode); compute.SetVector("_BrushDir", brushDir);
            compute.SetVector("_Rect", rect);
        }

        void Step()
        {
            SetParams(simTime);
            Dispatch(kFlux);
            Dispatch(kSmooth);
            var ff = F; F = F2; F2 = ff;
            Bind();
            Dispatch(kDepth);
            Dispatch(kSand);
            var t = T; T = T2; T2 = t;
            Bind();
            Dispatch(kFoam);
            var f = FoamA; FoamA = FoamB; FoamB = f;
            Bind();
            simTime += Dt;
        }

        void Pack()
        {
            Dispatch(kPack);
            Shader.SetGlobalTexture("_FluidTex", Out);
            Shader.SetGlobalTexture("_FluidVel", OutV);
            Shader.SetGlobalVector("_FluidRect", rect);
            Shader.SetGlobalVector("_FluidTexel", new Vector4(1f / NX, 1f / NY, NX, NY));
            Shader.SetGlobalFloat("_FluidBase", baseY);
            Shader.SetGlobalFloat("_FluidTime", simTime);
            Shader.SetGlobalFloat("_CozyFluidOn", 1f);
        }

        /// <summary>Run the simulation for a while without rendering (used by the builder before previews).</summary>
        public void Prewarm(float seconds)
        {
            if (!ready) Init();
            if (!ready) return;
            brushMode = 0;
            int n = Mathf.CeilToInt(seconds / Dt);
            for (int i = 0; i < n; i++) Step();
            Pack();
        }

        public void BigWave() { bigWaveUntil = simTime + wavePeriod; }

        public void ResetBeach() { Init(); }

        void Update()
        {
            if (!ready) { if (compute != null && initHeight != null) Init(); if (!ready) return; }
            if (!Application.isPlaying) { Pack(); return; }
            HandleInput();
            Shader.SetGlobalVector("_FluidCursor", cursorValid ? new Vector4(cursorWorld.x, cursorWorld.z, brushRadius, 1f) : Vector4.zero);
            acc += Mathf.Min(Time.deltaTime, 0.1f) * simSpeed;
            int steps = 0;
            while (acc >= Dt && steps < 10) { Step(); acc -= Dt; steps++; }
            if (steps == 10) acc = 0f;
            Pack();
            if (Time.unscaledTime - lastReadback > 0.12f && !readbackPending)
            {
                readbackPending = true; lastReadback = Time.unscaledTime;
                AsyncGPUReadback.Request(Out, 0, TextureFormat.RGBAFloat, OnReadback);
            }
        }

        void OnReadback(AsyncGPUReadbackRequest r)
        {
            readbackPending = false;
            if (r.hasError || !ready) return;
            var d = r.GetData<Vector4>();
            int n = NX * NY;
            if (d.Length < n) return;
            if (cpuT == null || cpuT.Length != n) { cpuT = new float[n]; cpuW = new float[n]; }
            for (int i = 0; i < n; i++) { cpuT[i] = d[i].x; cpuW[i] = d[i].y; }
        }

        float SampleSurface(float x, float z, out bool inside)
        {
            float u = (x - rect.x) / rect.z * NX - 0.5f, v = (z - rect.y) / rect.w * NY - 0.5f;
            inside = u >= 0f && v >= 0f && u <= NX - 1 && v <= NY - 1;
            int i = Mathf.Clamp(Mathf.RoundToInt(u), 0, NX - 1), j = Mathf.Clamp(Mathf.RoundToInt(v), 0, NY - 1);
            int k = j * NX + i;
            return cpuT[k] + cpuW[k];
        }

        bool Pick(Vector2 screen, out Vector3 hit)
        {
            hit = Vector3.zero;
            if (cam == null) cam = Camera.main;
            if (cam == null || cpuT == null) return false;
            Ray ray = cam.ScreenPointToRay(screen);
            float step = rect.z / NX * 0.75f;
            bool wasInside = false;
            for (float d = 0f; d < 400f; d += step)
            {
                Vector3 p = ray.GetPoint(d);
                bool inside;
                float h = SampleSurface(p.x, p.z, out inside);
                if (inside) wasInside = true;
                else if (wasInside) return false;
                if (inside && p.y <= h) { hit = p; return true; }
                if (p.y < baseY - 1f) return false;
            }
            return false;
        }

        void HandleInput()
        {
            brushMode = 0;
            bool lmb = false, alt = CozyWorldViewer.AltHeld();
            Vector2 mp = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current; var kb = Keyboard.current;
            if (m != null) { mp = m.position.ReadValue(); lmb = m.leftButton.isPressed; }
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) tool = Tool.Push;
                if (kb.digit2Key.wasPressedThisFrame) tool = Tool.Draw;
                if (kb.digit3Key.wasPressedThisFrame) tool = Tool.Dig;
                if (kb.digit4Key.wasPressedThisFrame) tool = Tool.Pile;
                if (kb.digit5Key.wasPressedThisFrame) tool = Tool.Smooth;
                if (kb.digit6Key.wasPressedThisFrame) tool = Tool.Pour;
                if (kb.digit7Key.wasPressedThisFrame) tool = Tool.Drain;
                if (kb.minusKey.wasPressedThisFrame) brushRadius = Mathf.Max(0.2f, brushRadius * 0.8f);
                if (kb.equalsKey.wasPressedThisFrame) brushRadius = Mathf.Min(3f, brushRadius * 1.25f);
                if (kb.bKey.wasPressedThisFrame) BigWave();
                if (kb.rKey.wasPressedThisFrame && !(m != null && m.rightButton.isPressed)) ResetBeach();
                if (kb.tabKey.wasPressedThisFrame) showPanel = !showPanel;
            }
#else
            mp = Input.mousePosition; lmb = Input.GetMouseButton(0);
#endif
            if (overPanel(mp)) { cursorValid = false; return; }
            Vector3 p;
            cursorValid = Pick(mp, out p);
            // pointer velocity over the water, smoothed (drives the Push tool)
            Vector2 vel = Vector2.zero;
            if (cursorValid && hadCursor && Time.deltaTime > 1e-4f) vel = new Vector2(p.x - lastCursor.x, p.z - lastCursor.z) / Time.deltaTime;
            brushDir = Vector2.ClampMagnitude(Vector2.Lerp(brushDir, vel, 0.5f), 6f);
            hadCursor = cursorValid; lastCursor = p;
            cursorWorld = p;
            if (!cursorValid || alt || CozySunArc.Dragging || !lmb) return;
            brush = new Vector4(p.x, p.z, tool == Tool.Draw ? Mathf.Min(brushRadius, 0.3f) : brushRadius, brushStrength);
            brushMode = tool == Tool.Push ? 6 : tool == Tool.Draw ? 7 : tool == Tool.Dig ? 1 : tool == Tool.Pile ? 2 : tool == Tool.Smooth ? 3 : tool == Tool.Pour ? 4 : 5;
        }

        // ---------- meshes: a vertex per cell + a skirt so the tile shows its sides ----------
        void BuildMeshes()
        {
            if (sandFilter != null) sandFilter.sharedMesh = MakeGrid("FluidSand");
            if (waterFilter != null) waterFilter.sharedMesh = MakeGrid("FluidWater");
        }

        Mesh MakeGrid(string name)
        {
            int nx = NX, ny = NY;
            float cell = rect.z / nx;
            var verts = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var uv2 = new System.Collections.Generic.List<Vector2>();
            var nrm = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    verts.Add(new Vector3(rect.x + (i + 0.5f) * cell, 0f, rect.y + (j + 0.5f) * cell));
                    uvs.Add(new Vector2((i + 0.5f) / nx, (j + 0.5f) / ny)); uv2.Add(Vector2.zero); nrm.Add(Vector3.up);
                }
            for (int j = 0; j < ny - 1; j++)
                for (int i = 0; i < nx - 1; i++)
                {
                    int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d);
                }
            // skirts: top copy follows the surface, bottom copy drops to the tile base (sand) or sand top (water)
            System.Action<int, int, int, int, Vector3> side = (i0, j0, di, dj, outward) =>
            {
                int count = di != 0 ? nx : ny;
                int start = verts.Count;
                for (int s = 0; s < count; s++)
                {
                    int i = i0 + di * s, j = j0 + dj * s;
                    Vector3 p = new Vector3(rect.x + (i + 0.5f) * cell, 0f, rect.y + (j + 0.5f) * cell) + outward * cell * 0.5f;
                    Vector2 uv = new Vector2((i + 0.5f) / nx, (j + 0.5f) / ny);
                    verts.Add(p); uvs.Add(uv); uv2.Add(new Vector2(0f, 1f)); nrm.Add(outward);
                    verts.Add(p); uvs.Add(uv); uv2.Add(new Vector2(1f, 1f)); nrm.Add(outward);
                }
                for (int s = 0; s < count - 1; s++)
                {
                    int t0 = start + s * 2, b0 = t0 + 1, t1 = t0 + 2, b1 = t0 + 3;
                    tris.Add(t0); tris.Add(t1); tris.Add(b0); tris.Add(b0); tris.Add(t1); tris.Add(b1);
                }
            };
            side(0, 0, 1, 0, Vector3.back);
            side(0, ny - 1, 1, 0, Vector3.forward);
            side(0, 0, 0, 1, Vector3.left);
            side(nx - 1, 0, 0, 1, Vector3.right);
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetUVs(1, uv2); mesh.SetNormals(nrm); mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(new Vector3(rect.x + rect.z * 0.5f, 0f, rect.y + rect.w * 0.5f), new Vector3(rect.z + 2f, 12f, rect.w + 2f));
            return mesh;
        }

        // ---------- panel ----------
        Rect panelRect = new Rect(12, 12, 340, 500);
        bool overPanel(Vector2 mouse) { return showPanel && panelRect.Contains(new Vector2(mouse.x, Screen.height - mouse.y)); }

        void OnGUI()
        {
            if (!Application.isPlaying || !ready) return;
            if (!showPanel) { GUI.Label(new Rect(12, 12, 300, 22), "Tab: WaterLab panel"); return; }
            GUILayout.BeginArea(panelRect, GUI.skin.box);
            GUILayout.Label("<b>WaterLab</b>  (Tab hides)", new GUIStyle(GUI.skin.label) { richText = true });
            tool = (Tool)GUILayout.Toolbar((int)tool, new[] { "Push", "Draw", "Dig", "Pile", "Roll", "Pour", "Drain" });
            Slider("Brush size", ref brushRadius, 0.2f, 3f);
            Slider("Brush strength", ref brushStrength, 0.5f, 12f);
            GUILayout.Space(4);
            Slider("Wave height", ref waveHeight, 0f, 2.5f);
            Slider("Wave period (s)", ref wavePeriod, 2f, 12f);
            Slider("Tide", ref tide, -0.4f, 0.4f);
            Slider("Sim speed", ref simSpeed, 0f, 3f);
            Slider("Backwash drag", ref backwashDrag, 0f, 1f);
            Slider("Wet sand stiffness", ref wetTalus, 0.5f, 8f);
            Slider("Erosion", ref erosion, 0f, 0.3f);
            Slider("Wave-front foam", ref foamFront, 0f, 30f);
            Slider("Foam life (s)", ref foamLife, 0.2f, 8f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Big wave (B)")) BigWave();
            if (GUILayout.Button("Reset (R)")) ResetBeach();
            GUILayout.EndHorizontal();
            GUILayout.Label("1-7 tools, -/= brush size, LMB use tool");
            GUILayout.EndArea();
        }

        static void Slider(string label, ref float v, float a, float b)
        {
            GUILayout.Label(label + ": " + v.ToString("0.00"));
            v = GUILayout.HorizontalSlider(v, a, b);
        }
    }
}
