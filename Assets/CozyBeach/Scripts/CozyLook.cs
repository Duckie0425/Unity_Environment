// SupraNova - a "Look": one complete palette for a cozy diorama (sand, water, foliage, atmosphere),
// plus organising info so you can keep track of what works: biome, status, rating, favourite, notes, reference.
// Create / compare / organise them in SupraNova > Look Lab. Assets live in Assets/CozyBeach/Looks.
using UnityEngine;

namespace SupraNova.CozyBeach
{
    public enum LookStatus { Untested, Keep, Maybe, Rejected }
    public enum LookBiome { Beach, Island, Delta, Desert, Woodland, Other }

    [CreateAssetMenu(menuName = "SupraNova/Cozy Look", fileName = "New Look")]
    public class CozyLook : ScriptableObject
    {
        [Header("Organise")]
        public LookBiome biome = LookBiome.Beach;
        public LookStatus status = LookStatus.Untested;
        [Range(0, 5)] public int rating = 0;
        [Tooltip("The scene builder uses the starred look of the scene's biome as its default.")]
        public bool favorite = false;
        [Tooltip("What works, what doesn't, what to try next.")]
        [TextArea(2, 8)] public string notes = "";
        [Tooltip("The screenshot this look is trying to match (optional).")]
        public Texture2D reference;
        [HideInInspector] public string lastRender = "";

        [Header("Sand")]
        public Color sandDry = Hex("E6A984");
        public Color sandPale = Hex("EBB590");
        public Color sandDamp = Hex("CC9870");
        public Color sandWet = Hex("9E7450");
        public Color sandShallow = Hex("D6AE84");
        public Color sandDeep = Hex("AE8C66");

        [Header("Water")]
        public Color waterShallow = Hex("A8EBDD");
        public Color waterMid = Hex("3FCDC3");
        public Color waterDeep = Hex("0E8A86");
        public Color waterGreen = Hex("5CCB9C");
        [Range(0f, 1f)] public float greenAmount = 0.2f;
        [Range(0f, 1f)] public float shallowAlpha = 0.06f;
        [Range(0f, 1f)] public float deepAlpha = 0.42f;
        [Tooltip("Water depth at which the deep colour is reached.")]
        public float deepDepth = 1.15f;
        [Tooltip("How much the seafloor wobbles through the water.")]
        [Range(0f, 0.1f)] public float refraction = 0.025f;
        [Range(0f, 0.4f)] public float foamWidth = 0.085f;
        [Range(0f, 2f)] public float waveLines = 0.95f;

        [Header("Foliage")]
        public Color foliageTint = Color.white;
        [Range(0f, 2f)] public float foliageSaturation = 1f;

        [Header("Atmosphere")]
        public Color sunTint = Color.white;
        public Color fogTint = Color.white;
        public float exposure = -0.12f;
        [Range(-50f, 50f)] public float contrast = 12f;
        [Range(-50f, 50f)] public float saturation = 4f;
        [Range(-30f, 30f)] public float temperature = 1f;

        [Header("Wind")]
        [Range(0f, 3f)] public float windStrength = 0.35f;
        [Tooltip("Compass direction the wind blows toward (degrees).")]
        [Range(0f, 360f)] public float windDirection = 60f;
        [Range(0.1f, 4f)] public float windSpeed = 1f;

        public static Color Hex(string hex) { Color c; ColorUtility.TryParseHtmlString("#" + hex, out c); return c; }

        public void CopyFrom(CozyLook o, bool sand, bool water, bool foliage, bool atmosphere)
        {
            if (sand) { sandDry = o.sandDry; sandPale = o.sandPale; sandDamp = o.sandDamp; sandWet = o.sandWet; sandShallow = o.sandShallow; sandDeep = o.sandDeep; }
            if (water) { waterShallow = o.waterShallow; waterMid = o.waterMid; waterDeep = o.waterDeep; waterGreen = o.waterGreen; greenAmount = o.greenAmount; shallowAlpha = o.shallowAlpha; deepAlpha = o.deepAlpha; deepDepth = o.deepDepth; refraction = o.refraction; foamWidth = o.foamWidth; waveLines = o.waveLines; }
            if (foliage) { foliageTint = o.foliageTint; foliageSaturation = o.foliageSaturation; }
            if (atmosphere) { sunTint = o.sunTint; fogTint = o.fogTint; exposure = o.exposure; contrast = o.contrast; saturation = o.saturation; temperature = o.temperature; windStrength = o.windStrength; windDirection = o.windDirection; windSpeed = o.windSpeed; }
        }

        void OnValidate()
        {
            var a = Object.FindFirstObjectByType<CozyLookApplier>();
            if (a != null && a.Uses(this)) a.Refresh();
        }
    }
}
