using UnityEngine;
using UnityEngine.EventSystems;

public class SellSlot : MonoBehaviour, IDropHandler
{
    public int slotIndex;
    private MarketUIManager ui;

    public void Init(MarketUIManager marketUI, int index)
    {
        ui = marketUI;
        slotIndex = index;
    }

    public void OnDrop(PointerEventData eventData)
    {
        if (ui == null) return;

        InventoryItem invItem = eventData.pointerDrag != null
            ? eventData.pointerDrag.GetComponent<InventoryItem>()
            : null;

        if (invItem == null) return;

        int fromSlot = invItem.currentSlotIndex;

        // move WHOLE stack
        int stackCount = ui.GetInventoryStackCount(fromSlot);
        if (stackCount <= 0) return;

        // prevents duplicate visual after drop
        invItem.wasSoldByDrop = true;

        // uses the new stack-based method
        ui.TryAddStackToSellBasket(fromSlot, stackCount, soldByDrop: true);
    }

    public void ClearChildren()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
            Destroy(transform.GetChild(i).gameObject);
    }
}
