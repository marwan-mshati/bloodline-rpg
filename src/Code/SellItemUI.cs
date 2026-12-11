using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.EventSystems;

public class SellItemUI : MonoBehaviour, IPointerClickHandler
{
    public Image icon;
    public TextMeshProUGUI qtyText;

    [HideInInspector] public ItemSO itemSO;
    [HideInInspector] public int quantity;

    // NEW: so we can return this exact basket entry
    private MarketUIManager ui;
    private int basketIndex;

    // NEW Setup overload: UI + basketIndex
    public void Setup(MarketUIManager manager, int indexInBasket, ItemSO so, int qty)
    {
        ui = manager;
        basketIndex = indexInBasket;

        itemSO = so;
        quantity = Mathf.Max(1, qty);

        if (icon != null)
            icon.sprite = so != null ? so.icon : null;

        RefreshText();
    }

    // keep your old Setup too, in case you still call it somewhere
    public void Setup(ItemSO so, int qty)
    {
        itemSO = so;
        quantity = Mathf.Max(1, qty);

        if (icon != null)
            icon.sprite = so != null ? so.icon : null;

        RefreshText();
    }

    public void SetQuantity(int qty)
    {
        quantity = Mathf.Max(1, qty);
        RefreshText();
    }

    private void RefreshText()
    {
        if (qtyText == null) return;
        qtyText.text = quantity.ToString();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Right) return;

        // right click returns this entry back to inventory
        if (ui != null)
            ui.ReturnBasketEntryToInventory(basketIndex);
    }
}
