using C__Classes.Activites;
using UnityEngine;

public class CartActivityAction : ActivityActionBase
{
    [Header("Cart References")]
    [SerializeField] private CartController cartController;
    [SerializeField] private Transform handleZone;
    [SerializeField] private float handleInteractDistance = 2.5f;

    private CartInventoryUIController _inventoryUI;
    private bool _isRiding;
    private bool _isInventoryOpen;
    private bool _justToggledRide;
    private bool _justToggledInventory;

    private void Start()
    {
        if (cartController == null)
            cartController = GetComponentInParent<CartController>();

        _inventoryUI = FindObjectOfType<CartInventoryUIController>(true);
    }

    private void Update()
    {
        // Consume the "just toggled" flags so we don't process the same press twice
        if (_justToggledRide) { _justToggledRide = false; return; }
        if (_justToggledInventory) { _justToggledInventory = false; return; }

        // --- Riding toggle (Secondary / E) ---
        if (GameInput.GetButtonDown(GameInput.SecondaryAction))
        {
            if (_isInventoryOpen)
            {
                CloseInventory();
                _justToggledInventory = true;
                return;
            }

            if (_isRiding)
            {
                StopRiding();
                _justToggledRide = true;
            }
            else if (IsNearHandles())
            {
                StartRiding();
                _justToggledRide = true;
            }
        }

        // --- Inventory toggle (Tertiary / X) ---
        if (GameInput.GetButtonDown(GameInput.TertiaryAction))
        {
            if (_isInventoryOpen)
            {
                CloseInventory();
                _justToggledInventory = true;
            }
            else if (_isRiding || IsNearHandles())
            {
                OpenInventory();
                _justToggledInventory = true;
            }
        }

        // --- Close inventory on Cancel / Esc ---
        if (_isInventoryOpen && GameInput.GetButtonDown(GameInput.Cancel))
        {
            CloseInventory();
        }
    }

    // ── Riding ────────────────────────────────────────────────

    private void StartRiding()
    {
        if (cartController == null) return;

        GameObject player = currentPlayer != null ? currentPlayer : GameManager.Instance?.player;
        if (player == null) return;

        _isRiding = true;
        cartController.StartPushing(player);
        RefreshInteractionPrompt();
    }

    private void StopRiding()
    {
        if (cartController == null) return;

        _isRiding = false;
        cartController.StopPushing();
        RefreshInteractionPrompt();
    }

    // ── Inventory ─────────────────────────────────────────────

    private void OpenInventory()
    {
        if (_inventoryUI == null) return;

        PlayerInventory inv = GetPlayerInventory();
        if (inv == null) return;

        _isInventoryOpen = true;

        if (_isRiding)
            cartController.PauseMovement();

        _inventoryUI.OpenUI(inv, "Cart Storage");

        InteractionPromptUI.Instance?.HidePrompt();
    }

    private void CloseInventory()
    {
        if (_inventoryUI == null) return;

        _isInventoryOpen = false;
        _inventoryUI.CloseUI();

        if (_isRiding)
        {
            // CloseUI calls UnlockPlayer, but we're still riding so re-lock
            GameManager.Instance?.LockPlayer();
            cartController.ResumeMovement();
        }

        RefreshInteractionPrompt();
    }

    // ── Helpers ───────────────────────────────────────────────

    private bool IsNearHandles()
    {
        if (playerInRange) return true;

        GameObject player = GameManager.Instance?.player;
        if (player == null || handleZone == null) return false;

        float dist = Vector3.Distance(player.transform.position, handleZone.position);
        return dist <= handleInteractDistance;
    }

    private PlayerInventory GetPlayerInventory()
    {
        if (playerInventory != null) return playerInventory;

        GameObject player = currentPlayer != null ? currentPlayer : GameManager.Instance?.player;
        return player != null ? player.GetComponent<PlayerInventory>() : null;
    }

    // ── ActivityActionBase overrides ──────────────────────────

    protected override void ExecuteInteraction()
    {
        // Called by the prompt system when the player holds the interaction button.
        // We handle input manually in Update(), so this just delegates.
        if (_isRiding)
            StopRiding();
        else if (IsNearHandles())
            StartRiding();
    }

    public override void OnPlayerEnter(GameObject player)
    {
        base.OnPlayerEnter(player);
    }

    public override void OnPlayerExit(GameObject player)
    {
        base.OnPlayerExit(player);

        // If the player walks away while inventory is open (and not riding), close it
        if (_isInventoryOpen && !_isRiding)
            CloseInventory();
    }

    protected override void RefreshInteractionPrompt()
    {
        if (_isInventoryOpen)
        {
            InteractionPromptUI.Instance?.HidePrompt();
            return;
        }

        if (_isRiding)
        {
            InteractionPromptUI.Instance?.ShowPrompt(StopRiding, PromptType.Secondary, "Release Cart");
        }
        else if (playerInRange && showPrompt && isAvailable && !ShouldSuppressForStealth())
        {
            InteractionPromptUI.Instance?.ShowPrompt(ExecuteInteraction, PromptType.Secondary, "Push Cart");
        }
        else if (playerInRange)
        {
            InteractionPromptUI.Instance?.HidePrompt();
        }
    }

    public override void OnNPCEnter(GameObject npc) { }
    public override void OnNPCExit(GameObject npc) { }
}
