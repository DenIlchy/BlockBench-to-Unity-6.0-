using UnityEditor;
using UnityEngine;

namespace Denid.BBModel
{
    public static class BBModelPreferences
    {
        [SettingsProvider]
        static SettingsProvider Provider()
        {
            return new SettingsProvider("Preferences/BBModel Importer", SettingsScope.User)
            {
                label = "BBModel Importer",
                guiHandler = _ =>
                {
                    EditorGUILayout.LabelField("Blockbench", EditorStyles.boldLabel);
                    EditorGUI.BeginChangeCheck();
                    string path = EditorGUILayout.TextField("Executable Path", BlockbenchOpenHandler.BlockbenchPath);
                    if (EditorGUI.EndChangeCheck())
                        EditorPrefs.SetString(BlockbenchOpenHandler.PathPrefKey, path);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Browse...", GUILayout.Width(80)))
                        {
                            string picked = EditorUtility.OpenFilePanel("Blockbench executable", "", "exe");
                            if (!string.IsNullOrEmpty(picked))
                                EditorPrefs.SetString(BlockbenchOpenHandler.PathPrefKey, picked);
                        }
                        if (GUILayout.Button("Reset to Default", GUILayout.Width(120)))
                            EditorPrefs.DeleteKey(BlockbenchOpenHandler.PathPrefKey);
                    }
                },
                keywords = new[] { "Blockbench", "bbmodel" }
            };
        }
    }
}
