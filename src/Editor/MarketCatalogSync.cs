using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class MarketCatalogSync
{
    private const string ItemsRoot = "Assets/Code/Inventory/Items";
    private const string MarketPath = "Assets/Code/Activites/MarketActivity/Markets/GeneralMarket.asset";
    private const string ShopDataPath = "Assets/GameUI/Market/ShopData.json";
    private const int DefaultStockQuantity = 99;

    private static readonly HashSet<string> ExcludedItemIds = new HashSet<string>
    {
        "FishingNet"
    };

    private static readonly CategorySpec[] CategorySpecs =
    {
        new CategorySpec("Seeds", "icon_seeds"),
        new CategorySpec("Bait", "icon_bait"),
        new CategorySpec("Tools", "icon_toolbox"),
        new CategorySpec("Food", "icon_food"),
        new CategorySpec("Materials", "icon_iron")
    };

    [MenuItem("Tools/Market/Sync General Market Catalog")]
    public static void SyncGeneralMarketCatalog()
    {
        MarketSO market = AssetDatabase.LoadAssetAtPath<MarketSO>(MarketPath);
        if (market == null)
        {
            Debug.LogError("[MarketCatalogSync] Could not find GeneralMarket at " + MarketPath);
            return;
        }

        Dictionary<string, List<string>> existingOrder = LoadExistingShopOrder();
        List<ItemEntry> entries = LoadItemEntries();
        Dictionary<string, List<ItemSO>> categorizedItems = BuildCategorizedItems(entries, existingOrder);

        int removedMissing = RemoveMissingMarketItems(market);
        int addedToMarket = EnsureMarketContainsItems(market, categorizedItems);
        WriteShopData(categorizedItems);

        EditorUtility.SetDirty(market);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        int shopItemCount = categorizedItems.Values.Sum(items => items.Count);
        Debug.Log("[MarketCatalogSync] Synced " + shopItemCount + " shop item ids. Added " + addedToMarket + " missing item(s) and removed " + removedMissing + " broken item reference(s) from GeneralMarket.");
    }

    private static List<ItemEntry> LoadItemEntries()
    {
        List<ItemEntry> entries = new List<ItemEntry>();
        List<string> skipped = new List<string>();

        string[] assetGuids = AssetDatabase.FindAssets("", new[] { ItemsRoot });
        foreach (string guid in assetGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                continue;

            ItemSO item = AssetDatabase.LoadAssetAtPath<ItemSO>(path);
            if (item == null)
                continue;

            if (string.IsNullOrWhiteSpace(item.id))
            {
                skipped.Add(path);
                continue;
            }

            if (ExcludedItemIds.Contains(item.id))
                continue;

            string category = GetShopCategory(item, path);
            if (string.IsNullOrEmpty(category))
                continue;

            entries.Add(new ItemEntry(item, path, category));
        }

        if (skipped.Count > 0)
        {
            Debug.LogWarning("[MarketCatalogSync] Skipped item assets with empty ids: " + string.Join(", ", skipped));
        }

        return entries;
    }

    private static string GetShopCategory(ItemSO item, string path)
    {
        if (IsMaterial(item, path))
            return "Materials";

        if (item is SeedsSO || IsUnderFolder(path, "Seeds"))
            return "Seeds";

        if (item is BaitSO || IsUnderFolder(path, "Bait"))
            return "Bait";

        if (item is ToolsSO || IsUnderFolder(path, "Tools"))
            return "Tools";

        if (item is AnimalsSO || item is ProduceSO || IsUnderFolder(path, "Animals") || IsUnderFolder(path, "Produce"))
            return "Food";

        return null;
    }

    private static bool IsMaterial(ItemSO item, string path)
    {
        return item.id.StartsWith("material_", StringComparison.OrdinalIgnoreCase) || IsUnderFolder(path, "Materials");
    }

    private static bool IsUnderFolder(string assetPath, string folderName)
    {
        return assetPath.IndexOf("/" + folderName + "/", StringComparison.OrdinalIgnoreCase) >= 0 ||
               assetPath.IndexOf("\\" + folderName + "\\", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static Dictionary<string, List<ItemSO>> BuildCategorizedItems(List<ItemEntry> entries, Dictionary<string, List<string>> existingOrder)
    {
        Dictionary<string, List<ItemSO>> categorizedItems = new Dictionary<string, List<ItemSO>>();

        foreach (CategorySpec spec in CategorySpecs)
        {
            List<ItemEntry> categoryEntries = entries
                .Where(entry => entry.Category == spec.Name)
                .GroupBy(entry => entry.Item.id)
                .Select(group => group.First())
                .ToList();

            List<string> preferredOrder;
            existingOrder.TryGetValue(spec.Name, out preferredOrder);

            categoryEntries.Sort((left, right) => CompareEntries(left, right, preferredOrder));
            categorizedItems[spec.Name] = categoryEntries.Select(entry => entry.Item).ToList();
        }

        return categorizedItems;
    }

    private static int CompareEntries(ItemEntry left, ItemEntry right, List<string> preferredOrder)
    {
        int leftIndex = GetPreferredIndex(left.Item.id, preferredOrder);
        int rightIndex = GetPreferredIndex(right.Item.id, preferredOrder);

        if (leftIndex != rightIndex)
            return leftIndex.CompareTo(rightIndex);

        int nameCompare = string.Compare(GetSortName(left.Item), GetSortName(right.Item), StringComparison.OrdinalIgnoreCase);
        if (nameCompare != 0)
            return nameCompare;

        return string.Compare(left.Path, right.Path, StringComparison.OrdinalIgnoreCase);
    }

    private static int GetPreferredIndex(string itemId, List<string> preferredOrder)
    {
        if (preferredOrder == null)
            return int.MaxValue;

        int index = preferredOrder.IndexOf(itemId);
        return index >= 0 ? index : int.MaxValue;
    }

    private static string GetSortName(ItemSO item)
    {
        return string.IsNullOrWhiteSpace(item.itemName) ? item.id : item.itemName;
    }

    private static int EnsureMarketContainsItems(MarketSO market, Dictionary<string, List<ItemSO>> categorizedItems)
    {
        if (market.itemsForSale == null)
            market.itemsForSale = new List<MarketItem>();

        HashSet<ItemSO> existingItems = new HashSet<ItemSO>();
        foreach (MarketItem marketItem in market.itemsForSale)
        {
            if (marketItem != null && marketItem.itemSO != null)
                existingItems.Add(marketItem.itemSO);
        }

        int added = 0;
        foreach (ItemSO item in categorizedItems.Values.SelectMany(items => items))
        {
            if (item == null || existingItems.Contains(item))
                continue;

            market.itemsForSale.Add(new MarketItem
            {
                itemSO = item,
                price = Mathf.Max(1, item.buyPrice),
                stockQuantity = DefaultStockQuantity,
                soldOut = false
            });

            existingItems.Add(item);
            added++;
        }

        return added;
    }

    private static int RemoveMissingMarketItems(MarketSO market)
    {
        if (market.itemsForSale == null)
        {
            market.itemsForSale = new List<MarketItem>();
            return 0;
        }

        return market.itemsForSale.RemoveAll(item => item == null || item.itemSO == null);
    }

    private static Dictionary<string, List<string>> LoadExistingShopOrder()
    {
        Dictionary<string, List<string>> existingOrder = new Dictionary<string, List<string>>();
        if (!File.Exists(ShopDataPath))
            return existingOrder;

        ShopDataWrapper existingData = JsonUtility.FromJson<ShopDataWrapper>(File.ReadAllText(ShopDataPath));
        if (existingData == null || existingData.categories == null)
            return existingOrder;

        foreach (CategoryData category in existingData.categories)
        {
            if (category == null || string.IsNullOrEmpty(category.categoryName))
                continue;

            existingOrder[category.categoryName] = category.itemIds ?? new List<string>();
        }

        return existingOrder;
    }

    private static void WriteShopData(Dictionary<string, List<ItemSO>> categorizedItems)
    {
        ShopDataWrapper wrapper = new ShopDataWrapper
        {
            categories = new List<CategoryData>()
        };

        foreach (CategorySpec spec in CategorySpecs)
        {
            List<ItemSO> items;
            categorizedItems.TryGetValue(spec.Name, out items);

            wrapper.categories.Add(new CategoryData
            {
                categoryName = spec.Name,
                iconName = spec.IconName,
                itemIds = items == null ? new List<string>() : items.Select(item => item.id).ToList()
            });
        }

        File.WriteAllText(ShopDataPath, JsonUtility.ToJson(wrapper, true) + Environment.NewLine);
    }

    private sealed class CategorySpec
    {
        public readonly string Name;
        public readonly string IconName;

        public CategorySpec(string name, string iconName)
        {
            Name = name;
            IconName = iconName;
        }
    }

    private sealed class ItemEntry
    {
        public readonly ItemSO Item;
        public readonly string Path;
        public readonly string Category;

        public ItemEntry(ItemSO item, string path, string category)
        {
            Item = item;
            Path = path;
            Category = category;
        }
    }
}
