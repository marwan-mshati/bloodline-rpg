using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class HorseInventoryUIController : UIPopupController
{
    [Header("UI Configuration")]
    public UIDocument uiDoc;
    public int slotCount = 20;

    [Header("Game Manager")]
    public GameObject GameManagerOBJ;
    private GameManager gameManager;

    [Header("Audio")]
    public AudioSource audioSource;
    public AudioClip openSound;
    public AudioClip closeSound;
    public AudioClip dragStartSound;
    public AudioClip dropSound;

    [Header("Runtime Data")]
    public List<ItemStack> horseItems;
    private PlayerInventory playerInventory;

    // UI elements
    private VisualElement root;
    private VisualElement horseGrid;
    private VisualElement playerGrid;
    private VisualElement ghostIcon;
    private VisualElement ghostIconImage;
    private Label titleLabel;
    private Label tooltipLabel;

    // Drag state
    private bool isDragging;
    private Vector2 dragStartPos;
    private VisualElement activeSlot;
    private ItemStack draggedStack;
    private int sourceIndex;
    private bool sourceIsHorse;

    public bool IsOpen => root != null && root.style.display == DisplayStyle.Flex;

    private class SlotData { public int index; public bool isHorse; public ItemStack stack; }

    protected override UIDocument GetDocument()
    {
        if (uiDoc == null) uiDoc = GetComponent<UIDocument>();
        return uiDoc;
    }

    protected override VisualElement PopupRoot => root;

    protected override void CacheUIReferences()
    {
        if (Root == null) return;

        root = Root.Q("HorseRoot");
        horseGrid = root?.Q("HorseGrid");
        playerGrid = root?.Q("PlayerGrid");
        titleLabel = root?.Q<Label>("HorseTitle");

        ghostIcon = root?.Q("DragGhost");
        if (ghostIcon != null)
        {
            ghostIconImage = ghostIcon.Q("GhostIcon");
            ghostIcon.style.display = DisplayStyle.None;
            ghostIcon.pickingMode = PickingMode.Ignore;
        }

        // Always (re)create the tooltip on the current root.
        // The previous instance may be orphaned if the panel was rebuilt
        // (this happens when the popup GameObject is disabled/re-enabled).
        if (Root != null)
        {
            tooltipLabel = new Label();
            tooltipLabel.AddToClassList("item-tooltip");
            tooltipLabel.pickingMode = PickingMode.Ignore;
            tooltipLabel.style.position = Position.Absolute;
            tooltipLabel.style.display = DisplayStyle.None;
            Root.Add(tooltipLabel);  // attach to the topmost panel root so layout is in panel coords
        }
    }

    protected override void BindUI()
    {
        var closeBtn = Root.Q<Button>("CloseBtn");
        if (closeBtn != null) closeBtn.clicked += CloseUI;
    }

    private void Awake()
    {
        horseItems = new List<ItemStack>();
        for (int i = 0; i < slotCount; i++) horseItems.Add(null);
    }

    private void Start()
    {
        if (GameManagerOBJ != null) gameManager = GameManagerOBJ.GetComponent<GameManager>();
        if (audioSource == null) audioSource = GetComponent<AudioSource>();

        InitializePopupClosedState();
    }

    private void OnEnable()
    {
        InitializePopupController();
    }

    public void OpenUI(PlayerInventory playerInv, string containerName)
    {
        OpenPopup();

        playerInventory = playerInv;
        if (titleLabel != null) titleLabel.text = containerName.ToUpper();

        if (gameManager != null) { gameManager.FixCamera(); gameManager.LockPlayer(); }

        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;

        if (audioSource != null && openSound != null) audioSource.PlayOneShot(openSound);

        RenderBothGrids();
    }

    public void CloseUI()
    {
        if (root == null || root.style.display == DisplayStyle.None) return;

        root.style.display = DisplayStyle.None;

        if (gameManager != null) { gameManager.UnlockCamera(); gameManager.UnlockPlayer(); }

        UnityEngine.Cursor.lockState = CursorLockMode.Locked;
        UnityEngine.Cursor.visible = false;

        if (audioSource != null && closeSound != null) audioSource.PlayOneShot(closeSound);

        ClosePopup();
    }

    private void RenderBothGrids()
    {
        RenderHorseGrid();
        RenderPlayerGrid();
    }

    private void RenderHorseGrid()
    {
        horseGrid.Clear();
        for (int i = 0; i < slotCount; i++)
        {
            ItemStack stack = (i < horseItems.Count) ? horseItems[i] : null;
            horseGrid.Add(CreateSlot(stack, i, true));
        }
    }

    private void RenderPlayerGrid()
    {
        playerGrid.Clear();
        if (playerInventory == null) return;

        for (int i = 0; i < playerInventory.inventory.slots.Length; i++)
        {
            ItemStack stack = playerInventory.inventory.slots[i];
            playerGrid.Add(CreateSlot(stack, i, false));
        }
    }

    private VisualElement CreateSlot(ItemStack stack, int index, bool isHorse)
    {
        var slot = new VisualElement();
        slot.AddToClassList("slot-base");
        if (isHorse) slot.style.backgroundColor = new StyleColor(new Color(0.78f, 0.72f, 0.62f));

        slot.userData = new SlotData { index = index, isHorse = isHorse, stack = stack };

        if (stack != null && stack.itemData != null)
        {
            var icon = new VisualElement();
            icon.AddToClassList("item-icon");
            icon.style.backgroundImage = new StyleBackground(stack.itemData.icon);
            icon.pickingMode = PickingMode.Ignore;
            slot.Add(icon);

            if (stack.currentStack > 1)
            {
                var count = new Label(stack.currentStack.ToString());
                count.AddToClassList("stack-count");
                count.pickingMode = PickingMode.Ignore;
                slot.Add(count);
            }

            slot.tooltip = !string.IsNullOrEmpty(stack.itemData.itemName)
                ? stack.itemData.itemName
                : stack.itemData.id;
        }

        slot.RegisterCallback<PointerDownEvent>(OnDragStart);
        slot.RegisterCallback<PointerMoveEvent>(OnDragMove);
        slot.RegisterCallback<PointerUpEvent>(OnDragEnd);
        slot.RegisterCallback<MouseEnterEvent>(OnSlotHoverEnter);
        slot.RegisterCallback<MouseLeaveEvent>(OnSlotHoverLeave);
        slot.RegisterCallback<MouseMoveEvent>(OnSlotHoverMove);
        slot.RegisterCallback<PointerOverEvent>(OnSlotPointerOver);

        return slot;
    }

    // ── Hover Tooltip ───────────────────────────────────────

    private void OnSlotPointerOver(PointerOverEvent evt)
    {
        // Fallback path — fires whenever the pointer is over the slot, including when
        // MouseEnter doesn't (e.g. pointer was already inside on re-render).
        ShowTooltipForSlot(evt.currentTarget as VisualElement, evt.position);
    }

    private void OnSlotHoverEnter(MouseEnterEvent evt)
    {
        ShowTooltipForSlot(evt.currentTarget as VisualElement, evt.mousePosition);
    }

    private void ShowTooltipForSlot(VisualElement slot, Vector2 mousePos)
    {
        if (isDragging || tooltipLabel == null) return;
        SlotData data = slot?.userData as SlotData;
        if (data == null || data.stack == null || data.stack.itemData == null) return;

        string name = !string.IsNullOrEmpty(data.stack.itemData.itemName)
            ? data.stack.itemData.itemName
            : data.stack.itemData.id;

        tooltipLabel.text = name;
        tooltipLabel.style.display = DisplayStyle.Flex;
        tooltipLabel.BringToFront();
        PositionTooltip(mousePos);
    }

    private void OnSlotHoverMove(MouseMoveEvent evt)
    {
        if (tooltipLabel == null || tooltipLabel.style.display == DisplayStyle.None) return;
        PositionTooltip(evt.mousePosition);
    }

    private void OnSlotHoverLeave(MouseLeaveEvent evt)
    {
        if (tooltipLabel != null) tooltipLabel.style.display = DisplayStyle.None;
    }

    private void PositionTooltip(Vector2 worldPos)
    {
        if (tooltipLabel == null || tooltipLabel.parent == null) return;
        Vector2 localPos = tooltipLabel.parent.WorldToLocal(worldPos);
        tooltipLabel.style.left = localPos.x + 14;
        tooltipLabel.style.top = localPos.y + 14;
    }

    // ── Drag & Drop ──────────────────────────────────────────

    private void OnDragStart(PointerDownEvent evt)
    {
        VisualElement slot = evt.currentTarget as VisualElement;
        SlotData data = (SlotData)slot.userData;
        if (data.stack == null) return;

        isDragging = false;
        dragStartPos = evt.position;
        activeSlot = slot;
        sourceIndex = data.index;
        sourceIsHorse = data.isHorse;
        draggedStack = data.stack;

        if (tooltipLabel != null) tooltipLabel.style.display = DisplayStyle.None;

        slot.CapturePointer(evt.pointerId);
    }

    private void OnDragMove(PointerMoveEvent evt)
    {
        if (activeSlot != null && activeSlot.HasPointerCapture(evt.pointerId))
        {
            if (!isDragging && Vector2.Distance(dragStartPos, evt.position) > 10f)
            {
                isDragging = true;
                if (ghostIcon != null)
                {
                    ghostIcon.style.display = DisplayStyle.Flex;
                    ghostIcon.BringToFront();
                    if (draggedStack?.itemData?.icon != null && ghostIconImage != null)
                        ghostIconImage.style.backgroundImage = new StyleBackground(draggedStack.itemData.icon);
                }
                if (audioSource != null && dragStartSound != null) audioSource.PlayOneShot(dragStartSound);
            }

            if (isDragging && ghostIcon != null)
            {
                Vector2 localPos = root.WorldToLocal(evt.position);
                ghostIcon.style.left = localPos.x - 32;
                ghostIcon.style.top = localPos.y - 32;
            }
        }
    }

    private void OnDragEnd(PointerUpEvent evt)
    {
        if (activeSlot != null && activeSlot.HasPointerCapture(evt.pointerId))
        {
            activeSlot.ReleasePointer(evt.pointerId);

            if (ghostIcon != null) ghostIcon.style.display = DisplayStyle.None;

            if (isDragging)
            {
                VisualElement target = root.panel.Pick(evt.position);
                while (target != null && !target.ClassListContains("slot-base")) target = target.parent;

                if (target != null)
                {
                    SlotData targetData = (SlotData)target.userData;
                    PerformSwap(sourceIndex, sourceIsHorse, targetData.index, targetData.isHorse);
                    if (audioSource != null && dropSound != null) audioSource.PlayOneShot(dropSound);
                }
            }

            activeSlot = null;
            isDragging = false;
        }
    }

    // ── Swap Logic ───────────────────────────────────────────

    private void PerformSwap(int srcIdx, bool srcHorse, int tgtIdx, bool tgtHorse)
    {
        ItemStack srcItem = GetItem(srcIdx, srcHorse);
        ItemStack tgtItem = GetItem(tgtIdx, tgtHorse);

        SetItem(srcIdx, srcHorse, tgtItem);
        SetItem(tgtIdx, tgtHorse, srcItem);

        if (!srcHorse || !tgtHorse)
            playerInventory.NotifyUpdates();

        RenderBothGrids();
    }

    private ItemStack GetItem(int index, bool isHorse)
    {
        if (isHorse) return horseItems[index];
        return playerInventory.inventory.slots[index];
    }

    private void SetItem(int index, bool isHorse, ItemStack item)
    {
        if (isHorse) horseItems[index] = item;
        else playerInventory.inventory.slots[index] = item;
    }
}
