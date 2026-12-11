using System.Collections.Generic;
using UnityEngine;

namespace C__Classes.Activites
{
    public class MarketStealInventory : IStealableInventory
    {
        private sealed class MarketStealSlot
        {
            public MarketItem sourceItem;
            public StealableEntry entry;
        }

        private readonly List<MarketStealSlot> entries = new List<MarketStealSlot>();

        public MarketStealInventory() { }

        public MarketStealInventory(MarketSO marketData)
        {
            Initialize(marketData);
        }

        public void Initialize(MarketSO marketData)
        {
            entries.Clear();

            if (marketData == null || marketData.itemsForSale == null || marketData.itemsForSale.Count == 0)
                return;

            List<MarketItem> available = new List<MarketItem>();
            for (int i = 0; i < marketData.itemsForSale.Count; i++)
            {
                MarketItem item = marketData.itemsForSale[i];
                if (item == null || item.itemSO == null) continue;
                if (item.stockQuantity <= 0) continue;

                available.Add(item);
            }

            if (available.Count == 0) return;

            int desiredCount = Random.Range(2, 5);
            int countToSteal = Mathf.Min(desiredCount, available.Count);
            MarketItem starterItem = PickStarterItem(available);

            if (starterItem != null && countToSteal > 0)
            {
                available.Remove(starterItem);
                entries.Add(CreateSlot(starterItem));
                countToSteal--;
            }

            for (int i = 0; i < countToSteal; i++)
            {
                int randomIndex = Random.Range(0, available.Count);
                MarketItem selected = available[randomIndex];
                available.RemoveAt(randomIndex);

                entries.Add(CreateSlot(selected));
            }
        }

        private static MarketStealSlot CreateSlot(MarketItem sourceItem)
        {
            return new MarketStealSlot
            {
                sourceItem = sourceItem,
                entry = new StealableEntry
                {
                    item = sourceItem != null ? sourceItem.itemSO : null,
                    requiredStealingLevel = sourceItem != null && sourceItem.itemSO != null
                        ? StealingProgression.GetRequiredLevelForItem(sourceItem.itemSO)
                        : 1
                }
            };
        }

        private static MarketItem PickStarterItem(List<MarketItem> available)
        {
            if (available == null || available.Count == 0)
                return null;

            List<MarketItem> candidates = new List<MarketItem>();
            int bestRequirement = int.MaxValue;

            for (int i = 0; i < available.Count; i++)
            {
                MarketItem candidate = available[i];
                if (candidate == null || candidate.itemSO == null)
                    continue;

                int requiredLevel = StealingProgression.GetRequiredLevelForItem(candidate.itemSO);
                if (requiredLevel < bestRequirement)
                {
                    bestRequirement = requiredLevel;
                    candidates.Clear();
                }

                if (requiredLevel == bestRequirement)
                    candidates.Add(candidate);
            }

            if (candidates.Count == 0)
                return null;

            return candidates[Random.Range(0, candidates.Count)];
        }

        public int SlotCount => entries.Count;

        public StealableEntry GetEntry(int index)
        {
            if (index < 0 || index >= entries.Count) return null;
            return entries[index].entry;
        }

        public bool TryStealByIndex(int index, out StealableEntry stolen)
        {
            stolen = null;

            if (index < 0 || index >= entries.Count) return false;

            MarketStealSlot slot = entries[index];
            if (slot == null || slot.entry == null || slot.sourceItem == null)
                return false;

            if (!slot.sourceItem.TryTakeFromStock())
                return false;

            stolen = slot.entry;
            entries.RemoveAt(index);
            return true;
        }
    }
}
