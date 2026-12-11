// PoliceSpawnManager.cs
using UnityEngine;
using System.Collections.Generic;
using C__Classes.Npcs;
using C__Classes.PlayerAttributes;


namespace C__Classes.Activites
{
    public class PoliceSpawnManager : MonoBehaviour
    {
        public static PoliceSpawnManager Instance { get; private set; }

        [Header("Police Prefab")]
        [SerializeField] private GameObject policePrefab;

        [Header("Police Footsteps")]
        [SerializeField] private bool enablePoliceFootsteps = true;
        [SerializeField] private bool useAnimationEventFootsteps = false;
        [SerializeField] private bool onlyClosestPolicePlaysFootsteps = true;
        [SerializeField][Range(0f, 1f)] private float policeFootstepVolume = 0.9f;
        [SerializeField] private List<AudioClip> policeFootstepClips = new List<AudioClip>();

        [Header("Spawn Settings")]
        [SerializeField] private int policeToSpawn = 2;
        [SerializeField] private float spawnDistance = 10f;
        [SerializeField] private float spawnRadius = 3f;

        [Header("Spawn Robustness")]
        [SerializeField] private int spawnRetriesPerOfficer = 18;
        [SerializeField] private float spawnRetryJitter = 5f;

        [Header("Spawn Validation")]
        [SerializeField] private float maxSpawnHeightDiff = 1.8f;
        [SerializeField] private bool requirePathToPlayer = true;

        [Header("Spawn Safety")]
        [SerializeField] private float minSpawnDistanceFromPlayer = 7f;
        [SerializeField] private float minSpawnDistanceFromOtherPolice = 2.5f;

        [Header("Spawn Fallback")]
        [SerializeField] private int fallbackRingSamples = 16;
        [SerializeField] private int fallbackRingCount = 4;
        [SerializeField] private float fallbackRingMaxRadius = 32f;
        [SerializeField] private bool allowRelaxedPathFallback = true;
        [SerializeField] private List<Transform> emergencySpawnPoints = new List<Transform>();

        [Header("Escape Settings")]
        [Tooltip("Seconds out of sight needed to escape")]
        [SerializeField] private float escapeTime = 10f;

        [Header("Despawn Settings")]
        [SerializeField] private float caughtDespawnDelay = 0.15f;
        [SerializeField] private float escapedDespawnDelay = 0.75f;

        [Header("Thief Arrest")]
        [SerializeField] private Transform thiefJailPoint;

        [Header("Caught Consequences")]
        [SerializeField] private int itemsToLose = 3;
        [SerializeField][Range(0f, 1f)] private float coinPercentageLost = 0.2f;

        [Header("Smart Search")]
        [SerializeField] private float cornerSearchRadius = 18f;
        [SerializeField] private int cornerSamples = 18;

        [Header("References")]
        [SerializeField] private Transform policeParent;
        [SerializeField] private CaughtRespawnUIController caughtRespawnUI;

        // -------------------- NEW: Spawn Delay UI --------------------
        [Header("Spawn Delay UI")]
        [SerializeField] private float preSpawnDelay = 3f;

        private bool isSpawningDelayActive;
        private float spawnDelayEndTime;

        private Vector3 pendingCrimeLocation;
        private Transform pendingPlayer;

        // NEW: why we are spawning (for the UI message)
        public enum SpawnTrigger { CaughtStealing, FailedSteal }
        private SpawnTrigger pendingTrigger = SpawnTrigger.FailedSteal;
        // ------------------------------------------------------------

        private readonly List<PoliceAI> activePolice = new List<PoliceAI>();
        private GameObject pendingCaughtPlayer;
        private bool waitingForCaughtRespawn;

        private Transform currentTarget;
        private bool chaseActive;

        private float currentEscapeTimer;
        private bool playerWasSeenAtLeastOnce;
        private bool allPoliceLostSightLastFrame;

        // Shared hunt state (sight OR hearing updates this)
        private Vector3 lastKnownPlayerPos;
        private Vector3 lastKnownPlayerVel;
        private float lastInfoTime;

        public bool IsChaseActive => chaseActive || isSpawningDelayActive;
        public float EscapeProgress => Mathf.Clamp01(currentEscapeTimer / Mathf.Max(escapeTime, 0.001f));
        public GameObject PolicePrefabAsset => policePrefab;
        public int PoliceSpawnCount => policeToSpawn;
        public bool EnablePoliceFootsteps => enablePoliceFootsteps;
        public bool UseAnimationEventFootsteps => useAnimationEventFootsteps;
        public bool OnlyClosestPolicePlaysFootsteps => onlyClosestPolicePlaysFootsteps;
        public float PoliceFootstepVolume => policeFootstepVolume;
        public IReadOnlyList<AudioClip> PoliceFootstepClipSet => policeFootstepClips;
        public Transform ThiefJailPoint => ResolveThiefJailPoint();

        public enum PoliceOrderType { ChasePlayer, FollowLeader, Search }

        public GameObject policeIcon;
        private readonly List<GameObject> spawnedIcons = new List<GameObject>();


        private const string ID_COORDINATION = "coordination_1763757636113";
        private const string ID_DISCIPLE = "discipline_1770756460112";
        private const string ID_COMPOSURE = "composure_1800000000001";



        public struct PoliceOrder
        {
            public PoliceOrderType type;
            public Vector3 destination;
            public PoliceAI leader;
        }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else { Destroy(gameObject); return; }

            if (policeParent == null)
            {
                GameObject parent = new GameObject("Active_Police");
                policeParent = parent.transform;
                policeParent.SetParent(transform);
            }

            ResolveThiefJailPoint();
        }

        private Transform ResolveThiefJailPoint()
        {
            if (thiefJailPoint != null)
                return thiefJailPoint;

            if (transform.parent != null)
            {
                Transform siblingJail = transform.parent.Find("Jail");
                if (siblingJail != null)
                {
                    thiefJailPoint = siblingJail;
                    return thiefJailPoint;
                }
            }

            GameObject jailObject = GameObject.Find("Jail");
            if (jailObject != null)
                thiefJailPoint = jailObject.transform;

            return thiefJailPoint;
        }

        private void Update()
        {
            // -------------------- NEW: handle pre-spawn delay --------------------
            if (isSpawningDelayActive)
            {
                if (pendingPlayer == null)
                {
                    isSpawningDelayActive = false;
                    return;
                }

                if (Time.time >= spawnDelayEndTime)
                {
                    isSpawningDelayActive = false;
                    ExecuteSpawnPoliceChase(pendingCrimeLocation, pendingPlayer);
                }

                return; // don't run chase timer logic while countdown is active
            }
            // -------------------------------------------------------------------

            if (!chaseActive || currentTarget == null) return;

            bool anySee = false;
            for (int i = 0; i < activePolice.Count; i++)
            {
                var p = activePolice[i];
                if (p != null && p.HasLineOfSight)
                {
                    anySee = true;
                    break;
                }
            }

            if (anySee)
            {
                currentEscapeTimer = 0f;
                allPoliceLostSightLastFrame = false;
                return;
            }

            if (!playerWasSeenAtLeastOnce) return;

            if (!allPoliceLostSightLastFrame)
            {
                currentEscapeTimer = 0f;
                allPoliceLostSightLastFrame = true;
            }
            else
            {
                currentEscapeTimer += Time.deltaTime;
            }

            if (currentEscapeTimer >= escapeTime)
                OnPlayerEscaped();
        }

        // Existing signature kept exactly (default behavior)
        public void SpawnPoliceChase(Vector3 crimeLocation, Transform player)
        {
            SpawnPoliceChase(crimeLocation, player, SpawnTrigger.FailedSteal);
        }

        // NEW: overload so callers can choose the UI message
        public void SpawnPoliceChase(Vector3 crimeLocation, Transform player, SpawnTrigger trigger)
        {
            if (chaseActive || isSpawningDelayActive)
            {
                return;
            }

            if (player == null)
            {
                Debug.LogError("[PoliceSpawn] Cannot spawn police, player is null");
                return;
            }
            if (policePrefab == null)
            {
                Debug.LogError("[PoliceSpawn] Cannot spawn police, prefab not assigned");
                return;
            }

            // store request and start countdown
            pendingCrimeLocation = crimeLocation;
            pendingPlayer = player;
            pendingTrigger = trigger;

            spawnDelayEndTime = Time.time + preSpawnDelay;
            isSpawningDelayActive = true;
        }

        // -------------------- NEW: original SpawnPoliceChase logic moved here unchanged --------------------
        private void ExecuteSpawnPoliceChase(Vector3 crimeLocation, Transform player)
        {
            ClearActivePolice();

            currentTarget = player;
            currentEscapeTimer = 0f;
            playerWasSeenAtLeastOnce = false;
            allPoliceLostSightLastFrame = false;

            lastKnownPlayerPos = player.position;
            lastKnownPlayerVel = Vector3.zero;
            lastInfoTime = Time.time;

            int successful = 0;

            for (int i = 0; i < policeToSpawn; i++)
            {
                Vector3 intended = GetStrategicSpawnPosition(crimeLocation, player, i);
                bool spawned = TrySpawnPoliceRobust(intended, player, i);
                if (spawned) successful++;
            }

            if (successful <= 0)
            {
                currentTarget = null;
                currentEscapeTimer = 0f;
                playerWasSeenAtLeastOnce = false;
                allPoliceLostSightLastFrame = false;
                Debug.LogWarning("[PoliceSpawn] Failed to spawn any police. Chase cancelled.");
                return;
            }

            chaseActive = true;
            Debug.Log($"[PoliceSpawn] Spawned {successful}/{policeToSpawn} police");
        }
        // ---------------------------------------------------------------------------------------------------

        private bool TrySpawnPoliceRobust(Vector3 intended, Transform player, int index)
        {
            for (int attempt = 0; attempt < spawnRetriesPerOfficer; attempt++)
            {
                Vector3 jitter = Random.insideUnitSphere * spawnRetryJitter;
                jitter.y = 0f;

                Vector3 candidate = intended + jitter;

                if (!UnityEngine.AI.NavMesh.SamplePosition(candidate, out var hit, spawnRadius * 2f, UnityEngine.AI.NavMesh.AllAreas))
                    continue;

                Vector3 pos = hit.position;

                if (!IsSpawnValid(pos, player)) continue;
                if (IsTooCloseToPlayer(pos, player)) continue;
                if (IsTooCloseToOtherPolice(pos)) continue;

                if (SpawnPoliceAtNavMeshPoint(pos, player, index))
                    return true;
            }

            // Fallback: sample around player but never too close
            if (UnityEngine.AI.NavMesh.SamplePosition(player.position, out var hit2, spawnRadius * 8f, UnityEngine.AI.NavMesh.AllAreas))
            {
                Vector3 pos2 = hit2.position;

                if (IsSpawnValid(pos2, player) &&
                    !IsTooCloseToPlayer(pos2, player) &&
                    !IsTooCloseToOtherPolice(pos2) &&
                    SpawnPoliceAtNavMeshPoint(pos2, player, index))
                {
                    return true;
                }
            }

            if (TrySpawnFromFallbackRings(player, index))
                return true;

            if (TrySpawnFromEmergencyPoints(player, index))
                return true;

            Debug.LogWarning($"[PoliceSpawn] Failed to spawn Police_{index + 1} after retries");
            return false;
        }

        private bool TrySpawnFromFallbackRings(Transform player, int index)
        {
            if (player == null) return false;
            if (fallbackRingSamples <= 0 || fallbackRingCount <= 0) return false;

            float minRadius = Mathf.Max(minSpawnDistanceFromPlayer + 1f, spawnDistance);
            float maxRadius = Mathf.Max(minRadius + 2f, fallbackRingMaxRadius);

            for (int ring = 0; ring < fallbackRingCount; ring++)
            {
                float t = fallbackRingCount == 1 ? 0f : (float)ring / (fallbackRingCount - 1);
                float radius = Mathf.Lerp(minRadius, maxRadius, t);
                float startAngle = Random.Range(0f, 360f);

                for (int sample = 0; sample < fallbackRingSamples; sample++)
                {
                    float angle = startAngle + (360f / fallbackRingSamples) * sample;
                    float rad = angle * Mathf.Deg2Rad;

                    Vector3 candidate = player.position + new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * radius;

                    if (!UnityEngine.AI.NavMesh.SamplePosition(candidate, out var hit, spawnRadius * 2f, UnityEngine.AI.NavMesh.AllAreas))
                        continue;

                    Vector3 pos = hit.position;
                    if (IsTooCloseToPlayer(pos, player)) continue;
                    if (IsTooCloseToOtherPolice(pos)) continue;
                    if (!IsSpawnValid(pos, player, allowRelaxedPathFallback)) continue;

                    if (SpawnPoliceAtNavMeshPoint(pos, player, index))
                        return true;
                }
            }

            return false;
        }

        private bool TrySpawnFromEmergencyPoints(Transform player, int index)
        {
            if (emergencySpawnPoints == null || emergencySpawnPoints.Count == 0)
                return false;

            int start = Random.Range(0, emergencySpawnPoints.Count);
            for (int i = 0; i < emergencySpawnPoints.Count; i++)
            {
                Transform point = emergencySpawnPoints[(start + i) % emergencySpawnPoints.Count];
                if (point == null) continue;

                if (!UnityEngine.AI.NavMesh.SamplePosition(point.position, out var hit, spawnRadius * 3f, UnityEngine.AI.NavMesh.AllAreas))
                    continue;

                Vector3 pos = hit.position;
                if (IsTooCloseToPlayer(pos, player)) continue;
                if (IsTooCloseToOtherPolice(pos)) continue;
                if (!IsSpawnValid(pos, player, true)) continue;

                if (SpawnPoliceAtNavMeshPoint(pos, player, index))
                    return true;
            }

            return false;
        }

        private bool IsSpawnValid(Vector3 pos, Transform player)
        {
            return IsSpawnValid(pos, player, false);
        }

        private bool IsSpawnValid(Vector3 pos, Transform player, bool allowRelaxedPath)
        {
            float dy = Mathf.Abs(pos.y - player.position.y);
            if (dy > maxSpawnHeightDiff) return false;

            if (requirePathToPlayer)
            {
                if (!TryGetPathTargetNearPlayer(player, out Vector3 pathTarget))
                    return allowRelaxedPath;

                UnityEngine.AI.NavMeshPath path = new UnityEngine.AI.NavMeshPath();
                bool gotPath = UnityEngine.AI.NavMesh.CalculatePath(pos, pathTarget, UnityEngine.AI.NavMesh.AllAreas, path);
                if (!gotPath) return false;
                if (path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete) return true;

                if (allowRelaxedPath &&
                    path.status == UnityEngine.AI.NavMeshPathStatus.PathPartial &&
                    path.corners != null &&
                    path.corners.Length > 1)
                {
                    return true;
                }

                return false;
            }

            return true;
        }

        private bool TryGetPathTargetNearPlayer(Transform player, out Vector3 pathTarget)
        {
            if (player == null)
            {
                pathTarget = Vector3.zero;
                return false;
            }

            if (UnityEngine.AI.NavMesh.SamplePosition(player.position, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas))
            {
                pathTarget = hit.position;
                return true;
            }

            for (float radius = 4f; radius <= 24f; radius += 4f)
            {
                if (UnityEngine.AI.NavMesh.SamplePosition(player.position, out hit, radius, UnityEngine.AI.NavMesh.AllAreas))
                {
                    pathTarget = hit.position;
                    return true;
                }
            }

            pathTarget = player.position;
            return false;
        }

        private bool IsTooCloseToPlayer(Vector3 pos, Transform player)
        {
            return Vector3.Distance(pos, player.position) < minSpawnDistanceFromPlayer;
        }

        private bool IsTooCloseToOtherPolice(Vector3 pos)
        {
            for (int i = 0; i < activePolice.Count; i++)
            {
                var p = activePolice[i];
                if (p == null) continue;

                float d = Vector3.Distance(pos, p.transform.position);
                if (d < minSpawnDistanceFromOtherPolice) return true;
            }
            return false;
        }

        private bool SpawnPoliceAtNavMeshPoint(Vector3 navPos, Transform player, int index)
        {
            try
            {

                GameObject policeObj = Instantiate(policePrefab, navPos, Quaternion.identity, policeParent);
                policeObj.name = $"Police_{index + 1}";

                var agent = policeObj.GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (agent == null) agent = policeObj.AddComponent<UnityEngine.AI.NavMeshAgent>();

                agent.Warp(navPos);

                if (!agent.isOnNavMesh)
                {
                    Destroy(policeObj);
                    return false;
                }

                Vector3 dir = player.position - policeObj.transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.001f)
                    policeObj.transform.rotation = Quaternion.LookRotation(dir);

                var policeAI = policeObj.GetComponent<PoliceAI>();
                if (policeAI == null) policeAI = policeObj.AddComponent<PoliceAI>();

                policeAI.ConfigureFootsteps(
                    enablePoliceFootsteps,
                    policeFootstepClips,
                    useAnimationEventFootsteps,
                    onlyClosestPolicePlaysFootsteps,
                    policeFootstepVolume);
                policeAI.StartChase(player);
                activePolice.Add(policeAI);

                var clonedIcon = Instantiate(policeIcon, policeIcon.transform.parent);
                clonedIcon.SetActive(true);

                var minimapIcon = clonedIcon.GetComponent<MinimapIcon>();
                minimapIcon.target = policeObj.transform;

                spawnedIcons.Add(clonedIcon);

                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[PoliceSpawn] Spawn error Police_{index + 1}: {e.Message}");
                return false;
            }
        }

        private Vector3 GetStrategicSpawnPosition(Vector3 crimeLocation, Transform player, int index)
        {
            Vector3 playerPos = player.position;
            Vector3 fwd = player.forward;

            Vector3 target;
            if (index == 0) target = playerPos - fwd * spawnDistance;
            else if (index == 1) target = playerPos + player.right * spawnDistance;
            else
            {
                float angle = (360f / Mathf.Max(1, policeToSpawn)) * index;
                float rad = angle * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(rad) * spawnDistance, 0f, Mathf.Sin(rad) * spawnDistance);
                target = playerPos + offset;
            }

            if (UnityEngine.AI.NavMesh.SamplePosition(target, out var hit, spawnRadius, UnityEngine.AI.NavMesh.AllAreas))
                return hit.position;

            if (UnityEngine.AI.NavMesh.SamplePosition(target, out hit, spawnRadius * 3f, UnityEngine.AI.NavMesh.AllAreas))
                return hit.position;

            if (UnityEngine.AI.NavMesh.SamplePosition(crimeLocation, out hit, spawnRadius * 3f, UnityEngine.AI.NavMesh.AllAreas))
                return hit.position;

            return playerPos;
        }

        // Called only when a police truly SEES the player (resets escape progress)
        public void ReportSight(Vector3 playerPos, Vector3 playerVel)
        {
            if (!chaseActive) return;

            playerWasSeenAtLeastOnce = true;

            lastKnownPlayerPos = playerPos;
            lastKnownPlayerVel = playerVel;
            lastInfoTime = Time.time;

            currentEscapeTimer = 0f;
            allPoliceLostSightLastFrame = false;
        }

        // Called when a police HEARS the player (does NOT reset escape progress)
        public void ReportHeard(Vector3 playerPos, Vector3 playerVel)
        {
            if (!chaseActive) return;

            playerWasSeenAtLeastOnce = true;

            lastKnownPlayerPos = playerPos;
            lastKnownPlayerVel = playerVel;
            lastInfoTime = Time.time;
        }

        public PoliceOrder GetOrderFor(PoliceAI police)
        {
            if (!chaseActive || currentTarget == null || police == null)
                return new PoliceOrder { type = PoliceOrderType.Search, destination = Vector3.zero, leader = null };

            PoliceAI seer = null;
            int seers = 0;

            for (int i = 0; i < activePolice.Count; i++)
            {
                var p = activePolice[i];
                if (p == null) continue;

                if (p.HasLineOfSight)
                {
                    seers++;
                    seer = p;
                }
            }

            if (seers >= 2)
            {
                return new PoliceOrder
                {
                    type = PoliceOrderType.ChasePlayer,
                    destination = currentTarget.position,
                    leader = null
                };
            }

            if (seers == 1 && seer != null)
            {
                if (police == seer)
                {
                    return new PoliceOrder
                    {
                        type = PoliceOrderType.ChasePlayer,
                        destination = currentTarget.position,
                        leader = null
                    };
                }

                return new PoliceOrder
                {
                    type = PoliceOrderType.FollowLeader,
                    destination = seer.transform.position,
                    leader = seer
                };
            }

            // None see: smart search around predicted last info
            float dt = Mathf.Clamp(Time.time - lastInfoTime, 0f, 2.5f);
            Vector3 predicted = lastKnownPlayerPos + lastKnownPlayerVel * dt;

            int idx = activePolice.IndexOf(police);
            if (idx < 0) idx = 0;

            Vector3 searchPoint;

            if (idx == 0)
                searchPoint = SampleOrFallback(predicted, predicted);
            else
                searchPoint = FindCornerLikePoint(predicted, idx);

            return new PoliceOrder
            {
                type = PoliceOrderType.Search,
                destination = searchPoint,
                leader = null
            };
        }

        private Vector3 FindCornerLikePoint(Vector3 center, int index)
        {
            int attempts = Mathf.Max(8, cornerSamples);

            Vector3 bestPoint = center;
            float bestScore = -999999f;

            float baseAngle = (360f / Mathf.Max(1, attempts)) * (index % attempts);

            for (int i = 0; i < attempts; i++)
            {
                float angle = baseAngle + (360f / attempts) * i;
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;

                Vector3 raw = center + dir * cornerSearchRadius;

                if (!UnityEngine.AI.NavMesh.SamplePosition(raw, out var hit, 6f, UnityEngine.AI.NavMesh.AllAreas))
                    continue;

                var path = new UnityEngine.AI.NavMeshPath();
                bool ok = UnityEngine.AI.NavMesh.CalculatePath(center, hit.position, UnityEngine.AI.NavMesh.AllAreas, path);
                if (!ok) continue;
                if (path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) continue;

                if (path.corners == null || path.corners.Length < 3)
                    continue;

                Vector3 a = path.corners[path.corners.Length - 3];
                Vector3 b = path.corners[path.corners.Length - 2];
                Vector3 c = path.corners[path.corners.Length - 1];

                Vector3 ab = b - a; ab.y = 0f;
                Vector3 bc = c - b; bc.y = 0f;

                if (ab.sqrMagnitude < 0.01f || bc.sqrMagnitude < 0.01f)
                    continue;

                float bend = Vector3.Angle(ab, bc);
                float dist = Vector3.Distance(center, hit.position);

                float score = bend - dist;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestPoint = hit.position;
                }
            }

            if (bestScore < -900000f)
            {
                float ang = (360f / Mathf.Max(1, activePolice.Count)) * index;
                Vector3 ring = center + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * 10f;
                return SampleOrFallback(ring, center);
            }

            return bestPoint;
        }

        private Vector3 SampleOrFallback(Vector3 raw, Vector3 fallback)
        {
            if (UnityEngine.AI.NavMesh.SamplePosition(raw, out var hit, 6f, UnityEngine.AI.NavMesh.AllAreas))
                return hit.position;

            if (UnityEngine.AI.NavMesh.SamplePosition(fallback, out hit, 6f, UnityEngine.AI.NavMesh.AllAreas))
                return hit.position;

            return fallback;
        }

        public void OnPlayerCaught(GameObject player)
        {
            if (player == null) return;
            if (waitingForCaughtRespawn) return;

            chaseActive = false;
            currentEscapeTimer = 0f;
            currentTarget = null;
            isSpawningDelayActive = false;
            pendingPlayer = null;

            PlayerInventory inv = player.GetComponent<PlayerInventory>();
            if (inv != null) ApplyConsequences(inv);

            for (int i = 0; i < activePolice.Count; i++)
            {
                if (activePolice[i] != null) activePolice[i].StopChase();
            }

            CancelInvoke(nameof(ClearActivePolice));
            if (caughtDespawnDelay <= 0f) ClearActivePolice();
            else Invoke(nameof(ClearActivePolice), caughtDespawnDelay);

            waitingForCaughtRespawn = true;
            pendingCaughtPlayer = player;

            if (caughtRespawnUI == null)
                caughtRespawnUI = CaughtRespawnUIController.Instance;

            if (caughtRespawnUI == null)
                caughtRespawnUI = FindObjectOfType<CaughtRespawnUIController>(true);

            if (caughtRespawnUI != null)
            {
                caughtRespawnUI.ShowCaughtScreen(player, ConfirmCaughtRespawn);
            }
            else
            {
                Debug.LogWarning("[PoliceSpawn] CaughtRespawnUIController not found. Respawning immediately.");
                ConfirmCaughtRespawn();
            }
        }

        private void ConfirmCaughtRespawn()
        {
            if (!waitingForCaughtRespawn) return;

            waitingForCaughtRespawn = false;

            GameObject player = pendingCaughtPlayer;
            pendingCaughtPlayer = null;

            RespawnPlayer(player);
        }

        private void LateUpdate()
        {
            // Safety net: if caught screen is active, keep gameplay frozen.
            if (!waitingForCaughtRespawn) return;

            if (pendingCaughtPlayer != null)
            {
                var fp = pendingCaughtPlayer.GetComponentInChildren<FirstPersonController>(true);
                if (fp != null) fp.SetLock(true);
            }
        }

        private void RespawnPlayer(GameObject player)
        {
            if (player == null) return;

            GameManager gameManager = FindFirstObjectByType<GameManager>();
            if (gameManager != null)
            {
                if (gameManager.player == null)
                    gameManager.player = player;

                gameManager.RespawnPlayer(false);
                return;
            }

            Debug.LogWarning("[PoliceSpawn] GameManager not found. Attempting to use PlayerController spawn point.");

            var playerController = player.GetComponent<PlayerController>();
            if (playerController != null && playerController.spawnPoint != null)
            {
                playerController.SpawnAtPoint();
                return;
            }

            Vector3 fallbackRespawn = new Vector3(0f, 9f, -35f);
            var controller = player.GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.enabled = false;
                player.transform.position = fallbackRespawn;
                controller.enabled = true;
            }
            else
            {
                player.transform.position = fallbackRespawn;
            }
        }

        private void ApplyConsequences(PlayerInventory inventory)
        {
            List<int> slots = new List<int>();
            for (int i = 0; i < inventory.inventory.slots.Length; i++)
            {
                if (inventory.inventory.slots[i] != null && inventory.inventory.slots[i].itemData != null)
                    slots.Add(i);
            }

            // Track which items are lost for toast notifications.
            List<string> lostItemNames = new List<string>();
            int take = Mathf.Min(itemsToLose, slots.Count);
            for (int i = 0; i < take; i++)
            {
                int r = Random.Range(0, slots.Count);
                int idx = slots[r];
                slots.RemoveAt(r);

                ItemStack lostStack = inventory.inventory.slots[idx];
                if (lostStack != null && lostStack.itemData != null)
                    lostItemNames.Add(lostStack.itemData.itemName);

                inventory.inventory.slots[idx] = null;
            }

            int coinsToTake = Mathf.FloorToInt(inventory.coins * coinPercentageLost);
            if (coinsToTake > 0) inventory.coins = Mathf.Max(0, inventory.coins - coinsToTake);

            if (inventory.inventoryUI != null) inventory.inventoryUI.RefreshUI();
            inventory.NotifyUpdates();

            // Show toast notifications for consequences (cap at 3 items + 1 coins).
            var toastController = ChestLockpickUIController.EnsureInstance();
            if (toastController == null) return;

            int toastCount = Mathf.Min(lostItemNames.Count, 3);
            for (int i = 0; i < toastCount; i++)
                toastController.ShowSystemToast("Lost Item", lostItemNames[i], "X");

            int remaining = lostItemNames.Count - toastCount;
            if (remaining > 0)
                toastController.ShowSystemToast("Lost Items", $"...and {remaining} more item(s) confiscated.", "X");

            if (coinsToTake > 0)
                toastController.ShowSystemToast("Coins Lost", $"{coinsToTake} coins confiscated.", "$");
        }

        public void OnPlayerEscaped()
        {
            if (!chaseActive) return;

            AttributeManager.Instance.PerformActivity("Evading");

            chaseActive = false;
            currentEscapeTimer = 0f;

            for (int i = 0; i < activePolice.Count; i++)
            {
                if (activePolice[i] != null) activePolice[i].StopChase();
            }

            CancelInvoke(nameof(ClearActivePolice));
            if (escapedDespawnDelay <= 0f) ClearActivePolice();
            else Invoke(nameof(ClearActivePolice), escapedDespawnDelay);

            // Toast: player escaped
            ChestLockpickUIController.EnsureInstance()?.ShowSystemToast(
                "Escaped!", "You lost the guards.", "✓");
        }

        public void ClearActivePolice()
        {
            for (int i = 0; i < activePolice.Count; i++)
            {
                if (activePolice[i] != null) Destroy(activePolice[i].gameObject);
            }

            for (int i = 0; i < spawnedIcons.Count; i++)
            {
                if (spawnedIcons[i] != null) Destroy(spawnedIcons[i]);
            }

            activePolice.Clear();
            spawnedIcons.Clear();
            chaseActive = false;
            currentEscapeTimer = 0f;
        }

        private void OnGUI()
        {
            // -------------------- UPDATED: Pre-spawn countdown UI message --------------------
            if (isSpawningDelayActive)
            {
                float remaining = Mathf.Max(0f, spawnDelayEndTime - Time.time);

                GUIStyle style = new GUIStyle
                {
                    fontSize = 22,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };

                style.normal.textColor = Color.red;

                string msg =
                    pendingTrigger == SpawnTrigger.CaughtStealing
                        ? $"👁 Someone saw you stealing! Police will spawn in {remaining:F1}s"
                        : $"❌ You failed to steal! Police will spawn in {remaining:F1}s";

                GUI.Label(
                    new Rect(Screen.width / 2 - 350, 50, 700, 30),
                    msg,
                    style
                );

                return; // do not show chase UI until after spawn
            }
            // -------------------------------------------------------------------

            if (!chaseActive || currentTarget == null) return;

            GUIStyle style2 = new GUIStyle
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            bool anyPoliceHasLOS = false;
            for (int i = 0; i < activePolice.Count; i++)
            {
                if (activePolice[i] != null && activePolice[i].HasLineOfSight)
                {
                    anyPoliceHasLOS = true;
                    break;
                }
            }

            string statusText;
            if (anyPoliceHasLOS)
            {
                statusText = "🚨 POLICE CHASING 🚨";
                style2.normal.textColor = Color.red;
            }
            else if (!playerWasSeenAtLeastOnce)
            {
                statusText = "👮 Searching...";
                style2.normal.textColor = new Color(1f, 0.6f, 0f);
            }
            else
            {
                float timeRemaining = Mathf.Max(0f, escapeTime - currentEscapeTimer);
                float progress = EscapeProgress;
                statusText = $"⚠️ EVADING... {timeRemaining:F1}s";

                if (progress > 0.7f) style2.normal.textColor = Color.green;
                else if (progress > 0.4f) style2.normal.textColor = Color.yellow;
                else style2.normal.textColor = new Color(1f, 0.6f, 0f);
            }

            GUI.Label(new Rect(Screen.width / 2 - 200, 50, 400, 30), statusText, style2);

            if (!anyPoliceHasLOS && playerWasSeenAtLeastOnce)
            {
                float barWidth = 400f;
                float barHeight = 20f;
                float barX = Screen.width / 2 - barWidth / 2;
                float barY = 85f;

                GUI.color = Color.black;
                GUI.Box(new Rect(barX - 2, barY - 2, barWidth + 4, barHeight + 4), "");

                GUI.color = EscapeProgress > 0.7f ? Color.green : Color.yellow;
                GUI.Box(new Rect(barX, barY, barWidth * EscapeProgress, barHeight), "");

                GUI.color = Color.white;
            }
        }
    }
}
