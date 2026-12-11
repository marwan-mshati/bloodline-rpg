using UnityEngine;
using UnityEngine.EventSystems;

public class MarketSlot : MonoBehaviour, IPointerClickHandler
{
    public int slotIndex;
    private MarketUIManager ui;

    public void Init(MarketUIManager uiManager, int index)
    {
        ui = uiManager;
        slotIndex = index;
    }

    public bool HasItemUI()
    {
        return GetComponentInChildren<MarketItemUI>() != null;
    }

    public MarketItemUI GetItemUI()
    {
        return GetComponentInChildren<MarketItemUI>();
    }

    public void ClearChildren()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
            Object.Destroy(transform.GetChild(i).gameObject);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        ui?.OnSlotClicked(slotIndex);
    }
}
