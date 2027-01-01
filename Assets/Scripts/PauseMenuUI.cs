using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PauseMenuUI : MonoBehaviour
{
    private static Sprite logoCircleSprite;
    private GameObject startOverlay;
    private GameObject pauseOverlay;
    private GameObject gameOverOverlay;
    private GameObject settingsOverlay;
    private GameObject confirmationOverlay;
    private TMP_Text confirmationPrompt;
    private playerscript playerController;
    private bool hasStarted;
    private bool isPaused;
    private bool isGameOver;
    private bool settingsOpenedFromPause;
    private float previousTimeScale = 1f;
    private ConfirmationAction pendingConfirmation;

    private enum ConfirmationAction
    {
        QuitApplication,
        ReturnToMainMenu
    }

    private void Awake()
    {
        playerController = GetComponent<playerscript>();
        AudioListener.volume = Mathf.Clamp01(
            PlayerPrefs.GetFloat("WildCoil.MasterVolume", AudioListener.volume));
        CreateInterface();
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        isPaused = true;
        UnlockCursor();
        startOverlay.SetActive(true);
    }

    private void Update()
    {
        bool escapePressed = Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame;

        if (confirmationOverlay != null && confirmationOverlay.activeSelf)
        {
            if (escapePressed)
                CancelConfirmation();
            return;
        }

        if (settingsOverlay != null && settingsOverlay.activeSelf)
        {
            if (escapePressed)
                CloseSettings();
            return;
        }

        if (isGameOver)
            return;

        if (!hasStarted)
        {
            if (Keyboard.current != null &&
                (Keyboard.current.enterKey.wasPressedThisFrame ||
                 Keyboard.current.spaceKey.wasPressedThisFrame))
                StartGame();
            return;
        }

        if (escapePressed)
        {
            TogglePause();
            return;
        }

    }

    private void OnDisable()
    {
        ResumeGame();
        UnlockCursor();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            UnlockCursor();
        else if (hasStarted && !isPaused && !isGameOver)
            LockCursor();
    }

    private void CreateInterface()
    {
        GameObject canvasObject = new GameObject(
            "Pause Menu Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        CreateStartOverlay(canvasObject.transform);

        pauseOverlay = new GameObject(
            "Pause Overlay",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        pauseOverlay.transform.SetParent(canvasObject.transform, false);
        RectTransform overlayRect = pauseOverlay.GetComponent<RectTransform>();
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;

        Image overlayImage = pauseOverlay.GetComponent<Image>();
        overlayImage.color = new Color(0f, 0f, 0f, 0.72f);

        Image panelImage = CreateImage("Pause Panel", pauseOverlay.transform,
            new Color(0.07f, 0.1f, 0.13f, 0.98f));
        RectTransform panelRect = panelImage.rectTransform;
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(560f, 420f);

        CreateLabel("Pause Title", panelRect, "PAUSED", 42f,
            TextAlignmentOptions.Center, new Vector2(0f, 150f), new Vector2(460f, 56f));

        Button resumeButton = CreateButton(
            "Resume Button",
            panelRect,
            "RESUME",
            new Vector2(270f, 48f),
            new Vector2(0f, 82f),
            new Color(0.13f, 0.48f, 0.34f, 1f));
        resumeButton.onClick.AddListener(ResumeGame);

        Button pauseSettingsButton = CreateButton(
            "Pause Settings Button",
            panelRect,
            "SETTINGS",
            new Vector2(270f, 48f),
            new Vector2(0f, 22f),
            new Color(0.12f, 0.23f, 0.28f, 1f));
        pauseSettingsButton.onClick.AddListener(() => OpenSettings(true));

        Button mainMenuButton = CreateButton(
            "Quit To Main Menu Button",
            panelRect,
            "QUIT TO MAIN MENU",
            new Vector2(270f, 48f),
            new Vector2(0f, -38f),
            new Color(0.48f, 0.31f, 0.12f, 1f));
        mainMenuButton.onClick.AddListener(AskToReturnToMainMenu);

        Button pauseQuitButton = CreateButton(
            "Pause Quit Button",
            panelRect,
            "QUIT GAME",
            new Vector2(270f, 48f),
            new Vector2(0f, -98f),
            new Color(0.58f, 0.16f, 0.16f, 1f));
        pauseQuitButton.onClick.AddListener(AskToQuitApplication);

        CreateGameOverOverlay(canvasObject.transform);
        CreateSettingsOverlay(canvasObject.transform);
        CreateConfirmationOverlay(canvasObject.transform);
        pauseOverlay.SetActive(false);
    }

    private void CreateStartOverlay(Transform parent)
    {
        startOverlay = CreateOverlay("Start Menu Overlay", parent, 0.84f);
        Image panel = CreateImage("Start Menu Panel", startOverlay.transform,
            new Color(0.035f, 0.075f, 0.085f, 0.99f));
        RectTransform panelRect = panel.rectTransform;
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(700f, 560f);

        Image edge = CreateImage("Menu Green Edge", startOverlay.transform,
            new Color(0.21f, 0.72f, 0.43f, 0.78f));
        RectTransform edgeRect = edge.rectTransform;
        edgeRect.anchorMin = new Vector2(0.5f, 0.5f);
        edgeRect.anchorMax = new Vector2(0.5f, 0.5f);
        edgeRect.sizeDelta = new Vector2(704f, 564f);
        edge.transform.SetSiblingIndex(0);
        panel.transform.SetAsLastSibling();
        panelRect.sizeDelta = new Vector2(696f, 556f);

        CreateSnakeLogo(panelRect);
        TMP_Text title = CreateLabel("Game Title", panelRect, "WILD COIL", 58f,
            TextAlignmentOptions.Center, new Vector2(0f, 95f), new Vector2(560f, 76f));
        title.fontStyle = FontStyles.Bold;
        CreateLabel("Game Tagline", panelRect, "GROW YOUR TRAIL  /  OUTRUN THE HUNTERS", 18f,
            TextAlignmentOptions.Center, new Vector2(0f, 48f), new Vector2(580f, 30f));
        Image divider = CreateImage("Menu Accent Divider", panelRect,
            new Color(0.27f, 0.85f, 0.5f, 0.9f));
        divider.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        divider.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        divider.rectTransform.sizeDelta = new Vector2(360f, 3f);
        divider.rectTransform.anchoredPosition = new Vector2(0f, 22f);

        Button startButton = CreateButton(
            "Start Game Button",
            panelRect,
            "START RUN",
            new Vector2(300f, 52f),
            new Vector2(0f, -22f),
            new Color(0.13f, 0.48f, 0.34f, 1f));
        startButton.onClick.AddListener(StartGame);

        Button settingsButton = CreateButton(
            "Start Settings Button",
            panelRect,
            "SETTINGS",
            new Vector2(300f, 48f),
            new Vector2(0f, -86f),
            new Color(0.12f, 0.23f, 0.28f, 1f));
        settingsButton.onClick.AddListener(() => OpenSettings(false));

        Button quitButton = CreateButton(
            "Start Menu Quit Button",
            panelRect,
            "QUIT GAME",
            new Vector2(300f, 48f),
            new Vector2(0f, -146f),
            new Color(0.58f, 0.16f, 0.16f, 1f));
        quitButton.onClick.AddListener(AskToQuitApplication);

        Image controlsCard = CreateImage("Controls Card", panelRect,
            new Color(0.055f, 0.11f, 0.12f, 1f));
        controlsCard.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        controlsCard.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        controlsCard.rectTransform.sizeDelta = new Vector2(610f, 76f);
        controlsCard.rectTransform.anchoredPosition = new Vector2(0f, -232f);
        CreateLabel("Movement Controls", panelRect,
            "WASD / ARROWS  STEER     MOUSE  LOOK     SHIFT  SPRINT",
            15f, TextAlignmentOptions.Center, new Vector2(0f, -215f), new Vector2(580f, 26f));
        CreateLabel("Camera Controls", panelRect,
            "LEFT CLICK  GUIDE     WHEEL  ZOOM     SPACE  BURST     ESC  PAUSE",
            14f, TextAlignmentOptions.Center, new Vector2(0f, -245f), new Vector2(600f, 24f));
    }

    private static void CreateSnakeLogo(Transform parent)
    {
        RectTransform logo = CreateRect(
            "Snake Game Logo",
            parent,
            new Vector2(118f, 70f),
            new Vector2(0f, 190f));
        logo.anchorMin = new Vector2(0.5f, 0.5f);
        logo.anchorMax = new Vector2(0.5f, 0.5f);

        Color snakeGreen = new Color(0.31f, 0.84f, 0.43f, 1f);
        Vector2[] body = {
            new Vector2(-34f, 14f), new Vector2(-14f, 14f),
            new Vector2(6f, 14f), new Vector2(6f, -6f),
            new Vector2(26f, -6f), new Vector2(26f, -24f)
        };
        for (int i = 0; i < body.Length; i++)
        {
            Image segmentImage = CreateImage("Logo Snake Segment", logo, snakeGreen);
            segmentImage.sprite = GetLogoCircleSprite();
            segmentImage.preserveAspect = true;
            RectTransform segment = segmentImage.rectTransform;
            segment.anchorMin = new Vector2(0.5f, 0.5f);
            segment.anchorMax = new Vector2(0.5f, 0.5f);
            segment.sizeDelta = i == body.Length - 1
                ? new Vector2(22f, 22f)
                : new Vector2(19f, 19f);
            segment.anchoredPosition = body[i];
        }

        Image appleImage = CreateImage("Logo Apple", logo, new Color(0.96f, 0.22f, 0.2f, 1f));
        appleImage.sprite = GetLogoCircleSprite();
        appleImage.preserveAspect = true;
        RectTransform apple = appleImage.rectTransform;
        apple.anchorMin = new Vector2(0.5f, 0.5f);
        apple.anchorMax = new Vector2(0.5f, 0.5f);
        apple.sizeDelta = new Vector2(17f, 17f);
        apple.anchoredPosition = new Vector2(-38f, -20f);

        Image leaf = CreateImage("Logo Apple Leaf", logo, new Color(0.35f, 0.92f, 0.38f, 1f));
        leaf.sprite = GetLogoCircleSprite();
        leaf.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        leaf.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        leaf.rectTransform.sizeDelta = new Vector2(8f, 5f);
        leaf.rectTransform.anchoredPosition = new Vector2(-33f, -10f);
    }

    private void CreateSettingsOverlay(Transform parent)
    {
        settingsOverlay = CreateOverlay("Settings Overlay", parent, 0.84f);
        Image panel = CreateImage("Settings Panel", settingsOverlay.transform,
            new Color(0.045f, 0.085f, 0.095f, 0.99f));
        RectTransform panelRect = panel.rectTransform;
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(680f, 500f);

        CreateLabel("Settings Title", panelRect, "SETTINGS", 42f,
            TextAlignmentOptions.Center, new Vector2(0f, 185f), new Vector2(500f, 56f));
        Image divider = CreateImage("Settings Accent Divider", panelRect,
            new Color(0.27f, 0.85f, 0.5f, 0.9f));
        divider.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        divider.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        divider.rectTransform.sizeDelta = new Vector2(360f, 3f);
        divider.rectTransform.anchoredPosition = new Vector2(0f, 148f);

        CreateSettingsSlider(panelRect, "Master Volume", 0f, 100f,
            AudioListener.volume * 100f, 90f, "{0:0}%", value => SetMasterVolume(value / 100f));
        float sensitivity = playerController != null ? playerController.MouseSensitivity : 0.2f;
        CreateSettingsSlider(panelRect, "Mouse Sensitivity", 0.05f, 0.8f,
            sensitivity, 15f, "{0:0.00}", value => playerController?.SetMouseSensitivity(value));
        float cameraDistance = playerController != null ? playerController.CameraDistance : 10f;
        CreateSettingsSlider(panelRect, "Camera Distance", 7f, 19f,
            cameraDistance, -60f, "{0:0.0} m", value => playerController?.SetCameraDistance(value));

        CreateLabel("Settings Note", panelRect,
            "Scroll wheel also changes camera distance during a run.", 16f,
            TextAlignmentOptions.Center, new Vector2(0f, -122f), new Vector2(570f, 26f));

        Button backButton = CreateButton(
            "Settings Back Button",
            panelRect,
            "BACK",
            new Vector2(260f, 50f),
            new Vector2(0f, -190f),
            new Color(0.13f, 0.48f, 0.34f, 1f));
        backButton.onClick.AddListener(CloseSettings);
        settingsOverlay.SetActive(false);
    }

    private static Slider CreateSettingsSlider(
        Transform parent,
        string label,
        float minimum,
        float maximum,
        float value,
        float y,
        string valueFormat,
        UnityEngine.Events.UnityAction<float> onChanged)
    {
        CreateLabel(label + " Label", parent, label, 19f,
            TextAlignmentOptions.Left, new Vector2(-170f, y), new Vector2(235f, 34f));

        GameObject sliderObject = new GameObject(
            label + " Slider",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(Slider));
        sliderObject.transform.SetParent(parent, false);
        RectTransform sliderRect = sliderObject.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0.5f, 0.5f);
        sliderRect.anchorMax = new Vector2(0.5f, 0.5f);
        sliderRect.sizeDelta = new Vector2(230f, 18f);
        sliderRect.anchoredPosition = new Vector2(55f, y);

        Image track = sliderObject.GetComponent<Image>();
        track.color = new Color(0.14f, 0.2f, 0.2f, 1f);
        track.raycastTarget = true;

        GameObject fillObject = new GameObject(
            "Fill",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        fillObject.transform.SetParent(sliderObject.transform, false);
        RectTransform fillRect = fillObject.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = new Vector2(2f, 2f);
        fillRect.offsetMax = new Vector2(-2f, -2f);
        Image fillImage = fillObject.GetComponent<Image>();
        fillImage.color = new Color(0.26f, 0.79f, 0.45f, 1f);
        fillImage.raycastTarget = false;

        GameObject handleObject = new GameObject(
            "Handle",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        handleObject.transform.SetParent(sliderObject.transform, false);
        RectTransform handleRect = handleObject.GetComponent<RectTransform>();
        handleRect.anchorMin = new Vector2(0.5f, 0.5f);
        handleRect.anchorMax = new Vector2(0.5f, 0.5f);
        handleRect.sizeDelta = new Vector2(20f, 28f);
        Image handleImage = handleObject.GetComponent<Image>();
        handleImage.color = new Color(0.83f, 0.98f, 0.88f, 1f);

        Slider slider = sliderObject.GetComponent<Slider>();
        slider.fillRect = fillRect;
        slider.handleRect = handleRect;
        slider.targetGraphic = handleImage;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = minimum;
        slider.maxValue = maximum;
        slider.wholeNumbers = false;
        slider.navigation = new Navigation { mode = Navigation.Mode.None };
        slider.SetValueWithoutNotify(Mathf.Clamp(value, minimum, maximum));

        TMP_Text valueText = CreateLabel(label + " Value", parent,
            string.Format(valueFormat, slider.value), 17f,
            TextAlignmentOptions.Right, new Vector2(248f, y), new Vector2(92f, 32f));
        slider.onValueChanged.AddListener(nextValue =>
        {
            valueText.text = string.Format(valueFormat, nextValue);
            onChanged?.Invoke(nextValue);
        });
        return slider;
    }

    private void CreateConfirmationOverlay(Transform parent)
    {
        confirmationOverlay = CreateOverlay("Confirmation Overlay", parent, 0.88f);
        Image panel = CreateImage("Confirmation Panel", confirmationOverlay.transform,
            new Color(0.045f, 0.085f, 0.095f, 0.99f));
        RectTransform panelRect = panel.rectTransform;
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(560f, 290f);

        CreateLabel("Confirmation Title", panelRect, "ARE YOU SURE?", 38f,
            TextAlignmentOptions.Center, new Vector2(0f, 82f), new Vector2(470f, 54f));
        confirmationPrompt = CreateLabel("Confirmation Prompt", panelRect,
            "Do you want to quit the game?", 21f,
            TextAlignmentOptions.Center, new Vector2(0f, 22f), new Vector2(470f, 48f));

        Button cancelButton = CreateButton(
            "Confirmation Cancel Button",
            panelRect,
            "CANCEL",
            new Vector2(200f, 50f),
            new Vector2(-112f, -64f),
            new Color(0.12f, 0.23f, 0.28f, 1f));
        cancelButton.onClick.AddListener(CancelConfirmation);

        Button confirmButton = CreateButton(
            "Confirmation Confirm Button",
            panelRect,
            "CONFIRM",
            new Vector2(200f, 50f),
            new Vector2(112f, -64f),
            new Color(0.58f, 0.16f, 0.16f, 1f));
        confirmButton.onClick.AddListener(ConfirmPendingAction);
        confirmationOverlay.SetActive(false);
    }

    private static Sprite GetLogoCircleSprite()
    {
        if (logoCircleSprite != null)
            return logoCircleSprite;

        const int size = 32;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f - size * 0.5f) / (size * 0.5f);
            float dy = (y + 0.5f - size * 0.5f) / (size * 0.5f);
            float distance = Mathf.Sqrt(dx * dx + dy * dy);
            float alpha = 1f - Mathf.SmoothStep(0.88f, 1f, distance);
            texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
        }
        texture.Apply();
        logoCircleSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f), size);
        return logoCircleSprite;
    }

    private void CreateGameOverOverlay(Transform parent)
    {
        gameOverOverlay = new GameObject(
            "Game Over Overlay",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        gameOverOverlay.transform.SetParent(parent, false);

        RectTransform overlayRect = gameOverOverlay.GetComponent<RectTransform>();
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;
        gameOverOverlay.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.82f);

        Image panel = CreateImage("Game Over Panel", gameOverOverlay.transform,
            new Color(0.07f, 0.1f, 0.13f, 0.98f));
        RectTransform panelRect = panel.rectTransform;
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(520f, 300f);

        CreateLabel("Game Over Title", panelRect, "GAME OVER", 38f,
            TextAlignmentOptions.Center, new Vector2(0f, 78f), new Vector2(460f, 52f));
        CreateLabel("Game Over Message", panelRect, "You ran out of lives", 22f,
            TextAlignmentOptions.Center, new Vector2(0f, 20f), new Vector2(440f, 36f));

        Button restartButton = CreateButton(
            "Restart Button",
            panelRect,
            "RESTART",
            new Vector2(220f, 52f),
            new Vector2(0f, -65f),
            new Color(0.13f, 0.48f, 0.34f, 1f));
        restartButton.onClick.AddListener(RestartCurrentScene);

        Button quitButton = CreateButton(
            "Game Over Quit Button",
            panelRect,
            "QUIT GAME",
            new Vector2(220f, 52f),
            new Vector2(0f, -130f),
            new Color(0.58f, 0.16f, 0.16f, 1f));
        quitButton.onClick.AddListener(AskToQuitApplication);

        gameOverOverlay.SetActive(false);
    }

    private static GameObject CreateOverlay(string name, Transform parent, float opacity)
    {
        GameObject overlay = new GameObject(
            name,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        overlay.transform.SetParent(parent, false);
        RectTransform rect = overlay.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        overlay.GetComponent<Image>().color = new Color(0f, 0f, 0f, opacity);
        return overlay;
    }

    private void TogglePause()
    {
        if (isPaused)
            ResumeGame();
        else
            PauseGame();
    }

    private void OpenSettings(bool fromPause)
    {
        settingsOpenedFromPause = fromPause;
        startOverlay.SetActive(false);
        pauseOverlay.SetActive(false);
        settingsOverlay.SetActive(true);
        UnlockCursor();
    }

    private void CloseSettings()
    {
        settingsOverlay.SetActive(false);
        if (settingsOpenedFromPause)
            pauseOverlay.SetActive(true);
        else
            startOverlay.SetActive(true);
    }

    private static void SetMasterVolume(float value)
    {
        AudioListener.volume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat("WildCoil.MasterVolume", AudioListener.volume);
        PlayerPrefs.Save();
    }

    private void AskToQuitApplication()
    {
        pendingConfirmation = ConfirmationAction.QuitApplication;
        confirmationPrompt.text = "Do you really want to quit the game?";
        confirmationOverlay.SetActive(true);
    }

    private void AskToReturnToMainMenu()
    {
        pendingConfirmation = ConfirmationAction.ReturnToMainMenu;
        confirmationPrompt.text = "Return to the main menu? Your current run will restart.";
        confirmationOverlay.SetActive(true);
    }

    private void CancelConfirmation()
    {
        confirmationOverlay.SetActive(false);
    }

    private void ConfirmPendingAction()
    {
        confirmationOverlay.SetActive(false);
        if (pendingConfirmation == ConfirmationAction.ReturnToMainMenu)
            RestartCurrentScene();
        else
            QuitGame();
    }

    private void PauseGame()
    {
        if (isPaused || !hasStarted)
            return;

        isPaused = true;
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        UnlockCursor();
        pauseOverlay.SetActive(true);
    }

    private void ResumeGame()
    {
        if (!isPaused)
            return;

        isPaused = false;
        Time.timeScale = previousTimeScale;
        if (hasStarted)
            LockCursor();
        else
            UnlockCursor();
        if (pauseOverlay != null)
            pauseOverlay.SetActive(false);
    }

    private void StartGame()
    {
        hasStarted = true;
        startOverlay.SetActive(false);
        ResumeGame();
    }

    public void ShowGameOver()
    {
        if (isGameOver)
            return;

        isGameOver = true;
        isPaused = true;
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        UnlockCursor();
        if (pauseOverlay != null)
            pauseOverlay.SetActive(false);
        gameOverOverlay.SetActive(true);
    }

    private static void RestartCurrentScene()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private static void QuitGame()
    {
        Time.timeScale = 1f;
        Application.Quit();
    }

    private static void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private static void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private static Button CreateButton(
        string name,
        Transform parent,
        string label,
        Vector2 size,
        Vector2 position,
        Color color)
    {
        GameObject buttonObject = new GameObject(
            name,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = new Vector2(0.5f, 0.5f);
        buttonRect.anchorMax = new Vector2(0.5f, 0.5f);
        buttonRect.sizeDelta = size;
        buttonRect.anchoredPosition = position;

        Image image = buttonObject.GetComponent<Image>();
        image.color = color;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };

        ColorBlock colors = button.colors;
        colors.normalColor = color;
        colors.highlightedColor = Color.Lerp(color, Color.white, 0.18f);
        colors.pressedColor = Color.Lerp(color, Color.black, 0.2f);
        button.colors = colors;

        TMP_Text text = CreateLabel(
            label,
            buttonRect,
            label,
            20f,
            TextAlignmentOptions.Center,
            Vector2.zero,
            size);
        text.fontStyle = FontStyles.Bold;
        return button;
    }

    private static TMP_Text CreateLabel(
        string name,
        Transform parent,
        string content,
        float fontSize,
        TextAlignmentOptions alignment,
        Vector2 position,
        Vector2 size)
    {
        GameObject textObject = new GameObject(
            name,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);

        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        TMP_Text text = textObject.GetComponent<TMP_Text>();
        text.font = TMP_Settings.defaultFontAsset;
        text.text = content;
        text.fontSize = fontSize;
        text.color = Color.white;
        text.alignment = alignment;
        text.raycastTarget = false;
        return text;
    }

    private static Image CreateImage(string name, Transform parent, Color color)
    {
        GameObject imageObject = new GameObject(
            name,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        imageObject.transform.SetParent(parent, false);

        Image image = imageObject.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private static RectTransform CreateRect(
        string name,
        Transform parent,
        Vector2 size,
        Vector2 position)
    {
        GameObject rectObject = new GameObject(name, typeof(RectTransform));
        rectObject.transform.SetParent(parent, false);

        RectTransform rect = rectObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }
}
