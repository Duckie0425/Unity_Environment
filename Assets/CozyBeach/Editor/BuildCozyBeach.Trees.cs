// SupraNova - reference-matched trees + the Tree Lab test scene.
// Study notes (Reference/trees): trees read as trees because of a RAGGED silhouette and leaf-scale texture,
// not a smooth shell. Conifers = narrow firs (height ~2.2x width) built from 4-7 stacked drooping tiers whose
// lower rims are jagged and spiky, with small gaps between tiers, a clear tip and a visible trunk stub.
// Broadleaf = 3-5 offset lumpy leafy puffs on a thin visible trunk, crown starting ~25% up.
// Both: muted olive greens, lighter sunny top, darker underside, mottled leaf-size light/dark patches.
// Menu: SupraNova > Tree Lab (renders Preview/tree_lab_lineup.png and Preview/tree_lab_cluster.png)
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
        const string TreeLabPath = Root + "/TreeLab.unity";

        static readonly string[,] FirPal = { { "1A2E12", "4E6C30" }, { "1E3416", "567434" }, { "17280F", "46642A" }, { "22381A", "5E7A3A" } };
        static readonly string[,] BroadPal = { { "24401A", "62803A" }, { "2A461C", "6C8A40" }, { "203A18", "587636" } };

        static float Spike(float a, int n, float phase, float k) { return Mathf.Pow(0.5f + 0.5f * Mathf.Sin(a * n + phase), k); }

        // ---------------------------------------------------------------- fir: stacked drooping tiers with jagged rims
        static Mesh MeshFir(float H, float R, int tiers, int seed, Color dark, Color light)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            float sd = seed * 0.73f;
            const int sides = 30, rows = 5;
            for (int k = 0; k < tiers; k++)
            {
                float f = k / (float)(tiers - 1);
                float yb = H * (0.12f + 0.7f * Mathf.Pow(f, 0.95f));
                float tierH = H * Mathf.Lerp(0.3f, 0.2f, f);
                float yt = yb + tierH;
                float rb = R * Mathf.Lerp(1f, 0.38f, Mathf.Pow(f, 1.15f)) * (0.9f + 0.2f * (float)r.NextDouble());
                float rt = rb * 0.16f;
                int nSp = 9 + r.Next(5);
                float ph = (float)r.NextDouble() * 6.28f;
                int baseIdx = v.Count;
                for (int q = 0; q <= rows; q++)
                {
                    float u = q / (float)rows;                       // 0 = tier top, 1 = jagged bottom rim
                    for (int j = 0; j < sides; j++)
                    {
                        float a = j * Mathf.PI * 2f / sides;
                        float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                        float sp = Spike(a, nSp, ph + 1.6f * Mathf.PerlinNoise(ca * 1.5f + k, sa * 1.5f + sd), 2.4f);
                        float rimR = rb * (0.84f + 0.22f * sp);
                        float rr = Mathf.Lerp(rt, rimR, Mathf.Pow(u, 0.85f)) + rb * 0.07f * Mathf.Sin(Mathf.PI * u);
                        rr *= 1f + 0.1f * (Mathf.PerlinNoise(ca * 2f + sd + k, sa * 2f + k * 1.3f) - 0.5f) * 2f;
                        float y = Mathf.Lerp(yt, yb - tierH * 0.14f * sp, u);   // spikes droop down
                        v.Add(new Vector3(ca * rr, y, sa * rr));
                        float mott = 0.8f + 0.4f * Mathf.PerlinNoise(ca * 6f + k * 3.1f + sd, y * 7f + sa * 3f);
                        float shade = Mathf.Lerp(1.04f, 0.74f, u * 0.85f) * Mathf.Lerp(0.86f, 1.06f, f);
                        Color c = Color.Lerp(dark, light, Mathf.Clamp01((0.25f + 0.7f * f) * (1f - u * 0.5f) + 0.25f * (1f - u))) * (mott * shade);
                        c.a = 1f; col.Add(c);
                    }
                }
                for (int q = 0; q < rows; q++)
                    for (int j = 0; j < sides; j++)
                    {
                        int j1 = (j + 1) % sides;
                        int a0 = baseIdx + q * sides + j, b0 = baseIdx + q * sides + j1, a1 = baseIdx + (q + 1) * sides + j, b1 = baseIdx + (q + 1) * sides + j1;
                        t.Add(a0); t.Add(a1); t.Add(b0); t.Add(b0); t.Add(a1); t.Add(b1);
                    }
                // close the top of the tier and the underside (no see-through from below)
                int top = v.Count; v.Add(new Vector3(0f, yt + tierH * (k == tiers - 1 ? 0.45f : 0.05f), 0f)); col.Add(light);
                for (int j = 0; j < sides; j++) { int j1 = (j + 1) % sides; t.Add(top); t.Add(baseIdx + j); t.Add(baseIdx + j1); }
                int under = v.Count; Color ud = dark * 0.6f; ud.a = 1f; v.Add(new Vector3(0f, yb + tierH * 0.2f, 0f)); col.Add(ud);
                int rimStart = baseIdx + rows * sides;
                for (int j = 0; j < sides; j++) { int j1 = (j + 1) % sides; t.Add(under); t.Add(rimStart + j1); t.Add(rimStart + j); }
                // short leaf cards along the rim and lower surface: breaks the silhouette + leaf-scale texture
                int cards = 34 + Mathf.RoundToInt(30f * (1f - f));
                for (int i = 0; i < cards; i++)
                {
                    float a = (float)r.NextDouble() * Mathf.PI * 2f;
                    float u = 0.45f + 0.55f * (float)r.NextDouble();
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    float sp = Spike(a, nSp, ph, 2.4f);
                    float rr = Mathf.Lerp(rt, rb * (0.84f + 0.22f * sp), Mathf.Pow(u, 0.85f));
                    float y = Mathf.Lerp(yt, yb - tierH * 0.22f * sp, u);
                    Vector3 radial = new Vector3(ca, 0f, sa);
                    Vector3 p = radial * rr + Vector3.up * y;
                    Vector3 dir = (radial * 0.85f + Vector3.down * (0.35f + 0.3f * (float)r.NextDouble()) + new Vector3(-sa, 0f, ca) * (((float)r.NextDouble() - 0.5f) * 0.6f)).normalized;
                    Vector3 side = new Vector3(-sa, 0f, ca);
                    float mott = 0.82f + 0.36f * (float)r.NextDouble();
                    Color cb = Color.Lerp(dark, light, 0.25f + 0.55f * f) * (mott * 0.85f); cb.a = 1f;
                    Color ct = Color.Lerp(dark, light, 0.45f + 0.55f * f) * mott; ct.a = 1f;
                    AddBlade(v, t, col, p, dir, side, rb * (0.18f + 0.12f * (float)r.NextDouble()), rb * 0.15f, 0.12f, 2, cb, ct);
                }
            }
            return FoliageMesh(v, t, col, new Vector3(0f, H * 0.45f, 0f), new Vector3(1f, 0.3f, 1f), 0.35f, "Fir");
        }

        // ---------------------------------------------------------------- broadleaf: a leafy cloud of many small leaf clusters
        // (no big smooth shell): 12-18 small clumps spread through an irregular crown volume, each a tiny dark core
        // hidden inside ~45 broad leaf cards, so the silhouette is broken and leafy everywhere.
        static Mesh MeshBroadCrown(float CR, int lobes, int seed, Color dark, Color light)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            Mesh ico = MeshIco(1, seed, 0f);
            var iv = ico.vertices; var it = ico.triangles;
            Object.DestroyImmediate(ico);
            // lobe centres give the crown an irregular, multi-bump outline
            var lobeC = new List<Vector3>();
            for (int l = 0; l < lobes; l++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2f;
                lobeC.Add(l == 0 ? Vector3.zero : new Vector3(Mathf.Cos(a) * CR * 0.5f, ((float)r.NextDouble() - 0.3f) * CR * 0.7f, Mathf.Sin(a) * CR * 0.5f));
            }
            int clumps = 12 + r.Next(7);
            for (int c = 0; c < clumps; c++)
            {
                Vector3 lc = lobeC[r.Next(lobeC.Count)];
                Vector3 d = new Vector3((float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f);
                if (d.sqrMagnitude > 1f) d.Normalize();
                Vector3 cc = lc + new Vector3(d.x, d.y * 0.7f, d.z) * CR * 0.5f;
                float cr = CR * (0.26f + 0.12f * (float)r.NextDouble());
                float upc = Mathf.Clamp01((cc.y / CR) * 0.6f + 0.5f);
                // tiny dark core so you can't see through the middle
                int b = v.Count;
                foreach (var p0 in iv) { v.Add(cc + p0.normalized * cr * 0.55f); Color k = dark * 0.75f; k.a = 1f; col.Add(k); }
                foreach (int ti in it) t.Add(b + ti);
                int cards = 45;
                for (int i = 0; i < cards; i++)
                {
                    Vector3 o = new Vector3((float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f);
                    if (o.sqrMagnitude < 0.05f) continue;
                    o.Normalize();
                    Vector3 p = cc + o * cr * (0.45f + 0.5f * (float)r.NextDouble());
                    Vector3 rnd = new Vector3((float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.5f);
                    Vector3 dir = (o + rnd * 0.9f + Vector3.down * 0.15f).normalized;
                    Vector3 side = Vector3.Cross(o, dir); if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(Vector3.up, dir); side.Normalize();
                    float up = Mathf.Clamp01(o.y * 0.5f + 0.5f) * 0.6f + upc * 0.4f;
                    float mott = 0.8f + 0.4f * (float)r.NextDouble();
                    Color cb = Color.Lerp(dark, light, 0.2f + 0.6f * up) * (mott * 0.85f); cb.a = 1f;
                    Color ct = Color.Lerp(dark, light, 0.35f + 0.65f * up) * mott; ct.a = 1f;
                    AddBlade(v, t, col, p, dir, side, CR * (0.2f + 0.1f * (float)r.NextDouble()), CR * 0.15f, 0.12f, 2, cb, ct);
                }
            }
            return FoliageMesh(v, t, col, Vector3.zero, new Vector3(1f, 1.2f, 1f), 0.5f, "BroadCrown");
        }

        public static void PlaceFir(Transform parent, Vector3 pos, int variant, float s)
        {
            int v = variant % 8;
            float H = 1.8f + 0.25f * (v % 4), R = H / (2.7f + 0.3f * (v % 3));
            var root = Group("Fir", parent, pos, Rnd(0f, 360f));
            Part("Trunk", root, CachedMesh("FirTrunk", () => MeshCyl(8, 0.055f, 0.035f, 1f, true)), Mat("4A3426", "bark"), Vector3.down * 0.05f, Vector3.zero, new Vector3(s, H * 0.3f * s, s));
            Mesh m = CachedMesh("FirW" + v, () => MeshFir(H, R, 6 + (v % 3), 3000 + v, Hex(FirPal[v % 4, 0]), Hex(FirPal[v % 4, 1])));
            Part("Crown", root, m, Mat("FFFFFF", "foliage"), Vector3.zero, new Vector3(Rnd(-3f, 3f), 0f, Rnd(-3f, 3f)), new Vector3(s, s * Rnd(0.92f, 1.1f), s));
        }

        public static void PlaceBroadleaf(Transform parent, Vector3 pos, int variant, float s)
        {
            int v = variant % 6;
            float H = 1.9f + 0.2f * (v % 3), CR = 0.8f + 0.08f * (v % 2);
            var root = Group("Broadleaf", parent, pos, Rnd(0f, 360f));
            float lean = Rnd(-6f, 6f);
            Part("Trunk", root, CachedMesh("BroadTrunk", () => MeshCyl(8, 0.065f, 0.04f, 1f, true)), Mat("5A4030", "bark"), Vector3.down * 0.05f, new Vector3(lean, 0f, 0f), new Vector3(s, H * 0.45f * s, s));
            Mesh m = CachedMesh("BroadX" + v, () => MeshBroadCrown(CR, 3 + (v % 3), 3100 + v, Hex(BroadPal[v % 3, 0]), Hex(BroadPal[v % 3, 1])));
            Part("Crown", root, m, Mat("FFFFFF", "foliage"), new Vector3(0f, (H - CR * 0.95f) * s, Mathf.Sin(lean * Mathf.Deg2Rad) * H * 0.5f * s), Vector3.zero, Vector3.one * s);
        }


        // ---------------------------------------------------------------- palm: curved ringed trunk + arching fronds
        static Vector3 PalmPt(float H, float bend, float s) { return new Vector3(bend * s * s + 0.08f * s, H * s, 0f); }

        static Mesh MeshPalmTrunkB(float H, float R, float bend, int rings, int seed)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            int sides = 12, segs = rings * 4;
            Color a = Hex("7E6650"), b = Hex("A48A68");
            for (int k = 0; k <= segs; k++)
            {
                float s = (float)k / segs;
                Vector3 c0 = PalmPt(H, bend, s);
                Vector3 tan = (PalmPt(H, bend, Mathf.Min(1f, s + 0.01f)) - PalmPt(H, bend, Mathf.Max(0f, s - 0.01f))).normalized;
                Quaternion q = Quaternion.FromToRotation(Vector3.up, tan);
                float fr = (s * rings) % 1f;
                float ring = 0.9f + 0.12f * Mathf.Pow(Mathf.Sin(Mathf.PI * fr), 0.4f);
                float r = R * Mathf.Lerp(1.35f, 0.7f, Mathf.Pow(s, 0.55f)) * ring * (s < 0.05f ? 1.2f : 1f);
                float shade = 0.85f + 0.15f * Mathf.Sin(Mathf.PI * fr);
                for (int j = 0; j <= sides; j++)
                {
                    float an = j * Mathf.PI * 2f / sides;
                    v.Add(c0 + q * new Vector3(Mathf.Cos(an) * r, 0f, Mathf.Sin(an) * r));
                    Color c = Color.Lerp(a, b, fr) * shade; c.a = 1f; col.Add(c);
                }
            }
            for (int k = 0; k < segs; k++)
                for (int j = 0; j < sides; j++)
                {
                    int i0 = k * (sides + 1) + j, i1 = i0 + 1, i2 = i0 + sides + 1, i3 = i2 + 1;
                    t.Add(i0); t.Add(i2); t.Add(i1); t.Add(i1); t.Add(i2); t.Add(i3);
                }
            return MakeMesh(v, t, col, null, null, "PalmTrunkB");
        }

        static Mesh MeshPalmCrown(int seed, int fronds)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var col = new List<Color>();
            var r = new System.Random(seed);
            for (int k = 0; k < fronds; k++)
            {
                bool upper = k % 3 == 0;
                float yaw = k * (360f / fronds) + (float)r.NextDouble() * 18f;
                float pitch = upper ? -30f + (float)r.NextDouble() * 15f : -8f + (float)r.NextDouble() * 22f;   // negative = up
                float L = upper ? 1.35f + 0.25f * (float)r.NextDouble() : 1.7f + 0.4f * (float)r.NextDouble();
                Color c0 = Color.Lerp(Hex("2E4A1C"), Hex("3E5E24"), (float)r.NextDouble());
                Color c1 = Color.Lerp(Hex("7A9440"), Hex("98AE52"), (float)r.NextDouble());
                AddFrond(v, t, col, Vector3.zero, Quaternion.Euler(pitch, yaw, 0f), L, 0.55f, 0.075f, upper ? 0.45f : 0.75f, 26, 58f, 0.55f, c0, c1, r, Hex("6E7A40"));
            }
            // dead fronds hanging under the crown
            for (int k = 0; k < 2 + r.Next(2); k++)
            {
                float yaw = (float)r.NextDouble() * 360f;
                AddFrond(v, t, col, Vector3.down * 0.08f, Quaternion.Euler(52f + (float)r.NextDouble() * 15f, yaw, 0f), 1.1f, 0.45f, 0.06f, 0.35f, 20, 40f, 0.7f, Hex("7A6A42"), Hex("A8946A"), r, Hex("8A7A52"));
            }
            return FoliageMesh(v, t, col, new Vector3(0f, 0.2f, 0f), new Vector3(1f, 1f, 1f), 0.35f, "PalmCrown");
        }

        public static void PlacePalm(Transform parent, Vector3 pos, int variant, float s)
        {
            int v = variant % 4;
            float H = 2.5f + 0.35f * v, bend = (v % 2 == 0 ? 0.55f : 0.9f), R = 0.09f;
            var root = Group("Palm", parent, pos + Vector3.down * 0.05f, Rnd(0f, 360f));
            Part("Trunk", root, CachedMesh("PalmTrunkB" + v, () => MeshPalmTrunkB(H, R, bend, 18 + v * 2, 3200 + v)), Mat("FFFFFF", "bark"), Vector3.zero, Vector3.zero, Vector3.one * s);
            Vector3 top = PalmPt(H, bend, 1f) * s;
            Part("Crown", root, CachedMesh("PalmCrownB" + v, () => MeshPalmCrown(3300 + v, 10 + v)), Mat("FFFFFF", "foliage"), top, new Vector3(0f, Rnd(0f, 360f), 0f), Vector3.one * s);
            Mesh nut = CachedMesh("CoconutR", () => MeshRock(2, 9, 0.35f));
            int nn = 3 + rng.Next(3);
            for (int k = 0; k < nn; k++)
                Part("Coconut", root, nut, Mat("5A4430", "wood"), top + Quaternion.Euler(0f, k * (360f / nn) + Rnd(-15f, 15f), 0f) * new Vector3(0.11f * s, -0.15f * s, 0f), Vector3.zero, Vector3.one * 0.12f * s);
            ContactShadow(pos + new Vector3(top.x, 0f, top.z) * 0.5f, 0.9f * s, 0.35f);
        }

        // ---------------------------------------------------------------- Tree Lab scene
        [MenuItem("SupraNova/Tree Lab", false, 12)]
        public static void TreeLabMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            notes.Clear(); BuildTreeLab(); WriteStatus();
        }

        public static void BuildTreeLab()
        {
            islandScene = false;
            meshCache.Clear(); matCache.Clear(); placed.Clear(); waterRocks.Clear(); nightLights.Clear();
            rng = new System.Random(7);
            litShader = Shader.Find("SupraNova/CozyLit");
            litIsCustom = litShader != null && !ShaderUtil.ShaderHasError(litShader);
            if (!litIsCustom) litShader = Shader.Find("Universal Render Pipeline/Lit");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;

            var sun = new GameObject("Warm Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.8f; sun.shadowBias = 0.04f; sun.shadowNormalBias = 0.35f;
            var fill = new GameObject("Horizon Fill").AddComponent<Light>();
            fill.type = LightType.Directional; fill.shadows = LightShadows.None;

            // sand ground (palette-driven sand shader expects height data in vertex colour)
            var gv = new List<Vector3>(); var gc = new List<Color>(); var gt = new List<int>();
            int N = 40; float W = 26f, D = 16f;
            for (int j = 0; j <= N; j++) for (int i = 0; i <= N; i++)
                {
                    float x = -W * 0.5f + W * i / N, z = -D * 0.5f + D * j / N;
                    gv.Add(new Vector3(x, 0f, z));
                    gc.Add(new Color(0.55f, Mathf.PerlinNoise(x * 0.55f, z * 0.55f), Mathf.PerlinNoise(x * 0.11f + 20f, z * 0.11f), 1f));
                }
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { int a = j * (N + 1) + i, b = a + 1, c = a + N + 1, d = c + 1; gt.Add(a); gt.Add(c); gt.Add(b); gt.Add(b); gt.Add(c); gt.Add(d); }
            rawVertexColors = true;
            Mesh gm; try { gm = MakeMesh(gv, gt, gc, null, null, "TreeLabGround"); } finally { rawVertexColors = false; }
            Part("Ground", null, SaveMesh(gm, "V5_TreeLabGround"), SandMat(), Vector3.zero, Vector3.zero, Vector3.one);
            shadowRoot = new GameObject("Contact Shadows").transform;

            // row 1: firs, row 2: broadleaf, right side: a small forest cluster with ground cover
            var lab = new GameObject("Lineup").transform;
            for (int i = 0; i < 6; i++) { PlaceFir(lab, new Vector3(-9.5f + i * 1.7f, 0f, 1.6f), i, 1f); ContactShadow(new Vector3(-9.5f + i * 1.7f, 0f, 1.6f), 0.5f, 0.45f); }
            for (int i = 0; i < 4; i++) { PlaceBroadleaf(lab, new Vector3(-9.0f + i * 2.4f, 0f, -1.6f), i, 1f); ContactShadow(new Vector3(-9.0f + i * 2.4f, 0f, -1.6f), 0.6f, 0.45f); }
            for (int i = 0; i < 4; i++) PlacePalm(lab, new Vector3(-9.2f + i * 2.6f, 0f, 4.6f), i, 1f);
            var cl = new GameObject("Cluster").transform;
            Vector3 cc = new Vector3(6.5f, 0f, 0.4f);
            for (int i = 0; i < 9; i++)
            {
                float a = Rnd(0f, Mathf.PI * 2f), rr = i == 0 ? 0f : Rnd(0.5f, 1.9f);
                Vector3 p = cc + new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr);
                if (i % 4 == 3) PlaceBroadleaf(cl, p, i, Rnd(0.8f, 1f)); else PlaceFir(cl, p, i, Mathf.Lerp(1.1f, 0.7f, rr / 1.9f) * Rnd(0.9f, 1.1f));
            }
            for (int i = 0; i < 26; i++)
            {
                float a = Rnd(0f, Mathf.PI * 2f), rr = Rnd(0.3f, 3.2f);
                LeafCarpet(cl, cc + new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr), Rnd(0.6f, 1.1f));
            }
            for (int i = 0; i < 4; i++) { float a = Rnd(0f, 6.28f); FlowerCluster(cl, cc + new Vector3(Mathf.Cos(a) * 2.6f, 0f, Mathf.Sin(a) * 2.6f), i % 2 == 0); }

            ApplyWindBases(lab); ApplyWindBases(cl);
            volumeOverride = "/TreeLabVolume.asset";
            var vol = new GameObject("Cozy Post Volume").AddComponent<Volume>();
            vol.isGlobal = true;
            try { vol.sharedProfile = BuildVolumeProfile(); } finally { volumeOverride = null; }

            var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 30f; cam.nearClipPlane = 0.3f; cam.farClipPlane = 200f; cam.clearFlags = CameraClearFlags.SolidColor;
            var acd = cam.GetUniversalAdditionalCameraData();
            acd.renderPostProcessing = true; acd.requiresDepthTexture = true; acd.requiresColorTexture = true; acd.renderShadows = true;
            acd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; acd.antialiasingQuality = AntialiasingQuality.High;

            var lmGo = new GameObject("Lighting Mode");
            var lm = lmGo.AddComponent<CozyLightingMode>();
            lm.sun = sun; lm.horizonFill = fill; lm.targetCamera = cam; lm.nightLights = new GameObject[0];
            var looks = EnsureSeedLooks();
            var ap = lmGo.AddComponent<CozyLookApplier>();
            ap.profile = vol.sharedProfile; ap.cycleList = looks.ToArray();
            ap.SetAll(looks.Find(l => l.biome == LookBiome.Beach && l.favorite) ?? (looks.Count > 0 ? looks[0] : null));
            lm.SetMode(CozyMode.Day);
            camGo.AddComponent<CozyWorldViewer>();

            // shot 1: whole lineup at the beach camera's angle; shot 2: close on the cluster
            camGo.transform.position = new Vector3(-4.8f, 12.5f, -13.5f); camGo.transform.LookAt(new Vector3(-4.8f, 0.9f, 1.4f));
            RenderPreview("tree_lab_lineup.png");
            camGo.transform.position = new Vector3(4.0f, 7.0f, -6.5f); camGo.transform.LookAt(new Vector3(6.5f, 0.8f, 0.4f));
            RenderPreview("tree_lab_cluster.png");
            camGo.transform.position = new Vector3(-4.5f, 10.5f, -12.5f); camGo.transform.LookAt(new Vector3(-4.5f, 0.9f, 0.2f));
            EditorSceneManager.SaveScene(scene, TreeLabPath);
            notes.Add("Tree Lab saved: " + TreeLabPath);
        }
    }
}
