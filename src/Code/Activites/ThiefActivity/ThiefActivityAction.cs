using UnityEngine;
using C__Classes.Npcs;
using C__Classes.PlayerAttributes;
using System.Collections.Generic;

namespace C__Classes.Activites
{
    [RequireComponent(typeof(NpcPickpocketInventory))]
    [RequireComponent(typeof(NPCVisionDetection))]
    [RequireComponent(typeof(ActivityPoint))]
    [RequireComponent(typeof(WitnessNPCVoice))]
    public class ThiefActivityAction : BaseStealAction
    {
        [Header("Steal Requirements")]
        [SerializeField] private float stealRange = 2.0f;

        [Header("Position Check Settings")]
        [Tooltip("If enabled, player must stay behind NPC while stealing.")]
        [SerializeField] private bool requireBehindTarget = false;

        [Tooltip("How much behind the NPC you need to be (0=anywhere, 1=directly behind)")]
        [Range(0f, 1f)]
        [SerializeField] private float behindDotRequirement = 0.85f;

        [Tooltip("If NPC looks at player with this angle, fail (0=only if directly looking, 1=from any angle)")]
        [Range(0f, 1f)]
        [SerializeField] private float npcLookFailDot = 0.35f;

        [SerializeField] private float npcMoveFailDistance = 0.5f;

        [Header("Detection Settings")]
        [SerializeField] private float witnessCheckRadius = 10f;
        [SerializeField] private LayerMask npcLayer;

        [Header("Debug Visualization")]
        [SerializeField] private bool showBehindZoneGizmo = true;
        [SerializeField] private Color behindZoneColor = new Color(0f, 1f, 0f, 0.3f);

        private GameObject currentNPC;
        private NpcPickpocketInventory pickpocketInventory;
        private Vector3 npcStartPos;
        private bool tutorialCompletionPending;

        private const string ReasonStealthEnded = "stealth ended during stealing";
        private const string ReasonPlayerMovedAway = "player moved away (range)";
        private const string ReasonNotBehind = "player not behind NPC anymore";
        private const string ReasonNpcLooked = "NPC looked at you";
        private const string ReasonNpcMoved = "npc moved away during stealing";
        private const string ReasonCaughtByWitness = "Caught by witness!";
        private const string ReasonCancelled = "Cancelled";
        private const string ReasonRestrictedTarget = "Guards cannot be pickpocketed";

        private void Awake()
        {
            interactionType = PromptType.Secondary;
            SetThisNpcAsTarget();
        }

        private void SetThisNpcAsTarget()
        {
            currentNPC = gameObject;
            pickpocketInventory = GetComponent<NpcPickpocketInventory>() ?? GetComponentInParent<NpcPickpocketInventory>();
        }

        protected override void OnBeforeStealAttempt()
        {
            if (currentNPC != null)
                npcStartPos = currentNPC.transform.position;
        }

        protected override bool CanAttemptSteal(out string reason)
        {
            SetThisNpcAsTarget();

            if (tutorialCompletionPending)
            {
                reason = "Tutorial is finishing";
                return false;
            }

            if (playerStealth == null || !playerStealth.IsStealthActive)
            {
                reason = "Not in stealth";
                return false;
            }

            if (pickpocketInventory == null)
            {
                reason = "Target inventory missing";
                return false;
            }

            if (pickpocketInventory.IsRestrictedTarget)
            {
                reason = ReasonRestrictedTarget;
                return false;
            }

            int stealingLevel = StealingProgression.GetStealingLevel();
            if (!pickpocketInventory.IsUnlockedForLevel(stealingLevel))
            {
                reason = $"Requires {StealingProgression.GetLevelRequirementText(pickpocketInventory.RequiredStealingLevel)}";
                return false;
            }

            if (requireBehindTarget && !IsBehindNPC())
            {
                reason = "Must be behind target";
                return false;
            }

            reason = "";

            return true;

        }

        protected override IStealableInventory GetInventory()
        {
            return pickpocketInventory;
        }

        private string BuildPromptText()
        {
            if (pickpocketInventory == null)
                return "Pickpocket";

            if (pickpocketInventory.IsRestrictedTarget)
                return "Guard";

            int stealingLevel = StealingProgression.GetStealingLevel();
            if (!pickpocketInventory.IsUnlockedForLevel(stealingLevel))
                return $"Locked: {StealingProgression.GetLevelRequirementText(pickpocketInventory.RequiredStealingLevel)}";

            return $"Pickpocket ({StealingProgression.GetNpcTierLabel(pickpocketInventory.CurrentTier)})";
        }

        protected override bool ShouldFailDuringMinigame(out string reason, out bool callPolice)
        {
            if (playerStealth == null || !playerStealth.IsStealthActive)
            {
                if (playerStealth != null && playerStealth.ExitedManually)
                {
                    reason = ReasonCancelled;
                    callPolice = false;
                }
                else
                {
                    reason = ReasonStealthEnded;
                    callPolice = true;
                }

                return true;
            }

            float distSq = (currentPlayer.transform.position - currentNPC.transform.position).sqrMagnitude;
            if (distSq > stealRange * stealRange)
            {
                reason = ReasonPlayerMovedAway;
                callPolice = true;
                return true;
            }

            if (requireBehindTarget && !IsBehindNPC())
            {
                reason = ReasonNotBehind;
                callPolice = true;
                return true;
            }

            if (NpcIsLookingAtPlayer())
            {
                OnCaughtStealing(currentNPC);
                reason = ReasonNpcLooked;
                callPolice = true;
                return true;
            }

            if (Vector3.Distance(currentNPC.transform.position, npcStartPos) >= npcMoveFailDistance)
            {
                reason = ReasonNpcMoved;
                callPolice = false;
                return true;
            }

            if (CheckForWitnesses(out GameObject witness))
            {
                OnCaughtStealing(witness);
                reason = ReasonCaughtByWitness;
                callPolice = true;
                return true;
            }

            reason = "";
            callPolice = false;
            return false;
        }

        protected override bool UseCaughtStealingTrigger(string reason)
        {
            return reason == ReasonNpcLooked || reason == ReasonCaughtByWitness;
        }

        protected override void OnStealSuccess(StealableEntry item)
        {
            AttributeManager.Instance.PerformActivity("Stealing");

            if (tutorialNPC != null)
            {
                ControlsManager.Instance?.HideControls();

                // The steal part of the tutorial is over once the minigame succeeds.
                // Clear tutorial-only stealth handling now so the player can toggle
                // stealth normally while the trainer is delivering follow-up lines.
                if (playerStealth != null)
                {
                    playerStealth.activeTutorial = false;
                }

                if (uiController != null)
                {
                    uiController.activeTutorial = false;
                }

                tutorialCompletionPending = true;
                InteractionPromptUI.Instance?.HidePrompt();
                StartCoroutine(CompleteTutorialSteal());
            }
        }

        private System.Collections.IEnumerator CompleteTutorialSteal()
        {
            if (npc_monologue != null)
            {
                yield return StartCoroutine(npc_monologue.sayLines(8, 3));
            }

            endTutorial();
        }

        private bool IsBehindNPC()
        {
            if (currentNPC == null || currentPlayer == null) return false;

            Vector3 npcPos = currentNPC.transform.position;
            Vector3 playerPos = currentPlayer.transform.position;

            Vector3 dirToPlayer = playerPos - npcPos;
            dirToPlayer.y = 0f;
            dirToPlayer.Normalize();

            Vector3 npcForward = currentNPC.transform.forward;
            npcForward.y = 0f;
            npcForward.Normalize();

            float dot = Vector3.Dot(npcForward, dirToPlayer);
            return dot < -behindDotRequirement;
        }

        private bool NpcIsLookingAtPlayer()
        {
            if (currentNPC == null || currentPlayer == null) return false;

            Vector3 npcPos = currentNPC.transform.position;
            Vector3 playerPos = currentPlayer.transform.position;

            Vector3 dirToPlayer = playerPos - npcPos;
            dirToPlayer.y = 0f;
            dirToPlayer.Normalize();

            Vector3 npcForward = currentNPC.transform.forward;
            npcForward.y = 0f;
            npcForward.Normalize();

            float dot = Vector3.Dot(npcForward, dirToPlayer);
            return dot > npcLookFailDot;
        }

        private bool CheckForWitnesses(out GameObject witnessFound)
        {
            witnessFound = null;
            if (currentPlayer == null) return false;

            Collider[] nearby = Physics.OverlapSphere(
                currentPlayer.transform.position,
                witnessCheckRadius,
                npcLayer
            );

            foreach (Collider col in nearby)
            {
                if (col.gameObject == currentNPC) continue;

                NPCVisionDetection vision = col.GetComponent<NPCVisionDetection>();
                if (vision != null && vision.CanSeePlayer(currentPlayer))
                {
                    witnessFound = col.gameObject;
                    return true;
                }
            }

            return false;
        }

        private void OnCaughtStealing(GameObject witness = null)
        {
            if (witness == null || currentPlayer == null) return;

            WitnessNPCVoice witnessVoice = witness.GetComponent<WitnessNPCVoice>();
            if (witnessVoice != null)
                witnessVoice.SpeakCaughtPhrase(currentPlayer.transform);
        }

        private void OnDrawGizmosSelected()
        {
            if (currentPlayer != null)
            {
                Gizmos.color = new Color(1f, 1f, 0f, 0.3f);
                Gizmos.DrawWireSphere(currentPlayer.transform.position, witnessCheckRadius);
            }

            if (showBehindZoneGizmo && currentNPC != null)
            {
                Vector3 npcPos = currentNPC.transform.position;
                Vector3 npcForward = currentNPC.transform.forward;

                Gizmos.color = behindZoneColor;

                if (requireBehindTarget)
                {
                    float angle = Mathf.Acos(behindDotRequirement) * Mathf.Rad2Deg;
                    float fullConeAngle = angle * 2f;
                    int segments = 16;
                    float radius = stealRange;

                    for (int i = 0; i <= segments; i++)
                    {
                        float currentAngle = -fullConeAngle / 2f + (fullConeAngle * i / segments);

                        Vector3 direction = Quaternion.Euler(0, currentAngle + 180f, 0) * npcForward;
                        Vector3 point = npcPos + direction * radius;

                        Gizmos.DrawLine(npcPos, point);

                        if (i > 0)
                        {
                            float prevAngle = -fullConeAngle / 2f + (fullConeAngle * (i - 1) / segments);
                            Vector3 prevDirection = Quaternion.Euler(0, prevAngle + 180f, 0) * npcForward;
                            Vector3 prevPoint = npcPos + prevDirection * radius;
                            Gizmos.DrawLine(prevPoint, point);
                        }
                    }
                }
                else
                {
                    Gizmos.DrawWireSphere(npcPos, stealRange);
                }

                Gizmos.color = Color.red;
                Gizmos.DrawLine(npcPos, npcPos + npcForward * 1.5f);

                Gizmos.color = Color.green;
                Gizmos.DrawLine(npcPos, npcPos - npcForward * 1.5f);
            }
        }

        protected override void RefreshPrompt()
        {
            if (tutorialCompletionPending)
            {
                InteractionPromptUI.Instance?.HidePrompt();
                return;
            }

            if (playerInRange && currentPlayer != null)
            {
                bool inStealth = playerStealth != null && playerStealth.IsStealthActive;
                bool policeChasing = IsPoliceChaseActive();

                if (uiController != null && !uiController.IsBusy && inStealth && !policeChasing)
                {
                    InteractionPromptUI.Instance?.ShowPrompt(ExecuteInteraction, GetInteractionPromptType(), BuildPromptText());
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

        protected override void StartTutorialSteal()
        {
            startStealing();
        }

        public override void prepareForTutorial()
        {
            if (uiController == null)
            {
                uiController = PickpocketUIController.Instance;
                if (uiController == null)
                {
                    uiController = FindObjectOfType<PickpocketUIController>(true);
                }
            }

            if (playerStealth == null)
            {
                playerStealth = PlayerStealthMode.Instance;
            }

            StartCoroutine(npc_monologue.Speak(3, () =>
            {
                if (!IsTutorialContextActive())
                    return;

                if (uiController != null)
                {
                    uiController.activeTutorial = true;
                    uiController.npc_monologue = npc_monologue;
                }

                if (playerStealth != null)
                {
                    playerStealth.activeTutorial = true;
                }

                pickpocketInventory?.GenerateTutorialEntries();
                ShowTutorialStealthControls();

            }));

        }

        public void endTutorial()
        {
            tutorialCompletionPending = false;

            if (AttributeManager.Instance != null)
            {
                AttributeManager.Instance.CompleteTutorial("Stealing");
            }

            if (nPCTutorialActivityExecution != null)
            {
                nPCTutorialActivityExecution.endActivity();
            }

            tutorialNPC = null;
            if (uiController != null)
            {
                uiController.activeTutorial = false;
                uiController.npc_monologue = null;
            }

            if (playerStealth != null)
            {
                playerStealth.activeTutorial = false;
            }

            ControlsManager.Instance?.HideControls();

        }

        public override void CancelTutorial()
        {
            StopAllCoroutines();
            tutorialCompletionPending = false;

            if (uiController != null)
            {
                uiController.activeTutorial = false;
                uiController.npc_monologue = null;

                if (uiController.IsRunning)
                    uiController.ForceFail("Cancelled");
            }

            if (playerStealth != null)
            {
                playerStealth.activeTutorial = false;
            }

            ControlsManager.Instance?.HideControls();

            tutorialNPC = null;
            nPCTutorialActivityExecution = null;
        }

        protected override void OnStealFail(string reason)
        {
            if (!IsTutorialContextActive() || tutorialCompletionPending)
                return;

            ShowTutorialStealthControls();
        }

        private void ShowTutorialStealthControls()
        {
            if (!IsTutorialContextActive() || tutorialCompletionPending)
                return;

            List<ControlItem> controls = new List<ControlItem>
            {
                new ControlItem { keyName = GameInput.GetDisplayName(GameInput.Stealth), action = "Enter stealth" },
                new ControlItem
                {
                    keyName = GameInput.GetMovementKeysDisplayName(),
                    action = requireBehindTarget ? "Sneak behind NPC" : "Move quietly"
                },
                new ControlItem { keyName = GameInput.GetDisplayName(GetInteractionPromptType()), action = "Steal from NPC" },

            };

            ControlsManager.Instance?.ShowControls(controls);
        }
    }
}
