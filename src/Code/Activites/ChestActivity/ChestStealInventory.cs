using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace C__Classes.Activites
{
    public enum ChestDifficulty
    {
        Common = 0,
        Normal = 1,
        Hard = 2
    }

    [DisallowMultipleComponent]
    public class ChestStealInventory : MonoBehaviour
    {
        [Header("Loot Source")]
        [SerializeField] private ItemDatabaseSO itemDatabase;

        private const long CommonCooldownSeconds = 30 * 60;
        private const long RareCooldownSeconds = 60 * 60;
        private const int HighestSupportedRarity = 4;
        private readonly List<ItemSO> lootPool = new List<ItemSO>();
        private bool warnedAboutMissingDatabase;
        private string stateKeyPrefix;

        [SerializeField, HideInInspector] private ChestDifficulty currentDifficulty = ChestDifficulty.Common;
        [SerializeField, HideInInspector] private long nextAvailableUnixSeconds;
        [SerializeField, HideInInspector] private bool difficultyAssigned;

        public ChestDifficulty CurrentDifficulty
        {
            get
            {
                EnsureChestReady();
                return currentDifficulty;
            }
        }

        public bool IsCoolingDown => GetCurrentUnixTime() < nextAvailableUnixSeconds;
        public bool IsLooted => IsCoolingDown;
        public bool HasLootAvailable => CanAttemptLoot();
        public int RequiredStealingLevel => StealingProgression.GetRequiredLevelForChestDifficulty(CurrentDifficulty);

        private void Awake()
        {
            stateKeyPrefix = BuildStateKeyPrefix();
            LoadPersistentState();
            EnsureChestReady();
        }

        public void RebuildInventory()
        {
            lootPool.Clear();

            if (itemDatabase == null || itemDatabase.allItems == null || itemDatabase.allItems.Count == 0)
            {
                if (!warnedAboutMissingDatabase)
                {
                    warnedAboutMissingDatabase = true;
                    Debug.LogWarning($"[ChestStealInventory] {name}: assign ItemDatabase.asset on the chest prefab.");
                }

                return;
            }

            HashSet<ItemSO> seen = new HashSet<ItemSO>();
            for (int i = 0; i < itemDatabase.allItems.Count; i++)
            {
                ItemSO item = itemDatabase.allItems[i];
                if (item == null) continue;
                if (string.IsNullOrWhiteSpace(item.itemName)) continue;
                if (seen.Add(item))
                    lootPool.Add(item);
            }
        }

        public bool CanAttemptLoot()
        {
            EnsureChestReady();
            return !IsCoolingDown && lootPool.Count > 0;
        }

        public bool TryRollReward(int stealingLevel, out ItemSO rewardItem, out int quantity)
        {
            rewardItem = null;
            quantity = 0;

            if (!CanAttemptLoot() || !StealingProgression.CanOpenChestDifficulty(CurrentDifficulty, stealingLevel))
                return false;

            if (!TrySelectRewardItem(stealingLevel, out rewardItem) || rewardItem == null)
                return false;

            quantity = GetRewardQuantity(rewardItem);
            StartCooldownForReward(rewardItem);
            SavePersistentState();

            return true;
        }

        public void MarkLooted()
        {
            if (lootPool.Count > 0)
                lootPool.Clear();
        }

        public void ResetLootedState()
        {
            nextAvailableUnixSeconds = 0;
            lootPool.Clear();
            EnsureChestReady();
            SavePersistentState();
        }

        private static int GetRewardQuantity(ItemSO item)
        {
            if (item == null)
                return 0;

            return item.rarity >= 3 ? 1 : 2;
        }

        private void EnsureChestReady()
        {
            if (string.IsNullOrEmpty(stateKeyPrefix))
                stateKeyPrefix = BuildStateKeyPrefix();

            if (!difficultyAssigned)
            {
                LoadPersistentState();
                if (!difficultyAssigned)
                {
                    currentDifficulty = RollDifficulty();
                    difficultyAssigned = true;
                    SavePersistentState();
                }
            }

            long now = GetCurrentUnixTime();
            if (nextAvailableUnixSeconds > now)
                return;

            if (nextAvailableUnixSeconds != 0)
            {
                nextAvailableUnixSeconds = 0;
                SavePersistentState();
            }

            if (lootPool.Count == 0)
                RebuildInventory();
        }

        private bool TrySelectRewardItem(int stealingLevel, out ItemSO rewardItem)
        {
            rewardItem = null;

            Dictionary<int, List<ItemSO>> buckets = BuildRarityBuckets(stealingLevel);
            if (buckets.Count == 0)
                return false;

            int[] rarityWeights = GetRarityWeights(currentDifficulty);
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
                return false;

            int roll = UnityEngine.Random.Range(0, totalWeight);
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
            rewardItem = chosenBucket[UnityEngine.Random.Range(0, chosenBucket.Count)];
            return rewardItem != null;
        }

        private Dictionary<int, List<ItemSO>> BuildRarityBuckets(int stealingLevel)
        {
            Dictionary<int, List<ItemSO>> buckets = new Dictionary<int, List<ItemSO>>();

            for (int i = 0; i < lootPool.Count; i++)
            {
                ItemSO item = lootPool[i];
                if (item == null)
                    continue;

                if (StealingProgression.GetRequiredLevelForItem(item) > stealingLevel)
                    continue;

                int rarity = Mathf.Clamp(item.rarity, 0, HighestSupportedRarity);
                if (!buckets.TryGetValue(rarity, out List<ItemSO> bucket))
                {
                    bucket = new List<ItemSO>();
                    buckets.Add(rarity, bucket);
                }

                bucket.Add(item);
            }

            return buckets;
        }

        private void StartCooldownForReward(ItemSO rewardItem)
        {
            nextAvailableUnixSeconds = GetCurrentUnixTime() + GetCooldownSeconds(rewardItem);
            lootPool.Clear();
        }

        private static long GetCooldownSeconds(ItemSO rewardItem)
        {
            if (rewardItem == null)
                return CommonCooldownSeconds;

            return rewardItem.rarity >= 3 ? RareCooldownSeconds : CommonCooldownSeconds;
        }

        private static ChestDifficulty RollDifficulty()
        {
            int roll = UnityEngine.Random.Range(0, 100);
            if (roll < 60) return ChestDifficulty.Common;
            if (roll < 90) return ChestDifficulty.Normal;
            return ChestDifficulty.Hard;
        }

        private static int[] GetRarityWeights(ChestDifficulty difficulty)
        {
            switch (difficulty)
            {
                case ChestDifficulty.Common:
                    return new[] { 50, 24, 18, 6, 2 };
                case ChestDifficulty.Hard:
                    return new[] { 10, 15, 20, 30, 25 };
                default:
                    return new[] { 28, 25, 22, 15, 10 };
            }
        }

        private void LoadPersistentState()
        {
            if (Application.isEditor)
                return;

            if (string.IsNullOrEmpty(stateKeyPrefix))
                return;

            if (PlayerPrefs.HasKey(GetDifficultyKey()))
            {
                int savedDifficulty = PlayerPrefs.GetInt(GetDifficultyKey(), (int)ChestDifficulty.Common);
                if (Enum.IsDefined(typeof(ChestDifficulty), savedDifficulty))
                {
                    currentDifficulty = (ChestDifficulty)savedDifficulty;
                    difficultyAssigned = true;
                }
            }

            if (PlayerPrefs.HasKey(GetCooldownKey()))
            {
                long.TryParse(PlayerPrefs.GetString(GetCooldownKey(), "0"), out nextAvailableUnixSeconds);
            }
        }

        private void SavePersistentState()
        {
            if (Application.isEditor)
                return;

            if (string.IsNullOrEmpty(stateKeyPrefix))
                return;

            PlayerPrefs.SetInt(GetDifficultyKey(), (int)currentDifficulty);
            PlayerPrefs.SetString(GetCooldownKey(), nextAvailableUnixSeconds.ToString());
            PlayerPrefs.Save();
        }

        private string BuildStateKeyPrefix()
        {
            StringBuilder pathBuilder = new StringBuilder("ChestSteal.");
            Scene activeScene = SceneManager.GetActiveScene();
            pathBuilder.Append(string.IsNullOrEmpty(activeScene.path) ? activeScene.name : activeScene.path);

            Stack<Transform> chain = new Stack<Transform>();
            Transform current = transform;
            while (current != null)
            {
                chain.Push(current);
                current = current.parent;
            }

            while (chain.Count > 0)
            {
                Transform part = chain.Pop();
                pathBuilder.Append('/');
                pathBuilder.Append(part.name);
                pathBuilder.Append('[');
                pathBuilder.Append(part.GetSiblingIndex());
                pathBuilder.Append(']');
            }

            return pathBuilder.ToString();
        }

        private string GetDifficultyKey()
        {
            return stateKeyPrefix + ".Difficulty";
        }

        private string GetCooldownKey()
        {
            return stateKeyPrefix + ".CooldownUtc";
        }

        private static long GetCurrentUnixTime()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }
    }
}
