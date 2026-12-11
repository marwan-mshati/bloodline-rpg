using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using C__Classes.Activites;

public static class HouseInteriorSetup
{
    private const string RespawnPointName = "RespawnPoint";

    [MenuItem("Tools/Houses/Setup Interiors For All Houses")]
    public static void SetupInteriorsForAllHouses()
    {
        HouseMarketAction market = Object.FindFirstObjectByType<HouseMarketAction>(FindObjectsInactive.Include);
        if (market == null)
        {
            EditorUtility.DisplayDialog("House Interior Setup",
                "Could not find a HouseMarketAction in the open scene. Open the scene with the market first.", "OK");
            return;
        }

        // Use the market's own purchase list as the authoritative set of houses to wire — keeps the
        // editor and runtime in sync forever, even if the discovery filter changes later.
        HousePurchaseOffer[] offers = market.GetPurchaseOffers();
        if (offers == null || offers.Length == 0)
        {
            EditorUtility.DisplayDialog("House Interior Setup",
                "HouseMarketAction returned no houses. Check that Preset_Houses_Group exists in the scene.", "OK");
            return;
        }

        Transform defaultHouse = ResolveDefaultHouse(offers, market.defaultOwnedHouseName);

        BedActivityAction sourceBed = FindSourceBed(defaultHouse);
        StashActivityAction sourceStash = FindSourceStash(defaultHouse);

        if (sourceBed == null && sourceStash == null)
        {
            EditorUtility.DisplayDialog("House Interior Setup",
                "Could not find any BedActivityAction or StashActivityAction in the scene to clone. " +
                "Make sure SleepingActivity and StashActivity exist in the hierarchy.", "OK");
            return;
        }

        // Make sure the source instances are wired to the default house — this is the spawn house's pair.
        if (defaultHouse != null)
        {
            if (sourceBed != null && sourceBed.ownerHouse == null)
            {
                Undo.RecordObject(sourceBed, "Wire source bed to default house");
                sourceBed.ownerHouse = defaultHouse;
                EditorUtility.SetDirty(sourceBed);
            }
            if (sourceStash != null && sourceStash.ownerHouse == null)
            {
                Undo.RecordObject(sourceStash, "Wire source stash to default house");
                sourceStash.ownerHouse = defaultHouse;
                EditorUtility.SetDirty(sourceStash);
            }
        }

        int bedsAdded = 0;
        int stashesAdded = 0;
        int respawnsAdded = 0;
        int housesProcessed = 0;
        int buyableCount = 0;
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Setup House Interiors");

        Vector3 bedOffset = (sourceBed != null && defaultHouse != null)
            ? sourceBed.transform.position - defaultHouse.position
            : Vector3.zero;
        Vector3 stashOffset = (sourceStash != null && defaultHouse != null)
            ? sourceStash.transform.position - defaultHouse.position
            : Vector3.zero;

        for (int i = 0; i < offers.Length; i++)
        {
            Transform house = offers[i].houseTransform;
            if (house == null) continue;
            if (house == defaultHouse) continue; // default house already has bed/stash/respawn manually

            buyableCount++;
            housesProcessed++;

            if (sourceBed != null && !HasBedFor(house))
            {
                DuplicateBed(sourceBed, house, house.position + bedOffset);
                bedsAdded++;
            }

            if (sourceStash != null && !HasStashFor(house))
            {
                DuplicateStash(sourceStash, house, house.position + stashOffset);
                stashesAdded++;
            }

            if (FindRespawnChild(house) == null)
            {
                CreateRespawnPoint(house);
                respawnsAdded++;
            }
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log($"[HouseInteriorSetup] Buyable houses: {buyableCount} (plus 1 default). " +
                  $"Added {bedsAdded} beds, {stashesAdded} stashes, {respawnsAdded} respawn points.");

        EditorUtility.DisplayDialog("House Interior Setup",
            $"Done.\n\nBuyable houses processed: {housesProcessed}\n" +
            $"Beds added: {bedsAdded}\nStashes added: {stashesAdded}\nRespawn points added: {respawnsAdded}\n\n" +
            "Bed/stash duplicates are inactive at scene root, linked to their house via ownerHouse. " +
            "RespawnPoint is a child of each house — adjust its position in the editor.",
            "OK");
    }

    private static Transform ResolveDefaultHouse(HousePurchaseOffer[] offers, string defaultName)
    {
        for (int i = 0; i < offers.Length; i++)
        {
            if (offers[i].houseTransform != null && offers[i].houseTransform.name == defaultName)
                return offers[i].houseTransform;
        }
        return null;
    }

    private static BedActivityAction FindSourceBed(Transform defaultHouse)
    {
        BedActivityAction[] beds = Object.FindObjectsByType<BedActivityAction>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        if (defaultHouse != null)
        {
            for (int i = 0; i < beds.Length; i++)
                if (beds[i].ownerHouse == defaultHouse) return beds[i];
        }

        for (int i = 0; i < beds.Length; i++)
            if (beds[i].ownerHouse == null) return beds[i];

        return beds.Length > 0 ? beds[0] : null;
    }

    private static StashActivityAction FindSourceStash(Transform defaultHouse)
    {
        StashActivityAction[] stashes = Object.FindObjectsByType<StashActivityAction>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        if (defaultHouse != null)
        {
            for (int i = 0; i < stashes.Length; i++)
                if (stashes[i].ownerHouse == defaultHouse) return stashes[i];
        }

        for (int i = 0; i < stashes.Length; i++)
            if (stashes[i].ownerHouse == null) return stashes[i];

        return stashes.Length > 0 ? stashes[0] : null;
    }

    private static bool HasBedFor(Transform house)
    {
        BedActivityAction[] beds = Object.FindObjectsByType<BedActivityAction>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < beds.Length; i++)
            if (beds[i].ownerHouse == house) return true;
        return false;
    }

    private static bool HasStashFor(Transform house)
    {
        StashActivityAction[] stashes = Object.FindObjectsByType<StashActivityAction>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < stashes.Length; i++)
            if (stashes[i].ownerHouse == house) return true;
        return false;
    }

    private static Transform FindRespawnChild(Transform house)
    {
        for (int i = 0; i < house.childCount; i++)
        {
            Transform c = house.GetChild(i);
            if (c.name == RespawnPointName) return c;
        }
        return null;
    }

    private static void DuplicateBed(BedActivityAction source, Transform house, Vector3 worldPos)
    {
        GameObject copy = Object.Instantiate(source.gameObject, source.transform.parent);
        copy.name = $"{source.gameObject.name} ({house.name})";
        copy.transform.position = worldPos;
        copy.transform.rotation = source.transform.rotation;
        copy.SetActive(false);

        BedActivityAction bed = copy.GetComponent<BedActivityAction>();
        if (bed != null) bed.ownerHouse = house;

        Undo.RegisterCreatedObjectUndo(copy, "Duplicate Bed");
    }

    private static void DuplicateStash(StashActivityAction source, Transform house, Vector3 worldPos)
    {
        GameObject copy = Object.Instantiate(source.gameObject, source.transform.parent);
        copy.name = $"{source.gameObject.name} ({house.name})";
        copy.transform.position = worldPos;
        copy.transform.rotation = source.transform.rotation;
        copy.SetActive(false);

        StashActivityAction stash = copy.GetComponent<StashActivityAction>();
        if (stash != null) stash.ownerHouse = house;

        Undo.RegisterCreatedObjectUndo(copy, "Duplicate Stash");
    }

    private static void CreateRespawnPoint(Transform house)
    {
        GameObject respawn = new GameObject(RespawnPointName);
        respawn.transform.SetParent(house, false);
        respawn.transform.localPosition = Vector3.zero;
        respawn.transform.localRotation = Quaternion.identity;
        Undo.RegisterCreatedObjectUndo(respawn, "Create RespawnPoint");
    }
}
