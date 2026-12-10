// SupraNova - Day / Dusk / Night lighting mode for the cozy beach diorama.
// Select the "Lighting Mode" object and change Mode in the Inspector, or use SupraNova > Lighting > Day / Dusk / Night.
// Sun arc: tick "Use Sun Time" and drag "Sun Time" (0 = sunrise, 0.5 = midday, 1 = sunset), or drag the sun
// on the arc in Play mode (CozySunArc). The lighting blends between the Dusk and Day looks with sun height.
using UnityEngine;

namespace SupraNova.CozyBeach
{
    public enum CozyMode { Day, Dusk, Night }

    [ExecuteAlways]
    public class CozyLightingMode : MonoBehaviour
    {
        public CozyMode mode = CozyMode.Day;
        public Light sun;
        public Light horizonFill;
        public Camera targetCamera;
        public GameObject[] nightLights;

        [Header("Sun arc")]
        public bool useSunTime = false;
        [Range(0f, 1f)] public float sunTime = 0.42f;
        [Tooltip("When on, the arc carries the moon and the scene is lit for night.")]
        public bool moon = false;
        [Tooltip("Compass direction (degrees) the arc leans toward: the far side of the diorama as seen from the camera.")]
        public float arcYaw = 34f;
        [Tooltip("How far the arc leans back from vertical (degrees). Midday sun height = 90 - tilt.")]
        public float arcTilt = 35f;

        struct Preset
        {
            public Vector3 sunEuler; public Color sunColor; public float sunIntensity;
            public Color fillColor; public float fillIntensity; public Vector3 fillEuler;
            public Color ambSky, ambEq, ambGround, fogColor; public float fogStart, fogEnd;
            public Color rimColor; public float rimStrength; public Color shadowWarm; public float shadowWarmStrength;
            public Color causticTint; public float causticStrength; public float night; public bool lightsOn;
        }

        static Color H(string hex) { Color c; ColorUtility.TryParseHtmlString("#" + hex, out c); return c; }

        static Preset P(Vector3 se, string sc, float si, string fc, float fi, Vector3 fe, string a1, string a2, string a3, string fog, float f0, float f1,
                        string rim, float rs, string sw, float sws, string ct, float cs, float night, bool lights)
        {
            return new Preset
            {
                sunEuler = se, sunColor = H(sc), sunIntensity = si, fillColor = H(fc), fillIntensity = fi, fillEuler = fe,
                ambSky = H(a1), ambEq = H(a2), ambGround = H(a3), fogColor = H(fog), fogStart = f0, fogEnd = f1,
                rimColor = H(rim), rimStrength = rs, shadowWarm = H(sw), shadowWarmStrength = sws,
                causticTint = H(ct), causticStrength = cs, night = night, lightsOn = lights
            };
        }

        static Preset DayP()
        {
            return P(new Vector3(33f, 221.3f, 0f), "FFE4C4", 1.6f, "FFD8B4", 0.2f, new Vector3(12f, 40f, 0f),
                     "D6CCC0", "E0C4A2", "A08060", "A08A78", 66f, 160f,
                     "E7C9F2", 0.12f, "8E6E52", 0.16f, "FFFFFF", 0.8f, 0f, false);
        }
        static Preset DuskP()
        {
            return P(new Vector3(13f, 236f, 0f), "FF9445", 1.8f, "FFB070", 0.55f, new Vector3(8f, 50f, 0f),
                     "7484B8", "E39468", "5E4652", "A9684C", 70f, 200f,
                     "C9A2F2", 0.3f, "B5683C", 0.4f, "FFB878", 0.7f, 0.15f, true);
        }
        static Preset NightP()
        {
            return P(new Vector3(48f, 200f, 0f), "86A2FF", 0.35f, "2D3F8A", 0.25f, new Vector3(10f, 20f, 0f),
                     "1C2856", "202C5C", "0E1230", "101A3C", 72f, 220f,
                     "5B7CFF", 0.45f, "32285A", 0.35f, "3A80FF", 0.15f, 1f, true);
        }

        void OnEnable() { Apply(); }
        void OnValidate() { Apply(); }

        public void SetMode(CozyMode m) { mode = m; useSunTime = false; moon = false; Apply(); }

        public void SetSunTime(float t, bool isMoon) { sunTime = Mathf.Clamp01(t); moon = isMoon; useSunTime = true; Apply(); }

        // unit vector from the diorama centre toward the sun, for a time on the arc (0 = left horizon, 1 = right horizon)
        public Vector3 SunDirection(float t)
        {
            Quaternion yaw = Quaternion.Euler(0f, arcYaw, 0f);
            Vector3 far = yaw * Vector3.forward, right = yaw * Vector3.right;
            float tilt = arcTilt * Mathf.Deg2Rad;
            float th = Mathf.PI * (1f - Mathf.Clamp01(t));
            Vector3 d = Mathf.Cos(th) * right + Mathf.Sin(th) * (Vector3.up * Mathf.Cos(tilt) + far * Mathf.Sin(tilt));
            if (d.y < 0.07f) d.y = 0.07f;
            return d.normalized;
        }

        public Quaternion SunRotation(float t) { return Quaternion.LookRotation(-SunDirection(t), Vector3.up); }

        public void Apply()
        {
            if (useSunTime && moon)
            {
                float me = Mathf.Sin(Mathf.PI * sunTime);
                Preset n = NightP();
                n.sunIntensity *= Mathf.Lerp(0.55f, 1.15f, me);
                // near the horizon the night fades back through dusk, so sunset -> moonrise is seamless
                n = Lerp(DuskP(), n, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.45f, me)));
                n.lightsOn = true;
                Set(n, SunRotation(sunTime));
                return;
            }
            if (useSunTime)
            {
                float elev = Mathf.Sin(Mathf.PI * sunTime);
                float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.8f, elev)); // full dusk near both ends of the arc
                Preset p = Lerp(DuskP(), DayP(), w);
                p.lightsOn = w < 0.4f;
                Set(p, SunRotation(sunTime));
                return;
            }
            Preset q = mode == CozyMode.Dusk ? DuskP() : mode == CozyMode.Night ? NightP() : DayP();
            Set(q, Quaternion.Euler(q.sunEuler));
        }

        static Preset Lerp(Preset a, Preset b, float t)
        {
            Preset o = b;
            o.sunColor = Color.Lerp(a.sunColor, b.sunColor, t); o.sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
            o.fillColor = Color.Lerp(a.fillColor, b.fillColor, t); o.fillIntensity = Mathf.Lerp(a.fillIntensity, b.fillIntensity, t);
            o.ambSky = Color.Lerp(a.ambSky, b.ambSky, t); o.ambEq = Color.Lerp(a.ambEq, b.ambEq, t); o.ambGround = Color.Lerp(a.ambGround, b.ambGround, t);
            o.fogColor = Color.Lerp(a.fogColor, b.fogColor, t); o.fogStart = Mathf.Lerp(a.fogStart, b.fogStart, t); o.fogEnd = Mathf.Lerp(a.fogEnd, b.fogEnd, t);
            o.rimColor = Color.Lerp(a.rimColor, b.rimColor, t); o.rimStrength = Mathf.Lerp(a.rimStrength, b.rimStrength, t);
            o.shadowWarm = Color.Lerp(a.shadowWarm, b.shadowWarm, t); o.shadowWarmStrength = Mathf.Lerp(a.shadowWarmStrength, b.shadowWarmStrength, t);
            o.causticTint = Color.Lerp(a.causticTint, b.causticTint, t); o.causticStrength = Mathf.Lerp(a.causticStrength, b.causticStrength, t);
            o.night = Mathf.Lerp(a.night, b.night, t);
            return o;
        }

        void Set(Preset p, Quaternion sunRot)
        {
            var look = GetComponent<CozyLookApplier>();
            if (look != null) look.ModifyLighting(ref p.sunColor, ref p.fogColor);
            if (sun != null)
            {
                sun.transform.rotation = sunRot;
                sun.color = p.sunColor;
                sun.intensity = p.sunIntensity;
                RenderSettings.sun = sun;
            }
            if (horizonFill != null)
            {
                horizonFill.transform.rotation = Quaternion.Euler(p.fillEuler);
                horizonFill.color = p.fillColor;
                horizonFill.intensity = p.fillIntensity;
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = p.ambSky;
            RenderSettings.ambientEquatorColor = p.ambEq;
            RenderSettings.ambientGroundColor = p.ambGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = p.fogColor;
            RenderSettings.fogStartDistance = p.fogStart;
            RenderSettings.fogEndDistance = p.fogEnd;
            if (targetCamera != null) targetCamera.backgroundColor = p.fogColor;

            Vector3 rimDir = new Vector3(-0.5f, 0.45f, 0.6f).normalized;
            Shader.SetGlobalVector("_CozyRimColor", new Vector4(p.rimColor.r, p.rimColor.g, p.rimColor.b, p.rimStrength));
            Shader.SetGlobalVector("_CozyRimDir", new Vector4(rimDir.x, rimDir.y, rimDir.z, 0f));
            Shader.SetGlobalVector("_CozyShadowWarm", new Vector4(p.shadowWarm.r, p.shadowWarm.g, p.shadowWarm.b, p.shadowWarmStrength));
            Shader.SetGlobalVector("_CozyCausticTint", new Vector4(p.causticTint.r * p.causticStrength, p.causticTint.g * p.causticStrength, p.causticTint.b * p.causticStrength, 1f));
            Shader.SetGlobalFloat("_CozyNight", p.night);

            if (nightLights != null)
                foreach (var go in nightLights) if (go != null) go.SetActive(p.lightsOn);
        }
    }
}
