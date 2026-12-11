// SupraNova - Cozy Beach diorama builder v3 (art-style milestone, no gameplay, no terrain editing tools).
// Style rules: see Assets/CozyBeach/ART_DIRECTION.md (smooth, rounded, inflated, stylized-realistic).
// Menu: SupraNova > Build Cozy Beach Scene        rebuilds the scene + renders day / dusk / night previews
//       SupraNova > Lighting > Day | Dusk | Night  switches the mode and re-renders that preview
//       SupraNova > Render Cozy Beach Preview      re-renders the current mode's preview
// Auto: builds once per editor session when Preview/cozy_beach_status.txt does not say the current version.
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using SupraNova.CozyBeach;

namespace SupraNova.CozyBeach.EditorTools
{
    [InitializeOnLoad]
    public static partial class BuildCozyBeach
    {
        const string Version = "version=6.33-beachgrass2";
        const string Root = "Assets/CozyBeach";
        const string BeachScenePath = Root + "/CozyBeach.unity";
        const string IslandScenePath = Root + "/CozyIsland.unity";
        static bool islandScene;
        static string ScenePath { get { return islandScene ? IslandScenePath : BeachScenePath; } }
        const string MatDir = Root + "/Materials";
        const string MeshDir = Root + "/Meshes";
        const string ShaderDir = Root + "/Shaders";
        const string AutoKey = "SupraNova.CozyBeach.AutoRan.v6.33-beachgrass2";

        static float TX0 = -21f, TX1 = 21f, TZ0 = -12f, TZ1 = 12f;
        static int NX = 126, NZ = 72;
        const float BaseY = -3f;

        static double waitStart;
        static readonly List<string> notes = new List<string>();
        static readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();
        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();
        static readonly List<Vector4> placed = new List<Vector4>();
        static readonly List<Vector4> waterRocks = new List<Vector4>();
        static readonly List<GameObject> nightLights = new List<GameObject>();
        static Shader litShader;
        static bool litIsCustom;
        static string lastWaterKind = "";
        static System.Random rng;
        static Transform propsRoot, underRoot, shadowRoot;

        static string PreviewDir { get { return Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Preview"); } }
        static string StatusPath { get { return Path.Combine(PreviewDir, "cozy_beach_status.txt"); } }

        static BuildCozyBeach()
        {
            if (Application.isBatchMode) return;
            if (SessionState.GetBool(AutoKey, false)) return;
            if (File.Exists(StatusPath) && File.ReadAllText(StatusPath).Contains(Version)) return;
            SessionState.SetBool(AutoKey, true);
            EditorApplication.delayCall += () =>
            {
                waitStart = EditorApplication.timeSinceStartup;
                EditorApplication.update += WaitThenAutoBuild;
            };
        }

        static void WaitThenAutoBuild()
        {
            double waited = EditorApplication.timeSinceStartup - waitStart;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.update -= WaitThenAutoBuild; return; }
            if ((EditorApplication.isCompiling || EditorApplication.isUpdating) && waited < 180.0) return;
            if (waited < 2.0) return;
            EditorApplication.update -= WaitThenAutoBuild;
            Debug.Log("[CozyBeach] New builder version detected: rebuilding the cozy beach diorama.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.Log("[CozyBeach] Auto-build skipped. Use SupraNova > Build Cozy Beach Scene.");
                return;
            }
            BuildAndPreview();
        }

        [MenuItem("SupraNova/Build Cozy Beach Scene", false, 0)]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAndPreview();
        }

        // ---------------------------------------------------------------- layout seeds
        const string SeedKeyBeach = "SupraNova.CozyBeach.SeedBeach", SeedKeyIsland = "SupraNova.CozyBeach.SeedIsland";
        static int curSeed = 42;
        static int LayoutSeed { get { return EditorPrefs.GetInt(islandScene ? SeedKeyIsland : SeedKeyBeach, 42); } }
        static void SetSeed(bool island, int seed) { EditorPrefs.SetInt(island ? SeedKeyIsland : SeedKeyBeach, seed); }

        static void RebuildOnly(bool island)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            notes.Clear(); BuildOne(island); WriteStatus();
        }

        [MenuItem("SupraNova/Layout Seed/Beach: New Random Layout", false, 40)]
        public static void BeachNewSeed() { SetSeed(false, new System.Random().Next(1, 999999)); RebuildOnly(false); }
        [MenuItem("SupraNova/Layout Seed/Beach: Rebuild Same Layout", false, 41)]
        public static void BeachSameSeed() { RebuildOnly(false); }
        [MenuItem("SupraNova/Layout Seed/Island: New Random Layout", false, 52)]
        public static void IslandNewSeed() { SetSeed(true, new System.Random().Next(1, 999999)); RebuildOnly(true); }
        [MenuItem("SupraNova/Layout Seed/Island: Rebuild Same Layout", false, 53)]
        public static void IslandSameSeed() { RebuildOnly(true); }
        [MenuItem("SupraNova/Layout Seed/Keep Current Seeds (log them)", false, 64)]
        public static void KeepSeeds()
        {
            string full = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Assets/CozyBeach/Looks/SEEDS_LOG.md");
            if (!File.Exists(full)) File.WriteAllText(full, "# Kept layout seeds\nType a seed into SupraNova > Layout Seed > Use Seed... to bring a layout back.\n\n");
            File.AppendAllText(full, "- " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " | beach seed **" + EditorPrefs.GetInt(SeedKeyBeach, 42) + "** | island seed **" + EditorPrefs.GetInt(SeedKeyIsland, 42) + "**\n");
            AssetDatabase.Refresh();
            Debug.Log("[CozyBeach] Seeds logged to Assets/CozyBeach/Looks/SEEDS_LOG.md");
        }
        [MenuItem("SupraNova/Layout Seed/Use Seed...", false, 65)]
        public static void UseSeed() { CozySeedPrompt.Open(); }
        public static void ApplySeed(bool island, int seed) { SetSeed(island, seed); RebuildOnly(island); }

        [MenuItem("SupraNova/Build Cozy Island Scene", false, 1)]
        public static void BuildIslandMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            notes.Clear();
            BuildOne(true);
            WriteStatus();
        }

        static void DetectScene() { islandScene = EditorSceneManager.GetActiveScene().path == IslandScenePath; }

        [MenuItem("SupraNova/Render Cozy Beach Preview", false, 2)]
        public static void RenderMenu()
        {
            DetectScene();
            var lm = Object.FindFirstObjectByType<CozyLightingMode>();
            RenderPreview(PreviewName(lm != null ? lm.mode : CozyMode.Day));
        }

        [MenuItem("SupraNova/Lighting/Day", false, 20)] public static void ModeDay() { SwitchMode(CozyMode.Day); }
        [MenuItem("SupraNova/Lighting/Dusk", false, 21)] public static void ModeDusk() { SwitchMode(CozyMode.Dusk); }
        [MenuItem("SupraNova/Lighting/Night", false, 22)] public static void ModeNight() { SwitchMode(CozyMode.Night); }

        static void SwitchMode(CozyMode m)
        {
            var lm = Object.FindFirstObjectByType<CozyLightingMode>();
            if (lm == null) { Debug.LogWarning("[CozyBeach] No Lighting Mode object in this scene. Run SupraNova > Build Cozy Beach Scene first."); return; }
            DetectScene();
            lm.SetMode(m);
            EditorUtility.SetDirty(lm);
            EditorSceneManager.MarkSceneDirty(lm.gameObject.scene);
            SceneView.RepaintAll();
            RenderPreview(PreviewName(m));
        }

        static string PreviewName(CozyMode m)
        {
            string pre = islandScene ? "cozy_island" : "cozy_beach";
            return m == CozyMode.Dusk ? pre + "_dusk.png" : m == CozyMode.Night ? pre + "_night.png" : pre + "_preview.png";
        }

        public static void BuildAndPreview()
        {
            notes.Clear();
            BuildOne(false);
            BuildOne(true);
            try { BuildTreeLab(); } catch (System.Exception e) { notes.Add("TREE LAB EXCEPTION: " + e); Debug.LogError("[CozyBeach] Tree Lab failed: " + e); }
            try { BuildWaterLab(); } catch (System.Exception e) { notes.Add("WATER LAB EXCEPTION: " + e); Debug.LogError("[CozyBeach] Water Lab failed: " + e); }
            try { BuildVegetationLab(); } catch (System.Exception e) { notes.Add("VEGETATION LAB EXCEPTION: " + e); Debug.LogError("[CozyBeach] Vegetation Lab failed: " + e); }
            EditorSceneManager.OpenScene(BeachScenePath);
            WriteStatus();
        }

        static void BuildOne(bool island)
        {
            islandScene = island;
            if (island) { TX0 = -15f; TX1 = 15f; TZ0 = -11f; TZ1 = 11f; NX = 165; NZ = 121; }
            else { TX0 = -21f; TX1 = 21f; TZ0 = -12f; TZ1 = 12f; NX = 126; NZ = 72; }
            flatProfile = !island;   // the beach copies Sandcastle's flat tile (same as the Water Lab)
            try
            {
                BuildScene();
                var fsim = Object.FindFirstObjectByType<CozyFluidSim>();
                if (fsim != null) fsim.Prewarm(12f);
                var lm = Object.FindFirstObjectByType<CozyLightingMode>();
                if (lm != null)
                {
                    lm.SetMode(CozyMode.Dusk); RenderPreview(PreviewName(CozyMode.Dusk));
                    lm.SetMode(CozyMode.Night); RenderPreview(PreviewName(CozyMode.Night));
                    lm.SetMode(CozyMode.Day); RenderPreview(PreviewName(CozyMode.Day));
                    EditorSceneManager.SaveScene(lm.gameObject.scene, ScenePath);
                }
                else RenderPreview(PreviewName(CozyMode.Day));
                if (fsim != null)
                {
                    // a short clip for review: 32 frames, 0.25 s apart (~1.5 wave cycles), saved to Preview/frames/
                    for (int f = 0; f < 32; f++) { fsim.Prewarm(0.25f); RenderPreview("frames/beach_" + f.ToString("00") + ".png"); }
                }
                if (fsim != null && lm != null) { fsim.Init(); EditorSceneManager.SaveScene(lm.gameObject.scene, ScenePath); }
            }
            catch (System.Exception e)
            {
                notes.Add("BUILD EXCEPTION (" + (island ? "island" : "beach") + "): " + e);
                Debug.LogError("[CozyBeach] Build failed: " + e);
            }
            finally { flatProfile = false; }
        }

        // ================================================================ scene
        public static void BuildScene()
        {
            EnsureFolder(Root); EnsureFolder(MatDir); EnsureFolder(MeshDir);
            meshCache.Clear(); matCache.Clear(); placed.Clear(); waterRocks.Clear(); nightLights.Clear();
            curSeed = LayoutSeed;
            rng = new System.Random(curSeed);
            notes.Add("Layout seed (" + (islandScene ? "island" : "beach") + "): " + LayoutSeed);

            ConfigureUrpAsset();

            litShader = Shader.Find("SupraNova/CozyLit");
            litIsCustom = litShader != null && !ShaderUtil.ShaderHasError(litShader);
            if (!litIsCustom)
            {
                notes.Add("CozyLit missing or has errors -> using URP/Lit (no vertex colours / noise / caustics).");
                litShader = Shader.Find("Universal Render Pipeline/Lit");
            }

            Shader waterShader = PickWaterShader(out lastWaterKind);
            Material waterMat = GetOrCreateMat(islandScene ? "WaterIsland" : "Water", waterShader);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;

            // Key sun (warm, lowish), horizon fill (no shadows)
            var sunGo = new GameObject("Warm Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.8f;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.35f;
            sun.shadowResolution = UnityEngine.Rendering.LightShadowResolution.VeryHigh;
            var fillGo = new GameObject("Horizon Fill");
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.shadows = LightShadows.None;

            // Diorama tile
            var tile = new GameObject("Beach Tile").transform;
            var sandGo = Part("Sand Ground", tile, SaveMesh(BuildSandMesh(), islandScene ? "V5_IslandGround" : "V3_SandGround"), SandMat(), Vector3.zero, Vector3.zero, Vector3.one);
            sandGo.AddComponent<MeshCollider>().sharedMesh = sandGo.GetComponent<MeshFilter>().sharedMesh;   // lets the water trail know where water is
            Part("Tile Sides", tile, SaveMesh(BuildSkirt(), islandScene ? "V5_IslandSides" : "V3_TileSides"), Mat("FFFFFF", "sandprop"), Vector3.zero, Vector3.zero, Vector3.one);
            Part("Tile Rim", tile, CachedMesh(islandScene ? "RimSlabIsland" : "RimSlab", () => MeshRoundedBox(0.12f, 12)), Mat("C8A07A", "sandprop"), new Vector3(0f, BaseY - 0.25f, 0f), Vector3.zero, new Vector3(TX1 - TX0 + 1.4f, 0.5f, TZ1 - TZ0 + 1.4f));

            var water = Part("Water", tile, SaveMesh(BuildWaterMesh(), islandScene ? "V5_IslandWater" : "V3_WaterSurface"), waterMat, Vector3.zero, Vector3.zero, Vector3.one);
            water.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            water.GetComponent<MeshRenderer>().receiveShadows = false;
            var waterSides = Part("Water Sides", tile, SaveMesh(BuildWaterSides(), islandScene ? "V5_IslandWaterSides" : "V3_WaterSides"), waterMat, Vector3.zero, Vector3.zero, Vector3.one);
            waterSides.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            if (islandScene) BuildIslandProps(); else BuildProps();
            BuildSurroundings();
            ApplyWindBases(propsRoot); ApplyWindBases(underRoot);

            if (waterShader != null && waterShader.name == "SupraNova/CozyWaterHLSL")
            {
                SetupWater(waterMat);
                for (int i = 0; i < 6; i++)
                    waterMat.SetVector("_Rock" + i, i < waterRocks.Count ? waterRocks[i] : new Vector4(0f, 0f, -1f, 0f));
            }
            EditorUtility.SetDirty(waterMat);

            // Post: neutral tonemap, gentle bloom (night glow), more contrast + saturation, slight warm grade
            var volGo = new GameObject("Cozy Post Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = BuildVolumeProfile();

            // Camera: closer, high three-quarter diorama view from the front-left
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 450f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            if (islandScene)
            {
                camGo.transform.position = new Vector3(-5.5f, 31f, -18f);
                camGo.transform.LookAt(new Vector3(1.2f, -0.4f, 0.4f));
            }
            else
            {
                // pulled back so the whole tile sits in the frame like a model on a table (Reference/starter_beach.png)
                camGo.transform.position = new Vector3(-30f, 50f, -44f);
                camGo.transform.LookAt(new Vector3(1.5f, -1.2f, 0.5f));
            }
            var acd = cam.GetUniversalAdditionalCameraData();
            acd.renderPostProcessing = true;
            acd.requiresDepthTexture = true;
            acd.requiresColorTexture = true;
            acd.renderShadows = true;
            acd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            acd.antialiasingQuality = AntialiasingQuality.High;
            cam.allowMSAA = true;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<CozyWorldViewer>();

            // Lighting mode controller
            var lmGo = new GameObject("Lighting Mode");
            var lm = lmGo.AddComponent<CozyLightingMode>();
            lm.sun = sun;
            lm.horizonFill = fill;
            lm.targetCamera = cam;
            lm.nightLights = nightLights.ToArray();
            lm.SetMode(CozyMode.Day);
            // Look Lab: palette applier (live in edit + play mode)
            var looks = EnsureSeedLooks();
            var applier = lmGo.AddComponent<CozyLookApplier>();
            applier.waterMaterials = new[] { waterMat };
            applier.profile = vol.sharedProfile;
            applier.cycleList = looks.ToArray();
            LookBiome sceneBiome = islandScene ? LookBiome.Island : LookBiome.Beach;
            CozyLook def = (islandScene ? null : looks.Find(l => l.name == "Starter Beach - Warm")) ?? looks.Find(l => l.biome == sceneBiome && l.favorite) ?? looks.Find(l => l.biome == sceneBiome) ?? (looks.Count > 0 ? looks[0] : null);
            applier.SetAll(def);
            lmGo.AddComponent<CozyWaterTuner>().applier = applier;
            lmGo.AddComponent<CozyWaterTrail>().cam = cam;
            notes.Add("Look applied: " + (def != null ? def.name : "none"));

            // draggable sun / moon arc (active in Play mode)
            var arc = lmGo.AddComponent<CozySunArc>();
            arc.lighting = lm;
            arc.cam = cam;
            arc.center = new Vector3(0f, 0f, 0f);
            arc.radius = 24f;

            if (!islandScene)
            {
                foreach (var n in new[] { "Sand Ground", "Tile Sides", "Tile Rim", "Water", "Water Sides" })
                { var t = tile.Find(n); if (t != null) t.gameObject.SetActive(false); }
                var trail = lmGo.GetComponent<CozyWaterTrail>(); if (trail != null) Object.DestroyImmediate(trail);   // the sim's Push tool replaces it
                int removed = 0;
                foreach (var root in new[] { propsRoot, underRoot })
                {
                    if (root == null) continue;
                    var kill = new List<GameObject>();
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        if ((t.name == "Seashell" || t.name == "Starfish" || t.name == "Pebble" || t.name == "Floating Shell") && t.position.y < 0.36f) kill.Add(t.gameObject);
                    foreach (var g in kill) if (g != null) { Object.DestroyImmediate(g); removed++; }
                }
                notes.Add("Fluid beach: removed " + removed + " shells / starfish / pebbles from the swash and shallows");
                int swapped = ReplaceGrassWithPrefabs(propsRoot);
                ApplyWindBases(propsRoot);
                notes.Add("Fluid beach: " + swapped + " grass tufts replaced with the Vegetation prefabs");
                var fs = AddFluidToScene(cam, "Beach", waterRocks);
                if (fs != null)
                {
                    var sdl = looks.Find(l => l.name == "Sandcastle Demo");
                    if (sdl != null) { applier.SetAll(sdl); notes.Add("Look applied: Sandcastle Demo (fluid beach)"); }
                    Tonemapping tmap; if (vol.sharedProfile.TryGet(out tmap)) { tmap.mode.Override(TonemappingMode.None); EditorUtility.SetDirty(vol.sharedProfile); }
                    camGo.transform.position = new Vector3(-2f, 21f, -50f); camGo.transform.LookAt(new Vector3(1f, -1.5f, 0f));
                }
            }
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            notes.Add("Scene saved: " + ScenePath + " (water rocks with foam rings: " + waterRocks.Count + ", night lights: " + nightLights.Count + ")");
            Debug.Log("[CozyBeach] Diorama v3 built (water: " + lastWaterKind + ").");
        }

        static void ConfigureUrpAsset()
        {
            RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
            if (rp == null) rp = QualitySettings.renderPipeline;
            if (rp == null) { notes.Add("No URP asset found."); return; }
            var so = new SerializedObject(rp);
            SetBool(so, "m_RequireDepthTexture", true);
            SetBool(so, "m_RequireOpaqueTexture", true);
            SetBool(so, "m_MainLightShadowsSupported", true);
            SetBool(so, "m_SoftShadowsSupported", true);
            SetInt(so, "m_ShadowCascadeCount", 4);
            SetInt(so, "m_MainLightShadowmapResolution", 4096);
            SetFloat(so, "m_ShadowDistance", 130f);
            SetInt(so, "m_AdditionalLightsRenderingMode", 1);
            SetInt(so, "m_AdditionalLightsPerObjectLimit", 8);
            SetBool(so, "m_AdditionalLightShadowsSupported", false);
            SetInt(so, "m_MSAA", 4);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rp);
            notes.Add("URP asset '" + rp.name + "': depth+opaque textures on, MSAA 4x, soft shadows, 4 cascades, 4096 shadowmap, 70 shadow distance, per-pixel additional lights.");
            TryAddSsao(so);
        }

        static void SetBool(SerializedObject so, string n, bool v) { var p = so.FindProperty(n); if (p != null) p.boolValue = v; else notes.Add("URP property not found: " + n); }
        static void SetInt(SerializedObject so, string n, int v) { var p = so.FindProperty(n); if (p != null) p.intValue = v; else notes.Add("URP property not found: " + n); }
        static void SetFloat(SerializedObject so, string n, float v) { var p = so.FindProperty(n); if (p != null) p.floatValue = v; else notes.Add("URP property not found: " + n); }

        static void TryAddSsao(SerializedObject rpSo)
        {
            try
            {
                var list = rpSo.FindProperty("m_RendererDataList");
                if (list == null || list.arraySize == 0) { notes.Add("SSAO: no renderer data list."); return; }
                var idxProp = rpSo.FindProperty("m_DefaultRendererIndex");
                int idx = idxProp != null ? Mathf.Clamp(idxProp.intValue, 0, list.arraySize - 1) : 0;
                var data = list.GetArrayElementAtIndex(idx).objectReferenceValue as ScriptableRendererData;
                if (data == null) { notes.Add("SSAO: renderer data not found."); return; }
                ScriptableRendererFeature feat = null;
                foreach (var f in data.rendererFeatures)
                    if (f != null && f.GetType().Name == "ScreenSpaceAmbientOcclusion") feat = f;
                if (feat == null)
                {
                    var type = typeof(ScriptableRendererFeature).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
                    if (type == null) { notes.Add("SSAO: feature type not found."); return; }
                    feat = (ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
                    feat.name = "ScreenSpaceAmbientOcclusion";
                    AssetDatabase.AddObjectToAsset(feat, data);
                    data.rendererFeatures.Add(feat);
                    string guid; long lid;
                    var dso = new SerializedObject(data);
                    var map = dso.FindProperty("m_RendererFeatureMap");
                    if (map != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feat, out guid, out lid))
                    {
                        map.arraySize++;
                        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = lid;
                        dso.ApplyModifiedPropertiesWithoutUndo();
                    }
                    notes.Add("SSAO renderer feature added to '" + data.name + "'.");
                }
                else notes.Add("SSAO renderer feature already present on '" + data.name + "'.");
                var fso = new SerializedObject(feat);
                var pI = fso.FindProperty("m_Settings.Intensity"); if (pI != null) pI.floatValue = 0.9f;
                var pR = fso.FindProperty("m_Settings.Radius"); if (pR != null) pR.floatValue = 0.35f;
                var pD = fso.FindProperty("m_Settings.DirectLightingStrength"); if (pD != null) pD.floatValue = 0.35f;
                fso.ApplyModifiedPropertiesWithoutUndo();
                feat.SetActive(true);
                data.SetDirty();
                EditorUtility.SetDirty(data);
                AssetDatabase.SaveAssets();
            }
            catch (System.Exception e) { notes.Add("SSAO add failed: " + e.Message); }
        }

        static Shader PickWaterShader(out string kind)
        {
            var h = Shader.Find("SupraNova/CozyWaterHLSL");
            if (h != null && !ShaderUtil.ShaderHasError(h)) { kind = "HLSL (SupraNova/CozyWaterHLSL v3, smooth glass/refraction)"; return h; }
            var sg = AssetDatabase.LoadAssetAtPath<Shader>(ShaderDir + "/CozyWater.shadergraph");
            if (sg != null && !ShaderUtil.ShaderHasError(sg)) { kind = "Shader Graph v1 fallback (HLSL v3 had errors)"; return sg; }
            kind = "URP Unlit placeholder";
            return Shader.Find("Universal Render Pipeline/Unlit");
        }

        static string volumeOverride;
        static VolumeProfile BuildVolumeProfile()
        {
            string path = Root + (volumeOverride ?? (islandScene ? "/CozyIslandVolume.asset" : "/CozyBeachVolume.asset"));
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(path) != null) AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.Neutral);
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.5f); bloom.threshold.Override(1.15f); bloom.clamp.Override(6f); bloom.scatter.Override(0.7f); bloom.tint.Override(Hex("FFF1E2"));
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(-0.12f); ca.contrast.Override(12f); ca.saturation.Override(4f); ca.colorFilter.Override(Hex("FFFFFF"));
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(1f);
            if (!islandScene && volumeOverride == null)
            {
                // soft focus on the far surroundings: the tile stays sharp, the world beyond melts into haze
                var dof = profile.Add<DepthOfField>(true);
                dof.mode.Override(DepthOfFieldMode.Gaussian);
                dof.gaussianStart.Override(80f); dof.gaussianEnd.Override(150f); dof.gaussianMaxRadius.Override(1.5f); dof.highQualitySampling.Override(true);
            }
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(0.16f); vig.smoothness.Override(0.55f); vig.color.Override(Hex("4A3428"));
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        // ================================================================ terrain shape (static, no editing tools)
        static bool flatProfile;   // Water Lab: Sandcastle's flat tile profile (see FlatProfileHeight)
        static float LandS(float x, float z)
        {
            if (flatProfile) return -(x - 2.5f) * 0.95f + 0.15f * Mathf.Sin(z * 0.3f + 1f);   // nearly straight shore, waves arrive parallel
            float xs = x - 1.0f;
            return -(xs * 0.85f + z * 0.18f) + 2f + 1.0f * Mathf.Sin(z * 0.42f + 1f) + 0.5f * Mathf.Sin(z * 0.9f + x * 0.25f);
        }

        static float SS(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }

        static float SandHeight(float x, float z)
        {
            if (islandScene) return IslandSceneHeight(x, z);
            if (flatProfile) return FlatProfileHeight(x, z);
            float s = LandS(x, z);
            float h = s > 0f ? 0.95f * (1f - Mathf.Exp(-s * 0.2f)) : -1.1f * (1f - Mathf.Exp(s * 0.22f));   // gentle beach face for the surf run-up
            float land = Mathf.Clamp01(s * 0.5f);
            h += land * (0.22f * Mathf.Sin(x * 0.4f + 0.4f) * Mathf.Cos(z * 0.33f) + 0.8f * SS(4f, 12f, z) + 0.6f * SS(-8f, -19f, x));
            // rounded sand ridges / sandbars cutting into the shallow water
            float sea = Mathf.Clamp01(-s * 0.6f);
            float k = s + 3.4f + 0.8f * Mathf.Sin(z * 0.3f);
            float bar = Mathf.Exp(-(k * k) / 1.4f) * (0.6f + 0.4f * Mathf.Sin(z * 0.35f + 0.8f));
            h += 0.45f * bar * sea;
            h += (Mathf.PerlinNoise(x * 0.35f + 11.3f, z * 0.35f + 4.7f) - 0.5f) * 0.22f;
            // long diagonal sandbars that break the surface in the shallows (Sandcastle-style flats)
            float zone = SS(-0.3f, -2.2f, s) * (1f - SS(-5.5f, -8f, s));
            float fn = Mathf.PerlinNoise(x * 0.25f + 40f, z * 0.25f + 13f);
            float finger = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(z * 1.05f - x * 0.45f + fn * 3.2f)), 3f);
            finger *= SS(0.25f, 0.6f, Mathf.PerlinNoise(x * 0.18f + 7f, z * 0.18f + 2f));
            h = Mathf.Lerp(h, -0.22f + 0.08f * fn - 0.3f * (1f - finger), finger * zone * 0.85f);
            // Sandcastle-style two-step sea floor: a wide, flat, see-through shallow shelf, then a wavy
            // ledge that drops sharply into deep blue water (where the coral and sea grass live)
            if (s < 0f)
            {
                float ledge = -7.6f - 1.2f * Mathf.Sin(z * 0.33f + 0.6f) - 2.2f * (Mathf.PerlinNoise(z * 0.12f + 3f, x * 0.05f + 8f) - 0.5f);
                float shelf = Mathf.Max(h, -0.42f + 0.06f * (fn - 0.5f));
                float deep = -1.75f + 0.25f * (Mathf.PerlinNoise(x * 0.2f + 21f, z * 0.2f + 5f) - 0.5f);
                h = Mathf.Lerp(shelf, deep, SS(ledge + 0.9f, ledge - 1.9f, s));
            }
            // castle islands out in the water
            foreach (var isl in Islands)
            {
                float dx = x - isl.x, dz = z - isl.y, d = Mathf.Sqrt(dx * dx + dz * dz);
                float ca = d > 1e-4f ? dx / d : 1f, sa = d > 1e-4f ? dz / d : 0f;
                float R = isl.z * (1f + 0.22f * (Mathf.PerlinNoise(ca * 1.3f + isl.x, sa * 1.3f + isl.y) - 0.5f));
                h = Mathf.Max(h, 0.3f - 1.45f * SS(R * 0.72f, R * 1.4f, d));
            }
            return h;
        }

        // x, z, radius of each castle island (first = big castle, second = small one)
        static Vector3[] Islands = new Vector3[0];

        static Vector3 Ground(float x, float z, float yOff) { return new Vector3(x, SandHeight(x, z) + yOff, z); }

        static float ShoreX(float z, float targetH)
        {
            for (float x = TX0; x <= TX1; x += 0.05f)
                if (SandHeight(x, z) <= targetH) return x;
            return TX1;
        }

        // vertex data for the palette-driven sand shader: r = height, g = wet-patch noise, b = warm noise
        static Color SandData(float x, float z, float h)
        {
            return new Color(Mathf.Clamp01((h + 1.5f) / 4f), Mathf.PerlinNoise(x * 0.55f + 3.3f, z * 0.55f + 9.1f), Mathf.PerlinNoise(x * 0.11f + 20f, z * 0.11f + 5f), 1f);
        }
        static bool rawVertexColors;

        static Color SandColor(float x, float z, float h)
        {
            Color dry = Hex("E6A984"), pale = Hex("EBB590"), damp = Hex("CC9870"), wet = Hex("9E7450"), shallow = Hex("D6AE84"), deep = Hex("AE8C66");
            Color c;
            if (h > 0.45f) c = Color.Lerp(dry, pale, Mathf.PerlinNoise(x * 0.18f + 2f, z * 0.18f + 7f));
            else if (h > 0.12f) c = Color.Lerp(damp, dry, (h - 0.12f) / 0.33f);
            else if (h > -0.12f) c = wet;
            else if (h > -0.55f) c = Color.Lerp(wet, shallow, SS(-0.12f, -0.45f, h));
            else c = Color.Lerp(shallow, deep, SS(-0.55f, -1.1f, h));
            // dark wet-sand patches near the waterline
            float patch = Mathf.PerlinNoise(x * 0.55f + 3.3f, z * 0.55f + 9.1f);
            if (h > -0.1f && h < 0.8f) c = Color.Lerp(c, wet, SS(0.58f, 0.72f, patch) * 0.65f * (1f - SS(0.4f, 0.8f, h)));
            float warm = (Mathf.PerlinNoise(x * 0.11f + 20f, z * 0.11f + 5f) - 0.5f) * 0.05f;
            return new Color(c.r * (1f + warm), c.g, c.b * (1f - warm), 1f);
        }

        static Vector3[] GridPoints()
        {
            var g = new Vector3[(NX + 1) * (NZ + 1)];
            float sx = (TX1 - TX0) / NX, sz = (TZ1 - TZ0) / NZ;
            for (int j = 0; j <= NZ; j++)
                for (int i = 0; i <= NX; i++)
                {
                    float x = TX0 + i * sx, z = TZ0 + j * sz;
                    g[j * (NX + 1) + i] = new Vector3(x, SandHeight(x, z), z);
                }
            return g;
        }

        static List<int> GridTris()
        {
            var tris = new List<int>();
            for (int j = 0; j < NZ; j++)
                for (int i = 0; i < NX; i++)
                {
                    int a = j * (NX + 1) + i, b = a + 1, c = a + NX + 1, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d);
                }
            return tris;
        }

        static Mesh BuildSandMesh()
        {
            var g = GridPoints();
            var cols = new Color[g.Length];
            for (int k = 0; k < g.Length; k++) cols[k] = SandData(g[k].x, g[k].z, g[k].y);
            rawVertexColors = true;
            try { return MakeMesh(g, GridTris(), cols, null, null, "SandGround"); }
            finally { rawVertexColors = false; }
        }

        static Mesh BuildWaterMesh()
        {
            var g = GridPoints();
            var uv = new Vector2[g.Length];
            for (int j = 0; j <= NZ; j++)
                for (int i = 0; i <= NX; i++)
                {
                    int idx = j * (NX + 1) + i;
                    bool edge = i == 0 || j == 0 || i == NX || j == NZ;
                    uv[idx] = new Vector2(-g[idx].y, edge ? 0f : 1f);
                    g[idx] = new Vector3(g[idx].x, 0f, g[idx].z);
                }
            return MakeMesh(g, GridTris(), null, uv, null, "Water");
        }

        static List<Vector3> BoundaryPoints()
        {
            var pts = new List<Vector3>();
            float sx = (TX1 - TX0) / NX, sz = (TZ1 - TZ0) / NZ;
            for (int i = 0; i < NX; i++) pts.Add(new Vector3(TX0 + i * sx, 0f, TZ0));
            for (int j = 0; j < NZ; j++) pts.Add(new Vector3(TX1, 0f, TZ0 + j * sz));
            for (int i = NX; i > 0; i--) pts.Add(new Vector3(TX0 + i * sx, 0f, TZ1));
            for (int j = NZ; j > 0; j--) pts.Add(new Vector3(TX0, 0f, TZ0 + j * sz));
            return pts;
        }

        static Mesh BuildSkirt()
        {
            var pts = BoundaryPoints();
            var v = new List<Vector3>(); var t = new List<int>(); var cols = new List<Color>();
            for (int k = 0; k < pts.Count; k++)
            {
                Vector3 a = pts[k], b = pts[(k + 1) % pts.Count];
                int s = v.Count;
                v.Add(Ground(a.x, a.z, 0f)); v.Add(Ground(b.x, b.z, 0f)); v.Add(new Vector3(b.x, BaseY, b.z)); v.Add(new Vector3(a.x, BaseY, a.z));
                cols.Add(Hex("DDB088")); cols.Add(Hex("DDB088")); cols.Add(Hex("C29870")); cols.Add(Hex("C29870"));
                t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s); t.Add(s + 2); t.Add(s + 3);
            }
            return MakeMesh(v, t, cols, null, new Vector3(0f, -1f, 0f), "Skirt");
        }

        static Mesh BuildWaterSides()
        {
            var pts = BoundaryPoints();
            var v = new List<Vector3>(); var t = new List<int>(); var uvs = new List<Vector2>();
            for (int k = 0; k < pts.Count; k++)
            {
                Vector3 a = pts[k], b = pts[(k + 1) % pts.Count];
                float ha = SandHeight(a.x, a.z), hb = SandHeight(b.x, b.z);
                if (ha >= 0f && hb >= 0f) continue;
                int s = v.Count;
                v.Add(new Vector3(a.x, 0f, a.z)); v.Add(new Vector3(b.x, 0f, b.z));
                v.Add(new Vector3(b.x, Mathf.Min(hb, 0f), b.z)); v.Add(new Vector3(a.x, Mathf.Min(ha, 0f), a.z));
                for (int q = 0; q < 4; q++) uvs.Add(new Vector2(3f, 0f));
                t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s); t.Add(s + 2); t.Add(s + 3);
            }
            return MakeMesh(v, t, null, uvs, new Vector3(0f, -1f, 0f), "WaterSides");
        }

        // ================================================================ placement
        static bool Free(float x, float z, float r)
        {
            foreach (var p in placed) { float dx = p.x - x, dz = p.y - z; if (dx * dx + dz * dz < (p.z + r) * (p.z + r)) return false; }
            return true;
        }
        static void Reserve(float x, float z, float r) { placed.Add(new Vector4(x, z, r, 0f)); }
        static float Rnd(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

        static bool FindSpot(float zMin, float zMax, float hMin, float hMax, float radius, out Vector3 pos)
        {
            for (int attempt = 0; attempt < 80; attempt++)
            {
                float z = Rnd(zMin, zMax);
                float x = ShoreX(z, Rnd(hMin, hMax)) + Rnd(-0.3f, 0.3f);
                if (x <= TX0 + radius + 0.3f || x >= TX1 - radius - 0.3f) continue;
                if (z <= TZ0 + radius + 0.3f || z >= TZ1 - radius - 0.3f) continue;
                float h = SandHeight(x, z);
                if (h < hMin - 0.25f || h > hMax + 0.25f) continue;
                if (!Free(x, z, radius)) continue;
                Reserve(x, z, radius);
                pos = Ground(x, z, 0f);
                return true;
            }
            pos = Vector3.zero;
            return false;
        }

        static bool FindSpotRect(float x0, float x1, float z0, float z1, float minH, float radius, out Vector3 pos)
        {
            for (int attempt = 0; attempt < 80; attempt++)
            {
                float x = Rnd(x0, x1), z = Rnd(z0, z1);
                if (SandHeight(x, z) < minH) continue;
                if (!Free(x, z, radius)) continue;
                Reserve(x, z, radius);
                pos = Ground(x, z, 0f);
                return true;
            }
            pos = Vector3.zero;
            return false;
        }

        // ================================================================ props
        static void BuildProps()
        {
            propsRoot = new GameObject("Props").transform;
            underRoot = new GameObject("Underwater").transform;
            shadowRoot = new GameObject("Contact Shadows").transform;
            var lightsRoot = new GameObject("Night Lights").transform;
            Transform props = propsRoot, under = underRoot;
            Vector3 p;

            // Hero pieces
            float zc = -4.5f, xc = ShoreX(zc, 0.05f) - 8.5f;
            Reserve(xc, zc, 2.3f);
            BuildSandcastle(props, Ground(xc, zc, -0.06f));
            ContactShadow(Ground(xc, zc, 0f), 2.3f, 0.6f);

            float zm = -8.6f, xm = ShoreX(zm, 0.05f) - 11.5f;
            Reserve(xm, zm, 1.5f);
            BuildSandMound(props, Ground(xm, zm, -0.2f));
            ContactShadow(Ground(xm, zm, 0f), 1.6f, 0.5f);

            float zb = -6.4f, xb = ShoreX(zb, 0.05f) - 3.2f;
            Reserve(xb, zb, 0.8f);
            BuildBucket(props, Ground(xb, zb, -0.04f));
            ContactShadow(Ground(xb, zb, 0f), 0.8f, 0.55f);

            float zs = -1.4f, xs = ShoreX(zs, 0.05f) - 3.5f;
            Reserve(xs, zs, 1.0f);
            BuildSpade(props, Ground(xs, zs, 0.06f));

            float zg = 3.0f, xg = ShoreX(zg, 0.05f) - 7.0f;
            Reserve(xg, zg, 0.8f);
            BuildSign(props, Ground(xg, zg, -0.1f));
            ContactShadow(Ground(xg, zg, 0f), 0.45f, 0.5f);

            Reserve(TX0 + 3f, 6.4f, 1.0f);
            PlacePalm(props, Ground(TX0 + 3f, 6.4f, 0f), 2, 1f);
            ContactShadow(Ground(TX0 + 3f, 6.4f, 0f), 0.7f, 0.5f);

            Reserve(TX0 + 9.5f, TZ1 - 3.6f, 1.8f);
            BuildHut(props, lightsRoot, Ground(TX0 + 9.5f, TZ1 - 3.6f, -0.05f));
            ContactShadow(Ground(TX0 + 9.5f, TZ1 - 3.6f, 0f), 2.0f, 0.55f);

            // Sand-castle islands (sculpted like Sandcastle's height-map castles)
            foreach (var isl in Islands) Reserve(isl.x, isl.y, isl.z * 1.45f);
            for (int k = 0; k < Islands.Length; k++) BuildCastleIsland(props, under, lightsRoot, Islands[k], k == 0);

            // Wooden pier into the water
            BuildPier(props, lightsRoot, -8.7f);

            // Sandstone formations along the back edge (large, rounded, stacked)
            float xEnd = ShoreX(TZ1 - 1.4f, 0.0f) + 0.8f;
            for (float x = TX0 + 1.2f; x < xEnd; x += Rnd(1.8f, 2.6f))
            {
                float z = Rnd(TZ1 - 1.8f, TZ1 - 0.9f);
                float size = Rnd(1.8f, 3.2f);
                Reserve(x, z, size * 0.6f);
                Boulder(props, Ground(x, z, -size * 0.3f), size, SandstoneHex(), true);
                if (rng.NextDouble() < 0.6)
                {
                    float s2 = size * Rnd(0.45f, 0.7f);
                    float x2 = x + Rnd(-0.9f, 0.9f), z2 = z - size * 0.7f;
                    Reserve(x2, z2, s2 * 0.6f);
                    Boulder(props, Ground(x2, z2, -s2 * 0.25f), s2, SandstoneHex(), true);
                }
                if (rng.NextDouble() < 0.4)
                    Boulder(props, Ground(x + Rnd(-0.4f, 0.4f), z + 0.2f, size * 0.35f), size * Rnd(0.45f, 0.6f), SandstoneHex(), false);
            }
            Boulder(props, Ground(TX0 + 1.3f, 1.6f, -0.6f), 2.6f, "7C665A", true); Reserve(TX0 + 1.3f, 1.6f, 1.6f);
            Boulder(props, Ground(TX0 + 1.4f, -1.0f, -0.4f), 1.8f, "9A8474", true); Reserve(TX0 + 1.4f, -1.0f, 1.1f);

            // Rock families on the beach: one big rock, a few mediums leaning on it, pebbles fading out around them
            for (int i = 0; i < 2; i++)
                if (FindSpotRect(TX0 + 9f, 2.5f, TZ0 + 1.5f, TZ1 - 3f, 0.35f, 2.2f, out p)) RockFamily(props, p, false);

            // Rocks standing in the shallow water (get foam rings + ripples)
            for (int i = 0; i < 5; i++)
                if (FindSpot(TZ0 + 1.5f, TZ1 - 2.5f, -0.95f, -0.4f, 1.1f, out p)) { WaterRock(props, p, Rnd(1.3f, 1.9f), i % 2 == 0 ? "5E5A56" : "6E5E52"); RockFamily(underRoot, p, true); }

            BeachEcology(props);
            // palms: a few along the forest edge and the back of the beach, in loose pairs
            for (int c = 0; c < 60; c++)
            {
                float cx = Rnd(TX0 + 4f, 0f), cz = Rnd(TZ0 + 1.5f, TZ1 - 2.6f);
                if (SandHeight(cx, cz) < 0.5f) continue;
                float f = Forestness(cx, cz);
                if (rng.NextDouble() > Bell(f, 0.12f, 0.1f) * 0.35f + (cz > 5f ? 0.04f : 0f)) continue;
                int n = rng.NextDouble() < 0.4 ? 2 : 1;
                for (int k = 0; k < n; k++)
                {
                    float tx = cx + Rnd(-0.8f, 0.8f), tz = cz + Rnd(-0.8f, 0.8f);
                    if (!Free(tx, tz, 0.5f)) continue;
                    Reserve(tx, tz, 0.5f);
                    PlacePalm(props, Ground(tx, tz, 0f), rng.Next(4), Rnd(0.85f, 1.1f));
                }
            }

            // Lanterns + torches (lit at dusk / night)
            for (int i = 0; i < 4; i++)
                if (FindSpot(TZ0 + 1.5f, TZ1 - 3f, 0.4f, 0.65f, 0.5f, out p)) Lantern(props, lightsRoot, p);
            for (int i = 0; i < 4; i++)
                if (FindSpot(TZ0 + 1.5f, TZ1 - 3f, 0.6f, 0.85f, 0.6f, out p)) Torch(props, lightsRoot, p);

            // Shoreline scatter (dense)
            for (int i = 0; i < 16; i++) if (FindSpot(TZ0 + 0.8f, TZ1 - 2.5f, 0.0f, 0.4f, 0.28f, out p)) Shell(props, p);
            string[] starHex = { "F2A25C", "F28AA8", "FF8A6E", "F6B26B", "E97C9C" };
            for (int i = 0; i < 4; i++) if (FindSpot(TZ0 + 1f, TZ1 - 3f, -0.05f, 0.2f, 0.45f, out p)) Starfish(props, p, starHex[rng.Next(starHex.Length)]);
            for (int i = 0; i < 2; i++) if (FindSpot(TZ0 + 1f, TZ1 - 3f, -0.5f, -0.2f, 0.45f, out p)) Starfish(under, p, starHex[rng.Next(starHex.Length)]);
            for (int i = 0; i < 4; i++) if (FindSpot(TZ0 + 1.5f, TZ1 - 3f, 0.2f, 0.5f, 1.0f, out p)) Driftwood(props, p);
            string[] pebbleHex = { "CFC2DE", "B9D8C6", "D8CCBE", "F3C9AE", "B7AFA6", "E8D6B8", "A6B7CB", "8F8A86" };
            for (int i = 0; i < 34; i++)
                if (FindSpot(TZ0 + 0.8f, TZ1 - 2.2f, -0.35f, 0.7f, 0.22f, out p))
                    Pebble(props, p, Rnd(0.1f, 0.3f), pebbleHex[rng.Next(pebbleHex.Length)]);
            for (int i = 0; i < 2; i++) if (FindSpot(TZ0 + 2f, TZ1 - 3f, -0.9f, -0.5f, 0.6f, out p)) Duck(props, new Vector3(p.x, 0.04f, p.z));
            string[] grit = { "5A4A3E", "6E5E50", "4A4440", "7A6A5A", "3F3833" };
            // pebble drifts hugging the waterline, gated by noise so they come in streaks
            for (int i = 0; i < 300; i++)
            {
                float gz = Rnd(TZ0 + 0.5f, TZ1 - 0.5f);
                if (Mathf.PerlinNoise(gz * 0.35f + curSeed * 0.001f, 3.7f) < 0.5f) continue;
                float gx = ShoreX(gz, Rnd(-0.25f, 0.4f)) + Rnd(-0.25f, 0.25f);
                if (gx < TX0 + 0.4f || gx > TX1 - 0.4f) continue;
                Pebble(props, Ground(gx, gz, 0f), Rnd(0.04f, 0.12f), grit[rng.Next(grit.Length)]);
            }
            // light background grit everywhere
            for (int i = 0; i < 140; i++)
            {
                float gx = Rnd(TX0 + 0.4f, TX1 - 0.4f), gz = Rnd(TZ0 + 0.4f, TZ1 - 0.4f);
                if (SandHeight(gx, gz) < -1.2f) continue;
                Pebble(rng.NextDouble() < 0.5 ? props : under, Ground(gx, gz, 0f), Rnd(0.05f, 0.13f), grit[rng.Next(grit.Length)]);
            }

            // Under the shallow water: seaweed, coral, dark rocks
            for (int i = 0; i < 24; i++) if (FindSpot(TZ0 + 1f, TZ1 - 1f, -1.05f, -0.35f, 0.4f, out p)) Seaweed(under, p);
            // dense sea-grass meadow covering the shallow seafloor, in drifting patches
            for (int i = 0; i < 1400; i++)
            {
                float gx = Rnd(TX0 + 0.6f, TX1 - 0.6f), gz = Rnd(TZ0 + 0.6f, TZ1 - 0.6f);
                float gh = SandHeight(gx, gz);
                if (gh > -0.4f || !Free(gx, gz, 0.3f)) continue;
                if (Mathf.PerlinNoise(gx * 0.22f + 31f + curSeed * 0.0013f, gz * 0.22f + 17f) < 0.5f) continue;
                if (gh > -0.5f && rng.NextDouble() < 0.7) continue;   // thins out toward the shallows
                SeaGrass(under, Ground(gx, gz, 0f));
            }
            string[] coralHex = { "F28C5A", "F29BB5", "FF7F6E", "F6B26B", "C98BE0" };
            for (int i = 0; i < 8; i++) if (FindSpot(TZ0 + 1f, TZ1 - 1f, -1.05f, -0.3f, 0.4f, out p)) Coral(under, p, coralHex[rng.Next(coralHex.Length)]);
            for (int i = 0; i < 10; i++) if (FindSpot(TZ0 + 1f, TZ1 - 1f, -1.1f, -0.45f, 0.5f, out p)) Boulder(under, p + Vector3.down * 0.15f, Rnd(0.5f, 1.0f), rng.NextDouble() < 0.5 ? "4F5856" : "68625B", false);
        }


        // ================================================================ sculpted castle islands
        static float AngNoise(float ca, float sa, float k, float seed) { return Mathf.PerlinNoise(ca * k + seed * 3.7f, sa * k + seed * 1.9f + 11f) - 0.5f; }
        static float Drip(float ca, float sa, float seed) { return AngNoise(ca, sa, 3f, seed) * 0.12f + AngNoise(ca, sa, 9f, seed + 2f) * 0.07f + AngNoise(ca, sa, 23f, seed + 5f) * 0.035f; }
        static float SMax(float a, float b, float k) { return -SMin(-a, -b, k); }
        static float Stepped(float h, float step) { float f = h / step, fl = Mathf.Floor(f); return (fl + SS(0.72f, 1f, f - fl)) * step; }

        // round tower: melted drippy outline, flared base, hollow crenellated top
        static float TowerH(float x, float z, float px, float pz, float R, float H, int cren, float seed)
        {
            float dx = x - px, dz = z - pz, d = Mathf.Sqrt(dx * dx + dz * dz);
            float ca = d > 1e-4f ? dx / d : 1f, sa = d > 1e-4f ? dz / d : 0f;
            float Rr = R * (1f + Drip(ca, sa, seed) * 1.4f);
            float body = H * SS(Rr + 0.05f, Rr - 0.03f, d);
            float skirt = H * 0.28f * SS(Rr * 1.45f, Rr, d);
            float a = Mathf.Atan2(sa, ca);
            float inside = SS(Rr, Rr * 0.88f, d);
            float crenel = 0.2f * R * SS(-0.3f, 0.3f, Mathf.Sin(a * cren + seed)) * SS(Rr * 0.55f, Rr * 0.72f, d);
            float hollow = -0.14f * R * SS(Rr * 0.62f, Rr * 0.45f, d);
            return Mathf.Max(body, skirt) + (crenel + hollow) * inside;
        }

        static float AngDist(float a, float b) { float d = Mathf.Repeat(a - b + Mathf.PI, 2f * Mathf.PI) - Mathf.PI; return Mathf.Abs(d); }

        // ring wall with crenellations and one gate opening
        static float WallH(float r, float ca, float sa, float Rw, float w, float H, int cren, float seed, float gateA)
        {
            float a = Mathf.Atan2(sa, ca);
            float t = Mathf.Abs(r - Rw);
            float ww = w * (1f + Drip(ca, sa, seed) * 1.8f);
            float g = SS(0.34f, 0.18f, AngDist(a, gateA));
            float body = H * SS(ww + 0.05f, ww - 0.02f, t) * (1f - g * 0.82f);
            float skirt = H * 0.3f * SS(ww * 2.4f, ww, t);
            float cr = 0.15f * SS(-0.3f, 0.3f, Mathf.Sin(a * cren + seed)) * SS(ww, ww * 0.45f, t) * (1f - g);
            return Mathf.Max(body, skirt) + cr;
        }

        static void PolarAt(float x, float z, out float r, out float ca, out float sa)
        {
            r = Mathf.Sqrt(x * x + z * z); ca = r > 1e-4f ? x / r : 1f; sa = r > 1e-4f ? z / r : 0f;
        }

        static readonly Vector4[] BigTowers = BigTowerList();
        static Vector4[] BigTowerList()
        {
            var l = new List<Vector4>();
            for (int k = 0; k < 6; k++) { float a = (k * 60f + 15f) * Mathf.Deg2Rad; l.Add(new Vector4(Mathf.Cos(a) * 3.05f, Mathf.Sin(a) * 3.05f, 0.5f, 1.55f)); }
            foreach (float deg in new[] { 40f, 160f, 280f }) { float a = deg * Mathf.Deg2Rad; l.Add(new Vector4(Mathf.Cos(a) * 1.75f, Mathf.Sin(a) * 1.75f, 0.42f, 2.6f)); }
            l.Add(new Vector4(-0.95f, -0.85f, 0.55f, 2.25f));
            l.Add(new Vector4(0.95f, -1.0f, 0.4f, 1.95f));
            l.Add(new Vector4(0.1f, 0.15f, 0.32f, 4.55f)); // spire crown
            return l.ToArray();
        }
        static readonly Vector4[] SmallTowers = { new Vector4(0.2f, 0.1f, 0.5f, 1.5f), new Vector4(-0.65f, -0.45f, 0.32f, 0.95f) };

        static float BigCastleH(float x, float z)
        {
            float r, ca, sa; PolarAt(x, z, out r, out ca, out sa);
            float h = 0.22f * SS(3.95f, 3.55f, r * (1f + Drip(ca, sa, 9f) * 0.4f));
            h = Mathf.Max(h, 0.5f * SS(2.75f, 2.55f, r * (1f + Drip(ca, sa, 3f) * 0.3f)));
            h = SMax(h, WallH(r, ca, sa, 3.05f, 0.2f, 0.95f, 34, 1f, -1.75f), 0.08f);
            h = SMax(h, 1.4f * SS(1.86f, 1.62f, r), 0.08f);
            h = SMax(h, WallH(r, ca, sa, 1.75f, 0.22f, 1.95f, 22, 2f, -0.9f), 0.08f);
            for (int i = 0; i < BigTowers.Length - 1; i++)
            {
                var tw = BigTowers[i];
                h = SMax(h, TowerH(x, z, tw.x, tw.y, tw.z, tw.w, 7, i * 1.7f + 4f), 0.1f);
            }
            // terraced central spire
            float sx = x - 0.1f, sz = z - 0.15f, sd = Mathf.Sqrt(sx * sx + sz * sz);
            float sca = sd > 1e-4f ? sx / sd : 1f, ssa = sd > 1e-4f ? sz / sd : 0f;
            float sp = 4.3f * Mathf.Pow(Mathf.Clamp01(1f - sd / (1.3f * (1f + Drip(sca, ssa, 5f) * 1.2f))), 0.75f);
            h = SMax(h, Stepped(sp, 0.55f), 0.08f);
            var crown = BigTowers[BigTowers.Length - 1];
            h = SMax(h, TowerH(x, z, crown.x, crown.y, crown.z, crown.w, 6, 31f), 0.06f);
            return h;
        }

        static float SmallCastleH(float x, float z)
        {
            float r, ca, sa; PolarAt(x, z, out r, out ca, out sa);
            float h = 0.2f * SS(2.15f, 1.8f, r * (1f + Drip(ca, sa, 12f) * 0.4f));
            h = SMax(h, 0.45f * Mathf.Pow(Mathf.Clamp01(1f - r / 1.7f), 0.6f), 0.08f);
            h = SMax(h, WallH(r, ca, sa, 1.35f, 0.15f, 0.6f, 16, 7f, -2.2f), 0.06f);
            for (int i = 0; i < SmallTowers.Length; i++)
            {
                var tw = SmallTowers[i];
                h = SMax(h, TowerH(x, z, tw.x, tw.y, tw.z, tw.w, 6, 40f + i), 0.08f);
            }
            return h;
        }

        static Mesh BuildCastleMesh(System.Func<float, float, float> H, float half, int N, string name)
        {
            var v = new List<Vector3>(); var col = new List<Color>(); var t = new List<int>();
            float step = half * 2f / N;
            float film = H(-half, -half);   // the smooth-max blends leave a thin film everywhere: measure it at a corner and remove it
            Color wet = Hex("B08460"), side = Hex("D49C72"), dry = Hex("E2AC80"), top = Hex("E8B68A");
            for (int j = 0; j <= N; j++)
                for (int i = 0; i <= N; i++)
                {
                    float x = -half + i * step, z = -half + j * step;
                    float h = H(x, z) - film - 0.02f;
                    float r = Mathf.Sqrt(x * x + z * z);
                    float y = h > 0.01f ? h : -0.6f;
                    v.Add(new Vector3(x, y, z));
                    float gx = (H(x + step, z) - H(x - step, z)) / (2f * step), gz = (H(x, z + step) - H(x, z - step)) / (2f * step);
                    float slope = Mathf.Sqrt(gx * gx + gz * gz);
                    Color c = Color.Lerp(wet, dry, SS(0f, 0.4f, h));
                    c = Color.Lerp(c, top, SS(1.2f, 0.3f, slope) * SS(0.3f, 1.2f, h) * 0.6f);
                    if (slope > 1.2f)
                    {
                        // vertical drip streaks on steep walls
                        float ca = r > 1e-4f ? x / r : 1f, sa = r > 1e-4f ? z / r : 0f;
                        float streak = 0.9f + 0.1f * Mathf.PerlinNoise(x * 9f + ca * 4f, z * 9f + sa * 4f + h * 0.6f);
                        c = Color.Lerp(c, side * streak, SS(1.2f, 3f, slope) * 0.7f);
                    }
                    col.Add(c);
                }
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    int a = j * (N + 1) + i, b = a + 1, c = a + N + 1, d = c + 1;
                    t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d);
                }
            return MakeMesh(v, t, col, null, null, name);
        }

        static void BuildCastleIsland(Transform parent, Transform under, Transform lightsRoot, Vector3 isl, bool big)
        {
            var root = new GameObject(big ? "Castle Island" : "Small Castle Island").transform;
            root.SetParent(parent, false);
            float baseY = SandHeight(isl.x, isl.y) - 0.05f;
            System.Func<float, float, float> H = big ? (System.Func<float, float, float>)BigCastleH : SmallCastleH;
            float half = big ? 4.2f : 2.4f;
            int N = big ? 150 : 90;
            Mesh m = SaveMesh(BuildCastleMesh(H, half, N, big ? "CastleIslandBig" : "CastleIslandSmall"), big ? "V4_CastleIslandBig" : "V4_CastleIslandSmall");
            Part("Sculpted Castle", root, m, Mat("FFFFFF", "sandprop"), new Vector3(isl.x, baseY, isl.y), Vector3.zero, Vector3.one);
            float film0 = H(-half, -half);
            System.Func<float, float, Vector3> At = (lx, lz) => new Vector3(isl.x + lx, baseY + H(lx, lz) - film0 - 0.02f, isl.y + lz);

            // flags on tower tops
            string[] flagHex = { "8E3FA8", "E8743A", "E8C23A", "3FA86B", "D9475A", "4A6FD0" };
            Material stick = Mat("CDBB9A", "wood");
            var towers = big ? BigTowers : SmallTowers;
            for (int i = 0; i < towers.Length; i++)
            {
                if (big && i >= 6 && i < 9 && i % 2 == 1) continue;
                var tw = towers[i];
                Vector3 tp = new Vector3(isl.x + tw.x, baseY + tw.w + 0.05f, isl.y + tw.y);
                var g = Group("Flag", root, tp, Rnd(0f, 360f));
                Part("Flag Stick", g, CachedMesh("Pole", () => MeshCyl(8, 0.025f, 0.02f, 1f, true)), stick, Vector3.zero, Vector3.zero, new Vector3(1f, 0.75f, 1f));
                Part("Flag", g, CachedMesh("FlagCloth", () => MeshFlag(0.4f, 0.26f)), Mat(flagHex[i % flagHex.Length], "foliage"), new Vector3(0.02f, 0.62f, 0f), Vector3.zero, Vector3.one);
            }

            // torches ringing the island
            int nt = big ? 6 : 2;
            float tr = big ? 3.62f : 1.9f;
            for (int k = 0; k < nt; k++)
            {
                float a = (k * 360f / nt + (big ? 45f : 120f)) * Mathf.Deg2Rad;
                Torch(root, lightsRoot, At(Mathf.Cos(a) * tr, Mathf.Sin(a) * tr) + Vector3.down * 0.02f);
            }

            // sea-glass pebbles along the path and terraces
            string[] glass = { "3FA68A", "2E7FA8", "5BBF9A", "1F5F8F", "8ED1B8", "2F8C5E" };
            Mesh gm = CachedMesh("SeaGlass", () => MeshIco(1, 17, 0.12f));
            int ng = big ? 46 : 14;
            for (int k = 0; k < ng; k++)
            {
                float a = Rnd(0f, Mathf.PI * 2f);
                float rr = big ? (rng.NextDouble() < 0.6 ? Rnd(3.35f, 3.85f) : Rnd(2.1f, 2.55f)) : Rnd(1.55f, 2.0f);
                Part("Sea Glass", root, gm, Mat(glass[rng.Next(glass.Length)], "plastic"), At(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr) + Vector3.up * 0.01f, new Vector3(0f, Rnd(0f, 360f), 0f), new Vector3(0.11f, 0.035f, 0.08f) * Rnd(0.8f, 1.3f));
            }

            // a few plants in the courtyard
            int np = big ? 7 : 2;
            for (int k = 0; k < np; k++)
            {
                float a = Rnd(0f, Mathf.PI * 2f);
                float rr = big ? Rnd(2.15f, 2.5f) : Rnd(1.5f, 1.9f);
                if (rng.NextDouble() < 0.6) GreenBush(root, At(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr), Rnd(0.35f, 0.55f));
                else SageBush(root, At(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr), Rnd(0.35f, 0.55f));
            }

            // coral reef and sea grass around the island
            string[] coralHex = { "F28C5A", "E86A4A", "FF7F6E", "F6B26B", "D9604A" };
            int nc = big ? 46 : 18;
            for (int k = 0; k < nc; k++)
            {
                float a = Rnd(0f, Mathf.PI * 2f), d = isl.z * Rnd(1.3f, 2.4f);
                float cx = isl.x + Mathf.Cos(a) * d, cz = isl.y + Mathf.Sin(a) * d;
                if (cx > TX1 - 0.6f || cz < TZ0 + 0.6f || cz > TZ1 - 0.6f) continue;
                float gh = SandHeight(cx, cz);
                if (gh > -0.45f) continue;
                if (rng.NextDouble() < 0.7) Coral(under, Ground(cx, cz, 0f), coralHex[rng.Next(coralHex.Length)]);
                else SeaGrass(under, Ground(cx, cz, 0f));
            }
        }


        // ================================================================ Cozy Island scene (separate diorama)
        const float IX = 2.0f, IZ = 0.3f, IRX = 7.0f, IRZ = 5.0f;

        // normalised island distance (1 = waterline-ish), with an organic outline
        static float IslandE(float x, float z, out float ca, out float sa)
        {
            float dx = (x - IX) / IRX, dz = (z - IZ) / IRZ;
            float e = Mathf.Sqrt(dx * dx + dz * dz);
            ca = e > 1e-4f ? dx / e : 1f; sa = e > 1e-4f ? dz / e : 0f;
            e *= 1f + 0.26f * (Mathf.PerlinNoise(ca * 1.4f + 5f, sa * 1.4f + 2f) - 0.5f) + 0.09f * (Mathf.PerlinNoise(ca * 4f + 1f, sa * 4f + 7f) - 0.5f);
            return e;
        }
        static float PlateauE(float e, float ca, float sa) { return e * (1f + 0.12f * (Mathf.PerlinNoise(ca * 6f + 11f, sa * 6f + 4f) - 0.5f)); }

        static float IslandSceneHeight(float x, float z)
        {
            // shallow seafloor with gentle rolls
            float h = -0.62f + 0.3f * (Mathf.PerlinNoise(x * 0.12f + 3f, z * 0.12f + 8f) - 0.5f) + 0.16f * (Mathf.PerlinNoise(x * 0.5f + 3f, z * 0.5f + 9f) - 0.5f);
            float ca, sa;
            float e = IslandE(x, z, out ca, out sa);
            float isl = Mathf.Lerp(0.28f, h, SS(0.78f, 1.3f, e));
            isl += 0.2f * SS(0.735f, 0.705f, PlateauE(e, ca, sa));            // raised dry area with a crisp edge
            isl += 0.05f * (Mathf.PerlinNoise(x * 0.6f, z * 0.6f) - 0.5f) * (1f - SS(0.7f, 1.1f, e));
            return Mathf.Max(h, isl);
        }

        static readonly Vector4[] IslandTowers = {
            new Vector4(-1.9f, 1.0f, 0.62f, 1.7f), new Vector4(1.9f, 1.2f, 0.58f, 1.6f), new Vector4(-1.7f, -1.3f, 0.58f, 1.5f),
            new Vector4(1.8f, -1.35f, 0.62f, 1.65f), new Vector4(0.1f, 0.05f, 0.72f, 2.25f), new Vector4(-0.2f, 2.3f, 0.42f, 1.15f) };

        static float SegWallH(float x, float z, Vector2 a, Vector2 b, float w, float H, float seed)
        {
            Vector2 p = new Vector2(x, z), ab = b - a;
            float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            Vector2 c = a + ab * u;
            float t = Vector2.Distance(p, c);
            float ww = w * (1f + 0.6f * (Mathf.PerlinNoise(u * 6f + seed, seed * 0.7f) - 0.5f));
            float body = H * SS(ww + 0.05f, ww - 0.02f, t);
            float skirt = H * 0.3f * SS(ww * 2.4f, ww, t);
            float cr = 0.13f * SS(-0.3f, 0.3f, Mathf.Sin(u * ab.magnitude * 9f + seed)) * SS(ww, ww * 0.45f, t);
            return Mathf.Max(body, skirt) + cr;
        }

        // bucket-moulded towers (stepped ledge) joined by drippy walls
        static float IslandCastleH(float x, float z)
        {
            float h = 0f;
            var T = IslandTowers;
            int[,] walls = { { 0, 1 }, { 1, 3 }, { 3, 2 }, { 2, 0 }, { 4, 3 }, { 0, 5 } };
            for (int k = 0; k < walls.GetLength(0); k++)
            {
                var a = T[walls[k, 0]]; var b = T[walls[k, 1]];
                h = SMax(h, SegWallH(x, z, new Vector2(a.x, a.y), new Vector2(b.x, b.y), 0.17f, 0.72f, k * 2.3f + 1f), 0.08f);
            }
            for (int i = 0; i < T.Length; i++)
            {
                var tw = T[i];
                float dx = x - tw.x, dz = z - tw.y, d = Mathf.Sqrt(dx * dx + dz * dz);
                float ledge = tw.w * 0.5f * SS(tw.z * 1.22f + 0.04f, tw.z * 1.22f - 0.03f, d);   // bucket rim step
                h = SMax(h, Mathf.Max(ledge, TowerH(x, z, tw.x, tw.y, tw.z, tw.w, 8, i * 2.1f + 3f)), 0.08f);
            }
            return h;
        }

        static void BuildIslandProps()
        {
            propsRoot = new GameObject("Props").transform;
            underRoot = new GameObject("Underwater").transform;
            shadowRoot = new GameObject("Contact Shadows").transform;
            var lightsRoot = new GameObject("Night Lights").transform;
            Transform props = propsRoot, under = underRoot;

            // sculpted castle on the dry plateau
            float baseY = SandHeight(IX, IZ) - 0.04f;
            Mesh cm = SaveMesh(BuildCastleMesh(IslandCastleH, 3.2f, 130, "IslandCastle"), "V5_IslandCastle");
            Part("Sculpted Castle", props, cm, Mat("FFFFFF", "sandprop"), new Vector3(IX, baseY, IZ), Vector3.zero, Vector3.one);
            Reserve(IX, IZ, 3.3f);
            var keep = IslandTowers[4];
            var fg = Group("Flag", props, new Vector3(IX + keep.x, baseY + keep.w + 0.05f, IZ + keep.y), 200f);
            Part("Flag Stick", fg, CachedMesh("Pole", () => MeshCyl(8, 0.025f, 0.02f, 1f, true)), Mat("CDBB9A", "wood"), Vector3.zero, Vector3.zero, new Vector3(1f, 0.8f, 1f));
            Part("Flag", fg, CachedMesh("FlagCloth", () => MeshFlag(0.4f, 0.26f)), Mat("D23A3A", "foliage"), new Vector3(0.02f, 0.66f, 0f), Vector3.zero, Vector3.one * 1.2f);

            // dotted pebble line tracing the edge of the dry plateau
            string[] grit = { "5A4A3E", "6E5E50", "4A4440", "3F3833" };
            for (int k = 0; k < 220; k++)
            {
                float ang = k / 220f * Mathf.PI * 2f + Rnd(-0.008f, 0.008f);
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                for (float r = 0.3f; r < 1.2f; r += 0.004f)
                {
                    float x = IX + dir.x * IRX * r, z = IZ + dir.y * IRZ * r, ca, sa;
                    float e = IslandE(x, z, out ca, out sa);
                    if (PlateauE(e, ca, sa) >= 0.725f) { Pebble(props, Ground(x, z, 0f), Rnd(0.05f, 0.08f), grit[rng.Next(grit.Length)]); break; }
                }
            }
            for (int i = 0; i < 260; i++)
            {
                float gx = Rnd(TX0 + 0.4f, TX1 - 0.4f), gz = Rnd(TZ0 + 0.4f, TZ1 - 0.4f);
                if (SandHeight(gx, gz) < 0.1f && rng.NextDouble() < 0.6) continue;
                Pebble(props, Ground(gx, gz, 0f), Rnd(0.04f, 0.1f), grit[rng.Next(grit.Length)]);
            }

            // shells + a starfish on the wet beach ring
            for (int i = 0; i < 40; i++)
            {
                float gx = Rnd(IX - IRX, IX + IRX), gz = Rnd(IZ - IRZ, IZ + IRZ), ca, sa;
                float e = IslandE(gx, gz, out ca, out sa);
                if (e < 0.75f || e > 0.95f) continue;
                if (rng.NextDouble() < 0.8) Shell(props, Ground(gx, gz, 0f)); else Starfish(props, Ground(gx, gz, 0f), "E9745A");
            }

            // a few rocks in the water (foam rings), a floating bottle and shells, a duck
            string[] rockHex = { "5E5A56", "6E5E52", "746A62" };
            for (int i = 0; i < 4; i++)
            {
                float gx = Rnd(TX0 + 2f, TX1 - 2f), gz = Rnd(TZ0 + 2f, TZ1 - 2f), ca, sa;
                if (IslandE(gx, gz, out ca, out sa) < 1.6f || !Free(gx, gz, 1.2f)) { i--; if (rng.NextDouble() < 0.02) break; continue; }
                Reserve(gx, gz, 1.2f);
                WaterRock(props, Ground(gx, gz, 0f), Rnd(1.1f, 1.7f), rockHex[rng.Next(rockHex.Length)]);
            }
            Bottle(props, new Vector3(IX - 8.2f, 0.03f, IZ + 1.4f), 70f);
            Part("Floating Shell", props, CachedMesh("Shell", () => MeshShell()), Mat("F7E6D8", "shell"), new Vector3(IX - 9.3f, 0.02f, IZ - 0.6f), new Vector3(0f, 40f, 0f), Vector3.one * 1.3f);
            Duck(props, new Vector3(IX + 8.6f, 0.04f, IZ - 3.8f));

            // coral clusters and sea-grass patches over the whole shallow seafloor
            string[] coralHex = { "F07A58", "F59478", "E8684C", "F6A486", "E25A44" };
            for (int i = 0; i < 1600; i++)
            {
                float gx = Rnd(TX0 + 0.5f, TX1 - 0.5f), gz = Rnd(TZ0 + 0.5f, TZ1 - 0.5f), ca, sa;
                float gh = SandHeight(gx, gz);
                float e = IslandE(gx, gz, out ca, out sa);
                if (gh > -0.45f || e < 1.22f || !Free(gx, gz, 0.28f)) continue;
                float patch = Mathf.PerlinNoise(gx * 0.2f + 31f, gz * 0.2f + 17f);
                float coralZone = SS(1.25f, 1.5f, e) * (1f - SS(2.2f, 2.8f, e));   // coral rings the island, grass beyond
                if (rng.NextDouble() < coralZone * 0.75)
                {
                    if (rng.NextDouble() < 0.55) BranchCoral(under, Ground(gx, gz, 0f), coralHex[rng.Next(coralHex.Length)]);
                    else if (patch > 0.45f) SeaGrassTuft(under, Ground(gx, gz, 0f));
                }
                else if (patch > 0.5f && rng.NextDouble() < 0.7) SeaGrassTuft(under, Ground(gx, gz, 0f));
                else if (patch > 0.4f && rng.NextDouble() < 0.03) BranchCoral(under, Ground(gx, gz, 0f), coralHex[rng.Next(coralHex.Length)]);
            }
        }

        // spiky tuft of thin dark sea-grass blades (no blobby leaf clumps)
        static Mesh MeshSeaGrassTuft(int count, int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            Color baseC = Hex("0E3418"), midC = Hex("245C2A"), tipC = Hex("3E7A34");
            for (int i = 0; i < count; i++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f, rr = (float)r.NextDouble() * 0.18f;
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float lean = Mathf.Lerp(5f, 45f, (float)r.NextDouble()) * Mathf.Deg2Rad;
                Vector3 dir = (outward * Mathf.Sin(lean) + Vector3.up * Mathf.Cos(lean)).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
                float len = Mathf.Lerp(0.2f, 0.5f, (float)r.NextDouble());
                AddBlade(v, t, col, outward * rr, dir, side, len, 0.045f, 0.25f, 3, baseC, Color.Lerp(midC, tipC, (float)r.NextDouble()));
            }
            return FoliageMesh(v, t, col, new Vector3(0f, -0.1f, 0f), new Vector3(1f, 0.5f, 1f), 0.25f, "SeaGrassTuft");
        }

        static void SeaGrassTuft(Transform parent, Vector3 pos)
        {
            int v = rng.Next(4);
            var root = Group("Sea Grass", parent, pos + Vector3.down * 0.02f, Rnd(0f, 360f));
            Part("Blades", root, CachedMesh("SeaTuft" + v, () => MeshSeaGrassTuft(46, 1800 + v)), Mat("FFFFFF", "grass"), Vector3.zero, Vector3.zero, Vector3.one * Rnd(0.8f, 1.4f));
        }

        // branching coral: thin forked branches with small rounded tips
        static void BranchCoral(Transform parent, Vector3 pos, string hex)
        {
            var root = Group("Coral", parent, pos, Rnd(0f, 360f));
            Material m = Mat(hex, "coral");
            float maxH = Mathf.Max(0.2f, -pos.y * 0.8f);
            Mesh br = CachedMesh("CoralBranch", () => MeshCyl(8, 0.07f, 0.045f, 1f, true));
            Mesh tip = CachedMesh("CoralTip", () => MeshIco(2, 66, 0.08f));
            int n = rng.Next(5, 10);
            float sc = Rnd(0.55f, 0.85f);
            for (int i = 0; i < n; i++)
            {
                float h = Mathf.Min(maxH, Rnd(0.25f, 0.55f));
                Quaternion q = Quaternion.Euler(Rnd(-40f, 40f), Rnd(0f, 360f), Rnd(-40f, 40f));
                Part("Branch", root, br, m, Vector3.zero, q.eulerAngles, new Vector3(sc, h, sc));
                Part("Tip", root, tip, m, q * new Vector3(0f, h, 0f), Vector3.zero, Vector3.one * 0.06f);
                for (int k = 0; k < 2; k++)
                {
                    Quaternion q2 = q * Quaternion.Euler(Rnd(25f, 50f), Rnd(0f, 360f), 0f);
                    Vector3 bp = q * new Vector3(0f, h * Rnd(0.4f, 0.75f), 0f);
                    float h2 = h * Rnd(0.35f, 0.55f);
                    Part("Twig", root, br, m, bp, q2.eulerAngles, new Vector3(sc * 0.7f, h2, sc * 0.7f));
                    Part("Tip", root, tip, m, bp + q2 * new Vector3(0f, h2, 0f), Vector3.zero, Vector3.one * 0.05f);
                }
            }
        }

        static void Bottle(Transform parent, Vector3 pos, float yaw)
        {
            var root = Group("Floating Bottle", parent, pos, yaw);
            Part("Glass", root, CachedMesh("BottleBody", () => MeshCyl(16, 0.16f, 0.16f, 0.7f, true)), Mat("C8DEB8", "plastic"), new Vector3(-0.35f, 0f, 0f), new Vector3(0f, 0f, -90f), Vector3.one);
            Part("Neck", root, CachedMesh("BottleNeck", () => MeshCyl(12, 0.15f, 0.06f, 0.25f, true)), Mat("C8DEB8", "plastic"), new Vector3(0.35f, 0f, 0f), new Vector3(0f, 0f, -90f), Vector3.one);
            Part("Cork", root, CachedMesh("BottleCork", () => MeshCyl(10, 0.055f, 0.05f, 0.1f, true)), Mat("A27A52", "wood"), new Vector3(0.6f, 0f, 0f), new Vector3(0f, 0f, -90f), Vector3.one);
        }


        // ================================================================ Look Lab seed palettes (only created if missing - your edits are never overwritten)
        static List<CozyLook> EnsureSeedLooks()
        {
            System.Action<string, LookBiome, string, System.Action<CozyLook>> seed = (name, biome, note, set) =>
            {
                string path = CozyLookLab.LookDir + "/" + name + ".asset";
                if (AssetDatabase.LoadAssetAtPath<CozyLook>(path) != null) return;
                if (!AssetDatabase.IsValidFolder(CozyLookLab.LookDir)) AssetDatabase.CreateFolder(Root, "Looks");
                var l = ScriptableObject.CreateInstance<CozyLook>();
                l.biome = biome; l.notes = note;
                set(l);
                AssetDatabase.CreateAsset(l, path);
            };
            seed("Sandcastle Demo", LookBiome.Beach, "Measured from the Sandcastle demo video: pale beige sand (H31 S37 V78 on screen), clear cyan water over a pale shelf, blue past the drop-off.", l =>
            {
                l.sandDry = SeedHex("F0CDA2"); l.sandPale = SeedHex("F4D6AE"); l.sandDamp = SeedHex("DCB68C"); l.sandWet = SeedHex("C29C74"); l.sandShallow = SeedHex("E2C49C"); l.sandDeep = SeedHex("B09A78");
                l.waterShallow = SeedHex("A8E4DA"); l.waterMid = SeedHex("48BCC0"); l.waterDeep = SeedHex("2486A8"); l.greenAmount = 0f;
                l.shallowAlpha = 0.06f; l.deepAlpha = 0.75f; l.deepDepth = 1.6f;
                l.sunTint = SeedHex("FFF2E4"); l.fogTint = SeedHex("FFFFFF"); l.temperature = 0f; l.saturation = -6f; l.contrast = 6f;
                l.favorite = true;
            });
            seed("Beach - Current", LookBiome.Beach, "The beach as tuned on Dec 10 (sand measured H38 S35 vs reference H34-36 S36).", l => { l.favorite = true; });
            seed("Starter Beach - Warm", LookBiome.Beach, "Target: Reference/starter_beach.png. Warmer, more orange sand (ref H28 S44) and deeper green-teal water (ref #267F68).", l =>
            {
                l.sandDry = SeedHex("E89E7A"); l.sandPale = SeedHex("ECAA86"); l.sandDamp = SeedHex("CC8E66"); l.sandWet = SeedHex("9C6C48"); l.sandShallow = SeedHex("D6A47A"); l.sandDeep = SeedHex("A8825C");
                l.waterShallow = SeedHex("8ED8C4"); l.waterMid = SeedHex("28A88E"); l.waterDeep = SeedHex("0E7A62"); l.greenAmount = 0.1f; l.deepAlpha = 0.5f;
                l.sunTint = SeedHex("FFE6CC"); l.fogTint = SeedHex("F2D6BC"); l.temperature = 6f;
            });
            seed("Islands - Clear Turquoise", LookBiome.Island, "Target: Reference/islands_day.png. Clear, saturated turquoise; deep water ref #24868E (S73).", l =>
            {
                l.favorite = true;
                l.waterShallow = SeedHex("A2E8E0"); l.waterMid = SeedHex("30BCC4"); l.waterDeep = SeedHex("0F7F96"); l.greenAmount = 0f; l.shallowAlpha = 0.04f; l.deepAlpha = 0.3f; l.deepDepth = 1.7f;
                l.foliageTint = SeedHex("F2F0D8"); l.foliageSaturation = 1.1f;
            });
            seed("Delta - Deep Green", LookBiome.Delta, "Target: Reference/delta_day.png. Greener water (ref shallow #4AAC91, deep #128879 S86) and bluer-green foliage (ref #1D4E24).", l =>
            {
                l.sandDry = SeedHex("E4A880"); l.waterShallow = SeedHex("8EDCC2"); l.waterMid = SeedHex("36BFA0"); l.waterDeep = SeedHex("0C8A78"); l.greenAmount = 0.15f; l.deepAlpha = 0.5f;
                l.foliageTint = SeedHex("E4F4E8"); l.foliageSaturation = 1.15f;
            });
            seed("Experiment - Pale Pastel", LookBiome.Other, "Experiment: paler sand and minty water to see how far the look can stretch.", l =>
            {
                l.sandDry = SeedHex("EEC2A0"); l.sandPale = SeedHex("F2CCAE"); l.sandDamp = SeedHex("D8AC88"); l.sandWet = SeedHex("AC8866");
                l.waterShallow = SeedHex("C4F2E8"); l.waterMid = SeedHex("6CD8CC"); l.waterDeep = SeedHex("2AA8AC"); l.saturation = -6f;
            });
            seed("Golden Sand", LookBiome.Beach, "Rich golden sand (more saturated, warmer). Water as Beach - Current.", l =>
            { l.sandDry = SeedHex("E8A464"); l.sandPale = SeedHex("ECB074"); l.sandDamp = SeedHex("C88E58"); l.sandWet = SeedHex("946640"); l.sandShallow = SeedHex("D4A672"); l.sandDeep = SeedHex("A8844E"); });
            seed("White Sand", LookBiome.Beach, "Pale white sand (low saturation) with clear turquoise water - tropical white-beach style.", l =>
            {
                l.sandDry = SeedHex("F2E2CE"); l.sandPale = SeedHex("F6EADA"); l.sandDamp = SeedHex("D8C6AE"); l.sandWet = SeedHex("A89680"); l.sandShallow = SeedHex("E2D4C0"); l.sandDeep = SeedHex("B8A890");
                l.waterShallow = SeedHex("B2F0EA"); l.waterMid = SeedHex("3CC8CC"); l.waterDeep = SeedHex("1488A4"); l.greenAmount = 0f; l.deepAlpha = 0.32f; l.deepDepth = 1.6f;
            });
            // Sandcastle Demo [sd2]: re-measured from SandCastle1.mp4 (dry sand H37 S35 V91, clear turquoise water)
            var sd = AssetDatabase.LoadAssetAtPath<CozyLook>(CozyLookLab.LookDir + "/Sandcastle Demo.asset");
            if (sd != null && !sd.notes.Contains("[sd2]"))
            {
                sd.sandDry = SeedHex("F4D8A8"); sd.sandPale = SeedHex("F7DFB4"); sd.sandDamp = SeedHex("E2C59A"); sd.sandWet = SeedHex("D2B48A"); sd.sandShallow = SeedHex("E8CDA0"); sd.sandDeep = SeedHex("C2A880");
                sd.waterShallow = SeedHex("BDEBDC"); sd.waterMid = SeedHex("6CCBBE"); sd.waterDeep = SeedHex("3AA3AE");
                sd.shallowAlpha = 0.03f; sd.deepAlpha = 0.6f; sd.deepDepth = 1.9f;
                sd.notes += " [sd2] Re-measured from SandCastle1.mp4: brighter yellow-beige sand, subtle wet sand, clear turquoise water.";
                EditorUtility.SetDirty(sd);
            }
            if (sd != null && !sd.notes.Contains("[sd3]"))
            {
                // [sd3]: measured from the user's Sandcastle screenshot: deep water is a saturated royal blue (#1A517B)
                sd.waterShallow = SeedHex("9EE6DA"); sd.waterMid = SeedHex("2FB2C8"); sd.waterDeep = SeedHex("0E3F78");
                sd.shallowAlpha = 0.04f; sd.deepAlpha = 0.92f; sd.deepDepth = 1.5f;
                sd.notes += " [sd3] Royal-blue deep water, cyan-turquoise shelf.";
                EditorUtility.SetDirty(sd);
            }
            if (sd != null && !sd.notes.Contains("[sd4]"))
            {
                // [sd4]: calibrated against the 6.12 render vs the Sandcastle screenshot (whole image ~15% too dark,
                // deep water navy instead of vivid blue, shelf too grey)
                sd.waterShallow = SeedHex("8EE2D8"); sd.waterMid = SeedHex("1FB5C0"); sd.waterDeep = SeedHex("0D5C96");
                sd.shallowAlpha = 0.12f; sd.deepAlpha = 0.8f; sd.deepDepth = 1.5f;
                sd.exposure = 0.12f; sd.contrast = 8f; sd.saturation = 6f;
                sd.notes += " [sd4] Brighter overall, vivid blue deep water, turquoise shelf.";
                EditorUtility.SetDirty(sd);
            }
            if (sd != null && !sd.notes.Contains("[sd5]"))
            {
                // [sd5]: per-class colour match of render 6.13 vs the Sandcastle screenshot (linear-space ratios):
                // main water teal-blue H193 (#1A677E) instead of royal blue, opaque turquoise shelf (#68AC9E)
                sd.waterShallow = SeedHex("7FD3C4"); sd.waterMid = SeedHex("1EC7DE"); sd.waterDeep = SeedHex("09688F");
                sd.shallowAlpha = 0.28f; sd.deepAlpha = 0.82f; sd.deepDepth = 1.6f;
                sd.exposure = 0.2f;
                sd.notes += " [sd5] Measured class match: teal-blue water, turquoise shelf, brighter sand.";
                EditorUtility.SetDirty(sd);
            }
            if (sd != null && !sd.notes.Contains("[sd6]"))
            {
                // [sd6]: sand was clipping to a greenish white (albedo boost past 1.0); brighten with exposure instead
                sd.exposure = 0.3f; sd.saturation = 8f;
                sd.notes += " [sd6] Exposure instead of albedo boost (no clipped, greenish sand).";
                EditorUtility.SetDirty(sd);
            }
            if (sd != null && !sd.notes.Contains("[sd7]"))
            {
                sd.exposure = 0.0f; sd.saturation = 4f;   // [sd7]: lab runs without tonemapping now, so no exposure push
                sd.notes += " [sd7] For the untonemapped lab.";
                EditorUtility.SetDirty(sd);
            }
            if (sd != null && !sd.notes.Contains("[sd8]"))
            {
                // [sd8]: solved per channel from the 6.17 render (blue matched, red/green clipped by the warm sun):
                // the lit sand lands on the screenshot's #F8D49C only with a near-neutral albedo
                sd.sandDry = SeedHex("B9B3A0"); sd.sandPale = SeedHex("C1BBA7"); sd.sandDamp = SeedHex("A8A08C"); sd.sandWet = SeedHex("9A927E");
                sd.sandShallow = SeedHex("ACA48E"); sd.sandDeep = SeedHex("948C78");
                sd.notes += " [sd8] Neutral sand albedo under the warm sun.";
                EditorUtility.SetDirty(sd);
            }
            // one-time retune of the starter look toward Reference/starter_beach.png (keeps any later edits)
            var st = AssetDatabase.LoadAssetAtPath<CozyLook>(CozyLookLab.LookDir + "/Starter Beach - Warm.asset");
            if (st != null && !st.notes.Contains("[v3]"))
            {
                st.waterShallow = SeedHex("7ED6C6"); st.waterMid = SeedHex("2CB4A6"); st.waterDeep = SeedHex("128C82"); st.greenAmount = 0.05f;
                st.shallowAlpha = 0.12f; st.deepAlpha = 0.72f; st.deepDepth = 0.9f;
                st.sunTint = SeedHex("FFEAD2"); st.fogTint = SeedHex("FFFFFF"); st.temperature = 3f; st.exposure = -0.05f; st.contrast = 8f; st.saturation = -4f;
                st.sandDry = SeedHex("E8AC82"); st.sandPale = SeedHex("ECB88E"); st.sandDamp = SeedHex("CC9A70"); st.sandWet = SeedHex("A07650");
                st.notes += " [v3] Solid saturated turquoise water, golden (not orange) low sun, softer sand.";
                st.favorite = true;
                EditorUtility.SetDirty(st);
            }
            // [v4]: tuned for the two-step floor; the shelf stays pale and see-through, and only past the ledge does it turn deep blue
            if (st != null && !st.notes.Contains("[v4]"))
            {
                st.waterShallow = SeedHex("9EDCCC"); st.waterMid = SeedHex("34B4B0"); st.waterDeep = SeedHex("1C7E9A");
                st.shallowAlpha = 0.08f; st.deepAlpha = 0.8f; st.deepDepth = 1.5f;
                st.notes += " [v4] Pale see-through shelf, blue past the drop-off (Sandcastle video 2).";
                EditorUtility.SetDirty(st);
            }
            AssetDatabase.SaveAssets();
            return CozyLookLab.AllLooks();
        }
        static Color SeedHex(string hex) { return Hex(hex); }

        // every renderer that sways gets the world height of its plant's base (the top-level group under the root),
        // so all parts of one plant bend from the same point and stay attached
        public static void ApplyWindBases(Transform root)
        {
            if (root == null) return;
            var mpb = new MaterialPropertyBlock();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = r.sharedMaterial;
                if (m == null || !m.HasProperty("_WindAmount") || m.GetFloat("_WindAmount") <= 0f) continue;
                Transform b = r.transform;
                while (b.parent != null && b.parent != root) b = b.parent;
                float baseY = b.position.y;
                // flags / pennants hang off a rigid pole: bend from the cloth itself so it flutters but stays on the pole
                if (r.name == "Flag" || r.name == "Pennant") baseY = r.transform.position.y - 0.05f;
                r.GetPropertyBlock(mpb);
                mpb.SetFloat("_WindBaseY", baseY);
                r.SetPropertyBlock(mpb);
            }
        }


        // ================================================================ the world around the tile (blurred, hazy)
        // A big sand ground just below the tile base with oversized soft rocks and bush mounds, all far enough that
        // fog + depth of field turn it into the soft out-of-focus landscape the reference sits in.
        static void BuildSurroundings()
        {
            // Sandcastle-style backdrop: one flat floor that melts into the fog, plus a handful of
            // faint rock/grass silhouettes close to the tile. Nothing far away (it would be fogged out anyway).
            var root = new GameObject("Surroundings").transform;
            float y0 = BaseY - 0.5f;
            var gv = new List<Vector3>(); var gc = new List<Color>(); var gt = new List<int>();
            int N = 16; float W = 220f;
            for (int j = 0; j <= N; j++) for (int i = 0; i <= N; i++)
                {
                    float x = -W * 0.5f + W * i / N, z = -W * 0.5f + W * j / N;
                    gv.Add(new Vector3(x, y0, z));
                    gc.Add(new Color(0.62f, 0.5f, 0.5f, 1f));
                }
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { int a = j * (N + 1) + i, b = a + 1, c = a + N + 1, d = c + 1; gt.Add(a); gt.Add(c); gt.Add(b); gt.Add(b); gt.Add(c); gt.Add(d); }
            rawVertexColors = true;
            Mesh gm; try { gm = MakeMesh(gv, gt, gc, null, null, "SurroundGround"); } finally { rawVertexColors = false; }
            var g = Part("Surround Ground", root, SaveMesh(gm, islandScene ? "V6_SurroundIsland" : "V6_SurroundBeach"), SandMat(), Vector3.zero, Vector3.zero, Vector3.one);
            g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            // a ring just outside the tile, 2-18 units from its edge
            System.Func<Vector3> ringPos = () =>
            {
                for (int k = 0; k < 40; k++)
                {
                    float x = Rnd(-TX1 - 18f, TX1 + 18f), z = Rnd(-TZ1 - 18f, TZ1 + 18f);
                    float dx = Mathf.Abs(x) - TX1, dz = Mathf.Abs(z) - TZ1, d = Mathf.Max(dx, dz);
                    if (d > 2f) return new Vector3(x, y0, z);
                }
                return new Vector3(TX1 + 6f, y0, 0f);
            };
            for (int i = 0; i < 9; i++) { var q = ringPos(); Boulder(root, q + Vector3.down * 0.4f, Rnd(1.6f, 3.4f), SandstoneHex(), false); }
            for (int i = 0; i < 22; i++) DryGrass(root, ringPos());
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = r.name == "Surround Ground";
                r.sharedMaterial = HazeMat(r.sharedMaterial, r.name == "Surround Ground" ? 1f : 0.82f);
            }
        }

        static Material HazeMat(Material src, float haze)
        {
            if (src == null || !src.HasProperty("_Haze")) return src;
            string key = "Haze_" + src.name + "_" + Mathf.RoundToInt(haze * 100f);
            Material m;
            if (matCache.TryGetValue(key, out m) && m != null) return m;
            m = GetOrCreateMat("V6_" + key, src.shader);
            m.CopyPropertiesFromMaterial(src);
            m.SetFloat("_Haze", haze); m.SetFloat("_Ripple", 0f); m.SetFloat("_Speckle", 0f);
            EditorUtility.SetDirty(m);
            matCache[key] = m;
            return m;
        }

        static string SandstoneHex() { string[] h = { "8C7464", "7C665A", "9A8474", "6E5C52", "A08A78", "857060" }; return h[rng.Next(h.Length)]; }

        static void ContactShadow(Vector3 pos, float radius, float strength)
        {
            var m = GetOrCreateMat("ContactShadow", Shader.Find("SupraNova/ContactShadow"));
            m.SetColor("_ShadowColor", Hex("8C5A36"));
            m.SetFloat("_Strength", 1f);
            var go = Part("Contact Shadow", shadowRoot, CachedMesh("Quad", () => MeshQuad()), m, pos + Vector3.up * 0.03f, Vector3.zero, new Vector3(radius * 2f, 1f, radius * 2f));
            var r = go.GetComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            var mpb = new MaterialPropertyBlock();
            mpb.SetFloat("_Strength", strength);
            r.SetPropertyBlock(mpb);
        }

        static void BuildSandcastle(Transform parent, Vector3 pos)
        {
            // packed wet-sand castle: irregular towers with drips, crenellations and noise displacement
            Material sand = Mat("DEAA80", "sandprop"), sandWet = Mat("B48862", "sandprop"), hole = Mat("5E4330", "sandprop"), flag = Mat("D9869F", "plastic"), stick = Mat("CDBB9A", "wood");
            var root = Group("Sandcastle", parent, pos, 30f);
            root.localScale = Vector3.one * 0.78f;
            Part("Base", root, CachedMesh("CastleBase", () => NoisyBox(new Vector3(3.2f, 0.32f, 3.2f), 0.3f, 0.07f, 1.6f, 801)), sandWet, new Vector3(0f, 0.08f, 0f), Vector3.zero, Vector3.one);
            Part("Keep", root, CachedMesh("CastleKeep", () => NoisyBox(new Vector3(1.8f, 1.05f, 1.8f), 0.14f, 0.05f, 2.4f, 802)), sand, new Vector3(0f, 0.55f, 0f), Vector3.zero, Vector3.one);
            Mesh[] merl = new Mesh[3];
            for (int q = 0; q < 3; q++) { int qq = q; merl[q] = CachedMesh("CastleMerlon" + qq, () => NoisyBox(new Vector3(0.24f, 0.24f, 0.22f), 0.3f, 0.025f, 7f, 810 + qq)); }
            for (int side = 0; side < 4; side++)
                for (int k = 0; k < 4; k++)
                {
                    float off = -0.63f + k * 0.42f;
                    Vector3 lp = side == 0 ? new Vector3(off, 1.17f, -0.8f) : side == 1 ? new Vector3(off, 1.17f, 0.8f) : side == 2 ? new Vector3(-0.8f, 1.17f, off) : new Vector3(0.8f, 1.17f, off);
                    Part("Merlon", root, merl[(side * 4 + k) % 3], sand, lp, new Vector3(Rnd(-4f, 4f), side >= 2 ? 90f : 0f, Rnd(-4f, 4f)), Vector3.one);
                }
            Vector3[] corners = { new Vector3(0.9f, 0f, 0.9f), new Vector3(-0.9f, 0f, 0.9f), new Vector3(0.9f, 0f, -0.9f), new Vector3(-0.9f, 0f, -0.9f) };
            for (int ci = 0; ci < 4; ci++)
            {
                int cq = ci;
                var cc = corners[ci];
                Part("Corner Tower", root, CachedMesh("SandTowerS" + cq, () => MeshSandTower(0.42f, 1.6f, 6, 820 + cq)), sand, cc, new Vector3(0f, Rnd(0f, 360f), 0f), Vector3.one);
            }
            Part("Main Tower", root, CachedMesh("SandTowerB", () => MeshSandTower(0.56f, 2.45f, 8, 840)), sand, Vector3.zero, Vector3.zero, Vector3.one);
            Mesh holeM = CachedMesh("CastleHole", () => NoisyBox(new Vector3(0.12f, 0.22f, 0.08f), 0.45f, 0.01f, 12f, 830));
            Part("Flag Stick", root, CachedMesh("Pole", () => MeshCyl(8, 0.025f, 0.02f, 1f, true)), stick, new Vector3(0f, 2.4f, 0f), new Vector3(0f, 0f, 3f), new Vector3(1f, 0.8f, 1f));
            Part("Flag", root, CachedMesh("FlagCloth", () => MeshFlag(0.4f, 0.26f)), Mat("D9869F", "foliage"), new Vector3(0.02f, 2.95f, 0f), Vector3.zero, Vector3.one);
            // a few shells pressed into the sand
            Mesh shellM = CachedMesh("Shell", () => MeshShell());
            Part("Shell Deco", root, shellM, Mat("F2D6C8", "shell"), new Vector3(0.35f, 0.62f, -0.92f), new Vector3(-70f, 0f, 0f), Vector3.one * 0.6f);
            Part("Shell Deco", root, shellM, Mat("E7C2B0", "shell"), new Vector3(-0.92f, 0.5f, 0.3f), new Vector3(-70f, 90f, 0f), Vector3.one * 0.55f);
        }

        // box with rounded edges, real dimensions baked in, displaced along normals by noise (packed sand / wear)
        static Mesh NoisyBox(Vector3 dims, float roundness, float amp, float freq, int seed)
        {
            Mesh src = MeshRoundedBox(roundness * 0.5f, 14);
            var vs = src.vertices; var ns = src.normals; var tris = src.triangles;
            Object.DestroyImmediate(src);
            Vector3 off = new Vector3(seed * 0.37f, seed * 0.71f, seed * 0.13f);
            var nv = new List<Vector3>(); var col = new List<Color>();
            for (int i = 0; i < vs.Length; i++)
            {
                Vector3 p = Vector3.Scale(vs[i], dims);
                float n = N3(p * freq + off) * 0.7f + N3(p * freq * 2.7f + off) * 0.3f;
                p += ns[i] * amp * n;
                nv.Add(p);
                float wet = Mathf.Clamp01(1f - (vs[i].y + 0.5f) * 2.2f);
                float cv = (0.97f + 0.06f * n) * (1f - 0.12f * wet);
                col.Add(new Color(cv, cv * 0.98f, cv * 0.95f, 1f));
            }
            return MakeMesh(nv, new List<int>(tris), col, null, null, "NoisyBox");
        }

        // lathe-like sand tower: noisy radius, flared wet base, drips hanging from the top, crenellated rim, hollow top
        static Mesh MeshSandTower(float R, float H, int crenels, int seed)
        {
            int sides = 48, rows = 30;
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            float sd = seed * 0.913f;
            System.Func<float, float, float> radius = (a, y) =>
            {
                float s = y / H;
                float r = R * (1f - 0.1f * s);
                Vector3 np = new Vector3(Mathf.Cos(a) * 1.4f, y * 1.3f, Mathf.Sin(a) * 1.4f) + new Vector3(sd, sd * 0.5f, sd * 1.3f);
                r *= 1f + 0.05f * N3(np) + 0.025f * N3(np * 3.1f);
                if (s < 0.14f) { float b = 1f - s / 0.14f; r *= 1f + 0.18f * b * b; }
                float dripLen = 0.35f + 0.4f * Mathf.PerlinNoise(a * 2.3f + sd, 3.1f);
                float drip = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(a * 9f + sd + 0.6f * Mathf.Sin(a * 3f + sd))), 6f);
                r += R * 0.07f * drip * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((s - (1f - dripLen)) / dripLen));
                return r;
            };
            System.Func<float, float> cren = a => H + 0.24f * R * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Sin(a * crenels + sd) * 3f + 0.5f));
            // body rows
            for (int k = 0; k <= rows; k++)
            {
                float y = H * k / rows;
                for (int j = 0; j < sides; j++)
                {
                    float a = j * Mathf.PI * 2f / sides;
                    float r = radius(a, y);
                    v.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                    float s = y / H;
                    float drip = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(a * 9f + sd + 0.6f * Mathf.Sin(a * 3f + sd))), 6f);
                    float cv = (0.84f + 0.16f * Mathf.SmoothStep(0f, 1f, s * 3f)) * (1f - 0.06f * drip) * (0.97f + 0.05f * N3(new Vector3(a * 3f, y * 4f, sd)));
                    col.Add(new Color(cv, cv * 0.98f, cv * 0.95f, 1f));
                }
            }
            // rim (crenellations), inner lip, sunken floor
            float[] rimScale = { 0.99f, 0.74f, 0.68f };
            for (int q = 0; q < 3; q++)
                for (int j = 0; j < sides; j++)
                {
                    float a = j * Mathf.PI * 2f / sides;
                    float r = radius(a, H) * rimScale[q];
                    float y = q < 2 ? cren(a) : H - 0.1f * R;
                    v.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                    float cv = 1.0f + 0.03f * N3(new Vector3(a * 3f, q, sd));
                    col.Add(new Color(cv, cv * 0.98f, cv * 0.95f, 1f));
                }
            int center = v.Count;
            v.Add(new Vector3(0f, H - 0.1f * R, 0f)); col.Add(new Color(0.9f, 0.88f, 0.85f, 1f));
            int totalRows = rows + 1 + 3;
            for (int k = 0; k < totalRows - 1; k++)
                for (int j = 0; j < sides; j++)
                {
                    int j1 = (j + 1) % sides;
                    int a0 = k * sides + j, b0 = k * sides + j1, a1 = (k + 1) * sides + j, b1 = (k + 1) * sides + j1;
                    t.Add(a0); t.Add(a1); t.Add(b0); t.Add(b0); t.Add(a1); t.Add(b1);
                }
            int last = (totalRows - 1) * sides;
            for (int j = 0; j < sides; j++) { int j1 = (j + 1) % sides; t.Add(last + j); t.Add(center); t.Add(last + j1); }
            return MakeMesh(v, t, col, null, null, "SandTower");
        }

        static Mesh MeshArchDoor(float w, float h, float d)
        {
            // flat-fronted arched recess shape (rounded top), slightly inset
            var prof = new List<Vector2>();
            int segs = 10;
            prof.Add(new Vector2(-w * 0.5f, 0f));
            for (int i = 0; i <= segs; i++) { float a = Mathf.PI - i * Mathf.PI / segs; prof.Add(new Vector2(Mathf.Cos(a) * w * 0.5f, h - w * 0.5f + Mathf.Sin(a) * w * 0.5f)); }
            prof.Add(new Vector2(w * 0.5f, 0f));
            var v = new List<Vector3>(); var t = new List<int>();
            int n = prof.Count;
            foreach (var p in prof) v.Add(new Vector3(p.x, p.y, -d * 0.5f));
            foreach (var p in prof) v.Add(new Vector3(p.x, p.y, d * 0.5f));
            v.Add(new Vector3(0f, h * 0.45f, -d * 0.5f));
            int cf = v.Count - 1;
            for (int i = 0; i < n; i++) { int i1 = (i + 1) % n; t.Add(cf); t.Add(i1); t.Add(i); t.Add(i); t.Add(i1); t.Add(n + i); t.Add(i1); t.Add(n + i1); t.Add(n + i); }
            return MakeMesh(v, t, null, null, new Vector3(0f, h * 0.45f, 0f), "ArchDoor");
        }

        static Mesh MeshFlag(float w, float h)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            int nx = 10, ny = 4;
            for (int j = 0; j <= ny; j++)
                for (int i = 0; i <= nx; i++)
                {
                    float x = w * i / nx, y = h * j / ny - h * 0.5f;
                    float wave = Mathf.Sin(x / w * 5f) * 0.035f * (x / w);
                    v.Add(new Vector3(x, y - 0.03f * (x / w) * (x / w), wave));
                    col.Add(Color.white);
                }
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++) { int a = j * (nx + 1) + i; t.Add(a); t.Add(a + nx + 1); t.Add(a + 1); t.Add(a + 1); t.Add(a + nx + 1); t.Add(a + nx + 2); }
            return MakeMesh(v, t, col, null, null, "Flag");
        }

        static void BuildSandMound(Transform parent, Vector3 pos)
        {
            Material sand = Mat("DEAA80", "sandprop"), shell = Mat("F2CFC4", "shell"), flag = Mat("8FB6D9", "foliage"), stick = Mat("CDBB9A", "wood");
            var root = Group("Sand Mound Castle", parent, pos, -20f);
            Part("Mound", root, CachedMesh("MoundR", () => MeshRock(4, 5, 0.12f)), sand, new Vector3(0f, 0.05f, 0f), Vector3.zero, new Vector3(1.5f, 0.55f, 1.3f));
            Part("Little Tower", root, CachedMesh("SandTowerT", () => MeshSandTower(0.32f, 0.95f, 5, 860)), sand, new Vector3(0.1f, 0.45f, 0f), Vector3.zero, Vector3.one);
            Part("Shell Topper", root, CachedMesh("Shell", () => MeshShell()), shell, new Vector3(-0.6f, 0.45f, -0.4f), new Vector3(10f, 30f, 0f), Vector3.one * 1.0f);
            Part("Pennant Stick", root, CachedMesh("Pole", () => MeshCyl(8, 0.025f, 0.02f, 1f, true)), stick, new Vector3(0.1f, 1.4f, 0f), Vector3.zero, new Vector3(1f, 0.7f, 1f));
            Part("Pennant", root, CachedMesh("FlagCloth", () => MeshFlag(0.4f, 0.26f)), flag, new Vector3(0.12f, 1.95f, 0f), Vector3.zero, Vector3.one * 0.75f);
        }

        static void BuildBucket(Transform parent, Vector3 pos)
        {
            var root = Group("Bucket", parent, pos, -15f);
            Part("Bucket Body", root, CachedMesh("BucketBody", () => MeshCyl(24, 0.42f, 0.55f, 0.8f, true)), Mat("F7877E", "plastic"), Vector3.zero, Vector3.zero, Vector3.one);
            Part("Bucket Rim", root, CachedMesh("BucketRim", () => MeshCyl(24, 0.59f, 0.59f, 0.09f, true)), Mat("FBB3A8", "plastic"), new Vector3(0f, 0.77f, 0f), Vector3.zero, Vector3.one);
            Part("Bucket Band", root, CachedMesh("BucketBand", () => MeshCyl(24, 0.475f, 0.495f, 0.11f, true)), Mat("FFF1E6", "plastic"), new Vector3(0f, 0.24f, 0f), Vector3.zero, Vector3.one);
            Part("Handle", root, CachedMesh("Handle", () => MeshArc(0.56f, 0.035f, 18, 8)), Mat("6FD3B0", "plastic"), new Vector3(0f, 0.84f, 0f), Vector3.zero, new Vector3(1f, 0.8f, 1f));
        }

        static void BuildSpade(Transform parent, Vector3 pos)
        {
            Material m = Mat("63AEEA", "plastic");
            var root = Group("Spade", parent, pos, 35f);
            Part("Spade Handle", root, CachedMesh("SpadeHandle", () => MeshCyl(10, 0.05f, 0.05f, 1.0f, true)), m, new Vector3(-0.5f, 0f, 0f), new Vector3(0f, 0f, -90f), Vector3.one);
            Mesh box = CachedMesh("Box", () => MeshBox());
            Part("Spade Grip", root, box, m, new Vector3(-0.55f, 0f, 0f), Vector3.zero, new Vector3(0.1f, 0.12f, 0.32f));
            Part("Spade Blade", root, box, m, new Vector3(0.72f, -0.02f, 0f), Vector3.zero, new Vector3(0.48f, 0.06f, 0.38f));
        }

        static void BuildSign(Transform parent, Vector3 pos)
        {
            var root = Group("Wooden Sign", parent, pos, 35f);
            root.localRotation = Quaternion.Euler(0f, 35f, 6f);
            Part("Post", root, CachedMesh("Post", () => MeshCyl(10, 0.08f, 0.07f, 1.5f, true)), Mat("A9794F", "wood"), Vector3.zero, Vector3.zero, Vector3.one);
            Mesh box = CachedMesh("Box", () => MeshBox());
            Part("Board", root, box, Mat("D2A274", "wood"), new Vector3(0f, 1.2f, -0.1f), Vector3.zero, new Vector3(1.1f, 0.55f, 0.1f));
            Part("Board Line", root, box, Mat("8E6440", "wood"), new Vector3(-0.1f, 1.3f, -0.16f), Vector3.zero, new Vector3(0.7f, 0.06f, 0.03f));
            Part("Board Line", root, box, Mat("8E6440", "wood"), new Vector3(0.05f, 1.12f, -0.16f), Vector3.zero, new Vector3(0.6f, 0.06f, 0.03f));
        }

        static void BuildHut(Transform parent, Transform lightsRoot, Vector3 pos)
        {
            // weathered plank hut with a thatch-strand roof
            var root = Group("Beach Hut", parent, pos, 25f);
            Material[] planks = { Mat("D6C3A0", "wood"), Mat("C9B38C", "wood"), Mat("BFA57E", "wood"), Mat("93B7A9", "wood"), Mat("A6C2B5", "wood") };
            Material dark = Mat("6F5A44", "wood"), door = Mat("7A5A3E", "wood"), glass = Mat("8FB4C2", "plastic"), floorM = Mat("A98260", "wood");
            Mesh[] plank = new Mesh[4];
            for (int q = 0; q < 4; q++) { int qq = q; plank[q] = CachedMesh("HutPlank" + qq, () => NoisyBox(new Vector3(0.17f, 1.45f, 0.06f), 0.25f, 0.008f, 9f, 900 + qq)); }
            Mesh board = CachedMesh("HutBoard", () => NoisyBox(new Vector3(2.5f, 0.07f, 0.26f), 0.25f, 0.008f, 6f, 910));
            for (int k = 0; k < 8; k++) Part("Floor Board", root, board, floorM, new Vector3(Rnd(-0.03f, 0.03f), 0.2f, -0.95f + k * 0.27f), new Vector3(0f, Rnd(-1f, 1f), 0f), Vector3.one);
            Part("Floor Joist", root, CachedMesh("HutJoist", () => NoisyBox(new Vector3(2.3f, 0.16f, 1.9f), 0.2f, 0.01f, 5f, 911)), dark, new Vector3(0f, 0.08f, 0f), Vector3.zero, Vector3.one);
            Part("Inner Core", root, CachedMesh("Box", () => MeshBox()), dark, new Vector3(0f, 0.95f, 0f), Vector3.zero, new Vector3(1.9f, 1.4f, 1.5f));
            System.Action<Vector3, Vector3, float, int, bool> wall = (start, dir, len, n, stripes) =>
            {
                for (int k = 0; k < n; k++)
                {
                    float f = (k + 0.5f) / n;
                    Vector3 p = start + dir * (len * f);
                    Material mt = stripes && k % 2 == 1 ? planks[3 + rng.Next(2)] : planks[rng.Next(3)];
                    float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg - 90f;
                    Part("Plank", root, plank[rng.Next(4)], mt, p + new Vector3(0f, 0.95f + Rnd(-0.02f, 0.02f), 0f), new Vector3(Rnd(-0.8f, 0.8f), yaw, Rnd(-0.6f, 0.6f)), new Vector3(1f, Rnd(0.97f, 1.02f), 1f));
                }
            };
            wall(new Vector3(-1.0f, 0f, -0.8f), Vector3.right, 2.0f, 11, true);
            wall(new Vector3(-1.0f, 0f, 0.8f), Vector3.right, 2.0f, 11, true);
            wall(new Vector3(-1.0f, 0f, -0.8f), Vector3.forward, 1.6f, 9, false);
            wall(new Vector3(1.0f, 0f, -0.8f), Vector3.forward, 1.6f, 9, false);
            Mesh trim = CachedMesh("HutTrim", () => NoisyBox(new Vector3(0.09f, 1.55f, 0.09f), 0.3f, 0.006f, 8f, 912));
            foreach (var cp in new[] { new Vector3(-1.03f, 0.97f, -0.83f), new Vector3(1.03f, 0.97f, -0.83f), new Vector3(-1.03f, 0.97f, 0.83f), new Vector3(1.03f, 0.97f, 0.83f) })
                Part("Corner Post", root, trim, dark, cp, Vector3.zero, Vector3.one);
            Part("Door", root, CachedMesh("HutDoor", () => NoisyBox(new Vector3(0.5f, 0.95f, 0.05f), 0.2f, 0.008f, 7f, 913)), door, new Vector3(0.45f, 0.72f, -0.86f), Vector3.zero, Vector3.one);
            Part("Window", root, CachedMesh("HutWin", () => NoisyBox(new Vector3(0.48f, 0.4f, 0.04f), 0.2f, 0.004f, 7f, 914)), glass, new Vector3(-0.45f, 1.05f, -0.86f), Vector3.zero, Vector3.one);
            Part("Window Frame", root, CachedMesh("HutWinFrame", () => NoisyBox(new Vector3(0.58f, 0.06f, 0.06f), 0.3f, 0.004f, 7f, 915)), dark, new Vector3(-0.45f, 0.83f, -0.88f), Vector3.zero, Vector3.one);
            Part("Window", root, CachedMesh("HutWin", () => NoisyBox(new Vector3(0.48f, 0.4f, 0.04f), 0.2f, 0.004f, 7f, 914)), glass, new Vector3(-1.05f, 1.05f, 0f), new Vector3(0f, 90f, 0f), Vector3.one);
            Part("Roof Deck", root, CachedMesh("HutRoofDeck", () => NoisyBox(new Vector3(2.4f, 0.06f, 1.2f), 0.2f, 0.006f, 5f, 916)), Mat("8C7046", "wood"), new Vector3(0f, 1.9f, -0.47f), new Vector3(-33f, 0f, 0f), Vector3.one);
            Part("Roof Deck", root, CachedMesh("HutRoofDeck", () => NoisyBox(new Vector3(2.4f, 0.06f, 1.2f), 0.2f, 0.006f, 5f, 916)), Mat("8C7046", "wood"), new Vector3(0f, 1.9f, 0.47f), new Vector3(33f, 0f, 0f), Vector3.one);
            Part("Thatch", root, CachedMesh("HutThatch", () => MeshThatchRoof(2.75f, 1.42f, 33f, 920)), Mat("FFFFFF", "thatch"), new Vector3(0f, 2.28f, 0f), Vector3.zero, Vector3.one);
            Lantern(root, lightsRoot, root.TransformPoint(new Vector3(1.0f, 0f, -1.2f)));
        }

        static Mesh MeshThatchRoof(float width, float slope, float pitchDeg, int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            float p = pitchDeg * Mathf.Deg2Rad;
            Color[] straw = { Hex("C9A86A"), Hex("B8955A"), Hex("D8BC80"), Hex("A88650"), Hex("9C8A5E") };
            int rowsN = 9;
            for (int sideI = 0; sideI < 2; sideI++)
            {
                float sz = sideI == 0 ? -1f : 1f;
                Vector3 down = new Vector3(0f, -Mathf.Sin(p), sz * Mathf.Cos(p));
                Vector3 nrm = new Vector3(0f, Mathf.Cos(p), sz * Mathf.Sin(p));
                for (int row = 0; row < rowsN; row++)
                {
                    float s0 = row * slope / rowsN;
                    int count = Mathf.RoundToInt(width / 0.032f);
                    for (int k = 0; k < count; k++)
                    {
                        float u = -width * 0.5f + (k + (float)r.NextDouble()) * width / count;
                        Vector3 b = new Vector3(u, 0f, 0f) + down * s0 + nrm * (0.05f + 0.012f * (float)r.NextDouble());
                        Vector3 dir = (down + new Vector3(((float)r.NextDouble() - 0.5f) * 0.25f, 0f, 0f) + nrm * (-0.04f)).normalized;
                        float len = slope / rowsN * (2.2f + 0.8f * (float)r.NextDouble());
                        if (row == rowsN - 1) len *= 0.8f + 0.5f * (float)r.NextDouble();
                        Color c0 = straw[r.Next(straw.Length)];
                        float wear = 0.85f + 0.2f * (float)r.NextDouble();
                        Color cb = c0 * (0.75f * wear); cb.a = 1f; Color ct = c0 * wear; ct.a = 1f;
                        AddBlade(v, t, col, b, dir, Vector3.right, len, 0.045f, 0.06f, 2, cb, ct);
                    }
                }
            }
            // ridge bundle
            for (int k = 0; k < 140; k++)
            {
                float u = -width * 0.5f + width * (float)r.NextDouble();
                float a = (float)r.NextDouble() * Mathf.PI;
                Vector3 b = new Vector3(u, 0.06f, 0f);
                Vector3 dir = new Vector3(0f, Mathf.Sin(a) * 0.4f, Mathf.Cos(a)).normalized;
                Color c0 = straw[r.Next(straw.Length)] * 0.9f; c0.a = 1f;
                AddBlade(v, t, col, b - dir * 0.14f, dir, Vector3.right, 0.28f, 0.05f, 0.05f, 2, c0, c0);
            }
            return FoliageMesh(v, t, col, new Vector3(0f, -0.8f, 0f), Vector3.one, 0.35f, "Thatch");
        }

        static void BuildPier(Transform parent, Transform lightsRoot, float z)
        {
            float x0 = ShoreX(z, 0.35f) - 1.2f, len = 7.5f, deckY = 0.6f;
            for (float x = x0; x < x0 + len; x += 0.2f) Reserve(x, z, 1.0f);
            var root = new GameObject("Wooden Pier").transform;
            root.SetParent(parent, false);
            Mesh box = CachedMesh("Box", () => MeshBox());
            Mesh post = CachedMesh("PierPost", () => MeshCyl(12, 0.13f, 0.12f, 1f, true));
            string[] plankHex = { "C69A6B", "B7895B", "D1A676", "BF9366" };
            for (float x = x0; x <= x0 + len; x += 1.5f)
                foreach (float dz in new[] { -0.75f, 0.75f })
                {
                    float h = SandHeight(x, z + dz);
                    float postH = deckY - h + 0.15f;
                    Part("Post", root, post, Mat("8C6644", "wood"), new Vector3(x, h - 0.2f, z + dz), Vector3.zero, new Vector3(1f, postH + 0.2f, 1f));
                }
            Part("Beam", root, box, Mat("9C7350", "wood"), new Vector3(x0 + len * 0.5f, deckY - 0.12f, z - 0.75f), Vector3.zero, new Vector3(len + 0.3f, 0.16f, 0.16f));
            Part("Beam", root, box, Mat("9C7350", "wood"), new Vector3(x0 + len * 0.5f, deckY - 0.12f, z + 0.75f), Vector3.zero, new Vector3(len + 0.3f, 0.16f, 0.16f));
            int i = 0;
            for (float x = x0; x <= x0 + len; x += 0.36f, i++)
                Part("Plank", root, box, Mat(plankHex[i % plankHex.Length], "wood"), new Vector3(x, deckY, z + Rnd(-0.04f, 0.04f)), new Vector3(0f, Rnd(-2f, 2f), 0f), new Vector3(0.32f, 0.1f, 1.8f));
            Lantern(root, lightsRoot, new Vector3(x0 + len - 0.1f, deckY + 0.05f, z - 0.75f));
            float ex = x0 + len;
            if (SandHeight(ex, z) < -0.2f)
                waterRocks.Add(new Vector4(ex, z - 0.75f, 0.16f, 0f));
        }

        static void Lantern(Transform parent, Transform lightsRoot, Vector3 pos)
        {
            var root = Group("Lantern", parent, pos, Rnd(0f, 90f));
            Part("Lantern Post", root, CachedMesh("LanternPost", () => MeshCyl(10, 0.05f, 0.045f, 1f, true)), Mat("5E4330", "wood"), Vector3.zero, Vector3.zero, Vector3.one);
            Mesh box = CachedMesh("Box", () => MeshBox());
            Part("Lantern Cap", root, box, Mat("4A3426", "wood"), new Vector3(0f, 1.27f, 0f), Vector3.zero, new Vector3(0.3f, 0.07f, 0.3f));
            Part("Lantern Glass", root, box, Mat("FFE9BE", "plastic"), new Vector3(0f, 1.1f, 0f), Vector3.zero, new Vector3(0.24f, 0.3f, 0.24f));
            var lit = new GameObject("Lantern Glow").transform;
            lit.SetParent(root, false);
            Part("Flame Core", lit, CachedMesh("Glow", () => MeshIco(2, 31, 0f)), EmissiveMat("FFC070", 3.5f), new Vector3(0f, 1.1f, 0f), Vector3.zero, Vector3.one * 0.16f);
            var lg = new GameObject("Lantern Light");
            lg.transform.SetParent(lit, false);
            lg.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.color = Hex("FFB866"); l.range = 4.5f; l.intensity = 2.2f; l.shadows = LightShadows.None;
            nightLights.Add(lit.gameObject);
            if (pos.y > 0.2f) ContactShadow(new Vector3(pos.x, SandHeight(pos.x, pos.z), pos.z), 0.35f, 0.45f);
        }

        static void Torch(Transform parent, Transform lightsRoot, Vector3 pos)
        {
            var root = Group("Torch", parent, pos, 0f);
            Part("Torch Pole", root, CachedMesh("TorchPoleN", () => NoisyBox(new Vector3(0.09f, 1.8f, 0.09f), 0.9f, 0.006f, 9f, 940)), Mat("6E5238", "bark"), new Vector3(0f, 0.8f, 0f), Vector3.zero, Vector3.one);
            Part("Torch Wrap", root, CachedMesh("TorchWrap", () => MeshCyl(12, 0.075f, 0.1f, 0.22f, true)), Mat("5A4632", "thatch"), new Vector3(0f, 1.62f, 0f), Vector3.zero, Vector3.one);
            Part("Torch Bowl", root, CachedMesh("TorchBowl", () => MeshCyl(12, 0.09f, 0.16f, 0.18f, true)), Mat("3E3027", "wood"), new Vector3(0f, 1.78f, 0f), Vector3.zero, Vector3.one);
            var fire = new GameObject("Fire").transform;
            fire.SetParent(root, false);
            float seed = Rnd(0f, 10f);
            Mesh fA = CachedMesh("FlameA", () => MeshFlame(1)), fB = CachedMesh("FlameB", () => MeshFlame(2)), fC = CachedMesh("FlameC", () => MeshFlame(3));
            Part("Flame Outer", fire, fA, FlameMat("outer", new Color(2.6f, 0.75f, 0.12f), new Color(0.8f, 0.1f, 0.02f), seed), new Vector3(0f, 1.9f, 0f), new Vector3(0f, Rnd(0f, 360f), 0f), new Vector3(0.3f, 0.78f, 0.3f) * 0.65f);
            Part("Flame Tongue", fire, fB, FlameMat("tongue", new Color(2.2f, 0.6f, 0.1f), new Color(0.7f, 0.08f, 0.02f), seed + 3f), new Vector3(0.05f, 1.9f, 0.02f), new Vector3(0f, Rnd(0f, 360f), 8f), new Vector3(0.16f, 0.62f, 0.16f) * 0.65f);
            Part("Flame Mid", fire, fC, FlameMat("mid", new Color(4.0f, 1.9f, 0.45f), new Color(1.6f, 0.4f, 0.05f), seed + 1.5f), new Vector3(0f, 1.9f, 0f), Vector3.zero, new Vector3(0.2f, 0.5f, 0.2f) * 0.65f);
            Part("Flame Core", fire, fA, FlameMat("core", new Color(6.0f, 4.6f, 2.4f), new Color(3.0f, 1.4f, 0.3f), seed + 0.7f), new Vector3(0f, 1.9f, 0f), Vector3.zero, new Vector3(0.1f, 0.27f, 0.1f) * 0.65f);
            Mesh glow = CachedMesh("Glow", () => MeshIco(2, 31, 0f));
            for (int k = 0; k < 6; k++)
                Part("Ember", fire, glow, EmissiveMat("FFA040", 6f), new Vector3(Rnd(-0.18f, 0.18f), 2.35f + Rnd(0f, 0.55f), Rnd(-0.18f, 0.18f)), Vector3.zero, Vector3.one * Rnd(0.015f, 0.03f));
            var lg = new GameObject("Torch Light");
            lg.transform.SetParent(fire, false);
            lg.transform.localPosition = new Vector3(0f, 2.05f, 0f);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.color = Hex("FF8A3A"); l.range = 6.5f; l.intensity = 3.2f; l.shadows = LightShadows.None;
            nightLights.Add(fire.gameObject);
            ContactShadow(pos, 0.35f, 0.45f);
        }

        static Material FlameMat(string name, Color col, Color tip, float seed)
        {
            string key = "Flame_" + name + "_" + Mathf.RoundToInt(seed * 10f);
            Material m;
            if (matCache.TryGetValue(key, out m) && m != null) return m;
            Shader s = Shader.Find("SupraNova/CozyFlame");
            if (s == null) { notes.Add("CozyFlame shader missing - emissive fallback"); return EmissiveMat("FF8A2A", 4.5f); }
            m = GetOrCreateMat("V3_" + key, s);
            m.SetColor("_Color", col); m.SetColor("_TipColor", tip); m.SetFloat("_Flicker", 1f); m.SetFloat("_Seed", seed);
            EditorUtility.SetDirty(m);
            matCache[key] = m;
            return m;
        }

        // tapered teardrop flame with tongues, y in [0,1]
        static Mesh MeshFlame(int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            int rows = 22, sides = 18;
            float sd = seed * 1.7f;
            for (int k = 0; k <= rows; k++)
            {
                float y = (float)k / rows;
                float baseR = 0.5f * Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.Clamp(y, 0f, 0.999f), 0.55f));
                for (int j = 0; j < sides; j++)
                {
                    float a = j * Mathf.PI * 2f / sides;
                    float tongue = 1f + 0.35f * y * Mathf.Sin(a * 3f + sd + y * 5f) + 0.15f * y * Mathf.Sin(a * 5f - sd);
                    float r = Mathf.Max(0f, baseR * tongue);
                    v.Add(new Vector3(Mathf.Cos(a) * r + 0.06f * y * y * Mathf.Sin(sd), y, Mathf.Sin(a) * r));
                }
            }
            for (int k = 0; k < rows; k++)
                for (int j = 0; j < sides; j++)
                {
                    int j1 = (j + 1) % sides;
                    int a0 = k * sides + j, b0 = k * sides + j1, a1 = (k + 1) * sides + j, b1 = (k + 1) * sides + j1;
                    t.Add(a0); t.Add(a1); t.Add(b0); t.Add(b0); t.Add(a1); t.Add(b1);
                }
            return MakeMesh(v, t, null, null, null, "Flame");
        }

        static void BuildPalm(Transform parent, Vector3 pos)
        {
            // semi-realistic palm: thin curved ringed trunk + layered drooping fronds made of many leaflets
            var root = Group("Palm", parent, pos, 0f);
            Mesh trunk = CachedMesh("PalmTrunkR", () => MeshPalmTrunk(3.9f, 0.12f, 20));
            Part("Trunk", root, trunk, Mat("9C8466", "bark"), Vector3.zero, Vector3.zero, Vector3.one);
            Vector3 top = PalmTrunkPoint(3.9f, 1f);
            string[,] pal = { { "4F8A2E", "A8C455" }, { "3C7428", "86B048" }, { "6E9A34", "C3CF62" }, { "557F30", "9DBB55" } };
            Mesh[] fronds = new Mesh[4];
            for (int q = 0; q < 4; q++)
            {
                int qq = q;
                fronds[q] = CachedMesh("PalmFrondV" + qq, () => MeshFrondSingle(qq % 2 == 0 ? 2.1f : 1.75f, 0.62f, 0.13f, qq % 2 == 0 ? 0.8f : 0.55f, 46, 50f, 0.5f, Hex(pal[qq, 0]), Hex(pal[qq, 1]), 11 + qq));
            }
            Mesh frondA = fronds[0], frondB = fronds[1];
            Material fol = Mat("FFFFFF", "foliage");
            for (int k = 0; k < 11; k++)
            {
                bool upper = k >= 7;
                float pitch = upper ? Rnd(-35f, -15f) : Rnd(-5f, 18f);
                Part("Frond", root, fronds[upper ? 1 + (k % 3) : (k % 4)], fol, top, new Vector3(pitch, k * (360f / 11f) + Rnd(-10f, 10f), Rnd(-8f, 8f)), Vector3.one * Rnd(0.9f, 1.08f));
            }
            Part("Dry Frond", root, frondB, Mat("B59B6A", "foliage"), top + Vector3.down * 0.15f, new Vector3(55f, 200f, 0f), Vector3.one * 0.85f);
            Mesh nut = CachedMesh("CoconutR", () => MeshRock(2, 9, 0.35f));
            for (int k = 0; k < 3; k++)
                Part("Coconut", root, nut, Mat("5E4630", "wood"), top + Quaternion.Euler(0f, k * 120f, 0f) * new Vector3(0.12f, -0.16f, 0f), Vector3.zero, Vector3.one * 0.13f);
            var fallen = Group("Fallen Frond", parent, Ground(TX0 + 4.8f, 4.8f, 0.04f), 60f);
            Part("Frond", fallen, frondA, Mat("C2A673", "foliage"), Vector3.zero, new Vector3(8f, 0f, 0f), new Vector3(0.8f, 0.4f, 0.8f));
        }

        static Vector3 PalmTrunkPoint(float H, float s)
        {
            return new Vector3(-0.9f * s * s + 0.15f * s, H * s, 0.25f * s * s);
        }

        static Mesh MeshPalmTrunk(float H, float R, int rings)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            int sides = 14, segs = rings * 4;
            for (int k = 0; k <= segs; k++)
            {
                float s = (float)k / segs;
                Vector3 c0 = PalmTrunkPoint(H, s);
                Vector3 c1 = PalmTrunkPoint(H, Mathf.Min(1f, s + 0.01f)) - PalmTrunkPoint(H, Mathf.Max(0f, s - 0.01f));
                Quaternion q = Quaternion.FromToRotation(Vector3.up, c1.normalized);
                float fr = (s * rings) % 1f;
                float ring = 0.9f + 0.1f * Mathf.Pow(Mathf.Sin(Mathf.PI * fr), 0.35f);
                float r = R * Mathf.Lerp(1.25f, 0.72f, Mathf.Pow(s, 0.6f)) * ring * (s < 0.04f ? 1.25f : 1f);
                float shade = 0.88f + 0.12f * Mathf.Sin(Mathf.PI * fr);
                for (int j = 0; j <= sides; j++)
                {
                    float a = j * Mathf.PI * 2f / sides;
                    v.Add(c0 + q * new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
                    col.Add(new Color(shade, shade * 0.98f, shade * 0.95f, 1f));
                }
            }
            for (int k = 0; k < segs; k++)
                for (int j = 0; j < sides; j++)
                {
                    int a = k * (sides + 1) + j, b = a + 1, cc = a + sides + 1, d = cc + 1;
                    t.Add(a); t.Add(cc); t.Add(b); t.Add(b); t.Add(cc); t.Add(d);
                }
            var m = MakeMesh(v, t, col, null, null, "PalmTrunk");
            return m;
        }

        // one blade strip: base -> tip, tapering, drooping
        static void AddBlade(List<Vector3> v, List<int> t, List<Color> col, Vector3 b, Vector3 dir, Vector3 side, float len, float w, float droop, int segs, Color c0, Color c1)
        {
            int s0 = v.Count;
            for (int k = 0; k <= segs; k++)
            {
                float f = (float)k / segs;
                Vector3 p = b + dir * (len * f) + Vector3.down * (droop * len * f * f);
                float ww = w * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Clamp(f * 0.86f + 0.12f, 0f, 0.98f))), 0.6f) * (k == segs ? 0.08f : 1f);
                Color cc = Color.Lerp(c0, c1, f);
                v.Add(p - side * ww * 0.5f); v.Add(p + side * ww * 0.5f);
                col.Add(cc); col.Add(cc);
            }
            for (int k = 0; k < segs; k++)
            {
                int a = s0 + 2 * k;
                t.Add(a); t.Add(a + 2); t.Add(a + 1);
                t.Add(a + 1); t.Add(a + 2); t.Add(a + 3);
            }
        }

        // a frond / branch: curved spine with paired leaflets, in local space (forward = +z, up = +y)
        static void AddFrond(List<Vector3> v, List<int> t, List<Color> col, Vector3 origin, Quaternion rot, float L, float leafLen, float leafW, float droop, int pairs, float leafAngle, float leafDroop, Color c0, Color c1, System.Random r, Color spineCol)
        {
            System.Func<float, Vector3> P = u => origin + rot * new Vector3(0f, L * (0.3f * u - droop * u * u), L * u);
            Vector3 planeN = rot * Vector3.up, lateral = rot * Vector3.right;
            // spine
            int segs = 10, s0 = v.Count;
            for (int k = 0; k <= segs; k++)
            {
                float s = (float)k / segs;
                Vector3 p = P(s);
                float w = L * 0.016f * (1f - 0.8f * s);
                v.Add(p - lateral * w); v.Add(p + lateral * w); col.Add(spineCol); col.Add(spineCol);
            }
            for (int k = 0; k < segs; k++) { int a = s0 + 2 * k; t.Add(a); t.Add(a + 2); t.Add(a + 1); t.Add(a + 1); t.Add(a + 2); t.Add(a + 3); }
            float th = leafAngle * Mathf.Deg2Rad;
            for (int i = 0; i < pairs; i++)
            {
                float s = Mathf.Lerp(0.08f, 0.97f, i / (pairs - 1f));
                Vector3 p = P(s);
                Vector3 T = (P(Mathf.Min(1f, s + 0.01f)) - P(Mathf.Max(0f, s - 0.01f))).normalized;
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    float jitter = (float)r.NextDouble();
                    float thj = th * (0.88f + 0.24f * (float)r.NextDouble());
                    Vector3 dir = (T * Mathf.Cos(thj) + lateral * sd * Mathf.Sin(thj) + planeN * (0.06f + 0.14f * jitter)).normalized;
                    Vector3 side = Vector3.Cross(planeN, dir).normalized;
                    float len = leafLen * Mathf.Pow(Mathf.Max(0.02f, Mathf.Sin(Mathf.PI * Mathf.Clamp(s * 0.9f + 0.08f, 0f, 0.98f))), 0.55f) * (0.85f + 0.3f * jitter);
                    Color tip = Color.Lerp(c1, c0, jitter * 0.4f);
                    AddBlade(v, t, col, p, dir, side, len, leafW * (0.85f + 0.3f * jitter), leafDroop, 3, c0, tip);
                }
            }
        }

        static Mesh FoliageMesh(List<Vector3> v, List<int> t, List<Color> col, Vector3 center, Vector3 squash, float amount, string name)
        {
            var m = MakeMesh(v, t, col, null, null, name);
            var nrm = m.normals; var vs = m.vertices;
            for (int i = 0; i < nrm.Length; i++)
            {
                Vector3 o = Vector3.Scale(vs[i] - center, squash);
                if (o.sqrMagnitude < 1e-6f) o = Vector3.up;
                o.Normalize();
                Vector3 n = nrm[i];
                if (Vector3.Dot(n, o) < 0f) n = -n;
                nrm[i] = Vector3.Lerp(n, o, amount).normalized;
            }
            m.normals = nrm;
            return m;
        }

        static Mesh MeshFrondSingle(float L, float leafLen, float leafW, float droop, int pairs, float angle, float leafDroop, Color c0, Color c1, int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            AddFrond(v, t, col, Vector3.zero, Quaternion.identity, L, leafLen, leafW, droop, pairs, angle, leafDroop, c0, c1, new System.Random(seed), Color.Lerp(c0, new Color(0.6f, 0.55f, 0.35f), 0.5f));
            return FoliageMesh(v, t, col, new Vector3(0f, 0.6f, L * 0.4f), new Vector3(1f, 1f, 0.5f), 0.35f, "Frond");
        }

        static Mesh MeshPineTier(float R, int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            int nb = 12;
            for (int b = 0; b < nb; b++)
            {
                float yaw = b * 360f / nb + (float)r.NextDouble() * 20f;
                float pitch = 18f + (float)r.NextDouble() * 14f;
                Quaternion q = Quaternion.Euler(pitch, yaw, 0f);
                AddFrond(v, t, col, new Vector3(0f, (float)r.NextDouble() * 0.06f, 0f), q, R * (0.85f + 0.3f * (float)r.NextDouble()), R * 0.34f, R * 0.075f, 0.35f, 10, 42f, 0.35f, Hex("3D6B32"), Hex("8DB25E"), r, Hex("56703A"));
            }
            return FoliageMesh(v, t, col, new Vector3(0f, R * 0.15f, 0f), new Vector3(1f, 1.6f, 1f), 0.55f, "PineTier");
        }

        static Mesh MeshLeafClump(float R, int count, int seed, Color c0, Color c1)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            Vector3 center = new Vector3(0f, R * 0.7f, 0f);
            for (int i = 0; i < count; i++)
            {
                Vector3 d;
                do { d = new Vector3((float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f); } while (d.sqrMagnitude > 1f || d.sqrMagnitude < 0.05f);
                d.y = Mathf.Abs(d.y) * 0.9f - 0.15f;
                Vector3 outward = d.normalized;
                float rr = R * (0.55f + 0.45f * (float)r.NextDouble());
                Vector3 p = center + new Vector3(outward.x * rr, outward.y * rr * 0.75f, outward.z * rr);
                Vector3 rand = new Vector3((float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.5f);
                Vector3 dir = (outward + rand * 1.1f + Vector3.up * 0.2f).normalized;
                Vector3 side = Vector3.Cross(outward, dir);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(Vector3.up, dir);
                side.Normalize();
                float shade = Mathf.Lerp(0.7f, 1.05f, Mathf.Clamp01(outward.y * 0.5f + 0.5f));
                Color cc = Color.Lerp(c0, c1, (float)r.NextDouble()) * shade; cc.a = 1f;
                AddBlade(v, t, col, p, dir, side, R * 0.2f * (0.8f + 0.4f * (float)r.NextDouble()), R * 0.1f, 0.15f, 2, cc * 0.85f, cc);
            }
            return FoliageMesh(v, t, col, center, new Vector3(1f, 1.3f, 1f), 0.6f, "LeafClump");
        }

        static Mesh MeshGrassClump(int count, int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            Color baseC = Hex("5F7A43"), tipC = Hex("C8B983"), midC = Hex("8E9A5A");
            for (int i = 0; i < count; i++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f, rr = (float)r.NextDouble() * 0.12f;
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float lean = Mathf.Lerp(8f, 38f, (float)r.NextDouble()) * Mathf.Deg2Rad;
                Vector3 dir = (outward * Mathf.Sin(lean) + Vector3.up * Mathf.Cos(lean)).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
                float len = Mathf.Lerp(0.3f, 0.85f, (float)r.NextDouble());
                Color tip = Color.Lerp(midC, tipC, (float)r.NextDouble());
                AddBlade(v, t, col, outward * rr + Vector3.down * 0.02f, dir, side, len, 0.03f, 0.3f, 4, baseC, tip);
            }
            return FoliageMesh(v, t, col, new Vector3(0f, 0.05f, 0f), new Vector3(1f, 0.6f, 1f), 0.35f, "Grass");
        }

        static float N3(Vector3 p)
        {
            return (Mathf.PerlinNoise(p.x + 31.7f, p.y + 11.3f) + Mathf.PerlinNoise(p.y + 5.1f, p.z + 77.9f) + Mathf.PerlinNoise(p.z + 49.2f, p.x + 3.3f)) / 1.5f - 1f;
        }

        static float SMin(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k);
            return Mathf.Lerp(b, a, h) - k * h * (1f - h);
        }

        // natural rock: noise displacement + soft planar cuts + faint strata, smooth normals
        static Mesh MeshRock(int subdiv, int seed, float rough)
        {
            Mesh ico = MeshIco(subdiv, seed, 0f);
            var vs = ico.vertices; var tris = ico.triangles;
            Object.DestroyImmediate(ico);
            var r = new System.Random(seed * 7 + 3);
            var planes = new List<Vector4>();
            planes.Add(new Vector4(0f, -1f, 0f, 0.55f));
            planes.Add(new Vector4(((float)r.NextDouble() - 0.5f) * 0.4f, 1f, ((float)r.NextDouble() - 0.5f) * 0.4f, 0.8f + (float)r.NextDouble() * 0.12f));
            for (int k = 0; k < 4; k++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f;
                planes.Add(new Vector4(Mathf.Cos(a), ((float)r.NextDouble() - 0.4f) * 0.8f, Mathf.Sin(a), 0.82f + (float)r.NextDouble() * 0.15f));
            }
            Vector3 off = new Vector3(seed * 1.7f, seed * 0.9f, seed * 2.3f);
            var col = new List<Color>();
            var nv = new List<Vector3>();
            for (int i = 0; i < vs.Length; i++)
            {
                Vector3 d = vs[i].normalized;
                float rad = 1f + rough * (0.4f * N3(d * 1.4f + off) + 0.22f * N3(d * 3.3f + off) + 0.1f * N3(d * 8.5f + off));
                foreach (var pl in planes)
                {
                    Vector3 pn = new Vector3(pl.x, pl.y, pl.z).normalized;
                    float dd = Vector3.Dot(d, pn);
                    if (dd > 0.05f) rad = SMin(rad, pl.w / dd, 0.03f);
                }
                Vector3 tiltAx = new Vector3(0.25f * Mathf.Sin(seed * 1.3f), 1f, 0.25f * Mathf.Cos(seed * 0.7f)).normalized;
                float sp = Vector3.Dot(d, tiltAx) * 7f + N3(d * 1.7f + off) * 3.2f + N3(d * 4.1f + off) * 0.6f;
                float fr = sp - Mathf.Floor(sp);
                float ledge = fr < 0.82f ? Mathf.SmoothStep(0f, 1f, fr / 0.82f) : 1f - (fr - 0.82f) / 0.18f;
                rad += 0.006f * ledge * (0.5f + 0.5f * Mathf.PerlinNoise(d.x * 3f + seed, d.z * 3f));
                nv.Add(d * rad);
                float band = 0.98f + 0.02f * Mathf.Sin(sp * 6.2831f * 0.5f);
                float cv = Mathf.Clamp((0.86f + (rad - 0.9f) * 0.6f + 0.06f * N3(d * 5f + off)) * band * (fr > 0.82f ? 0.9f : 1f), 0.65f, 1.08f);
                col.Add(new Color(cv, cv, cv * 0.98f, 1f));
            }
            return MakeMesh(nv, new List<int>(tris), col, null, null, "Rock");
        }

        
        static void Boulder(Transform parent, Vector3 pos, float size, string hex, bool shadow)
        {
            int variant = rng.Next(6);
            Mesh m = CachedMesh("RockT" + variant, () => MeshRock(5, 200 + variant, 0.34f));
            Vector3 sc = new Vector3(size * Rnd(0.95f, 1.25f), size * Rnd(0.62f, 0.85f), size * Rnd(0.85f, 1.1f)) * 0.55f;
            Part("Boulder", parent, m, Mat(hex, "rock"), pos + Vector3.up * size * 0.3f, new Vector3(Rnd(-8f, 8f), Rnd(0f, 360f), Rnd(-8f, 8f)), sc);
            if (shadow && pos.y > -0.3f) ContactShadow(new Vector3(pos.x, SandHeight(pos.x, pos.z), pos.z), Mathf.Max(sc.x, sc.z) * 1.35f, 0.55f);
        }

        static void WaterRock(Transform parent, Vector3 sandPos, float size, string hex)
        {
            int variant = rng.Next(6);
            Mesh m = CachedMesh("RockT" + variant, () => MeshRock(5, 200 + variant, 0.34f));
            float R = size * 0.55f * 1.05f, VH = size * 0.55f * 0.78f;
            float cy = sandPos.y + VH * 0.55f;
            Part("Water Rock", parent, m, Mat(hex, "rock"), new Vector3(sandPos.x, cy, sandPos.z), new Vector3(0f, Rnd(0f, 360f), 0f), new Vector3(R, VH, R * 0.92f));
            float dy = Mathf.Clamp01(Mathf.Abs(cy) / VH);
            float wr = R * 0.92f * Mathf.Sqrt(Mathf.Max(0f, 1f - dy * dy));
            if (cy + VH > 0.05f && waterRocks.Count < 6) waterRocks.Add(new Vector4(sandPos.x, sandPos.z, Mathf.Max(0.2f, wr), 0f));
        }

        static void Pebble(Transform parent, Vector3 pos, float size, string hex)
        {
            int variant = rng.Next(4);
            Mesh m = CachedMesh("PebbleT" + variant, () => MeshRock(3, 300 + variant, 0.2f));
            Part("Pebble", parent, m, Mat(hex, "rock"), pos + Vector3.up * size * 0.18f, new Vector3(0f, Rnd(0f, 360f), 0f), new Vector3(size * 1.2f, size * 0.55f, size));
        }

        static void PineCluster(Transform parent, Vector3 pos)
        {
            // semi-realistic pines: slim trunks, layered drooping needle branches
            var root = Group("Pine Cluster", parent, pos, Rnd(0f, 360f));
            int n = rng.Next(2, 4);
            Material fol = Mat("FFFFFF", "foliage");
            for (int i = 0; i < n; i++)
            {
                float s = Rnd(0.8f, 1.35f);
                Vector3 lp = new Vector3(Rnd(-0.6f, 0.6f), 0f, Rnd(-0.6f, 0.6f));
                Part("Pine Trunk", root, CachedMesh("PineTrunkR", () => MeshCyl(10, 0.07f, 0.025f, 2.3f, true)), Mat("6B5440", "bark"), lp, Vector3.zero, Vector3.one * s);
                Part("Pine Core", root, CachedMesh("PineCore2", () => MeshCyl(12, 0.2f, 0.02f, 1.7f, true)), Mat("4C7A3C", "plant"), lp + new Vector3(0f, 0.45f * s, 0f), Vector3.zero, Vector3.one * s);
                int tiers = 6;
                for (int k = 0; k < tiers; k++)
                {
                    int kk = k;
                    float f = k / (tiers - 1f);
                    Part("Pine Tier", root, CachedMesh("PineTierG" + kk, () => MeshPineTier(Mathf.Lerp(0.85f, 0.22f, kk / 5f), 500 + kk)), fol, lp + new Vector3(0f, (0.45f + f * 1.75f) * s, 0f), new Vector3(0f, Rnd(0f, 360f), 0f), Vector3.one * s);
                }
            }
            ContactShadow(pos, 1.1f, 0.5f);
        }

        static void Shrub(Transform parent, Vector3 pos)
        {
            // leafy shrub: clumps of many small leaves + small muted flowers
            var root = Group("Shrub", parent, pos, Rnd(0f, 360f));
            string[] flowers = { "D99AB3", "A893C9", "E3C873", "F2EEE6", "D9A0BF", "9C88C2", "DDA06E" };
            Material fol = Mat("FFFFFF", "foliage");
            int clumps = rng.Next(2, 4);
            float maxY = 0.3f;
            for (int i = 0; i < clumps; i++)
            {
                float s = Rnd(0.75f, 1.15f);
                int v = rng.Next(4);
                Vector3 lp = new Vector3(Rnd(-0.3f, 0.3f), 0f, Rnd(-0.3f, 0.3f));
                Part("Leaves", root, CachedMesh("LeafClumpG" + v, () => MeshLeafClump(0.45f, 260, 600 + v, Hex(v % 2 == 0 ? "467A33" : "557F38"), Hex(v % 2 == 0 ? "93B45A" : "A6BE63"))), fol, lp, new Vector3(0f, Rnd(0f, 360f), 0f), new Vector3(s, s * Rnd(0.8f, 1f), s));
                maxY = Mathf.Max(maxY, 0.45f * 1.4f * s);
            }
            Mesh f = CachedMesh("FlowerR", () => MeshIco(1, 77, 0.0f));
            int nf = rng.Next(4, 12);
            for (int i = 0; i < nf; i++)
            {
                float a = Rnd(0f, Mathf.PI * 2f), r = Rnd(0.05f, 0.4f);
                Part("Flower", root, f, Mat(flowers[rng.Next(flowers.Length)], "flower"), new Vector3(Mathf.Cos(a) * r, maxY * Rnd(0.55f, 0.95f), Mathf.Sin(a) * r), Vector3.zero, Vector3.one * Rnd(0.035f, 0.06f));
            }
            ContactShadow(pos, 0.65f, 0.45f);
        }



        // ================================================================ ecology rules (grouping + balance)
        // 0 = open sand, 1 = deep forest. Organic edge (noise), with clearings; the seed shifts the noise.
        static float Forestness(float x, float z)
        {
            float so = curSeed * 0.0137f;
            float edge = TX0 + 9.5f + 3.2f * (Mathf.PerlinNoise(z * 0.13f + so, 1.7f) - 0.5f) * 2f + 1.2f * Mathf.Sin(z * 0.31f + so);
            float f = SS(edge + 2.2f, edge - 2.8f, x);
            f *= Mathf.Lerp(0.55f, 1.15f, Mathf.PerlinNoise(x * 0.16f + so, z * 0.16f + 5f));
            f *= SS(0.22f, 0.42f, Mathf.PerlinNoise(x * 0.21f + 9f + so, z * 0.21f + 2f));     // clearings
            if (SandHeight(x, z) < 0.35f) f = 0f;
            return Mathf.Clamp01(f);
        }
        static float Bell(float x, float c, float w) { float d = (x - c) / w; return Mathf.Exp(-d * d); }

        static void BeachEcology(Transform props)
        {
            float x1 = TX0 + 17f;
            // trees: clusters in the forest core, bigger in the middle of a cluster, smaller toward the edge
            for (int c = 0; c < 260; c++)
            {
                float cx = Rnd(TX0 + 0.6f, x1), cz = Rnd(TZ0 + 0.6f, TZ1 - 2.2f);
                float f = Forestness(cx, cz);
                if (f < 0.5f || rng.NextDouble() > f * 0.6f) continue;
                int n = 2 + Mathf.RoundToInt(f * 6f * (float)rng.NextDouble());
                for (int k = 0; k < n; k++)
                {
                    float a = Rnd(0f, Mathf.PI * 2f), r = k == 0 ? 0f : Rnd(0.3f, 1.0f + 0.4f * f);
                    float tx = cx + Mathf.Cos(a) * r, tz = cz + Mathf.Sin(a) * r;
                    float ft = Forestness(tx, tz);
                    if (ft < 0.3f || !Free(tx, tz, 0.3f)) continue;
                    Reserve(tx, tz, 0.3f);
                    float s = Mathf.Lerp(0.55f, 1.05f, ft) * Rnd(0.85f, 1.15f) * (k == 0 ? 1.12f : 1f);
                    OneTree(props, Ground(tx, tz, 0f), s);
                }
            }
            // ground cover: everywhere in the forest, densest in a band along its edge
            for (int i = 0; i < 1400; i++)
            {
                float gx = Rnd(TX0 + 0.5f, x1), gz = Rnd(TZ0 + 0.5f, TZ1 - 2.1f);
                float f = Forestness(gx, gz);
                float prob = Mathf.Clamp01(f * 1.2f) * 0.55f + Bell(f, 0.32f, 0.2f) * 0.6f;
                if (f < 0.04f || rng.NextDouble() > prob || !Free(gx, gz, 0.22f)) continue;
                Reserve(gx, gz, 0.22f);
                LeafCarpet(props, Ground(gx, gz, 0f), Mathf.Lerp(0.55f, 1.15f, (float)rng.NextDouble()) * Mathf.Lerp(0.8f, 1.1f, f));
            }
            // flowers: small single-colour clumps along the forest edge
            for (int c = 0; c < 140; c++)
            {
                float cx = Rnd(TX0 + 0.5f, x1), cz = Rnd(TZ0 + 0.5f, TZ1 - 2.3f);
                float f = Forestness(cx, cz);
                if (rng.NextDouble() > Bell(f, 0.3f, 0.14f) * 0.5f) continue;
                bool white = rng.NextDouble() < 0.45;
                int n = rng.Next(2, 5);
                for (int k = 0; k < n; k++)
                {
                    float tx = cx + Rnd(-0.55f, 0.55f), tz = cz + Rnd(-0.55f, 0.55f);
                    if (!Free(tx, tz, 0.2f)) continue;
                    Reserve(tx, tz, 0.2f);
                    FlowerCluster(props, Ground(tx, tz, 0f), white);
                }
            }
            // dry grass: just outside the edge
            for (int c = 0; c < 90; c++)
            {
                float cx = Rnd(TX0 + 4f, x1), cz = Rnd(TZ0 + 0.6f, TZ1 - 2.5f);
                float f = Forestness(cx, cz);
                if (rng.NextDouble() > Bell(f, 0.14f, 0.1f) * 0.45f) continue;
                int n = rng.Next(1, 4);
                for (int k = 0; k < n; k++)
                {
                    float tx = cx + Rnd(-0.5f, 0.5f), tz = cz + Rnd(-0.5f, 0.5f);
                    if (!Free(tx, tz, 0.22f)) continue;
                    Reserve(tx, tz, 0.22f);
                    DryGrass(props, Ground(tx, tz, 0f));
                }
            }
            // spiky tufts: sparse little groups on the open sand, thinning out with distance from the forest
            for (int c = 0; c < 120; c++)
            {
                float cx = Rnd(TX0 + 6f, TX1), cz = Rnd(TZ0 + 0.6f, TZ1 - 2.5f);
                float h = SandHeight(cx, cz);
                if (h < 0.5f) continue;
                float f = Forestness(cx, cz);
                if (f > 0.12f) continue;
                float near = Mathf.Exp(-Mathf.Max(0f, cx - (TX0 + 10f)) / 7f);
                if (rng.NextDouble() > 0.15f + 0.6f * near) continue;
                int n = rng.Next(1, 5);
                for (int k = 0; k < n; k++)
                {
                    float tx = cx + Rnd(-0.6f, 0.6f), tz = cz + Rnd(-0.6f, 0.6f);
                    if (SandHeight(tx, tz) < 0.45f || !Free(tx, tz, 0.25f)) continue;
                    Reserve(tx, tz, 0.25f);
                    SpikeTuft(props, Ground(tx, tz, 0f));
                }
            }
        }

        static void OneTree(Transform parent, Vector3 pos, float s)
        {
            if (rng.NextDouble() < 0.8) PlaceFir(parent, pos, rng.Next(8), s * 0.95f); else PlaceBroadleaf(parent, pos, rng.Next(6), s * 0.85f);
            return;
#pragma warning disable CS0162
            var root = Group("Tree", parent, pos, Rnd(0f, 360f));
            int v = rng.Next(8);
            Mesh tm = CachedMesh("SoftConiferB" + v, () => MeshSoftConifer(0.34f + 0.04f * (v % 3), 1.45f + 0.22f * (v % 4), 2000 + v, Hex(ConiferPal[v % 4, 0]), Hex(ConiferPal[v % 4, 1])));
            Part("Trunk", root, CachedMesh("PuffTrunk", () => MeshCyl(8, 0.07f, 0.04f, 0.9f, true)), Mat("4A3828", "bark"), Vector3.down * 0.05f, Vector3.zero, Vector3.one * s * 0.5f);
            Part("Tree", root, tm, Mat("FFFFFF", "plant"), Vector3.up * 0.1f * s, new Vector3(Rnd(-4f, 4f), 0f, Rnd(-4f, 4f)), new Vector3(s, s * Rnd(0.9f, 1.2f), s));
#pragma warning restore CS0162
        }

        // one big rock + mediums leaning on it + pebbles fading out (on the beach or under water)
        static void RockFamily(Transform parent, Vector3 pos, bool underwater)
        {
            string[][] fams = { new[] { "6F6B69", "7E7874", "5E5A56" }, new[] { "6E5E52", "7C6C5E", "5E5048" }, new[] { "746A62", "847A70", "625A54" } };
            var fam = fams[rng.Next(fams.Length)];
            if (!underwater)
            {
                Boulder(parent, pos + Vector3.down * 0.3f, Rnd(1.1f, 1.6f), fam[0], true);
                Reserve(pos.x, pos.z, 1.1f);
            }
            int nm = rng.Next(underwater ? 1 : 2, underwater ? 4 : 6);
            for (int i = 0; i < nm; i++)
            {
                float a = Rnd(0f, Mathf.PI * 2f), r = Rnd(0.8f, 1.6f);
                float x = pos.x + Mathf.Cos(a) * r, z = pos.z + Mathf.Sin(a) * r;
                Boulder(parent, Ground(x, z, -0.12f), Rnd(0.35f, 0.75f), fam[rng.Next(3)], !underwater);
            }
            int np = rng.Next(8, 18);
            for (int i = 0; i < np; i++)
            {
                float a = Rnd(0f, Mathf.PI * 2f), r = 0.9f + 1.6f * Mathf.Pow((float)rng.NextDouble(), 1.6f);
                float x = pos.x + Mathf.Cos(a) * r, z = pos.z + Mathf.Sin(a) * r;
                Pebble(parent, Ground(x, z, 0f), Mathf.Lerp(0.22f, 0.07f, (r - 0.9f) / 1.6f) * Rnd(0.7f, 1.2f), fam[rng.Next(3)]);
            }
            if (underwater)
            {
                // a little coral and sea grass sheltering around the rock
                string[] coralHex = { "F28C5A", "E86A4A", "FF7F6E", "F6B26B", "D9604A" };
                int nc = rng.Next(2, 6);
                for (int i = 0; i < nc; i++)
                {
                    float a = Rnd(0f, Mathf.PI * 2f), r = Rnd(0.9f, 2.0f);
                    float x = pos.x + Mathf.Cos(a) * r, z = pos.z + Mathf.Sin(a) * r;
                    if (SandHeight(x, z) > -0.3f) continue;
                    if (rng.NextDouble() < 0.6) Coral(parent, Ground(x, z, 0f), coralHex[rng.Next(coralHex.Length)]); else SeaGrass(parent, Ground(x, z, 0f));
                }
            }
        }

        // ================================================================ reference-style vegetation
        static readonly string[,] ConiferPal = { { "17300F", "3E6422" }, { "1C3612", "466A26" }, { "15290D", "385A1E" }, { "203A14", "4E722A" } };

        // smooth soft teardrop-cone tree (solid surface, gentle lumps and tier bulges, dark base -> lit top)
        static Mesh MeshSoftConifer(float R, float Hh, int seed, Color dark, Color light)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            int sides = 22, rows = 28;
            float sd = seed * 1.37f;
            v.Add(new Vector3(0f, 0f, 0f)); col.Add(dark * 0.8f);
            for (int k = 1; k < rows; k++)
            {
                float y01 = k / (float)rows;
                float r;
                if (y01 < 0.27f) { float q = (0.27f - y01) / 0.27f; r = R * Mathf.Sqrt(Mathf.Max(0f, 1f - q * q)); }
                else { float u = (y01 - 0.27f) / 0.73f; r = R * Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(u, 1.7f)), 0.62f) * (1f - 0.3f * u); }
                float tier = 1f + 0.05f * Mathf.Sin(y01 * Mathf.PI * 4f + sd);
                for (int j = 0; j < sides; j++)
                {
                    float a = j * Mathf.PI * 2f / sides;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    float lump = 1f + 0.11f * (Mathf.PerlinNoise(ca * 1.6f + sd, sa * 1.6f + y01 * 2.4f) - 0.5f) * 2f + 0.04f * (Mathf.PerlinNoise(ca * 4f + sd * 2f, sa * 4f + y01 * 6f) - 0.5f) * 2f;
                    float rr = r * lump * tier;
                    v.Add(new Vector3(ca * rr, y01 * Hh, sa * rr));
                    float sh = Mathf.Lerp(0.78f, 1.06f, Mathf.Pow(y01, 0.8f)) * (0.95f + 0.1f * Mathf.PerlinNoise(ca * 3f + sd, y01 * 5f));
                    Color c = Color.Lerp(dark, light, Mathf.Clamp01(y01 * 0.85f + 0.08f)) * sh; c.a = 1f;
                    col.Add(c);
                }
            }
            int tip = v.Count; v.Add(new Vector3(0f, Hh, 0f)); col.Add(light);
            for (int j = 0; j < sides; j++) { int j1 = (j + 1) % sides; t.Add(0); t.Add(1 + j1); t.Add(1 + j); }
            for (int k = 0; k < rows - 2; k++)
                for (int j = 0; j < sides; j++)
                {
                    int j1 = (j + 1) % sides;
                    int a0 = 1 + k * sides + j, b0 = 1 + k * sides + j1, a1 = 1 + (k + 1) * sides + j, b1 = 1 + (k + 1) * sides + j1;
                    t.Add(a0); t.Add(a1); t.Add(b0); t.Add(b0); t.Add(a1); t.Add(b1);
                }
            int last = 1 + (rows - 2) * sides;
            for (int j = 0; j < sides; j++) { int j1 = (j + 1) % sides; t.Add(last + j); t.Add(tip); t.Add(last + j1); }
            return MakeMesh(v, t, col, null, null, "SoftConifer");
        }

        static void TreeGroup(Transform parent, Vector3 pos)
        {
            var root = Group("Tree Group", parent, pos, Rnd(0f, 360f));
            int n = rng.Next(3, 8);
            Material m = Mat("FFFFFF", "plant");
            for (int i = 0; i < n; i++)
            {
                float a = Rnd(0f, Mathf.PI * 2f), r = i == 0 ? 0f : Rnd(0.35f, 1.1f);
                Vector3 lp = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                Vector3 wp = root.TransformPoint(lp);
                float gy = SandHeight(wp.x, wp.z) - pos.y;
                int v = rng.Next(8);
                float s = Rnd(0.75f, 1.3f) * (i == 0 ? 1.15f : 1f);
                Mesh tm = CachedMesh("SoftConifer" + v, () => MeshSoftConifer(0.42f + 0.05f * (v % 3), 1.75f + 0.25f * (v % 4), 2000 + v, Hex(ConiferPal[v % 4, 0]), Hex(ConiferPal[v % 4, 1])));
                Part("Trunk", root, CachedMesh("PuffTrunk", () => MeshCyl(8, 0.07f, 0.04f, 0.9f, true)), Mat("4A3828", "bark"), lp + Vector3.up * (gy - 0.05f), Vector3.zero, Vector3.one * s * 0.5f);
                Part("Tree", root, tm, m, lp + Vector3.up * (gy + 0.12f * s), new Vector3(Rnd(-4f, 4f), Rnd(0f, 360f), Rnd(-4f, 4f)), new Vector3(s, s * Rnd(0.9f, 1.15f), s));
            }
            ContactShadow(pos, 1.3f, 0.45f);
        }

        // low, flat, bright leafy ground-cover carpet made of broad leaves
        static Mesh MeshLeafCarpet(float R, float Hh, int count, int seed, Color c0, Color c1)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f, rr = R * Mathf.Sqrt((float)r.NextDouble());
                float dome = 1f - (rr / R) * (rr / R);
                Vector3 p = new Vector3(Mathf.Cos(a) * rr, Hh * dome * (0.55f + 0.45f * (float)r.NextDouble()), Mathf.Sin(a) * rr);
                float yaw = (float)r.NextDouble() * Mathf.PI * 2f;
                Vector3 flat = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                Vector3 dir = (flat + Vector3.up * (0.15f + 0.35f * (float)r.NextDouble())).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, flat).normalized;
                float shade = Mathf.Lerp(0.72f, 1.08f, dome * 0.6f + 0.4f * (float)r.NextDouble());
                Color cc = Color.Lerp(c0, c1, (float)r.NextDouble() * 0.7f + dome * 0.3f) * shade; cc.a = 1f;
                Color cb = cc * 0.78f; cb.a = 1f;
                AddBlade(v, t, col, p, dir, side, R * 0.34f * (0.75f + 0.5f * (float)r.NextDouble()), R * 0.2f, 0.12f, 2, cb, cc);
            }
            return FoliageMesh(v, t, col, new Vector3(0f, -Hh * 0.6f, 0f), new Vector3(1f, 2.2f, 1f), 0.55f, "LeafCarpet");
        }

        static void LeafCarpet(Transform parent, Vector3 pos, float s)
        {
            string[,] pal = { { "3E6A1E", "7FA83A" }, { "46701F", "8AB043" }, { "37601C", "6E9A33" }, { "4C7826", "96B64C" } };
            int v = rng.Next(4);
            var root = Group("Ground Cover", parent, pos + Vector3.down * 0.03f, Rnd(0f, 360f));
            Part("Leaves", root, CachedMesh("LeafCarpet" + v, () => MeshLeafCarpet(0.62f, 0.26f, 200, 2100 + v, Hex(pal[v, 0]), Hex(pal[v, 1]))), Mat("FFFFFF", "foliage"), Vector3.zero, Vector3.zero, new Vector3(s, s * Rnd(0.8f, 1.2f), s));
        }

        // small cluster of round blossoms (white or yellow-orange) on a leafy base
        static void FlowerCluster(Transform parent, Vector3 pos, bool white)
        {
            var root = Group(white ? "White Flowers" : "Orange Flowers", parent, pos + Vector3.down * 0.03f, Rnd(0f, 360f));
            float s = Rnd(0.7f, 1.1f);
            int v = rng.Next(4);
            string[,] pal = { { "3E6A1E", "7FA83A" }, { "46701F", "8AB043" }, { "37601C", "6E9A33" }, { "4C7826", "96B64C" } };
            Part("Leaves", root, CachedMesh("LeafCarpetS" + v, () => MeshLeafCarpet(0.36f, 0.22f, 90, 2200 + v, Hex(pal[v, 0]), Hex(pal[v, 1]))), Mat("FFFFFF", "foliage"), Vector3.zero, Vector3.zero, Vector3.one * s);
            string[] cols = white ? new[] { "F4F0E4", "FFFFFF", "E8E2D2" } : new[] { "E89A2A", "F2B634", "D9822A", "F4C850" };
            Mesh fl = CachedMesh("Floret", () => MeshIco(1, 23, 0.1f));
            int n = rng.Next(5, 9);
            for (int c = 0; c < n; c++)
            {
                float ca = Rnd(0f, Mathf.PI * 2f), cr = Rnd(0f, 0.26f) * s;
                Vector3 cc = new Vector3(Mathf.Cos(ca) * cr, (0.2f + Rnd(0f, 0.12f)) * s, Mathf.Sin(ca) * cr);
                int m = rng.Next(6, 12);
                Material fm = Mat(cols[rng.Next(cols.Length)], "flower");
                for (int k = 0; k < m; k++)
                {
                    Vector3 o = Random3(0.09f * s); o.y = Mathf.Abs(o.y) * 0.6f;
                    Part("Floret", root, fl, fm, cc + o, Vector3.zero, Vector3.one * Rnd(0.035f, 0.06f) * s);
                }
            }
        }

        static Vector3 Random3(float r) { Vector3 d; do { d = new Vector3(Rnd(-1f, 1f), Rnd(-1f, 1f), Rnd(-1f, 1f)); } while (d.sqrMagnitude > 1f); return d * r; }

        // stiff spiky star-shaped tuft for the open sand
        static Mesh MeshSpikeTuft(int count, int seed, Color c0, Color c1)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f;
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float lean = Mathf.Lerp(22f, 72f, (float)r.NextDouble()) * Mathf.Deg2Rad;
                Vector3 dir = (outward * Mathf.Sin(lean) + Vector3.up * Mathf.Cos(lean)).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
                AddBlade(v, t, col, outward * 0.02f, dir, side, Mathf.Lerp(0.28f, 0.48f, (float)r.NextDouble()), 0.05f, 0.06f, 3, c0, Color.Lerp(c0, c1, 0.5f + 0.5f * (float)r.NextDouble()));
            }
            return FoliageMesh(v, t, col, new Vector3(0f, -0.15f, 0f), new Vector3(1f, 0.6f, 1f), 0.3f, "SpikeTuft");
        }

        static void SpikeTuft(Transform parent, Vector3 pos)
        {
            string[,] pal = { { "5E6A3E", "AEB27A" }, { "66704A", "BCBC8A" }, { "56683A", "9EAA6A" } };
            int v = rng.Next(3);
            var root = Group("Spike Tuft", parent, pos + Vector3.down * 0.02f, Rnd(0f, 360f));
            Part("Blades", root, CachedMesh("SpikeTuft" + v, () => MeshSpikeTuft(34, 2300 + v, Hex(pal[v, 0]), Hex(pal[v, 1]))), Mat("FFFFFF", "grass"), Vector3.zero, Vector3.zero, Vector3.one * Rnd(0.7f, 1.15f));
            ContactShadow(pos, 0.32f, 0.35f);
        }

        // pale yellow dry grass clump
        static void DryGrass(Transform parent, Vector3 pos)
        {
            int v = rng.Next(3);
            var root = Group("Dry Grass", parent, pos + Vector3.down * 0.02f, Rnd(0f, 360f));
            Part("Blades", root, CachedMesh("DryGrass" + v, () =>
            {
                var vv = new List<Vector3>(); var tt = new List<int>(); var cc = new List<Color>();
                var r = new System.Random(2400 + v);
                for (int i = 0; i < 55; i++)
                {
                    float a = (float)r.NextDouble() * Mathf.PI * 2f, rr = (float)r.NextDouble() * 0.1f;
                    Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    float lean = Mathf.Lerp(4f, 34f, (float)r.NextDouble()) * Mathf.Deg2Rad;
                    Vector3 dir = (outward * Mathf.Sin(lean) + Vector3.up * Mathf.Cos(lean)).normalized;
                    AddBlade(vv, tt, cc, outward * rr, dir, Vector3.Cross(Vector3.up, outward).normalized, Mathf.Lerp(0.45f, 0.8f, (float)r.NextDouble()), 0.03f, 0.25f, 4, Hex("B8A458"), Color.Lerp(Hex("E6D890"), Hex("F4EEC0"), (float)r.NextDouble()));
                }
                return FoliageMesh(vv, tt, cc, new Vector3(0f, 0.05f, 0f), new Vector3(1f, 0.6f, 1f), 0.35f, "DryGrass");
            }), Mat("FFFFFF", "grass"), Vector3.zero, Vector3.zero, Vector3.one * Rnd(0.75f, 1.15f));
        }

        // ---- Sandcastle-style vegetation ----
        static readonly string[,] TreeGreens = { { "1C4A22", "5A8A40" }, { "22522A", "6E9A48" }, { "2A5A2C", "7EA650" }, { "1A4426", "4E7E3E" } };

        static void LeafCore(Transform root, float R, Vector3 lp, Vector3 scale, string hex)
        {
            Part("Core", root, CachedMesh("LeafCore", () => MeshIco(3, 91, 0.08f)), Mat(hex, "plant"), lp + new Vector3(0f, R * 0.68f * scale.y, 0f), Vector3.zero, new Vector3(scale.x, scale.y * 0.85f, scale.z) * R * 0.66f);
        }

        static void ForestFill(Transform parent, float x0, float x1, float z0, float z1, int count)
        {
            Vector3 p;
            for (int i = 0; i < count; i++)
                if (FindSpotRect(x0, x1, z0, z1, 0.4f, 0.42f, out p)) PuffTree(parent, p, Rnd(0.75f, 1.35f));
            // under-storey: green bushes filling the gaps between trunks
            for (int i = 0; i < count; i++)
                if (FindSpotRect(x0, x1, z0, z1, 0.4f, 0.22f, out p)) GreenBush(parent, p, Rnd(0.7f, 1.15f));
        }

        // rounded conical tree made of stacked leafy puffs (reads like the reference's dense evergreens)
        static void PuffTree(Transform parent, Vector3 pos, float s)
        {
            var root = Group("Puff Tree", parent, pos + Vector3.down * 0.05f, Rnd(0f, 360f));
            int v = rng.Next(4);
            Material fol = Mat("FFFFFF", "foliage");
            Part("Trunk", root, CachedMesh("PuffTrunk", () => MeshCyl(8, 0.07f, 0.04f, 0.9f, true)), Mat("5A4434", "bark"), Vector3.zero, Vector3.zero, Vector3.one * s);
            int tiers = rng.Next(3, 5);
            float R = 0.62f;
            for (int k = 0; k < tiers; k++)
            {
                int kk = v * 10 + k;
                float f = k / (float)tiers;
                float rk = R * (1f - 0.24f * k);
                LeafCore(root, rk, new Vector3(0f, (0.05f + k * R * 0.62f) * s, 0f), new Vector3(s, s * 0.95f, s), TreeGreens[v, 0]);
                Part("Puff", root, CachedMesh("TreePuff" + kk, () => MeshLeafClump(rk, Mathf.RoundToInt(420 * (1f - 0.2f * (kk % 10))), 1000 + kk, Hex(TreeGreens[kk / 10, 0]), Hex(TreeGreens[kk / 10, 1]))), fol,
                    new Vector3(Rnd(-0.05f, 0.05f), (0.05f + k * R * 0.62f) * s, Rnd(-0.05f, 0.05f)), new Vector3(0f, Rnd(0f, 360f), 0f), new Vector3(s, s * 0.95f, s));
            }
        }

        static void GreenBush(Transform parent, Vector3 pos, float s)
        {
            var root = Group("Green Bush", parent, pos + Vector3.down * 0.04f, Rnd(0f, 360f));
            int v = rng.Next(4);
            LeafCore(root, 0.5f, Vector3.zero, new Vector3(s, s * 0.7f, s), TreeGreens[v, 0]);
            Part("Leaves", root, CachedMesh("BushG" + v, () => MeshLeafClump(0.5f, 340, 1200 + v, Hex(TreeGreens[v, 0]), Hex(TreeGreens[v, 1]))), Mat("FFFFFF", "foliage"), Vector3.zero, Vector3.zero, new Vector3(s, s * 0.7f, s));
        }

        // tall narrow dark conifer (stack of slim puffs)
        static void Conifer(Transform parent, Vector3 pos, float s)
        {
            string[,] cg = { { "16361E", "355E32" }, { "1A3E22", "3E6A36" }, { "203F26", "466E3A" } };
            var root = Group("Conifer", parent, pos + Vector3.down * 0.05f, Rnd(0f, 360f));
            int v = rng.Next(3);
            Part("Trunk", root, CachedMesh("PuffTrunk", () => MeshCyl(8, 0.07f, 0.04f, 0.9f, true)), Mat("4A3828", "bark"), Vector3.zero, Vector3.zero, Vector3.one * s);
            int tiers = rng.Next(4, 6);
            for (int k = 0; k < tiers; k++)
            {
                int kk = v * 10 + k;
                float rk = 0.42f * (1f - 0.17f * k);
                LeafCore(root, rk, new Vector3(0f, (0.15f + k * 0.38f) * s, 0f), new Vector3(s, s * 1.1f, s), cg[v, 0]);
                Part("Puff", root, CachedMesh("ConPuff" + kk, () => MeshLeafClump(rk, Mathf.RoundToInt(300 * (1f - 0.15f * (kk % 10))), 1600 + kk, Hex(cg[kk / 10, 0]), Hex(cg[kk / 10, 1]))), Mat("FFFFFF", "foliage"),
                    new Vector3(0f, (0.15f + k * 0.38f) * s, 0f), new Vector3(0f, Rnd(0f, 360f), 0f), new Vector3(s, s * 1.1f, s));
            }
        }

        // small shrub covered in blossoms: white (true) or yellow-orange (false)
        static void BloomBush(Transform parent, Vector3 pos, bool white)
        {
            var root = Group(white ? "White Bloom Bush" : "Yellow Bush", parent, pos + Vector3.down * 0.04f, Rnd(0f, 360f));
            float s = Rnd(0.5f, 0.9f);
            int v = rng.Next(4);
            Material fol = Mat("FFFFFF", "foliage");
            if (white)
            {
                LeafCore(root, 0.5f, Vector3.zero, new Vector3(s, s * 0.7f, s), TreeGreens[v, 0]);
                Part("Leaves", root, CachedMesh("BushG" + v, () => MeshLeafClump(0.5f, 340, 1200 + v, Hex(TreeGreens[v, 0]), Hex(TreeGreens[v, 1]))), fol, Vector3.zero, Vector3.zero, new Vector3(s, s * 0.7f, s));
                int n = rng.Next(5, 9);
                for (int i = 0; i < n; i++)
                {
                    float a = Rnd(0f, Mathf.PI * 2f), r = Rnd(0.05f, 0.35f) * s;
                    Part("Blossoms", root, CachedMesh("BloomW", () => MeshLeafClump(0.14f, 90, 1700, Hex("D8D2C2"), Hex("FFFDF4"))), fol,
                        new Vector3(Mathf.Cos(a) * r, 0.42f * s, Mathf.Sin(a) * r), new Vector3(0f, Rnd(0f, 360f), 0f), Vector3.one * Rnd(0.9f, 1.4f) * s);
                }
            }
            else
            {
                string[,] yg = { { "8A6A22", "D8A83E" }, { "9A7428", "E6B84A" }, { "7E5E20", "C89234" } };
                int y = rng.Next(3);
                LeafCore(root, 0.42f, Vector3.zero, new Vector3(s, s * 0.75f, s), yg[y, 0]);
                Part("Leaves", root, CachedMesh("BushY" + y, () => MeshLeafClump(0.42f, 260, 1750 + y, Hex(yg[y, 0]), Hex(yg[y, 1]))), fol, Vector3.zero, Vector3.zero, new Vector3(s, s * 0.75f, s));
            }
        }

        static void SageBush(Transform parent, Vector3 pos, float s)
        {
            string[,] sage = { { "6A7238", "A4A45C" }, { "747A3E", "B0AC64" }, { "5E6A36", "949A52" } };
            var root = Group("Sage Bush", parent, pos + Vector3.down * 0.04f, Rnd(0f, 360f));
            int v = rng.Next(3);
            LeafCore(root, 0.42f, Vector3.zero, new Vector3(s, s * 0.65f, s), sage[v, 0]);
            Part("Leaves", root, CachedMesh("BushSage" + v, () => MeshLeafClump(0.42f, 260, 1300 + v, Hex(sage[v, 0]), Hex(sage[v, 1]))), Mat("FFFFFF", "foliage"), Vector3.zero, Vector3.zero, new Vector3(s, s * 0.65f, s));
        }

        // green mound covered in small magenta blossom clusters
        static void FloweringBush(Transform parent, Vector3 pos)
        {
            var root = Group("Flowering Bush", parent, pos + Vector3.down * 0.04f, Rnd(0f, 360f));
            Material fol = Mat("FFFFFF", "foliage");
            float s = Rnd(0.7f, 1.1f);
            int v = rng.Next(4);
            LeafCore(root, 0.5f, Vector3.zero, new Vector3(s, s * 0.7f, s), TreeGreens[v, 0]);
            Part("Leaves", root, CachedMesh("BushG" + v, () => MeshLeafClump(0.5f, 340, 1200 + v, Hex(TreeGreens[v, 0]), Hex(TreeGreens[v, 1]))), fol, Vector3.zero, Vector3.zero, new Vector3(s, s * 0.7f, s));
            string[,] bloom = { { "7A1E5C", "B43A88" }, { "86246A", "C2449A" }, { "6E1A56", "A8307E" } };
            int n = rng.Next(6, 11);
            for (int i = 0; i < n; i++)
            {
                int b = rng.Next(3);
                float a = Rnd(0f, Mathf.PI * 2f), r = Rnd(0.05f, 0.38f) * s;
                float y = 0.5f * 0.7f * s * Mathf.Sqrt(Mathf.Max(0f, 1f - (r / (0.55f * s)) * (r / (0.55f * s)))) + 0.12f * s;
                Part("Blossoms", root, CachedMesh("Bloom" + b, () => MeshLeafClump(0.17f, 110, 1400 + b, Hex(bloom[b, 0]), Hex(bloom[b, 1]))), fol,
                    new Vector3(Mathf.Cos(a) * r, y + 0.06f * s, Mathf.Sin(a) * r), new Vector3(0f, Rnd(0f, 360f), 0f), new Vector3(1.3f, 0.9f, 1.3f) * Rnd(1.0f, 1.5f) * s);
            }
        }

        static void SeaGrass(Transform parent, Vector3 pos)
        {
            string[,] g = { { "123E1E", "2E6A30" }, { "184626", "3A7636" }, { "10381C", "2A6230" } };
            int v = rng.Next(3);
            var root = Group("Sea Grass", parent, pos + Vector3.down * 0.06f, Rnd(0f, 360f));
            float s = Rnd(0.6f, 1.2f);
            Part("Leaves", root, CachedMesh("SeaGrass" + v, () => MeshLeafClump(0.4f, 220, 1500 + v, Hex(g[v, 0]), Hex(g[v, 1]))), Mat("FFFFFF", "foliage"), Vector3.zero, Vector3.zero, new Vector3(s, s * 0.55f, s));
        }

        static void GrassTuft(Transform parent, Vector3 pos)
        {
            var root = Group("Dune Grass", parent, pos, Rnd(0f, 360f));
            int v = rng.Next(3);
            Part("Blades", root, CachedMesh("GrassClump" + v, () => MeshGrassClump(36, 700 + v)), Mat("FFFFFF", "grass"), Vector3.zero, Vector3.zero, Vector3.one * Rnd(0.8f, 1.2f));
        }

        
        static void Shell(Transform parent, Vector3 pos)
        {
            string[] h = { "F7C2BA", "FFF0DC", "F3C9AE", "F2B1C4", "E9D2F0" };
            if (rng.NextDouble() < 0.65)
                Part("Seashell", parent, CachedMesh("Shell", () => MeshShell()), Mat(h[rng.Next(h.Length)], "shell"), pos + Vector3.up * 0.01f, new Vector3(Rnd(-8f, 8f), Rnd(0f, 360f), 0f), Vector3.one * Rnd(0.8f, 1.25f));
            else
                Part("Spiral Shell", parent, CachedMesh("SpiralShell", () => MeshCyl(12, 0.12f, 0.0f, 0.36f, true)), Mat(h[rng.Next(h.Length)], "shell"), pos + Vector3.up * 0.09f, new Vector3(0f, Rnd(0f, 360f), 80f), Vector3.one * Rnd(0.8f, 1.2f));
        }

        static void Starfish(Transform parent, Vector3 pos, string hex)
        {
            var root = Group("Starfish", parent, pos + Vector3.up * 0.04f, Rnd(0f, 72f));
            Mesh arm = CachedMesh("StarArm", () => MeshCyl(8, 0.12f, 0.035f, 0.42f, true));
            Material m = Mat(hex, "shell");
            for (int k = 0; k < 5; k++) Part("Arm", root, arm, m, Vector3.zero, new Vector3(90f, k * 72f, 0f), new Vector3(1f, 1f, 0.45f));
            Part("Center", root, CachedMesh("StarCenter", () => MeshIco(2, 55, 0.0f)), m, Vector3.zero, Vector3.zero, new Vector3(0.15f, 0.06f, 0.15f));
        }

        static void Driftwood(Transform parent, Vector3 pos)
        {
            var root = Group("Driftwood", parent, pos + Vector3.up * 0.08f, Rnd(0f, 360f));
            Material m = Mat(rng.NextDouble() < 0.5 ? "C2AE93" : "A89276", "wood");
            float len = Rnd(1.2f, 2.0f);
            Part("Log", root, CachedMesh("Drift", () => MeshCyl(12, 0.15f, 0.08f, 1f, true)), m, new Vector3(-len * 0.5f, 0f, 0f), new Vector3(0f, 0f, -90f), new Vector3(1f, len, 1f));
            Part("Branch", root, CachedMesh("DriftBranch", () => MeshCyl(8, 0.06f, 0.025f, 0.6f, true)), m, new Vector3(len * 0.1f, 0.02f, 0f), new Vector3(0f, 0f, -60f), Vector3.one);
            ContactShadow(pos, len * 0.55f, 0.4f);
        }

        static void Duck(Transform parent, Vector3 pos)
        {
            var root = Group("Duck", parent, pos, Rnd(0f, 360f));
            Mesh ball = CachedMesh("Ball", () => MeshIco(2, 12, 0f));
            Part("Body", root, ball, Mat("FFF3D6", "plastic"), Vector3.zero, Vector3.zero, new Vector3(0.36f, 0.24f, 0.5f));
            Part("Tail", root, ball, Mat("FFF3D6", "plastic"), new Vector3(0f, 0.08f, -0.24f), new Vector3(-30f, 0f, 0f), new Vector3(0.14f, 0.1f, 0.18f));
            Part("Head", root, ball, Mat("FFF3D6", "plastic"), new Vector3(0f, 0.24f, 0.18f), Vector3.zero, Vector3.one * 0.22f);
            Part("Beak", root, ball, Mat("F29A3A", "plastic"), new Vector3(0f, 0.22f, 0.32f), Vector3.zero, new Vector3(0.1f, 0.05f, 0.12f));
            Part("Eye", root, ball, Mat("2A2420", "plastic"), new Vector3(0.09f, 0.28f, 0.25f), Vector3.zero, Vector3.one * 0.035f);
            Part("Eye", root, ball, Mat("2A2420", "plastic"), new Vector3(-0.09f, 0.28f, 0.25f), Vector3.zero, Vector3.one * 0.035f);
            if (waterRocks.Count < 6) waterRocks.Add(new Vector4(pos.x, pos.z, 0.28f, 0f));
        }

        static void Seaweed(Transform parent, Vector3 pos)
        {
            var root = Group("Seaweed", parent, pos, Rnd(0f, 360f));
            Mesh blade = CachedMesh("Kelp", () => MeshCyl(8, 0.5f, 0.0f, 1f, true));
            string[] g = { "3E8E5A", "5AA867", "2F7A52", "6BAF4F" };
            float maxH = Mathf.Max(0.3f, -pos.y * 0.85f);
            int n = rng.Next(4, 8);
            for (int i = 0; i < n; i++)
                Part("Kelp", root, blade, Mat(g[rng.Next(g.Length)], "plant"), new Vector3(Rnd(-0.18f, 0.18f), 0f, Rnd(-0.18f, 0.18f)), new Vector3(Rnd(-15f, 15f), Rnd(0f, 360f), Rnd(-15f, 15f)), new Vector3(0.14f, Mathf.Min(maxH, Rnd(0.6f, 1.4f)), 0.07f));
        }

        static void Coral(Transform parent, Vector3 pos, string hex)
        {
            var root = Group("Coral", parent, pos, Rnd(0f, 360f));
            Material m = Mat(hex, "coral");
            float maxH = Mathf.Max(0.25f, -pos.y * 0.75f);
            if (rng.NextDouble() < 0.35)
            {
                Part("Brain Coral", root, CachedMesh("BrainCoral", () => MeshIco(3, 88, 0.12f)), m, new Vector3(0f, 0.08f, 0f), Vector3.zero, new Vector3(0.38f, 0.24f, 0.34f) * Rnd(0.8f, 1.3f));
                return;
            }
            Mesh br = CachedMesh("CoralBranch", () => MeshCyl(8, 0.07f, 0.045f, 1f, true));
            Mesh tip = CachedMesh("CoralTip", () => MeshIco(2, 66, 0.08f));
            int n = rng.Next(4, 8);
            for (int i = 0; i < n; i++)
            {
                float h = Mathf.Min(maxH, Rnd(0.3f, 0.7f));
                Quaternion q = Quaternion.Euler(Rnd(-35f, 35f), Rnd(0f, 360f), Rnd(-35f, 35f));
                Part("Branch", root, br, m, Vector3.zero, q.eulerAngles, new Vector3(1f, h, 1f));
                Part("Tip", root, tip, m, q * new Vector3(0f, h, 0f), Vector3.zero, Vector3.one * 0.1f);
                if (rng.NextDouble() < 0.5)
                {
                    Quaternion q2 = q * Quaternion.Euler(Rnd(25f, 45f), Rnd(0f, 360f), 0f);
                    Vector3 basePos = q * new Vector3(0f, h * 0.55f, 0f);
                    Part("Twig", root, br, m, basePos, q2.eulerAngles, new Vector3(0.7f, h * 0.45f, 0.7f));
                    Part("Tip", root, tip, m, basePos + q2 * new Vector3(0f, h * 0.45f, 0f), Vector3.zero, Vector3.one * 0.08f);
                }
            }
        }

        // ================================================================ smooth mesh helpers (no flat shading)
        static Mesh MeshBox() { return MeshRoundedBox(0.16f, 10); }

        static Mesh MeshRoundedBox(float r, int N)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            var map = new Dictionary<Vector3Int, int>();
            Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var n in normals)
            {
                Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 w = Vector3.Cross(n, u);
                var idx = new int[N + 1, N + 1];
                for (int i = 0; i <= N; i++)
                    for (int j = 0; j <= N; j++)
                    {
                        Vector3 p = n * 0.5f + u * ((float)i / N - 0.5f) + w * ((float)j / N - 0.5f);
                        var key = new Vector3Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
                        int id;
                        if (!map.TryGetValue(key, out id))
                        {
                            float lim = 0.5f - r;
                            Vector3 inner = new Vector3(Mathf.Clamp(p.x, -lim, lim), Mathf.Clamp(p.y, -lim, lim), Mathf.Clamp(p.z, -lim, lim));
                            Vector3 d = p - inner;
                            Vector3 q = d.sqrMagnitude > 1e-8f ? inner + d.normalized * r : p;
                            id = v.Count; v.Add(q); map[key] = id;
                        }
                        idx[i, j] = id;
                    }
                for (int i = 0; i < N; i++)
                    for (int j = 0; j < N; j++)
                    {
                        t.Add(idx[i, j]); t.Add(idx[i + 1, j]); t.Add(idx[i, j + 1]);
                        t.Add(idx[i + 1, j]); t.Add(idx[i + 1, j + 1]); t.Add(idx[i, j + 1]);
                    }
            }
            return MakeMesh(v, t, null, null, Vector3.zero, "RoundedBox");
        }

        static Mesh Lathe(List<Vector2> prof, int sides, string name)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            for (int k = 0; k < prof.Count; k++)
                for (int s = 0; s < sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    v.Add(new Vector3(Mathf.Cos(a) * prof[k].x, prof[k].y, Mathf.Sin(a) * prof[k].x));
                }
            for (int k = 0; k < prof.Count - 1; k++)
                for (int s = 0; s < sides; s++)
                {
                    int a = k * sides + s, b = k * sides + (s + 1) % sides, c = (k + 1) * sides + s, d = (k + 1) * sides + (s + 1) % sides;
                    t.Add(a); t.Add(c); t.Add(d); t.Add(a); t.Add(d); t.Add(b);
                }
            return MakeMesh(v, t, null, null, null, name);
        }

        static Mesh MeshCyl(int sides, float rBot, float rTop, float h, bool capTop)
        {
            sides = Mathf.Max(sides, 8);
            float b = Mathf.Min(Mathf.Min(rBot, rTop > 0f ? rTop : rBot), h) * 0.3f;
            var prof = new List<Vector2> { new Vector2(0f, 0f), new Vector2(Mathf.Max(0f, rBot - b), 0f) };
            for (int a = 1; a <= 3; a++) { float ang = a * 30f * Mathf.Deg2Rad; prof.Add(new Vector2(rBot - b + b * Mathf.Sin(ang), b - b * Mathf.Cos(ang))); }
            if (rTop > 0f)
            {
                for (int a = 0; a <= 3; a++) { float ang = a * 30f * Mathf.Deg2Rad; prof.Add(new Vector2(rTop - b + b * Mathf.Cos(ang), h - b + b * Mathf.Sin(ang))); }
                prof.Add(new Vector2(0f, h));
            }
            else
            {
                prof.Add(new Vector2(rBot * 0.62f, h * 0.45f));
                prof.Add(new Vector2(rBot * 0.25f, h * 0.85f));
                prof.Add(new Vector2(0f, h));
            }
            return Lathe(prof, sides, "Cyl");
        }

        static Mesh MeshBlade() { return MeshCyl(6, 0.5f, 0f, 1f, true); }

        static Mesh MeshShell()
        {
            var m = MeshCyl(18, 0.2f, 0f, 0.12f, true);
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                float ang = Mathf.Atan2(v[i].z, v[i].x), r = Mathf.Sqrt(v[i].x * v[i].x + v[i].z * v[i].z);
                v[i].y += 0.018f * Mathf.Cos(ang * 9f) * (r / 0.2f);
                v[i].z *= 1.25f;
            }
            m.vertices = v;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        static Mesh MeshArc(float R, float tube, int segs, int sides)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var centers = new List<Vector3>();
            for (int i = 0; i <= segs; i++)
            {
                float th = Mathf.PI * i / segs;
                Vector3 c = new Vector3(Mathf.Cos(th) * R, Mathf.Sin(th) * R, 0f);
                Vector3 n1 = new Vector3(Mathf.Cos(th), Mathf.Sin(th), 0f);
                centers.Add(c);
                for (int s = 0; s < sides; s++)
                {
                    float ph = s * Mathf.PI * 2f / sides;
                    v.Add(c + (n1 * Mathf.Cos(ph) + Vector3.forward * Mathf.Sin(ph)) * tube);
                }
            }
            for (int i = 0; i < segs; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = i * sides + s, b = i * sides + (s + 1) % sides, c = (i + 1) * sides + s, d = (i + 1) * sides + (s + 1) % sides;
                    Vector3 cc = (centers[i] + centers[i + 1]) * 0.5f;
                    AddOriented(v, t, a, c, d, cc); AddOriented(v, t, a, d, b, cc);
                }
            return MakeMesh(v, t, null, null, null, "Arc");
        }

        static void AddOriented(List<Vector3> v, List<int> t, int a, int b, int c, Vector3 center)
        {
            Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(n, (v[a] + v[b] + v[c]) / 3f - center) < 0f) { t.Add(a); t.Add(c); t.Add(b); }
            else { t.Add(a); t.Add(b); t.Add(c); }
        }

        static Mesh MeshLeaf()
        {
            var v = new List<Vector3>(); var t = new List<int>();
            int L = 12, W = 6;
            for (int side = 0; side < 2; side++)
            {
                int start = v.Count;
                for (int i = 0; i <= L; i++)
                {
                    float z = (float)i / L;
                    float width = 0.3f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp(z * 0.95f + 0.04f, 0f, 1f)), 0.7f);
                    for (int j = 0; j <= W; j++)
                    {
                        float x = ((float)j / W - 0.5f) * 2f * width;
                        float y = -0.35f * z * z + Mathf.Abs(x) * 0.25f - (side == 1 ? 0.012f : 0f);
                        v.Add(new Vector3(x, y, z));
                    }
                }
                for (int i = 0; i < L; i++)
                    for (int j = 0; j < W; j++)
                    {
                        int a = start + i * (W + 1) + j, b = a + 1, c = a + W + 1, d = c + 1;
                        if (side == 0) { t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); }
                        else { t.Add(a); t.Add(b); t.Add(c); t.Add(b); t.Add(d); t.Add(c); }
                    }
            }
            return MakeMesh(v, t, null, null, null, "Leaf");
        }

        static Mesh MeshQuad()
        {
            var v = new List<Vector3> { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f) };
            var uv = new List<Vector2> { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            var t = new List<int> { 0, 2, 1, 1, 2, 3 };
            return MakeMesh(v, t, null, uv, null, "Quad");
        }

        static Mesh MeshIco(int subdiv, int seed, float jitter)
        {
            float g = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3> {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1) };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var t = new List<int> { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                                    3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            for (int s = 0; s < subdiv; s++)
            {
                var cache = new Dictionary<long, int>();
                var nt = new List<int>();
                for (int k = 0; k < t.Count; k += 3)
                {
                    int a = t[k], b = t[k + 1], c = t[k + 2];
                    int ab = Mid(v, cache, a, b), bc = Mid(v, cache, b, c), ca = Mid(v, cache, c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                t = nt;
            }
            float sd = seed * 0.731f;
            var r = new System.Random(seed);
            var cols = new List<Color>();
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 d = v[i];
                float amp = jitter * (Mathf.Sin(d.x * 2.3f + sd) * 0.5f + Mathf.Sin(d.y * 3.1f + sd * 1.7f) * 0.35f + Mathf.Sin(d.z * 2.7f + sd * 0.6f) * 0.45f + Mathf.Sin((d.x + d.z) * 4.1f + sd) * 0.2f);
                v[i] = d * (1f + amp);
                float j = 1f + ((float)r.NextDouble() - 0.5f) * 0.06f + d.y * 0.04f;
                cols.Add(new Color(j, j, j, 1f));
            }
            return MakeMesh(v, t, cols, null, Vector3.zero, "Ico");
        }

        static int Mid(List<Vector3> v, Dictionary<long, int> cache, int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            int idx;
            if (cache.TryGetValue(key, out idx)) return idx;
            v.Add(((v[a] + v[b]) * 0.5f).normalized);
            cache[key] = v.Count - 1;
            return v.Count - 1;
        }

        // Shared vertices + RecalculateNormals = smooth shading. vertColors are sRGB per vertex.
        static int nanCount = 0;
        static Mesh MakeMesh(IList<Vector3> v, IList<int> t, IList<Color> vertColors, IList<Vector2> uvs, Vector3? center, string name)
        {
            var idx = new int[t.Count];
            for (int k = 0; k < t.Count; k += 3)
            {
                int i0 = t[k], i1 = t[k + 1], i2 = t[k + 2];
                if (center.HasValue)
                {
                    Vector3 a = v[i0], b = v[i1], c = v[i2];
                    if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - center.Value) < 0f) { int tmp = i1; i1 = i2; i2 = tmp; }
                }
                idx[k] = i0; idx[k + 1] = i1; idx[k + 2] = i2;
            }
            var verts = new Vector3[v.Count];
            var cols = new Color[v.Count];
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 vv = v[i];
                if (float.IsNaN(vv.x) || float.IsNaN(vv.y) || float.IsNaN(vv.z) || float.IsInfinity(vv.x) || float.IsInfinity(vv.y) || float.IsInfinity(vv.z)) { vv = Vector3.zero; nanCount++; }
                verts[i] = vv;
                Color c = vertColors != null ? (rawVertexColors ? vertColors[i] : vertColors[i].linear) : Color.white;
                c.a = 1f;
                cols[i] = c;
            }
            var m = new Mesh { name = name };
            if (verts.Length > 65000) m.indexFormat = IndexFormat.UInt32;
            m.vertices = verts;
            m.colors = cols;
            if (uvs != null) { var uv = new Vector2[v.Count]; for (int i = 0; i < v.Count; i++) uv[i] = uvs[i]; m.uv = uv; }
            m.triangles = idx;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        static Mesh CachedMesh(string key, System.Func<Mesh> make)
        {
            Mesh m;
            if (meshCache.TryGetValue(key, out m) && m != null) return m;
            int nan0 = nanCount;
            Mesh made = make();
            int mv = made.vertexCount;
            m = SaveMesh(made, "V3_" + key);
            meshCache[key] = m;
            if (mv == 0 || m.vertexCount == 0 || nanCount != nan0) notes.Add("MESH WARNING " + key + ": made v=" + mv + ", saved v=" + m.vertexCount + ", NaN verts fixed=" + (nanCount - nan0));
            return m;
        }

        static Mesh SaveMesh(Mesh m, string name)
        {
            string p = MeshDir + "/" + name + ".asset";
            m.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(p);
            if (existing != null)
            {
                existing.Clear();
                EditorUtility.CopySerialized(m, existing);
                Object.DestroyImmediate(m);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(m, p);
            return m;
        }

        // ================================================================ object / material helpers
        static Transform Group(string name, Transform parent, Vector3 pos, float yaw)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.position = pos;
            t.rotation = Quaternion.Euler(0f, yaw, 0f);
            return t;
        }

        static GameObject Part(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Vector3 localEuler, Vector3 localScale)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static void SetupWater(Material m)
        {
            if (islandScene)
            {
                // brighter, clearer turquoise like the Sandcastle island shot
                m.SetColor("_ShallowColor", Hex("A2E8E0")); m.SetColor("_MidColor", Hex("34C0C6")); m.SetColor("_DeepColor", Hex("1A8EAA"));
                m.SetColor("_GreenColor", Hex("5CCB9C")); m.SetFloat("_GreenAmount", 0.0f);
                m.SetFloat("_ShallowAlpha", 0.04f); m.SetFloat("_DeepAlpha", 0.26f); m.SetFloat("_DeepDepth", 1.7f);
                m.SetFloat("_WaveHeight", 0.05f); m.SetFloat("_Refraction", 1f); m.SetFloat("_RefractStrength", 0.025f);
                m.SetFloat("_Gloss", 520f); m.SetFloat("_SpecBoost", 0.12f); m.SetColor("_GlowColor", new Color(0.25f, 1.6f, 2.6f, 1f));
                return;
            }
            m.SetColor("_ShallowColor", Hex("A8EBDD"));
            m.SetColor("_MidColor", Hex("3FCDC3"));
            m.SetColor("_DeepColor", Hex("0E8A86"));
            m.SetColor("_GreenColor", Hex("5CCB9C"));
            m.SetFloat("_GreenAmount", 0.2f);
            m.SetFloat("_ShallowAlpha", 0.06f);
            m.SetFloat("_DeepAlpha", 0.42f);
            m.SetFloat("_DeepDepth", 1.15f);
            m.SetFloat("_WaveHeight", 0.06f);
            m.SetFloat("_Refraction", 1f);
            m.SetFloat("_RefractStrength", 0.025f);
            m.SetFloat("_Gloss", 520f);
            m.SetFloat("_SpecBoost", 0.12f);
            m.SetColor("_GlowColor", new Color(0.25f, 1.6f, 2.6f, 1f));
        }

        static Material SandMat() { return Mat("FFFFFF", "sand"); }

        static Material Mat(string hex, string kind)
        {
            string key = hex + "_" + kind;
            Material m;
            if (matCache.TryGetValue(key, out m) && m != null) return m;
            m = GetOrCreateMat("V3_" + key, litShader);
            m.SetColor("_BaseColor", Muted(Hex(hex), kind));
            if (litIsCustom)
            {
                float bumpFine = 0f, bumpFineScale = 24f, ripple = 0f, roughVar = 0f, grain = 0f, transl = 0f, flipBack = 1f, cull = 2f, rimScale = 1f;
                float noise = 0.2f, noiseScale = 2f, bump = 0.2f, bumpScale = 4f, speckle = 0f, speckleScale = 14f, gloss = 24f, spec = 0.06f;
                switch (kind)
                {
                    case "sand": noise = 0.25f; noiseScale = 0.5f; bump = 0.25f; bumpScale = 2.5f; speckle = 1f; speckleScale = 14f; gloss = 16f; spec = 0.04f; bumpFine = 0.6f; bumpFineScale = 26f; ripple = 1f; break;
                    case "bark": noise = 0.35f; noiseScale = 3f; bump = 0.55f; bumpScale = 7f; grain = 1f; gloss = 10f; spec = 0.03f; bumpFine = 0.4f; bumpFineScale = 18f; break;
                    case "foliage": noise = 0.18f; noiseScale = 2.5f; bump = 0.1f; bumpScale = 8f; gloss = 18f; spec = 0.03f; transl = 0.15f; flipBack = 0f; cull = 0f; rimScale = 0.12f; break;
                    case "thatch": noise = 0.25f; noiseScale = 4f; bump = 0.15f; bumpScale = 9f; gloss = 10f; spec = 0.02f; transl = 0.15f; flipBack = 0f; cull = 0f; break;
                    case "grass": noise = 0.15f; noiseScale = 3f; bump = 0f; gloss = 14f; spec = 0.03f; transl = 0.5f; flipBack = 0f; cull = 0f; rimScale = 0.2f; break;
                    case "sandprop": noise = 0.2f; noiseScale = 2f; bump = 0.3f; bumpScale = 6f; speckle = 0.7f; speckleScale = 22f; gloss = 16f; spec = 0.04f; break;
                    case "rock": noise = 0.4f; noiseScale = 0.9f; bump = 0.55f; bumpScale = 2.4f; speckle = 0.5f; speckleScale = 10f; gloss = 20f; spec = 0.08f; bumpFine = 0.7f; bumpFineScale = 9f; roughVar = 0.85f; break;
                    case "wood": noise = 0.3f; noiseScale = 3f; bump = 0.3f; bumpScale = 5f; gloss = 24f; spec = 0.06f; break;
                    case "plant": noise = 0.25f; noiseScale = 2.5f; bump = 0.25f; bumpScale = 6f; gloss = 30f; spec = 0.1f; break;
                    case "flower": noise = 0.1f; bump = 0f; gloss = 40f; spec = 0.15f; break;
                    case "plastic": noise = 0.05f; bump = 0.05f; gloss = 60f; spec = 0.25f; break;
                    case "shell": noise = 0.15f; bump = 0.15f; bumpScale = 8f; gloss = 50f; spec = 0.2f; break;
                    case "coral": noise = 0.3f; noiseScale = 4f; bump = 0.45f; bumpScale = 9f; gloss = 20f; spec = 0.05f; break;
                }
                m.SetFloat("_Noise", noise); m.SetFloat("_NoiseScale", noiseScale);
                m.SetFloat("_Bump", bump); m.SetFloat("_BumpScale", bumpScale);
                m.SetFloat("_Speckle", speckle); m.SetFloat("_SpeckleScale", speckleScale);
                m.SetFloat("_Gloss", gloss); m.SetFloat("_Spec", spec);
                m.SetFloat("_Wrap", 0.45f); m.SetFloat("_Caustics", 1f);
                m.SetColor("_EmissionColor", Color.black);
                m.SetFloat("_BumpFine", bumpFine); m.SetFloat("_BumpFineScale", bumpFineScale); m.SetFloat("_Ripple", ripple);
                m.SetFloat("_RoughVar", roughVar); m.SetFloat("_Grain", grain); m.SetFloat("_Translucency", transl);
                m.SetFloat("_FlipBack", flipBack); m.SetFloat("_Cull", cull); m.SetFloat("_RimScale", rimScale);
                m.SetFloat("_SandPalette", kind == "sand" ? 1f : 0f);
                m.SetFloat("_SandPropTint", kind == "sandprop" ? 1f : 0f);
                m.SetFloat("_FoliageTint", kind == "foliage" || kind == "grass" || kind == "plant" ? 1f : 0f);
                m.SetFloat("_WindAmount", kind == "grass" ? 1.4f : kind == "foliage" ? 1f : kind == "flower" ? 0.8f : kind == "plant" ? 0.6f : kind == "bark" ? 0.5f : kind == "thatch" ? 0.12f : kind == "coral" ? 0.25f : 0f);
            }
            else if (kind == "foliage" || kind == "grass" || kind == "thatch") { m.SetFloat("_Cull", 0f); }
            else
            {
                m.SetFloat("_Smoothness", kind == "plastic" ? 0.5f : 0.15f);
            }
            EditorUtility.SetDirty(m);
            matCache[key] = m;
            return m;
        }

        // pull prop colours away from saturated toy colours toward natural, slightly greyed tones
        static Color Muted(Color c, string kind)
        {
            float desat = 0.2f, dark = 1f;
            switch (kind)
            {
                case "sand": desat = 0f; break;
                case "sandprop": desat = 0.1f; break;
                case "plant": case "foliage": case "grass": desat = 0.12f; dark = 0.95f; break;
                case "flower": desat = 0.3f; break;
                case "rock": desat = 0.25f; break;
                case "wood": case "bark": desat = 0.25f; dark = 0.95f; break;
                case "plastic": desat = 0.3f; break;
                case "coral": desat = 0.35f; break;
            }
            float l = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
            Color o = Color.Lerp(c, new Color(l, l, l), desat) * dark;
            o.a = c.a;
            return o;
        }

        static Material EmissiveMat(string hex, float intensity)
        {
            string key = "E_" + hex + "_" + intensity.ToString("0.0");
            Material m;
            if (matCache.TryGetValue(key, out m) && m != null) return m;
            m = GetOrCreateMat("V3_" + key.Replace('.', '_'), litShader);
            Color c = Hex(hex);
            m.SetColor("_BaseColor", c * 0.4f);
            m.SetColor("_EmissionColor", c.linear * intensity);
            if (!litIsCustom) m.EnableKeyword("_EMISSION");
            else { m.SetFloat("_Noise", 0f); m.SetFloat("_Bump", 0f); m.SetFloat("_Speckle", 0f); m.SetFloat("_Spec", 0f); m.SetFloat("_Gloss", 8f); m.SetFloat("_Wrap", 0.45f); m.SetFloat("_Caustics", 0f); }
            EditorUtility.SetDirty(m);
            matCache[key] = m;
            return m;
        }

        static Material GetOrCreateMat(string name, Shader s)
        {
            string p = MatDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(s); AssetDatabase.CreateAsset(m, p); }
            else if (s != null && m.shader != s) m.shader = s;
            return m;
        }

        static Color Hex(string hex) { Color c; ColorUtility.TryParseHtmlString("#" + hex, out c); return c; }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ================================================================ status + previews
        static void WriteStatus()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine(Version);
                sb.AppendLine("time=" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("water=" + lastWaterKind);
                sb.AppendLine("litCustom=" + litIsCustom);
                foreach (var n in notes) sb.AppendLine("note: " + n);
                string[] names = { "SupraNova/CozyLit", "SupraNova/CozyWaterHLSL", "SupraNova/ContactShadow", "SupraNova/PastelGradientSky" };
                foreach (var nm in names)
                {
                    var s = Shader.Find(nm);
                    if (s == null) { sb.AppendLine("shader " + nm + ": NOT FOUND"); continue; }
                    sb.AppendLine("shader " + nm + ": hasError=" + ShaderUtil.ShaderHasError(s));
                    foreach (var msg in ShaderUtil.GetShaderMessages(s))
                        sb.AppendLine("   " + msg.severity + " line " + msg.line + ": " + msg.message);
                }
                Directory.CreateDirectory(PreviewDir);
                File.WriteAllText(StatusPath, sb.ToString());
            }
            catch (System.Exception e) { Debug.LogError("[CozyBeach] Could not write status: " + e); }
        }

        public static string RenderPreview(string fileName)
        {
            var cam = Camera.main;
            if (cam == null) { var go = GameObject.Find("Main Camera"); if (go != null) cam = go.GetComponent<Camera>(); }
            if (cam == null) { notes.Add("No Main Camera for preview."); return null; }
            const int W = 1600, H = 900;
            bool prevAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 4; rt.filterMode = FilterMode.Bilinear; rt.anisoLevel = 4;
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.filterMode = FilterMode.Bilinear; tex.anisoLevel = 4;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                Directory.CreateDirectory(PreviewDir);
                string path = Path.Combine(PreviewDir, fileName);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                notes.Add("Preview saved: " + path);
                return path;
            }
            finally
            {
                RenderTexture.active = prevActive;
                cam.targetTexture = prevTarget;
                rt.Release();
                Object.DestroyImmediate(rt);
                ShaderUtil.allowAsyncCompilation = prevAsync;
            }
        }
    }
}
