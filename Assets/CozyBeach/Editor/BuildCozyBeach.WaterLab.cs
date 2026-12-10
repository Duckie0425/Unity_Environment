// SupraNova - Water Lab: the Cozy Beach tile driven by the GPU water + sand simulation (CozyFluidSim).
// Bakes the beach's sand shape (two-step floor, shelf, drop-off) into a height texture, adds rocks as
// "hard" cells the water flows around, a little back-of-beach vegetation and underwater coral,
// then prewarms the simulation and renders previews.
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using SupraNova.CozyBeach;

namespace SupraNova.CozyBeach.EditorTools
{
    public static partial class BuildCozyBeach
    {
        const string WaterLabPath = Root + "/WaterLab.unity";
        const string FluidDir = Root + "/Fluid";
        const int FluidNX = 336, FluidNY = 192;   // 0.125 units per cell over the 42 x 24 tile

        [MenuItem("SupraNova/Water Lab (rebuild)")]
        public static void BuildWaterLabMenu()
        {
            notes.Clear();
            try { BuildWaterLab(); } catch (System.Exception e) { notes.Add("WATER LAB EXCEPTION: " + e); Debug.LogError("[CozyBeach] Water Lab failed: " + e); }
            WriteStatus();
        }

        public static void BuildWaterLab()
        {
            flatProfile = true;
            try { BuildWaterLabInner(); } finally { flatProfile = false; }
        }

        // Sandcastle's tile seen from the side: a nearly flat sand plain, a short gentle beach face down to the water,
        // then one long slope under a slab of water that slowly deepens to ~1.5 at the far edge
        static float FlatProfileHeight(float x, float z)
        {
            float s = LandS(x, z);
            float n = (Mathf.PerlinNoise(x * 0.3f + 11.3f, z * 0.3f + 4.7f) - 0.5f) * 0.08f;
            if (s >= 0f)
            {
                float h = 0.42f * SS(0f, 3.5f, s) + n * SS(0f, 2f, s) + 0.05f * SS(6f, 20f, s) * Mathf.Sin(x * 0.25f + z * 0.2f);
                // long wavy ridges across the beach (Sandcastle's raked / wind lines), ~1.1 apart, ~4 cm high
                float warp = Mathf.PerlinNoise(x * 0.12f + 3f, z * 0.12f + 9f) * 6f + Mathf.PerlinNoise(x * 0.45f, z * 0.45f + 4f) * 1.1f;
                float ph = (x * 0.55f + z * 0.84f) * 5.7f + warp;
                float ridge = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(ph), 2.2f);
                float land = SS(0.8f, 3.2f, s);
                h += 0.045f * ridge * land * (0.55f + 0.45f * Mathf.PerlinNoise(x * 0.2f + 30f, z * 0.2f));
                // soft dunes / mounds further back
                h += 0.22f * SS(3f, 9f, s) * (Mathf.PerlinNoise(x * 0.09f + 7f, z * 0.09f + 1f) - 0.4f);
                return h;
            }
            return -1.5f * Mathf.Pow(Mathf.Clamp01(-s / 15f), 1.15f) - 0.08f * (1f - Mathf.Exp(s * 0.9f)) + n * 0.5f;
        }

        static void BuildWaterLabInner()
        {
            islandScene = false;
            TX0 = -21f; TX1 = 21f; TZ0 = -12f; TZ1 = 12f;
            meshCache.Clear(); matCache.Clear(); placed.Clear(); waterRocks.Clear(); nightLights.Clear();
            rng = new System.Random(11);
            litShader = Shader.Find("SupraNova/CozyLit");
            litIsCustom = litShader != null && !ShaderUtil.ShaderHasError(litShader);
            if (!litIsCustom) litShader = Shader.Find("Universal Render Pipeline/Lit");

            var compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(Root + "/Shaders/CozyFluid.compute");
            var sandShader = Shader.Find("SupraNova/CozyFluidSand");
            var waterShader = Shader.Find("SupraNova/CozyFluidWater");
            if (compute == null || sandShader == null || waterShader == null)
            { notes.Add("WATER LAB: missing compute / shaders (compute=" + (compute != null) + ", sand=" + (sandShader != null) + ", water=" + (waterShader != null) + ")"); return; }
            if (ShaderUtil.ShaderHasError(sandShader)) notes.Add("WATER LAB: CozyFluidSand has shader errors.");
            if (ShaderUtil.ShaderHasError(waterShader)) notes.Add("WATER LAB: CozyFluidWater has shader errors.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            var sun = new GameObject("Warm Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.8f; sun.shadowBias = 0.04f; sun.shadowNormalBias = 0.35f;
            var fill = new GameObject("Horizon Fill").AddComponent<Light>();
            fill.type = LightType.Directional; fill.shadows = LightShadows.None;
            propsRoot = new GameObject("Props").transform;
            underRoot = new GameObject("Underwater").transform;
            shadowRoot = new GameObject("Contact Shadows").transform;

            // ---- bake the sand shape + rocks into textures
            float cell = (TX1 - TX0) / FluidNX;
            var height = new float[FluidNX * FluidNY];
            var hard = new float[FluidNX * FluidNY];
            for (int j = 0; j < FluidNY; j++)
                for (int i = 0; i < FluidNX; i++)
                    height[j * FluidNX + i] = SandHeight(TX0 + (i + 0.5f) * cell, TZ0 + (j + 0.5f) * cell);

            // rocks: (x, z, size). Big pointed one on the waterline, a few on the sand, some out on the shelf / deep.
            var rocks = new List<Vector3>
            {
                new Vector3(3.6f, 0.6f, 3.2f), new Vector3(-2.8f, 4.6f, 2.4f), new Vector3(-6.5f, -5.2f, 1.6f),
                new Vector3(0.4f, -6.4f, 1.1f), new Vector3(1.3f, -7.1f, 0.8f), new Vector3(8.2f, -3.4f, 1.4f),
                new Vector3(15.5f, 5.2f, 2.3f), new Vector3(17.2f, -6.2f, 1.9f), new Vector3(11.5f, 7.6f, 1.2f),
                // back-of-beach rock wall (Sandcastle's cliff at the land end)
                new Vector3(-19.2f, 8.5f, 4.2f), new Vector3(-19.6f, 3.2f, 3.6f), new Vector3(-18.8f, -2.4f, 3.0f), new Vector3(-19.4f, -8.0f, 3.8f),
            };
            foreach (var r in rocks)
            {
                float gy = SandHeight(r.x, r.y);
                string[] dark = { "6E655E", "625A54", "776C63", "5A524D" };
                FacetRock(propsRoot, new Vector3(r.x, gy - r.z * 0.1f, r.y), r.z, dark[rng.Next(dark.Length)]);
                float rr = r.z * 0.42f, top = r.z * 0.32f;
                int ci = Mathf.RoundToInt((r.x - TX0) / cell), cj = Mathf.RoundToInt((r.y - TZ0) / cell), span = Mathf.CeilToInt(rr / cell) + 1;
                for (int j = Mathf.Max(0, cj - span); j <= Mathf.Min(FluidNY - 1, cj + span); j++)
                    for (int i = Mathf.Max(0, ci - span); i <= Mathf.Min(FluidNX - 1, ci + span); i++)
                    {
                        float x = TX0 + (i + 0.5f) * cell, z = TZ0 + (j + 0.5f) * cell;
                        float d = Mathf.Sqrt((x - r.x) * (x - r.x) + (z - r.y) * (z - r.y)) / rr;
                        if (d > 0.95f) continue;
                        int k = j * FluidNX + i;
                        height[k] = Mathf.Max(height[k], gy + top * (1f - d * d));
                        if (d < 0.8f) hard[k] = 1f;
                    }
            }
            var heightTex = SaveFloatTex(height, "WaterLabHeight");
            var hardTex = SaveFloatTex(hard, "WaterLabHard");

            // ---- vegetation on the high sand at the back, coral + sea grass past the drop-off
            // back beach: dense patches of green ground cover, yellow grasses and white / orange flowers that thin out
            // toward the water, sparse tufts in between (Sandcastle demo layout)
            for (int n = 0; n < 1100; n++)
            {
                float x = Rnd(-20.5f, -3f), z = Rnd(-11.6f, 11.6f);
                float shore = Mathf.InverseLerp(-3f, -17f, x);
                float patch = Mathf.PerlinNoise(x * 0.16f + 3f, z * 0.16f + 7f) * 0.75f + Mathf.PerlinNoise(x * 0.5f, z * 0.5f + 2f) * 0.25f;
                Vector3 p = Ground(x, z, 0f);
                if (p.y < 0.32f) continue;
                if (patch + shore * 0.35f > 0.78f)
                {
                    double roll = rng.NextDouble();
                    if (roll < 0.34) GreenBush(propsRoot, p, Rnd(0.6f, 1.1f));
                    else if (roll < 0.56) LeafCarpet(propsRoot, p, Rnd(0.8f, 1.5f));
                    else if (roll < 0.7) SpikeTuft(propsRoot, p);
                    else if (roll < 0.8) DryGrass(propsRoot, p);
                    else if (roll < 0.9) BloomBush(propsRoot, p, true);
                    else FlowerCluster(propsRoot, p, rng.NextDouble() < 0.4);
                }
                else if (rng.NextDouble() < 0.06 + shore * 0.08)
                {
                    if (rng.NextDouble() < 0.6) GrassTuft(propsRoot, p); else DryGrass(propsRoot, p);
                }
            }
            // a row of pines where the dunes meet the beach
            for (int n = 0; n < 11; n++)
            {
                float z = Mathf.Lerp(5.2f, 11.2f, n / 10f) + Rnd(-0.3f, 0.3f), x = -4.2f + Mathf.Sin(n * 0.9f) * 0.8f + Rnd(-0.4f, 0.4f);
                PlaceFir(propsRoot, Ground(x, z, 0f), n, Rnd(0.85f, 1.2f));
            }
            Duck(propsRoot, Ground(-14f, -3.5f, 0f)); Duck(propsRoot, Ground(-11.5f, 4.2f, 0f));
            for (int n = 0; n < 260; n++)
            {
                float x = Rnd(-20f, 1.5f), z = Rnd(-11.6f, 11.6f);
                Vector3 p = Ground(x, z, 0f);
                if (p.y < 0.3f) continue;
                Pebble(propsRoot, p, Rnd(0.05f, 0.14f), rng.NextDouble() < 0.5 ? "4E423A" : "5E5046");
            }
            string[] coralHex = { "F28C5A", "E86A4A", "FF7F6E", "F6B26B", "D9604A" };
            for (int n = 0; n < 650; n++)
            {
                float x = Rnd(7f, 20.6f), z = Rnd(-11.6f, 11.6f);
                Vector3 p = Ground(x, z, 0f);
                if (p.y > -0.9f) continue;
                float patch = Mathf.PerlinNoise(x * 0.3f + 9f, z * 0.3f + 2f);
                if (patch > 0.6f && rng.NextDouble() < 0.5) BranchCoral(underRoot, p, coralHex[rng.Next(coralHex.Length)]);
                else if (patch > 0.36f) SeaGrassTuft(underRoot, p);
            }
            ApplyWindBases(propsRoot); ApplyWindBases(underRoot);

            BuildSurroundings();

            // ---- the simulated sand + water
            var sandMat = GetOrCreateMat("V7_FluidSand", sandShader);
            var waterMat = GetOrCreateMat("V7_FluidWater", waterShader);
            sandMat.SetColor("_SideColor", Hex("AD8684")); sandMat.SetFloat("_Brightness", 0.95f);
            // materials persist between builds, so always push the tuned values (shader defaults only apply on creation)
            sandMat.SetFloat("_Wrap", 0.4f); sandMat.SetFloat("_Speckle", 0.55f); sandMat.SetFloat("_SpeckleScale", 9f);
            sandMat.SetFloat("_Ripple", 0.6f); sandMat.SetFloat("_WetGloss", 0.45f); sandMat.SetFloat("_Caustics", 0.45f);
            waterMat.SetFloat("_Gloss", 2200f); waterMat.SetFloat("_SpecBoost", 0.3f); waterMat.SetFloat("_Ripples", 0.28f); waterMat.SetFloat("_FoamAmount", 1f);
            EditorUtility.SetDirty(sandMat); EditorUtility.SetDirty(waterMat);
            var fluidGo = new GameObject("Fluid Beach");
            var sandGo = new GameObject("Fluid Sand", typeof(MeshFilter), typeof(MeshRenderer));
            sandGo.transform.SetParent(fluidGo.transform, false);
            var sr = sandGo.GetComponent<MeshRenderer>(); sr.sharedMaterial = sandMat; sr.shadowCastingMode = ShadowCastingMode.On; sr.receiveShadows = true;
            var waterGo = new GameObject("Fluid Water", typeof(MeshFilter), typeof(MeshRenderer));
            waterGo.transform.SetParent(fluidGo.transform, false);
            var wr = waterGo.GetComponent<MeshRenderer>(); wr.sharedMaterial = waterMat; wr.shadowCastingMode = ShadowCastingMode.Off; wr.receiveShadows = true;

            volumeOverride = "/WaterLabVolume.asset";
            var vol = new GameObject("Cozy Post Volume").AddComponent<Volume>();
            vol.isGlobal = true;
            try { vol.sharedProfile = BuildVolumeProfile(); } finally { volumeOverride = null; }
            // no tonemapping in the lab: the Neutral curve squashed the bright sand's red channel into a greenish yellow
            Tonemapping tmap; if (vol.sharedProfile.TryGet(out tmap)) { tmap.mode.Override(TonemappingMode.None); EditorUtility.SetDirty(vol.sharedProfile); }

            var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 30f; cam.nearClipPlane = 0.3f; cam.farClipPlane = 450f; cam.clearFlags = CameraClearFlags.SolidColor;
            var acd = cam.GetUniversalAdditionalCameraData();
            acd.renderPostProcessing = true; acd.requiresDepthTexture = true; acd.requiresColorTexture = true; acd.renderShadows = true;
            acd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; acd.antialiasingQuality = AntialiasingQuality.High;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<CozyWorldViewer>();

            var lmGo = new GameObject("Lighting Mode");
            var lm = lmGo.AddComponent<CozyLightingMode>();
            lm.sun = sun; lm.horizonFill = fill; lm.targetCamera = cam; lm.nightLights = new GameObject[0];
            lm.SetMode(CozyMode.Day);
            var looks = EnsureSeedLooks();
            var ap = lmGo.AddComponent<CozyLookApplier>();
            ap.waterMaterials = new[] { waterMat };
            ap.profile = vol.sharedProfile; ap.cycleList = looks.ToArray();
            ap.SetAll(looks.Find(l => l.name == "Sandcastle Demo") ?? looks.Find(l => l.name == "Starter Beach - Warm") ?? looks.Find(l => l.biome == LookBiome.Beach && l.favorite) ?? (looks.Count > 0 ? looks[0] : null));
            var arc = lmGo.AddComponent<CozySunArc>();
            arc.lighting = lm; arc.cam = cam; arc.center = Vector3.zero; arc.radius = 24f;

            // the simulation component last, so every global it needs is already set
            var sim = fluidGo.AddComponent<CozyFluidSim>();
            sim.compute = compute; sim.initHeight = heightTex; sim.hardMask = hardTex;
            sim.rect = new Vector4(TX0, TZ0, TX1 - TX0, TZ1 - TZ0);
            sim.baseY = BaseY;
            sim.sandFilter = sandGo.GetComponent<MeshFilter>(); sim.waterFilter = waterGo.GetComponent<MeshFilter>();
            sim.cam = cam;
            sim.Init();
            notes.Add("Water Lab sim ready: " + sim.Ready + " (" + FluidNX + "x" + FluidNY + ", compute shaders supported: " + SystemInfo.supportsComputeShaders + ")");

            // previews: Sandcastle's long three-quarter view, then a close look at the swash on the shelf
            sim.Prewarm(14f);
            camGo.transform.position = new Vector3(-6f, 27f, -41f); camGo.transform.LookAt(new Vector3(1.5f, -0.6f, 0f));
            RenderPreview("water_lab_wide.png");
            sim.Prewarm(1.6f);
            camGo.transform.position = new Vector3(0.5f, 9f, -14f); camGo.transform.LookAt(new Vector3(5f, -0.2f, -1.5f));
            RenderPreview("water_lab_shore.png");
            sim.Prewarm(1.7f);
            RenderPreview("water_lab_shore_b.png");
            camGo.transform.position = new Vector3(-6f, 27f, -41f); camGo.transform.LookAt(new Vector3(1.5f, -0.6f, 0f));

            sim.Init();   // saved scene starts from a calm sea
            EditorSceneManager.SaveScene(scene, WaterLabPath);
            AssetDatabase.SaveAssets();
            notes.Add("Water Lab saved: " + WaterLabPath);

            // Grok's seamless water pass (smooth sea floor, depth-absorbing SeamlessWater shader) runs on top of this
            // build, then the colours are calibrated against the Sandcastle screenshot (per colour-class medians)
            try
            {
                ApplySeamlessWater(false);
                var wm = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/V8_SeamlessWater.mat");
                if (wm != null) { CalibrateSeamless(wm); ap.waterMaterials = new[] { waterMat }; }
                sim = Object.FindFirstObjectByType<CozyFluidSim>();
                if (sim != null) { SandcastleWaves(sim); EditorUtility.SetDirty(sim); }
                camGo = GameObject.Find("Main Camera");
                if (sim != null && camGo != null)
                {
                    sim.Prewarm(14f);
                    camGo.transform.position = new Vector3(-2f, 21f, -50f); camGo.transform.LookAt(new Vector3(1f, -1.5f, 0f));
                    RenderPreview("water_lab_wide.png");
                    sim.Prewarm(1.6f);
                    camGo.transform.position = new Vector3(0.5f, 9f, -14f); camGo.transform.LookAt(new Vector3(5f, -0.2f, -1.5f));
                    RenderPreview("water_lab_shore.png");
                    camGo.transform.position = new Vector3(-2f, 21f, -50f); camGo.transform.LookAt(new Vector3(1f, -1.5f, 0f));
                    sim.Init();
                }
                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), WaterLabPath);
                AssetDatabase.SaveAssets();
                notes.Add("Seamless water applied + calibrated.");
            }
            catch (System.Exception e) { notes.Add("SEAMLESS PASS EXCEPTION: " + e); }
        }

        // wave settings tuned in a CPU copy of the sim: ~4 units of swash every 5 s, fronts parallel to the shore, no flooding
        static void SandcastleWaves(CozyFluidSim sim)
        {
            // a single short crest every 5 s over a calm sea; it rushes up the beach in ~1.4 s (CPU-tested, no flooding)
            sim.waveHeight = 1.7f; sim.wavePulse = 0.1f; sim.gravity = 30f; sim.backwashDrag = 0.25f; sim.waveMean = 0.18f; sim.waveAngle = 0f;
            sim.wavePeriod = 5f; sim.foamFront = 11f; sim.foamLife = 0.7f;
        }

        // the calibrated Sandcastle water (Grok's SeamlessWater shader, colours matched to the screenshot)
        static void CalibrateSeamless(Material wm)
        {
            wm.SetColor("_ShallowColor", new Color(0.45f, 0.82f, 0.82f)); wm.SetColor("_MidColor", new Color(0.0f, 0.46f, 0.62f));
            wm.SetColor("_DeepColor", new Color(0.02f, 0.26f, 0.48f)); wm.SetFloat("_SimFoam", 1f);
            wm.SetVector("_Absorb", new Vector4(2.2f, 0.7f, 0.42f, 0f)); wm.SetFloat("_ScatterDepth", 1.6f); wm.SetFloat("_DeepDepth", 1.7f);   // clear but vivid
            wm.SetFloat("_Refract", 0.06f); wm.SetFloat("_FresnelAmt", 0.5f); wm.SetFloat("_Caustics", 0.3f);
            wm.SetFloat("_FoamWidth", 0.05f); wm.SetFloat("_FoamAmount", 1.1f);   // depth-based shore foam is a thin line on the gentle slope
            wm.SetColor("_SideTop", new Color(0.12f, 0.50f, 0.60f)); wm.SetColor("_SideBottom", new Color(0.03f, 0.16f, 0.34f));
            wm.SetFloat("_NormalStrength", 0.3f); wm.SetFloat("_SimNormal", 0.35f); wm.SetFloat("_Gloss", 1400f); wm.SetFloat("_Spec", 0.5f); wm.SetFloat("_SpecClamp", 0.6f);
            EditorUtility.SetDirty(wm);
        }

        /// <summary>Adds the simulated sand + water (same setup as the Water Lab) to the open scene. Rock domes: x, z, radius.</summary>
        static CozyFluidSim AddFluidToScene(Camera cam, string tag, IList<Vector4> rockDomes)
        {
            var compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(Root + "/Shaders/CozyFluid.compute");
            var sandShader = Shader.Find("SupraNova/CozyFluidSand");
            var waterShader = Shader.Find("SupraNova/SeamlessWater");
            if (waterShader == null || ShaderUtil.ShaderHasError(waterShader)) waterShader = Shader.Find("SupraNova/CozyFluidWater");
            if (compute == null || sandShader == null || waterShader == null) { notes.Add("FLUID (" + tag + "): missing compute / shaders"); return null; }
            float cell = (TX1 - TX0) / FluidNX;
            var height = new float[FluidNX * FluidNY]; var hard = new float[FluidNX * FluidNY];
            for (int j = 0; j < FluidNY; j++)
                for (int i = 0; i < FluidNX; i++)
                    height[j * FluidNX + i] = SandHeight(TX0 + (i + 0.5f) * cell, TZ0 + (j + 0.5f) * cell);
            if (rockDomes != null)
                foreach (var r in rockDomes)
                {
                    float rr = Mathf.Max(r.z, 0.3f);
                    int ci = Mathf.RoundToInt((r.x - TX0) / cell), cj = Mathf.RoundToInt((r.y - TZ0) / cell), span = Mathf.CeilToInt(rr / cell) + 1;
                    for (int j = Mathf.Max(0, cj - span); j <= Mathf.Min(FluidNY - 1, cj + span); j++)
                        for (int i = Mathf.Max(0, ci - span); i <= Mathf.Min(FluidNX - 1, ci + span); i++)
                        {
                            float x = TX0 + (i + 0.5f) * cell, z = TZ0 + (j + 0.5f) * cell;
                            float d = Mathf.Sqrt((x - r.x) * (x - r.x) + (z - r.y) * (z - r.y)) / rr;
                            if (d > 0.9f) continue;
                            int k = j * FluidNX + i;
                            height[k] = Mathf.Max(height[k], 0.15f * (1f - d * d));
                            if (d < 0.75f) hard[k] = 1f;
                        }
                }
            var hTex = SaveFloatTex(height, tag + "Height"); var hdTex = SaveFloatTex(hard, tag + "Hard");
            var sandMat = GetOrCreateMat("V7_FluidSand", sandShader);
            sandMat.SetColor("_SideColor", Hex("AD8684")); sandMat.SetFloat("_Brightness", 0.95f);
            sandMat.SetFloat("_Wrap", 0.4f); sandMat.SetFloat("_Speckle", 0.55f); sandMat.SetFloat("_SpeckleScale", 9f);
            sandMat.SetFloat("_Ripple", 0.4f); sandMat.SetFloat("_WetGloss", 0.45f);
            sandMat.SetFloat("_Caustics", waterShader.name == "SupraNova/SeamlessWater" ? 0f : 0.45f);   // SeamlessWater draws its own caustics
            EditorUtility.SetDirty(sandMat);
            var waterMat = GetOrCreateMat(waterShader.name == "SupraNova/SeamlessWater" ? "V8_SeamlessWater" : "V7_FluidWater", waterShader);
            if (waterShader.name == "SupraNova/SeamlessWater") { waterMat.SetTexture("_NormalTex", SeamlessNormalTex()); CalibrateSeamless(waterMat); }
            var fluidGo = new GameObject("Fluid " + tag);
            var sandGo = new GameObject("Fluid Sand", typeof(MeshFilter), typeof(MeshRenderer));
            sandGo.transform.SetParent(fluidGo.transform, false);
            var sr = sandGo.GetComponent<MeshRenderer>(); sr.sharedMaterial = sandMat; sr.shadowCastingMode = ShadowCastingMode.On; sr.receiveShadows = true;
            var waterGo = new GameObject("Fluid Water", typeof(MeshFilter), typeof(MeshRenderer));
            waterGo.transform.SetParent(fluidGo.transform, false);
            var wr = waterGo.GetComponent<MeshRenderer>(); wr.sharedMaterial = waterMat; wr.shadowCastingMode = ShadowCastingMode.Off; wr.receiveShadows = true;
            var sim = fluidGo.AddComponent<CozyFluidSim>();
            sim.compute = compute; sim.initHeight = hTex; sim.hardMask = hdTex;
            sim.rect = new Vector4(TX0, TZ0, TX1 - TX0, TZ1 - TZ0); sim.baseY = BaseY;
            sim.sandFilter = sandGo.GetComponent<MeshFilter>(); sim.waterFilter = waterGo.GetComponent<MeshFilter>();
            sim.cam = cam; SandcastleWaves(sim);
            sim.Init();
            notes.Add("Fluid " + tag + " ready: " + sim.Ready + " (water shader " + waterShader.name + ")");
            return sim;
        }

        // low-poly faceted rock (flat-shaded triangles), like the sharp dark rocks in Sandcastle
        static void FacetRock(Transform parent, Vector3 pos, float size, string hex)
        {
            int v = rng.Next(8);
            Mesh m = CachedMesh("FacetRock" + v, () => MeshFacetRock(900 + v, v % 3 == 0));
            float s = size * 0.55f;
            Part("Rock", parent, m, Mat(hex, "rock"), pos, new Vector3(0f, Rnd(0f, 360f), 0f), new Vector3(s * Rnd(0.9f, 1.15f), s * Rnd(0.85f, 1.1f), s * Rnd(0.85f, 1.1f)));
        }

        static Mesh MeshFacetRock(int seed, bool tall)
        {
            Mesh ico = MeshIco(1, seed, 0f);
            var vs = ico.vertices; var tris = ico.triangles;
            Object.DestroyImmediate(ico);
            var r = new System.Random(seed);
            for (int i = 0; i < vs.Length; i++)
            {
                Vector3 d = vs[i].normalized;
                float rad = 0.78f + 0.34f * (float)r.NextDouble();
                Vector3 p = d * rad;
                p.y *= tall ? 1.55f : 0.95f;
                if (tall && p.y > 0.4f) { p.x *= 0.7f; p.z *= 0.7f; }
                p.y = Mathf.Max(p.y, -0.25f) + 0.25f;
                vs[i] = p;
            }
            var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nc = new List<Color>(); var nt = new List<int>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = vs[tris[t]], b = vs[tris[t + 1]], c = vs[tris[t + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                float shade = 0.82f + 0.24f * (float)r.NextDouble() + 0.08f * n.y;
                Color col = new Color(shade, shade, shade, 1f);
                for (int k = 0; k < 3; k++) { nt.Add(nv.Count); nv.Add(k == 0 ? a : k == 1 ? b : c); nn.Add(n); nc.Add(col); }
            }
            var m = new Mesh { name = "FacetRock" + seed };
            m.SetVertices(nv); m.SetNormals(nn); m.SetColors(nc); m.SetTriangles(nt, 0);
            m.RecalculateBounds();
            return m;
        }

        static Texture2D SaveFloatTex(float[] data, string name)
        {
            if (!AssetDatabase.IsValidFolder(FluidDir)) AssetDatabase.CreateFolder(Root, "Fluid");
            string path = FluidDir + "/" + name + ".asset";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(path) != null) AssetDatabase.DeleteAsset(path);
            var tex = new Texture2D(FluidNX, FluidNY, TextureFormat.RFloat, false, true) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixelData(data, 0);
            tex.Apply(false, false);
            AssetDatabase.CreateAsset(tex, path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
