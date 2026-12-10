// SupraNova - Vegetation Lab: three grasses replicated from the user's Sandcastle clips (3Grasses.mp4, Blue_Grama_Grass.mp4).
//   Blue Grama    - olive-tan fountain tuft: many fine blades arching outward, sandy-yellow tips (#6A561E -> #846D2D -> #B39760)
//   Green Carpet  - lush low mound: dense short blades, patches merge into a soft cushion (#3F5A16 -> #6B7B26 -> #A3B04E)
//   Spiky Bunch   - taller stiff fan of pointed blades, straw-touched tips (#3E5218 -> #707833 -> #B29D64)
// Each grass gets 4 variants saved as durable assets in Assets/CozyBeach/Vegetation/ (meshes, one shared material, prefabs),
// so they can be dragged into any scene. Wind: CozyLit grass material (_WindAmount 1.4), bends from each tuft's base.
// Menu: SupraNova > Vegetation Lab (renders Preview/vegetation_lab_*.png)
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
        const string VegDir = Root + "/Vegetation";
        const string VegLabPath = Root + "/VegetationLab.unity";

        [MenuItem("SupraNova/Vegetation Lab")]
        public static void BuildVegetationLabMenu()
        {
            notes.Clear();
            try { BuildVegetationLab(); } catch (System.Exception e) { notes.Add("VEGETATION LAB EXCEPTION: " + e); Debug.LogError("[CozyBeach] Vegetation Lab failed: " + e); }
            WriteStatus();
        }

        // ---------------------------------------------------------------- grass meshes
        static Mesh MeshBlueGrama(int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            Color c0 = Hex("4E4A1C"), c1 = Hex("8A7E34"), c2 = Hex("A89B55");
            int n = 140 + r.Next(30);
            for (int i = 0; i < n; i++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f, rr = (float)r.NextDouble() * 0.09f;
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float lean = Mathf.Lerp(4f, 34f, Mathf.Pow((float)r.NextDouble(), 1.3f)) * Mathf.Deg2Rad;   // vase: upright bunch, tips curve outward
                Vector3 dir = (outward * Mathf.Sin(lean) + Vector3.up * Mathf.Cos(lean)).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
                float len = Mathf.Lerp(0.36f, 0.62f, (float)r.NextDouble());
                Color tip = Color.Lerp(c1, c2, (float)r.NextDouble());
                AddBlade(v, t, col, outward * rr, dir, side, len, 0.03f, Mathf.Lerp(0.2f, 0.45f, (float)r.NextDouble()), 5, c0, tip);
            }
            return FoliageMesh(v, t, col, new Vector3(0f, 0.1f, 0f), new Vector3(1f, 0.5f, 1f), 0.5f, "BlueGrama" + seed);
        }

        static Mesh MeshGreenCarpet(int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            Color c0 = Hex("3A5A16"), c1 = Hex("5E8A26"), c2 = Hex("7FA23A");
            int n = 200 + r.Next(40);
            for (int i = 0; i < n; i++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f, rr = Mathf.Sqrt((float)r.NextDouble()) * 0.26f;
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float centre = 1f - rr / 0.26f;                                   // longer, more upright blades in the middle: a soft mound
                float lean = Mathf.Lerp(55f, 8f, centre) * Mathf.Deg2Rad + ((float)r.NextDouble() - 0.5f) * 0.6f;   // dome: upright middle, outer blades lean out
                Vector3 dir = (outward * Mathf.Sin(lean) + Vector3.up * Mathf.Cos(lean)).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
                float len = Mathf.Lerp(0.16f, 0.34f, centre) * Mathf.Lerp(0.8f, 1.2f, (float)r.NextDouble());
                Color tip = Color.Lerp(c1, c2, (float)r.NextDouble());
                AddBlade(v, t, col, outward * rr, dir, side, len, 0.05f, 0.3f, 3, c0, tip);
            }
            return FoliageMesh(v, t, col, new Vector3(0f, 0.02f, 0f), new Vector3(1f, 0.9f, 1f), 0.65f, "GreenCarpet" + seed);
        }

        static Mesh MeshSpikyBunch(int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            Color c0 = Hex("3E5218"), c1 = Hex("707833"), straw = Hex("B29D64");
            int n = 30 + r.Next(10);
            for (int i = 0; i < n; i++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f, rr = (float)r.NextDouble() * 0.06f;
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float lean = Mathf.Lerp(8f, 52f, (float)r.NextDouble()) * Mathf.Deg2Rad;   // fan, blades arch outward
                Vector3 dir = (outward * Mathf.Sin(lean) + Vector3.up * Mathf.Cos(lean)).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
                float len = Mathf.Lerp(0.42f, 0.85f, (float)r.NextDouble());
                Color tip = r.NextDouble() < 0.3 ? Color.Lerp(c1, straw, 0.7f) : Color.Lerp(c1, Hex("8E9C3C"), (float)r.NextDouble());
                AddBlade(v, t, col, outward * rr, dir, side, len, 0.045f, 0.3f, 5, c0, tip);
            }
            return FoliageMesh(v, t, col, new Vector3(0f, -0.1f, 0f), new Vector3(1f, 0.45f, 1f), 0.4f, "SpikyBunch" + seed);
        }

        // ---------------------------------------------------------------- durable assets
        static void EnsureVegFolders()
        {
            if (!AssetDatabase.IsValidFolder(VegDir)) AssetDatabase.CreateFolder(Root, "Vegetation");
            if (!AssetDatabase.IsValidFolder(VegDir + "/Meshes")) AssetDatabase.CreateFolder(VegDir, "Meshes");
        }

        static Mesh SaveVegMesh(Mesh m, string name)
        {
            string path = VegDir + "/Meshes/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            m.name = name;
            if (existing != null) { existing.Clear(); EditorUtility.CopySerialized(m, existing); Object.DestroyImmediate(m); EditorUtility.SetDirty(existing); return existing; }
            AssetDatabase.CreateAsset(m, path);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        static Material VegGrassMaterial()
        {
            string path = VegDir + "/Grass.mat";
            var src = Mat("FFFFFF", "grass");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
            else { m.shader = src.shader; m.CopyPropertiesFromMaterial(src); }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Builds the 3 grasses x 4 variants as prefabs. Returns prefab lists keyed by grass name.</summary>
        public static Dictionary<string, List<GameObject>> BuildGrassPrefabs()
        {
            EnsureVegFolders();
            var mat = VegGrassMaterial();
            var result = new Dictionary<string, List<GameObject>>();
            var kinds = new (string name, System.Func<int, Mesh> make)[] { ("BlueGrama", new System.Func<int, Mesh>(MeshBlueGrama)), ("GreenCarpet", new System.Func<int, Mesh>(MeshGreenCarpet)), ("SpikyBunch", new System.Func<int, Mesh>(MeshSpikyBunch)) };
            foreach (var k in kinds)
            {
                var list = new List<GameObject>();
                for (int v = 0; v < 4; v++)
                {
                    var mesh = SaveVegMesh(k.make(4100 + v * 17 + k.name.Length), "Grass_" + k.name + "_" + v);
                    var go = new GameObject("Grass_" + k.name + "_" + v, typeof(MeshFilter), typeof(MeshRenderer));
                    go.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On;
                    string pp = VegDir + "/Grass_" + k.name + "_" + v + ".prefab";
                    var prefab = PrefabUtility.SaveAsPrefabAsset(go, pp);
                    Object.DestroyImmediate(go);
                    list.Add(prefab);
                }
                result[k.name] = list;
            }
            AssetDatabase.SaveAssets();
            notes.Add("Grass prefabs saved to " + VegDir + " (BlueGrama, GreenCarpet, SpikyBunch x 4 variants)");
            return result;
        }

        // paint a patch like Sandcastle's brush: a loose clump, denser in the middle, random scale / yaw
        static void PaintGrassPatch(Transform parent, List<GameObject> variants, Vector3 centre, float radius, int count, float scale)
        {
            for (int i = 0; i < count; i++)
            {
                float a = Rnd(0f, Mathf.PI * 2f), d = Mathf.Pow(Rnd(0f, 1f), 0.75f) * radius;
                Vector3 p = centre + new Vector3(Mathf.Cos(a) * d * Rnd(0.8f, 1.2f), 0f, Mathf.Sin(a) * d);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(variants[rng.Next(variants.Count)], parent);
                inst.transform.position = p;
                inst.transform.rotation = Quaternion.Euler(0f, Rnd(0f, 360f), 0f);
                inst.transform.localScale = Vector3.one * scale * Rnd(0.75f, 1.25f);
            }
        }

        public static void BuildVegetationLab()
        {
            islandScene = false;
            meshCache.Clear(); matCache.Clear(); placed.Clear(); waterRocks.Clear(); nightLights.Clear();
            rng = new System.Random(23);
            litShader = Shader.Find("SupraNova/CozyLit");
            litIsCustom = litShader != null && !ShaderUtil.ShaderHasError(litShader);
            if (!litIsCustom) litShader = Shader.Find("Universal Render Pipeline/Lit");
            var grasses = BuildGrassPrefabs();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            var sun = new GameObject("Warm Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.8f; sun.shadowBias = 0.04f; sun.shadowNormalBias = 0.35f;
            var fill = new GameObject("Horizon Fill").AddComponent<Light>();
            fill.type = LightType.Directional; fill.shadows = LightShadows.None;

            // pale sand ground with faint raked lines (palette-driven sand shader reads height data from vertex colour)
            var gv = new List<Vector3>(); var gc = new List<Color>(); var gt = new List<int>();
            int N = 60; float W = 30f, D = 18f;
            for (int j = 0; j <= N; j++) for (int i = 0; i <= N; i++)
                {
                    float x = -W * 0.5f + W * i / N, z = -D * 0.5f + D * j / N;
                    gv.Add(new Vector3(x, 0.03f * Mathf.Sin(x * 1.3f + z * 0.4f), z));
                    gc.Add(new Color(0.55f, Mathf.PerlinNoise(x * 0.55f, z * 0.55f) * 0.4f, Mathf.PerlinNoise(x * 0.11f + 20f, z * 0.11f), 1f));
                }
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { int a = j * (N + 1) + i, b = a + 1, c = a + N + 1, d = c + 1; gt.Add(a); gt.Add(c); gt.Add(b); gt.Add(b); gt.Add(c); gt.Add(d); }
            rawVertexColors = true;
            Mesh gm; try { gm = MakeMesh(gv, gt, gc, null, null, "VegLabGround"); } finally { rawVertexColors = false; }
            var ground = Part("Ground", null, SaveMesh(gm, "V9_VegLabGround"), SandMat(), Vector3.zero, Vector3.zero, Vector3.one);
            shadowRoot = new GameObject("Contact Shadows").transform;

            // three painted patches (like the clips) + a labelled lineup of every variant in front
            string[] order = { "BlueGrama", "GreenCarpet", "SpikyBunch" };
            float[] scale = { 1f, 1f, 1f };
            var roots = new List<Transform>();
            for (int g = 0; g < 3; g++)
            {
                var root = new GameObject(order[g] + " Patch").transform;
                roots.Add(root);
                float cx = -8.5f + g * 8.5f;
                PaintGrassPatch(root, grasses[order[g]], new Vector3(cx, 0f, 2.2f), 2.6f, order[g] == "GreenCarpet" ? 70 : 55, scale[g]);
                PaintGrassPatch(root, grasses[order[g]], new Vector3(cx + 1.8f, 0f, 4.2f), 1.3f, 18, scale[g]);
                var line = new GameObject(order[g] + " Variants").transform;
                roots.Add(line);
                for (int v = 0; v < 4; v++)
                {
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(grasses[order[g]][v], line);
                    inst.transform.position = new Vector3(cx - 2.1f + v * 1.4f, 0f, -2.6f);
                    inst.transform.localScale = Vector3.one * 1.4f;
                }
            }
            foreach (var r in roots) ApplyWindBases(r);

            volumeOverride = "/VegetationLabVolume.asset";
            var vol = new GameObject("Cozy Post Volume").AddComponent<Volume>();
            vol.isGlobal = true;
            try { vol.sharedProfile = BuildVolumeProfile(); } finally { volumeOverride = null; }
            Tonemapping tmap; if (vol.sharedProfile.TryGet(out tmap)) { tmap.mode.Override(TonemappingMode.None); EditorUtility.SetDirty(vol.sharedProfile); }

            var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 30f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 200f; cam.clearFlags = CameraClearFlags.SolidColor;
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
            ap.profile = vol.sharedProfile; ap.cycleList = looks.ToArray();
            ap.SetAll(looks.Find(l => l.name == "Sandcastle Demo") ?? (looks.Count > 0 ? looks[0] : null));
            var arc = lmGo.AddComponent<CozySunArc>();
            arc.lighting = lm; arc.cam = cam; arc.center = Vector3.zero; arc.radius = 18f;

            // previews: all three from above (like the clips), then a close look at each
            camGo.transform.position = new Vector3(0f, 14f, -12f); camGo.transform.LookAt(new Vector3(0f, 0f, 1.2f));
            RenderPreview("vegetation_lab_wide.png");
            camGo.transform.position = new Vector3(0f, 8.5f, -8.2f); camGo.transform.LookAt(new Vector3(0f, 0f, 1.6f));   // same framing as the user's Sandcastle close-up
            RenderPreview("vegetation_lab_compare.png");
            for (int g = 0; g < 3; g++)
            {
                float cx = -8.5f + g * 8.5f;
                camGo.transform.position = new Vector3(cx, 5.2f, -2.6f); camGo.transform.LookAt(new Vector3(cx, 0f, 2.4f));
                RenderPreview("vegetation_lab_" + order[g] + ".png");
            }
            camGo.transform.position = new Vector3(0f, 14f, -12f); camGo.transform.LookAt(new Vector3(0f, 0f, 1.2f));
            EditorSceneManager.SaveScene(scene, VegLabPath);
            AssetDatabase.SaveAssets();
            notes.Add("Vegetation Lab saved: " + VegLabPath);
        }
    }
}
