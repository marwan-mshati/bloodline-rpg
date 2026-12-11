using UnityEngine;
using C__Classes.PlayerAttributes;

namespace C__Classes.Activites
{
    public enum NpcStealTier
    {
        Restricted = 0,
        Tier1 = 1,
        Tier2 = 2,
        Tier3 = 3
    }

    public static class StealingProgression
    {
        private const string SkillName = "Stealing";
        private const string IdPatience = "patience_1770756450481";
        private const string IdFocus = "focus_1770756470225";
        private const string IdAwareness = "awareness_1800000000002";

        public const int MaxStealingLevel = 6;

        public static int GetStealingLevel()
        {
            if (AttributeManager.Instance == null)
                return 1;

            return Mathf.Clamp(AttributeManager.Instance.GetSkillLevel(SkillName), 1, MaxStealingLevel);
        }

        public static int GetRequiredLevelForItem(ItemSO item)
        {
            if (item == null)
                return 1;

            int rarityRequirement = item.rarity switch
            {
                <= 0 => 1,
                1 => 2,
                2 => 3,
                3 => 4,
                _ => 6
            };

            int unlockRequirement = item.unlockData != null
                ? Mathf.Max(1, item.unlockData.requiredLevel)
                : 1;

            return Mathf.Clamp(Mathf.Max(rarityRequirement, unlockRequirement), 1, MaxStealingLevel);
        }

        public static int GetRequiredLevelForCrop(SeedsSO seed)
        {
            if (seed == null)
                return 1;

            int seedRequirement = GetRequiredLevelForItem(seed);
            int produceRequirement = seed.produce != null ? GetRequiredLevelForItem(seed.produce) : 1;
            return Mathf.Max(seedRequirement, produceRequirement);
        }

        public static int GetRequiredLevelForEntry(StealableEntry entry)
        {
            if (entry == null || entry.IsCoins)
                return 1;

            return Mathf.Max(1, entry.RequiredStealingLevel);
        }

        public static bool IsEntryUnlocked(StealableEntry entry, int currentLevel)
        {
            return currentLevel >= GetRequiredLevelForEntry(entry);
        }

        public static bool HasUnlockedEntries(IStealableInventory inventory, int currentLevel)
        {
            if (inventory == null)
                return false;

            for (int i = 0; i < inventory.SlotCount; i++)
            {
                StealableEntry entry = inventory.GetEntry(i);
                if (entry == null || (!entry.IsCoins && entry.item == null))
                    continue;

                if (IsEntryUnlocked(entry, currentLevel))
                    return true;
            }

            return false;
        }

        public static int GetLowestLockedRequirement(IStealableInventory inventory, int currentLevel)
        {
            if (inventory == null)
                return 0;

            int requiredLevel = int.MaxValue;
            for (int i = 0; i < inventory.SlotCount; i++)
            {
                StealableEntry entry = inventory.GetEntry(i);
                if (entry == null || (!entry.IsCoins && entry.item == null))
                    continue;

                int entryRequirement = GetRequiredLevelForEntry(entry);
                if (entryRequirement > currentLevel)
                    requiredLevel = Mathf.Min(requiredLevel, entryRequirement);
            }

            return requiredLevel == int.MaxValue ? 0 : requiredLevel;
        }

        public static float GetPickpocketArrowSpeed(float baseArrowSpeed)
        {
            float awareness = GetAttributeValue(IdAwareness);
            float focus = GetAttributeValue(IdFocus);
            float patience = GetAttributeValue(IdPatience);
            int level = GetStealingLevel();

            float reduction = (awareness * 0.0015f) +
                              (focus * 0.0012f) +
                              (patience * 0.0007f) +
                              ((level - 1) * 0.012f);

            reduction = Mathf.Clamp(reduction, 0f, 0.16f);
            return Mathf.Max(12f, baseArrowSpeed * (1f - reduction));
        }

        public static float GetCropStealDuration(float baseDuration)
        {
            float patience = GetAttributeValue(IdPatience);
            float focus = GetAttributeValue(IdFocus);
            float awareness = GetAttributeValue(IdAwareness);
            int level = GetStealingLevel();

            float reduction = (patience * 0.0021f) +
                              (focus * 0.0013f) +
                              (awareness * 0.0010f) +
                              ((level - 1) * 0.015f);

            reduction = Mathf.Clamp(reduction, 0f, 0.22f);
            return Mathf.Max(0.85f, baseDuration * (1f - reduction));
        }

        public static int GetRequiredLevelForChestDifficulty(ChestDifficulty difficulty)
        {
            return difficulty switch
            {
                ChestDifficulty.Common => 1,
                ChestDifficulty.Normal => 3,
                ChestDifficulty.Hard => 5,
                _ => 1
            };
        }

        public static int GetRequiredLevelForNpcTier(NpcStealTier tier)
        {
            return tier switch
            {
                NpcStealTier.Tier1 => 1,
                NpcStealTier.Tier2 => 3,
                NpcStealTier.Tier3 => 5,
                _ => MaxStealingLevel + 1
            };
        }

        public static bool CanPickpocketNpcTier(NpcStealTier tier, int currentLevel)
        {
            if (tier == NpcStealTier.Restricted)
                return false;

            return currentLevel >= GetRequiredLevelForNpcTier(tier);
        }

        public static string GetNpcTierLabel(NpcStealTier tier)
        {
            return tier switch
            {
                NpcStealTier.Tier1 => "Tier 1",
                NpcStealTier.Tier2 => "Tier 2",
                NpcStealTier.Tier3 => "Tier 3",
                _ => "Restricted"
            };
        }

        public static bool CanOpenChestDifficulty(ChestDifficulty difficulty, int currentLevel)
        {
            return currentLevel >= GetRequiredLevelForChestDifficulty(difficulty);
        }

        public static float GetChestSweetSpotBonusDegrees()
        {
            float awareness = GetAttributeValue(IdAwareness);
            float focus = GetAttributeValue(IdFocus);
            int level = GetStealingLevel();

            float bonus = (awareness * 0.025f) +
                          (focus * 0.018f) +
                          ((level - 1) * 0.45f);

            return Mathf.Clamp(bonus, 0f, 4.5f);
        }

        public static float GetChestUnlockSpeedMultiplier()
        {
            float awareness = GetAttributeValue(IdAwareness);
            float focus = GetAttributeValue(IdFocus);
            float patience = GetAttributeValue(IdPatience);
            int level = GetStealingLevel();

            float bonus = (awareness * 0.0014f) +
                          (focus * 0.0011f) +
                          (patience * 0.0008f) +
                          ((level - 1) * 0.012f);

            return 1f + Mathf.Clamp(bonus, 0f, 0.14f);
        }

        public static float GetChestDurabilityDrainMultiplier()
        {
            float awareness = GetAttributeValue(IdAwareness);
            float patience = GetAttributeValue(IdPatience);
            int level = GetStealingLevel();

            float reduction = (awareness * 0.0012f) +
                              (patience * 0.0011f) +
                              ((level - 1) * 0.01f);

            return 1f - Mathf.Clamp(reduction, 0f, 0.15f);
        }

        public static float GetChestRegressionMultiplier()
        {
            float focus = GetAttributeValue(IdFocus);
            float patience = GetAttributeValue(IdPatience);
            int level = GetStealingLevel();

            float reduction = (focus * 0.0010f) +
                              (patience * 0.0010f) +
                              ((level - 1) * 0.01f);

            return 1f - Mathf.Clamp(reduction, 0f, 0.12f);
        }

        public static string GetLevelRequirementText(int requiredLevel)
        {
            return $"Stealing Lv. {Mathf.Max(1, requiredLevel)}";
        }

        private static float GetAttributeValue(string attributeId)
        {
            if (AttributeManager.Instance == null)
                return 0f;

            return AttributeManager.Instance.GetAttributeValue(attributeId);
        }
    }
}
