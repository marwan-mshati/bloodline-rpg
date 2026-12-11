using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;
using C__Classes.Activites;
using C__Classes.PlayerAttributes;

public class MarketUIManager : MonoBehaviour
{
    [Header("Panels")]
    public GameObject marketCanvasRoot;
    public GameObject buyMarketPanel;
    public GameObject sellMarketPanel;

    [Header("Buy Slot Grid")]
    public Transform slotsArea;
    public GameObject marketItemPrefab;

    [Header("Tab Buttons")]
    public Button openBuyButton;
    public Button openSellButton;

    [Header("Buying UI")]
    public TMP_InputField quantityInput;
    public Button plusButton;
    public Button minusButton;
    public Button buyButton;

    [Header("Money UI")]
    public TextMeshProUGUI buyMoneyText;
    public TextMeshProUGUI sellMoneyText;

    [Header("Cost UI")]
    public GameObject costPanel;
    public TextMeshProUGUI costText;

    [Header("Dock Test")]
    public InventoryDock inventoryDock;
    public InventoryUI inventoryUI;

    [Header("Sell Slots Grid")]
    public Transform sellSlotsArea;
    public GameObject sellItemPrefab;

    [Header("Sell Controls")]
    public Button sellButton;
    public TextMeshProUGUI sellTotalText;

    private MarketActivityAction marketAction;
    private PlayerInventory playerInventory;

    private MarketSlot[] buySlots;
    private int selectedIndex = -1;

    private SellSlot[] sellSlots;

    // Each entry represents ONE stack moved into the basket
    [System.Serializable]
    private class SellEntry
    {
        public ItemSO item;
        public int qty;
    }

    private List<SellEntry> sellBasket = new List<SellEntry>();

    private void OnEnable()
    {
        MeritService.OnMeritChanged += OnMeritChanged;
    }

    private void OnDisable()
    {
        MeritService.OnMeritChanged -= OnMeritChanged;
    }

    private void OnMeritChanged()
    {
        UpdateCost();
        RefreshSellTotal();
    }

    public void Initialize(MarketActivityAction market, PlayerInventory pI)
    {
        marketAction = market;
        playerInventory = pI;

        if (marketCanvasRoot != null)
            marketCanvasRoot.SetActive(true);

        CacheBuySlots();
        CacheSellSlots();
        WireButtons();

        ShowBuyTab();

        RefreshMoney();
        RefreshMarketGrid();

        selectedIndex = -1;
        ClearQuantity();
        HideCostPanel();

        ClearSellBasket(true);
        RebuildSellSlotsUI();
        RefreshSellTotal();

        if (inventoryUI != null)
            inventoryUI.marketUI = this;
    }

    private void CacheBuySlots()
    {
        if (slotsArea == null) return;

        buySlots = slotsArea.GetComponentsInChildren<MarketSlot>(true);
        for (int i = 0; i < buySlots.Length; i++)
            buySlots[i].Init(this, i);
    }

    private void CacheSellSlots()
    {
        if (sellSlotsArea == null) return;

        sellSlots = sellSlotsArea.GetComponentsInChildren<SellSlot>(true);
        for (int i = 0; i < sellSlots.Length; i++)
            sellSlots[i].Init(this, i);
    }

    private void WireButtons()
    {
        if (openBuyButton != null)
        {
            openBuyButton.onClick.RemoveAllListeners();
            openBuyButton.onClick.AddListener(ShowBuyTab);
        }

        if (openSellButton != null)
        {
            openSellButton.onClick.RemoveAllListeners();
            openSellButton.onClick.AddListener(ShowSellTab);
        }

        if (plusButton != null)
        {
            plusButton.onClick.RemoveAllListeners();
            plusButton.onClick.AddListener(() =>
            {
                if (selectedIndex < 0) return;
                SetQuantity(GetQuantity() + 1);
                UpdateCost();
            });
        }

        if (minusButton != null)
        {
            minusButton.onClick.RemoveAllListeners();
            minusButton.onClick.AddListener(() =>
            {
                if (selectedIndex < 0) return;
                SetQuantity(GetQuantity() - 1);
                UpdateCost();
            });
        }

        if (buyButton != null)
        {
            buyButton.onClick.RemoveAllListeners();
            buyButton.onClick.AddListener(OnBuyPressed);
        }

        if (sellButton != null)
        {
            sellButton.onClick.RemoveAllListeners();
            sellButton.onClick.AddListener(OnSellPressed);
        }

        if (quantityInput != null)
        {
            quantityInput.onValueChanged.RemoveAllListeners();
            quantityInput.onValueChanged.AddListener(_ =>
            {
                if (selectedIndex < 0) return;
                UpdateCost();
            });
        }
    }

    public bool IsSellTabOpen()
    {
        return sellMarketPanel != null && sellMarketPanel.activeSelf;
    }

    private void ShowBuyTab()
    {
        if (buyMarketPanel != null) buyMarketPanel.SetActive(true);
        if (sellMarketPanel != null) sellMarketPanel.SetActive(false);

        if (inventoryDock != null) inventoryDock.DockToNormal();

        if (inventoryUI != null)
            inventoryUI.ForceClose();
    }

    private void ShowSellTab()
    {
        if (buyMarketPanel != null) buyMarketPanel.SetActive(false);
        if (sellMarketPanel != null) sellMarketPanel.SetActive(true);

        selectedIndex = -1;
        ClearQuantity();
        HideCostPanel();

        if (inventoryDock != null) inventoryDock.DockToSell();


        if (inventoryUI != null)
            inventoryUI.ForceOpen();


        RefreshSellTotal();
    }

    public void CloseUI()
    {
        // if market closes and basket has items, return them
        ClearSellBasket(returnToInventory: true);
        if (sellMarketPanel != null) sellMarketPanel.SetActive(false);
        if (marketCanvasRoot != null)
            marketCanvasRoot.SetActive(false);

        selectedIndex = -1;
        ClearQuantity();
        HideCostPanel();

        if (inventoryDock != null)
            inventoryDock.DockToNormal();

        if (inventoryUI != null)
            inventoryUI.ForceClose();

    }

    public void RefreshMoney()
    {
        if (playerInventory == null) return;

        if (buyMoneyText != null)
            buyMoneyText.text = playerInventory.coins.ToString();

        if (sellMoneyText != null)
            sellMoneyText.text = playerInventory.coins.ToString();
    }

    public void RefreshMarketGrid()
    {
        if (marketAction == null || marketAction.marketData == null) return;
        if (buySlots == null || buySlots.Length == 0) return;

        foreach (var slot in buySlots)
            slot.ClearChildren();

        var items = marketAction.marketData.itemsForSale;
        int count = Mathf.Min(items.Count, buySlots.Length);

        for (int i = 0; i < count; i++)
        {
            MarketItem item = items[i];

            GameObject go = Instantiate(marketItemPrefab, buySlots[i].transform);
            MarketItemUI itemUI = go.GetComponent<MarketItemUI>();

            if (itemUI != null)
            {
                itemUI.Setup(
                    this,
                    i,
                    item.itemSO != null ? item.itemSO.icon : null,
                    item.price,
                    item.stockQuantity
                );
            }
        }
    }

    public void OnSlotClicked(int slotIndex)
    {
        if (buySlots == null || slotIndex < 0 || slotIndex >= buySlots.Length)
            return;

        MarketItemUI itemUI = buySlots[slotIndex].GetItemUI();
        if (itemUI != null)
            SelectItem(itemUI.marketIndex);
    }

    public void SelectItem(int marketIndex)
    {
        if (marketAction == null || marketAction.marketData == null) return;
        if (marketIndex < 0 || marketIndex >= marketAction.marketData.itemsForSale.Count) return;

        selectedIndex = marketIndex;

        SetQuantity(1);
        ShowCostPanel();
        UpdateCost();
    }

    private int GetQuantity()
    {
        if (quantityInput == null) return 1;
        if (!int.TryParse(quantityInput.text, out int qty)) return 1;
        return Mathf.Max(1, qty);
    }

    private void SetQuantity(int qty)
    {
        qty = Mathf.Max(1, qty);
        if (quantityInput != null)
            quantityInput.text = qty.ToString();
    }

    private void ClearQuantity()
    {
        if (quantityInput != null)
            quantityInput.text = "";
    }

    private void ShowCostPanel()
    {
        if (costPanel != null)
            costPanel.SetActive(true);
    }

    private void HideCostPanel()
    {
        if (costPanel != null)
            costPanel.SetActive(false);

        if (costText != null)
            costText.text = "";
    }

    private void UpdateCost()
    {
        if (costText == null) return;

        if (selectedIndex < 0)
        {
            costText.text = "";
            return;
        }

        int qty = GetQuantity();
        int basePrice = marketAction.marketData.itemsForSale[selectedIndex].price;
        int adjustedUnit = MeritService.ApplyBuyMultiplier(basePrice);

        int baseTotal = basePrice * qty;
        int adjustedTotal = adjustedUnit * qty;

        if (adjustedTotal == baseTotal)
        {
            costText.text = adjustedTotal.ToString();
        }
        else
        {
            string color = adjustedTotal < baseTotal ? "#5BD66B" : "#E45757";
            costText.text = $"<s><color=#888888>{baseTotal}</color></s>  <color={color}>{adjustedTotal}</color>";
        }
    }

    public void OnBuyPressed()
    {
        if (marketAction == null || playerInventory == null) return;
        if (selectedIndex < 0) return;

        int qty = GetQuantity();
        bool success = marketAction.BuyItem(selectedIndex, qty);

        RefreshMoney();
        RefreshMarketGrid();

        if (success)
            UpdateCost();
    }

    // =========================
    // SELL LOGIC (STACK BASED)
    // =========================

    public int GetInventoryStackCount(int slotIndex)
    {
        if (playerInventory == null) return 0;
        return playerInventory.GetStackCountAtSlot(slotIndex);
    }

    // Called by: drop OR right click.
    // Moves that stack OUT of inventory immediately, into basket as a separate entry.
    public void TryAddStackToSellBasket(int inventorySlotIndex, int amount, bool soldByDrop)
    {
        if (!IsSellTabOpen()) return;
        if (playerInventory == null) return;
        if (amount <= 0) return;

        if (sellSlots == null || sellSlots.Length == 0) return;
        if (sellBasket.Count >= sellSlots.Length) return; // basket full

        ItemStack stack = playerInventory.inventory.slots[inventorySlotIndex];
        if (stack == null || stack.itemData == null) return;

        ItemSO so = stack.itemData;

        int removed = playerInventory.RemoveFromSlot(inventorySlotIndex, amount);
        if (removed <= 0) return;

        // update inventory UI now
        if (playerInventory.inventoryUI != null)
            playerInventory.inventoryUI.RefreshUI();

        // add as its own entry (do NOT merge with same item)
        sellBasket.Add(new SellEntry { item = so, qty = removed });

        RebuildSellSlotsUI();
        RefreshSellTotal();
    }

    public void ReturnBasketEntryToInventory(int basketIndex)
    {
        if (playerInventory == null) return;
        if (basketIndex < 0 || basketIndex >= sellBasket.Count) return;

        SellEntry entry = sellBasket[basketIndex];

        // return whole entry qty to inventory
        playerInventory.AddItemMultiple(entry.item, entry.qty);

        sellBasket.RemoveAt(basketIndex);

        RebuildSellSlotsUI();
        RefreshSellTotal();
        RefreshMoney();
    }

    private void RebuildSellSlotsUI()
    {
        if (sellSlots == null || sellSlots.Length == 0) return;
        if (sellItemPrefab == null) return;

        foreach (var slot in sellSlots)
            slot.ClearChildren();

        for (int i = 0; i < sellBasket.Count && i < sellSlots.Length; i++)
        {
            SellEntry e = sellBasket[i];

            GameObject go = Instantiate(sellItemPrefab, sellSlots[i].transform);
            SellItemUI ui = go.GetComponent<SellItemUI>();

            if (ui != null)
                ui.Setup(this, i, e.item, e.qty);

        }
    }

    private int GetSellTotalBase()
    {
        if (marketAction == null || marketAction.marketData == null) return 0;

        int total = 0;

        for (int i = 0; i < sellBasket.Count; i++)
        {
            SellEntry e = sellBasket[i];
            if (e.item == null) continue;

            MarketItem mi = marketAction.marketData.itemsForSale
                .Find(x => x.itemSO != null && x.itemSO.itemName == e.item.itemName);

            if (mi == null) continue;

            total += mi.SellPrice * e.qty;
        }

        return total;
    }

    private int GetSellTotal() => MeritService.ApplyFlatSellMultiplier(GetSellTotalBase());

    private void RefreshSellTotal()
    {
        if (sellTotalText == null) return;

        int baseTotal = GetSellTotalBase();
        int adjustedTotal = MeritService.ApplyFlatSellMultiplier(baseTotal);

        if (baseTotal == 0 || adjustedTotal == baseTotal)
        {
            sellTotalText.text = adjustedTotal.ToString();
        }
        else
        {
            string color = adjustedTotal > baseTotal ? "#5BD66B" : "#E45757";
            sellTotalText.text = $"<s><color=#888888>{baseTotal}</color></s>  <color={color}>{adjustedTotal}</color>";
        }
    }

    private void OnSellPressed()
    {
        if (!IsSellTabOpen()) return;
        if (sellBasket.Count == 0) return;
        if (marketAction == null || marketAction.marketData == null) return;

        // Items already removed from inventory, so we only pay coins now
        int total = GetSellTotal();
        if (total > 0)
            playerInventory.AddCoins(total);

        for (int i = 0; i < sellBasket.Count; i++)
        {
            SellEntry entry = sellBasket[i];
            if (entry.item != null && entry.qty > 0)
                ChestLockpickUIController.EnsureInstance()?.ShowItemRemovedToast(entry.item, entry.qty, "Sold");
        }

        sellBasket.Clear();
        RebuildSellSlotsUI();
        RefreshSellTotal();
        RefreshMoney();
    }

    private void ClearSellBasket(bool returnToInventory)
    {
        if (returnToInventory && playerInventory != null)
        {
            for (int i = 0; i < sellBasket.Count; i++)
            {
                var e = sellBasket[i];
                if (e.item != null && e.qty > 0)
                    playerInventory.AddItemMultiple(e.item, e.qty);
            }
        }

        sellBasket.Clear();
        RebuildSellSlotsUI();
        RefreshSellTotal();
        RefreshMoney();
    }
}
