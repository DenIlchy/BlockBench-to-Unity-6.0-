using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace Denid.BBModel
{
    public static class BlockbenchOpenHandler
    {
        public const string PathPrefKey = "Denid.BBModel.BlockbenchPath";

        public static string DefaultPath
        {
            get
            {
#if UNITY_EDITOR_WIN
                string local = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(local, "Programs", "Blockbench", "Blockbench.exe");
#elif UNITY_EDITOR_OSX
                return "/Applications/Blockbench.app";
#else
                return "blockbench";
#endif
            }
        }

        public static string BlockbenchPath =>
            EditorPrefs.GetString(PathPrefKey, DefaultPath);

        [OnOpenAsset]
        static bool OnOpenAsset(int instanceID, int line)
        {
            var obj = EditorUtility.EntityIdToObject((EntityId)instanceID);
            string path = AssetDatabase.GetAssetPath(obj);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".bbmodel")) return false;

            string full = Path.GetFullPath(path);
            string exe = BlockbenchPath;
            try
            {
#if UNITY_EDITOR_OSX
                if (Directory.Exists(exe) && exe.EndsWith(".app"))
                {
                    Process.Start("open", $"\"{exe}\" \"{full}\"");
                    return true;
                }
#endif
                if (!string.IsNullOrEmpty(exe) && (File.Exists(exe) || !exe.Contains(Path.DirectorySeparatorChar.ToString())))
                {
                    var psi = new ProcessStartInfo(exe, $"\"{full}\"") { UseShellExecute = true };
                    Process.Start(psi);
                    return true;
                }
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning($"[BBModel] Could not launch Blockbench: {e.Message}");
            }
            EditorUtility.OpenWithDefaultApp(full);
            return true;
        }
    }
}
