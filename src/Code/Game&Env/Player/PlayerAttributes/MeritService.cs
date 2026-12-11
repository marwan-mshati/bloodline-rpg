using System;
using UnityEngine;

namespace C__Classes.PlayerAttributes
{
    public enum MeritTier
    {
        Outlaw,
        Suspicious,
        Citizen,
        Trusted,
        Esteemed
    }

    public static class MeritService
    {
        public const string MeritAttributeId = "merit_1800000000050";

        public static event Action OnMeritChanged;

        public static int CurrentMerit
        {
            get
            {
                if (!IsReady()) return 50;
                if (AttributeManager.Instance.debugMeritOverride >= 0)
                    return AttributeManager.Instance.debugMeritOverride;
                float raw = AttributeManager.Instance.GetAttributeValue(MeritAttributeId);
                return Mathf.Clamp(Mathf.RoundToInt(raw), 0, 100);
            }
        }

        private static bool IsReady()
        {
            var mgr = AttributeManager.Instance;
            if (mgr == null || mgr.gameDb == null || mgr.gameDb.attributes == null) return false;
            for (int i = 0; i < mgr.gameDb.attributes.Count; i++)
                if (mgr.gameDb.attributes[i].id == MeritAttributeId) return true;
            return false;
        }

        public static MeritTier CurrentTier => GetTier(CurrentMerit);

        public static MeritTier GetTier(int merit)
        {
            if (merit < 20) return MeritTier.Outlaw;
            if (merit < 40) return MeritTier.Suspicious;
            if (merit < 60) return MeritTier.Citizen;
            if (merit < 80) return MeritTier.Trusted;
            return MeritTier.Esteemed;
        }

        public static string GetTierLabel(MeritTier tier)
        {
            switch (tier)
            {
                case MeritTier.Outlaw:     return "Outlaw";
                case MeritTier.Suspicious: return "Suspicious";
                case MeritTier.Citizen:    return "Citizen";
                case MeritTier.Trusted:    return "Trusted";
                case MeritTier.Esteemed:   return "Esteemed";
            }
            return "Citizen";
        }

        public static float GetBuyMultiplier(MeritTier tier)
        {
            switch (tier)
            {
                case MeritTier.Outlaw:     return 1.20f;
                case MeritTier.Suspicious: return 1.10f;
                case MeritTier.Citizen:    return 1.00f;
                case MeritTier.Trusted:    return 0.95f;
                case MeritTier.Esteemed:   return 0.85f;
            }
            return 1.00f;
        }

        public static void GetSellOfferBand(MeritTier tier, out float min, out float max)
        {
            switch (tier)
            {
                case MeritTier.Outlaw:     min = 0.40f; max = 0.55f; return;
                case MeritTier.Suspicious: min = 0.50f; max = 0.62f; return;
                case MeritTier.Citizen:    min = 0.55f; max = 0.70f; return;
                case MeritTier.Trusted:    min = 0.62f; max = 0.75f; return;
                case MeritTier.Esteemed:   min = 0.75f; max = 0.88f; return;
            }
            min = 0.55f; max = 0.70f;
        }

        public static int ApplyBuyMultiplier(int basePrice)
        {
            float mult = GetBuyMultiplier(CurrentTier);
            return Mathf.Max(1, Mathf.RoundToInt(basePrice * mult));
        }

        /// <summary>Flat sell multiplier used by the simple basket-sell path (no negotiation).</summary>
        public static float GetFlatSellMultiplier(MeritTier tier)
        {
            switch (tier)
            {
                case MeritTier.Outlaw:     return 0.75f;
                case MeritTier.Suspicious: return 0.85f;
                case MeritTier.Citizen:    return 1.00f;
                case MeritTier.Trusted:    return 1.15f;
                case MeritTier.Esteemed:   return 1.30f;
            }
            return 1.00f;
        }

        public static int ApplyFlatSellMultiplier(int baseSellPrice)
        {
            float mult = GetFlatSellMultiplier(CurrentTier);
            return Mathf.Max(1, Mathf.RoundToInt(baseSellPrice * mult));
        }

        /// <summary>
        /// Records a merit-affecting event by activity name (matches bloodline_data.json activities[].name).
        /// Performs the activity in AttributeManager and notifies subscribers.
        /// </summary>
        public static void RecordEvent(string activityName)
        {
            if (AttributeManager.Instance == null)
            {
                Debug.LogWarning($"[MeritService] AttributeManager not ready; dropped event '{activityName}'.");
                return;
            }

            int before = CurrentMerit;
            AttributeManager.Instance.PerformActivity(activityName);
            int after = CurrentMerit;
            Debug.Log($"[Merit] Event '{activityName}' fired. Merit {before} -> {after} ({GetTierLabel(GetTier(after))}).");
            OnMeritChanged?.Invoke();
        }

        /// <summary>Fires the change event without recording anything (useful after manual reloads).</summary>
        public static void NotifyChanged() => OnMeritChanged?.Invoke();
    }
}
