using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

/// <summary>
/// UIManager — builds and manages all in-game UI panels programmatically.
/// No prefabs or scene assets required; all widgets are created in Awake().
///
/// Panels:
///   MainMenu  — title, orbital demo, how-to-play, best score, PLAY / EXIT
///   HUD       — live score overlay during play
///   GameOver  — final score, best score, PLAY AGAIN / MENU
///   ExitDialog — confirmation dialog triggered by back button
/// </summary>
public class UIManager : MonoBehaviour
{
    // -------------------------------------------------------------------------
    // Singleton
    // -------------------------------------------------------------------------

    public static UIManager Instance { get; private set; }

    // -------------------------------------------------------------------------
    // Panel references
    // -------------------------------------------------------------------------

    private GameObject _mainMenuPanel;
    private GameObject _hudPanel;
    private GameObject _gameOverPanel;
    private GameObject _exitDialogPanel;

    // Updateable text references
    private TMP_Text _menuBestText;
    private TMP_Text _hudScoreText;
    private TMP_Text _gameOverScoreText;
    private TMP_Text _gameOverBestText;

    // -------------------------------------------------------------------------
    // Demo orbit animation
    // -------------------------------------------------------------------------

    private RectTransform _demoPlayer;
    private float         _demoAngle;
    private const float   DEMO_RADIUS = 88f;   // canvas pixels
    private const float   DEMO_SPEED  = 80f;   // degrees / second

    // Shared circle sprite loaded from Resources/Circle.png
    private Sprite _circleSprite;

    // -------------------------------------------------------------------------
    // Lifecycle
    // -------------------------------------------------------------------------

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        // Load the circle texture created by BuildScript so UI demo circles look round.
        var tex = Resources.Load<Texture2D>("Circle");
        if (tex != null)
            _circleSprite = Sprite.Create(tex,
                new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);

        BuildUI();
        // GameManager.Start() will call ShowMainMenu() once high score is loaded.
    }

    private void Update()
    {
        // Animate the orbiting demo dot on the main menu.
        if (_demoPlayer == null || _mainMenuPanel == null || !_mainMenuPanel.activeSelf) return;
        _demoAngle += DEMO_SPEED * Time.deltaTime;
        float rad = _demoAngle * Mathf.Deg2Rad;
        _demoPlayer.anchoredPosition = new Vector2(
            Mathf.Cos(rad) * DEMO_RADIUS,
            Mathf.Sin(rad) * DEMO_RADIUS);
    }

    // -------------------------------------------------------------------------
    // UI construction
    // -------------------------------------------------------------------------

    private void BuildUI()
    {
        // EventSystem is required for button input — add one if the scene lacks it.
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            var esGO = new GameObject("EventSystem");
            esGO.AddComponent<EventSystem>();
            esGO.AddComponent<StandaloneInputModule>();
        }

        // Root canvas — screen-space overlay so it draws on top of the game world.
        var canvasGO = new GameObject("Canvas");
        canvasGO.transform.SetParent(transform, false);

        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode        = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 2400);
        scaler.matchWidthOrHeight  = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();

        var root = canvasGO.transform;

        _mainMenuPanel   = BuildMainMenuPanel(root);
        _hudPanel        = BuildHUDPanel(root);
        _gameOverPanel   = BuildGameOverPanel(root);
        _exitDialogPanel = BuildExitDialogPanel(root);

        // Hide everything — GameManager.Start() decides the first visible panel.
        _mainMenuPanel.SetActive(false);
        _hudPanel.SetActive(false);
        _gameOverPanel.SetActive(false);
        _exitDialogPanel.SetActive(false);
    }

    // ---- Panel builders ------------------------------------------------

    private GameObject BuildMainMenuPanel(Transform root)
    {
        // Dark semi-transparent backdrop so the suns in the game world show faintly.
        var panel = MakeFullPanel(root, "MainMenuPanel", new Color(0.04f, 0.04f, 0.14f, 0.93f));

        // Title
        var title = MakeLabel(panel.transform, "ORBIT LOCK", 108f,
            new Vector2(0.05f, 0.82f), new Vector2(0.95f, 0.92f));
        title.fontStyle = FontStyles.Bold;
        title.color = new Color(1f, 0.85f, 0.2f);

        // Tagline
        var tag = MakeLabel(panel.transform, "Swing through the cosmos", 44f,
            new Vector2(0.1f, 0.77f), new Vector2(0.9f, 0.83f));
        tag.color = new Color(0.75f, 0.75f, 1f);

        // Animated orbital demo (sun + orbiting player dot)
        BuildDemoOrbit(panel.transform);

        // How-to-play lines
        var lines = new[]
        {
            "TAP  \u2192  lock onto the nearest sun",
            "TAP again  \u2192  release and fly",
            "Chain suns to rack up points",
            "Crashing into a sun ends the game",
        };
        float yTop = 0.53f;
        foreach (var line in lines)
        {
            MakeLabel(panel.transform, line, 34f,
                new Vector2(0.05f, yTop - 0.045f), new Vector2(0.95f, yTop));
            yTop -= 0.05f;
        }

        // Best score
        _menuBestText = MakeLabel(panel.transform, "BEST: 0", 52f,
            new Vector2(0.15f, 0.29f), new Vector2(0.85f, 0.35f));
        _menuBestText.color     = new Color(0.4f, 1f, 0.65f);
        _menuBestText.fontStyle = FontStyles.Bold;

        // PLAY button
        var play = MakeButton(panel.transform, "PLAY", 72f,
            new Vector2(0.10f, 0.18f), new Vector2(0.90f, 0.27f),
            new Color(0.13f, 0.62f, 1f));
        play.onClick.AddListener(() => GameManager.Instance?.StartGame());

        // EXIT button
        var exit = MakeButton(panel.transform, "EXIT", 58f,
            new Vector2(0.22f, 0.09f), new Vector2(0.78f, 0.16f),
            new Color(0.55f, 0.08f, 0.08f));
        exit.onClick.AddListener(() => ShowExitDialog());

        return panel;
    }

    private void BuildDemoOrbit(Transform parent)
    {
        // Container anchored to the demo area on the main menu.
        var container = new GameObject("DemoOrbit");
        container.transform.SetParent(parent, false);
        var crt = container.AddComponent<RectTransform>();
        crt.anchorMin = new Vector2(0f,  0.54f);
        crt.anchorMax = new Vector2(1f,  0.76f);
        crt.offsetMin = crt.offsetMax = Vector2.zero;

        // Yellow sun at the centre.
        MakeDemoCircle(container.transform, "DemoSun",    60f, new Color(1f,   0.85f, 0.2f), Vector2.zero);

        // Cyan player dot orbiting the sun.
        var playerGO = new GameObject("DemoPlayer");
        playerGO.transform.SetParent(container.transform, false);
        var img = playerGO.AddComponent<Image>();
        img.sprite = _circleSprite;
        img.color  = new Color(0.3f, 0.8f, 1f);
        _demoPlayer = playerGO.GetComponent<RectTransform>();
        _demoPlayer.anchorMin = _demoPlayer.anchorMax = new Vector2(0.5f, 0.5f);
        _demoPlayer.sizeDelta = new Vector2(30f, 30f);
        _demoPlayer.anchoredPosition = new Vector2(DEMO_RADIUS, 0f);
    }

    private void MakeDemoCircle(Transform parent, string name, float size, Color color, Vector2 offset)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.sprite = _circleSprite;
        img.color  = color;
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = offset;
    }

    private GameObject BuildHUDPanel(Transform root)
    {
        // Transparent panel — just the score label floating in the top-centre.
        var panel = new GameObject("HUDPanel");
        panel.transform.SetParent(root, false);
        var img = panel.AddComponent<Image>();
        img.color = Color.clear;
        var rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        _hudScoreText = MakeLabel(panel.transform, "0", 100f,
            new Vector2(0.25f, 0.88f), new Vector2(0.75f, 0.96f));
        _hudScoreText.fontStyle = FontStyles.Bold;

        return panel;
    }

    private GameObject BuildGameOverPanel(Transform root)
    {
        var panel = MakeFullPanel(root, "GameOverPanel", new Color(0f, 0f, 0f, 0.82f));

        var title = MakeLabel(panel.transform, "GAME OVER", 100f,
            new Vector2(0.05f, 0.61f), new Vector2(0.95f, 0.73f));
        title.fontStyle = FontStyles.Bold;
        title.color = new Color(1f, 0.25f, 0.25f);

        _gameOverScoreText = MakeLabel(panel.transform, "SCORE: 0", 72f,
            new Vector2(0.1f, 0.53f), new Vector2(0.9f, 0.61f));

        _gameOverBestText = MakeLabel(panel.transform, "BEST: 0", 56f,
            new Vector2(0.1f, 0.46f), new Vector2(0.9f, 0.53f));
        _gameOverBestText.color = new Color(0.4f, 1f, 0.65f);

        var playAgain = MakeButton(panel.transform, "PLAY AGAIN", 64f,
            new Vector2(0.10f, 0.34f), new Vector2(0.90f, 0.43f),
            new Color(0.13f, 0.62f, 1f));
        playAgain.onClick.AddListener(() => GameManager.Instance?.StartGame());

        var menu = MakeButton(panel.transform, "MENU", 56f,
            new Vector2(0.20f, 0.24f), new Vector2(0.80f, 0.32f),
            new Color(0.28f, 0.28f, 0.48f));
        menu.onClick.AddListener(() => GameManager.Instance?.GoToMainMenu());

        return panel;
    }

    private GameObject BuildExitDialogPanel(Transform root)
    {
        // Dark overlay that blocks touches reaching the game below.
        var overlay = MakeFullPanel(root, "ExitDialogPanel", new Color(0f, 0f, 0f, 0.72f));

        // Centred dialog box.
        var box = new GameObject("DialogBox");
        box.transform.SetParent(overlay.transform, false);
        var boxImg = box.AddComponent<Image>();
        boxImg.color = new Color(0.07f, 0.07f, 0.20f, 1f);
        var boxRt = box.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(0.08f, 0.38f);
        boxRt.anchorMax = new Vector2(0.92f, 0.62f);
        boxRt.offsetMin = boxRt.offsetMax = Vector2.zero;

        MakeLabel(box.transform, "Exit Orbit Lock?", 60f,
            new Vector2(0.05f, 0.58f), new Vector2(0.95f, 0.90f));

        var yes = MakeButton(box.transform, "YES, QUIT", 50f,
            new Vector2(0.04f, 0.10f), new Vector2(0.46f, 0.46f),
            new Color(0.65f, 0.08f, 0.08f));
        yes.onClick.AddListener(() => Application.Quit());

        var cancel = MakeButton(box.transform, "CANCEL", 50f,
            new Vector2(0.54f, 0.10f), new Vector2(0.96f, 0.46f),
            new Color(0.10f, 0.45f, 0.15f));
        cancel.onClick.AddListener(() => HideExitDialog());

        return overlay;
    }

    // -------------------------------------------------------------------------
    // Widget factories
    // -------------------------------------------------------------------------

    /// <summary>Full-screen Image panel stretched to fill its parent.</summary>
    private static GameObject MakeFullPanel(Transform parent, string name, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return go;
    }

    /// <summary>TextMeshProUGUI label positioned with anchors.</summary>
    private static TMP_Text MakeLabel(Transform parent, string text, float fontSize,
        Vector2 anchorMin, Vector2 anchorMax)
    {
        var go = new GameObject("Label");
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text      = text;
        tmp.fontSize  = fontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color     = Color.white;
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return tmp;
    }

    /// <summary>Button with a coloured Image background and a TMP_Text label.</summary>
    private static Button MakeButton(Transform parent, string label, float fontSize,
        Vector2 anchorMin, Vector2 anchorMax, Color bgColor)
    {
        var go = new GameObject("Btn_" + label);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = bgColor;
        var btn = go.AddComponent<Button>();
        var cols = btn.colors;
        cols.highlightedColor = Color.Lerp(bgColor, Color.white, 0.25f);
        cols.pressedColor     = Color.Lerp(bgColor, Color.black, 0.25f);
        btn.colors = cols;
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        var lblGO = new GameObject("Label");
        lblGO.transform.SetParent(go.transform, false);
        var tmp = lblGO.AddComponent<TextMeshProUGUI>();
        tmp.text      = label;
        tmp.fontSize  = fontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color     = Color.white;
        var lrt = lblGO.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = lrt.offsetMax = Vector2.zero;

        return btn;
    }

    // -------------------------------------------------------------------------
    // Public API
    // -------------------------------------------------------------------------

    public void ShowMainMenu()
    {
        _mainMenuPanel.SetActive(true);
        _hudPanel.SetActive(false);
        _gameOverPanel.SetActive(false);
        _exitDialogPanel.SetActive(false);

        if (_menuBestText != null && GameManager.Instance != null)
            _menuBestText.text = $"BEST: {GameManager.Instance.HighScore}";
    }

    public void ShowHUD()
    {
        _mainMenuPanel.SetActive(false);
        _hudPanel.SetActive(true);
        _gameOverPanel.SetActive(false);
        _exitDialogPanel.SetActive(false);
        UpdateScore(0);
    }

    public void ShowGameOver(int score, int best)
    {
        _mainMenuPanel.SetActive(false);
        _hudPanel.SetActive(false);
        _gameOverPanel.SetActive(true);
        _exitDialogPanel.SetActive(false);

        if (_gameOverScoreText != null) _gameOverScoreText.text = $"SCORE: {score}";
        if (_gameOverBestText  != null) _gameOverBestText.text  = $"BEST:  {best}";
    }

    public void UpdateScore(int score)
    {
        if (_hudScoreText != null)
            _hudScoreText.text = score.ToString();
    }

    public void ShowExitDialog() => _exitDialogPanel.SetActive(true);
    public void HideExitDialog() => _exitDialogPanel.SetActive(false);
}
