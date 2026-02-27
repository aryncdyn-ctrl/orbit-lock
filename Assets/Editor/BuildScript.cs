using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.IO;
using Object = UnityEngine.Object;

/// <summary>
/// Headless Android build pipeline.
/// Invoked via:
///   Unity.exe -quit -batchmode -nographics
///              -projectPath "d:/Orbit Lock"
///              -buildTarget Android
///              -executeMethod BuildScript.BuildAndroid
///              -logFile Builds/build.log
/// </summary>
public static class BuildScript
{
    private const string BUILD_DIR      = "Builds/Android";
    private const string APK_NAME       = "OrbitLock.apk";
    private const string GAME_SCENE     = "Assets/Scenes/Game.unity";
    private const string CIRCLE_SPRITE  = "Assets/Resources/Circle.png"; // Resources folder = reliable runtime load

    // -------------------------------------------------------------------------
    // Entry point called by Unity batchmode
    // -------------------------------------------------------------------------

    public static void BuildAndroid()
    {
        Debug.Log("[BuildScript] Starting Android build...");

        EnsureTags("Sun", "Obstacle");
        EnsureSceneExists();
        ConfigurePlayerSettings();
        RunBuild();

        Debug.Log("[BuildScript] Build complete.");
    }

    // -------------------------------------------------------------------------
    // Tag registration — custom tags must exist in TagManager before assignment
    // -------------------------------------------------------------------------

    private static void EnsureTags(params string[] tags)
    {
        var tagManager = new SerializedObject(
            AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var tagsProp = tagManager.FindProperty("tags");

        foreach (string tag in tags)
        {
            bool found = false;
            for (int i = 0; i < tagsProp.arraySize; i++)
            {
                if (tagsProp.GetArrayElementAtIndex(i).stringValue == tag)
                { found = true; break; }
            }
            if (!found)
            {
                tagsProp.InsertArrayElementAtIndex(tagsProp.arraySize);
                tagsProp.GetArrayElementAtIndex(tagsProp.arraySize - 1).stringValue = tag;
                Debug.Log($"[BuildScript] Registered tag '{tag}'.");
            }
        }
        tagManager.ApplyModifiedProperties();
    }

    // -------------------------------------------------------------------------
    // Scene bootstrap — always recreates the scene to pick up sprite/script changes
    // -------------------------------------------------------------------------

    private static void EnsureSceneExists()
    {
        // Ensure the Resources PNG exists so GameManager can load it at runtime.
        // We do NOT assign the sprite in the scene — LoadAssetAtPath<Sprite> returns
        // null in batchmode (sub-asset not resolved), so we load it via Resources at runtime.
        GetOrCreateCircleSprite();

        // Always recreate — the scene is fully auto-generated, no hand-crafted content.
        if (File.Exists(GAME_SCENE))
            File.Delete(GAME_SCENE);

        Debug.Log("[BuildScript] Creating bootstrap scene...");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // --- Camera ---
        var camGO = new GameObject("Main Camera");
        var cam   = camGO.AddComponent<Camera>();
        cam.orthographic     = true;
        cam.orthographicSize = 6f;
        cam.clearFlags       = CameraClearFlags.SolidColor;
        cam.backgroundColor  = new Color(0.05f, 0.05f, 0.12f);
        camGO.AddComponent<AudioListener>();
        camGO.tag = "MainCamera";
        camGO.transform.position = new Vector3(0f, 0f, -10f); // must be behind sprites (Z=0)

        // --- Sun anchors (vertical chain the player navigates upward) ---
        AddSun(new Vector3( 0f,  0f, 0f));
        AddSun(new Vector3( 0f,  6f, 0f));
        AddSun(new Vector3(-3f, 11f, 0f));
        AddSun(new Vector3( 3f, 17f, 0f));
        AddSun(new Vector3(-2f, 23f, 0f));
        AddSun(new Vector3( 2f, 29f, 0f));

        // --- Player ---
        var playerGO = new GameObject("Player");
        playerGO.AddComponent<CircleCollider2D>();
        playerGO.AddComponent<PlayerController>();

        var playerRenderer   = playerGO.AddComponent<SpriteRenderer>();
        // sprite assigned at runtime by GameManager via Resources.Load
        playerRenderer.color  = new Color(0.3f, 0.8f, 1f);
        playerGO.transform.position   = new Vector3(0f, 3f, 0f);
        playerGO.transform.localScale = Vector3.one * 0.5f; // half-unit diameter

        // --- GameManager ---
        var gmGO = new GameObject("GameManager");
        gmGO.AddComponent<GameManager>();

        // --- UIManager (must come after GameManager so Instance is set first) ---
        var uiGO = new GameObject("UIManager");
        uiGO.AddComponent<UIManager>();

        // --- Save scene ---
        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, GAME_SCENE);
        AssetDatabase.Refresh();

        var scenes = new[] { new EditorBuildSettingsScene(GAME_SCENE, true) };
        EditorBuildSettings.scenes = scenes;

        Debug.Log($"[BuildScript] Scene saved to {GAME_SCENE}.");
    }

    /// <summary>
    /// Creates a 128×128 white circle PNG at Assets/Resources/Circle.png (if absent),
    /// imports it as a Sprite.  Placed in Resources/ so GameManager can load it at runtime
    /// via Resources.Load without relying on scene asset references (which break in batchmode).
    /// </summary>
    private static Sprite GetOrCreateCircleSprite()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CIRCLE_SPRITE));

        if (!File.Exists(CIRCLE_SPRITE))
        {
            var tex    = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            var pixels = new Color[128 * 128];
            for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
            {
                float dx = x - 63.5f, dy = y - 63.5f;
                float dist  = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(63.5f - dist + 1f); // 1-px smooth edge
                pixels[y * 128 + x] = new Color(1f, 1f, 1f, alpha);
            }
            tex.SetPixels(pixels);
            tex.Apply();

            File.WriteAllBytes(CIRCLE_SPRITE, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.Refresh();

            var importer = (TextureImporter)AssetImporter.GetAtPath(CIRCLE_SPRITE);
            importer.textureType         = TextureImporterType.Sprite;
            importer.spritePixelsPerUnit = 100f;
            importer.mipmapEnabled       = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();

            Debug.Log("[BuildScript] Circle sprite created.");
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(CIRCLE_SPRITE);
    }

    // -------------------------------------------------------------------------
    // Sun factory
    // -------------------------------------------------------------------------

    private static void AddSun(Vector3 position)
    {
        var sunGO = new GameObject("Sun");
        sunGO.tag = "Sun";
        sunGO.AddComponent<CircleCollider2D>();

        var sunRb          = sunGO.AddComponent<Rigidbody2D>();
        sunRb.bodyType     = RigidbodyType2D.Kinematic;
        sunRb.gravityScale = 0f;

        var sunRenderer   = sunGO.AddComponent<SpriteRenderer>();
        // Sprite assigned at runtime by GameManager via Resources.Load<Texture2D>.
        sunRenderer.color  = new Color(1f, 0.85f, 0.2f);
        sunGO.transform.position   = position;
        sunGO.transform.localScale = Vector3.one; // 1-unit diameter
    }

    // -------------------------------------------------------------------------
    // Player Settings
    // -------------------------------------------------------------------------

    private static void ConfigurePlayerSettings()
    {
        // Force legacy Input Manager so UnityEngine.Input, Touch, and
        // StandaloneInputModule all work without the Input System package.
        // activeInputHandler: 0 = InputManager, 1 = Input System, 2 = Both
        var settingsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
        if (settingsAssets.Length > 0)
        {
            var so   = new SerializedObject(settingsAssets[0]);
            var prop = so.FindProperty("activeInputHandler");
            if (prop != null) { prop.intValue = 0; so.ApplyModifiedProperties(); }
            Debug.Log("[BuildScript] activeInputHandler set to 0 (InputManager).");
        }

        PlayerSettings.companyName  = "DefaultCompany";
        PlayerSettings.productName  = "Orbit Lock";
        PlayerSettings.bundleVersion = "1.0";

        // Must match package_name in Assets/google-services.json exactly.
        PlayerSettings.SetApplicationIdentifier(
            BuildTargetGroup.Android, "com.orbitlock.android");

        PlayerSettings.Android.minSdkVersion    = AndroidSdkVersions.AndroidApiLevel26;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel35;
        PlayerSettings.Android.bundleVersionCode = 1;

        // IL2CPP is required for ARM64 — Mono only produces 32-bit armeabi-v7a,
        // which cannot run on devices that dropped 32-bit support (Pixel 6+, etc.).
        PlayerSettings.SetScriptingBackend(
            UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);

        // ARM64 only — covers all modern devices and avoids the 32-bit limitation.
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

        EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;

        // Use the classic Activity entry point (UnityPlayerActivity).
        // Unity 6 defaults to GameActivity mode in the manifest but does NOT generate
        // UnityPlayerGameActivity.java without the AGDK games-activity AAR, causing a
        // ClassNotFoundException crash at launch.  Activity mode is stable and fully supported.
        PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;

        // Set app icon from Assets/Icons/AppIcon.png if present.
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Icons/AppIcon.png");
        if (icon != null)
        {
            var target = UnityEditor.Build.NamedBuildTarget.Android;
            PlayerSettings.SetIcons(target, new[] { icon }, IconKind.Application);
            Debug.Log("[BuildScript] App icon set.");
        }
        else
        {
            Debug.LogWarning("[BuildScript] Assets/Icons/AppIcon.png not found — using Unity default icon.");
        }

        Debug.Log("[BuildScript] Player settings configured.");
    }

    // -------------------------------------------------------------------------
    // Build
    // -------------------------------------------------------------------------

    private static void RunBuild()
    {
        Directory.CreateDirectory(BUILD_DIR);
        string apkPath = Path.Combine(BUILD_DIR, APK_NAME);

        var options = new BuildPlayerOptions
        {
            scenes      = new[] { GAME_SCENE },
            locationPathName = apkPath,
            target      = BuildTarget.Android,
            options     = BuildOptions.None
        };

        var report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;

        if (summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            Debug.Log($"[BuildScript] SUCCESS — APK written to: {apkPath}  " +
                      $"({summary.totalSize / 1024 / 1024} MB)");
        }
        else
        {
            Debug.LogError($"[BuildScript] FAILED — result: {summary.result}  " +
                           $"errors: {summary.totalErrors}");
            // Exit with non-zero code so CI can detect failure.
            EditorApplication.Exit(1);
        }
    }
}
