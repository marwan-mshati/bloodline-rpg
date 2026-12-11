using UnityEngine;
using System.Collections.Generic;
using C__Classes.Activites;
using C__Classes.PlayerAttributes;

public class HouseMarketAction : ActivityActionBase
{
    // ── Merit-driven confiscation thresholds ───────────────────────────
    // If merit drops below the corresponding threshold, the player is
    // allowed at most that many houses total. The default/starting house
    // is always protected, so the lowest tier still keeps 1 (the default).
    private const int MeritThresholdMaxTwoHouses = 30;   // Suspicious tier
    private const int MeritThresholdMaxOneHouse  = 15;   // Deep Outlaw

    public static HouseMarketAction Instance { get; private set; }

    // Tracks order of purchases so we confiscate LIFO (most recent first).
    // Does NOT include the default house.
    private static readonly List<string> purchaseOrder = new List<string>();

    [Header("House Market Settings")]
    [Tooltip("Reference to the Preset_Houses_Group containing all houses.")]
    public Transform housesGroupParent;

    [Tooltip("Name of the house already owned by the player at game start.")]
    public string defaultOwnedHouseName = "Preset_House_Small_02 (2)";

    [Header("House Prices")]
    [Tooltip("Price for small houses (Preset_House_Small_XX).")]
    public int smallHousePrice = 500;

    [Tooltip("Price for medium houses (Preset_House_XX).")]
    public int mediumHousePrice = 1200;

    [Tooltip("Price for large houses (Preset_House_Large_XX).")]
    public int largeHousePrice = 2500;

    [Header("Selling")]
    [Tooltip("Fraction of the purchase price refunded when selling a house (0-1).")]
    [Range(0f, 1f)]
    public float sellPriceRatio = 0.6f;

    // ── Static ownership tracking ──────────────────────────────────────
    private static readonly HashSet<string> ownedHouses = new HashSet<string>();
    private static bool defaultHouseRegistered = false;

    private readonly List<HousePurchaseOffer> discoveredHouses = new List<HousePurchaseOffer>();
    private bool housesDiscovered = false;

    private void Awake()
    {
        isAvailable = true;
        if (Instance == null) Instance = this;
    }

    private void OnEnable()
    {
        MeritService.OnMeritChanged += OnMeritChangedCheckConfiscation;
    }

    private void OnDisable()
    {
        MeritService.OnMeritChanged -= OnMeritChangedCheckConfiscation;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        DiscoverHouses();
        // Evaluate in case merit was already low when this scene loaded.
        EvaluateConfiscation();
    }

    private void OnMeritChangedCheckConfiscation()
    {
        EvaluateConfiscation();
    }

    // ── Public API ──────────────────────────────────────────────────────

    public static bool OwnsHouse(string houseId)
    {
        return ownedHouses.Contains(houseId);
    }

    public static int OwnedHouseCount()
    {
        return ownedHouses.Count;
    }

    public static HashSet<string> GetAllOwnedHouses()
    {
        return new HashSet<string>(ownedHouses);
    }

    public int GetSellPrice(int purchasePrice)
    {
        return Mathf.Max(1, Mathf.RoundToInt(purchasePrice * sellPriceRatio));
    }

    public HousePurchaseOffer[] GetPurchaseOffers()
    {
        if (!housesDiscovered)
            DiscoverHouses();

        List<HousePurchaseOffer> offers = new List<HousePurchaseOffer>();
        for (int i = 0; i < discoveredHouses.Count; i++)
        {
            HousePurchaseOffer h = discoveredHouses[i];
            h.isOwned = ownedHouses.Contains(h.houseId);
            offers.Add(h);
        }

        return offers.ToArray();
    }

    public bool TryPurchase(string houseId, out string feedback)
    {
        feedback = string.Empty;

        PlayerInventory ownerInventory = ResolveOwnerInventory();
        if (ownerInventory == null)
        {
            feedback = "No active player inventory was found.";
            return false;
        }

        HousePurchaseOffer offer = FindOffer(houseId);
        if (string.IsNullOrEmpty(offer.houseId))
        {
            feedback = "This house could not be found.";
            return false;
        }

        if (ownedHouses.Contains(houseId))
        {
            feedback = $"You already own {offer.displayName}.";
            return false;
        }

        if (ownerInventory.coins >= offer.price)
        {
            ownerInventory.coins -= offer.price;
            ownedHouses.Add(houseId);
            // Track only non-default purchases so they can be confiscated LIFO.
            if (houseId != defaultOwnedHouseName && !purchaseOrder.Contains(houseId))
                purchaseOrder.Add(houseId);
            SetHouseInteriorsActive(offer.houseTransform, true);
            ownerInventory.NotifyUpdates();

            feedback = $"Purchased {offer.displayName} for {offer.price} coins!";
            Debug.Log($"[HouseMarketAction] {feedback} Coins remaining: {ownerInventory.coins}");

            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "House Purchased", feedback, "H");

            // Reputation reward for buying a house.
            MeritService.RecordEvent("House Purchased");
            return true;
        }

        feedback = $"Not enough coins to buy {offer.displayName} ({offer.price} coins needed).";
        return false;
    }

    public bool TrySell(string houseId, out string feedback)
    {
        feedback = string.Empty;

        PlayerInventory ownerInventory = ResolveOwnerInventory();
        if (ownerInventory == null)
        {
            feedback = "No active player inventory was found.";
            return false;
        }

        HousePurchaseOffer offer = FindOffer(houseId);
        if (string.IsNullOrEmpty(offer.houseId))
        {
            feedback = "This house could not be found.";
            return false;
        }

        if (!ownedHouses.Contains(houseId))
        {
            feedback = $"You don't own {offer.displayName}.";
            return false;
        }

        if (ownedHouses.Count <= 1)
        {
            feedback = "You must keep at least one house.";
            return false;
        }

        int refund = GetSellPrice(offer.price);
        ownedHouses.Remove(houseId);
        purchaseOrder.Remove(houseId);
        SetHouseInteriorsActive(offer.houseTransform, false);

        ownerInventory.coins += refund;
        ownerInventory.NotifyUpdates();

        feedback = $"Sold {offer.displayName} for {refund} coins.";
        Debug.Log($"[HouseMarketAction] {feedback} Coins now: {ownerInventory.coins}");

        ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
            "House Sold", feedback, "H");
        return true;
    }

    // ── Interaction ─────────────────────────────────────────────────────

    public override void OnPlayerEnter(GameObject player)
    {
        base.OnPlayerEnter(player);
        if (showPrompt && isAvailable)
            InteractionPromptUI.Instance?.ShowPrompt(ExecuteInteraction, GetInteractionPromptType(), "House Market");
    }

    protected override void ExecuteInteraction()
    {
        Debug.Log("[HouseMarketAction] Player opened the house market.");

        HouseMarketUIController marketUI = FindFirstObjectByType<HouseMarketUIController>(FindObjectsInactive.Include);
        if (marketUI == null)
        {
            Debug.LogWarning("[HouseMarketAction] HouseMarketUIController not found in the scene.");
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "House Market Error", "The house market UI is missing from GameUI.", "!");
            return;
        }

        marketUI.Initialize(this);
    }

    public override void OnNPCEnter(GameObject npc) { }
    public override void OnNPCExit(GameObject npc) { }

    // ── House Discovery ─────────────────────────────────────────────────

    private void DiscoverHouses()
    {
        discoveredHouses.Clear();

        if (housesGroupParent == null)
        {
            housesGroupParent = FindHousesGroup();
            if (housesGroupParent == null)
            {
                Debug.LogWarning("[HouseMarketAction] Could not find Preset_Houses_Group in the scene.");
                housesDiscovered = true;
                return;
            }
        }

        // Counters used to produce unique, friendly display names per size category.
        int smallIndex = 0;
        int mediumIndex = 0;
        int largeIndex = 0;

        for (int i = 0; i < housesGroupParent.childCount; i++)
        {
            Transform child = housesGroupParent.GetChild(i);
            string childName = child.name;

            // Only include children with "_House_" in the name (excludes Bathhouse, etc.)
            if (!childName.Contains("_House_"))
                continue;

            // Skip LOD group/mesh children (they are rendering details, not actual houses)
            if (childName.Contains("Lod"))
                continue;

            // Skip empty/broken house entries — anything with no visible geometry in its hierarchy.
            if (child.GetComponentInChildren<Renderer>(true) == null)
            {
                Debug.Log($"[HouseMarketAction] Skipping '{childName}' — no renderers found (phantom entry).");
                continue;
            }

            HouseSize size = GetHouseSize(childName);
            int displayIndex;
            switch (size)
            {
                case HouseSize.Large: displayIndex = ++largeIndex; break;
                case HouseSize.Small: displayIndex = ++smallIndex; break;
                default: displayIndex = ++mediumIndex; break;
            }

            string displayName = BuildDisplayName(size, displayIndex);
            int price = GetHousePrice(size);

            discoveredHouses.Add(new HousePurchaseOffer(childName, displayName, price, false, child));
        }

        // Register the default owned house
        if (!defaultHouseRegistered && !string.IsNullOrEmpty(defaultOwnedHouseName))
        {
            ownedHouses.Add(defaultOwnedHouseName);
            defaultHouseRegistered = true;
            Debug.Log($"[HouseMarketAction] Default house '{defaultOwnedHouseName}' registered as owned.");
        }

        // Sync interior activation with current ownership state.
        for (int i = 0; i < discoveredHouses.Count; i++)
        {
            HousePurchaseOffer h = discoveredHouses[i];
            bool owned = ownedHouses.Contains(h.houseId);
            SetHouseInteriorsActive(h.houseTransform, owned);
        }

        housesDiscovered = true;
        Debug.Log($"[HouseMarketAction] Discovered {discoveredHouses.Count} purchasable houses.");
    }

    private Transform FindHousesGroup()
    {
        // Search for Preset_Houses_Group in the scene
        GameObject[] rootObjects = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
        for (int i = 0; i < rootObjects.Length; i++)
        {
            Transform found = FindChildRecursive(rootObjects[i].transform, "Preset_Houses_Group");
            if (found != null)
                return found;
        }

        return null;
    }

    private Transform FindChildRecursive(Transform parent, string name)
    {
        if (parent.name == name)
            return parent;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform result = FindChildRecursive(parent.GetChild(i), name);
            if (result != null)
                return result;
        }

        return null;
    }

    private enum HouseSize { Small, Medium, Large }

    private HouseSize GetHouseSize(string houseName)
    {
        if (houseName.Contains("Large")) return HouseSize.Large;
        if (houseName.Contains("Small")) return HouseSize.Small;
        return HouseSize.Medium;
    }

    private int GetHousePrice(HouseSize size)
    {
        switch (size)
        {
            case HouseSize.Large: return largeHousePrice;
            case HouseSize.Small: return smallHousePrice;
            default: return mediumHousePrice;
        }
    }

    private string BuildDisplayName(HouseSize size, int index)
    {
        switch (size)
        {
            case HouseSize.Large: return $"Manor #{index}";
            case HouseSize.Small: return $"Cottage #{index}";
            default: return $"Townhouse #{index}";
        }
    }

    private void SetHouseInteriorsActive(Transform houseTransform, bool active)
    {
        if (houseTransform == null)
            return;

        // Beds/stashes live as siblings in the scene hierarchy (e.g. SleepingActivity, StashActivity)
        // and are linked back to their house via the `ownerHouse` field. We scan all of them in the
        // scene — including inactive — and toggle every one whose ownerHouse matches this house.
        BedActivityAction[] beds = UnityEngine.Object.FindObjectsByType<BedActivityAction>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < beds.Length; i++)
        {
            if (beds[i].ownerHouse == houseTransform)
                beds[i].gameObject.SetActive(active);
        }

        StashActivityAction[] stashes = UnityEngine.Object.FindObjectsByType<StashActivityAction>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < stashes.Length; i++)
        {
            if (stashes[i].ownerHouse == houseTransform)
                stashes[i].gameObject.SetActive(active);
        }
    }

    private HousePurchaseOffer FindOffer(string houseId)
    {
        for (int i = 0; i < discoveredHouses.Count; i++)
        {
            if (discoveredHouses[i].houseId == houseId)
                return discoveredHouses[i];
        }

        return default;
    }

    // ── Merit-driven confiscation ───────────────────────────────────────

    /// <summary>
    /// Checks merit against thresholds and confiscates the most recently
    /// purchased non-default houses until the player is within the cap.
    /// </summary>
    private void EvaluateConfiscation()
    {
        if (!housesDiscovered) return;

        int merit = MeritService.CurrentMerit;

        int maxAllowedHouses;
        if (merit < MeritThresholdMaxOneHouse)       maxAllowedHouses = 1;
        else if (merit < MeritThresholdMaxTwoHouses) maxAllowedHouses = 2;
        else return; // Above any threshold, no confiscation.

        // Confiscate from most recent purchase backward until under the cap.
        while (ownedHouses.Count > maxAllowedHouses && purchaseOrder.Count > 0)
        {
            int lastIndex = purchaseOrder.Count - 1;
            string houseId = purchaseOrder[lastIndex];
            purchaseOrder.RemoveAt(lastIndex);

            // Skip already-removed entries (defensive).
            if (!ownedHouses.Contains(houseId)) continue;
            // Never confiscate the default house even if it accidentally ended up in the list.
            if (houseId == defaultOwnedHouseName) continue;

            ConfiscateHouse(houseId);
        }
    }

    private void ConfiscateHouse(string houseId)
    {
        HousePurchaseOffer offer = FindOffer(houseId);
        ownedHouses.Remove(houseId);

        if (offer.houseTransform != null)
            SetHouseInteriorsActive(offer.houseTransform, false);

        string displayName = !string.IsNullOrEmpty(offer.displayName) ? offer.displayName : houseId;
        Debug.Log($"[HouseMarketAction] Confiscated '{displayName}' due to low reputation.");

        ChestLockpickUIController.EnsureInstance()?.ShowBigBanner(
            "HOUSE CONFISCATED",
            $"Your reputation has cost you {displayName}.",
            5f);
    }

    private PlayerInventory ResolveOwnerInventory()
    {
        if (playerInventory != null)
            return playerInventory;

        if (currentPlayer != null)
            playerInventory = currentPlayer.GetComponent<PlayerInventory>();

        if (playerInventory == null)
            playerInventory = FindFirstObjectByType<PlayerInventory>(FindObjectsInactive.Include);

        return playerInventory;
    }
}
