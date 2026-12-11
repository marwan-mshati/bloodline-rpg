using System.Collections;
using C__Classes.Activites;
using Cinemachine;
using UnityEngine;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

[RequireComponent(typeof(UIDocument))]
public class HouseMarketUIController : UIPopupController
{
    [Header("UI Document")]
    [SerializeField] private UIDocument document;

    [Header("Runtime Dependencies")]
    [SerializeField] private GameManager gameManager;
    [SerializeField] private PlayerInventory playerInventory;

    [Header("Audio")]
    [SerializeField] private AudioClip clickSound;
    [SerializeField] private AudioClip successSound;

    [Header("Camera Preview")]
    [Tooltip("Distance from house center for the preview camera.")]
    [SerializeField] private float cameraDistance = 12f;

    [Tooltip("Height offset for the preview camera above the house center.")]
    [SerializeField] private float cameraHeightOffset = 4f;

    [Tooltip("Speed of the camera transition (higher = faster).")]
    [SerializeField] private float cameraTransitionSpeed = 3f;

    private HouseMarketAction currentMarketAction;
    private AudioSource audioSource;
    private VisualElement root;
    private VisualElement screenContainer;
    private Label feedbackLabel;
    private Label coinsLabel;
    private Button closeButton;
    private ScrollView houseListContainer;

    // List panel
    private VisualElement listPanel;

    // Preview panel (floating HUD over camera view)
    private VisualElement previewPanel;
    private Label detailHouseName;
    private Label detailHousePrice;
    private Label detailHouseStatus;
    private Button detailBuyButton;
    private Button detailBackButton;
    private VisualElement previewFeedbackCard;
    private Label detailFeedbackLabel;

    private HousePurchaseOffer[] currentOffers;
    private string selectedHouseId;

    // Camera preview
    private CinemachineVirtualCamera previewVCam;
    private Coroutine cameraCoroutine;
    private Coroutine feedbackFadeCoroutine;
    private bool isPreviewing;

    protected override UIDocument GetDocument()
    {
        if (document == null)
            document = GetComponent<UIDocument>();
        return document;
    }

    protected override VisualElement PopupRoot => screenContainer;

    private void OnEnable()
    {
        if (audioSource == null)
            audioSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();

        InitializePopupController();
    }

    private void Start()
    {
        ResolveDependencies();
        InitializePopupClosedState();
    }

    protected override void CacheUIReferences()
    {
        if (Root == null)
            return;

        root = Root;
        screenContainer = root.Q<VisualElement>("ScreenContainer");
        feedbackLabel = root.Q<Label>("FeedbackLabel");
        coinsLabel = root.Q<Label>("CoinsLabel");
        closeButton = root.Q<Button>("CloseBtn");
        houseListContainer = root.Q<ScrollView>("HouseListContainer");

        listPanel = root.Q<VisualElement>("ListPanel");
        previewPanel = root.Q<VisualElement>("PreviewPanel");
        detailHouseName = root.Q<Label>("DetailHouseName");
        detailHousePrice = root.Q<Label>("DetailHousePrice");
        detailHouseStatus = root.Q<Label>("DetailHouseStatus");
        detailBuyButton = root.Q<Button>("DetailBuyBtn");
        detailBackButton = root.Q<Button>("DetailBackBtn");
        previewFeedbackCard = root.Q<VisualElement>("PreviewFeedbackCard");
        detailFeedbackLabel = root.Q<Label>("DetailFeedbackLabel");
    }

    protected override void BindUI()
    {
        if (closeButton != null)
            closeButton.clicked += CloseUI;

        if (detailBuyButton != null)
            detailBuyButton.clicked += OnBuyClicked;

        if (detailBackButton != null)
            detailBackButton.clicked += OnBackFromPreview;
    }

    // ── Public API ──────────────────────────────────────────────────────

    public void Initialize(HouseMarketAction marketAction)
    {
        currentMarketAction = marketAction;
        ResolveDependencies();

        if (currentMarketAction == null)
        {
            Debug.LogWarning("[HouseMarketUI] Initialize called without a valid market action.");
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "House Market", "The house market is not available right now.");
            return;
        }

        Debug.Log("[HouseMarketUI] Opening house market.");
        OpenPopup();
        ShowListPanel();
        PopulateOffers(currentMarketAction.GetPurchaseOffers());
        SetListFeedback("Select a house to preview and purchase.");
        UpdateCoinsDisplay();

        if (gameManager != null)
        {
            gameManager.FixCamera();
            gameManager.LockPlayer();
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void CloseUI()
    {
        StopPreview();

        if (gameManager != null)
        {
            gameManager.UnlockCamera();
            gameManager.UnlockPlayer();
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        ClosePopup();
    }

    // ── Panel Switching ─────────────────────────────────────────────────

    private void ShowListPanel()
    {
        if (listPanel != null)
            listPanel.style.display = DisplayStyle.Flex;
        if (previewPanel != null)
            previewPanel.style.display = DisplayStyle.None;

        HidePreviewFeedback();
        StopPreview();
    }

    private void ShowPreviewPanel(HousePurchaseOffer offer)
    {
        // Hide the list window, show the minimal preview HUD
        if (listPanel != null)
            listPanel.style.display = DisplayStyle.None;
        if (previewPanel != null)
            previewPanel.style.display = DisplayStyle.Flex;

        selectedHouseId = offer.houseId;

        if (detailHouseName != null)
            detailHouseName.text = offer.displayName;

        RefreshActionButton(offer);

        HidePreviewFeedback();

        // Start camera preview
        if (offer.houseTransform != null)
            StartPreview(offer.houseTransform);
    }

    private void RefreshActionButton(HousePurchaseOffer offer)
    {
        bool owned = HouseMarketAction.OwnsHouse(offer.houseId);
        int sellPrice = currentMarketAction != null ? currentMarketAction.GetSellPrice(offer.price) : 0;
        bool canSell = owned && HouseMarketAction.OwnedHouseCount() > 1;

        if (detailHousePrice != null)
            detailHousePrice.text = owned ? $"SELL VALUE: {sellPrice} COINS" : $"{offer.price} COINS";

        if (detailHouseStatus != null)
        {
            detailHouseStatus.text = owned ? "OWNED" : "AVAILABLE";
            detailHouseStatus.EnableInClassList("status-owned", owned);
            detailHouseStatus.EnableInClassList("status-available", !owned);
        }

        if (detailBuyButton != null)
        {
            detailBuyButton.EnableInClassList("preview-sell-btn", owned);
            detailBuyButton.EnableInClassList("preview-buy-btn", !owned);

            if (!owned)
            {
                detailBuyButton.SetEnabled(true);
                detailBuyButton.text = $"BUY FOR {offer.price} COINS";
            }
            else if (canSell)
            {
                detailBuyButton.SetEnabled(true);
                detailBuyButton.text = $"SELL FOR {sellPrice} COINS";
            }
            else
            {
                detailBuyButton.SetEnabled(false);
                detailBuyButton.text = "ONLY HOUSE - CANNOT SELL";
            }
        }
    }

    // ── Offer Population ────────────────────────────────────────────────

    private void PopulateOffers(HousePurchaseOffer[] offers)
    {
        currentOffers = offers;

        if (houseListContainer == null)
            return;

        houseListContainer.Clear();

        if (offers == null || offers.Length == 0)
        {
            SetListFeedback("No houses are available for sale.");
            return;
        }

        for (int i = 0; i < offers.Length; i++)
        {
            HousePurchaseOffer offer = offers[i];
            Button card = CreateHouseCard(offer);
            houseListContainer.Add(card);
        }
    }

    private Button CreateHouseCard(HousePurchaseOffer offer)
    {
        Button card = new Button();
        card.AddToClassList("house-card");

        bool owned = HouseMarketAction.OwnsHouse(offer.houseId);
        card.EnableInClassList("house-card-owned", owned);

        Label titleLabel = new Label(offer.displayName);
        titleLabel.AddToClassList("house-card-title");
        card.Add(titleLabel);

        Label priceLabel = new Label($"{offer.price} COINS");
        priceLabel.AddToClassList("house-card-price");
        card.Add(priceLabel);

        Label statusLabel = new Label(owned ? "Owned" : "Available");
        statusLabel.AddToClassList("house-card-status");
        statusLabel.EnableInClassList("status-owned", owned);
        statusLabel.EnableInClassList("status-available", !owned);
        card.Add(statusLabel);

        Label viewHint = new Label(owned ? "Click to Sell" : "Click to Preview");
        viewHint.AddToClassList("house-card-hint");
        card.Add(viewHint);

        string capturedId = offer.houseId;
        card.clicked += () => OnHouseCardClicked(capturedId);

        return card;
    }

    // ── Card Click ──────────────────────────────────────────────────────

    private void OnHouseCardClicked(string houseId)
    {
        PlaySound(clickSound);

        HousePurchaseOffer offer = FindOffer(houseId);
        if (string.IsNullOrEmpty(offer.houseId))
            return;

        ShowPreviewPanel(offer);
    }

    // ── Buy ─────────────────────────────────────────────────────────────

    private void OnBuyClicked()
    {
        PlaySound(clickSound);

        if (currentMarketAction == null || string.IsNullOrEmpty(selectedHouseId))
            return;

        bool owned = HouseMarketAction.OwnsHouse(selectedHouseId);
        string feedback;
        bool success = owned
            ? currentMarketAction.TrySell(selectedHouseId, out feedback)
            : currentMarketAction.TryPurchase(selectedHouseId, out feedback);

        if (success)
        {
            PlaySound(successSound);
            ShowPreviewFeedback(feedback, true);
            UpdateCoinsDisplay();

            HousePurchaseOffer offer = FindOffer(selectedHouseId);
            if (!string.IsNullOrEmpty(offer.houseId))
                RefreshActionButton(offer);

            // Refresh the list so card state is current when user goes back.
            PopulateOffers(currentMarketAction.GetPurchaseOffers());
            return;
        }

        ShowPreviewFeedback(feedback, false);
    }

    // ── Back from Preview ───────────────────────────────────────────────

    private void OnBackFromPreview()
    {
        PlaySound(clickSound);
        ShowListPanel();
    }

    // ── Camera Preview ──────────────────────────────────────────────────

    private void StartPreview(Transform houseTransform)
    {
        StopPreview();

        if (houseTransform == null)
            return;

        Renderer[] renderers = houseTransform.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        Vector3 houseCenter = bounds.center;
        float houseSize = bounds.extents.magnitude;
        float actualDistance = Mathf.Max(cameraDistance, houseSize * 1.5f);

        Vector3 viewDirection = houseTransform.forward;
        if (viewDirection.sqrMagnitude < 0.01f)
            viewDirection = Vector3.forward;

        Vector3 cameraPosition = houseCenter + viewDirection * actualDistance + Vector3.up * cameraHeightOffset;
        Quaternion cameraRotation = Quaternion.LookRotation(houseCenter - cameraPosition, Vector3.up);

        EnsurePreviewVCam();

        if (Camera.main != null && !isPreviewing)
        {
            previewVCam.transform.position = Camera.main.transform.position;
            previewVCam.transform.rotation = Camera.main.transform.rotation;
        }

        previewVCam.Priority = 15;
        isPreviewing = true;

        cameraCoroutine = StartCoroutine(SmoothMoveCamera(cameraPosition, cameraRotation));
    }

    private void StopPreview()
    {
        if (cameraCoroutine != null)
        {
            StopCoroutine(cameraCoroutine);
            cameraCoroutine = null;
        }

        if (previewVCam != null)
        {
            previewVCam.Priority = 0;
            previewVCam.gameObject.SetActive(false);
        }

        isPreviewing = false;
    }

    private void EnsurePreviewVCam()
    {
        if (previewVCam != null)
        {
            previewVCam.gameObject.SetActive(true);
            return;
        }

        GameObject vcamObj = new GameObject("HousePreview_VCam");
        previewVCam = vcamObj.AddComponent<CinemachineVirtualCamera>();
        previewVCam.m_Lens.FieldOfView = 60f;
        previewVCam.m_Lens.NearClipPlane = 0.1f;
        previewVCam.m_Lens.FarClipPlane = 500f;
    }

    private IEnumerator SmoothMoveCamera(Vector3 targetPosition, Quaternion targetRotation)
    {
        if (previewVCam == null)
            yield break;

        Transform camTransform = previewVCam.transform;
        float duration = 1f / Mathf.Max(0.1f, cameraTransitionSpeed);
        float elapsed = 0f;

        Vector3 startPos = camTransform.position;
        Quaternion startRot = camTransform.rotation;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);

            camTransform.position = Vector3.Lerp(startPos, targetPosition, t);
            camTransform.rotation = Quaternion.Slerp(startRot, targetRotation, t);

            yield return null;
        }

        camTransform.position = targetPosition;
        camTransform.rotation = targetRotation;
        cameraCoroutine = null;
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private void ResolveDependencies()
    {
        if (gameManager == null)
            gameManager = GameManager.Instance ?? FindFirstObjectByType<GameManager>(FindObjectsInactive.Include);

        if (playerInventory == null)
        {
            if (gameManager != null && gameManager.playerInventory != null)
                playerInventory = gameManager.playerInventory;
            else
                playerInventory = FindFirstObjectByType<PlayerInventory>(FindObjectsInactive.Include);
        }
    }

    private void UpdateCoinsDisplay()
    {
        if (coinsLabel != null && playerInventory != null)
            coinsLabel.text = $"{playerInventory.coins}";
    }

    private HousePurchaseOffer FindOffer(string houseId)
    {
        if (currentOffers == null)
            return default;

        for (int i = 0; i < currentOffers.Length; i++)
        {
            if (currentOffers[i].houseId == houseId)
                return currentOffers[i];
        }

        return default;
    }

    private void SetListFeedback(string message)
    {
        if (feedbackLabel != null)
            feedbackLabel.text = message;
    }

    private void ShowPreviewFeedback(string message, bool isSuccess)
    {
        if (detailFeedbackLabel == null || previewFeedbackCard == null)
            return;

        detailFeedbackLabel.text = message;
        detailFeedbackLabel.style.color = new StyleColor(isSuccess
            ? new Color(0.15f, 0.85f, 0.45f)
            : new Color(0.95f, 0.35f, 0.3f));

        previewFeedbackCard.style.display = DisplayStyle.Flex;

        // Auto-hide after a few seconds
        if (feedbackFadeCoroutine != null)
            StopCoroutine(feedbackFadeCoroutine);
        feedbackFadeCoroutine = StartCoroutine(AutoHidePreviewFeedback());
    }

    private void HidePreviewFeedback()
    {
        if (feedbackFadeCoroutine != null)
        {
            StopCoroutine(feedbackFadeCoroutine);
            feedbackFadeCoroutine = null;
        }

        if (previewFeedbackCard != null)
            previewFeedbackCard.style.display = DisplayStyle.None;
    }

    private IEnumerator AutoHidePreviewFeedback()
    {
        yield return new WaitForSeconds(3f);
        if (previewFeedbackCard != null)
            previewFeedbackCard.style.display = DisplayStyle.None;
        feedbackFadeCoroutine = null;
    }

    private void PlaySound(AudioClip clip)
    {
        if (clip != null && audioSource != null)
            audioSource.PlayOneShot(clip);
    }

    private void OnDestroy()
    {
        if (previewVCam != null)
            Destroy(previewVCam.gameObject);
    }
}
