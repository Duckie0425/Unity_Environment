// SupraNova - applies Looks to the scene, live in Edit and Play mode.
// Each part (sand / water / foliage / atmosphere) can come from a different Look, so you can mix and match,
// then save the mix as a new Look in the Look Lab.
// Play mode: [ and ] cycle through the looks in "Cycle List" (the Look Lab fills it).
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SupraNova.CozyBeach
{
    [ExecuteAlways]
    public class CozyLookApplier : MonoBehaviour
    {
        public CozyLook sandLook, waterLook, foliageLook, atmosphereLook;
        public Material[] waterMaterials;
        public VolumeProfile profile;
        public CozyLook[] cycleList;

        static readonly Color BaseSandDry = CozyLook.Hex("E6A984");   // the dry-sand colour the castles were authored against
        int cycleIndex = -1;
        string toast; float toastUntil;

        public bool Uses(CozyLook l) { return l != null && (l == sandLook || l == waterLook || l == foliageLook || l == atmosphereLook); }

        public void SetAll(CozyLook l) { sandLook = waterLook = foliageLook = atmosphereLook = l; Refresh(); }

        void OnEnable() { Refresh(); }
        void OnValidate() { Refresh(); }

        static void SetLin(string n, Color c) { Color l = QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c; Shader.SetGlobalVector(n, new Vector4(l.r, l.g, l.b, 1f)); }

        public void Refresh()
        {
            Shader.SetGlobalFloat("_CozyPaletteOn", 1f);
            CozyLook s = sandLook, w = waterLook, f = foliageLook, a = atmosphereLook;
            if (s != null)
            {
                // global colours are not colour-space converted by Unity, so send linear values
                SetLin("_CozySandDry", s.sandDry); SetLin("_CozySandPale", s.sandPale);
                SetLin("_CozySandDamp", s.sandDamp); SetLin("_CozySandWet", s.sandWet);
                SetLin("_CozySandShallow", s.sandShallow); SetLin("_CozySandDeep", s.sandDeep);
                Color d = s.sandDry.linear, b = BaseSandDry.linear;
                Shader.SetGlobalVector("_CozySandPropTint", new Vector4(d.r / Mathf.Max(b.r, 1e-3f), d.g / Mathf.Max(b.g, 1e-3f), d.b / Mathf.Max(b.b, 1e-3f), 1f));
            }
            else { Shader.SetGlobalFloat("_CozyPaletteOn", 0f); }
            if (w != null && waterMaterials != null)
                foreach (var m in waterMaterials)
                {
                    if (m == null) continue;
                    m.SetColor("_ShallowColor", w.waterShallow); m.SetColor("_MidColor", w.waterMid); m.SetColor("_DeepColor", w.waterDeep);
                    m.SetColor("_GreenColor", w.waterGreen); m.SetFloat("_GreenAmount", w.greenAmount);
                    m.SetFloat("_ShallowAlpha", w.shallowAlpha); m.SetFloat("_DeepAlpha", w.deepAlpha); m.SetFloat("_DeepDepth", w.deepDepth);
                    m.SetFloat("_RefractStrength", w.refraction); m.SetFloat("_FoamWidth", w.foamWidth); m.SetFloat("_WaveLines", w.waveLines);
                }
            if (f != null)
            {
                Color t = QualitySettings.activeColorSpace == ColorSpace.Linear ? f.foliageTint.linear : f.foliageTint;
                Shader.SetGlobalVector("_CozyFoliageTint", new Vector4(t.r, t.g, t.b, 1f));
                Shader.SetGlobalFloat("_CozyFoliageSat", f.foliageSaturation);
            }
            else { Shader.SetGlobalVector("_CozyFoliageTint", Vector4.one); Shader.SetGlobalFloat("_CozyFoliageSat", 1f); }
            if (a != null)
            {
                float rad = a.windDirection * Mathf.Deg2Rad;
                Shader.SetGlobalVector("_CozyWind", new Vector4(Mathf.Sin(rad), Mathf.Cos(rad), a.windStrength, a.windSpeed));
            }
            else Shader.SetGlobalVector("_CozyWind", new Vector4(0.5f, 0.8f, 0.35f, 1f));
            if (a != null && profile != null)
            {
                ColorAdjustments ca; WhiteBalance wb;
                if (profile.TryGet(out ca)) { ca.postExposure.Override(a.exposure); ca.contrast.Override(a.contrast); ca.saturation.Override(a.saturation); }
                if (profile.TryGet(out wb)) wb.temperature.Override(a.temperature);
            }
            var lm = GetComponent<CozyLightingMode>();
            if (lm != null) lm.Apply();   // re-applies sun / fog with this look's tints (see ModifyLighting)
        }

        // called by CozyLightingMode while it sets the sun and fog
        public void ModifyLighting(ref Color sun, ref Color fog)
        {
            if (atmosphereLook == null) return;
            sun *= atmosphereLook.sunTint; sun.a = 1f;
            fog *= atmosphereLook.fogTint; fog.a = 1f;
        }

        void Update()
        {
            if (!Application.isPlaying || cycleList == null || cycleList.Length == 0) return;
            bool next = false, prev = false;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) { next = kb.rightBracketKey.wasPressedThisFrame; prev = kb.leftBracketKey.wasPressedThisFrame; }
#else
            next = Input.GetKeyDown(KeyCode.RightBracket); prev = Input.GetKeyDown(KeyCode.LeftBracket);
#endif
            if (!next && !prev) return;
            if (cycleIndex < 0) cycleIndex = System.Array.IndexOf(cycleList, sandLook);
            cycleIndex = (cycleIndex + (next ? 1 : -1) + cycleList.Length) % cycleList.Length;
            var l = cycleList[cycleIndex];
            if (l == null) return;
            SetAll(l);
            toast = l.name + "   (" + l.status + (l.rating > 0 ? ", " + new string('*', l.rating) : "") + ")";
            toastUntil = Time.unscaledTime + 2.5f;
        }

        void OnGUI()
        {
            if (!Application.isPlaying || string.IsNullOrEmpty(toast) || Time.unscaledTime > toastUntil) return;
            var st = new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.MiddleCenter };
            GUI.Box(new Rect(Screen.width * 0.5f - 220f, 20f, 440f, 40f), "Look: " + toast, st);
        }
    }
}
