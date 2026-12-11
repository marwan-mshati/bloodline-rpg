using System;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class CaughtRespawnUIController : UIPopupController
{
    public static CaughtRespawnUIController Instance { get; private set; }
    public bool IsCaughtScreenActive => waitingForInput;

    [Header("Dependencies")]
    [SerializeField] private UIDocument uiDocument;
    [SerializeField] private GameManager gameManager;

    [Header("Behavior")]
    [SerializeField] private float confirmInputDelay = 0.35f;
    [SerializeField] private bool lockCursorWhileCaught = true;

    private VisualElement root;
    private VisualElement caughtScreenRoot;
    private Label caughtSubText;

    private Action onConfirmRespawn;
    private bool waitingForInput;
    private float canConfirmAtUnscaledTime;

    private FirstPersonController firstPersonController;
    private PlayerController playerController;
    private readonly System.Collections.Generic.List<CinemachinePOVExtension> temporarilyDisabledPovExtensions =
        new System.Collections.Generic.List<CinemachinePOVExtension>();

    protected override UIDocument GetDocument()
    {
        if (uiDocument == null)
            uiDocument = GetComponent<UIDocument>();

        return uiDocument;
    }

    protected override VisualElement PopupRoot => caughtScreenRoot;

    protected override void CacheUIReferences()
    {
        EnsureUiReferences();
    }

    private void Awake()
    {
        if (Instance == null || Instance == this)
            Instance = this;
    }

    private void OnEnable()
    {
        InitializePopupController();
    }

    private void Start()
    {
        InitializePopupClosedState();
    }

    private void OnDisable()
    {
        waitingForInput = false;
        onConfirmRespawn = null;
        HideCaughtScreen();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (!waitingForInput)
            return;

        if (Time.unscaledTime < canConfirmAtUnscaledTime)
            return;

        if (GameInput.GetButtonDown(GameInput.Respawn))
            ConfirmRespawn();
    }

    public void ShowCaughtScreen(GameObject player, Action confirmCallback)
    {
        OpenPopup();

        if (gameManager == null)
            gameManager = FindObjectOfType<GameManager>();

        if (gameManager != null)
        {
            if (gameManager.player == null)
                gameManager.player = player;

            gameManager.LockPlayer();
            gameManager.LockCamera();
            gameManager.FixCamera();
        }

        firstPersonController = null;
        playerController = null;

        if (player != null)
        {
            firstPersonController = player.GetComponentInChildren<FirstPersonController>(true);
            if (firstPersonController == null)
                firstPersonController = player.GetComponentInParent<FirstPersonController>();

            playerController = player.GetComponentInChildren<PlayerController>(true);
            if (playerController == null)
                playerController = player.GetComponentInParent<PlayerController>();
        }

        if (firstPersonController == null)
            firstPersonController = FindObjectOfType<FirstPersonController>();
        if (playerController == null)
            playerController = FindObjectOfType<PlayerController>();

        if (firstPersonController != null)
            firstPersonController.SetLock(true);
        if (playerController != null)
            playerController.isMovementEnabled = false;

        temporarilyDisabledPovExtensions.Clear();
        var povExtensions = FindObjectsOfType<CinemachinePOVExtension>(true);
        for (int i = 0; i < povExtensions.Length; i++)
        {
            var pov = povExtensions[i];
            if (pov == null || !pov.enabled) continue;

            pov.enabled = false;
            temporarilyDisabledPovExtensions.Add(pov);
        }

        waitingForInput = true;
        onConfirmRespawn = confirmCallback;
        canConfirmAtUnscaledTime = Time.unscaledTime + Mathf.Max(0f, confirmInputDelay);

        ShowCaughtScreenVisual();

        if (lockCursorWhileCaught)
        {
            UnityEngine.Cursor.lockState = CursorLockMode.Locked;
            UnityEngine.Cursor.visible = false;
        }
    }

    private void ConfirmRespawn()
    {
        if (!waitingForInput)
            return;

        waitingForInput = false;

        Action callback = onConfirmRespawn;
        onConfirmRespawn = null;
        callback?.Invoke();

        if (gameManager != null)
            gameManager.UnlockCamera();

        if (firstPersonController != null)
            firstPersonController.SetLock(false);
        if (playerController != null)
            playerController.isMovementEnabled = true;

        for (int i = 0; i < temporarilyDisabledPovExtensions.Count; i++)
        {
            if (temporarilyDisabledPovExtensions[i] != null)
                temporarilyDisabledPovExtensions[i].enabled = true;
        }
        temporarilyDisabledPovExtensions.Clear();

        UnityEngine.Cursor.lockState = CursorLockMode.Locked;
        UnityEngine.Cursor.visible = false;

        ClosePopup();
    }

    private void EnsureUiReferences()
    {
        UIDocument document = GetDocument();
        if (document == null)
        {
            Debug.LogError("[CaughtRespawnUI] UIDocument is missing.");
            return;
        }

        root = Root ?? document.rootVisualElement;
        if (root == null)
        {
            Debug.LogError("[CaughtRespawnUI] rootVisualElement is null. Check UIDocument Source Asset.");
            return;
        }

        caughtScreenRoot = root.Q<VisualElement>("CaughtScreenRoot");
        caughtSubText = root.Q<Label>(className: "caught-sub-text");

        if (caughtScreenRoot == null)
            BuildFallbackOverlay();

        if (caughtScreenRoot != null)
            ForceFullScreen(caughtScreenRoot);
    }

    private void BuildFallbackOverlay()
    {
        if (root == null)
            return;

        caughtScreenRoot = new VisualElement { name = "CaughtScreenRoot" };
        caughtScreenRoot.AddToClassList("screen-container");
        caughtScreenRoot.AddToClassList("caught-screen-root");

        var window = new VisualElement();
        window.AddToClassList("caught-window");

        var header = new VisualElement();
        header.AddToClassList("caught-header");

        var headerTitle = new Label("CAUGHT BY THE GUARDS");
        headerTitle.AddToClassList("caught-header-title");
        header.Add(headerTitle);

        var body = new VisualElement();
        body.AddToClassList("caught-body");

        var mainText = new Label("Police caught you.");
        mainText.AddToClassList("caught-main-text");
        body.Add(mainText);

        caughtSubText = new Label($"Press {GameInput.GetDisplayName(GameInput.Respawn)} to respawn at your house");
        caughtSubText.AddToClassList("caught-sub-text");
        body.Add(caughtSubText);

        window.Add(header);
        window.Add(body);
        caughtScreenRoot.Add(window);
        root.Add(caughtScreenRoot);
    }

    private void ForceFullScreen(VisualElement overlay)
    {
        overlay.pickingMode = PickingMode.Position;
        overlay.style.position = Position.Absolute;
        overlay.style.left = 0;
        overlay.style.right = 0;
        overlay.style.top = 0;
        overlay.style.bottom = 0;
        overlay.style.width = Length.Percent(100);
        overlay.style.height = Length.Percent(100);
        overlay.style.flexGrow = 1;
    }

    private void ShowCaughtScreenVisual()
    {
        if (caughtScreenRoot == null)
            return;

        ForceFullScreen(caughtScreenRoot);
        if (caughtSubText != null)
            caughtSubText.text = $"Press {GameInput.GetDisplayName(GameInput.Respawn)} to respawn at your house";
    }

    private void HideCaughtScreen()
    {
        if (caughtScreenRoot != null)
            caughtScreenRoot.style.display = DisplayStyle.None;
    }
}
