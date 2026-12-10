// SupraNova - type a layout seed in to bring back a layout (see Assets/CozyBeach/Looks/SEEDS_LOG.md).
using UnityEditor;
using UnityEngine;

namespace SupraNova.CozyBeach.EditorTools
{
    public class CozySeedPrompt : EditorWindow
    {
        int seed = 42;
        public static void Open()
        {
            var w = GetWindow<CozySeedPrompt>(true, "Use Layout Seed", true);
            w.minSize = w.maxSize = new Vector2(300, 90);
            w.seed = EditorPrefs.GetInt("SupraNova.CozyBeach.SeedBeach", 42);
        }
        void OnGUI()
        {
            seed = EditorGUILayout.IntField("Seed", seed);
            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Build Beach with seed")) { Close(); BuildCozyBeach.ApplySeed(false, seed); }
                if (GUILayout.Button("Build Island with seed")) { Close(); BuildCozyBeach.ApplySeed(true, seed); }
            }
        }
    }
}
