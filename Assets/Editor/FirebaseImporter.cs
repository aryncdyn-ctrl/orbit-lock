using UnityEditor;
using UnityEngine;
using System.IO;

/// <summary>
/// One-shot Firebase package importer.
/// Run via:
///   Unity.exe -batchmode -quit -nographics
///              -projectPath "d:/Orbit Lock"
///              -executeMethod FirebaseImporter.ImportAll
///              -logFile "d:/Orbit Lock/Builds/firebase_import.log"
/// </summary>
public static class FirebaseImporter
{
    // FirebaseApp is bundled inside Auth and Firestore in SDK v13+.
    private const string SDK_DIR = @"C:\Users\User\Downloads\firebase_unity_sdk_extracted\firebase_unity_sdk";

    public static void ImportAll()
    {
        string[] packages = new[]
        {
            Path.Combine(SDK_DIR, "FirebaseAuth.unitypackage"),
            Path.Combine(SDK_DIR, "FirebaseFirestore.unitypackage"),
        };

        foreach (string pkg in packages)
        {
            if (!File.Exists(pkg))
            {
                Debug.LogError($"[FirebaseImporter] Package not found: {pkg}");
                EditorApplication.Exit(1);
                return;
            }

            Debug.Log($"[FirebaseImporter] Importing: {Path.GetFileName(pkg)}");
            AssetDatabase.ImportPackage(pkg, false); // false = no interactive dialog
            AssetDatabase.Refresh();
            Debug.Log($"[FirebaseImporter] Done: {Path.GetFileName(pkg)}");
        }

        // Set FIREBASE_ENABLED define for Android after successful import.
        var target = UnityEditor.Build.NamedBuildTarget.Android;
        string current = PlayerSettings.GetScriptingDefineSymbols(target);
        if (!current.Contains("FIREBASE_ENABLED"))
        {
            string updated = string.IsNullOrEmpty(current)
                ? "FIREBASE_ENABLED"
                : current + ";FIREBASE_ENABLED";
            PlayerSettings.SetScriptingDefineSymbols(target, updated);
            Debug.Log($"[FirebaseImporter] Set scripting define: {updated}");
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[FirebaseImporter] All packages imported. FIREBASE_ENABLED is active.");
    }
}
