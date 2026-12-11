using System.Collections.Generic;
using System.Linq;
using C__Classes.Activites;
using C__Classes.Npcs;
using C__Classes.PlayerAttributes;
using Code.Inventory.SO;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Animator))]
public class ThiefSlaveAI : MonoBehaviour
{
    public enum ThiefSlaveState
    {
        Idle,
        Navigating,
        Stealing,
        Returning,
        Fleeing,
        Arrested
    }

    private struct TargetCandidate
    {
        public NpcPickpocketInventory inventory;
        public Vector3 rearPosition;
        public float risk;
        public int visibleWitnesses;
        public bool rearApproach;
    }

    [Header("Identity")]
    [SerializeField] private WorkerSO workerData;

    [Header("Movement")]
    [SerializeField] private float idleLeashDistance = 3f;
    [SerializeField] private float ownerStopDistance = 1.8f;
    [SerializeField] private float walkSpeed = 3.5f;
    [SerializeField] private float crouchSpeed = 1.75f;
    [SerializeField] private float sprintSpeed = 5.8f;
    [SerializeField] private float turnSmoothing = 10f;

    [Header("Targeting")]
    [Tooltip("Base search radius. Effective radius scales by level via levelSearchRadiusMultipliers.")]
    [SerializeField] private float targetSearchRadius = 22f;
    [Tooltip("Per-level radius multiplier (index 0 = level 1).")]
    [SerializeField] private float[] levelSearchRadiusMultipliers = { 0.5f, 0.8f, 1.2f };
    [Tooltip("Per-level loot value bias when picking from stolen entries. Higher = stronger preference for valuable items at higher levels.")]
    [SerializeField] private float[] levelLootValueBias = { 0f, 0.5f, 1.5f };
    [SerializeField] private float crowdRadius = 4.5f;
    [SerializeField] private float witnessCheckRadius = 10f;
    [SerializeField] private float policeRiskRadius = 12f;
    [SerializeField] private float distanceRiskWeight = 1.4f;
    [SerializeField] private float maxAcceptableTargetRisk = 7.25f;
    [SerializeField] private float rearApproachDistance = 1.1f;
    [SerializeField] private float engageDistance = 2.5f;
    [SerializeField] private float stealReachDistance = 0.45f;
    [Tooltip("Dot product threshold to confirm the thief is behind the target (0 = side, 1 = directly behind).")] 
    [SerializeField] [Range(0f, 1f)] private float behindDotThreshold = 0.55f;

    [Header("Stealing")]
    [SerializeField] private float stealExecutionTime = 1.6f;
    [SerializeField] private float caughtCheckInterval = 0.45f;
    [SerializeField] [Range(0f, 1f)] private float baseCaughtChance = 0.01f;
    [SerializeField] [Range(0f, 1f)] private float rearApproachCaughtPenalty = 0.0f;
    [SerializeField] [Range(0f, 1f)] private float frontApproachCaughtPenalty = 0.14f;
    [SerializeField] [Range(0f, 1f)] private float witnessCaughtChance = 0.11f;
    [SerializeField] [Range(0f, 1f)] private float policeCaughtChance = 0.16f;
    [SerializeField] [Range(0f, 1f)] private float riskCaughtWeight = 0.07f;

    [Header("Commissions")]
    [Tooltip("Percentage of the item's sell price taken as commission (0.05 = 5%).")]
    [SerializeField] [Range(0f, 1f)] private float commissionPercent = 0.05f;

    [Header("Police Escape")]
    [SerializeField] private int localPoliceCount = 2;
    [SerializeField] private float policeSpawnDistance = 9f;
    [SerializeField] private float localEscapeTime = 7f;
    [SerializeField] private float fleeRepathInterval = 0.35f;
    [SerializeField] private float fleeTargetDistance = 14f;

    [Header("Arrest Escort")]
    [SerializeField] private float escortFollowDistance = 1.25f;
    [SerializeField] private float escortStopDistance = 0.75f;
    [SerializeField] private float jailArrivalDistance = 1.35f;
    [SerializeField] private float arrestStuckRepathTime = 0.6f;
    [SerializeField] private float arrestStuckWarpTime = 1.5f;
    [SerializeField] private float arrestRecoveryCooldown = 0.35f;
    [SerializeField] private float arrestRecoveryStepDistance = 0.8f;
    [SerializeField] private float arrestProgressThreshold = 0.04f;

    [Header("Animation")]
    [SerializeField] private string walkBool = "IsWalking";
    [SerializeField] private string crouchBool = "IsCrouching";
    [SerializeField] private string sprintBool = "IsSprinting";

    private readonly List<PoliceAI> localPolice = new List<PoliceAI>();
    private readonly List<TargetCandidate> candidates = new List<TargetCandidate>();

    private NavMeshAgent agent;
    private Animator animator;
    private Transform owner;
    private PlayerInventory ownerInventory;
    private ThiefSlaveInteractionAction interactionAction;

    private NpcPickpocketInventory currentTarget;
    private Vector3 currentRearPosition;
    private float currentRisk;
    private float stateTimer;
    private float caughtTimer;
    private float fleeTimer;
    private float stuckTimer;
    private float stealApproachTimer;
    private float navigatingTimer;
    private float nextFleeRepathTime;
    private bool approachFromRear;
    private bool returningWithLoot;
    private bool stealApproachToastShown;
    private bool isCommandedToStay;
    private Vector3 activeFleeDestination;
    private Vector3 lastPosition;
    private PoliceAI leadEscortPolice;
    private PoliceAI rearEscortPolice;
    private Transform jailDestination;
    private float arrestStuckTimer;
    private float arrestNextRecoveryTime;
    private Vector3 arrestLastPosition;

    private bool hasPendingReport;
    private string pendingReportSummary = string.Empty;
    private StealableEntry pendingLoot;
    private bool pendingCommissionPayment;
    private int pendingCommissionAmount;

    [Header("Anti-Stuck")]
    [Tooltip("Max seconds the thief will try to get behind the NPC before stealing from its current position.")]
    [SerializeField] private float maxStealApproachTime = 5f;
    [Tooltip("Max seconds the thief will try to reach engage range before aborting or forcing a steal.")]
    [SerializeField] private float maxNavigatingTime = 8f;

    public WorkerSO WorkerData => workerData;
    public ThiefSlaveState CurrentState { get; private set; } = ThiefSlaveState.Idle;
    public bool HasPendingCommission => pendingCommissionPayment;
    public int PendingCommissionAmount => pendingCommissionAmount;
    public bool HasPendingReport => hasPendingReport;
    public StealableEntry PendingLoot => pendingLoot;
    public bool IsStaying => isCommandedToStay;
    public int SlaveId { get; set; }

    public int Level => HireWorkerAction.GetLevel(SlaveId);

    private float EffectiveSearchRadius
    {
        get
        {
            int lvl = Mathf.Clamp(Level, 1, levelSearchRadiusMultipliers != null && levelSearchRadiusMultipliers.Length > 0 ? levelSearchRadiusMultipliers.Length : 3);
            float mul = (levelSearchRadiusMultipliers != null && levelSearchRadiusMultipliers.Length >= lvl) ? levelSearchRadiusMultipliers[lvl - 1] : 1f;
            return targetSearchRadius * Mathf.Max(0.1f, mul);
        }
    }

    private float LootValueBias
    {
        get
        {
            int lvl = Mathf.Clamp(Level, 1, levelLootValueBias != null && levelLootValueBias.Length > 0 ? levelLootValueBias.Length : 3);
            return (levelLootValueBias != null && levelLootValueBias.Length >= lvl) ? levelLootValueBias[lvl - 1] : 0f;
        }
    }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        interactionAction = GetComponent<ThiefSlaveInteractionAction>();
    }

    private void Update()
    {
        if (owner == null)
            return;

        switch (CurrentState)
        {
            case ThiefSlaveState.Idle:
                UpdateIdle();
                break;
            case ThiefSlaveState.Navigating:
                UpdateNavigating();
                break;
            case ThiefSlaveState.Stealing:
                UpdateStealing();
                break;
            case ThiefSlaveState.Returning:
                UpdateReturning();
                break;
            case ThiefSlaveState.Fleeing:
                UpdateFleeing();
                break;
            case ThiefSlaveState.Arrested:
                UpdateArrested();
                break;
        }

        UpdateAnimation();
    }

    private void OnDisable()
    {
        CleanupLocalPolice();
    }

    private void OnDestroy()
    {
        CleanupLocalPolice();
    }

    public void InitializeOwnedWorker(WorkerSO data, Transform ownerTransform, PlayerInventory inventory, RuntimeAnimatorController controller)
    {
        workerData = data;
        owner = ownerTransform;
        ownerInventory = inventory;
        interactionAction = GetComponent<ThiefSlaveInteractionAction>();

        if (owner == null || ownerInventory == null)
            Debug.LogWarning("[ThiefSlaveAI] Initialized without a valid owner or inventory reference.");

        if (animator != null && controller != null)
            animator.runtimeAnimatorController = controller;
        else if (controller == null)
            Debug.LogWarning("[ThiefSlaveAI] No runtime animator controller was supplied for the thief worker.");

        if (agent != null)
        {
            agent.speed = walkSpeed;
            agent.acceleration = 14f;
            agent.angularSpeed = 480f;
            agent.stoppingDistance = ownerStopDistance;
            agent.isStopped = false;
            agent.updateRotation = true;
            agent.autoBraking = false;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
            agent.avoidancePriority = 35;
        }

        CurrentState = ThiefSlaveState.Idle;
        hasPendingReport = false;
        pendingLoot = null;
        pendingReportSummary = string.Empty;
        activeFleeDestination = transform.position;
        lastPosition = transform.position;
        stuckTimer = 0f;
        RefreshInteractionPrompt();
        Debug.Log($"[ThiefSlaveAI] '{name}' initialized for owner '{owner?.name ?? "Unknown"}' at {transform.position}. Current state: {CurrentState}.");
    }

    public string GetInteractionLabel()
    {
        if (pendingCommissionPayment)
            return "Pay Commission";

        if (hasPendingReport)
            return pendingLoot != null ? "Collect Loot" : "Hear Report";

        return CurrentState == ThiefSlaveState.Idle ? "Manage Thief" : "Check Thief";
    }

    public string GetStatusSummary()
    {
        if (pendingCommissionPayment)
            return $"Awaiting {pendingCommissionAmount} coin commission payment.";

        if (hasPendingReport)
            return pendingReportSummary;

        return CurrentState switch
        {
            ThiefSlaveState.Idle => isCommandedToStay ? "Holding position and waiting for orders." : "Following you and waiting for orders.",
            ThiefSlaveState.Navigating => "Closing in on a target.",
            ThiefSlaveState.Stealing => "Moving in from behind.",
            ThiefSlaveState.Returning => returningWithLoot ? "Heading back with stolen goods." : "Heading back empty-handed.",
            ThiefSlaveState.Fleeing => "Running from the guards.",
            ThiefSlaveState.Arrested => "Caught and being taken to jail.",
            _ => isCommandedToStay ? "Holding position and waiting for orders." : "Following you and waiting for orders."
        };
    }

    public string GetPrimaryActionLabel()
    {
        if (pendingCommissionPayment)
            return $"PAY {pendingCommissionAmount} COIN COMMISSION";

        if (hasPendingReport)
        {
            if (pendingLoot == null)
                return "ACKNOWLEDGE REPORT";

            return pendingLoot.IsCoins ? "COLLECT CUT" : "COLLECT LOOT";
        }

        if (CurrentState == ThiefSlaveState.Arrested)
            return "THIEF WAS CAUGHT";

        return CurrentState == ThiefSlaveState.Idle ? "SEND TO STEAL" : "THIEF IS BUSY";
    }

    public string GetSecondaryActionLabel()
    {
        if (CurrentState == ThiefSlaveState.Arrested)
            return "NO COMMANDS AVAILABLE";

        return isCommandedToStay ? "FOLLOW ME" : "STOP FOLLOWING";
    }

    public void ToggleStayFollow()
    {
        if (CurrentState == ThiefSlaveState.Arrested)
            return;

        isCommandedToStay = !isCommandedToStay;
        if (isCommandedToStay)
        {
            if (CurrentState == ThiefSlaveState.Idle)
                StopAgent();
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Thief Command", "Your thief will hold position.", "T");
        }
        else
        {
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Thief Command", "Your thief will follow you.", "T");
        }
    }

    public bool CanExecutePrimaryAction(out string reason)
    {
        if (pendingCommissionPayment)
        {
            if (ownerInventory != null && ownerInventory.coins < pendingCommissionAmount)
            {
                reason = $"Need {pendingCommissionAmount} coins to pay the thief's commission.";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        if (hasPendingReport)
        {
            reason = string.Empty;
            return true;
        }

        if (CurrentState != ThiefSlaveState.Idle)
        {
            reason = CurrentState == ThiefSlaveState.Arrested
                ? "The guards are taking the thief away."
                : "The thief is already working.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public bool ExecutePrimaryAction(out string feedback)
    {
        if (pendingCommissionPayment)
            return TryPayCommission(out feedback);

        if (hasPendingReport)
            return TryResolveReport(out feedback);

        if (!CanExecutePrimaryAction(out feedback))
            return false;

        if (!TrySelectTarget(out TargetCandidate candidate))
        {
            feedback = "No worthwhile target is available right now.";
            return false;
        }

        currentTarget = candidate.inventory;
        currentRearPosition = candidate.rearPosition;
        currentRisk = candidate.risk;
        approachFromRear = candidate.rearApproach;
        returningWithLoot = false;
        pendingLoot = null;
        pendingReportSummary = string.Empty;
        hasPendingReport = false;
        stateTimer = 0f;
        caughtTimer = 0f;
        fleeTimer = 0f;
        stuckTimer = 0f;
        navigatingTimer = 0f;
        activeFleeDestination = transform.position;
        lastPosition = transform.position;

        SetMovement(walkSpeed, engageDistance);
        SafeSetDestination(currentTarget.transform.position);
        SetState(ThiefSlaveState.Navigating);

        feedback = candidate.visibleWitnesses > 0
            ? "Your thief found a risky mark and is moving in."
            : "Your thief slipped away to find a mark.";

        // Toast: thief dispatched
        ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
            "Thief Dispatched", feedback, "T");

        return true;
    }

    private void UpdateIdle()
    {
        if (hasPendingReport || pendingCommissionPayment)
        {
            StopAgent();
            return;
        }

        if (isCommandedToStay)
        {
            if (agent != null && agent.hasPath)
                StopAgent();
            return;
        }

        float distanceToOwner = Vector3.Distance(transform.position, owner.position);
        if (distanceToOwner <= idleLeashDistance)
        {
            if (agent.hasPath && agent.remainingDistance <= ownerStopDistance + 0.25f)
                StopAgent();
            return;
        }

        SetMovement(walkSpeed, ownerStopDistance);
        SafeSetDestination(owner.position);
        RotateToward(agent.desiredVelocity);
    }

    private void UpdateNavigating()
    {
        if (!ValidateCurrentTarget())
        {
            BeginReturn(null, "The mark slipped away before the theft.", false);
            return;
        }

        if (!HasReachedEngageRange())
        {
            navigatingTimer += Time.deltaTime;

            // Anti-stuck: if the thief has been navigating for too long, handle it.
            if (navigatingTimer >= maxNavigatingTime)
            {
                float distanceToTarget = Vector3.Distance(transform.position, currentTarget.transform.position);
                if (distanceToTarget <= engageDistance * 2.5f)
                {
                    // Close enough — force transition to Stealing from current position.
                    Debug.Log($"[ThiefSlaveAI] '{name}' couldn't reach engage range after {maxNavigatingTime}s but is close ({distanceToTarget:F1}m). Forcing steal.");
                    ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                        "Thief Worker", "Couldn't reach ideal position. Attempting steal from here.", "!");
                    ForceTransitionToStealing();
                }
                else
                {
                    // Too far — abort and return.
                    Debug.Log($"[ThiefSlaveAI] '{name}' couldn't reach target after {maxNavigatingTime}s (distance: {distanceToTarget:F1}m). Aborting.");
                    ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                        "Thief Returned", "Couldn't reach the target. Returning.", "!");
                    BeginReturn(null, "He couldn't reach the mark and came back.", false);
                }
                return;
            }

            SafeSetDestination(currentTarget.transform.position);
            RotateToward(agent.desiredVelocity);
            return;
        }

        ForceTransitionToStealing();
    }

    private void ForceTransitionToStealing()
    {
        if (!TryFindRearPosition(currentTarget.transform, out currentRearPosition))
        {
            currentRearPosition = currentTarget.transform.position - currentTarget.transform.forward * 0.45f;
            approachFromRear = false;
        }
        else
        {
            approachFromRear = true;
        }

        stateTimer = 0f;
        stealApproachTimer = 0f;
        stealApproachToastShown = false;
        SetMovement(crouchSpeed, stealReachDistance);
        SafeSetDestination(currentRearPosition);
        SetState(ThiefSlaveState.Stealing);
    }

    private void UpdateStealing()
    {
        if (!ValidateCurrentTarget())
        {
            BeginReturn(null, "The mark moved off before the theft.", false);
            return;
        }

        if (approachFromRear)
            TryFindRearPosition(currentTarget.transform, out currentRearPosition);

        bool inPosition = HasReachedStealPosition();
        bool behindTarget = IsBehindTarget(currentTarget.transform);

        // Track how long the thief has been trying to get into position.
        if (!inPosition || !behindTarget)
        {
            stealApproachTimer += Time.deltaTime;

            // Anti-stuck: if the thief has been trying for too long,
            // allow stealing from current position.
            if (stealApproachTimer >= maxStealApproachTime)
            {
                if (!stealApproachToastShown)
                {
                    stealApproachToastShown = true;
                    Debug.Log($"[ThiefSlaveAI] '{name}' couldn't get behind NPC after {maxStealApproachTime}s. Stealing from current position.");
                    ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                        "Thief Worker", "Couldn't get behind the target. Attempting from current position.", "!");
                }
                StopAgent();
                FaceTarget(currentTarget.transform.position);
                stateTimer += Time.deltaTime;
            }
            else
            {
                // Keep navigating to the rear position until both conditions are met.
                SafeSetDestination(currentRearPosition);
                RotateToward(agent.desiredVelocity);
            }
        }
        else
        {
            StopAgent();
            FaceTarget(currentTarget.transform.position);
            stateTimer += Time.deltaTime;
        }

        // Detection only begins once the thief is actually in position and attempting the steal.
        if (stateTimer > 0.05f && TickCaughtCheck() && ShouldGetCaught(currentTarget.transform, currentRearPosition, true, approachFromRear))
        {
            StartFleeing(false);
            return;
        }

        if (stateTimer >= stealExecutionTime)
            ResolveStealAttempt();
    }

    private void UpdateReturning()
    {
        SetMovement(walkSpeed, ownerStopDistance);
        SafeSetDestination(owner.position);

        if (Vector3.Distance(transform.position, owner.position) > ownerStopDistance + 0.4f)
        {
            RotateToward(agent.desiredVelocity);
            return;
        }

        StopAgent();
        FaceTarget(owner.position);

        if (!hasPendingReport)
        {
            hasPendingReport = true;
            SetState(ThiefSlaveState.Idle);

            // Toast: thief has returned and awaits collection
            string returnToast = returningWithLoot
                ? "Your thief has returned with loot. Interact to collect."
                : "Your thief has returned. Interact to hear the report.";
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Thief Ready", returnToast, "T");
        }
    }

    private void UpdateFleeing()
    {
        TrimNullPolice();
        if (localPolice.Count == 0)
        {
            BeginReturn(returningWithLoot ? pendingLoot : null, pendingReportSummary, returningWithLoot);
            return;
        }

        SetMovement(sprintSpeed, 0f);
        UpdateStuckTimer();
        if (Time.time >= nextFleeRepathTime || ShouldForceNewFleePath())
        {
            nextFleeRepathTime = Time.time + fleeRepathInterval;
            activeFleeDestination = GetFleeDestination();
            SafeSetDestination(activeFleeDestination);
        }

        bool anyLineOfSight = false;
        for (int i = 0; i < localPolice.Count; i++)
        {
            PoliceAI police = localPolice[i];
            if (police != null && police.HasLineOfSight)
            {
                anyLineOfSight = true;
                break;
            }
        }

        fleeTimer = anyLineOfSight ? 0f : fleeTimer + Time.deltaTime;
        RotateToward(agent.desiredVelocity);

        if (fleeTimer >= localEscapeTime)
        {
            CleanupLocalPolice();
            BeginReturn(returningWithLoot ? pendingLoot : null, pendingReportSummary, returningWithLoot);
        }
    }

    private void UpdateArrested()
    {
        if (jailDestination == null)
        {
            FinalizeArrestAtJail();
            return;
        }

        if (leadEscortPolice == null)
        {
            SafeSetDestination(jailDestination.position);
            UpdateArrestRecovery(jailDestination.position);
            if (agent != null && agent.velocity.sqrMagnitude > 0.02f)
                RotateToward(agent.velocity);
            else if (agent != null && agent.desiredVelocity.sqrMagnitude > 0.02f)
                RotateToward(agent.desiredVelocity);
            else
                RotateToward(jailDestination.position - transform.position);

            if (Vector3.Distance(transform.position, jailDestination.position) <= jailArrivalDistance)
                FinalizeArrestAtJail();

            return;
        }

        Vector3 escortToJail = jailDestination.position - leadEscortPolice.transform.position;
        escortToJail.y = 0f;
        if (escortToJail.sqrMagnitude < 0.01f)
            escortToJail = leadEscortPolice.transform.forward;

        Vector3 desiredFollowPoint = leadEscortPolice.transform.position - escortToJail.normalized * escortFollowDistance;
        if (Vector3.Distance(leadEscortPolice.transform.position, jailDestination.position) <= jailArrivalDistance + 0.15f)
            desiredFollowPoint = jailDestination.position;

        SetMovement(walkSpeed, escortStopDistance);
        SafeSetDestination(desiredFollowPoint);
        UpdateArrestRecovery(desiredFollowPoint);

        if (agent != null && agent.velocity.sqrMagnitude > 0.02f)
            RotateToward(agent.velocity);
        else if (agent != null && agent.desiredVelocity.sqrMagnitude > 0.02f)
            RotateToward(agent.desiredVelocity);
        else
            RotateToward(escortToJail);

        bool policeArrived = Vector3.Distance(leadEscortPolice.transform.position, jailDestination.position) <= jailArrivalDistance;
        bool thiefArrived = Vector3.Distance(transform.position, jailDestination.position) <= jailArrivalDistance + 0.25f;
        if (policeArrived && thiefArrived)
            FinalizeArrestAtJail();
    }

    private void ResolveStealAttempt()
    {
        if (!ValidateCurrentTarget())
        {
            BeginReturn(null, "The mark got away before anything was taken.", false);
            return;
        }

        pendingLoot = TryStealRandomEntry(currentTarget);
        returningWithLoot = pendingLoot != null;
        pendingReportSummary = BuildReturnSummary(pendingLoot, returningWithLoot);

        if (ShouldGetCaught(currentTarget.transform, currentRearPosition, true, approachFromRear))
        {
            StartFleeing(returningWithLoot);
            return;
        }

        BeginReturn(pendingLoot, pendingReportSummary, returningWithLoot);
    }

    private string BuildReturnSummary(StealableEntry loot, bool hasLoot)
    {
        if (!hasLoot || loot == null)
            return "He came back empty-handed this time.";

        return loot.IsCoins
            ? $"He stole {loot.coins} coins and is heading back."
            : $"He stole {loot.item.itemName} and is heading back.";
    }

    private void StartFleeing(bool keepLoot)
    {
        returningWithLoot = keepLoot && pendingLoot != null;
        if (!returningWithLoot)
            pendingLoot = null;

        pendingReportSummary = returningWithLoot
            ? (pendingLoot.IsCoins
                ? $"He got spotted but escaped with {pendingLoot.coins} coins."
                : $"He got spotted but escaped with {pendingLoot.item.itemName}.")
            : "He got spotted and had to run empty-handed.";

        // Toast: thief was spotted
        ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
            "Thief Spotted!", "Your thief was seen! Guards alerted.", "!");

        MeritService.RecordEvent("Slave Caught Stealing");

        if (!SpawnLocalPolice())
        {
            BeginReturn(returningWithLoot ? pendingLoot : null, pendingReportSummary, returningWithLoot);
            return;
        }

        fleeTimer = 0f;
        stuckTimer = 0f;
        nextFleeRepathTime = 0f;
        activeFleeDestination = transform.position;
        lastPosition = transform.position;
        SetState(ThiefSlaveState.Fleeing);
    }

    private void BeginReturn(StealableEntry loot, string summary, bool hasLoot)
    {
        pendingLoot = loot;
        returningWithLoot = hasLoot && loot != null;
        pendingReportSummary = string.IsNullOrWhiteSpace(summary)
            ? BuildReturnSummary(loot, returningWithLoot)
            : summary;

        // Toast: thief is returning
        if (returningWithLoot && loot != null)
        {
            string lootDesc = loot.IsCoins ? $"{loot.coins} coins" : loot.item.itemName;
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Thief Returning", $"Your thief stole {lootDesc} and is heading back.", "$");
        }
        else
        {
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Thief Returning", "Your thief is heading back empty-handed.", "!");
        }

        currentTarget = null;
        stateTimer = 0f;
        caughtTimer = 0f;
        fleeTimer = 0f;
        SetMovement(walkSpeed, ownerStopDistance);
        SafeSetDestination(owner.position);
        SetState(ThiefSlaveState.Returning);
    }

    private bool TryResolveReport(out string feedback)
    {
        if (!hasPendingReport)
        {
            feedback = "The thief has nothing to report right now.";
            return false;
        }

        if (ownerInventory == null)
        {
            feedback = "The player's inventory could not be found.";
            return false;
        }

        if (pendingLoot == null)
        {
            // Empty-handed report: no loot, no commission.
            feedback = pendingReportSummary;
            ClearPendingReport();
            return true;
        }

        // Move to pay-then-receive: set up pending commission. The loot stays held
        // until the player pays.
        int commission;
        if (pendingLoot.IsCoins)
            commission = Mathf.Max(1, Mathf.CeilToInt(pendingLoot.coins * commissionPercent));
        else
            commission = Mathf.Max(1, GetItemCommission(pendingLoot.item));

        pendingCommissionPayment = true;
        pendingCommissionAmount = commission;
        hasPendingReport = false;
        // pendingLoot stays around so we can hand it over after payment.
        pendingReportSummary = string.Empty;

        string lootDesc = pendingLoot.IsCoins ? $"{pendingLoot.coins} coins" : pendingLoot.item.itemName;
        feedback = $"Pay {commission} coin commission to receive {lootDesc}.";
        ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
            "Commission Due", $"Pay {commission} coins to receive {lootDesc}.", "$");
        RefreshInteractionPrompt();
        return true;
    }

    private bool TryPayCommission(out string feedback)
    {
        if (!pendingCommissionPayment || ownerInventory == null)
        {
            feedback = "No commission is pending.";
            return false;
        }

        if (ownerInventory.coins < pendingCommissionAmount)
        {
            feedback = $"You need {pendingCommissionAmount} coins to pay the thief.";
            return false;
        }

        ownerInventory.coins -= pendingCommissionAmount;
        ownerInventory.NotifyUpdates();

        // Deliver the held loot now that the player has paid.
        if (pendingLoot != null)
        {
            if (pendingLoot.IsCoins)
            {
                ownerInventory.AddCoins(pendingLoot.coins);
                ChestLockpickUIController.EnsureInstance()?.ShowStealToast(new StealableEntry { coins = pendingLoot.coins });
                feedback = $"Paid {pendingCommissionAmount} coins. Received {pendingLoot.coins} coins.";
            }
            else if (pendingLoot.item != null)
            {
                ownerInventory.AddItemInInventory(pendingLoot.item);
                ChestLockpickUIController.EnsureInstance()?.ShowStealToast(pendingLoot);
                feedback = $"Paid {pendingCommissionAmount} coins. Received {pendingLoot.item.itemName}.";
            }
            else
            {
                feedback = $"Paid {pendingCommissionAmount} coin commission.";
            }
            ownerInventory.NotifyUpdates();
        }
        else
        {
            feedback = $"Paid {pendingCommissionAmount} coin commission.";
        }

        ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
            "Commission Paid", $"Paid {pendingCommissionAmount} coins to the thief.", "$");

        HireWorkerAction.RecordSuccess(SlaveId);

        pendingLoot = null;
        pendingCommissionPayment = false;
        pendingCommissionAmount = 0;
        return true;
    }

    /// <summary>
    /// Computes the thief's commission for a stolen item: 5% of sellPrice, rounded up.
    /// </summary>
    private int GetItemCommission(ItemSO item)
    {
        if (item == null)
            return 0;

        float rawCommission = item.sellPrice * commissionPercent;
        return Mathf.CeilToInt(rawCommission);
    }

    private void ClearPendingReport()
    {
        hasPendingReport = false;
        pendingLoot = null;
        pendingReportSummary = string.Empty;
        pendingCommissionPayment = false;
        pendingCommissionAmount = 0;
        returningWithLoot = false;
        SetState(ThiefSlaveState.Idle);
    }

    private bool TrySelectTarget(out TargetCandidate selected)
    {
        candidates.Clear();
        selected = default;

        NpcPickpocketInventory[] inventories = Object.FindObjectsByType<NpcPickpocketInventory>(FindObjectsSortMode.None);
        if (inventories == null || inventories.Length == 0)
            return false;

        for (int i = 0; i < inventories.Length; i++)
        {
            NpcPickpocketInventory inventory = inventories[i];
            if (!IsValidTargetInventory(inventory))
                continue;

            if (Vector3.Distance(transform.position, inventory.transform.position) > EffectiveSearchRadius)
                continue;

            bool rearApproach = TryFindRearPosition(inventory.transform, out Vector3 rearPosition);
            float risk = EvaluateRisk(inventory.transform, rearPosition, rearApproach, out int witnessCount);
            candidates.Add(new TargetCandidate
            {
                inventory = inventory,
                rearPosition = rearPosition,
                risk = risk,
                visibleWitnesses = witnessCount,
                rearApproach = rearApproach
            });
        }

        if (candidates.Count == 0)
            return false;

        candidates.Sort((left, right) => left.risk.CompareTo(right.risk));
        float bestRisk = candidates[0].risk;
        if (bestRisk > maxAcceptableTargetRisk)
            return false;

        List<TargetCandidate> shortlist = candidates
            .Where(candidate => candidate.risk <= bestRisk + 1.35f)
            .Take(Mathf.Clamp(candidates.Count, 1, 3))
            .ToList();

        if (shortlist.Count == 0)
            shortlist.Add(candidates[0]);

        if (shortlist.Count > 0 && Random.value < 0.68f)
        {
            selected = shortlist[0];
            return true;
        }

        float totalWeight = 0f;
        for (int i = 0; i < shortlist.Count; i++)
            totalWeight += 1f / Mathf.Pow(Mathf.Max(0.5f, shortlist[i].risk), 2f);

        float pick = Random.Range(0f, totalWeight);
        for (int i = 0; i < shortlist.Count; i++)
        {
            pick -= 1f / Mathf.Pow(Mathf.Max(0.5f, shortlist[i].risk), 2f);
            if (pick <= 0f)
            {
                selected = shortlist[i];
                return true;
            }
        }

        selected = shortlist[shortlist.Count - 1];
        return true;
    }

    private bool IsValidTargetInventory(NpcPickpocketInventory inventory)
    {
        if (inventory == null || !inventory.isActiveAndEnabled || inventory.gameObject == gameObject)
            return false;

        if (!inventory.HasAnything())
            return false;

        if (inventory.GetComponent<PoliceAI>() != null)
            return false;

        if (inventory.GetComponent<ThiefSlaveAI>() != null)
            return false;

        WorkerAI worker = inventory.GetComponent<WorkerAI>();
        if (worker != null && worker.enabled)
            return false;

        return true;
    }

    private float EvaluateRisk(Transform target, Vector3 rearPosition, bool rearApproach, out int visibleWitnesses)
    {
        visibleWitnesses = 0;
        int crowdCount = 0;
        int nearbyPolice = 0;

        NPCVisionDetection[] witnesses = Object.FindObjectsByType<NPCVisionDetection>(FindObjectsSortMode.None);
        Vector3 witnessPoint = rearApproach ? rearPosition + Vector3.up * 1f : target.position + Vector3.up * 1f;

        for (int i = 0; i < witnesses.Length; i++)
        {
            NPCVisionDetection witness = witnesses[i];
            if (witness == null || !witness.isActiveAndEnabled)
                continue;

            if (witness.gameObject == gameObject || witness.transform == target)
                continue;

            float witnessDistance = Vector3.Distance(witness.transform.position, target.position);
            if (witnessDistance <= crowdRadius)
                crowdCount++;

            if (witnessDistance <= witnessCheckRadius && witness.CanSeePoint(witnessPoint))
                visibleWitnesses++;
        }

        PoliceAI[] policeUnits = Object.FindObjectsByType<PoliceAI>(FindObjectsSortMode.None);
        for (int i = 0; i < policeUnits.Length; i++)
        {
            PoliceAI police = policeUnits[i];
            if (police != null && Vector3.Distance(police.transform.position, target.position) <= policeRiskRadius)
                nearbyPolice++;
        }

        float risk = 1f;
        float normalizedDistance = Mathf.Clamp01(Vector3.Distance(transform.position, target.position) / Mathf.Max(1f, EffectiveSearchRadius));
        risk += normalizedDistance * distanceRiskWeight;
        risk += crowdCount * 0.45f;
        risk += visibleWitnesses * 1.55f;
        risk += nearbyPolice * 2.1f;
        risk += rearApproach ? 0.2f : 1.75f;
        risk += Random.Range(0.05f, 0.35f);
        return risk;
    }

    private bool TryFindRearPosition(Transform target, out Vector3 rearPosition)
    {
        Vector3[] samples =
        {
            target.position - (target.forward * rearApproachDistance),
            target.position - (target.forward * rearApproachDistance) + (target.right * 0.45f),
            target.position - (target.forward * rearApproachDistance) - (target.right * 0.45f)
        };

        for (int i = 0; i < samples.Length; i++)
        {
            if (NavMesh.SamplePosition(samples[i], out NavMeshHit hit, 1.25f, NavMesh.AllAreas))
            {
                rearPosition = hit.position;
                return true;
            }
        }

        rearPosition = target.position;
        return false;
    }

    private StealableEntry TryStealRandomEntry(NpcPickpocketInventory inventory)
    {
        // Collect candidate slots with their (peek) values so higher-level thieves
        // can be biased toward more valuable loot.
        List<int> slots = new List<int>();
        List<float> weights = new List<float>();
        float bias = LootValueBias;
        for (int i = 0; i < inventory.SlotCount; i++)
        {
            StealableEntry entry = inventory.GetEntry(i);
            if (entry == null) continue;
            if (!entry.IsCoins && entry.item == null) continue;

            float value = entry.IsCoins ? Mathf.Max(1, entry.coins) : Mathf.Max(1, entry.item != null ? entry.item.sellPrice : 1);
            // Uniform weight + value-based weight, mixed by the level bias.
            float weight = 1f + (bias * value);
            slots.Add(i);
            weights.Add(weight);
        }

        while (slots.Count > 0)
        {
            float total = 0f;
            for (int i = 0; i < weights.Count; i++) total += weights[i];

            int pick = 0;
            if (total > 0f)
            {
                float roll = Random.Range(0f, total);
                for (int i = 0; i < weights.Count; i++)
                {
                    roll -= weights[i];
                    if (roll <= 0f) { pick = i; break; }
                }
            }

            int slotIndex = slots[pick];
            slots.RemoveAt(pick);
            weights.RemoveAt(pick);
            if (inventory.TryStealByIndex(slotIndex, out StealableEntry stolen))
                return stolen;
        }

        return null;
    }

    private bool ValidateCurrentTarget()
    {
        return currentTarget != null && currentTarget.isActiveAndEnabled;
    }

    private bool HasReachedEngageRange()
    {
        if (currentTarget == null)
            return false;

        float directDistance = Vector3.Distance(transform.position, currentTarget.transform.position);
        if (directDistance <= engageDistance + 0.45f)
            return true;

        if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.pathPending)
            return false;

        if (agent.hasPath && agent.remainingDistance <= agent.stoppingDistance + 0.25f)
            return true;

        return !agent.hasPath && directDistance <= engageDistance + 0.8f;
    }

    private bool HasReachedStealPosition()
    {
        if (currentTarget == null)
            return false;

        float rearDistance = Vector3.Distance(transform.position, currentRearPosition);
        if (rearDistance <= stealReachDistance + 0.2f)
            return true;

        float targetDistance = Vector3.Distance(transform.position, currentTarget.transform.position);
        if (targetDistance <= rearApproachDistance + 0.3f)
            return true;

        if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.pathPending)
            return false;

        if (agent.hasPath && agent.remainingDistance <= agent.stoppingDistance + 0.15f)
            return true;

        return !agent.hasPath && rearDistance <= stealReachDistance + 0.35f;
    }

    /// <summary>
    /// Returns true if the thief is positioned behind the target NPC.
    /// Uses a dot-product check between the target's forward direction and
    /// the direction from the target to the thief.
    /// </summary>
    private bool IsBehindTarget(Transform target)
    {
        if (target == null)
            return false;

        Vector3 directionToThief = transform.position - target.position;
        directionToThief.y = 0f;
        directionToThief.Normalize();

        Vector3 targetForward = target.forward;
        targetForward.y = 0f;
        targetForward.Normalize();

        // Dot < 0 means the thief is behind the target.
        // -1 = directly behind, 0 = to the side, +1 = in front.
        float dot = Vector3.Dot(targetForward, directionToThief);
        return dot < -behindDotThreshold;
    }

    private bool TickCaughtCheck()
    {
        caughtTimer += Time.deltaTime;
        if (caughtTimer < caughtCheckInterval)
            return false;

        caughtTimer = 0f;
        return true;
    }

    private bool ShouldGetCaught(Transform target, Vector3 point, bool duringSteal, bool rearApproach)
    {
        NPCVisionDetection[] witnesses = Object.FindObjectsByType<NPCVisionDetection>(FindObjectsSortMode.None);
        NPCVisionDetection firstWitness = null;
        int visibleWitnesses = 0;
        for (int i = 0; i < witnesses.Length; i++)
        {
            NPCVisionDetection witness = witnesses[i];
            if (witness == null || !witness.isActiveAndEnabled)
                continue;

            if (witness.gameObject == gameObject || witness.transform == target)
                continue;

            if (Vector3.Distance(witness.transform.position, point) <= witnessCheckRadius && witness.CanSeePoint(point + Vector3.up * 0.9f))
            {
                visibleWitnesses++;
                if (firstWitness == null)
                    firstWitness = witness;
            }
        }

        // If any NPC witnesses the theft, the thief is caught immediately.
        if (visibleWitnesses > 0)
        {
            // Play the witness's caught-stealing voice line for feedback.
            if (firstWitness != null)
            {
                WitnessNPCVoice witnessVoice = firstWitness.GetComponent<WitnessNPCVoice>();
                if (witnessVoice != null)
                    witnessVoice.SpeakCaughtPhrase(transform);
            }

            Debug.Log($"[ThiefSlaveAI] '{name}' was spotted by {visibleWitnesses} witness(es)! Caught immediately.");
            return true;
        }

        return false;
    }

    private bool SpawnLocalPolice()
    {
        PoliceSpawnManager manager = PoliceSpawnManager.Instance;
        if (manager == null || manager.PolicePrefabAsset == null)
            return false;

        CleanupLocalPolice();
        int spawnCount = Mathf.Max(2, localPoliceCount);
        List<AudioClip> footstepClips = new List<AudioClip>(manager.PoliceFootstepClipSet);

        for (int i = 0; i < spawnCount; i++)
        {
            Vector3 spawnDirection = Quaternion.Euler(0f, (360f / spawnCount) * i, 0f) * Vector3.forward;
            Vector3 desiredPosition = transform.position - (spawnDirection * policeSpawnDistance);
            if (!NavMesh.SamplePosition(desiredPosition, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                hit.position = transform.position;

            GameObject policeObject = Object.Instantiate(manager.PolicePrefabAsset, hit.position, Quaternion.identity);
            PoliceAI policeAI = policeObject.GetComponent<PoliceAI>() ?? policeObject.AddComponent<PoliceAI>();
            policeAI.ConfigureFootsteps(
                manager.EnablePoliceFootsteps,
                footstepClips,
                manager.UseAnimationEventFootsteps,
                manager.OnlyClosestPolicePlaysFootsteps,
                manager.PoliceFootstepVolume);
            policeAI.StartChase(transform, OnPoliceCaughtThief, false);
            localPolice.Add(policeAI);
        }

        return localPolice.Count > 0;
    }

    private void OnPoliceCaughtThief(GameObject caughtTarget)
    {
        if (caughtTarget != gameObject || ownerInventory == null)
            return;

        PoliceSpawnManager manager = PoliceSpawnManager.Instance;
        Transform arrestPoint = manager != null ? manager.ThiefJailPoint : null;
        PoliceAI arrestingOfficer = GetNearestPoliceUnit();
        PoliceAI rearGuardOfficer = GetNearestPoliceUnit(arrestingOfficer);

        if (arrestPoint == null || arrestingOfficer == null)
        {
            CleanupLocalPolice();

            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Thief Caught!", "Your thief was caught by the guards and has been lost.", "!");

            if (SlaveId > 0)
                HireWorkerAction.RemoveOwnedById(SlaveId);
            else if (workerData != null)
                HireWorkerAction.DisownWorker(workerData.workerType);

            ownerInventory.NotifyUpdates();
            Destroy(gameObject);
            return;
        }

        BeginArrestEscort(arrestingOfficer, rearGuardOfficer, arrestPoint);
    }

    private void CleanupLocalPolice()
    {
        for (int i = 0; i < localPolice.Count; i++)
        {
            PoliceAI police = localPolice[i];
            if (police == null)
                continue;

            police.StopChase();
            Destroy(police.gameObject);
        }

        localPolice.Clear();
    }

    private void BeginArrestEscort(PoliceAI arrestingOfficer, PoliceAI rearGuardOfficer, Transform arrestPoint)
    {
        leadEscortPolice = arrestingOfficer;
        rearEscortPolice = rearGuardOfficer;
        jailDestination = arrestPoint;
        currentTarget = null;
        pendingLoot = null;
        pendingReportSummary = string.Empty;
        pendingCommissionPayment = false;
        pendingCommissionAmount = 0;
        hasPendingReport = false;
        returningWithLoot = false;
        isCommandedToStay = false;
        arrestStuckTimer = 0f;
        arrestNextRecoveryTime = 0f;
        arrestLastPosition = transform.position;
        fleeTimer = 0f;
        caughtTimer = 0f;
        stateTimer = 0f;

        if (interactionAction == null)
            interactionAction = GetComponent<ThiefSlaveInteractionAction>();

        if (interactionAction != null)
            interactionAction.enabled = false;

        InteractionPromptUI.Instance?.HidePrompt();

        for (int i = localPolice.Count - 1; i >= 0; i--)
        {
            PoliceAI police = localPolice[i];
            if (police == null)
            {
                localPolice.RemoveAt(i);
                continue;
            }

            if (police == arrestingOfficer || police == rearGuardOfficer)
                continue;

            police.StopChase();
            Destroy(police.gameObject);
            localPolice.RemoveAt(i);
        }

        localPolice.Clear();
        localPolice.Add(arrestingOfficer);
        if (rearGuardOfficer != null)
            localPolice.Add(rearGuardOfficer);
        arrestingOfficer.StartEscort(arrestPoint);
        rearGuardOfficer?.StartEscortRearGuard(transform, arrestPoint);

        ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
            "Thief Caught!", "Your thief was caught and is being taken to jail.", "!");

        if (SlaveId > 0)
            HireWorkerAction.RemoveOwnedById(SlaveId);
        else if (workerData != null)
            HireWorkerAction.DisownWorker(workerData.workerType);

        ownerInventory.NotifyUpdates();
        SetMovement(walkSpeed, escortStopDistance);
        if (agent != null)
            agent.avoidancePriority = 42;
        SetState(ThiefSlaveState.Arrested);
    }

    private void FinalizeArrestAtJail()
    {
        StopAgent();

        if (leadEscortPolice != null)
        {
            leadEscortPolice.StopEscort();
            Destroy(leadEscortPolice.gameObject);
            leadEscortPolice = null;
        }

        if (rearEscortPolice != null)
        {
            rearEscortPolice.StopEscort();
            Destroy(rearEscortPolice.gameObject);
            rearEscortPolice = null;
        }

        localPolice.Clear();
        Destroy(gameObject);
    }

    private PoliceAI GetNearestPoliceUnit(PoliceAI excludedPolice = null)
    {
        PoliceAI nearestPolice = null;
        float nearestDistance = float.MaxValue;

        for (int i = 0; i < localPolice.Count; i++)
        {
            PoliceAI police = localPolice[i];
            if (police == null || police == excludedPolice)
                continue;

            float distance = Vector3.SqrMagnitude(police.transform.position - transform.position);
            if (distance >= nearestDistance)
                continue;

            nearestDistance = distance;
            nearestPolice = police;
        }

        return nearestPolice;
    }

    private void UpdateArrestRecovery(Vector3 targetPosition)
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return;

        float stoppingDistance = Mathf.Max(agent.stoppingDistance, 0.1f);
        float distanceToGoal = Vector3.Distance(transform.position, targetPosition);
        float movedDistance = Vector3.Distance(transform.position, arrestLastPosition);
        arrestLastPosition = transform.position;

        bool shouldBeMoving = distanceToGoal > stoppingDistance + 0.35f;
        bool movingSlowly = !agent.pathPending && agent.velocity.sqrMagnitude < 0.03f;
        bool pathBad = !agent.pathPending && agent.hasPath && agent.pathStatus != NavMeshPathStatus.PathComplete;

        if ((shouldBeMoving && movingSlowly && movedDistance < arrestProgressThreshold) || pathBad)
            arrestStuckTimer += Time.deltaTime;
        else
            arrestStuckTimer = 0f;

        if (arrestStuckTimer < arrestStuckRepathTime || Time.time < arrestNextRecoveryTime)
            return;

        arrestNextRecoveryTime = Time.time + arrestRecoveryCooldown;

        if (arrestStuckTimer >= arrestStuckWarpTime && TryWarpArrestAhead(targetPosition))
        {
            arrestStuckTimer = 0f;
            SafeSetDestination(targetPosition);
            return;
        }

        if (TryRecoverArrestPath(targetPosition))
            return;

        SafeSetDestination(targetPosition);
    }

    private bool TryRecoverArrestPath(Vector3 targetPosition)
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return false;

        Vector3 toTarget = targetPosition - transform.position;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.001f)
            toTarget = transform.forward;

        Vector3 direction = toTarget.normalized;
        float sampleDistance = Mathf.Clamp(toTarget.magnitude, 0.8f, 2f);
        float[] angleOffsets = { 0f, 25f, -25f, 45f, -45f };

        for (int i = 0; i < angleOffsets.Length; i++)
        {
            Vector3 sampleDirection = Quaternion.Euler(0f, angleOffsets[i], 0f) * direction;
            Vector3 samplePoint = transform.position + sampleDirection * sampleDistance;
            if (!NavMesh.SamplePosition(samplePoint, out NavMeshHit hit, 2.2f, NavMesh.AllAreas))
                continue;

            NavMeshPath recoveryPath = new NavMeshPath();
            if (!agent.CalculatePath(hit.position, recoveryPath) || recoveryPath.status != NavMeshPathStatus.PathComplete)
                continue;

            agent.ResetPath();
            agent.SetDestination(hit.position);
            return true;
        }

        return false;
    }

    private bool TryWarpArrestAhead(Vector3 targetPosition)
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return false;

        Vector3 toTarget = targetPosition - transform.position;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.04f)
            return false;

        float stepDistance = Mathf.Min(arrestRecoveryStepDistance, Mathf.Max(0.3f, toTarget.magnitude - 0.2f));
        Vector3 desiredPosition = transform.position + toTarget.normalized * stepDistance;
        if (!NavMesh.SamplePosition(desiredPosition, out NavMeshHit hit, 1.8f, NavMesh.AllAreas))
            return false;

        if (Vector3.Distance(hit.position, transform.position) < 0.22f)
            return false;

        agent.Warp(hit.position);
        arrestLastPosition = hit.position;
        return true;
    }

    private void TrimNullPolice()
    {
        for (int i = localPolice.Count - 1; i >= 0; i--)
        {
            if (localPolice[i] == null)
                localPolice.RemoveAt(i);
        }
    }

    private Vector3 GetFleeDestination()
    {
        Vector3 fleeDirection = transform.position - owner.position;
        if (fleeDirection.sqrMagnitude < 0.1f)
            fleeDirection = transform.forward;

        Vector3 policeCenter = Vector3.zero;
        int validPolice = 0;
        for (int i = 0; i < localPolice.Count; i++)
        {
            if (localPolice[i] == null)
                continue;

            policeCenter += localPolice[i].transform.position;
            validPolice++;
        }

        if (validPolice > 0)
            fleeDirection += transform.position - (policeCenter / validPolice);

        if (currentTarget != null)
            fleeDirection += transform.position - currentTarget.transform.position;

        fleeDirection.y = 0f;
        if (fleeDirection.sqrMagnitude < 0.1f)
            fleeDirection = transform.forward;

        fleeDirection.Normalize();
        Vector3 bestPosition = transform.position + (fleeDirection * 4f);
        float bestScore = float.MinValue;
        float[] angleOffsets = { 0f, 30f, -30f, 55f, -55f, 85f, -85f, 140f, -140f };
        float[] distanceMultipliers = { 1f, 0.8f, 1.15f };

        for (int i = 0; i < angleOffsets.Length; i++)
        {
            Vector3 sampleDirection = Quaternion.Euler(0f, angleOffsets[i], 0f) * fleeDirection;
            for (int j = 0; j < distanceMultipliers.Length; j++)
            {
                Vector3 desiredPosition = transform.position + (sampleDirection * (fleeTargetDistance * distanceMultipliers[j]));
                if (!NavMesh.SamplePosition(desiredPosition, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                    continue;

                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    NavMeshPath path = new NavMeshPath();
                    if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete)
                        continue;
                }

                float score = Vector3.Distance(hit.position, transform.position);
                if (validPolice > 0)
                    score += Vector3.Distance(hit.position, policeCenter / validPolice) * 1.2f;
                if (currentTarget != null)
                    score += Vector3.Distance(hit.position, currentTarget.transform.position) * 0.4f;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestPosition = hit.position;
                }
            }
        }

        return bestPosition;
    }

    private void SafeSetDestination(Vector3 destination)
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return;

        if (NavMesh.SamplePosition(destination, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            destination = hit.position;

        agent.isStopped = false;
        agent.SetDestination(destination);
    }

    private void StopAgent()
    {
        if (agent == null || !agent.enabled)
            return;

        agent.isStopped = true;
        agent.ResetPath();
    }

    private void SetMovement(float speed, float stoppingDistance)
    {
        if (agent == null || !agent.enabled)
            return;

        agent.speed = speed;
        agent.stoppingDistance = stoppingDistance;
        agent.isStopped = false;
    }

    private void SetState(ThiefSlaveState newState)
    {
        CurrentState = newState;
        RefreshInteractionPrompt();
    }

    private void RefreshInteractionPrompt()
    {
        if (interactionAction == null)
            interactionAction = GetComponent<ThiefSlaveInteractionAction>();

        interactionAction?.RefreshPromptState();
    }

    private void UpdateAnimation()
    {
        if (animator == null)
            return;

        bool isSprinting = CurrentState == ThiefSlaveState.Fleeing;
        bool isCrouching = CurrentState == ThiefSlaveState.Stealing;
        bool isWalking = !isSprinting && !isCrouching && agent != null && agent.velocity.sqrMagnitude > 0.02f;

        SetAnimatorBool(walkBool, isWalking);
        SetAnimatorBool(crouchBool, isCrouching);
        SetAnimatorBool(sprintBool, isSprinting);
    }

    private void SetAnimatorBool(string parameterName, bool value)
    {
        if (animator == null || string.IsNullOrWhiteSpace(parameterName))
            return;

        for (int i = 0; i < animator.parameterCount; i++)
        {
            AnimatorControllerParameter parameter = animator.parameters[i];
            if (parameter.type == AnimatorControllerParameterType.Bool && parameter.name == parameterName)
            {
                animator.SetBool(parameterName, value);
                return;
            }
        }
    }

    private void FaceTarget(Vector3 targetPosition)
    {
        Vector3 direction = targetPosition - transform.position;
        RotateToward(direction);
    }

    private void RotateToward(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * turnSmoothing);
    }

    private void UpdateStuckTimer()
    {
        float movedDistance = Vector3.Distance(transform.position, lastPosition);
        lastPosition = transform.position;

        bool movingSlowly = agent == null || agent.pathPending
            ? false
            : agent.velocity.sqrMagnitude < 0.05f;

        bool stillFarFromGoal = Vector3.Distance(transform.position, activeFleeDestination) > 1.6f;
        if (movedDistance < 0.04f && movingSlowly && stillFarFromGoal)
        {
            stuckTimer += Time.deltaTime;
            return;
        }

        stuckTimer = 0f;
    }

    private bool ShouldForceNewFleePath()
    {
        if (stuckTimer >= 0.65f)
            return true;

        if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.pathPending)
            return false;

        return agent.pathStatus != NavMeshPathStatus.PathComplete;
    }
}
