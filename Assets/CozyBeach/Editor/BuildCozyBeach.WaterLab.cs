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
                string[] dark = { "4A403A", "544840", "3F3733", "5C5047" };
                Boulder(propsRoot, new Vector3(r.x, gy - r.z * 0.12f, r.y), r.z, dark[rng.Next(dark.Length)], gy > -0.3f);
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
            for (int n = 0; n < 70; n++)
            {
                float x = Rnd(-18.5f, -9f), z = Rnd(-11f, 11f);
                if (Mathf.PerlinNoise(x * 0.25f + 3f, z * 0.25f) < 0.42f) continue;
                Vector3 p = Ground(x, z, 0f);
                double roll = rng.NextDouble();
                if (roll < 0.45) DryGrass(propsRoot, p);
                else if (roll < 0.85) LeafCarpet(propsRoot, p, Rnd(0.5f, 1.0f));
                else FlowerCluster(propsRoot, p, rng.NextDouble() < 0.5);
            }
            string[] coralHex = { "F28C5A", "E86A4A", "FF7F6E", "F6B26B", "D9604A" };
            for (int n = 0; n < 220; n++)
            {
                float x = Rnd(9f, 20.5f), z = Rnd(-11.5f, 11.5f);
                Vector3 p = Ground(x, z, 0f);
                if (p.y > -1.2f) continue;
                float patch = Mathf.PerlinNoise(x * 0.3f + 9f, z * 0.3f + 2f);
                if (patch > 0.55f && rng.NextDouble() < 0.6) BranchCoral(underRoot, p, coralHex[rng.Next(coralHex.Length)]);
                else if (patch > 0.38f) SeaGrassTuft(underRoot, p);
            }
            ApplyWindBases(propsRoot); ApplyWindBases(underRoot);

            BuildSurroundings();

            // ---- the simulated sand + water
            var sandMat = GetOrCreateMat("V7_FluidSand", sandShader);
            var waterMat = GetOrCreateMat("V7_FluidWater", waterShader);
            sandMat.SetColor("_SideColor", Hex("E6D2B4"));
            // materials persist between builds, so always push the tuned values (shader defaults only apply on creation)
            sandMat.SetFloat("_Wrap", 0.4f); sandMat.SetFloat("_Speckle", 0.55f); sandMat.SetFloat("_SpeckleScale", 9f);
            sandMat.SetFloat("_Ripple", 0.6f); sandMat.SetFloat("_WetGloss", 0.45f); sandMat.SetFloat("_Caustics", 1.2f);
            waterMat.SetFloat("_Gloss", 2200f); waterMat.SetFloat("_SpecBoost", 0.8f); waterMat.SetFloat("_Ripples", 0.35f); waterMat.SetFloat("_FoamAmount", 1f);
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
