using UnityEngine;
using C__Classes.PlayerAttributes;

namespace C__Classes.Activites
{
    public abstract class BaseStealAction : ActivityActionBase
    {
        protected PlayerStealthMode playerStealth;
        protected bool policeSpawnRequested;
        protected PickpocketUIController uiController;

        private int blockStartUntilFrame = -1;

        protected virtual void Start()
        {
            isStealthOnly = true;
            interactionType = PromptType.Secondary;
            EnsureUIController();
        }

        public override void OnNPCEnter(GameObject npc) { }
        public override void OnNPCExit(GameObject npc) { }

        public override void OnPlayerEnter(GameObject player)
        {
            interactionType = PromptType.Secondary;
            base.OnPlayerEnter(player);
            playerStealth = player.GetComponent<PlayerStealthMode>();
            RefreshPrompt();
        }

        public override void OnPlayerExit(GameObject player)
        {
            base.OnPlayerExit(player);

            if (uiController != null && uiController.IsRunning && !uiController.HasStoppedSuccessfully)
            {
                uiController.ForceFail("player left range");
                SpawnPoliceForMinigameFail("fled the scene");
            }

            playerStealth = null;
        }

        protected override void ExecuteInteraction()
        {
            EnsureUIController();

            if (uiController == null)
            {
                Debug.LogError("PickpocketUIController not found in scene!");
                return;
            }

            if (uiController.IsBusy) return;

            if (IsPoliceChaseActive())
            {
                Debug.Log($"[{GetType().Name}] Cannot start: police are already chasing player.");
                RefreshPrompt();
                return;
            }

            if (!CanAttemptSteal(out string reason))
            {
                Debug.Log($"[{GetType().Name}] Cannot start: {reason}");
                if (!string.IsNullOrWhiteSpace(reason))
                {
                    if (reason.StartsWith("Requires "))
                        ChestLockpickUIController.EnsureInstance()?.ShowSystemToast("Target Locked", reason, "!");
                    else if (reason.ToLower().Contains("cannot be pickpocketed"))
                        ChestLockpickUIController.EnsureInstance()?.ShowSystemToast("Restricted Target", reason, "!");
                }
                RefreshPrompt();
                return;
            }

            OnBeforeStealAttempt();

            if (tutorialNPC)
            {
                StartTutorialSteal();
            }
            else startStealing();

        }

        protected virtual void StartTutorialSteal()
        {
            if (npc_monologue != null)
            {
                StartCoroutine(npc_monologue.Speak(1, startStealing));
                return;
            }

            startStealing();
        }

        protected void startStealing()
        {
            IStealableInventory inventory = GetInventory();
            if (inventory == null)
            {
                Debug.LogWarning($"[{GetType().Name}] Cannot start: no stealable inventory target.");
                RefreshPrompt();
                return;
            }

            int stealingLevel = StealingProgression.GetStealingLevel();
            if (!StealingProgression.HasUnlockedEntries(inventory, stealingLevel))
            {
                int nextRequirement = StealingProgression.GetLowestLockedRequirement(inventory, stealingLevel);
                string message = nextRequirement > 0
                    ? $"Everything here needs {StealingProgression.GetLevelRequirementText(nextRequirement)}."
                    : "Nothing here can be stolen right now.";

                ChestLockpickUIController.EnsureInstance()?.ShowSystemToast("Target Locked", message, "!");
                RefreshPrompt();
                return;
            }

            if (uiController == null || uiController.IsBusy)
            {
                RefreshPrompt();
                return;
            }

            InteractionPromptUI.Instance?.HidePrompt();

            UICursorState.MiniGameOpen = true;

            blockStartUntilFrame = Time.frameCount + 1;
            policeSpawnRequested = false;

            uiController.StartPickpocketing(inventory, OnStealFinished);
        }

        protected virtual void Update()
        {
            if (!playerInRange || currentPlayer == null) return;

            EnsureUIController();

            if (uiController != null && uiController.IsRunning && !uiController.HasStoppedSuccessfully)
            {
                if (ShouldFailDuringMinigame(out string reason, out bool callPolice))
                {
                    uiController.ForceFail(reason);

                    if (callPolice)
                    {
                        if (UseCaughtStealingTrigger(reason))
                            SpawnPoliceForCaughtStealing(reason);
                        else
                            SpawnPoliceForMinigameFail(reason);
                    }
                }

                return;
            }

            if (Time.frameCount < blockStartUntilFrame)
            {
                RefreshPrompt();
                return;
            }

            if (IsInteractionButtonDown())
                ExecuteInteraction();

            RefreshPrompt();
        }

        protected virtual void OnBeforeStealAttempt() { }

        protected void SpawnPoliceForCaughtStealing(string reason)
        {
            if (policeSpawnRequested) return;
            policeSpawnRequested = true;

            if (PoliceSpawnManager.Instance != null && currentPlayer != null)
            {
                PoliceSpawnManager.Instance.SpawnPoliceChase(
                    currentPlayer.transform.position,
                    currentPlayer.transform,
                    PoliceSpawnManager.SpawnTrigger.CaughtStealing
                );
            }

            MeritService.RecordEvent("Caught Stealing");

            if (playerStealth != null)
                playerStealth.ExitStealth("caught stealing");
        }

        protected void SpawnPoliceForMinigameFail(string reason)
        {
            if (policeSpawnRequested) return;
            policeSpawnRequested = true;

            if (PoliceSpawnManager.Instance != null && currentPlayer != null)
            {
                PoliceSpawnManager.Instance.SpawnPoliceChase(
                    currentPlayer.transform.position,
                    currentPlayer.transform,
                    PoliceSpawnManager.SpawnTrigger.FailedSteal
                );
            }

            MeritService.RecordEvent("Caught Stealing");

            if (playerStealth != null)
                playerStealth.ExitStealth("caught stealing");
        }

        protected void GiveRewardToPlayer(StealableEntry stolen)
        {
            if (playerInventory == null || stolen == null) return;

            if (stolen.IsCoins) playerInventory.AddCoins(stolen.coins);
            else if (stolen.item != null) playerInventory.AddItemInInventory(stolen.item);

            ChestLockpickUIController.EnsureInstance()?.ShowStealToast(stolen);
        }

        protected void Fail(string reason, bool spawnPolice = false, bool exitStealth = true)
        {
            if (spawnPolice && !policeSpawnRequested && PoliceSpawnManager.Instance != null && currentPlayer != null)
            {
                policeSpawnRequested = true;

                PoliceSpawnManager.Instance.SpawnPoliceChase(
                    currentPlayer.transform.position,
                    currentPlayer.transform,
                    PoliceSpawnManager.SpawnTrigger.FailedSteal
                );

                MeritService.RecordEvent("Caught Stealing");
            }

            if (exitStealth && playerStealth != null && playerStealth.IsStealthActive)
                playerStealth.ExitStealth("failed steal");
        }

        protected bool IsCancelReason(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return false;
            return reason.ToLower().Contains("cancel");
        }

        protected virtual bool UseCaughtStealingTrigger(string reason)
        {
            return false;
        }

        private void OnStealFinished(bool success, StealableEntry item, string reason)
        {
            UICursorState.MiniGameOpen = false;

            blockStartUntilFrame = Time.frameCount + 1;

            if (!success)
            {
                if (IsCancelReason(reason))
                {
                    Fail(reason, false, false);
                }
                else
                {
                    Fail(reason, true, true);
                }

                OnStealFail(reason);
                return;
            }

            if (item != null)
            {
                GiveRewardToPlayer(item);
                OnStealSuccess(item);
            }
            else
            {
                const string nullStolenReason = "stolen item was null despite success";
                Fail(nullStolenReason, false, true);
                OnStealFail(nullStolenReason);
            }
        }

        protected virtual void OnStealSuccess(StealableEntry item) { }
        protected virtual void OnStealFail(string reason) { }

        protected virtual void RefreshPrompt()
        {
            if (playerInRange && currentPlayer != null)
            {
                bool inStealth = playerStealth != null && playerStealth.IsStealthActive;
                bool policeChasing = IsPoliceChaseActive();

                if (uiController != null && !uiController.IsBusy && inStealth && !policeChasing)
                {
                    InteractionPromptUI.Instance?.ShowPrompt(ExecuteInteraction, GetInteractionPromptType());
                }
                else
                {
                    InteractionPromptUI.Instance?.HidePrompt();
                }
            }
            else
            {
                InteractionPromptUI.Instance?.HidePrompt();
            }
        }

        protected bool IsPoliceChaseActive()
        {
            return PoliceSpawnManager.Instance != null && PoliceSpawnManager.Instance.IsChaseActive;
        }

        private void EnsureUIController()
        {
            if (uiController != null) return;

            uiController = PickpocketUIController.Instance;
            if (uiController == null)
                uiController = FindObjectOfType<PickpocketUIController>(true);
        }

        protected abstract bool CanAttemptSteal(out string reason);
        protected abstract IStealableInventory GetInventory();
        protected abstract bool ShouldFailDuringMinigame(out string reason, out bool callPolice);
    }
}
