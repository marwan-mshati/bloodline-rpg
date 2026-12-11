using UnityEngine;
using UnityEngine.UIElements;

public abstract class UIControllerBase : MonoBehaviour
{
    protected VisualElement Root { get; private set; }

    private bool _bindingsInitialized;

    protected abstract UIDocument GetDocument();

    protected bool InitializeController()
    {
        UIDocument document = GetDocument();
        if (document == null)
        {
            return false;
        }

        VisualElement currentRoot = document.rootVisualElement;
        if (currentRoot == null)
        {
            return false;
        }

        bool rootChanged = !ReferenceEquals(Root, currentRoot);
        Root = currentRoot;
        CacheUIReferences();

        if (rootChanged)
        {
            _bindingsInitialized = false;
        }

        if (!_bindingsInitialized)
        {
            BindUI();
            _bindingsInitialized = true;
        }

        return true;
    }

    protected bool InitializePersistentController(int sortingOrder)
    {
        if (!InitializeController())
        {
            return false;
        }

        ApplySortingOrder(sortingOrder);
        return true;
    }

    protected void ApplySortingOrder(int sortingOrder)
    {
        UIDocument document = GetDocument();
        if (document != null)
        {
            document.sortingOrder = sortingOrder;
        }
    }

    protected virtual void CacheUIReferences()
    {
    }

    protected virtual void BindUI()
    {
    }
}
