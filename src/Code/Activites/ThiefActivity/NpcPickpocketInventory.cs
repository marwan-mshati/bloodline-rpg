using System.Collections.Generic;
using UnityEngine;
using Sirenix.OdinInspector;
using C__Classes.Activites;

public class NpcPickpocketInventory : MonoBehaviour, IStealableInventory
{
    [Header("Database")]
    public ItemDatabaseSO itemDatabase;

    [Header("Pickpocket Slots")]
    public int slotCount = 5;
    [SerializeField, Min(2)] private int minimumFilledSlots = 2;

    [Header("Slot Fill Chances")]
    [Tooltip("Probability that each slot will have something (0-1)")]
    public float[] slotFillChances = new float[] { 0.95f, 0.80f, 0.65f, 0.45f, 0.25f };

    [Header("Coins")]
    [Range(0f, 1f)] public float coinChance = 0.35f;
    public int minCoins = 5;
    public int maxCoins = 30;

    [Header("Uniqueness Rules")]
    public bool preventDuplicateItems = true;
    public bool allowCoinsOnlyOnce = true;

    [ShowInInspector, ReadOnly]
    private StealableEntry[] entries;

    [ShowInInspector, ReadOnly]
    private NpcStealTier detectedTier = NpcStealTier.Tier1;

    private bool tierResolved;
    private const int HighestSupportedRarity = 4;
    private static readonly int[] Tier1RarityWeights = { 70, 18, 8, 3, 1 };
    private static readonly int[] Tier2RarityWeights = { 38, 30, 18, 10, 4 };
    private static readonly int[] Tier3RarityWeights = { 16, 24, 30, 20, 10 };

    public NpcStealTier CurrentTier
    {
        get
        {
            EnsureTierResolved();
            return detectedTier;
        }
    }

    public int RequiredStealingLevel => StealingProgression.GetRequiredLevelForNpcTier(CurrentTier);
    public bool IsRestrictedTarget => CurrentTier == NpcStealTier.Restricted;
    public bool IsUnlockedForLevel(int stealingLevel) => StealingProgression.CanPickpocketNpcTier(CurrentTier, stealingLevel);

    private void Awake()
    {
        EnsureTierResolved();
        GenerateEntries();
    }

    private void OnValidate()
    {
        tierResolved = false;
        EnsureTierResolved();
    }

    [Button("Generate Entries")]
    public void GenerateEntries()
    {
        EnsureTierResolved();
        if (slotCount < 2) slotCount = 5;
        minimumFilledSlots = Mathf.Clamp(minimumFilledSlots, 2, slotCount);

        entries = new StealableEntry[slotCount];

        if (IsRestrictedTarget)
            return;

        if (itemDatabase == null || itemDatabase.allItems == null || itemDatabase.allItems.Count == 0)
        {
            Debug.LogWarning($"[NpcPickpocketInventory] {name}: ItemDatabase missing or empty.");
            return;
        }

        HashSet<ItemSO> usedItems = new HashSet<ItemSO>();
        bool coinsUsed = false;
        int accessibleRequirement = RequiredStealingLevel;
        int guaranteedSlots = Mathf.Min(slotCount, minimumFilledSlots);

        for (int i = 0; i < guaranteedSlots; i++)
        {
            entries[i] = CreateRandomEntry(usedItems, ref coinsUsed, accessibleRequirement, true);
        }

        for (int i = guaranteedSlots; i < slotCount; i++)
        {
            float fillChance = i < slotFillChances.Length ? slotFillChances[i] : 0.25f;

            if (Random.value > fillChance)
            {
                entries[i] = null;
                continue;
            }

            entries[i] = CreateRandomEntry(usedItems, ref coinsUsed);
        }

        EnsureMinimumFilledSlots(usedItems, ref coinsUsed, accessibleRequirement);
        PrintEntries();
    }

    [Button("Generate Tutorial Entries")]
    public void GenerateTutorialEntries()
    {
        EnsureTierResolved();
        if (slotCount < 5) slotCount = 5;

        entries = new StealableEntry[slotCount];

        if (itemDatabase == null || itemDatabase.allItems == null || itemDatabase.allItems.Count == 0)
        {
            Debug.LogWarning($"[NpcPickpocketInventory] {name}: ItemDatabase missing or empty.");
            return;
        }

        HashSet<ItemSO> usedItems = new HashSet<ItemSO>();
        bool coinsUsed = false;

        for (int i = 0; i < slotCount; i++)
        {
            bool tryCoins = Random.value < coinChance;

            if (tryCoins && (!allowCoinsOnlyOnce || !coinsUsed))
            {
                entries[i] = new StealableEntry
                {
                    coins = Random.Range(minCoins, maxCoins + 1)
                };
                coinsUsed = true;
                continue;
            }

            ItemSO picked = PickUniqueItem(usedItems);
            if (picked == null)
                picked = itemDatabase.allItems[Random.Range(0, itemDatabase.allItems.Count)];

            if (picked != null)
            {
                entries[i] = new StealableEntry
                {
                    item = picked,
                    requiredStealingLevel = 1
                };
                if (preventDuplicateItems) usedItems.Add(picked);
                continue;
            }

            entries[i] = new StealableEntry
            {
                coins = Random.Range(minCoins, maxCoins + 1)
            };
            coinsUsed = true;
        }

        PrintEntries();
    }

    private void EnsureMinimumFilledSlots(HashSet<ItemSO> usedItems, ref bool coinsUsed, int accessibleRequirement)
    {
        int targetFilledSlots = Mathf.Min(slotCount, minimumFilledSlots);
        int filledCount = CountFilledSlots();
        if (filledCount >= targetFilledSlots)
            return;

        for (int i = 0; i < entries.Length && filledCount < targetFilledSlots; i++)
        {
            if (entries[i] != null)
                continue;

            entries[i] = CreateRandomEntry(usedItems, ref coinsUsed, accessibleRequirement, true);
            if (entries[i] == null)
                entries[i] = CreateRandomEntry(usedItems, ref coinsUsed);

            if (entries[i] != null)
                filledCount++;
        }
    }

    private StealableEntry CreateRandomEntry(HashSet<ItemSO> usedItems, ref bool coinsUsed, int maxRequiredLevel = int.MaxValue, bool preferItem = false)
    {
        if (!preferItem)
        {
            bool tryCoins = Random.value < coinChance;
            if (tryCoins && (!allowCoinsOnlyOnce || !coinsUsed))
            {
                coinsUsed = true;
                return CreateCoinEntry();
            }
        }

        StealableEntry weightedItem = CreateWeightedItemEntry(usedItems, maxRequiredLevel);
        if (weightedItem != null)
            return weightedItem;

        if (!coinsUsed || !allowCoinsOnlyOnce)
        {
            coinsUsed = true;
            return CreateCoinEntry();
        }

        return maxRequiredLevel < int.MaxValue
            ? CreateWeightedItemEntry(usedItems)
            : null;
    }

    private StealableEntry CreateWeightedItemEntry(HashSet<ItemSO> usedItems, int maxRequiredLevel = int.MaxValue)
    {
        ItemSO picked = PickWeightedItem(usedItems, maxRequiredLevel);
        if (picked == null)
            return null;

        if (preventDuplicateItems)
            usedItems.Add(picked);

        return CreateItemEntry(picked);
    }

    private StealableEntry CreateCoinEntry()
    {
        return new StealableEntry
        {
            coins = Random.Range(minCoins, maxCoins + 1)
        };
    }

    private StealableEntry CreateItemEntry(ItemSO item)
    {
        if (item == null)
            return null;

        return new StealableEntry
        {
            item = item,
            requiredStealingLevel = StealingProgression.GetRequiredLevelForItem(item)
        };
    }

    private ItemSO PickWeightedItem(HashSet<ItemSO> usedItems, int maxRequiredLevel = int.MaxValue)
    {
        if (itemDatabase == null || itemDatabase.allItems == null || itemDatabase.allItems.Count == 0)
            return null;

        Dictionary<int, List<ItemSO>> buckets = BuildRarityBuckets(usedItems, maxRequiredLevel);
        if (buckets.Count == 0)
            return null;

        int[] rarityWeights = GetRarityWeightsForTier(CurrentTier);
        int totalWeight = 0;
        List<int> availableRarities = new List<int>();

        for (int rarity = 0; rarity <= HighestSupportedRarity; rarity++)
        {
            if (!buckets.TryGetValue(rarity, out List<ItemSO> bucket) || bucket.Count == 0)
                continue;

            int weight = rarityWeights[rarity];
            if (weight <= 0)
                continue;

            availableRarities.Add(rarity);
            totalWeight += weight;
        }

        if (totalWeight <= 0)
            return null;

        int roll = Random.Range(0, totalWeight);
        int runningWeight = 0;
        int chosenRarity = availableRarities[0];

        for (int i = 0; i < availableRarities.Count; i++)
        {
            int rarity = availableRarities[i];
            runningWeight += rarityWeights[rarity];
            if (roll < runningWeight)
            {
                chosenRarity = rarity;
                break;
            }
        }

        List<ItemSO> chosenBucket = buckets[chosenRarity];
        return chosenBucket[Random.Range(0, chosenBucket.Count)];
    }

    private Dictionary<int, List<ItemSO>> BuildRarityBuckets(HashSet<ItemSO> usedItems, int maxRequiredLevel)
    {
        Dictionary<int, List<ItemSO>> buckets = new Dictionary<int, List<ItemSO>>();

        for (int i = 0; i < itemDatabase.allItems.Count; i++)
        {
            ItemSO candidate = itemDatabase.allItems[i];
            if (candidate == null)
                continue;

            if (preventDuplicateItems && usedItems.Contains(candidate))
                continue;

            int requiredLevel = StealingProgression.GetRequiredLevelForItem(candidate);
            if (requiredLevel > maxRequiredLevel)
                continue;

            int rarity = Mathf.Clamp(candidate.rarity, 0, HighestSupportedRarity);
            if (!buckets.TryGetValue(rarity, out List<ItemSO> bucket))
            {
                bucket = new List<ItemSO>();
                buckets.Add(rarity, bucket);
            }

            bucket.Add(candidate);
        }

        return buckets;
    }

    private static int[] GetRarityWeightsForTier(NpcStealTier tier)
    {
        return tier switch
        {
            NpcStealTier.Tier3 => Tier3RarityWeights,
            NpcStealTier.Tier2 => Tier2RarityWeights,
            _ => Tier1RarityWeights
        };
    }

    private void EnsureTierResolved()
    {
        if (tierResolved)
            return;

        detectedTier = ResolveTierFromCharacter();
        tierResolved = true;
    }

    private NpcStealTier ResolveTierFromCharacter()
    {
        if (TryResolveTierFromName(gameObject.name, out NpcStealTier tier))
            return tier;

        if (transform.root != null && TryResolveTierFromName(transform.root.name, out tier))
            return tier;

        Transform[] transforms = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            if (TryResolveTierFromName(transforms[i].name, out tier))
                return tier;
        }

        return NpcStealTier.Tier1;
    }

    private static bool TryResolveTierFromName(string candidateName, out NpcStealTier tier)
    {
        tier = NpcStealTier.Tier1;

        if (string.IsNullOrWhiteSpace(candidateName))
            return false;

        string normalizedName = candidateName.ToLowerInvariant();

        if (normalizedName.Contains("soldier_male") ||
            (normalizedName.Contains("soldier") && normalizedName.Contains("male") && !normalizedName.Contains("female")))
        {
            tier = NpcStealTier.Restricted;
            return true;
        }

        if (normalizedName.Contains("upperclass") ||
            normalizedName.Contains("leader") ||
            normalizedName.Contains("politician"))
        {
            tier = NpcStealTier.Tier3;
            return true;
        }

        if (normalizedName.Contains("captain") ||
            (normalizedName.Contains("soldier") && normalizedName.Contains("female")))
        {
            tier = NpcStealTier.Tier2;
            return true;
        }

        if (normalizedName.Contains("farmer") || normalizedName.Contains("worker"))
        {
            tier = NpcStealTier.Tier1;
            return true;
        }

        return false;
    }

    private int CountFilledSlots()
    {
        int count = 0;
        if (entries == null) return 0;

        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i] != null && (entries[i].IsCoins || entries[i].item != null))
                count++;
        }
        return count;
    }

    private ItemSO PickUniqueItem(HashSet<ItemSO> usedItems)
    {
        if (itemDatabase == null || itemDatabase.allItems == null || itemDatabase.allItems.Count == 0)
            return null;

        if (!preventDuplicateItems)
            return itemDatabase.allItems[Random.Range(0, itemDatabase.allItems.Count)];

        for (int attempt = 0; attempt < 60; attempt++)
        {
            ItemSO candidate = itemDatabase.allItems[Random.Range(0, itemDatabase.allItems.Count)];
            if (candidate == null)
                continue;

            if (!usedItems.Contains(candidate))
                return candidate;
        }

        return null;
    }

    public bool HasAnyStealableEntries(int stealingLevel)
    {
        if (!IsUnlockedForLevel(stealingLevel))
            return false;

        if (entries == null)
            return false;

        for (int i = 0; i < entries.Length; i++)
        {
            StealableEntry entry = entries[i];
            if (entry == null || (!entry.IsCoins && entry.item == null))
                continue;

            if (StealingProgression.IsEntryUnlocked(entry, stealingLevel))
                return true;
        }

        return false;
    }

    [Button("Print Entries")]
    public void PrintEntries()
    {
        if (entries == null || entries.Length == 0)
        {
            Debug.Log($"[NpcPickpocketInventory] {name}: No pocket slots.");
            return;
        }

        for (int i = 0; i < entries.Length; i++)
        {
            string label = entries[i] == null ? "Empty" : entries[i].DisplayName;
            //Debug.Log($"[NpcPickpocketInventory] Slot {i + 1}: {label}");
        }
    }

    public int SlotCount => entries != null ? entries.Length : slotCount;

    public StealableEntry GetEntry(int index)
    {
        if (entries == null) return null;
        if (index < 0 || index >= entries.Length) return null;
        return entries[index];
    }

    public bool HasAnything()
    {
        if (entries == null) return false;

        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i] != null && (entries[i].IsCoins || entries[i].item != null))
                return true;
        }
        return false;
    }

    public bool TryStealByIndex(int index, out StealableEntry stolen)
    {
        stolen = null;

        if (entries == null || entries.Length == 0)
            return false;

        if (index < 0 || index >= entries.Length)
            return false;

        StealableEntry slot = entries[index];
        if (slot == null || (!slot.IsCoins && slot.item == null))
        {
            Debug.Log($"[NpcPickpocketInventory] {name}: Slot {index + 1} is empty.");
            return false;
        }

        stolen = slot;
        entries[index] = null;

        //Debug.Log($"[NpcPickpocketInventory] {name}: Stolen {stolen.DisplayName} from slot {index + 1} (slot now empty).");
        return true;
    }
}
