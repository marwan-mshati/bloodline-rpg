using UnityEngine;

public class InventoryDock : MonoBehaviour
{
    [Header("References")]
    public RectTransform inventoryPanel;      // your InventoryPanel (400x400)
    public RectTransform normalAnchor;         // InventoryAnchor_Normal
    public RectTransform sellAnchor;           // InventoryAnchor_Sell

    // Call this for normal inventory (press I, close market, buy mode)
    public void DockToNormal()
    {
        Dock(normalAnchor);
    }

    // Call this when Sell UI opens
    public void DockToSell()
    {
        Dock(sellAnchor);
    }

    private void Dock(RectTransform targetAnchor)
    {
        if (inventoryPanel == null || targetAnchor == null)
        {
            Debug.LogError("InventoryDock: Missing references");
            return;
        }

        // IMPORTANT: false = do NOT keep world position
        inventoryPanel.SetParent(targetAnchor, false);

        // force correct snap
        inventoryPanel.anchorMin = new Vector2(0.5f, 0.5f);
        inventoryPanel.anchorMax = new Vector2(0.5f, 0.5f);
        inventoryPanel.pivot = new Vector2(0.5f, 0.5f);

        inventoryPanel.anchoredPosition = Vector2.zero;
        inventoryPanel.localScale = Vector3.one;
        inventoryPanel.localRotation = Quaternion.identity;

        Debug.Log($"Inventory docked to {targetAnchor.name}");
    }
}
