using System.Collections.Generic;
using C__Classes.Activites;
using Code.Inventory.SO;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Animator))]
public class FisherSlaveAI : MonoBehaviour
{
    public enum FisherSlaveState
    {
        Idle,
        Navigating,
        Fishing,
        Returning
    }

    [Header("Identity")]
    [SerializeField] private WorkerSO workerData;

    [Header("Movement")]
    [SerializeField] private float idleLeashDistance = 3f;
    [SerializeField] private float ownerStopDistance = 1.8f;
    [SerializeField] private float walkSpeed = 3.5f;
    [SerializeField] private float spotStopDistance = 0.2f;
    [SerializeField] private float turnSmoothing = 10f;

    [Header("Fishing")]
    [Tooltip("Cast/wait/reel times before any level multiplier is applied.")]
    [SerializeField] private float castDuration = 4f;
    [SerializeField] private float waitForBiteDuration = 6f;
    [SerializeField] private float reelDuration = 2.5f;
    [Tooltip("Per-level total-time multiplier. Lower = faster.")]
    [SerializeField] private float[] levelSpeedMultipliers = { 1.5f, 1.1f, 0.8f };
    [Tooltip("Random sea animal pool. Catches are tiered by sellPrice and gated by level.")]
    [SerializeField] private List<SeaAnimalsSO> possibleCatches = new List<SeaAnimalsSO>();

    [Header("Commission")]
    [Range(0f, 1f)] public float commissionPercent = 0.05f;

    [Header("Animation")]
    [SerializeField] private string walkBool = "IsWalking";
    [SerializeField] private string fishingBool = "IsFishing";
    [SerializeField] private string castTrigger = "Cast";

    private NavMeshAgent agent;
    private Animator animator;
    private Transform owner;
    private PlayerInventory ownerInventory;
    private ThiefSlaveInteractionAction interactionAction;

    private FishingSpotAction currentSpot;
    private float fishingTimer;
    private float fishingTotalDuration;
    private SeaAnimalsSO pendingCatch;
    private bool hasPendingCatch;
    private bool pendingCommissionPayment;
    private int pendingCommissionAmount;
    private bool isCommandedToStay;

    public WorkerSO WorkerData => workerData;
    public FisherSlaveState CurrentState { get; private set; } = FisherSlaveState.Idle;
    public bool IsStaying => isCommandedToStay;
    public bool HasPendingCatch => hasPendingCatch;
    public SeaAnimalsSO PendingCatch => pendingCatch;
    public bool HasPendingCommission => pendingCommissionPayment;
    public int PendingCommissionAmount => pendingCommissionAmount;
    public int SlaveId { get; set; }

    public int Level => HireWorkerAction.GetLevel(SlaveId);

    public bool CanAcceptAssignments => CurrentState == FisherSlaveState.Idle && !hasPendingCatch && !pendingCommissionPayment;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        interactionAction = GetComponent<ThiefSlaveInteractionAction>();
    }

    public void InitializeOwnedWorker(WorkerSO data, Transform ownerTransform, PlayerInventory inventory, RuntimeAnimatorController controller)
    {
        workerData = data;
        owner = ownerTransform;
        ownerInventory = inventory;
        interactionAction = GetComponent<ThiefSlaveInteractionAction>();

        if (animator != null && controller != null)
            animator.runtimeAnimatorController = controller;

        if (agent != null)
        {
            agent.speed = walkSpeed;
            agent.acceleration = 14f;
            agent.angularSpeed = 480f;
            agent.stoppingDistance = ownerStopDistance;
            agent.isStopped = false;
            agent.updateRotation = true;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
            agent.avoidancePriority = 35;
        }

        CurrentState = FisherSlaveState.Idle;
        RefreshInteractionPrompt();
    }

    private void Update()
    {
        if (owner == null)
            return;

        switch (CurrentState)
        {
            case FisherSlaveState.Idle:
                UpdateIdle();
                break;
            case FisherSlaveState.Navigating:
                UpdateNavigating();
                break;
            case FisherSlaveState.Fishing:
                UpdateFishing();
                break;
            case FisherSlaveState.Returning:
                UpdateReturning();
                break;
        }

        UpdateAnimation();
    }

    public string GetInteractionLabel()
    {
        if (pendingCommissionPayment)
            return "Pay Commission";
        if (hasPendingCatch)
            return "Collect Catch";
        return CurrentState == FisherSlaveState.Idle ? "Manage Fisher" : "Check Fisher";
    }

    public string GetStatusSummary()
    {
        if (pendingCommissionPayment)
            return $"Awaiting {pendingCommissionAmount} coin commission.";
        if (hasPendingCatch)
            return pendingCatch != null
                ? $"Returned with {pendingCatch.itemName}. Pay {pendingCommissionAmount} coins to collect."
                : "He came back empty-handed.";
        return CurrentState switch
        {
            FisherSlaveState.Idle => isCommandedToStay ? "Holding position." : "Following you and waiting.",
            FisherSlaveState.Navigating => "Heading to the fishing spot.",
            FisherSlaveState.Fishing => "Fishing at the water's edge.",
            FisherSlaveState.Returning => "Heading back with the catch.",
            _ => "Idle."
        };
    }

    public string GetPrimaryActionLabel()
    {
        if (pendingCommissionPayment)
            return $"PAY {pendingCommissionAmount} COIN COMMISSION";
        if (hasPendingCatch)
            return pendingCatch != null ? "COLLECT CATCH" : "ACKNOWLEDGE REPORT";
        return CurrentState == FisherSlaveState.Idle ? "SEND TO FISH" : "FISHER IS BUSY";
    }

    public string GetSecondaryActionLabel()
    {
        return isCommandedToStay ? "FOLLOW ME" : "STOP FOLLOWING";
    }

    public void ToggleStayFollow()
    {
        isCommandedToStay = !isCommandedToStay;
        if (isCommandedToStay)
        {
            if (CurrentState == FisherSlaveState.Idle)
                StopAgent();
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Fisher Command", "Your fisher will hold position.", "F");
        }
        else
        {
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Fisher Command", "Your fisher will follow you.", "F");
        }
    }

    public bool CanCollect(out string reason)
    {
        if (pendingCommissionPayment)
        {
            if (ownerInventory != null && ownerInventory.coins < pendingCommissionAmount)
            {
                reason = $"Need {pendingCommissionAmount} coins to pay the fisher.";
                return false;
            }
            reason = string.Empty;
            return true;
        }
        if (hasPendingCatch)
        {
            reason = string.Empty;
            return true;
        }
        reason = "The fisher has nothing to collect.";
        return false;
    }

    public bool ExecuteCollect(out string feedback)
    {
        if (pendingCommissionPayment)
            return TryPayCommission(out feedback);

        if (!hasPendingCatch)
        {
            feedback = "Nothing to collect.";
            return false;
        }
        if (ownerInventory == null)
        {
            feedback = "The player inventory could not be found.";
            return false;
        }

        if (pendingCatch != null)
        {
            // Stage 1: become "pending commission". Player must pay before receiving the fish.
            pendingCommissionAmount = Mathf.Max(1, Mathf.CeilToInt(pendingCatch.sellPrice * commissionPercent));
            pendingCommissionPayment = true;
            hasPendingCatch = false;
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Commission Due", $"Pay {pendingCommissionAmount} coins to receive {pendingCatch.itemName}.", "$");
            feedback = $"Pay {pendingCommissionAmount} coin commission to receive {pendingCatch.itemName}.";
            return true;
        }

        // Empty-handed report.
        hasPendingCatch = false;
        pendingCatch = null;
        SetState(FisherSlaveState.Idle);
        feedback = "Acknowledged the empty report.";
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
            feedback = $"You need {pendingCommissionAmount} coins to pay the fisher.";
            return false;
        }

        ownerInventory.coins -= pendingCommissionAmount;
        ownerInventory.NotifyUpdates();

        if (pendingCatch != null)
        {
            string catchName = pendingCatch.itemName;
            if (!ownerInventory.AddItemInInventory(pendingCatch, true, "Caught"))
            {
                ownerInventory.coins += pendingCommissionAmount;
                ownerInventory.NotifyUpdates();
                ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                    "Inventory Full", $"Make room before collecting {catchName}.", "!");
                feedback = $"Inventory full. Make room before collecting {catchName}.";
                return false;
            }

            ownerInventory.NotifyUpdates();
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Catch Collected", $"Paid {pendingCommissionAmount} coins. Received {catchName}.", "F");
            feedback = $"Paid {pendingCommissionAmount} coins. Received {catchName}.";
        }
        else
        {
            feedback = $"Paid {pendingCommissionAmount} coin commission.";
        }

        // Record success once payment goes through.
        HireWorkerAction.RecordSuccess(SlaveId);

        pendingCatch = null;
        pendingCommissionPayment = false;
        pendingCommissionAmount = 0;
        SetState(FisherSlaveState.Idle);
        return true;
    }

    public bool AssignFishingSpot(FishingSpotAction spot, BaitSO bait, out string feedback)
    {
        feedback = string.Empty;

        if (CurrentState != FisherSlaveState.Idle || hasPendingCatch || pendingCommissionPayment)
        {
            feedback = "The fisher is already busy.";
            return false;
        }
        if (spot == null)
        {
            feedback = "No fishing spot was provided.";
            return false;
        }
        if (ownerInventory == null)
        {
            feedback = "The player inventory could not be found.";
            return false;
        }
        if (bait == null || ownerInventory.CountItem(bait) <= 0)
        {
            feedback = "You need bait to send the fisher fishing.";
            return false;
        }

        ownerInventory.RemoveItemFromInventory(bait, 1, true, "Used");
        ownerInventory.NotifyUpdates();

        currentSpot = spot;
        SetMovement(walkSpeed, spotStopDistance);
        SafeSetDestination(GetSpotPosition(spot));
        SetState(FisherSlaveState.Navigating);

        ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
            "Fisher Dispatched", "Your fisher is heading to the water.", "F");

        feedback = "Fisher dispatched.";
        return true;
    }

    private void UpdateIdle()
    {
        if (hasPendingCatch || pendingCommissionPayment)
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
        if (currentSpot == null)
        {
            BeginReturn(null);
            return;
        }

        Vector3 spotPos = GetSpotPosition(currentSpot);
        if (HasArrived(spotPos))
        {
            StopAgent();
            FaceLookTarget(currentSpot);
            fishingTimer = 0f;
            fishingTotalDuration = (castDuration + waitForBiteDuration + reelDuration) * GetLevelSpeedMultiplier();
            SetState(FisherSlaveState.Fishing);
            return;
        }

        SafeSetDestination(spotPos);
        RotateToward(agent.desiredVelocity);
    }

    private void UpdateFishing()
    {
        if (currentSpot == null)
        {
            BeginReturn(null);
            return;
        }

        StopAgent();
        FaceLookTarget(currentSpot);

        fishingTimer += Time.deltaTime;
        if (fishingTimer >= fishingTotalDuration)
        {
            pendingCatch = PickRandomCatchForLevel();
            BeginReturn(pendingCatch);
        }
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

        if (!hasPendingCatch)
        {
            hasPendingCatch = true;
            SetState(FisherSlaveState.Idle);

            string toast = pendingCatch != null
                ? $"Your fisher returned with {pendingCatch.itemName}. Interact to collect."
                : "Your fisher returned empty-handed.";
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Fisher Ready", toast, "F");
        }
    }

    private void BeginReturn(SeaAnimalsSO caught)
    {
        pendingCatch = caught;
        currentSpot = null;
        SetMovement(walkSpeed, ownerStopDistance);
        SafeSetDestination(owner.position);
        SetState(FisherSlaveState.Returning);
    }

    private float GetLevelSpeedMultiplier()
    {
        int lvl = Mathf.Clamp(Level, 1, levelSpeedMultipliers.Length);
        return levelSpeedMultipliers[lvl - 1];
    }

    /// <summary>
    /// Tiered selection by sellPrice. Level 1 picks from the cheapest third,
    /// level 2 from the cheapest two-thirds, level 3 picks anything (biased
    /// toward higher-price fish).
    /// </summary>
    private SeaAnimalsSO PickRandomCatchForLevel()
    {
        if (possibleCatches == null || possibleCatches.Count == 0)
            return null;

        List<SeaAnimalsSO> valid = new List<SeaAnimalsSO>();
        for (int i = 0; i < possibleCatches.Count; i++)
        {
            if (possibleCatches[i] != null)
                valid.Add(possibleCatches[i]);
        }
        if (valid.Count == 0) return null;

        valid.Sort((a, b) => a.sellPrice.CompareTo(b.sellPrice));

        int lvl = Mathf.Clamp(Level, 1, 3);
        int allowedCount = lvl switch
        {
            1 => Mathf.Max(1, valid.Count / 3),
            2 => Mathf.Max(1, (valid.Count * 2) / 3),
            _ => valid.Count
        };

        List<SeaAnimalsSO> pool = valid.GetRange(0, allowedCount);

        if (lvl < 3)
        {
            return pool[Random.Range(0, pool.Count)];
        }

        // Level 3: bias toward higher-price fish.
        float totalWeight = 0f;
        for (int i = 0; i < pool.Count; i++)
            totalWeight += Mathf.Max(1, pool[i].sellPrice);

        float roll = Random.Range(0f, totalWeight);
        for (int i = 0; i < pool.Count; i++)
        {
            roll -= Mathf.Max(1, pool[i].sellPrice);
            if (roll <= 0f)
                return pool[i];
        }
        return pool[pool.Count - 1];
    }

    private Vector3 GetSpotPosition(FishingSpotAction spot)
    {
        Vector3 raw = spot.WorkerStandPoint != null ? spot.WorkerStandPoint.position : spot.transform.position;
        if (NavMesh.SamplePosition(raw, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
            return hit.position;
        return raw;
    }

    private bool HasArrived(Vector3 destination)
    {
        if (Vector3.Distance(transform.position, destination) <= spotStopDistance + 0.25f)
            return true;
        if (agent == null || agent.pathPending)
            return false;
        return agent.hasPath && agent.remainingDistance <= agent.stoppingDistance + 0.15f;
    }

    private void FaceLookTarget(FishingSpotAction spot)
    {
        Vector3 lookPoint = spot.WaterFacingTarget != null
            ? spot.WaterFacingTarget.position
            : spot.transform.position + spot.transform.forward;
        FaceTarget(lookPoint);
    }

    private void FaceTarget(Vector3 worldPos)
    {
        Vector3 dir = worldPos - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f)
            return;
        Quaternion target = Quaternion.LookRotation(dir.normalized);
        transform.rotation = Quaternion.Slerp(transform.rotation, target, Time.deltaTime * turnSmoothing * 2f);
    }

    private void RotateToward(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;
        Quaternion target = Quaternion.LookRotation(direction.normalized);
        transform.rotation = Quaternion.Slerp(transform.rotation, target, Time.deltaTime * turnSmoothing);
    }

    private void UpdateAnimation()
    {
        if (animator == null)
            return;

        bool isFishing = CurrentState == FisherSlaveState.Fishing;
        bool isWalking = !isFishing && agent != null && agent.velocity.sqrMagnitude > 0.02f;

        SetAnimatorBool(walkBool, isWalking);
        SetAnimatorBool(fishingBool, isFishing);
    }

    private void SetAnimatorBool(string name, bool value)
    {
        if (animator == null || string.IsNullOrWhiteSpace(name))
            return;
        for (int i = 0; i < animator.parameterCount; i++)
        {
            AnimatorControllerParameter p = animator.parameters[i];
            if (p.type == AnimatorControllerParameterType.Bool && p.name == name)
            {
                animator.SetBool(name, value);
                return;
            }
        }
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

    private void SetState(FisherSlaveState newState)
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
}
