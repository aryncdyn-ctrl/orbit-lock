using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;
using System.Collections.Generic;

// Add the FIREBASE_ENABLED scripting define in:
//   Edit → Project Settings → Player → Other Settings → Scripting Define Symbols
// after you have imported the Firebase Unity SDK unitypackages.
#if FIREBASE_ENABLED
using Firebase;
using Firebase.Auth;
using Firebase.Firestore;
#endif

/// <summary>
/// GameManager — singleton that owns game state, scoring, and Android optimisations.
///
/// Setup:
///   1. Create an empty GameObject named "GameManager" in your scene.
///   2. Attach this script to it.
///   3. Optionally assign a UI Text / TMP_Text reference via the Inspector for live score display.
/// </summary>
public class GameManager : MonoBehaviour
{
    // -------------------------------------------------------------------------
    // Singleton
    // -------------------------------------------------------------------------

    public static GameManager Instance { get; private set; }

    private void Awake()
    {
        // Enforce a single instance that persists across scene loads.
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        ApplyAndroidOptimisations();

#if FIREBASE_ENABLED
        InitFirebase();
#endif
    }

    // -------------------------------------------------------------------------
    // Android Optimisations
    // -------------------------------------------------------------------------

    /// <summary>
    /// Lock the frame rate to 60 fps and disable the sleep timeout so the screen
    /// stays on during gameplay. Both are important for smooth physics on
    /// mid-range Android devices.
    /// </summary>
    private void ApplyAndroidOptimisations()
    {
        // Prevent the OS from sleeping between rendered frames.
        Application.targetFrameRate = 60;

        // Unity's physics timestep should be a clean divisor of 1/60.
        // (Set in Edit → Project Settings → Time if you prefer the Inspector.)
        Time.fixedDeltaTime = 1f / 60f;

        // Keep the screen awake during a session.
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
    }

    // -------------------------------------------------------------------------
    // Game State
    // -------------------------------------------------------------------------

    public enum GameState { MainMenu, Playing, GameOver }

    private GameState _state = GameState.MainMenu;
    public GameState State => _state;

    private PlayerController _player;

    private void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Escape)) return;

        if (_state == GameState.GameOver)
            GoToMainMenu();
        else
            UIManager.Instance?.ShowExitDialog();
    }

    public void StartGame()
    {
        _currentScore  = 0;
        _state         = GameState.Playing;
        Time.timeScale = 1f;
        UIManager.Instance?.ShowHUD();
        _player?.ResetPlayer(new Vector2(0f, 2f), new Vector2(3f, 5f));
    }

    public void GameOver()
    {
        if (_state == GameState.GameOver) return; // guard against double-calls

        _state         = GameState.GameOver;
        Time.timeScale = 0f;

        SaveHighScore(_currentScore);
        UIManager.Instance?.ShowGameOver(_currentScore, _highScore);
    }

    public void RestartGame()
    {
        Time.timeScale = 1f;
        StartGame();
    }

    public void GoToMainMenu()
    {
        Time.timeScale = 1f;
        _state         = GameState.MainMenu;
        _player?.ResetPlayer(new Vector2(0f, 2f), Vector2.zero);
        UIManager.Instance?.ShowMainMenu();
    }

    // -------------------------------------------------------------------------
    // Scoring
    // -------------------------------------------------------------------------

    private const string HIGH_SCORE_KEY = "OrbitLock_HighScore";

    private int _currentScore;
    private int _highScore;

    public int CurrentScore => _currentScore;
    public int HighScore    => _highScore;

    private void Start()
    {
        _highScore = LoadHighScore();
        AssignCircleSprites();
        _player = FindFirstObjectByType<PlayerController>();
        _player?.ResetPlayer(new Vector2(0f, 2f), Vector2.zero);
        UIManager.Instance?.ShowMainMenu();
        Debug.Log($"[GameManager] Start — state={_state}, highScore={_highScore}");
    }

    /// <summary>
    /// Loads the circle sprite from Resources and assigns it to every SpriteRenderer
    /// in the scene that has no sprite yet.  This sidesteps the batchmode bug where
    /// AssetDatabase.LoadAssetAtPath returns null, leaving scene SpriteRenderers empty.
    /// </summary>
    private void AssignCircleSprites()
    {
        // Load as Texture2D — always works regardless of TextureImporter settings in batchmode.
        // Resources.Load<Sprite> requires the texture to be imported as Sprite type, which
        // batchmode often fails to set; loading as Texture2D and calling Sprite.Create is reliable.
        var tex = Resources.Load<Texture2D>("Circle");
        if (tex == null)
        {
            Debug.LogError("[GameManager] Resources/Circle texture not found!");
            return;
        }
        var circle = Sprite.Create(tex,
            new Rect(0, 0, tex.width, tex.height),
            new Vector2(0.5f, 0.5f),
            100f);
        foreach (var sr in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
        {
            if (sr.sprite == null)
                sr.sprite = circle;
        }
        Debug.Log($"[GameManager] Circle sprite ({tex.width}x{tex.height}) assigned to all SpriteRenderers.");
    }

    /// <summary>Call this from PlayerController each time the player completes an orbit.</summary>
    public void AddScore(int points)
    {
        if (_state != GameState.Playing) return;

        _currentScore += points;
        UIManager.Instance?.UpdateScore(_currentScore);
    }

    /// <summary>
    /// Compares currentScore against the stored best, persists the new record
    /// with PlayerPrefs, then attempts a Firebase submission.
    /// </summary>
    public void SaveHighScore(int score)
    {
        if (score > _highScore)
        {
            _highScore = score;
            PlayerPrefs.SetInt(HIGH_SCORE_KEY, _highScore);
            PlayerPrefs.Save();

            Debug.Log($"[GameManager] New high score: {_highScore}");
            SubmitScoreToFirebase(_highScore);
        }
    }

    private int LoadHighScore()
    {
        return PlayerPrefs.GetInt(HIGH_SCORE_KEY, 0);
    }

    // -------------------------------------------------------------------------
    // Firebase
    // -------------------------------------------------------------------------

#if FIREBASE_ENABLED

    private bool          _firebaseReady;
    private FirebaseAuth  _auth;
    private FirebaseUser  _user;
    private FirebaseFirestore _db;

    private const string LEADERBOARD_COLLECTION = "leaderboard";

    /// <summary>
    /// Checks Firebase dependencies, signs in anonymously so every player has
    /// a stable UID, then marks the client as ready to write scores.
    /// </summary>
    private void InitFirebase()
    {
        FirebaseApp.CheckAndFixDependenciesAsync().ContinueWith(task =>
        {
            if (task.Result != DependencyStatus.Available)
            {
                Debug.LogError($"[Firebase] Could not resolve dependencies: {task.Result}");
                return;
            }

            _auth = FirebaseAuth.DefaultInstance;
            _db   = FirebaseFirestore.DefaultInstance;

            // Sign in anonymously so each device gets a stable UID automatically.
            // Replace with email/Google sign-in later if you want named accounts.
            _auth.SignInAnonymouslyAsync().ContinueWith(authTask =>
            {
                if (authTask.IsFaulted || authTask.IsCanceled)
                {
                    Debug.LogError($"[Firebase] Anonymous sign-in failed: {authTask.Exception}");
                    return;
                }

                _user          = authTask.Result.User;
                _firebaseReady = true;
                Debug.Log($"[Firebase] Signed in anonymously. UID: {_user.UserId}");
            });
        });
    }

    /// <summary>
    /// Writes the new high score to:
    ///   leaderboard/{userId}  →  { score, displayName, timestamp }
    ///
    /// Uses SetAsync with merge so repeated calls only update changed fields.
    /// </summary>
    private void SubmitScoreToFirebase(int score)
    {
        if (!_firebaseReady || _user == null)
        {
            Debug.LogWarning("[Firebase] Not ready — score queued locally.");
            // Optionally persist to PlayerPrefs and retry on next session.
            return;
        }

        DocumentReference docRef = _db
            .Collection(LEADERBOARD_COLLECTION)
            .Document(_user.UserId);

        var data = new Dictionary<string, object>
        {
            { "score",       score                         },
            { "displayName", _user.DisplayName ?? "Player" },
            { "timestamp",   FieldValue.ServerTimestamp    }
        };

        docRef.SetAsync(data, SetOptions.MergeAll).ContinueWith(task =>
        {
            if (task.IsFaulted)
                Debug.LogError($"[Firebase] Score write failed: {task.Exception}");
            else
                Debug.Log($"[Firebase] Score {score} written for UID {_user.UserId}.");
        });
    }

#else

    // Stub — compiled when FIREBASE_ENABLED is not defined.
    // Remove this once the SDK is imported and the define is set.
    private void SubmitScoreToFirebase(int score)
    {
        Debug.Log($"[GameManager] Firebase not enabled. Score={score} saved locally only.");
    }

#endif
}
