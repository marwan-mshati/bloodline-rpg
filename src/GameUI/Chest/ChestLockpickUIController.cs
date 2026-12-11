using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace C__Classes.Activites
{
    public class ChestLockpickUIController : UIControllerBase
    {
        public static ChestLockpickUIController Instance { get; private set; }

        private const string UssResourcePath = "GameUI/Chest/ChestLockpickUI";
        private const int OpenSortingOrder = UILayer.Modal;
        private const int ToastSortingOrder = UILayer.Modal;
        private const int ClosedSortingOrder = UILayer.Hidden;

        [Header("Dependencies")]
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private GameManager gameManager;

        [Header("Lockpick Tuning")]
        [SerializeField] private int tumblerCount = 4;
        [SerializeField] private float pickRotateSpeed = 135f;
        [SerializeField] private float pickAngleLimit = 85f;
        [SerializeField] private float sweetSpotHalfWidth = 24f;
        [SerializeField] private float sweetSpotShrinkPerStage = 0.16f;
        [SerializeField] private float minimumSweetSpotHalfWidth = 11f;
        [SerializeField] private float minimumStageAngleSeparation = 18f;
        [SerializeField] private float torqueTurnSpeed = 240f;
        [SerializeField] private float torqueRelaxSpeed = 320f;
        [SerializeField] private float maxTorqueAngle = 82f;
        [SerializeField] private float failedTorqueAngle = 12f;
        [SerializeField] private float unlockSpeed = 0.9f;
        [SerializeField] private float durabilityDrainPerSecond = 0.33f;

        [Header("Toast Timing")]
        [SerializeField] private float toastDuration = 2.35f;

        public bool IsRunning { get; private set; }
        public bool HasSucceeded { get; private set; }

        private VisualElement root;
        private VisualElement lockpickOverlay;
        private VisualElement toastLayer;
        private VisualElement lockpickWindow;
        private VisualElement lockDial;
        private VisualElement pickPivot;
        private VisualElement torquePivot;
        private VisualElement sweetSpotPivot;
        private VisualElement sweetSpotMarker;
        private VisualElement pickNeedle;
        private VisualElement torqueNeedle;
        private VisualElement lockCenter;
        private VisualElement unlockFill;
        private VisualElement durabilityFill;
        private Label titleLabel;
        private Label stageLabel;
        private Label stateLabel;
        private Label controlsLabel;

        private Action<bool, string> onFinishedCallback;

        private float targetAngle;
        private float pickAngle;
        private float torqueAngle;
        private float unlockProgress;
        private float currentStageProgress;
        private float durability;
        private ChestDifficulty activeDifficulty = ChestDifficulty.Normal;
        private int activeTumblerCount;
        private float activeSweetSpotHalfWidth;
        private float activeMinimumSweetSpotHalfWidth;
        private float activeSweetSpotShrinkPerStage;
        private float activeDurabilityDrainIncreasePerStage;
        private float activeProgressRegressionPerSecond;
        private float activePickRotateSpeed;
        private float activeUnlockSpeed;
        private float activeAngleDriftAmplitude;
        private float activeAngleDriftSpeed;
        private int currentTumblerIndex;
        private int lastScreenWidth = -1;
        private int lastScreenHeight = -1;
        private float stageAngleDriftPhase;

        private bool ignorePrimaryUntilRelease;
        private bool isClosing;

        protected override UIDocument GetDocument()
        {
            if (uiDocument == null)
                uiDocument = GetComponent<UIDocument>();

            return uiDocument;
        }

        public static ChestLockpickUIController EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindObjectOfType<ChestLockpickUIController>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            if (uiDocument == null)
                uiDocument = GetComponent<UIDocument>();

            ApplySortingOrder(ClosedSortingOrder);

            if (gameManager == null)
                gameManager = FindObjectOfType<GameManager>();
        }

        private void Start()
        {
            ApplySortingOrder(ClosedSortingOrder);
            gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            InitializeUI();
            SetOverlayVisible(false);
        }

        public void StartLockpicking(Action<bool, string> callback)
        {
            gameObject.SetActive(true);
            InitializeUI();

            onFinishedCallback = callback;
            IsRunning = true;
            HasSucceeded = false;
            isClosing = false;

            if (activeTumblerCount <= 0)
                ConfigureDifficulty(activeDifficulty);

            activeTumblerCount = Mathf.Max(1, activeTumblerCount);
            currentTumblerIndex = 0;
            currentStageProgress = 0f;
            targetAngle = GenerateStageTargetAngle(float.NaN);
            stageAngleDriftPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            pickAngle = 0f;
            torqueAngle = 0f;
            unlockProgress = 0f;
            durability = 1f;
            ignorePrimaryUntilRelease = GameInput.GetButton(GameInput.PrimaryAction);

            UpdateStageLabel();
            SetIdleInstruction();

            ApplyResponsiveLayout();
            UpdateVisuals();
            SetOverlayVisible(true);

            if (gameManager == null)
                gameManager = FindObjectOfType<GameManager>();

            if (gameManager != null)
            {
                gameManager.FixCamera();
                gameManager.LockPlayer();
            }
        }

        public void ForceFail(string reason)
        {
            if (!IsRunning || isClosing)
                return;

            EndLockpick(false, reason);
        }

        public void ShowLootToast(ItemSO item, int quantity)
        {
            string itemName = item != null ? item.itemName : "Unknown Item";
            ShowToast(item != null ? item.icon : null, "Stolen", $"{itemName} x{Mathf.Max(1, quantity)}", null);
        }

        public void ShowItemReceivedToast(ItemSO item, int quantity, string titleText = "Added to Inventory")
        {
            if (item == null || quantity <= 0)
                return;

            string safeTitle = string.IsNullOrWhiteSpace(titleText) ? "Added to Inventory" : titleText;
            ShowToast(item.icon, safeTitle, $"{item.itemName} x{Mathf.Max(1, quantity)}", null);
        }

        public void ShowItemRemovedToast(ItemSO item, int quantity, string titleText = "Removed")
        {
            if (item == null || quantity <= 0)
                return;

            string safeTitle = string.IsNullOrWhiteSpace(titleText) ? "Removed" : titleText;
            ShowToast(item.icon, safeTitle, $"{item.itemName} x{Mathf.Max(1, quantity)}", null);
        }

        public void ShowStealToast(StealableEntry stolen)
        {
            if (stolen == null)
                return;

            if (stolen.IsCoins)
            {
                ShowToast(null, "Coins Stolen", $"{Mathf.Max(1, stolen.coins)} Coins", "$");
                return;
            }

            string itemName = stolen.item != null ? stolen.item.itemName : stolen.DisplayName;
            ShowToast(stolen.item != null ? stolen.item.icon : null, "Stolen", $"{itemName} x1", null);
        }

        public void ShowSystemToast(string titleText, string detailText, string fallbackGlyph = "!")
        {
            if (string.IsNullOrWhiteSpace(titleText) || string.IsNullOrWhiteSpace(detailText))
                return;

            ShowToast(null, titleText, detailText, fallbackGlyph);
        }

        private void ShowToast(Sprite iconSprite, string titleText, string detailText, string fallbackGlyph)
        {
            EnsureInstance();
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);

            InitializeUI();
            ApplyResponsiveLayout();

            if (toastLayer == null)
                return;

            VisualElement toast = new VisualElement();
            toast.AddToClassList("loot-toast");

            VisualElement iconFrame = new VisualElement();
            iconFrame.AddToClassList("loot-toast-icon-frame");

            float screenWidth = Mathf.Max(1f, Screen.width);
            float screenHeight = Mathf.Max(1f, Screen.height);
            float shorterSide = Mathf.Min(screenWidth, screenHeight);
            float iconFrameSize = Mathf.Clamp(shorterSide * 0.065f, 46f, 56f);
            float iconSize = Mathf.Clamp(iconFrameSize * 0.8f, 36f, 44f);
            float toastMinHeight = Mathf.Clamp(shorterSide * 0.1f, 66f, 82f);
            float toastPaddingHorizontal = Mathf.Clamp(screenWidth * 0.0075f, 10f, 14f);
            float toastPaddingVertical = Mathf.Clamp(screenHeight * 0.012f, 9f, 12f);
            float toastBorderWidth = Mathf.Clamp(shorterSide * 0.0038f, 2f, 3f);

            toast.style.minHeight = toastMinHeight;
            toast.style.paddingLeft = toastPaddingHorizontal;
            toast.style.paddingRight = toastPaddingHorizontal;
            toast.style.paddingTop = toastPaddingVertical;
            toast.style.paddingBottom = toastPaddingVertical;
            toast.style.borderBottomWidth = toastBorderWidth;
            toast.style.borderTopWidth = toastBorderWidth;
            toast.style.borderLeftWidth = toastBorderWidth;
            toast.style.borderRightWidth = toastBorderWidth;

            iconFrame.style.width = iconFrameSize;
            iconFrame.style.height = iconFrameSize;
            iconFrame.style.minWidth = iconFrameSize;
            iconFrame.style.minHeight = iconFrameSize;
            iconFrame.style.marginRight = Mathf.Clamp(screenWidth * 0.0065f, 10f, 12f);

            if (iconSprite != null)
            {
                VisualElement icon = new VisualElement();
                icon.AddToClassList("loot-toast-icon");
                icon.style.width = iconSize;
                icon.style.height = iconSize;
                icon.style.backgroundImage = new StyleBackground(iconSprite);
                iconFrame.Add(icon);
            }
            else if (!string.IsNullOrEmpty(fallbackGlyph))
            {
                Label glyph = new Label(fallbackGlyph);
                glyph.AddToClassList("loot-toast-glyph");
                glyph.style.fontSize = Mathf.Clamp(iconFrameSize * 0.54f, 24f, 30f);
                iconFrame.Add(glyph);
            }

            VisualElement textColumn = new VisualElement();
            textColumn.AddToClassList("loot-toast-text");
            textColumn.style.flexShrink = 1;
            textColumn.style.minWidth = 0;

            Label title = new Label(titleText);
            title.AddToClassList("loot-toast-title");
            title.style.whiteSpace = WhiteSpace.Normal;
            title.style.flexShrink = 1;
            title.style.fontSize = Mathf.Clamp(screenWidth * 0.0095f, 12f, 14f);

            Label detail = new Label(detailText);
            detail.AddToClassList("loot-toast-detail");
            detail.style.whiteSpace = WhiteSpace.Normal;
            detail.style.flexShrink = 1;
            detail.style.fontSize = Mathf.Clamp(screenWidth * 0.0115f, 14f, 18f);
            detail.style.marginTop = Mathf.Clamp(screenHeight * 0.003f, 2f, 4f);

            textColumn.Add(title);
            textColumn.Add(detail);

            toast.Add(iconFrame);
            toast.Add(textColumn);

            toastLayer.Add(toast);
            RefreshDocumentVisibility();

            StartCoroutine(RemoveToastAfterDelay(toast, toastDuration));
        }

        /// <summary>
        /// Displays a large center-screen banner for important one-shot notifications
        /// (e.g. house confiscation). Independent of the corner toast layer.
        /// </summary>
        public void ShowBigBanner(string titleText, string detailText, float durationSeconds = 4.5f)
        {
            if (string.IsNullOrWhiteSpace(titleText)) return;

            EnsureInstance();
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            InitializeUI();
            if (root == null) return;

            float screenWidth = Mathf.Max(1f, Screen.width);
            float screenHeight = Mathf.Max(1f, Screen.height);

            VisualElement banner = new VisualElement();
            banner.style.position = Position.Absolute;
            banner.style.left = 0;
            banner.style.right = 0;
            banner.style.top = Mathf.Clamp(screenHeight * 0.12f, 80f, 180f);
            banner.style.alignItems = Align.Center;
            banner.style.justifyContent = Justify.Center;
            banner.pickingMode = PickingMode.Ignore;

            VisualElement card = new VisualElement();
            card.style.flexDirection = FlexDirection.Column;
            card.style.alignItems = Align.Center;
            card.style.justifyContent = Justify.Center;
            card.style.paddingLeft = Mathf.Clamp(screenWidth * 0.04f, 40f, 90f);
            card.style.paddingRight = Mathf.Clamp(screenWidth * 0.04f, 40f, 90f);
            card.style.paddingTop = Mathf.Clamp(screenHeight * 0.025f, 18f, 32f);
            card.style.paddingBottom = Mathf.Clamp(screenHeight * 0.025f, 18f, 32f);
            card.style.backgroundColor = new StyleColor(new Color(0.18f, 0.07f, 0.07f, 0.96f));
            card.style.borderTopWidth = 4;
            card.style.borderBottomWidth = 4;
            card.style.borderLeftWidth = 4;
            card.style.borderRightWidth = 4;
            Color borderColor = new Color(0.83f, 0.27f, 0.18f, 1f);
            card.style.borderTopColor = borderColor;
            card.style.borderBottomColor = borderColor;
            card.style.borderLeftColor = borderColor;
            card.style.borderRightColor = borderColor;
            card.style.borderTopLeftRadius = 8;
            card.style.borderTopRightRadius = 8;
            card.style.borderBottomLeftRadius = 8;
            card.style.borderBottomRightRadius = 8;

            Label title = new Label(titleText);
            title.style.color = new StyleColor(new Color(1f, 0.85f, 0.35f));
            title.style.fontSize = Mathf.Clamp(screenWidth * 0.035f, 32f, 56f);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.letterSpacing = 4;
            title.style.marginBottom = Mathf.Clamp(screenHeight * 0.012f, 8f, 14f);
            card.Add(title);

            if (!string.IsNullOrWhiteSpace(detailText))
            {
                Label detail = new Label(detailText);
                detail.style.color = new StyleColor(new Color(0.96f, 0.92f, 0.85f));
                detail.style.fontSize = Mathf.Clamp(screenWidth * 0.016f, 16f, 24f);
                detail.style.unityTextAlign = TextAnchor.MiddleCenter;
                detail.style.whiteSpace = WhiteSpace.Normal;
                card.Add(detail);
            }

            banner.Add(card);
            root.Add(banner);
            RefreshDocumentVisibility();

            StartCoroutine(RemoveBannerAfterDelay(banner, durationSeconds));
        }

        private IEnumerator RemoveBannerAfterDelay(VisualElement banner, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (banner != null) banner.RemoveFromHierarchy();
            RefreshDocumentVisibility();
            DeactivateIfIdle();
        }

        public void ConfigureDifficulty(ChestDifficulty difficulty)
        {
            activeDifficulty = difficulty;

            switch (difficulty)
            {
                case ChestDifficulty.Common:
                    activeTumblerCount = 3;
                    activeSweetSpotHalfWidth = 20f;
                    activeMinimumSweetSpotHalfWidth = 14f;
                    activeSweetSpotShrinkPerStage = 0.16f;
                    activeDurabilityDrainIncreasePerStage = 0.28f;
                    activeProgressRegressionPerSecond = 0.05f;
                    activePickRotateSpeed = pickRotateSpeed;
                    activeAngleDriftAmplitude = 0f;
                    activeAngleDriftSpeed = 0f;
                    break;

                case ChestDifficulty.Hard:
                    activeTumblerCount = 5;
                    activeSweetSpotHalfWidth = 13f;
                    activeMinimumSweetSpotHalfWidth = 5f;
                    activeSweetSpotShrinkPerStage = 0.22f;
                    activeDurabilityDrainIncreasePerStage = 0.68f;
                    activeProgressRegressionPerSecond = 0.18f;
                    activePickRotateSpeed = 118f;
                    activeAngleDriftAmplitude = 2.1f;
                    activeAngleDriftSpeed = 0.95f;
                    break;

                default:
                    activeTumblerCount = tumblerCount;
                    activeSweetSpotHalfWidth = 17f;
                    activeMinimumSweetSpotHalfWidth = minimumSweetSpotHalfWidth;
                    activeSweetSpotShrinkPerStage = 0.2f;
                    activeDurabilityDrainIncreasePerStage = 0.42f;
                    activeProgressRegressionPerSecond = 0.1f;
                    activePickRotateSpeed = pickRotateSpeed;
                    activeAngleDriftAmplitude = 0f;
                    activeAngleDriftSpeed = 0f;
                    break;
            }

            float sweetSpotBonus = StealingProgression.GetChestSweetSpotBonusDegrees();
            activeSweetSpotHalfWidth += sweetSpotBonus;
            activeMinimumSweetSpotHalfWidth = Mathf.Min(
                activeSweetSpotHalfWidth - 1f,
                activeMinimumSweetSpotHalfWidth + (sweetSpotBonus * 0.6f));
            activeUnlockSpeed = unlockSpeed * StealingProgression.GetChestUnlockSpeedMultiplier();
            activeDurabilityDrainIncreasePerStage *= StealingProgression.GetChestDurabilityDrainMultiplier();
            activeProgressRegressionPerSecond *= StealingProgression.GetChestRegressionMultiplier();
        }

        private void Update()
        {
            RefreshLayoutIfScreenChanged();

            if (!IsRunning || isClosing)
                return;

            if (GameInput.GetButtonDown(GameInput.Cancel))
            {
                EndLockpick(false, "Cancelled");
                return;
            }

            float rotateInput = 0f;
            if (GameInput.GetButton(GameInput.MoveLeft))
                rotateInput -= 1f;
            if (GameInput.GetButton(GameInput.MoveRight))
                rotateInput += 1f;

            float effectiveRotateSpeed = activePickRotateSpeed > 0f ? activePickRotateSpeed : pickRotateSpeed;
            pickAngle = Mathf.Clamp(
                pickAngle + rotateInput * effectiveRotateSpeed * Time.deltaTime,
                -pickAngleLimit,
                pickAngleLimit);

            bool isPrimaryHeld = GameInput.GetButton(GameInput.PrimaryAction);
            if (ignorePrimaryUntilRelease)
            {
                if (!isPrimaryHeld)
                    ignorePrimaryUntilRelease = false;

                isPrimaryHeld = false;
            }

            float currentTargetAngle = GetCurrentTargetAngle();
            float currentSweetSpotHalfWidth = GetCurrentSweetSpotHalfWidth();
            float angleDifference = Mathf.Abs(currentTargetAngle - pickAngle);
            float alignment = 1f - Mathf.Clamp01(angleDifference / currentSweetSpotHalfWidth);

            if (isPrimaryHeld)
            {
                if (alignment > 0f)
                {
                    float allowedTorque = Mathf.Lerp(failedTorqueAngle, maxTorqueAngle, alignment);
                    torqueAngle = Mathf.MoveTowards(torqueAngle, allowedTorque, torqueTurnSpeed * Time.deltaTime);
                    currentStageProgress += activeUnlockSpeed * Mathf.Lerp(0.4f, 1f, alignment) * Time.deltaTime;
                    unlockProgress = (currentTumblerIndex + Mathf.Clamp01(currentStageProgress)) / activeTumblerCount;

                    if (stateLabel != null)
                        stateLabel.text = alignment > 0.68f
                            ? $"Good angle. Set tumbler {currentTumblerIndex + 1}."
                            : $"Close. Fine tune tumbler {currentTumblerIndex + 1}.";

                    if (currentStageProgress >= 1f)
                    {
                        CompleteCurrentTumbler();
                        return;
                    }
                }
                else
                {
                    torqueAngle = Mathf.MoveTowards(torqueAngle, failedTorqueAngle, torqueTurnSpeed * Time.deltaTime);
                    float stageDrain = 1f + (currentTumblerIndex * activeDurabilityDrainIncreasePerStage);
                    if (activeDifficulty == ChestDifficulty.Hard && currentTumblerIndex >= 3)
                        stageDrain += 0.4f * (currentTumblerIndex - 2);

                    durability -= durabilityDrainPerSecond * stageDrain * Time.deltaTime;

                    if (currentTumblerIndex >= 2)
                    {
                        float regressionScale = 1f + ((currentTumblerIndex - 1) * 0.45f);
                        if (activeDifficulty == ChestDifficulty.Hard && currentTumblerIndex >= 3)
                            regressionScale += 0.2f * (currentTumblerIndex - 2);

                        currentStageProgress = Mathf.Max(
                            0f,
                            currentStageProgress - (activeProgressRegressionPerSecond * regressionScale * Time.deltaTime));
                    }

                    if (stateLabel != null)
                        stateLabel.text = "The pick is straining. Adjust the angle.";
                }
            }
            else
            {
                torqueAngle = Mathf.MoveTowards(torqueAngle, 0f, torqueRelaxSpeed * Time.deltaTime);

                if (stateLabel != null && durability > 0f && unlockProgress < 1f)
                    SetIdleInstruction();
            }

            durability = Mathf.Clamp01(durability);
            unlockProgress = Mathf.Clamp01((currentTumblerIndex + Mathf.Clamp01(currentStageProgress)) / activeTumblerCount);
            UpdateVisuals();

            if (durability <= 0f)
            {
                EndLockpick(false, "Lockpick broke");
                return;
            }

            if (unlockProgress >= 1f)
                EndLockpick(true, "Unlocked");
        }

        private void EndLockpick(bool success, string reason)
        {
            if (isClosing)
                return;

            IsRunning = false;
            HasSucceeded = success;
            isClosing = true;

            if (stateLabel != null)
                stateLabel.text = success ? "Unlocked." : reason;

            StartCoroutine(CloseRoutine(success, reason));
        }

        private IEnumerator CloseRoutine(bool success, string reason)
        {
            yield return new WaitForSeconds(success ? 0.65f : 0.45f);

            SetOverlayVisible(false);

            if (gameManager == null)
                gameManager = FindObjectOfType<GameManager>();

            if (gameManager != null)
            {
                gameManager.UnlockCamera();
                gameManager.UnlockPlayer();
            }

            isClosing = false;
            onFinishedCallback?.Invoke(success, reason);
            DeactivateIfIdle();
        }

        private IEnumerator RemoveToastAfterDelay(VisualElement toast, float delay)
        {
            yield return new WaitForSeconds(delay);

            if (toast != null)
                toast.RemoveFromHierarchy();

            RefreshDocumentVisibility();
            DeactivateIfIdle();
        }

        private void InitializeUI()
        {
            if (!InitializeController())
                return;

            ApplySortingOrder(IsRunning ? OpenSortingOrder : ClosedSortingOrder);

            root = Root;
            if (root == null)
                return;

            if (root.styleSheets.count == 0)
            {
                StyleSheet styleSheet = Resources.Load<StyleSheet>(UssResourcePath);
                if (styleSheet != null)
                    root.styleSheets.Add(styleSheet);
            }

            lockpickOverlay = root.Q<VisualElement>("LockpickOverlay");
            toastLayer = root.Q<VisualElement>("ToastLayer");
            lockpickWindow = root.Q<VisualElement>("LockpickWindow");
            lockDial = root.Q<VisualElement>("LockDial");
            pickPivot = root.Q<VisualElement>("PickPivot");
            torquePivot = root.Q<VisualElement>("TorquePivot");
            sweetSpotPivot = root.Q<VisualElement>("SweetSpotPivot");
            sweetSpotMarker = root.Q<VisualElement>("SweetSpotMarker");
            pickNeedle = root.Q<VisualElement>("PickNeedle");
            torqueNeedle = root.Q<VisualElement>("TorqueNeedle");
            lockCenter = root.Q<VisualElement>(className: "lock-center");
            unlockFill = root.Q<VisualElement>("UnlockFill");
            durabilityFill = root.Q<VisualElement>("DurabilityFill");
            titleLabel = root.Q<Label>("TitleLabel");
            stageLabel = root.Q<Label>("StageLabel");
            stateLabel = root.Q<Label>("StateLabel");
            controlsLabel = root.Q<Label>("ControlsLabel");

            root.pickingMode = PickingMode.Ignore;
            ApplyResponsiveLayout();
        }

        private void UpdateVisuals()
        {
            SetRotation(sweetSpotPivot, GetCurrentTargetAngle());
            UpdateSweetSpotMarkerVisual();
            SetRotation(pickPivot, pickAngle);
            SetRotation(torquePivot, torqueAngle * 0.7f);

            if (unlockFill != null)
                unlockFill.style.width = Length.Percent(unlockProgress * 100f);

            if (durabilityFill != null)
                durabilityFill.style.width = Length.Percent(durability * 100f);
        }

        private void SetOverlayVisible(bool visible)
        {
            InitializeUI();
            if (lockpickOverlay == null)
                return;

            lockpickOverlay.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshDocumentVisibility();
        }

        private void RefreshDocumentVisibility()
        {
            if (uiDocument == null)
                return;

            bool overlayVisible = lockpickOverlay != null && lockpickOverlay.style.display != DisplayStyle.None;
            bool hasVisibleToasts = HasVisibleToasts();

            if (overlayVisible)
                ApplySortingOrder(OpenSortingOrder);
            else if (hasVisibleToasts)
                ApplySortingOrder(ToastSortingOrder);
            else
                ApplySortingOrder(ClosedSortingOrder);
        }

        private bool HasVisibleToasts()
        {
            return toastLayer != null && toastLayer.childCount > 0;
        }

        private void DeactivateIfIdle()
        {
            if (IsRunning || isClosing || HasVisibleToasts())
                return;

            ApplySortingOrder(ClosedSortingOrder);
            gameObject.SetActive(false);
        }

        private static void SetRotation(VisualElement element, float degrees)
        {
            if (element == null)
                return;

            element.style.rotate = new StyleRotate(new Rotate(new Angle(degrees, AngleUnit.Degree)));
        }

        private void CompleteCurrentTumbler()
        {
            int completedTumbler = currentTumblerIndex + 1;
            currentTumblerIndex++;

            if (currentTumblerIndex >= activeTumblerCount)
            {
                currentStageProgress = 1f;
                unlockProgress = 1f;
                UpdateVisuals();
                EndLockpick(true, "Unlocked");
                return;
            }

            currentStageProgress = 0f;
            unlockProgress = (float)currentTumblerIndex / activeTumblerCount;
            torqueAngle = 0f;
            targetAngle = GenerateStageTargetAngle(targetAngle);
            stageAngleDriftPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            ignorePrimaryUntilRelease = true;

            UpdateStageLabel();
            UpdateVisuals();

            if (stateLabel != null)
                stateLabel.text = $"Tumbler {completedTumbler} set. Find tumbler {currentTumblerIndex + 1}.";
        }

        private float GenerateStageTargetAngle(float previousAngle)
        {
            float minAngle = -pickAngleLimit + 8f;
            float maxAngle = pickAngleLimit - 8f;

            if (float.IsNaN(previousAngle))
                return UnityEngine.Random.Range(minAngle, maxAngle);

            for (int attempt = 0; attempt < 12; attempt++)
            {
                float candidate = UnityEngine.Random.Range(minAngle, maxAngle);
                if (Mathf.Abs(candidate - previousAngle) >= minimumStageAngleSeparation)
                    return candidate;
            }

            return Mathf.Clamp(-previousAngle, minAngle, maxAngle);
        }

        private float GetCurrentTargetAngle()
        {
            if (activeDifficulty != ChestDifficulty.Hard || activeAngleDriftAmplitude <= 0f)
                return targetAngle;

            float drift = Mathf.Sin((Time.unscaledTime * activeAngleDriftSpeed) + stageAngleDriftPhase) * activeAngleDriftAmplitude;
            return Mathf.Clamp(targetAngle + drift, -pickAngleLimit, pickAngleLimit);
        }

        private float GetCurrentSweetSpotHalfWidth()
        {
            float shrinkMultiplier = 1f - (currentTumblerIndex * activeSweetSpotShrinkPerStage);
            return Mathf.Max(activeMinimumSweetSpotHalfWidth, activeSweetSpotHalfWidth * shrinkMultiplier);
        }

        private void UpdateSweetSpotMarkerVisual()
        {
            if (sweetSpotMarker == null || lockDial == null)
                return;

            float dialSize = lockDial.resolvedStyle.width;
            if (dialSize <= 0f)
                dialSize = Mathf.Max(lockDial.resolvedStyle.height, 170f);

            float markerRadius = dialSize * 0.428f;
            float halfWidthRadians = GetCurrentSweetSpotHalfWidth() * Mathf.Deg2Rad;
            float markerWidth = 2f * markerRadius * Mathf.Sin(halfWidthRadians);
            markerWidth = Mathf.Clamp(markerWidth, 12f, dialSize * 0.42f);

            sweetSpotMarker.style.width = markerWidth;
            sweetSpotMarker.style.marginLeft = -markerWidth * 0.5f;
        }

        private void UpdateStageLabel()
        {
            if (stageLabel != null)
                stageLabel.text = $"{activeDifficulty} Chest  |  Tumbler {Mathf.Min(currentTumblerIndex + 1, activeTumblerCount)} / {activeTumblerCount}";
        }

        private void SetIdleInstruction()
        {
            if (stateLabel != null)
                stateLabel.text = $"Find the angle for tumbler {Mathf.Min(currentTumblerIndex + 1, activeTumblerCount)}, then hold {GameInput.GetDisplayName(GameInput.PrimaryAction)}.";
        }

        private void RefreshLayoutIfScreenChanged()
        {
            if (root == null)
                return;

            if (lastScreenWidth == Screen.width && lastScreenHeight == Screen.height)
                return;

            ApplyResponsiveLayout();
        }

        private void ApplyResponsiveLayout()
        {
            if (root == null)
                return;

            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;

            float screenWidth = Mathf.Max(1f, Screen.width);
            float screenHeight = Mathf.Max(1f, Screen.height);
            float shorterSide = Mathf.Min(screenWidth, screenHeight);

            float windowWidth = Mathf.Clamp(screenWidth * 0.44f, 340f, 580f);
            float dialSize = Mathf.Clamp(shorterSide * 0.28f, 170f, 250f);
            float horizontalPadding = Mathf.Clamp(screenWidth * 0.018f, 16f, 28f);
            float verticalPadding = Mathf.Clamp(screenHeight * 0.02f, 16f, 24f);
            float toastWidth = Mathf.Clamp(screenWidth * 0.26f, 250f, 430f);
            float toastOffset = Mathf.Clamp(screenWidth * 0.012f, 12f, 24f);
            float windowBorderWidth = Mathf.Clamp(shorterSide * 0.007f, 4f, 6f);
            float windowBorderRadius = Mathf.Clamp(shorterSide * 0.012f, 8f, 10f);
            float titlePaddingVertical = Mathf.Clamp(screenHeight * 0.012f, 10f, 12f);
            float titleBottomMargin = Mathf.Clamp(screenHeight * 0.016f, 12f, 16f);
            float stageBottomMargin = Mathf.Clamp(screenHeight * 0.01f, 8f, 10f);
            float stateBottomMargin = Mathf.Clamp(screenHeight * 0.018f, 14f, 18f);
            float meterBottomMargin = Mathf.Clamp(screenHeight * 0.018f, 14f, 18f);
            float meterBlockSpacing = Mathf.Clamp(screenHeight * 0.01f, 8f, 10f);
            float meterTrackHeight = Mathf.Clamp(shorterSide * 0.018f, 12f, 16f);
            float meterTrackBorderWidth = Mathf.Clamp(shorterSide * 0.003f, 1.5f, 2f);
            float meterLabelFont = Mathf.Clamp(screenWidth * 0.0105f, 11f, 13f);
            float stageLabelFont = Mathf.Clamp(screenWidth * 0.013f, 13f, 16f);
            float stateLabelFont = Mathf.Clamp(screenWidth * 0.012f, 13f, 16f);
            float controlsFont = Mathf.Clamp(screenWidth * 0.011f, 12f, 14f);
            float controlsTopMargin = Mathf.Clamp(screenHeight * 0.01f, 8f, 10f);
            float dialBorderWidth = Mathf.Clamp(dialSize * 0.048f, 8f, 12f);
            float markerTop = Mathf.Clamp(dialSize * 0.04f, 7f, 10f);
            float markerHeight = Mathf.Clamp(dialSize * 0.064f, 12f, 16f);
            float markerBorderWidth = Mathf.Clamp(dialSize * 0.008f, 1.5f, 2f);
            float pickNeedleTop = Mathf.Clamp(dialSize * 0.136f, 24f, 34f);
            float pickNeedleWidth = Mathf.Clamp(dialSize * 0.032f, 6f, 8f);
            float pickNeedleHeight = Mathf.Clamp(dialSize * 0.432f, 76f, 108f);
            float pickNeedleBorderWidth = Mathf.Clamp(dialSize * 0.008f, 1.5f, 2f);
            float torqueNeedleTop = Mathf.Clamp(dialSize * 0.304f, 52f, 76f);
            float torqueNeedleWidth = Mathf.Clamp(dialSize * 0.064f, 12f, 16f);
            float torqueNeedleHeight = Mathf.Clamp(dialSize * 0.384f, 68f, 96f);
            float torqueNeedleBorderWidth = Mathf.Clamp(dialSize * 0.008f, 1.5f, 2f);
            float centerSize = Mathf.Clamp(dialSize * 0.184f, 34f, 46f);
            float centerBorderWidth = Mathf.Clamp(dialSize * 0.016f, 3f, 4f);

            if (lockpickWindow != null)
            {
                lockpickWindow.style.width = windowWidth;
                lockpickWindow.style.paddingLeft = horizontalPadding;
                lockpickWindow.style.paddingRight = horizontalPadding;
                lockpickWindow.style.paddingTop = verticalPadding;
                lockpickWindow.style.paddingBottom = verticalPadding;
                lockpickWindow.style.borderBottomWidth = windowBorderWidth;
                lockpickWindow.style.borderTopWidth = windowBorderWidth;
                lockpickWindow.style.borderLeftWidth = windowBorderWidth;
                lockpickWindow.style.borderRightWidth = windowBorderWidth;
                lockpickWindow.style.borderTopLeftRadius = windowBorderRadius;
                lockpickWindow.style.borderTopRightRadius = windowBorderRadius;
                lockpickWindow.style.borderBottomLeftRadius = windowBorderRadius;
                lockpickWindow.style.borderBottomRightRadius = windowBorderRadius;
            }

            if (lockDial != null)
            {
                lockDial.style.width = dialSize;
                lockDial.style.height = dialSize;
                lockDial.style.borderBottomWidth = dialBorderWidth;
                lockDial.style.borderTopWidth = dialBorderWidth;
                lockDial.style.borderLeftWidth = dialBorderWidth;
                lockDial.style.borderRightWidth = dialBorderWidth;
            }

            if (toastLayer != null)
            {
                toastLayer.style.left = toastOffset;
                toastLayer.style.width = toastWidth;
            }

            if (titleLabel != null)
            {
                titleLabel.style.fontSize = Mathf.Clamp(screenWidth * 0.018f, 20f, 26f);
                titleLabel.style.paddingTop = titlePaddingVertical;
                titleLabel.style.paddingBottom = titlePaddingVertical;
                titleLabel.style.marginBottom = titleBottomMargin;
            }

            if (stageLabel != null)
            {
                stageLabel.style.fontSize = stageLabelFont;
                stageLabel.style.marginBottom = stageBottomMargin;
            }

            if (stateLabel != null)
            {
                stateLabel.style.fontSize = stateLabelFont;
                stateLabel.style.marginBottom = stateBottomMargin;
            }

            if (controlsLabel != null)
            {
                controlsLabel.style.fontSize = controlsFont;
                controlsLabel.style.marginTop = controlsTopMargin;
            }

            if (sweetSpotMarker != null)
            {
                sweetSpotMarker.style.top = markerTop;
                sweetSpotMarker.style.height = markerHeight;
                sweetSpotMarker.style.borderBottomWidth = markerBorderWidth;
                sweetSpotMarker.style.borderTopWidth = markerBorderWidth;
                sweetSpotMarker.style.borderLeftWidth = markerBorderWidth;
                sweetSpotMarker.style.borderRightWidth = markerBorderWidth;
            }

            if (pickNeedle != null)
            {
                pickNeedle.style.top = pickNeedleTop;
                pickNeedle.style.width = pickNeedleWidth;
                pickNeedle.style.height = pickNeedleHeight;
                pickNeedle.style.marginLeft = -pickNeedleWidth * 0.5f;
                pickNeedle.style.borderBottomWidth = pickNeedleBorderWidth;
                pickNeedle.style.borderTopWidth = pickNeedleBorderWidth;
                pickNeedle.style.borderLeftWidth = pickNeedleBorderWidth;
                pickNeedle.style.borderRightWidth = pickNeedleBorderWidth;
            }

            if (torqueNeedle != null)
            {
                torqueNeedle.style.top = torqueNeedleTop;
                torqueNeedle.style.width = torqueNeedleWidth;
                torqueNeedle.style.height = torqueNeedleHeight;
                torqueNeedle.style.marginLeft = -torqueNeedleWidth * 0.5f;
                torqueNeedle.style.borderBottomWidth = torqueNeedleBorderWidth;
                torqueNeedle.style.borderTopWidth = torqueNeedleBorderWidth;
                torqueNeedle.style.borderLeftWidth = torqueNeedleBorderWidth;
                torqueNeedle.style.borderRightWidth = torqueNeedleBorderWidth;
            }

            if (lockCenter != null)
            {
                lockCenter.style.width = centerSize;
                lockCenter.style.height = centerSize;
                lockCenter.style.marginLeft = -centerSize * 0.5f;
                lockCenter.style.marginTop = -centerSize * 0.5f;
                lockCenter.style.borderBottomWidth = centerBorderWidth;
                lockCenter.style.borderTopWidth = centerBorderWidth;
                lockCenter.style.borderLeftWidth = centerBorderWidth;
                lockCenter.style.borderRightWidth = centerBorderWidth;
            }

            foreach (VisualElement meterColumn in root.Query<VisualElement>(className: "meter-column").ToList())
                meterColumn.style.marginBottom = meterBottomMargin;

            foreach (VisualElement meterBlock in root.Query<VisualElement>(className: "meter-block").ToList())
                meterBlock.style.marginBottom = meterBlockSpacing;

            foreach (Label meterLabel in root.Query<Label>(className: "meter-label").ToList())
                meterLabel.style.fontSize = meterLabelFont;

            foreach (VisualElement meterTrack in root.Query<VisualElement>(className: "meter-track").ToList())
            {
                meterTrack.style.height = meterTrackHeight;
                meterTrack.style.borderBottomWidth = meterTrackBorderWidth;
                meterTrack.style.borderTopWidth = meterTrackBorderWidth;
                meterTrack.style.borderLeftWidth = meterTrackBorderWidth;
                meterTrack.style.borderRightWidth = meterTrackBorderWidth;
            }

            foreach (VisualElement toast in root.Query<VisualElement>(className: "loot-toast").ToList())
            {
                toast.style.minHeight = Mathf.Clamp(shorterSide * 0.1f, 66f, 82f);
                toast.style.paddingLeft = Mathf.Clamp(screenWidth * 0.0075f, 10f, 14f);
                toast.style.paddingRight = Mathf.Clamp(screenWidth * 0.0075f, 10f, 14f);
                toast.style.paddingTop = Mathf.Clamp(screenHeight * 0.012f, 9f, 12f);
                toast.style.paddingBottom = Mathf.Clamp(screenHeight * 0.012f, 9f, 12f);
            }

            foreach (VisualElement iconFrame in root.Query<VisualElement>(className: "loot-toast-icon-frame").ToList())
            {
                float iconFrameSize = Mathf.Clamp(shorterSide * 0.065f, 46f, 56f);
                iconFrame.style.width = iconFrameSize;
                iconFrame.style.height = iconFrameSize;
                iconFrame.style.minWidth = iconFrameSize;
                iconFrame.style.minHeight = iconFrameSize;
            }

            foreach (VisualElement icon in root.Query<VisualElement>(className: "loot-toast-icon").ToList())
            {
                float iconSize = Mathf.Clamp(shorterSide * 0.052f, 36f, 44f);
                icon.style.width = iconSize;
                icon.style.height = iconSize;
            }

            foreach (Label glyph in root.Query<Label>(className: "loot-toast-glyph").ToList())
                glyph.style.fontSize = Mathf.Clamp(shorterSide * 0.035f, 24f, 30f);

            foreach (Label toastTitle in root.Query<Label>(className: "loot-toast-title").ToList())
                toastTitle.style.fontSize = Mathf.Clamp(screenWidth * 0.0095f, 12f, 14f);

            foreach (Label toastDetail in root.Query<Label>(className: "loot-toast-detail").ToList())
                toastDetail.style.fontSize = Mathf.Clamp(screenWidth * 0.0115f, 14f, 18f);

            UpdateSweetSpotMarkerVisual();
        }
    }
}
