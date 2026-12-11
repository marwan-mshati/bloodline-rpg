using UnityEngine;
using C__Classes.Npcs;
using C__Classes.PlayerAttributes;

namespace C__Classes.Activites
{
    [RequireComponent(typeof(ActivityPoint))]
    public class MarketStealAction : BaseStealAction
    {
        [Header("Steal Requirements")]
        [SerializeField] private float stealRange = 2.75f;

        private MarketActivityAction marketActivity;
        private MarketSO marketData;

        private NPCVisionDetection stallOwnerVision;
        private WitnessNPCVoice stallOwnerVoice;
        private Transform stallOwnerTransform;
        private bool marketStealPromptVisible;

        private void Awake()
        {
            showPrompt = false;
            ResolveReferences();
        }

        private void ResolveReferences()
        {
            if (marketActivity == null)
                marketActivity = GetComponent<MarketActivityAction>();

            if (marketActivity == null)
                marketActivity = GetComponentInParent<MarketActivityAction>();

            if (marketActivity != null && marketActivity.marketData != null)
                marketData = marketActivity.marketData;

            if (marketData == null)
            {
                MarketData data = GetComponent<MarketData>();
                if (data == null)
                    data = GetComponentInParent<MarketData>();
                if (data != null)
                    marketData = data.marketData;
            }

            if (stallOwnerVision == null)
                stallOwnerVision = GetComponent<NPCVisionDetection>();

            if (stallOwnerVision == null)
                stallOwnerVision = GetComponentInChildren<NPCVisionDetection>();

            if (stallOwnerVision == null && marketActivity != null)
                stallOwnerVision = marketActivity.GetComponentInChildren<NPCVisionDetection>();

            if (stallOwnerVision != null)
            {
                stallOwnerTransform = stallOwnerVision.transform;

                if (stallOwnerVoice == null)
                {
                    stallOwnerVoice = stallOwnerVision.GetComponent<WitnessNPCVoice>();
                    if (stallOwnerVoice == null)
                        stallOwnerVoice = stallOwnerVision.GetComponentInChildren<WitnessNPCVoice>();
                }
            }
        }

        protected override void OnBeforeStealAttempt()
        {
            ResolveReferences();
        }

        protected override bool CanAttemptSteal(out string reason)
        {
            ResolveReferences();

            if (MarketActivityAction.marketOpen)
            {
                reason = "Close market first";
                return false;
            }

            if (playerStealth == null || !playerStealth.IsStealthActive)
            {
                reason = "Not in stealth";
                return false;
            }

            if (stallOwnerTransform == null)
            {
                reason = "Stall owner NPC not found";
                return false;
            }

            if (!IsWithinStealRange())
            {
                reason = "Too far from stall owner";
                return false;
            }

            if (marketData == null)
            {
                reason = "Market data missing";
                return false;
            }

            reason = "";
            return true;
        }

        protected override IStealableInventory GetInventory()
        {
            ResolveReferences();

            MarketStealInventory inventory = new MarketStealInventory();
            inventory.Initialize(marketData);
            return inventory;
        }

        protected override bool ShouldFailDuringMinigame(out string reason, out bool callPolice)
        {
            if (playerStealth == null || !playerStealth.IsStealthActive)
            {
                if (playerStealth != null && playerStealth.ExitedManually)
                {
                    reason = "Cancelled";
                    callPolice = false;
                }
                else
                {
                    reason = "stealth ended during stealing";
                    callPolice = true;
                }

                return true;
            }

            if (stallOwnerVision != null && stallOwnerVision.CanSeePlayer(currentPlayer))
            {
                if (stallOwnerVoice != null && currentPlayer != null)
                    stallOwnerVoice.SpeakCaughtPhrase(currentPlayer.transform);

                reason = "Caught by stall owner!";
                callPolice = true;
                return true;
            }

            if (stallOwnerTransform != null)
            {
                if (!IsWithinStealRange())
                {
                    reason = "player moved away (range)";
                    callPolice = true;
                    return true;
                }

            }

            reason = "";
            callPolice = false;
            return false;
        }

        protected override bool UseCaughtStealingTrigger(string reason)
        {
            return true;
        }

        protected override void OnStealSuccess(StealableEntry item)
        {
            AttributeManager.Instance?.PerformActivity("Stealing");
        }

        protected override void Update()
        {
            base.Update();
        }

        protected override void RefreshPrompt()
        {
            if (!playerInRange || currentPlayer == null)
            {
                SetMarketStealPromptVisible(false);
                return;
            }

            bool inStealth = playerStealth != null && playerStealth.IsStealthActive;
            bool canShow = inStealth &&
                           !IsPoliceChaseActive() &&
                           !MarketActivityAction.marketOpen &&
                           uiController != null &&
                           !uiController.IsBusy;

            SetMarketStealPromptVisible(canShow);
        }

        private void SetMarketStealPromptVisible(bool visible)
        {
            if (visible)
            {
                InteractionPromptUI.Instance?.ShowPrompt(ExecuteInteraction, GetInteractionPromptType());
                marketStealPromptVisible = true;
                return;
            }

            if (!marketStealPromptVisible) return;

            InteractionPromptUI.Instance?.HidePrompt();
            marketStealPromptVisible = false;
        }

        private bool IsWithinStealRange()
        {
            if (currentPlayer == null || stallOwnerTransform == null) return false;

            Vector3 playerPos = currentPlayer.transform.position;
            Vector3 ownerPos = stallOwnerTransform.position;

            // Use horizontal distance to avoid strict vertical-distance false negatives.
            playerPos.y = 0f;
            ownerPos.y = 0f;

            return (playerPos - ownerPos).sqrMagnitude <= stealRange * stealRange;
        }

    }
}
