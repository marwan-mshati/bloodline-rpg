using UnityEngine;
using UnityEditor;
using C__Classes.Activites;

public static class CartPrefabSetup
{
    [MenuItem("Tools/Setup Cart Prefab")]
    public static void SetupCartPrefab()
    {
        string prefabPath = "Assets/Prefabs/Activites/Cart (3).prefab";
        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
        if (prefabRoot == null)
        {
            Debug.LogError("[CartSetup] Could not load Cart (3).prefab");
            return;
        }

        // ── 1. Clean up physics on root children that conflict with CharacterController ──
        // Remove Rigidbodies and HingeJoints from GrabPoint (we won't need it)
        Transform grabPoint = prefabRoot.transform.Find("GrabPoint");
        if (grabPoint != null)
        {
            Object.DestroyImmediate(grabPoint.gameObject);
            Debug.Log("[CartSetup] Removed GrabPoint (no longer needed).");
        }

        // ── 2. Add CharacterController to root ──
        CharacterController cc = prefabRoot.GetComponent<CharacterController>();
        if (cc == null)
        {
            cc = prefabRoot.AddComponent<CharacterController>();
            cc.height = 1.2f;
            cc.radius = 0.5f;
            cc.center = new Vector3(0f, 0.6f, 0f);
            cc.slopeLimit = 30f;
            cc.stepOffset = 0.3f;
            Debug.Log("[CartSetup] Added CharacterController to root.");
        }

        // ── 3. Add CartController to root ──
        CartController cartCtrl = prefabRoot.GetComponent<CartController>();
        if (cartCtrl == null)
        {
            cartCtrl = prefabRoot.AddComponent<CartController>();
            Debug.Log("[CartSetup] Added CartController to root.");
        }

        // ── 4. Create HandlePoint (where the player stands while pushing) ──
        Transform handlePoint = prefabRoot.transform.Find("HandlePoint");
        if (handlePoint == null)
        {
            GameObject hpObj = new GameObject("HandlePoint");
            hpObj.transform.SetParent(prefabRoot.transform);
            hpObj.transform.localPosition = new Vector3(0f, 0f, -1.3f);
            hpObj.transform.localRotation = Quaternion.identity;
            handlePoint = hpObj.transform;
            Debug.Log("[CartSetup] Created HandlePoint.");
        }

        // ── 5. Create DismountPoint ──
        Transform dismountPoint = prefabRoot.transform.Find("DismountPoint");
        if (dismountPoint == null)
        {
            GameObject dpObj = new GameObject("DismountPoint");
            dpObj.transform.SetParent(prefabRoot.transform);
            dpObj.transform.localPosition = new Vector3(1f, 0f, -1.5f);
            dpObj.transform.localRotation = Quaternion.identity;
            dismountPoint = dpObj.transform;
            Debug.Log("[CartSetup] Created DismountPoint.");
        }

        // Wire up CartController serialized fields via SerializedObject
        SerializedObject so = new SerializedObject(cartCtrl);
        so.FindProperty("handlePoint").objectReferenceValue = handlePoint;
        so.FindProperty("dismountPoint").objectReferenceValue = dismountPoint;
        so.ApplyModifiedProperties();

        // ── 6. Set up the Handle child as the interaction trigger ──
        // Find the Handle - it's a child of the nested SM_Prop_Cart_02 prefab instance
        Transform handleTransform = FindChildRecursive(prefabRoot.transform, "Handle");
        if (handleTransform != null)
        {
            GameObject handleObj = handleTransform.gameObject;

            // Remove the old broken MonoBehaviour (Rideable with missing script)
            MonoBehaviour[] monos = handleObj.GetComponents<MonoBehaviour>();
            foreach (var mono in monos)
            {
                if (mono == null || mono is Rideable)
                {
                    Object.DestroyImmediate(mono);
                    Debug.Log("[CartSetup] Removed old script from Handle.");
                }
            }

            // Make the BoxCollider a trigger for ActivityPoint detection
            BoxCollider handleCollider = handleObj.GetComponent<BoxCollider>();
            if (handleCollider != null)
            {
                handleCollider.isTrigger = true;
                handleCollider.size = new Vector3(1.5f, 1.5f, 1.5f);
                handleCollider.center = Vector3.zero;
            }

            // Add ActivityPoint
            ActivityPoint ap = handleObj.GetComponent<ActivityPoint>();
            if (ap == null)
            {
                ap = handleObj.AddComponent<ActivityPoint>();
                SerializedObject apSO = new SerializedObject(ap);
                apSO.FindProperty("maxDistanceFromCenter").floatValue = 2.5f;
                apSO.FindProperty("minDistanceFromCenter").floatValue = 1f;
                apSO.ApplyModifiedProperties();
                Debug.Log("[CartSetup] Added ActivityPoint to Handle.");
            }

            // Add CartActivityAction
            CartActivityAction caa = handleObj.GetComponent<CartActivityAction>();
            if (caa == null)
            {
                caa = handleObj.AddComponent<CartActivityAction>();
                SerializedObject caaSO = new SerializedObject(caa);
                caaSO.FindProperty("cartController").objectReferenceValue = cartCtrl;
                caaSO.FindProperty("handleZone").objectReferenceValue = handleTransform;
                caaSO.FindProperty("handleInteractDistance").floatValue = 2.5f;
                caaSO.ApplyModifiedProperties();
                Debug.Log("[CartSetup] Added CartActivityAction to Handle.");
            }

            // Make sure the Handle's tag is set so the player trigger works
            // ActivityPoint uses OnTriggerEnter with tag checks
            // The player has tag "Player", so the collider just needs to be a trigger
        }
        else
        {
            Debug.LogWarning("[CartSetup] Could not find Handle child. You may need to create an interaction trigger manually.");
        }

        // ── 7. Clean up physics on nested model that conflict with CharacterController ──
        // The SM_Prop_Cart_02 model has Rigidbodies and HingeJoints - make them kinematic
        // so they don't fight the CharacterController
        Rigidbody[] rbs = prefabRoot.GetComponentsInChildren<Rigidbody>();
        foreach (var rb in rbs)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        HingeJoint[] joints = prefabRoot.GetComponentsInChildren<HingeJoint>();
        foreach (var joint in joints)
        {
            Object.DestroyImmediate(joint);
        }
        Debug.Log($"[CartSetup] Made {rbs.Length} Rigidbodies kinematic, removed {joints.Length} HingeJoints.");

        // ── 8. Save the prefab ──
        PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
        PrefabUtility.UnloadPrefabContents(prefabRoot);

        Debug.Log("[CartSetup] Cart prefab setup complete! Now add CartInventoryUI to the GameUI prefab.");
    }

    [MenuItem("Tools/Setup Cart Inventory UI on GameUI")]
    public static void SetupCartInventoryUI()
    {
        string gameUIPath = "Assets/GameUI.prefab";
        GameObject gameUI = PrefabUtility.LoadPrefabContents(gameUIPath);
        if (gameUI == null)
        {
            Debug.LogError("[CartSetup] Could not load GameUI.prefab");
            return;
        }

        // Check if CartInventoryUI already exists
        Transform existing = gameUI.transform.Find("CartInventoryUI");
        if (existing != null)
        {
            Debug.Log("[CartSetup] CartInventoryUI already exists on GameUI.");
            PrefabUtility.UnloadPrefabContents(gameUI);
            return;
        }

        // Create CartInventoryUI child
        GameObject cartUI = new GameObject("CartInventoryUI");
        cartUI.transform.SetParent(gameUI.transform);
        cartUI.layer = 5; // UI layer

        // Add UIDocument
        var uiDoc = cartUI.AddComponent<UnityEngine.UIElements.UIDocument>();

        // Load the UXML asset
        var uxmlAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>(
            "Assets/GameUI/CartInventory/CartInventory.uxml");
        if (uxmlAsset != null)
        {
            SerializedObject docSO = new SerializedObject(uiDoc);
            docSO.FindProperty("sourceAsset").objectReferenceValue = uxmlAsset;
            docSO.ApplyModifiedProperties();
        }
        else
        {
            Debug.LogWarning("[CartSetup] Could not find CartInventory.uxml. Assign it manually in the UIDocument.");
        }

        // Add CartInventoryUIController
        var controller = cartUI.AddComponent<CartInventoryUIController>();
        SerializedObject ctrlSO = new SerializedObject(controller);
        ctrlSO.FindProperty("uiDoc").objectReferenceValue = uiDoc;
        ctrlSO.FindProperty("slotCount").intValue = 20;

        // Try to find the GameManager reference (same pattern as StashUI)
        GameObject gmObj = FindChildRecursive(gameUI.transform, "GameManager")?.gameObject;
        if (gmObj != null)
        {
            ctrlSO.FindProperty("GameManagerOBJ").objectReferenceValue = gmObj;
        }
        ctrlSO.ApplyModifiedProperties();

        // Add AudioSource
        cartUI.AddComponent<AudioSource>();

        // Save
        PrefabUtility.SaveAsPrefabAsset(gameUI, gameUIPath);
        PrefabUtility.UnloadPrefabContents(gameUI);

        Debug.Log("[CartSetup] CartInventoryUI added to GameUI prefab! Assign GameManagerOBJ reference if it wasn't auto-found.");
    }

    private static Transform FindChildRecursive(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name) return child;
            Transform found = FindChildRecursive(child, name);
            if (found != null) return found;
        }
        return null;
    }
}
