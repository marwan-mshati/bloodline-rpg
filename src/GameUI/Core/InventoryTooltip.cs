using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Reusable hover tooltip for inventory slots.
/// Owns its own Label and styles it inline (no USS dependency).
/// Call Setup() from CacheUIReferences (or any time the panel root is rebuilt),
/// then Attach(slot, text) for each slot that should show a tooltip on hover.
/// </summary>
public class InventoryTooltip
{
    private Label _label;

    public void Setup(VisualElement panelRoot)
    {
        if (panelRoot == null) return;

        _label = new Label();
        _label.pickingMode = PickingMode.Ignore;
        _label.style.position = Position.Absolute;
        _label.style.display = DisplayStyle.None;
        _label.style.backgroundColor = new Color(0.13f, 0.10f, 0.07f, 0.95f);
        _label.style.color = new Color(1f, 0.97f, 0.88f);
        _label.style.fontSize = 13;
        _label.style.unityFontStyleAndWeight = FontStyle.Bold;
        _label.style.paddingLeft = 8;
        _label.style.paddingRight = 8;
        _label.style.paddingTop = 4;
        _label.style.paddingBottom = 4;
        _label.style.borderTopWidth = 2;
        _label.style.borderRightWidth = 2;
        _label.style.borderBottomWidth = 2;
        _label.style.borderLeftWidth = 2;
        var border = new Color(0.63f, 0.53f, 0.50f);
        _label.style.borderTopColor = border;
        _label.style.borderRightColor = border;
        _label.style.borderBottomColor = border;
        _label.style.borderLeftColor = border;
        _label.style.borderTopLeftRadius = 4;
        _label.style.borderTopRightRadius = 4;
        _label.style.borderBottomLeftRadius = 4;
        _label.style.borderBottomRightRadius = 4;
        _label.style.unityTextAlign = TextAnchor.MiddleCenter;
        _label.style.whiteSpace = WhiteSpace.NoWrap;

        panelRoot.Add(_label);
    }

    /// <summary>Attach hover handlers to a slot. text may be null/empty to skip.</summary>
    public void Attach(VisualElement slot, string text)
    {
        if (slot == null || string.IsNullOrEmpty(text)) return;

        slot.tooltip = text; // Unity's built-in tooltip as a fallback
        slot.RegisterCallback<MouseEnterEvent>(evt => Show(text, evt.mousePosition));
        slot.RegisterCallback<MouseMoveEvent>(evt => Move(evt.mousePosition));
        slot.RegisterCallback<MouseLeaveEvent>(_ => Hide());
    }

    public void Show(string text, Vector2 mousePos)
    {
        if (_label == null || string.IsNullOrEmpty(text)) return;
        _label.text = text;
        _label.style.display = DisplayStyle.Flex;
        _label.BringToFront();
        Move(mousePos);
    }

    public void Hide()
    {
        if (_label != null) _label.style.display = DisplayStyle.None;
    }

    private void Move(Vector2 mousePos)
    {
        if (_label == null || _label.parent == null) return;
        Vector2 local = _label.parent.WorldToLocal(mousePos);
        _label.style.left = local.x + 14;
        _label.style.top = local.y + 14;
    }
}
