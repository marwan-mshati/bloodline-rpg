// PoliceAI.cs
using System.Collections;
using System.Collections.Generic;
using System;
using UnityEngine;
using UnityEngine.AI;
using C__Classes.Activites;
using C__Classes.PlayerAttributes;
using Random = UnityEngine.Random;

namespace C__Classes.Npcs
{
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(AudioSource))]
    public class PoliceAI : MonoBehaviour
    {
        [Header("Chase Settings")]
        [SerializeField] private float chaseSpeed = 5.5f;
        [SerializeField] private float searchSpeed = 3f;
        [SerializeField] private float updateRate = 0.2f;
        [SerializeField] private float catchDistance = 1.5f;

        [Header("Vision Settings")]
        [SerializeField] private float visionRange = 15f;
        [SerializeField] private float visionAngle = 120f;
        [SerializeField] private float peripheralVisionRange = 5f;
        [SerializeField] private LayerMask obstacleLayers; // set to Nothing to ignore walls
        [SerializeField] private float eyeHeight = 1.6f;

        [Header("Hearing Settings")]
        [SerializeField] private float hearingRange = 12f;

        [Tooltip("Chance that a 'hearing check' succeeds when moving")]
        [SerializeField][Range(0f, 1f)] private float hearingAccuracyMoving = 0.8f;

        [Tooltip("How often we attempt hearing checks")]
        [SerializeField] private float hearingUpdateInterval = 0.35f;

        [Header("Hearing While Stopped")]
        [SerializeField] private bool allowIdleHearing = true;

        [Tooltip("Chance that a 'hearing check' succeeds when stopped. Keep low.")]
        [SerializeField][Range(0f, 1f)] private float hearingAccuracyIdle = 0.12f;

        [Tooltip("Extra cooldown for idle hearing so it does not spam updates")]
        [SerializeField] private float idleHearingInterval = 1.2f;

        [Header("Only Hear When Player Moves")]
        [SerializeField] private float minPlayerSpeedToHear = 0.35f;

        [Header("Rotation")]
        [SerializeField] private float turnSpeed = 540f;
        [SerializeField] private float scanTurnSpeed = 720f;

        [Header("Debug")]
        [SerializeField] private bool showDebugGizmos = true;

        [Header("Escort Settings")]
        [SerializeField] private float escortSpeed = 3.1f;
        [SerializeField] private float escortArrivalDistance = 1.15f;
        [SerializeField] private float escortFollowDistance = 1.2f;
        [SerializeField] private float escortFollowStopDistance = 0.7f;
        [SerializeField] private float escortStuckRepathTime = 0.6f;
        [SerializeField] private float escortStuckWarpTime = 1.5f;
        [SerializeField] private float escortRecoveryCooldown = 0.35f;
        [SerializeField] private float escortRecoveryStepDistance = 0.9f;
        [SerializeField] private float escortProgressThreshold = 0.045f;

        // -------------------- NEW: Animation wiring --------------------
        [Header("Animation")]
        [SerializeField] private string speedParam = "Speed";
        [SerializeField] private float speedDampTime = 0.1f;

        [Header("Footsteps")]
        [SerializeField] private bool enableFootsteps = true;
        [SerializeField] private bool useAnimationEventFootsteps = false;
        [SerializeField] private bool onlyClosestPolicePlaysFootsteps = true;
        [SerializeField] private List<AudioClip> footstepClips = new List<AudioClip>();
        [SerializeField][Range(0f, 1f)] private float footstepVolume = 0.9f;
        [SerializeField] private float minMovementSpeedForFootsteps = 0.2f;
        [SerializeField] private float footstepStopGraceTime = 0.35f;
        [SerializeField] private float footstepOwnerSwitchDistance = 0.75f;
        [SerializeField] private float walkStepInterval = 0.62f;
        [SerializeField] private float chaseStepInterval = 0.42f;
        [SerializeField] private Vector2 footstepPitchRange = new Vector2(0.97f, 1.03f);
        [SerializeField][Range(0.3f, 1f)] private float singleClipReplayProgress = 0.7f;
        [SerializeField] private float loopingSingleClipMinDuration = 0.9f;
        [SerializeField] private AudioSource footstepSource;

        [Header("Chase Voice")]
        [SerializeField] private bool enableChaseVoice = true;
        [SerializeField] private float firstVoiceDelayAfterSpawn = 0.15f;
        [SerializeField] private float minChaseVoiceInterval = 2.4f;
        [SerializeField] private float maxChaseVoiceInterval = 4.2f;
        [SerializeField] private float maxChaseVoiceDistance = 18f;
        [SerializeField]
        private List<string> chaseVoiceLines = new List<string>
        {
            "Stop! Stop right there!",
            "You there, stop!",
            "Stop! you Thief!",
            "Stop right there thief!"
        };

        [Header("Search Voice (Evading Phase)")]
        [SerializeField] private bool enableSearchVoice = true;
        [SerializeField]
        private float minSearchVoiceInterval = 3.2f;
        [SerializeField] private float maxSearchVoiceInterval = 5.5f;
        [SerializeField] private float maxSearchVoiceDistance = 22f;
        [SerializeField]
        private List<string> searchVoiceLines = new List<string>
        {
            "Have you seen him?",
            "Did you see where he went?",
            "Go look there! I will check the corners!",
            "Spread out! Check every corner!"
        };

        [Header("Voice Profile (TTS Fallback)")]
        [SerializeField] private string voiceModelName = "en_us-bryce-medium.onnx";
        [SerializeField] private float vocalVariety = 0.8f;
        [SerializeField] private float speakingSpeed = 1.05f;
        [SerializeField] private float pitchVariety = 0.8f;

        [Header("Recorded Voice Clips")]
        [SerializeField] private bool preferRecordedVoiceClips = true;
        [SerializeField] private bool fallbackToTtsIfNoClip = true;
        [SerializeField] private List<AudioClip> chaseVoiceClips = new List<AudioClip>();
        [SerializeField] private List<AudioClip> searchVoiceClips = new List<AudioClip>();
        [SerializeField] private bool onlyOnePoliceSpeaksAtATime = true;

        private NavMeshAgent agent;
        private Transform playerTarget;

        private float updateTimer;
        private bool isChasing;

        private bool hasLineOfSight;
        private Vector3 lastKnownPosition;

        private Vector3 lastPlayerPos;
        private Vector3 playerVel;

        private float hearingTimer;
        private float idleHearingTimer;

        private Animator anim; // NEW
        private AudioSource voiceSource;
        private float footstepTimer;
        private NPCTerminalVoice ttsManager;
        private float voiceTimer;
        private float nextVoiceDelay;
        private bool isVoiceSpeaking;
        private Coroutine activeVoiceCoroutine;
        private PoliceSpawnManager.PoliceOrderType currentOrderType = PoliceSpawnManager.PoliceOrderType.Search;
        private bool firstVoiceAfterSpawnPending;
        private bool hasSeenPlayerOnceThisChase;
        private Action<GameObject> caughtTargetCallback;
        private bool useGlobalManagerCoordinator = true;
        private bool isEscorting;
        private Transform escortDestination;
        private Transform escortFollowTarget;
        private bool escortAsRearGuard;
        private float escortStuckTimer;
        private float escortNextRecoveryTime;
        private Vector3 escortLastPosition;

        private enum VoiceMode
        {
            None,
            Chase,
            Search
        }

        private VoiceMode currentVoiceMode = VoiceMode.None;
        private static PoliceAI activePoliceSpeaker;
        private static PoliceAI activeFootstepPolice;
        private static string lastSpokenChaseClipKey = string.Empty;
        private static string lastSpokenSearchClipKey = string.Empty;
        private static string lastSpokenChaseLine = string.Empty;
        private static string lastSpokenSearchLine = string.Empty;
        private float lastSingleFootstepPlayTime = -999f;
        private float lastFootstepMovementTime = -999f;
        private AudioClip analyzedLoopFootstepClip;
        private int analyzedLoopStartSample;
        private int analyzedLoopEndSample;

        public bool HasLineOfSight => hasLineOfSight;
        public bool IsEscorting => isEscorting;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            anim = GetComponent<Animator>(); // NEW
            voiceSource = GetComponent<AudioSource>();

            if (voiceSource != null)
            {
                voiceSource.playOnAwake = false;
                voiceSource.pitch = 1f;
                voiceSource.dopplerLevel = 0f;
                if (voiceSource.spatialBlend < 1f)
                    voiceSource.spatialBlend = 1f;
            }

            EnsureFootstepSource();
        }

        private void Start()
        {
            ConfigureAgent();
            ResetVoiceTimer(VoiceMode.Chase);
        }

        public void StartChase(Transform player)
        {
            StartChase(player, null, true);
        }

        public void StartChase(Transform player, Action<GameObject> onCaughtTarget, bool useGlobalCoordinator)
        {
            if (player == null) return;

            playerTarget = player;
            isChasing = true;
            caughtTargetCallback = onCaughtTarget;
            useGlobalManagerCoordinator = useGlobalCoordinator;

            hasLineOfSight = false;
            lastKnownPosition = player.position;

            updateTimer = 0f;
            hearingTimer = 0f;
            idleHearingTimer = 0f;

            lastPlayerPos = player.position;
            playerVel = Vector3.zero;

            agent.isStopped = false;
            agent.speed = chaseSpeed;

            ttsManager = NPCTerminalVoice.Instance;
            currentVoiceMode = VoiceMode.None;
            firstVoiceAfterSpawnPending = true;
            hasSeenPlayerOnceThisChase = false;
            voiceTimer = 0f;
            nextVoiceDelay = Mathf.Max(0.05f, firstVoiceDelayAfterSpawn);
            footstepTimer = 0f;
        }

        public void StopChase()
        {
            isChasing = false;
            isEscorting = false;
            escortDestination = null;
            escortFollowTarget = null;
            escortAsRearGuard = false;
            currentOrderType = PoliceSpawnManager.PoliceOrderType.Search;
            firstVoiceAfterSpawnPending = false;
            hasSeenPlayerOnceThisChase = false;
            ReleaseVoiceSpeakerIfOwned();
            if (agent != null)
            {
                agent.ResetPath();
                agent.isStopped = true;
            }

            // NEW: ensure animator returns to idle when stopped
            if (anim != null)
                anim.SetFloat(speedParam, 0f);

            StopFootsteps();
            StopVoicePlayback();
        }

        public void StartEscort(Transform destination)
        {
            if (destination == null)
                return;

            isChasing = false;
            isEscorting = true;
            escortDestination = destination;
            escortFollowTarget = null;
            escortAsRearGuard = false;
            playerTarget = null;
            caughtTargetCallback = null;
            useGlobalManagerCoordinator = false;
            hasLineOfSight = false;
            currentOrderType = PoliceSpawnManager.PoliceOrderType.Search;
            firstVoiceAfterSpawnPending = false;
            hasSeenPlayerOnceThisChase = false;
            ReleaseVoiceSpeakerIfOwned();
            StopVoicePlayback();
            ReleaseFootstepOwnerIfOwned();
            StopFootsteps();
            escortStuckTimer = 0f;
            escortNextRecoveryTime = 0f;
            escortLastPosition = transform.position;

            if (agent != null)
            {
                agent.isStopped = false;
                agent.speed = escortSpeed;
                agent.stoppingDistance = escortArrivalDistance;
                agent.avoidancePriority = 25;
                SafeSetDestination(destination.position);
            }
        }

        public void StartEscortRearGuard(Transform followTarget, Transform destination)
        {
            if (followTarget == null || destination == null)
                return;

            StartEscort(destination);
            escortFollowTarget = followTarget;
            escortAsRearGuard = true;

            if (agent != null)
                agent.avoidancePriority = 60;
        }

        public void StopEscort()
        {
            isEscorting = false;
            escortDestination = null;
            escortFollowTarget = null;
            escortAsRearGuard = false;
            escortStuckTimer = 0f;
            escortNextRecoveryTime = 0f;

            if (agent != null)
            {
                agent.ResetPath();
                agent.isStopped = true;
            }

            if (anim != null)
                anim.SetFloat(speedParam, 0f);

            StopFootsteps();
            StopVoicePlayback();
        }

        private void Update()
        {
            if (isEscorting)
            {
                UpdateEscort();
                UpdateAnimator();
                ReleaseFootstepOwnerIfOwned();
                StopFootsteps();
                return;
            }

            if (!isChasing || playerTarget == null)
            {
                UpdateAnimator(); // NEW: keeps idle stable if not chasing
                StopFootsteps();
                return;
            }

            updateTimer += Time.deltaTime;
            if (updateTimer >= updateRate)
            {
                updateTimer = 0f;
                UpdateBehavior();
            }

            CheckIfCaughtPlayer();

            UpdateVoice();
            UpdateAnimator(); // NEW
            UpdateFootsteps();
        }

        private void UpdateEscort()
        {
            if (!isEscorting || escortDestination == null)
            {
                StopEscort();
                return;
            }

            if (agent == null)
                return;

            agent.speed = escortSpeed;
            Vector3 escortMoveTarget = escortDestination.position;

            if (escortAsRearGuard && escortFollowTarget != null)
            {
                Vector3 routeDirection = escortDestination.position - escortFollowTarget.position;
                routeDirection.y = 0f;
                if (routeDirection.sqrMagnitude < 0.01f)
                    routeDirection = escortFollowTarget.forward;

                escortMoveTarget = escortFollowTarget.position - routeDirection.normalized * escortFollowDistance;
                agent.stoppingDistance = escortFollowStopDistance;
            }
            else
            {
                agent.stoppingDistance = escortArrivalDistance;
            }

            SafeSetDestination(escortMoveTarget);
            UpdateEscortRecovery(escortMoveTarget);

            Vector3 movementDirection = agent.velocity.sqrMagnitude > 0.02f
                ? agent.velocity
                : agent.desiredVelocity;

            if (movementDirection.sqrMagnitude > 0.01f)
                RotateToward(transform.position + movementDirection, turnSpeed);
            else
                RotateToward(escortDestination.position, turnSpeed);

            if (!escortAsRearGuard && Vector3.Distance(transform.position, escortDestination.position) <= escortArrivalDistance + 0.2f)
            {
                agent.ResetPath();
                agent.isStopped = true;
            }
        }

        private void UpdateEscortRecovery(Vector3 escortMoveTarget)
        {
            if (agent == null || !agent.isOnNavMesh)
                return;

            float stoppingDistance = Mathf.Max(agent.stoppingDistance, 0.1f);
            float distanceToGoal = Vector3.Distance(transform.position, escortMoveTarget);
            float movedDistance = Vector3.Distance(transform.position, escortLastPosition);
            escortLastPosition = transform.position;

            bool shouldBeMoving = distanceToGoal > stoppingDistance + 0.35f;
            bool movingSlowly = !agent.pathPending && agent.velocity.sqrMagnitude < 0.035f;
            bool pathBad = !agent.pathPending && agent.hasPath && agent.pathStatus != NavMeshPathStatus.PathComplete;

            if ((shouldBeMoving && movingSlowly && movedDistance < escortProgressThreshold) || pathBad)
                escortStuckTimer += Time.deltaTime;
            else
                escortStuckTimer = 0f;

            if (escortStuckTimer < escortStuckRepathTime || Time.time < escortNextRecoveryTime)
                return;

            escortNextRecoveryTime = Time.time + escortRecoveryCooldown;

            if (escortStuckTimer >= escortStuckWarpTime && TryWarpEscortAhead(escortMoveTarget))
            {
                escortStuckTimer = 0f;
                SafeSetDestination(escortMoveTarget);
                return;
            }

            if (TryRecoverEscortPath(escortMoveTarget))
                return;

            SafeSetDestination(escortMoveTarget);
        }

        private bool TryRecoverEscortPath(Vector3 escortMoveTarget)
        {
            if (agent == null || !agent.isOnNavMesh)
                return false;

            Vector3 toTarget = escortMoveTarget - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.001f)
                toTarget = transform.forward;

            Vector3 direction = toTarget.normalized;
            float sampleDistance = Mathf.Clamp(toTarget.magnitude, 0.8f, 2.2f);
            float[] angleOffsets = { 0f, 30f, -30f, 55f, -55f };

            for (int i = 0; i < angleOffsets.Length; i++)
            {
                Vector3 sampleDirection = Quaternion.Euler(0f, angleOffsets[i], 0f) * direction;
                Vector3 samplePoint = transform.position + sampleDirection * sampleDistance;
                if (!NavMesh.SamplePosition(samplePoint, out NavMeshHit hit, 2.4f, NavMesh.AllAreas))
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

        private bool TryWarpEscortAhead(Vector3 escortMoveTarget)
        {
            if (agent == null || !agent.isOnNavMesh)
                return false;

            Vector3 toTarget = escortMoveTarget - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.04f)
                return false;

            float stepDistance = Mathf.Min(escortRecoveryStepDistance, Mathf.Max(0.35f, toTarget.magnitude - 0.25f));
            Vector3 desiredPosition = transform.position + toTarget.normalized * stepDistance;
            if (!NavMesh.SamplePosition(desiredPosition, out NavMeshHit hit, 1.8f, NavMesh.AllAreas))
                return false;

            if (Vector3.Distance(hit.position, transform.position) < 0.25f)
                return false;

            agent.Warp(hit.position);
            escortLastPosition = hit.position;
            return true;
        }

        // NEW
        private void UpdateAnimator()
        {
            if (anim == null || agent == null) return;

            float speed = agent.velocity.magnitude;
            anim.SetFloat(speedParam, speed, speedDampTime, Time.deltaTime);
        }

        public void ConfigureFootsteps(
            bool enabled,
            IList<AudioClip> clips,
            bool useAnimationEvents = false,
            bool onlyClosestPolice = true,
            float volume = 0.9f)
        {
            enableFootsteps = enabled;
            useAnimationEventFootsteps = useAnimationEvents;
            onlyClosestPolicePlaysFootsteps = onlyClosestPolice;
            footstepVolume = Mathf.Clamp01(volume);

            footstepClips.Clear();
            if (clips != null)
            {
                for (int i = 0; i < clips.Count; i++)
                {
                    if (clips[i] != null)
                        footstepClips.Add(clips[i]);
                }
            }

            EnsureFootstepSource();
            StopFootsteps();
        }

        public void PlayFootstepFromAnimationEvent()
        {
            if (!enableFootsteps || !useAnimationEventFootsteps)
                return;

            if (agent != null && agent.velocity.magnitude < minMovementSpeedForFootsteps)
                return;

            if (!CanUseFootstepSlot())
                return;

            TryPlayFootstepClip();
        }

        private void UpdateFootsteps()
        {
            if (!enableFootsteps || useAnimationEventFootsteps)
            {
                ReleaseFootstepOwnerIfOwned();
                footstepTimer = 0f;
                return;
            }

            if (agent == null || !agent.isOnNavMesh || agent.isStopped)
            {
                ReleaseFootstepOwnerIfOwned();
                StopFootsteps();
                return;
            }

            if (footstepSource == null || footstepClips == null || footstepClips.Count == 0)
            {
                ReleaseFootstepOwnerIfOwned();
                footstepTimer = 0f;
                return;
            }

            if (!CanUseFootstepSlot())
            {
                ReleaseFootstepOwnerIfOwned();
                StopFootsteps();
                return;
            }

            if (!ShouldKeepFootstepsPlaying())
            {
                ReleaseFootstepOwnerIfOwned();
                StopFootsteps();
                return;
            }

            AudioClip singleClip = GetSingleAssignedFootstepClip();
            if (singleClip != null && singleClip.length >= loopingSingleClipMinDuration)
            {
                UpdateLoopingSingleClipFootsteps(singleClip);
                return;
            }

            float movementSpeed = GetFootstepMovementSpeed();

            footstepTimer += Time.deltaTime;

            float maxStepSpeed = Mathf.Max(chaseSpeed, searchSpeed, minMovementSpeedForFootsteps + 0.01f);
            float speedT = Mathf.InverseLerp(minMovementSpeedForFootsteps, maxStepSpeed, movementSpeed);
            float stepInterval = Mathf.Lerp(walkStepInterval, chaseStepInterval, speedT);
            stepInterval = Mathf.Max(0.08f, stepInterval);

            if (footstepTimer < stepInterval)
                return;

            if (TryPlayFootstepClip())
                footstepTimer = 0f;
        }

        private bool CanUseFootstepSlot()
        {
            if (!onlyClosestPolicePlaysFootsteps)
                return true;

            if (activeFootstepPolice != null && !activeFootstepPolice.IsValidFootstepOwner())
                activeFootstepPolice = null;

            if (activeFootstepPolice == this)
                return true;

            if (activeFootstepPolice == null)
            {
                activeFootstepPolice = this;
                return true;
            }

            if (IsCloserToPlayerThan(activeFootstepPolice))
            {
                activeFootstepPolice = this;
                return true;
            }

            return false;
        }

        private bool IsValidFootstepOwner()
        {
            return isActiveAndEnabled &&
                   isChasing &&
                   playerTarget != null &&
                   enableFootsteps &&
                   agent != null &&
                   agent.isOnNavMesh &&
                   !agent.isStopped &&
                   footstepSource != null;
        }

        private bool IsCloserToPlayerThan(PoliceAI other)
        {
            if (playerTarget == null)
                return false;

            if (other == null || other.playerTarget == null)
                return true;

            float myDistanceSq = (transform.position - playerTarget.position).sqrMagnitude;
            float otherDistanceSq = (other.transform.position - other.playerTarget.position).sqrMagnitude;
            float switchBufferSq = footstepOwnerSwitchDistance * footstepOwnerSwitchDistance;
            return myDistanceSq + switchBufferSq < otherDistanceSq;
        }

        private void ReleaseFootstepOwnerIfOwned()
        {
            if (activeFootstepPolice == this)
                activeFootstepPolice = null;
        }

        private void EnsureFootstepSource()
        {
            if (footstepSource == voiceSource)
                footstepSource = null;

            if (footstepSource == null)
            {
                AudioSource[] sources = GetComponents<AudioSource>();
                for (int i = 0; i < sources.Length; i++)
                {
                    AudioSource source = sources[i];
                    if (source != null && source != voiceSource)
                    {
                        footstepSource = source;
                        break;
                    }
                }
            }

            if (footstepSource == null)
                footstepSource = gameObject.AddComponent<AudioSource>();

            footstepSource.playOnAwake = false;
            footstepSource.loop = false;
            footstepSource.dopplerLevel = 0f;
            footstepSource.spatialBlend = 1f;
        }

        private bool HasFootstepMovementIntent()
        {
            if (agent == null || !agent.isOnNavMesh || agent.isStopped)
                return false;

            if (agent.pathPending)
                return true;

            if (!agent.hasPath)
                return false;

            float stopDistance = Mathf.Max(agent.stoppingDistance + 0.05f, 0.1f);
            return agent.remainingDistance > stopDistance;
        }

        private float GetFootstepMovementSpeed()
        {
            if (agent == null)
                return 0f;

            return Mathf.Max(agent.velocity.magnitude, agent.desiredVelocity.magnitude);
        }

        private bool ShouldKeepFootstepsPlaying()
        {
            bool hasMovementSignal = GetFootstepMovementSpeed() >= minMovementSpeedForFootsteps || HasFootstepMovementIntent();
            if (hasMovementSignal)
            {
                lastFootstepMovementTime = Time.time;
                return true;
            }

            return Time.time < lastFootstepMovementTime + footstepStopGraceTime;
        }

        private bool TryPlayFootstepClip()
        {
            if (footstepSource == null)
                return false;

            AudioClip clip = GetRandomFootstepClip();
            if (clip == null)
                return false;

            bool singleClipMode = footstepClips == null || footstepClips.Count <= 1;

            if (singleClipMode)
            {
                float replayDelay = clip.length * Mathf.Clamp(singleClipReplayProgress, 0.3f, 1f);
                if (Time.time < lastSingleFootstepPlayTime + replayDelay)
                    return false;

                footstepSource.pitch = 1f;
                footstepSource.PlayOneShot(clip, footstepVolume);
                lastSingleFootstepPlayTime = Time.time;
                return true;
            }

            if (footstepSource.isPlaying)
                return false;

            float minPitch = Mathf.Min(footstepPitchRange.x, footstepPitchRange.y);
            float maxPitch = Mathf.Max(footstepPitchRange.x, footstepPitchRange.y);
            footstepSource.pitch = Random.Range(minPitch, maxPitch);

            footstepSource.clip = clip;
            footstepSource.volume = footstepVolume;
            footstepSource.loop = false;
            footstepSource.Play();
            return true;
        }

        private AudioClip GetSingleAssignedFootstepClip()
        {
            if (footstepClips == null || footstepClips.Count != 1)
                return null;

            return footstepClips[0];
        }

        private void UpdateLoopingSingleClipFootsteps(AudioClip clip)
        {
            if (footstepSource == null || clip == null)
                return;

            GetLoopRegionSamples(clip, out int loopStartSample, out int loopEndSample);

            footstepTimer = 0f;
            footstepSource.pitch = 1f;
            footstepSource.volume = footstepVolume;
            footstepSource.loop = false;

            if (footstepSource.clip != clip)
            {
                footstepSource.clip = clip;
                footstepSource.timeSamples = loopStartSample;
            }

            if (!footstepSource.isPlaying)
            {
                footstepSource.timeSamples = loopStartSample;
                footstepSource.Play();
                return;
            }

            int wrapLeadSamples = Mathf.Clamp(
                Mathf.CeilToInt(clip.frequency * Mathf.Max(0.05f, Time.smoothDeltaTime * 3f)),
                1024,
                Mathf.Max(1024, clip.frequency / 5));

            int safeLoopEndSample = Mathf.Clamp(loopEndSample, loopStartSample + 1, clip.samples);
            int wrapThresholdSample = Mathf.Max(loopStartSample + 1, safeLoopEndSample - wrapLeadSamples);

            if (footstepSource.timeSamples < loopStartSample)
            {
                footstepSource.timeSamples = loopStartSample;
                return;
            }

            if (footstepSource.timeSamples >= wrapThresholdSample)
                footstepSource.timeSamples = loopStartSample;
        }

        private void GetLoopRegionSamples(AudioClip clip, out int loopStartSample, out int loopEndSample)
        {
            loopStartSample = 0;
            loopEndSample = clip != null ? clip.samples : 0;

            if (clip == null || clip.samples <= 0)
                return;

            if (analyzedLoopFootstepClip != clip)
            {
                analyzedLoopFootstepClip = clip;
                analyzedLoopStartSample = 0;
                analyzedLoopEndSample = clip.samples;

                int totalSamples = clip.samples * Mathf.Max(1, clip.channels);
                float[] data = new float[totalSamples];
                if (clip.GetData(data, 0))
                {
                    const float silenceThreshold = 0.01f;
                    int channels = Mathf.Max(1, clip.channels);
                    int firstAudibleSample = -1;
                    int lastAudibleSample = -1;

                    for (int sampleIndex = 0; sampleIndex < clip.samples; sampleIndex++)
                    {
                        int baseIndex = sampleIndex * channels;
                        float peak = 0f;
                        for (int channel = 0; channel < channels; channel++)
                            peak = Mathf.Max(peak, Mathf.Abs(data[baseIndex + channel]));

                        if (peak >= silenceThreshold)
                        {
                            if (firstAudibleSample < 0)
                                firstAudibleSample = sampleIndex;

                            lastAudibleSample = sampleIndex;
                        }
                    }

                    int minimumLoopSamples = Mathf.Max(1, Mathf.CeilToInt(clip.frequency * 0.25f));
                    if (firstAudibleSample >= 0 && lastAudibleSample > firstAudibleSample + minimumLoopSamples)
                    {
                        analyzedLoopStartSample = firstAudibleSample;
                        analyzedLoopEndSample = Mathf.Min(clip.samples, lastAudibleSample + 1);
                    }
                }
            }

            loopStartSample = analyzedLoopStartSample;
            loopEndSample = analyzedLoopEndSample;
        }

        private AudioClip GetRandomFootstepClip()
        {
            if (footstepClips == null || footstepClips.Count == 0)
                return null;

            int startIndex = Random.Range(0, footstepClips.Count);
            for (int i = 0; i < footstepClips.Count; i++)
            {
                AudioClip clip = footstepClips[(startIndex + i) % footstepClips.Count];
                if (clip != null)
                    return clip;
            }

            return null;
        }

        private void StopFootsteps()
        {
            footstepTimer = 0f;
            lastSingleFootstepPlayTime = -999f;
            lastFootstepMovementTime = -999f;

            if (footstepSource != null)
            {
                if (footstepSource.isPlaying)
                    footstepSource.Stop();

                footstepSource.loop = false;
            }
        }

        private void UpdateBehavior()
        {
            Vector3 curPos = playerTarget.position;

            Vector3 rawVel = (curPos - lastPlayerPos) / Mathf.Max(updateRate, 0.0001f);
            rawVel.y = 0f;
            playerVel = rawVel;
            lastPlayerPos = curPos;

            bool canSee = CheckLineOfSight();

            if (canSee)
            {
                hasLineOfSight = true;
                hasSeenPlayerOnceThisChase = true;
                currentOrderType = PoliceSpawnManager.PoliceOrderType.ChasePlayer;
                lastKnownPosition = curPos;

                RotateToward(curPos, turnSpeed);

                agent.speed = chaseSpeed;
                SafeSetDestination(curPos);

                if (useGlobalManagerCoordinator)
                    PoliceSpawnManager.Instance?.ReportSight(curPos, playerVel);

                hearingTimer = 0f;
                idleHearingTimer = 0f;
                return;
            }

            hasLineOfSight = false;

            float dist = Vector3.Distance(transform.position, curPos);
            float speed = playerVel.magnitude;

            bool inHearing = dist <= hearingRange;

            // 1) MOVING HEARING (strong)
            if (inHearing && speed >= minPlayerSpeedToHear)
            {
                hearingTimer += updateRate;
                idleHearingTimer = 0f;

                if (hearingTimer >= hearingUpdateInterval)
                {
                    hearingTimer = 0f;

                    if (Random.value <= hearingAccuracyMoving)
                    {
                        Vector3 nearPlayer = GetReachablePointNear(curPos, 1.2f, 7f);

                        agent.speed = chaseSpeed;
                        SafeSetDestination(nearPlayer);
                        RotateToward(curPos, scanTurnSpeed);

                        if (useGlobalManagerCoordinator)
                            PoliceSpawnManager.Instance?.ReportHeard(curPos, playerVel);
                        return;
                    }
                }

                RotateToward(curPos, scanTurnSpeed);
            }
            // 2) IDLE HEARING (weak, optional)
            else if (allowIdleHearing && inHearing && speed < minPlayerSpeedToHear)
            {
                hearingTimer = 0f;
                idleHearingTimer += updateRate;

                if (idleHearingTimer >= idleHearingInterval)
                {
                    idleHearingTimer = 0f;

                    if (Random.value <= hearingAccuracyIdle)
                    {
                        Vector3 noisyGuess = curPos + Random.insideUnitSphere * 2.5f;
                        noisyGuess.y = curPos.y;

                        Vector3 nearGuess = GetReachablePointNear(noisyGuess, 1.5f, 8f);

                        agent.speed = searchSpeed;
                        SafeSetDestination(nearGuess);
                        RotateToward(nearGuess, scanTurnSpeed);

                        if (useGlobalManagerCoordinator)
                            PoliceSpawnManager.Instance?.ReportHeard(curPos, Vector3.zero);
                        return;
                    }
                }

                RotateToward(lastKnownPosition, scanTurnSpeed);
            }
            else
            {
                hearingTimer = 0f;
                idleHearingTimer = 0f;
                RotateToward(lastKnownPosition, scanTurnSpeed);
            }

            var mgr = useGlobalManagerCoordinator ? PoliceSpawnManager.Instance : null;
            if (mgr == null)
            {
                currentOrderType = PoliceSpawnManager.PoliceOrderType.Search;
                agent.speed = searchSpeed;
                SafeSetDestination(lastKnownPosition);
                return;
            }

            var order = mgr.GetOrderFor(this);
            currentOrderType = order.type;

            switch (order.type)
            {
                case PoliceSpawnManager.PoliceOrderType.ChasePlayer:
                    agent.speed = chaseSpeed;
                    SafeSetDestination(order.destination);
                    RotateToward(order.destination, turnSpeed);
                    break;

                case PoliceSpawnManager.PoliceOrderType.FollowLeader:
                    {
                        agent.speed = chaseSpeed;

                        Vector3 leaderPos = order.destination;
                        Vector3 toLeader = leaderPos - transform.position;
                        toLeader.y = 0f;

                        Vector3 followOffset = Vector3.zero;
                        if (toLeader.sqrMagnitude > 0.01f)
                            followOffset = -toLeader.normalized * 1.5f;

                        Vector3 followPoint = leaderPos + followOffset;
                        SafeSetDestination(followPoint);
                        RotateToward(leaderPos, turnSpeed);
                        break;
                    }

                case PoliceSpawnManager.PoliceOrderType.Search:
                    agent.speed = searchSpeed;
                    SafeSetDestination(order.destination);
                    RotateToward(order.destination, scanTurnSpeed);
                    break;
            }
        }

        private void UpdateVoice()
        {
            if (playerTarget == null) return;
            if (isVoiceSpeaking) return;

            VoiceMode mode = ResolveVoiceMode();
            if (mode == VoiceMode.None) return;

            if (!CanUseVoiceSlot(mode)) return;

            if (mode != currentVoiceMode)
            {
                currentVoiceMode = mode;
                if (firstVoiceAfterSpawnPending)
                {
                    voiceTimer = 0f;
                    nextVoiceDelay = Mathf.Max(0.05f, firstVoiceDelayAfterSpawn);
                }
                else
                {
                    ResetVoiceTimer(mode);
                }
            }

            voiceTimer += Time.deltaTime;
            if (voiceTimer < nextVoiceDelay) return;

            if (!IsWithinVoiceDistance(mode)) return;

            if (TrySpeakLine(mode))
            {
                ResetVoiceTimer(mode);
            }
            else
            {
                // Retry quickly if TTS is currently busy instead of waiting a full interval again.
                voiceTimer = Mathf.Max(0f, nextVoiceDelay - 0.2f);
            }
        }

        private VoiceMode ResolveVoiceMode()
        {
            if (!isChasing) return VoiceMode.None;

            bool inEvadingSearch =
                hasSeenPlayerOnceThisChase &&
                !hasLineOfSight &&
                currentOrderType == PoliceSpawnManager.PoliceOrderType.Search;
            if (inEvadingSearch)
                return enableSearchVoice ? VoiceMode.Search : VoiceMode.None;

            return enableChaseVoice ? VoiceMode.Chase : VoiceMode.None;
        }

        private bool IsWithinVoiceDistance(VoiceMode mode)
        {
            if (playerTarget == null) return false;
            float maxDistance = mode == VoiceMode.Search ? maxSearchVoiceDistance : maxChaseVoiceDistance;
            return Vector3.Distance(transform.position, playerTarget.position) <= maxDistance;
        }

        private bool CanUseVoiceSlot(VoiceMode myMode)
        {
            if (!onlyOnePoliceSpeaksAtATime) return true;

            // Clear stale/invalid owner.
            if (activePoliceSpeaker != null && !activePoliceSpeaker.IsValidVoiceOwner())
                activePoliceSpeaker = null;

            // Current owner keeps speaking.
            if (activePoliceSpeaker == this) return true;

            // Never interrupt a police officer who is still actively speaking.
            if (activePoliceSpeaker != null && activePoliceSpeaker.IsVoicePlaybackActive())
                return false;

            // Nobody owns the slot yet.
            if (activePoliceSpeaker == null)
            {
                activePoliceSpeaker = this;
                return true;
            }

            // Prefer the direct chaser over followers when possible.
            if (currentOrderType == PoliceSpawnManager.PoliceOrderType.ChasePlayer &&
                activePoliceSpeaker.currentOrderType != PoliceSpawnManager.PoliceOrderType.ChasePlayer)
            {
                activePoliceSpeaker = this;
                return true;
            }

            // If owner is currently too far to be heard, hand over.
            VoiceMode ownerMode = activePoliceSpeaker.ResolveVoiceMode();
            if (ownerMode == VoiceMode.None || !activePoliceSpeaker.IsWithinVoiceDistance(ownerMode))
            {
                activePoliceSpeaker = this;
                return true;
            }

            return false;
        }

        private bool IsValidVoiceOwner()
        {
            return isActiveAndEnabled && isChasing && playerTarget != null;
        }

        private bool IsVoicePlaybackActive()
        {
            return isVoiceSpeaking || (voiceSource != null && voiceSource.isPlaying);
        }

        private void ReleaseVoiceSpeakerIfOwned()
        {
            if (activePoliceSpeaker == this)
                activePoliceSpeaker = null;
        }

        private bool TrySpeakLine(VoiceMode mode)
        {
            if (voiceSource == null) return false;

            List<string> lines = mode == VoiceMode.Search ? searchVoiceLines : chaseVoiceLines;
            List<AudioClip> clips = mode == VoiceMode.Search ? searchVoiceClips : chaseVoiceClips;

            if (isVoiceSpeaking) return false;

            if (preferRecordedVoiceClips && clips != null && clips.Count > 0)
            {
                string previousClipKey = mode == VoiceMode.Search ? lastSpokenSearchClipKey : lastSpokenChaseClipKey;
                if (!TryPickRecordedClip(clips, previousClipKey, out AudioClip selectedClip, out string selectedClipKey))
                    return false;

                activeVoiceCoroutine = StartCoroutine(SpeakLineWithClip(selectedClip));
                if (mode == VoiceMode.Search) lastSpokenSearchClipKey = selectedClipKey;
                else lastSpokenChaseClipKey = selectedClipKey;
                firstVoiceAfterSpawnPending = false;
                return true;
            }

            if (!fallbackToTtsIfNoClip) return false;
            if (lines == null || lines.Count == 0) return false;

            if (ttsManager == null)
                ttsManager = NPCTerminalVoice.Instance;

            if (ttsManager == null)
                ttsManager = FindObjectOfType<NPCTerminalVoice>();

            if (ttsManager == null) return false;
            if (ttsManager.IsSpeaking) return false;

            string previousLine = mode == VoiceMode.Search ? lastSpokenSearchLine : lastSpokenChaseLine;
            if (!TryPickTtsLine(lines, previousLine, out string phrase))
                return false;

            activeVoiceCoroutine = StartCoroutine(SpeakLineWithTts(phrase));
            if (mode == VoiceMode.Search) lastSpokenSearchLine = phrase;
            else lastSpokenChaseLine = phrase;
            firstVoiceAfterSpawnPending = false;
            return true;
        }

        private bool TryPickRecordedClip(
            List<AudioClip> clips,
            string previousKey,
            out AudioClip selectedClip,
            out string selectedKey)
        {
            selectedClip = null;
            selectedKey = string.Empty;
            if (clips == null || clips.Count == 0) return false;

            int validCount = 0;
            int validNonRepeatCount = 0;
            for (int i = 0; i < clips.Count; i++)
            {
                AudioClip c = clips[i];
                if (c == null) continue;

                validCount++;
                if (validCount == 1)
                {
                    selectedClip = c;
                    selectedKey = c.name;
                }

                if (c.name != previousKey)
                    validNonRepeatCount++;
            }

            if (validCount == 0) return false;
            if (validCount == 1 || validNonRepeatCount == 0) return true;

            int pick = Random.Range(0, validNonRepeatCount);
            for (int i = 0; i < clips.Count; i++)
            {
                AudioClip c = clips[i];
                if (c == null || c.name == previousKey) continue;

                if (pick == 0)
                {
                    selectedClip = c;
                    selectedKey = c.name;
                    return true;
                }

                pick--;
            }

            return selectedClip != null;
        }

        private bool TryPickTtsLine(List<string> lines, string previousLine, out string selectedLine)
        {
            selectedLine = string.Empty;
            if (lines == null || lines.Count == 0) return false;

            int validCount = 0;
            int validNonRepeatCount = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;

                validCount++;
                if (validCount == 1)
                    selectedLine = line;

                if (!string.Equals(line, previousLine, System.StringComparison.Ordinal))
                    validNonRepeatCount++;
            }

            if (validCount == 0) return false;
            if (validCount == 1 || validNonRepeatCount == 0) return true;

            int pick = Random.Range(0, validNonRepeatCount);
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (string.Equals(line, previousLine, System.StringComparison.Ordinal)) continue;

                if (pick == 0)
                {
                    selectedLine = line;
                    return true;
                }

                pick--;
            }

            return !string.IsNullOrWhiteSpace(selectedLine);
        }

        private IEnumerator SpeakLineWithClip(AudioClip clip)
        {
            isVoiceSpeaking = true;

            try
            {
                if (voiceSource == null || clip == null)
                    yield break;

                voiceSource.Stop();
                voiceSource.pitch = 1f;
                voiceSource.dopplerLevel = 0f;
                voiceSource.clip = clip;
                voiceSource.loop = false;
                voiceSource.Play();

                yield return new WaitWhile(() => voiceSource != null && voiceSource.isPlaying);
            }
            finally
            {
                isVoiceSpeaking = false;
                activeVoiceCoroutine = null;
            }
        }

        private IEnumerator SpeakLineWithTts(string phrase)
        {
            isVoiceSpeaking = true;

            try
            {
                npcVoice profile = new npcVoice
                {
                    name = voiceModelName,
                    vocalVariety = vocalVariety,
                    speakingSpeed = speakingSpeed,
                    pitchVariety = pitchVariety
                };

                yield return StartCoroutine(ttsManager.Speak(phrase, profile, voiceSource));
            }
            finally
            {
                isVoiceSpeaking = false;
                activeVoiceCoroutine = null;
            }
        }

        private void ResetVoiceTimer(VoiceMode mode)
        {
            voiceTimer = 0f;
            float minInterval = mode == VoiceMode.Search ? minSearchVoiceInterval : minChaseVoiceInterval;
            float maxInterval = mode == VoiceMode.Search ? maxSearchVoiceInterval : maxChaseVoiceInterval;

            minInterval = Mathf.Max(0.25f, minInterval);
            float maxIntervalClamped = Mathf.Max(minInterval, maxInterval);
            nextVoiceDelay = Random.Range(minInterval, maxIntervalClamped);
        }

        private void StopVoicePlayback()
        {
            if (activeVoiceCoroutine != null)
            {
                StopCoroutine(activeVoiceCoroutine);
                activeVoiceCoroutine = null;
            }

            isVoiceSpeaking = false;
            currentVoiceMode = VoiceMode.None;
            if (voiceSource != null && voiceSource.isPlaying)
                voiceSource.Stop();
        }

        private void RotateToward(Vector3 worldPoint, float degPerSec)
        {
            Vector3 dir = worldPoint - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;

            Quaternion targetRot = Quaternion.LookRotation(dir.normalized);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, degPerSec * Time.deltaTime);
        }

        private Vector3 GetReachablePointNear(Vector3 desired, float pullBack, float sampleRadius)
        {
            desired.y = transform.position.y;

            if (NavMesh.SamplePosition(desired, out var hit, sampleRadius, NavMesh.AllAreas))
            {
                Vector3 dir = hit.position - transform.position;
                dir.y = 0f;

                if (dir.sqrMagnitude > 0.001f)
                    return hit.position - dir.normalized * pullBack;

                return hit.position;
            }

            return desired;
        }

        private void SafeSetDestination(Vector3 dest)
        {
            if (agent == null || !agent.isOnNavMesh) return;

            if (NavMesh.SamplePosition(dest, out var hit, 2f, NavMesh.AllAreas))
                dest = hit.position;

            agent.isStopped = false;

            bool ok = agent.SetDestination(dest);
            if (!ok) return;

            if (agent.pathStatus == NavMeshPathStatus.PathInvalid)
            {
                agent.ResetPath();

                if (NavMesh.SamplePosition(lastKnownPosition, out hit, 4f, NavMesh.AllAreas))
                    agent.SetDestination(hit.position);
                else
                    agent.SetDestination(lastKnownPosition);
            }
        }

        private bool CheckLineOfSight()
        {
            if (playerTarget == null) return false;

            Vector3 eyePos = transform.position + Vector3.up * eyeHeight;
            Vector3 playerPos = playerTarget.position + Vector3.up * 1f;

            float dist = Vector3.Distance(eyePos, playerPos);
            if (dist > visionRange) return false;

            bool inPeripheral = dist <= peripheralVisionRange;

            if (!inPeripheral)
            {
                Vector3 dir = (playerPos - eyePos).normalized;
                float dot = Vector3.Dot(transform.forward, dir);
                float minDot = Mathf.Cos(visionAngle * 0.5f * Mathf.Deg2Rad);
                if (dot < minDot) return false;
            }

            if (obstacleLayers.value != 0)
            {
                Vector3 dir2 = (playerPos - eyePos).normalized;
                if (Physics.Raycast(eyePos, dir2, dist, obstacleLayers, QueryTriggerInteraction.Ignore))
                    return false;
            }

            return true;
        }

        private void CheckIfCaughtPlayer()
        {
            if (!hasLineOfSight) return;
            if (playerTarget == null) return;

            float dist = Vector3.Distance(transform.position, playerTarget.position);
            if (dist <= catchDistance)
                OnCaughtPlayer();
        }

        private void OnCaughtPlayer()
        {
            GameObject caughtObject = playerTarget != null ? playerTarget.gameObject : null;
            Action<GameObject> callback = caughtTargetCallback;
            bool notifyGlobalManager = useGlobalManagerCoordinator;

            StopChase();
            caughtTargetCallback = null;

            if (callback != null)
            {
                callback.Invoke(caughtObject);
                return;
            }

            if (notifyGlobalManager && caughtObject != null)
                PoliceSpawnManager.Instance?.OnPlayerCaught(caughtObject);
        }

        private void ConfigureAgent()
        {
            if (agent == null) return;

            agent.speed = chaseSpeed;
            agent.acceleration = 15f;
            agent.angularSpeed = 360f;
            agent.stoppingDistance = catchDistance;
            agent.autoBraking = true;

            // rotate manually for aggressive searching
            agent.updateRotation = false;

            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        }

        private void OnDisable()
        {
            ReleaseFootstepOwnerIfOwned();
            StopFootsteps();
            ReleaseVoiceSpeakerIfOwned();
            StopVoicePlayback();
        }

        private void OnDrawGizmos()
        {
            if (!showDebugGizmos) return;

            Vector3 eyePos = transform.position + Vector3.up * eyeHeight;

            Gizmos.color = new Color(1f, 0f, 0f, 0.1f);
            Gizmos.DrawWireSphere(eyePos, visionRange);

            Gizmos.color = new Color(0f, 0.5f, 1f, 0.15f);
            Gizmos.DrawWireSphere(transform.position, hearingRange);

            Gizmos.color = new Color(1f, 0f, 0f, 0.25f);
            Gizmos.DrawWireSphere(transform.position, catchDistance);
        }
    }
}
