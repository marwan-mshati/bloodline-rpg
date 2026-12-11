using System.Collections.Generic;
using C__Classes.Activites;
using Code.Inventory.SO;
using UnityEngine;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

[RequireComponent(typeof(UIDocument))]
public class WorkerPurchaseUIController : UIPopupController
{
    [Header("UI Document")]
    [SerializeField] private UIDocument document;

    [Header("Runtime Dependencies")]
    [SerializeField] private GameManager gameManager;
    [SerializeField] private PlayerInventory playerInventory;

    [Header("Audio")]
    [SerializeField] private AudioClip clickSound;
    [SerializeField] private AudioClip successSound;

    private readonly Dictionary<WorkerType, WorkerPurchaseOffer> offerMap = new Dictionary<WorkerType, WorkerPurchaseOffer>();

    private HireWorkerAction currentHireAction;
    private AudioSource audioSource;
    private VisualElement root;
    private VisualElement screenContainer;
    private Label feedbackLabel;
    private Button closeButton;
    private Button farmerButton;
    private Button thiefButton;
    private Button blacksmithButton;
    private Button fisherButton;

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
        closeButton = root.Q<Button>("CloseBtn");
        farmerButton = root.Q<Button>("FarmerBtn");
        thiefButton = root.Q<Button>("ThiefBtn");
        blacksmithButton = root.Q<Button>("BlacksmithBtn");
        fisherButton = root.Q<Button>("FisherBtn");
    }

    protected override void BindUI()
    {
        if (closeButton != null)
            closeButton.clicked += CloseUI;

        if (farmerButton != null)
            farmerButton.clicked += () => OnWorkerCardClicked(WorkerType.Farmer);

        if (thiefButton != null)
            thiefButton.clicked += () => OnWorkerCardClicked(WorkerType.Thief);

        if (blacksmithButton != null)
            blacksmithButton.clicked += () => OnWorkerCardClicked(WorkerType.Blacksmith);

        if (fisherButton != null)
            fisherButton.clicked += () => OnWorkerCardClicked(WorkerType.Fisher);
    }

    public void Initialize(HireWorkerAction hireAction)
    {
        currentHireAction = hireAction;
        ResolveDependencies();

        if (currentHireAction == null)
        {
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast("Worker Market", "The worker market is not available right now.");
            SetFeedback("No hire action is available right now.", false);
            return;
        }

        OpenPopup();
        PopulateOffers(currentHireAction.GetPurchaseOffers());
        SetFeedback("Choose the worker you want to hire.", false);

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
        if (gameManager != null)
        {
            gameManager.UnlockCamera();
            gameManager.UnlockPlayer();
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        ClosePopup();
    }

    private void PopulateOffers(WorkerPurchaseOffer[] offers)
    {
        offerMap.Clear();
        if (offers == null)
            return;
        for (int i = 0; i < offers.Length; i++)
            offerMap[offers[i].workerType] = offers[i];

        ConfigureOfferButton(farmerButton, GetOffer(WorkerType.Farmer));
        ConfigureOfferButton(thiefButton, GetOffer(WorkerType.Thief));
        ConfigureOfferButton(blacksmithButton, GetOffer(WorkerType.Blacksmith));
        ConfigureOfferButton(fisherButton, GetOffer(WorkerType.Fisher));
    }

    private WorkerPurchaseOffer GetOffer(WorkerType type)
    {
        return offerMap.TryGetValue(type, out WorkerPurchaseOffer offer) ? offer : default;
    }

    private void ConfigureOfferButton(Button button, WorkerPurchaseOffer offer)
    {
        if (button == null)
            return;

        Label title = button.Q<Label>("OfferTitle");
        Label price = button.Q<Label>("OfferPrice");
        Label status = button.Q<Label>("OfferStatus");

        if (title != null)
            title.text = string.IsNullOrWhiteSpace(offer.displayName) ? offer.workerType.ToString() : offer.displayName;

        bool comingSoon = offer.comingSoon || offer.workerData == null;
        int hiredCount = HireWorkerAction.OwnsWorkerCount(offer.workerType);

        if (price != null)
        {
            price.text = comingSoon ? "COMING SOON" : $"Hire: {Mathf.Max(0, offer.hirePrice)}";
            price.EnableInClassList("muted-text", comingSoon);
        }

        if (status != null)
        {
            if (comingSoon)
                status.text = "Unavailable";
            else if (hiredCount > 0)
                status.text = $"Hired: {hiredCount}";
            else
                status.text = offer.workerType == WorkerType.Thief ? "Specialist" : "Available";
        }

        button.SetEnabled(!comingSoon);
        button.EnableInClassList("purchase-card-disabled", comingSoon);
        button.EnableInClassList("purchase-card-owned", hiredCount > 0 && !comingSoon);
    }

    private void OnWorkerCardClicked(WorkerType workerType)
    {
        PlaySound(clickSound);

        if (currentHireAction == null)
        {
            SetFeedback("The market is not ready right now.", false);
            return;
        }

        if (!offerMap.TryGetValue(workerType, out WorkerPurchaseOffer offer) || offer.comingSoon)
            return;

        bool success = currentHireAction.TryHire(workerType, out string feedback);
        if (success)
        {
            PlaySound(successSound);
            PopulateOffers(currentHireAction.GetPurchaseOffers());
            SetFeedback(feedback, true);
            CloseUI();
            return;
        }

        SetFeedback(feedback, false);
    }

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

    private void SetFeedback(string message, bool isSuccess)
    {
        if (feedbackLabel == null)
            return;
        feedbackLabel.text = message;
        feedbackLabel.style.color = new StyleColor(isSuccess
            ? new Color(0.15f, 0.68f, 0.37f)
            : new Color(0.75f, 0.24f, 0.17f));
    }

    private void PlaySound(AudioClip clip)
    {
        if (clip != null && audioSource != null)
            audioSource.PlayOneShot(clip);
    }
}
