using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

public class MarketItemUI : MonoBehaviour, IPointerClickHandler
{
    public Image icon;
    // public TextMeshProUGUI priceText;    // optional
    // public TextMeshProUGUI stockText;    // optional

    [HideInInspector] public int marketIndex;
    private MarketUIManager ui;

    public void Setup(MarketUIManager uiManager, int index, Sprite sprite, int price, int stock)
    {
        ui = uiManager;
        marketIndex = index;

        if (icon != null)
            icon.sprite = sprite;

        // if (priceText != null)
        //     priceText.text = price.ToString();

        // if (stockText != null)
        //     stockText.text = stock.ToString();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        ui?.SelectItem(marketIndex);
    }
}
