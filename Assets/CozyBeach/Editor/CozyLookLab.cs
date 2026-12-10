// SupraNova - Look Lab: test, compare, organise and keep track of palettes ("Looks").
// Menu: SupraNova > Look Lab
//  - Filter by biome / status, search, sort by rating / name / status / last changed.
//  - Apply a whole Look, or just its Sand / Water / Foliage / Atmosphere part, to mix and match live.
//  - "Save current mix as new Look" captures what's on screen.
//  - Status (Keep / Maybe / Rejected / Untested), 0-5 stars, favourite, notes - every change is written to LOOK_LOG.md.
//  - Render: renders the scene with a Look to Preview/LookLab/<name>.png and shows it as a thumbnail; "Render all shown"
//    builds a side-by-side comparison of every Look in the current filter.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using SupraNova.CozyBeach;

namespace SupraNova.CozyBeach.EditorTools
{
    public class CozyLookLab : EditorWindow
    {
        public const string LookDir = "Assets/CozyBeach/Looks";
        const string LogPath = LookDir + "/LOOK_LOG.md";

        enum SortBy { Rating, Name, Status, Biome }
        int biomeFilter = 0;     // 0 = all, else (LookBiome)(i-1)
        int statusFilter = 0;    // 0 = all, 1 = hide rejected, else (LookStatus)(i-2)
        SortBy sort = SortBy.Rating;
        string search = "";
        Vector2 scroll, inspScroll;
        CozyLook selected;
        Editor selectedEditor;
        readonly Dictionary<string, Texture2D> thumbs = new Dictionary<string, Texture2D>();

        [MenuItem("SupraNova/Look Lab", false, 10)]
        public static void Open() { GetWindow<CozyLookLab>("Look Lab").minSize = new Vector2(560, 420); }

        public static List<CozyLook> AllLooks()
        {
            if (!AssetDatabase.IsValidFolder(LookDir)) return new List<CozyLook>();
            return AssetDatabase.FindAssets("t:CozyLook", new[] { LookDir })
                .Select(g => AssetDatabase.LoadAssetAtPath<CozyLook>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(l => l != null).ToList();
        }

        static CozyLookApplier Applier() { return Object.FindFirstObjectByType<CozyLookApplier>(); }

        public static void Log(CozyLook l, string what)
        {
            try
            {
                string line = "- " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " | **" + l.name + "** (" + l.biome + ") | " + what;
                string full = Path.Combine(Directory.GetParent(Application.dataPath).FullName, LogPath);
                if (!File.Exists(full)) File.WriteAllText(full, "# Look Lab log\nWhat we tried, what worked and what didn't. Newest at the bottom.\n\n");
                File.AppendAllText(full, line + "\n");
            }
            catch (System.Exception e) { Debug.LogWarning("[LookLab] log failed: " + e.Message); }
        }

        IEnumerable<CozyLook> Filtered()
        {
            var q = AllLooks().AsEnumerable();
            if (biomeFilter > 0) q = q.Where(l => (int)l.biome == biomeFilter - 1);
            if (statusFilter == 1) q = q.Where(l => l.status != LookStatus.Rejected);
            else if (statusFilter > 1) q = q.Where(l => (int)l.status == statusFilter - 2);
            if (!string.IsNullOrEmpty(search)) q = q.Where(l => l.name.ToLower().Contains(search.ToLower()) || (l.notes ?? "").ToLower().Contains(search.ToLower()));
            switch (sort)
            {
                case SortBy.Name: q = q.OrderBy(l => l.name); break;
                case SortBy.Status: q = q.OrderBy(l => (int)l.status).ThenByDescending(l => l.rating); break;
                case SortBy.Biome: q = q.OrderBy(l => (int)l.biome).ThenByDescending(l => l.rating); break;
                default: q = q.OrderByDescending(l => l.favorite).ThenByDescending(l => l.rating).ThenBy(l => l.name); break;
            }
            return q;
        }

        void OnGUI()
        {
            var ap = Applier();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var biomes = new List<string> { "All biomes" }; biomes.AddRange(System.Enum.GetNames(typeof(LookBiome)));
                biomeFilter = EditorGUILayout.Popup(biomeFilter, biomes.ToArray(), EditorStyles.toolbarPopup, GUILayout.Width(110));
                var stats = new List<string> { "All", "Hide rejected" }; stats.AddRange(System.Enum.GetNames(typeof(LookStatus)));
                statusFilter = EditorGUILayout.Popup(statusFilter, stats.ToArray(), EditorStyles.toolbarPopup, GUILayout.Width(110));
                sort = (SortBy)EditorGUILayout.EnumPopup(sort, EditorStyles.toolbarPopup, GUILayout.Width(80));
                search = GUILayout.TextField(search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(80));
                if (GUILayout.Button("Log", EditorStyles.toolbarButton, GUILayout.Width(36))) { var la = AssetDatabase.LoadAssetAtPath<TextAsset>(LogPath); if (la != null) AssetDatabase.OpenAsset(la); }
            }

            if (ap == null)
            {
                EditorGUILayout.HelpBox("No CozyLookApplier in the open scene. Open CozyBeach or CozyIsland (or rebuild them) to try looks live.", MessageType.Info);
            }
            else
            {
                EditorGUILayout.LabelField("On screen:  sand = " + N(ap.sandLook) + "   water = " + N(ap.waterLook) + "   foliage = " + N(ap.foliageLook) + "   atmosphere = " + N(ap.atmosphereLook), EditorStyles.miniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Save current mix as new Look")) SaveMix(ap);
                    if (GUILayout.Button("New blank Look")) { var l = CreateLook("New Look", LookBiome.Beach); selected = l; Log(l, "created"); }
                    if (GUILayout.Button("Render all shown")) RenderAll(ap);
                    if (GUILayout.Button("Use shown for [ ] cycling")) { ap.cycleList = Filtered().ToArray(); EditorUtility.SetDirty(ap); }
                }
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var l in Filtered().ToList()) DrawRow(l, ap);
            EditorGUILayout.EndScrollView();

            if (selected != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Editing: " + selected.name, EditorStyles.boldLabel);
                if (selectedEditor == null || selectedEditor.target != selected) { if (selectedEditor != null) DestroyImmediate(selectedEditor); selectedEditor = Editor.CreateEditor(selected); }
                inspScroll = EditorGUILayout.BeginScrollView(inspScroll, GUILayout.MaxHeight(position.height * 0.45f));
                EditorGUI.BeginChangeCheck();
                selectedEditor.OnInspectorGUI();
                if (EditorGUI.EndChangeCheck() && ap != null && ap.Uses(selected)) ap.Refresh();
                EditorGUILayout.EndScrollView();
            }
        }

        static string N(CozyLook l) { return l != null ? l.name : "-"; }

        void DrawRow(CozyLook l, CozyLookApplier ap)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                var th = Thumb(l);
                var r = GUILayoutUtility.GetRect(112, 63, GUILayout.Width(112), GUILayout.Height(63));
                if (th != null) GUI.DrawTexture(r, th, ScaleMode.ScaleToFit); else EditorGUI.LabelField(r, "no render", EditorStyles.centeredGreyMiniLabel);
                using (new EditorGUILayout.VerticalScope())
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool fav = GUILayout.Toggle(l.favorite, l.favorite ? "★" : "☆", EditorStyles.label, GUILayout.Width(16));
                        if (fav != l.favorite) { Undo.RecordObject(l, "Favourite"); l.favorite = fav; EditorUtility.SetDirty(l); Log(l, fav ? "starred as favourite" : "unstarred"); }
                        if (GUILayout.Button(l.name, selected == l ? EditorStyles.boldLabel : EditorStyles.label)) { selected = l; EditorGUIUtility.PingObject(l); }
                        GUILayout.FlexibleSpace();
                        var nb = (LookBiome)EditorGUILayout.EnumPopup(l.biome, GUILayout.Width(80));
                        if (nb != l.biome) { Undo.RecordObject(l, "Biome"); l.biome = nb; EditorUtility.SetDirty(l); }
                        var ns = (LookStatus)EditorGUILayout.EnumPopup(l.status, GUILayout.Width(80));
                        if (ns != l.status) { Undo.RecordObject(l, "Status"); var old = l.status; l.status = ns; EditorUtility.SetDirty(l); Log(l, "status " + old + " -> " + ns + (string.IsNullOrEmpty(l.notes) ? "" : " | notes: " + l.notes.Replace("\n", " "))); }
                        for (int s = 1; s <= 5; s++)
                            if (GUILayout.Button(s <= l.rating ? "★" : "☆", EditorStyles.label, GUILayout.Width(13)))
                            { Undo.RecordObject(l, "Rating"); int nr = l.rating == s ? 0 : s; l.rating = nr; EditorUtility.SetDirty(l); Log(l, "rated " + nr + "/5"); }
                    }
                    if (!string.IsNullOrEmpty(l.notes)) EditorGUILayout.LabelField(l.notes.Replace("\n", "  "), EditorStyles.wordWrappedMiniLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUI.enabled = ap != null;
                        if (GUILayout.Button("Apply all", EditorStyles.miniButtonLeft)) { ap.SetAll(l); EditorUtility.SetDirty(ap); }
                        if (GUILayout.Button("Sand", EditorStyles.miniButtonMid)) { ap.sandLook = l; ap.Refresh(); EditorUtility.SetDirty(ap); }
                        if (GUILayout.Button("Water", EditorStyles.miniButtonMid)) { ap.waterLook = l; ap.Refresh(); EditorUtility.SetDirty(ap); }
                        if (GUILayout.Button("Foliage", EditorStyles.miniButtonMid)) { ap.foliageLook = l; ap.Refresh(); EditorUtility.SetDirty(ap); }
                        if (GUILayout.Button("Atmos", EditorStyles.miniButtonMid)) { ap.atmosphereLook = l; ap.Refresh(); EditorUtility.SetDirty(ap); }
                        if (GUILayout.Button("Render", EditorStyles.miniButtonRight)) RenderOne(ap, l);
                        GUI.enabled = true;
                        if (GUILayout.Button("Duplicate", EditorStyles.miniButton, GUILayout.Width(66)))
                        {
                            var d = CreateLook(l.name + " copy", l.biome); d.CopyFrom(l, true, true, true, true); d.reference = l.reference;
                            EditorUtility.SetDirty(d); selected = d; Log(d, "duplicated from " + l.name);
                        }
                    }
                }
            }
        }

        Texture2D Thumb(CozyLook l)
        {
            if (string.IsNullOrEmpty(l.lastRender) || !File.Exists(l.lastRender)) return l.reference;
            Texture2D t;
            string key = l.lastRender + File.GetLastWriteTimeUtc(l.lastRender).Ticks;
            if (thumbs.TryGetValue(key, out t) && t != null) return t;
            t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(l.lastRender));
            thumbs[key] = t;
            return t;
        }

        public static CozyLook CreateLook(string name, LookBiome biome)
        {
            if (!AssetDatabase.IsValidFolder(LookDir)) AssetDatabase.CreateFolder("Assets/CozyBeach", "Looks");
            var l = ScriptableObject.CreateInstance<CozyLook>();
            l.biome = biome;
            AssetDatabase.CreateAsset(l, AssetDatabase.GenerateUniqueAssetPath(LookDir + "/" + Safe(name) + ".asset"));
            AssetDatabase.SaveAssets();
            return l;
        }

        void SaveMix(CozyLookApplier ap)
        {
            var l = CreateLook("Mix " + System.DateTime.Now.ToString("MMdd-HHmm"), ap.sandLook != null ? ap.sandLook.biome : LookBiome.Beach);
            if (ap.sandLook) l.CopyFrom(ap.sandLook, true, false, false, false);
            if (ap.waterLook) l.CopyFrom(ap.waterLook, false, true, false, false);
            if (ap.foliageLook) l.CopyFrom(ap.foliageLook, false, false, true, false);
            if (ap.atmosphereLook) l.CopyFrom(ap.atmosphereLook, false, false, false, true);
            l.notes = "sand: " + N(ap.sandLook) + ", water: " + N(ap.waterLook) + ", foliage: " + N(ap.foliageLook) + ", atmosphere: " + N(ap.atmosphereLook);
            EditorUtility.SetDirty(l); AssetDatabase.SaveAssets();
            selected = l;
            Log(l, "saved from mix (" + l.notes + ")");
            ap.SetAll(l);
        }

        static string Safe(string n) { foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '-'); return n.Replace('&', '-').Replace('#', '-').Replace('\'', '-'); }

        void RenderOne(CozyLookApplier ap, CozyLook l)
        {
            var keep = new[] { ap.sandLook, ap.waterLook, ap.foliageLook, ap.atmosphereLook };
            ap.SetAll(l);
            string scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().name;
            string path = BuildCozyBeach.RenderPreview(Path.Combine("LookLab", Safe(scene + " - " + l.name) + ".png"));
            if (path != null) { l.lastRender = path; EditorUtility.SetDirty(l); }
            ap.sandLook = keep[0]; ap.waterLook = keep[1]; ap.foliageLook = keep[2]; ap.atmosphereLook = keep[3]; ap.Refresh();
            Repaint();
        }

        void RenderAll(CozyLookApplier ap)
        {
            var list = Filtered().ToList();
            for (int i = 0; i < list.Count; i++)
            {
                if (EditorUtility.DisplayCancelableProgressBar("Look Lab", "Rendering " + list[i].name, i / (float)list.Count)) break;
                RenderOne(ap, list[i]);
            }
            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
        }
    }
}
