// SupraNova - Seamless Water for the Water Lab (added alongside Claude's builder; does not modify it).
// Menu: SupraNova > Water Lab > Apply Seamless Water (+ previews)
//   1. backs up Claude's WaterLab scene / materials / fluid textures once to Assets/CozyBeach/_Backup_Claude_<timestamp>/
//   2. re-bakes the sim's initial sand height with a gentle continuous slope under the water (removes the long diagonal
//      "finger" sandbars and the sharp shelf ledge that showed as streaks / hard bands through the water)
//   3. swaps the water to SupraNova/SeamlessWater (new material) and the sand to a copy of its material with weak caustics
//   4. renders Preview/waterlab_seamless_*.png and writes Preview/waterlab_seamless_status.txt
// Runs once automatically after compiling (guarded by the status file), only while the WaterLab scene is open.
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
    public static class SeamlessWaterAuto
    {
        static SeamlessWaterAuto()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += () =>
            {
                if (SessionState.GetBool(BuildCozyBeach.SeamlessKey, false)) return;
                string st = BuildCozyBeach.SeamlessStatusPath;
                if (File.Exists(st) && File.ReadAllText(st).Contains(BuildCozyBeach.SeamlessVersion)) return;
                SessionState.SetBool(BuildCozyBeach.SeamlessKey, true);
                BuildCozyBeach.ApplySeamlessWater(true);
            };
        }
    }

    public static partial class BuildCozyBeach
    {
        public const string SeamlessVersion = "seamless=2";
        public const string SeamlessKey = "SupraNova.SeamlessWater.Ran.2";
        public static string SeamlessStatusPath { get { return Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Preview", "waterlab_seamless_status.txt"); } }
        const string BackupDir = "Assets/CozyBeach/_Backup_Claude_20261210_1600";
        static readonly List<string> sNotes = new List<string>();

        [MenuItem("SupraNova/Water Lab/Apply Seamless Water (+ previews)")]
        public static void ApplySeamlessWaterMenu() { ApplySeamlessWater(false); }

        public static void ApplySeamlessWater(bool auto)
        {
            sNotes.Clear();
            try { ApplySeamlessInner(auto); }
            catch (System.Exception e) { sNotes.Add("EXCEPTION: " + e); Debug.LogError("[SeamlessWater] " + e); }
            WriteSeamlessStatus();
        }

        static void ApplySeamlessInner(bool auto)
        {
            string labPath = Root + "/WaterLab.unity";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != labPath)
            {
                if (auto) { sNotes.Add("SKIPPED: active scene is '" + scene.path + "', not WaterLab. Open WaterLab and use SupraNova > Water Lab > Apply Seamless Water."); return; }
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) { sNotes.Add("Cancelled."); return; }
                scene = EditorSceneManager.OpenScene(labPath, OpenSceneMode.Single);
            }

            // ---- 1. backup (once)
            if (!AssetDatabase.IsValidFolder(BackupDir))
            {
                AssetDatabase.CreateFolder("Assets/CozyBeach", "_Backup_Claude_20261210_1600");
                foreach (var p in new[] { labPath, Root + "/WaterLabVolume.asset", Root + "/Fluid/WaterLabHeight.asset", Root + "/Fluid/WaterLabHard.asset",
                                          Root + "/Materials/V7_FluidWater.mat", Root + "/Materials/V7_FluidSand.mat" })
                {
                    if (AssetDatabase.LoadMainAssetAtPath(p) == null) { sNotes.Add("backup: not found " + p); continue; }
                    string dst = BackupDir + "/" + Path.GetFileName(p);
                    sNotes.Add((AssetDatabase.CopyAsset(p, dst) ? "backed up " : "BACKUP FAILED ") + p + " -> " + dst);
                }
            }
            else sNotes.Add("backup folder already exists: " + BackupDir);

            // ---- 2. find the lab objects
            var sim = Object.FindFirstObjectByType<CozyFluidSim>();
            if (sim == null) { sNotes.Add("No CozyFluidSim in the scene."); return; }
            var waterR = sim.waterFilter != null ? sim.waterFilter.GetComponent<MeshRenderer>() : null;
            var sandR = sim.sandFilter != null ? sim.sandFilter.GetComponent<MeshRenderer>() : null;
            var cam = Camera.main;
            if (cam == null) { var go = GameObject.Find("Main Camera"); if (go != null) cam = go.GetComponent<Camera>(); }

            // ---- 3. re-bake the initial sand height: same land, smooth continuous slope under the water
            bool reseated = sim.initHeight != null && sim.initHeight.name == "WaterLabSeamlessHeight";
            islandScene = false;
            TX0 = -21f; TX1 = 21f; TZ0 = -12f; TZ1 = 12f;
            Texture2D srcH = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Fluid/WaterLabHeight.asset");
            if (srcH == null) srcH = sim.initHeight;
            int nx = srcH.width, ny = srcH.height;
            float[] h = srcH.GetPixelData<float>(0).ToArray();
            float cell = (TX1 - TX0) / nx;
            int changed = 0; float maxDelta = 0f;
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    float x = TX0 + (i + 0.5f) * cell, z = TZ0 + (j + 0.5f) * cell;
                    float d = SeamlessSand(x, z) - SandHeight(x, z);
                    if (Mathf.Abs(d) > 1e-4f) { changed++; maxDelta = Mathf.Max(maxDelta, Mathf.Abs(d)); }
                    h[j * nx + i] += d;
                }
            var newH = SaveSeamlessTex(h, nx, ny, "WaterLabSeamlessHeight");
            sNotes.Add("height re-baked: " + changed + " cells changed, max |delta| " + maxDelta.ToString("0.00"));

            // move props / underwater life / contact shadows with the new ground
            int moved = 0;
            if (!reseated) foreach (var rootName in new[] { "Props", "Underwater", "Contact Shadows" })
            {
                var root = GameObject.Find(rootName);
                if (root == null) continue;
                foreach (Transform c in root.transform)
                {
                    Vector3 p = c.position;
                    float d = SeamlessSand(p.x, p.z) - SandHeight(p.x, p.z);
                    if (Mathf.Abs(d) < 1e-3f) continue;
                    c.position = p + Vector3.up * d; moved++;
                }
            }
            sNotes.Add("props re-seated on the new slope: " + moved);

            // ---- 4. materials
            var waterShader = Shader.Find("SupraNova/SeamlessWater");
            if (waterShader == null) { sNotes.Add("SeamlessWater shader not found (not imported yet?)"); return; }
            string[] msgs = ShaderMessages(waterShader);
            foreach (var mline in msgs) sNotes.Add("SeamlessWater: " + mline);
            if (ShaderUtil.ShaderHasError(waterShader)) { sNotes.Add("SeamlessWater has errors - water left on Claude's material."); }
            else if (waterR != null)
            {
                var wm = GetOrCreateMat("V8_SeamlessWater", waterShader);
                wm.SetTexture("_NormalTex", SeamlessNormalTex());
                // v2 tuning: calmer glints, stronger shore foam, more depth colour
                wm.SetFloat("_NormalStrength", 0.2f);
                wm.SetFloat("_SimNormal", 0.25f);
                wm.SetFloat("_Gloss", 800f);
                wm.SetFloat("_Spec", 0.22f);
                wm.SetFloat("_SpecClamp", 0.35f);
                wm.SetFloat("_FoamWidth", 0.24f);
                wm.SetFloat("_FoamAmount", 1.45f);
                wm.SetVector("_Absorb", new Vector4(1.6f, 0.46f, 0.30f, 0f));
                wm.SetFloat("_DeepDepth", 1.8f);
                EditorUtility.SetDirty(wm);
                waterR.sharedMaterial = wm;
                waterR.shadowCastingMode = ShadowCastingMode.Off;
                sNotes.Add("water material -> " + AssetDatabase.GetAssetPath(wm));
            }
            if (sandR != null && sandR.sharedMaterial != null)
            {
                string sp = MatDir + "/V8_SeamlessSand.mat";
                string srcName = sandR.sharedMaterial.name;
                var sm = AssetDatabase.LoadAssetAtPath<Material>(sp);
                if (sm == null) { sm = new Material(sandR.sharedMaterial); AssetDatabase.CreateAsset(sm, sp); }
                else if (sandR.sharedMaterial != sm) sm.CopyPropertiesFromMaterial(sandR.sharedMaterial);
                sm.SetFloat("_Caustics", 0f);      // the water shader draws subtle shallow caustics itself
                sm.SetFloat("_Ripple", 0.4f);
                EditorUtility.SetDirty(sm);
                sandR.sharedMaterial = sm;
                sNotes.Add("sand material -> " + sp + " (copy of " + srcName + ", caustics off)");
            }

            // ---- 5. calmer sea for the clear-water look, restart the sim on the new floor
            sim.initHeight = newH;
            sim.waveHeight = 0.16f;
            sim.foamGen = 0.18f;
            EditorUtility.SetDirty(sim);
            sim.Init();
            sNotes.Add("sim ready: " + sim.Ready);

            // ---- 6. previews
            if (cam != null)
            {
                var acd = cam.GetUniversalAdditionalCameraData();
                acd.requiresDepthTexture = true; acd.requiresColorTexture = true;
                Vector3 keepP = cam.transform.position; Quaternion keepR = cam.transform.rotation;
                sim.Prewarm(10f);
                cam.transform.position = new Vector3(-9f, 25f, -30f); cam.transform.LookAt(new Vector3(3f, -0.8f, 0.5f));
                SeamlessRender(cam, "waterlab_seamless_main.png");
                cam.transform.position = new Vector3(-2f, 12f, -17f); cam.transform.LookAt(new Vector3(5f, -0.6f, -1f));
                SeamlessRender(cam, "waterlab_seamless_shore.png");
                cam.transform.position = keepP; cam.transform.rotation = keepR;
                sim.Init();
            }
            else sNotes.Add("No camera for previews.");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            sNotes.Add("WaterLab saved.");
        }

        // Claude's land, unchanged above the waterline; under the water a gentle continuous slope:
        // a wide pale shallow flat, then a smooth deepening toward the far edge (no diagonal bars, no ledge).
        static float SeamlessSand(float x, float z)
        {
            float s = LandS(x, z);
            if (s >= 0f) return SandHeight(x, z);
            float noise = (Mathf.PerlinNoise(x * 0.35f + 11.3f, z * 0.35f + 4.7f) - 0.5f) * 0.22f;
            // one long gentle slope (user: 'more slanted like the screenshot'): ~0.1 deep per unit out, ~1.5 at the far edge
            float h = -1.5f * Mathf.Pow(Mathf.Clamp01(-s / 15f), 1.15f) - 0.08f * (1f - Mathf.Exp(s * 0.9f));
            h += 0.06f * Mathf.Sin(x * 0.31f + z * 0.17f) * SS(-1f, -4f, s);
            h += noise * Mathf.Lerp(1f, 0.5f, SS(0f, -6f, s));
            foreach (var isl in Islands)
            {
                float dx = x - isl.x, dz = z - isl.y, d = Mathf.Sqrt(dx * dx + dz * dz);
                float ca = d > 1e-4f ? dx / d : 1f, sa = d > 1e-4f ? dz / d : 0f;
                float R = isl.z * (1f + 0.22f * (Mathf.PerlinNoise(ca * 1.3f + isl.x, sa * 1.3f + isl.y) - 0.5f));
                h = Mathf.Max(h, 0.3f - 1.45f * SS(R * 0.72f, R * 1.4f, d));
            }
            return h;
        }

        static Texture2D SaveSeamlessTex(float[] data, int nx, int ny, string name)
        {
            string path = Root + "/Fluid/" + name + ".asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null || tex.width != nx || tex.height != ny)
            {
                if (tex != null) AssetDatabase.DeleteAsset(path);
                tex = new Texture2D(nx, ny, TextureFormat.RFloat, false, true) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixelData(data, 0); tex.Apply(false, false);
                AssetDatabase.CreateAsset(tex, path);
            }
            else { tex.SetPixelData(data, 0); tex.Apply(false, false); EditorUtility.SetDirty(tex); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // tileable ripple normal map from a sum of periodic waves (integer frequencies), trilinear + mipmaps + aniso
        static Texture2D SeamlessNormalTex()
        {
            string path = Root + "/Fluid/SeamlessRippleNormal.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) AssetDatabase.DeleteAsset(path);
            const int N = 512;
            var r = new System.Random(77);
            int waves = 40;
            var kx = new float[waves]; var ky = new float[waves]; var amp = new float[waves]; var ph = new float[waves];
            for (int w = 0; w < waves; w++)
            {
                int a, b;
                do { a = r.Next(-16, 17); b = r.Next(-16, 17); } while (a * a + b * b < 9 || a * a + b * b > 256);
                kx[w] = a; ky[w] = b;
                float k = Mathf.Sqrt(a * a + b * b);
                amp[w] = 1f / Mathf.Pow(k, 1.35f) * (0.6f + 0.8f * (float)r.NextDouble());
                ph[w] = (float)r.NextDouble() * Mathf.PI * 2f;
            }
            var px = new Color32[N * N];
            float strength = 0.55f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (float)x / N, v = (float)y / N, dx = 0f, dy = 0f;
                    for (int w = 0; w < waves; w++)
                    {
                        float arg = Mathf.PI * 2f * (kx[w] * u + ky[w] * v) + ph[w];
                        float c = Mathf.Cos(arg) * amp[w] * Mathf.PI * 2f;
                        dx += c * kx[w]; dy += c * ky[w];
                    }
                    Vector3 n = new Vector3(-dx * strength * 0.02f, -dy * strength * 0.02f, 1f).normalized;
                    px[y * N + x] = new Color32((byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 255);
                }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "SeamlessRippleNormal", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            tex.SetPixels32(px); tex.Apply(true, false);
            AssetDatabase.CreateAsset(tex, path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static string[] ShaderMessages(Shader s)
        {
            var list = new List<string>();
            foreach (var m in ShaderUtil.GetShaderMessages(s)) list.Add((m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error ? "ERROR" : "warn") + " line " + m.line + ": " + m.message);
            return list.ToArray();
        }

        static void SeamlessRender(Camera cam, string file)
        {
            const int W = 1600, H = 900;
            bool prevAsync = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var prevT = cam.targetTexture; var prevA = RenderTexture.active;
            try
            {
                cam.targetTexture = rt; cam.Render(); cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Preview");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                sNotes.Add("preview: Preview/" + file);
            }
            finally { RenderTexture.active = prevA; cam.targetTexture = prevT; rt.Release(); Object.DestroyImmediate(rt); ShaderUtil.allowAsyncCompilation = prevAsync; }
        }

        static void WriteSeamlessStatus()
        {
            var sb = new StringBuilder();
            sb.AppendLine(SeamlessVersion);
            sb.AppendLine("time=" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            foreach (var n in sNotes) sb.AppendLine("note: " + n);
            try { Directory.CreateDirectory(Path.GetDirectoryName(SeamlessStatusPath)); File.WriteAllText(SeamlessStatusPath, sb.ToString()); }
            catch (System.Exception e) { Debug.LogError("[SeamlessWater] status: " + e); }
        }
    }
}
