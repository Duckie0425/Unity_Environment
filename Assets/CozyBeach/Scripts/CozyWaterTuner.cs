// SupraNova - live Water / Sand / Wind Tuner panel (Play mode). Press T to open / close.
// Dial the water's colours (hue / saturation / brightness), transparency, clarity, refraction, foam and wave lines
// while you look at it. Edits go straight into the Look that's supplying the water (see Look Lab), so in the editor
// they're kept after you leave Play mode. "Revert" restores the values from when the panel was opened.
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SupraNova.CozyBeach
{
    public class CozyWaterTuner : MonoBehaviour
    {
        public CozyLookApplier applier;
        public bool open;
        Rect win = new Rect(16, 70, 330, 600);
        Vector2 scroll;
        CozyLook backup, editing;
        int tab;   // 0 shallow, 1 mid, 2 deep, 3 green
        int page;  // 0 water, 1 sand
        int sandTab;
        CozyLook sandBackup, sandEditing;

        void Start() { if (applier == null) applier = GetComponent<CozyLookApplier>(); }

        void Update()
        {
            bool toggle;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; toggle = kb != null && kb.tKey.wasPressedThisFrame;
#else
            toggle = Input.GetKeyDown(KeyCode.T);
#endif
            if (toggle) { open = !open; if (open) Snapshot(); }
        }

        void SnapshotSand()
        {
            if (applier == null || applier.sandLook == null) return;
            sandEditing = applier.sandLook;
            if (sandBackup == null) sandBackup = ScriptableObject.CreateInstance<CozyLook>();
            sandBackup.CopyFrom(sandEditing, true, false, false, false);
        }

        void Snapshot()
        {
            SnapshotSand();
            if (applier == null || applier.waterLook == null) return;
            editing = applier.waterLook;
            if (backup == null) backup = ScriptableObject.CreateInstance<CozyLook>();
            backup.CopyFrom(editing, false, true, false, false);
        }

        void OnGUI()
        {
            if (!open || applier == null) return;
            if (applier.waterLook != editing || applier.sandLook != sandEditing) Snapshot();
            win = GUILayout.Window(91237, win, Draw, "Water & Sand Tuner  (T to close)");
        }

        void Draw(int id)
        {
            page = GUILayout.Toolbar(page, new[] { "Water", "Sand", "Wind" });
            if (page == 1) { DrawSand(); GUI.DragWindow(); return; }
            if (page == 2) { DrawWind(); GUI.DragWindow(); return; }
            var w = applier.waterLook;
            if (w == null) { GUILayout.Label("No Look is supplying the water."); GUI.DragWindow(); return; }
            GUILayout.Label("Editing water of Look: " + w.name);
            scroll = GUILayout.BeginScrollView(scroll);
            bool changed = false;

            GUILayout.Label("<b>Colour</b>", Rich());
            tab = GUILayout.Toolbar(tab, new[] { "Shallow", "Mid", "Deep", "Green tint" });
            Color c = tab == 0 ? w.waterShallow : tab == 1 ? w.waterMid : tab == 2 ? w.waterDeep : w.waterGreen;
            Color nc = HsvSliders(c, ref changed);
            if (changed) { if (tab == 0) w.waterShallow = nc; else if (tab == 1) w.waterMid = nc; else if (tab == 2) w.waterDeep = nc; else w.waterGreen = nc; }
            Swatches(w);
            w.greenAmount = Slider("Green tint amount", w.greenAmount, 0f, 1f, ref changed);

            GUILayout.Space(6);
            GUILayout.Label("<b>Transparency</b>", Rich());
            w.shallowAlpha = Slider("Shallow opacity (0 = glass clear)", w.shallowAlpha, 0f, 1f, ref changed);
            w.deepAlpha = Slider("Deep opacity", w.deepAlpha, 0f, 1f, ref changed);
            w.deepDepth = Slider("Clarity depth (deeper = clearer)", w.deepDepth, 0.3f, 4f, ref changed);
            w.refraction = Slider("Refraction wobble", w.refraction, 0f, 0.1f, ref changed);

            GUILayout.Space(6);
            GUILayout.Label("<b>Foam & waves</b>", Rich());
            w.foamWidth = Slider("Shore foam width", w.foamWidth, 0f, 0.4f, ref changed);
            w.waveLines = Slider("Wave line strength", w.waveLines, 0f, 2f, ref changed);
            GUILayout.EndScrollView();

            if (changed) { applier.Refresh(); MarkDirty(w); }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Revert") && backup != null) { w.CopyFrom(backup, false, true, false, false); applier.Refresh(); MarkDirty(w); }
            if (GUILayout.Button("Keep (snapshot)")) Snapshot();
            GUILayout.EndHorizontal();
            GUILayout.Label("Changes are saved into this Look. Use the Look Lab to duplicate it first if you want to keep the original.", Small());
            GUI.DragWindow();
        }

        void DrawWind()
        {
            var l = applier.atmosphereLook;
            if (l == null) { GUILayout.Label("No Look is supplying the atmosphere."); return; }
            GUILayout.Label("Editing wind of Look: " + l.name);
            bool changed = false;
            l.windStrength = Slider("Strength (0 = calm)", l.windStrength, 0f, 3f, ref changed);
            l.windDirection = Slider("Direction (degrees)", l.windDirection, 0f, 360f, ref changed);
            l.windSpeed = Slider("Speed", l.windSpeed, 0.1f, 4f, ref changed);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Calm")) { l.windStrength = 0f; changed = true; }
            if (GUILayout.Button("Breeze")) { l.windStrength = 0.35f; l.windSpeed = 1f; changed = true; }
            if (GUILayout.Button("Windy")) { l.windStrength = 1.1f; l.windSpeed = 1.6f; changed = true; }
            if (GUILayout.Button("Storm")) { l.windStrength = 2.4f; l.windSpeed = 2.6f; changed = true; }
            GUILayout.EndHorizontal();
            if (changed) { applier.Refresh(); MarkDirty(l); }
        }

        static readonly string[] SandNames = { "Dry", "Dry (light)", "Damp", "Wet edge", "Under water", "Deep floor" };

        void DrawSand()
        {
            var l = applier.sandLook;
            if (l == null) { GUILayout.Label("No Look is supplying the sand."); return; }
            GUILayout.Label("Editing sand of Look: " + l.name);
            bool changed = false;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Golden")) { SetSand(l, "E8A464", "ECB074", "C88E58", "946640", "D4A672", "A8844E"); changed = true; }
            if (GUILayout.Button("Warm beige")) { SetSand(l, "E6A984", "EBB590", "CC9870", "9E7450", "D6AE84", "AE8C66"); changed = true; }
            if (GUILayout.Button("White")) { SetSand(l, "F2E2CE", "F6EADA", "D8C6AE", "A89680", "E2D4C0", "B8A890"); changed = true; }
            if (GUILayout.Button("Pink")) { SetSand(l, "EEC2B0", "F2CCBC", "D4A694", "A27C6C", "DEB8A6", "B49282"); changed = true; }
            GUILayout.EndHorizontal();
            float whiteness = 0f;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Golden  <->  White", GUILayout.Width(120));
            if (GUILayout.Button("more golden")) { whiteness = -0.12f; }
            if (GUILayout.Button("more white")) { whiteness = 0.12f; }
            GUILayout.EndHorizontal();
            if (whiteness != 0f) { ShiftWhiteness(l, whiteness); changed = true; }

            sandTab = GUILayout.SelectionGrid(sandTab, SandNames, 3);
            Color c = GetSand(l, sandTab);
            Color nc = HsvSliders(c, ref changed);
            if (nc != c) SetSandOne(l, sandTab, nc);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < 6; i++)
            {
                var r = GUILayoutUtility.GetRect(46, 18);
                var old = GUI.color; GUI.color = GetSand(l, i); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = old;
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("Tip: dry sand sets the castles' colour too.", Small());
            if (changed) { applier.Refresh(); MarkDirty(l); }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Revert sand") && sandBackup != null) { l.CopyFrom(sandBackup, true, false, false, false); applier.Refresh(); MarkDirty(l); }
            if (GUILayout.Button("Keep (snapshot)")) SnapshotSand();
            GUILayout.EndHorizontal();
        }

        static Color H(string h) { return CozyLook.Hex(h); }
        static void SetSand(CozyLook l, string a, string b, string c, string d, string e, string f)
        { l.sandDry = H(a); l.sandPale = H(b); l.sandDamp = H(c); l.sandWet = H(d); l.sandShallow = H(e); l.sandDeep = H(f); }
        static Color GetSand(CozyLook l, int i) { return i == 0 ? l.sandDry : i == 1 ? l.sandPale : i == 2 ? l.sandDamp : i == 3 ? l.sandWet : i == 4 ? l.sandShallow : l.sandDeep; }
        static void SetSandOne(CozyLook l, int i, Color c) { if (i == 0) l.sandDry = c; else if (i == 1) l.sandPale = c; else if (i == 2) l.sandDamp = c; else if (i == 3) l.sandWet = c; else if (i == 4) l.sandShallow = c; else l.sandDeep = c; }
        // shift every sand colour toward white (less saturation, brighter) or toward golden (more saturation, warmer hue)
        static void ShiftWhiteness(CozyLook l, float k)
        {
            for (int i = 0; i < 6; i++)
            {
                float h, s, v; Color.RGBToHSV(GetSand(l, i), out h, out s, out v);
                s = Mathf.Clamp01(s * (1f - k * 2.2f));
                v = Mathf.Clamp01(v + k * 0.25f * (1f - v) * 2f);
                if (k < 0f) h = Mathf.Repeat(h + 0.004f, 1f);
                Color o = Color.HSVToRGB(h, s, v); o.a = 1f;
                SetSandOne(l, i, o);
            }
        }

        static void MarkDirty(Object o)
        {
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(o);
#endif
        }

        static GUIStyle Rich() { return new GUIStyle(GUI.skin.label) { richText = true }; }
        static GUIStyle Small() { return new GUIStyle(GUI.skin.label) { fontSize = 10, wordWrap = true }; }

        static float Slider(string label, float v, float min, float max, ref bool changed)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(190));
            float n = GUILayout.HorizontalSlider(v, min, max, GUILayout.Width(90));
            GUILayout.Label(n.ToString("0.00"), GUILayout.Width(34));
            GUILayout.EndHorizontal();
            if (!Mathf.Approximately(n, v)) changed = true;
            return n;
        }

        static Color HsvSliders(Color c, ref bool changed)
        {
            float h, s, v; Color.RGBToHSV(c, out h, out s, out v);
            bool ch = false;
            float nh = Slider("Hue", h, 0f, 1f, ref ch);
            float ns = Slider("Saturation", s, 0f, 1f, ref ch);
            float nv = Slider("Brightness", v, 0f, 1f, ref ch);
            if (!ch) return c;
            changed = true;
            Color o = Color.HSVToRGB(nh, ns, nv); o.a = 1f;
            return o;
        }

        static void Swatches(CozyLook w)
        {
            GUILayout.BeginHorizontal();
            foreach (var c in new[] { w.waterShallow, w.waterMid, w.waterDeep, w.waterGreen })
            {
                var r = GUILayoutUtility.GetRect(70, 18);
                var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = old;
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("#" + ColorUtility.ToHtmlStringRGB(w.waterShallow) + "  #" + ColorUtility.ToHtmlStringRGB(w.waterMid) + "  #" + ColorUtility.ToHtmlStringRGB(w.waterDeep), Small());
        }
    }
}
