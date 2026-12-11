using UnityEngine.UIElements;

public abstract class UIPopupController : UIControllerBase
{
    protected virtual int OpenSortingOrder => UILayer.Modal;
    protected virtual int ClosedSortingOrder => UILayer.Hidden;
    protected virtual bool DisableGameObjectWhenClosed => true;

    protected abstract VisualElement PopupRoot { get; }

    protected bool IsPopupOpen { get; private set; }

    protected void InitializePopupController()
    {
        if (!InitializeController())
        {
            return;
        }

        SetPopupVisibility(false);
        ApplySortingOrder(ClosedSortingOrder);
        IsPopupOpen = false;
    }

    protected void InitializePopupClosedState()
    {
        InitializePopupController();

        if (DisableGameObjectWhenClosed)
        {
            gameObject.SetActive(false);
        }
    }

    protected void OpenPopup()
    {
        if (DisableGameObjectWhenClosed && !gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        if (!InitializeController())
        {
            return;
        }

        SetPopupVisibility(true);
        ApplySortingOrder(OpenSortingOrder);
        IsPopupOpen = true;
        OnPopupOpened();
    }

    protected void ClosePopup()
    {
        if (!InitializeController())
        {
            return;
        }

        OnPopupClosing();
        SetPopupVisibility(false);
        ApplySortingOrder(ClosedSortingOrder);
        IsPopupOpen = false;

        if (DisableGameObjectWhenClosed)
        {
            gameObject.SetActive(false);
        }
    }

    protected virtual void OnPopupOpened()
    {
    }

    protected virtual void OnPopupClosing()
    {
    }

    private void SetPopupVisibility(bool visible)
    {
        if (PopupRoot != null)
        {
            PopupRoot.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
