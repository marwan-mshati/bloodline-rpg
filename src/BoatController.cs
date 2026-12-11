using System;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class BoatController : Rideable
{
    [Header("References")]
    [SerializeField] private Rigidbody rb;
    [SerializeField] private Collider hullCollider;
    [SerializeField] private BoxCollider waterArea;
    [SerializeField] private Renderer waterSurfaceRenderer;
    [SerializeField] private bool autoResolveWaterArea;
    [SerializeField] private bool autoResolveWaterSurface = true;
    [SerializeField] private string waterSurfaceObjectName = "SM_Env_Ocean_Plane_01";

    [Header("Movement")]
    [SerializeField] private float maxForwardSpeed = 8f;
    [SerializeField] private float maxReverseSpeed = 3f;
    [SerializeField] private float acceleration = 7f;
    [SerializeField] private float deceleration = 10f;
    [SerializeField] private float turnSpeed = 90f;
    [SerializeField] private float turnResponsivenessAtRest = 0.35f;

    [Header("Navigation")]
    [SerializeField] private float boundaryPadding = 1.25f;
    [SerializeField] private float collisionSkin = 0.05f;
    [SerializeField] private float shorelineCollisionHeight = 0.6f;
    [SerializeField] private float shorelineCollisionOffset = 0.35f;
    [SerializeField] private float shorelineInset = 0.15f;
    [SerializeField] private float shorelineMinimumBlockingHeight = -0.1f;
    [SerializeField] private bool followWaveMotion = false;
    [SerializeField] private float waveHeightScale = 0.15f;

    private readonly RaycastHit[] castHits = new RaycastHit[8];

    private float currentSpeed;
    private float baseSurfaceY;
    private Quaternion visualRotationOffset;
    private Vector3 currentForward;
    private bool hasRider;

    private void Awake()
    {
        CacheReferences();
        ResolveWaterReferences();
        CacheRotationOffset();
        baseSurfaceY = transform.position.y;
        PrepareRigidBody();
    }

    private void OnEnable()
    {
        CacheReferences();
        ResolveWaterReferences();
        CacheRotationOffset();
        PrepareRigidBody();
        currentSpeed = 0f;
        SnapToWaterSurface();
    }

    private void OnValidate()
    {
        CacheReferences();

        if (rb == null)
            return;

        rb.useGravity = false;
        rb.isKinematic = true;
    }

    private void OnDisable()
    {
        currentSpeed = 0f;
        hasRider = false;

        if (rb == null)
            return;

        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;
        rb.useGravity = false;
    }

    private void Update()
    {
        if (!hasRider)
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, deceleration * Time.deltaTime);
            return;
        }

        InputManager inputManager = InputManager.Instance;
        if (inputManager == null)
            return;

        Vector2 moveInput = inputManager.GetPlayerMovement();

        UpdateSpeed(moveInput.y, Time.deltaTime);
        UpdateHeading(moveInput.x, Time.deltaTime);
        MoveBoat(Time.deltaTime);
        SnapToWaterSurface();
    }

    private void CacheReferences()
    {
        if (rb == null)
            rb = GetComponent<Rigidbody>();

        if (hullCollider == null)
            hullCollider = GetComponent<Collider>();
    }

    private void PrepareRigidBody()
    {
        if (rb == null)
            return;

        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.useGravity = false;
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    private void ResolveWaterArea()
    {
        if (waterArea != null || !autoResolveWaterArea)
            return;

        int waterLayer = LayerMask.NameToLayer("Water");
        if (waterLayer < 0)
            return;

        BoxCollider[] areas = FindObjectsOfType<BoxCollider>(true);
        BoxCollider bestMatch = null;
        float bestDistance = float.PositiveInfinity;

        foreach (BoxCollider candidate in areas)
        {
            if (candidate == null || !candidate.enabled || !candidate.isTrigger)
                continue;

            if (candidate.gameObject.layer != waterLayer)
                continue;

            if (candidate.bounds.Contains(transform.position))
            {
                waterArea = candidate;
                return;
            }

            float distance = (candidate.ClosestPoint(transform.position) - transform.position).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestMatch = candidate;
            }
        }

        waterArea = bestMatch;
    }

    private void ResolveWaterSurfaceRenderer()
    {
        if (waterSurfaceRenderer != null || !autoResolveWaterSurface || string.IsNullOrWhiteSpace(waterSurfaceObjectName))
            return;

        Renderer[] renderers = FindObjectsOfType<Renderer>(true);
        Renderer bestMatch = null;
        float bestDistance = float.PositiveInfinity;

        foreach (Renderer candidate in renderers)
        {
            if (candidate == null || !candidate.enabled || !candidate.gameObject.activeInHierarchy)
                continue;

            if (!candidate.name.Equals(waterSurfaceObjectName, StringComparison.OrdinalIgnoreCase))
                continue;

            Bounds candidateBounds = candidate.bounds;
            if (candidateBounds.size.sqrMagnitude < 0.0001f)
                continue;

            if (IsInsidePlanarBounds(candidateBounds, transform.position))
            {
                waterSurfaceRenderer = candidate;
                return;
            }

            float distance = GetPlanarDistanceToBounds(candidateBounds, transform.position);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestMatch = candidate;
            }
        }

        waterSurfaceRenderer = bestMatch;
    }

    private void ResolveWaterReferences()
    {
        ResolveWaterArea();
        ResolveWaterSurfaceRenderer();
    }

    private void CacheRotationOffset()
    {
        Vector3 planarForward = GetPlanarBoatForward();
        if (planarForward.sqrMagnitude < 0.0001f)
            planarForward = Vector3.forward;

        currentForward = planarForward.normalized;
        visualRotationOffset = Quaternion.Inverse(Quaternion.LookRotation(currentForward, Vector3.up)) * transform.rotation;
    }

    private void UpdateSpeed(float throttleInput, float deltaTime)
    {
        float targetSpeed;
        float speedChange;

        if (throttleInput > 0f)
        {
            targetSpeed = throttleInput * maxForwardSpeed;
            speedChange = acceleration;
        }
        else if (throttleInput < 0f)
        {
            targetSpeed = throttleInput * maxReverseSpeed;
            speedChange = acceleration;
        }
        else
        {
            targetSpeed = 0f;
            speedChange = deceleration;
        }

        currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, speedChange * deltaTime);
    }

    private void UpdateHeading(float steerInput, float deltaTime)
    {
        if (Mathf.Approximately(steerInput, 0f))
            return;

        float speedRatio = Mathf.InverseLerp(0f, maxForwardSpeed, Mathf.Abs(currentSpeed));
        float steeringFactor = Mathf.Lerp(turnResponsivenessAtRest, 1f, speedRatio);
        float deltaYaw = steerInput * turnSpeed * steeringFactor * deltaTime;

        Quaternion yawRotation = Quaternion.AngleAxis(deltaYaw, Vector3.up);
        currentForward = Vector3.ProjectOnPlane(yawRotation * currentForward, Vector3.up).normalized;

        if (currentForward.sqrMagnitude < 0.0001f)
            currentForward = Vector3.forward;

        transform.rotation = Quaternion.LookRotation(currentForward, Vector3.up) * visualRotationOffset;
    }

    private void MoveBoat(float deltaTime)
    {
        if (Mathf.Approximately(currentSpeed, 0f))
            return;

        Vector3 desiredPosition = transform.position + (currentForward * currentSpeed * deltaTime);
        desiredPosition = ClampToWaterArea(desiredPosition);

        Vector3 movement = desiredPosition - transform.position;
        if (movement.sqrMagnitude < 0.000001f)
        {
            currentSpeed = 0f;
            return;
        }

        movement = ClipMovementAgainstWorld(movement);
        transform.position += movement;
    }

    private Vector3 ClipMovementAgainstWorld(Vector3 desiredMovement)
    {
        if (hullCollider == null)
            return desiredMovement;

        Vector3 direction = desiredMovement.normalized;
        float distance = desiredMovement.magnitude;
        float allowedDistance = distance;
        Vector3 center = GetShoreCollisionProbeCenter();
        Vector3 right = GetPlanarRight();
        float forwardExtent = Mathf.Max(0.2f, GetPlanarExtent(currentForward));
        float sideExtent = Mathf.Max(0.2f, GetPlanarExtent(right));
        float probeRadius = Mathf.Min(Mathf.Max(0.15f, sideExtent - shorelineInset), shorelineCollisionHeight * 0.5f);
        float lateralOffset = Mathf.Max(0f, sideExtent - probeRadius);
        float forwardSign = Vector3.Dot(direction, currentForward) >= 0f ? 1f : -1f;
        Vector3 directionalOffset = currentForward * Mathf.Max(0f, forwardExtent - probeRadius) * forwardSign;

        allowedDistance = Mathf.Min(allowedDistance, GetAllowedTravelDistance(center + directionalOffset, probeRadius, direction, distance));
        if (lateralOffset > 0.001f)
        {
            allowedDistance = Mathf.Min(allowedDistance, GetAllowedTravelDistance(center + directionalOffset + (right * lateralOffset), probeRadius, direction, distance));
            allowedDistance = Mathf.Min(allowedDistance, GetAllowedTravelDistance(center + directionalOffset - (right * lateralOffset), probeRadius, direction, distance));
        }

        if (allowedDistance < distance)
            currentSpeed = 0f;

        return direction * allowedDistance;
    }

    private float GetAllowedTravelDistance(Vector3 origin, float radius, Vector3 direction, float distance)
    {
        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            radius,
            direction,
            castHits,
            distance + collisionSkin,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );

        float allowedDistance = distance;
        float blockingHeight = GetSurfaceY(origin) + shorelineMinimumBlockingHeight;
        for (int i = 0; i < hitCount; i++)
        {
            Collider hitCollider = castHits[i].collider;
            if (hitCollider == null || hitCollider.isTrigger)
                continue;

            Transform hitTransform = hitCollider.transform;
            if (hitTransform == transform || hitTransform.IsChildOf(transform))
                continue;

            float hitHeight = Mathf.Max(hitCollider.bounds.max.y, castHits[i].point.y);
            if (hitHeight < blockingHeight)
                continue;

            allowedDistance = Mathf.Min(allowedDistance, Mathf.Max(0f, castHits[i].distance - collisionSkin));
        }

        return allowedDistance;
    }

    private Vector3 GetShoreCollisionProbeCenter()
    {
        Vector3 center = hullCollider.bounds.center;
        center.y = GetSurfaceY(transform.position) + shorelineCollisionOffset;
        return center;
    }

    private Vector3 ClampToWaterArea(Vector3 worldPosition)
    {
        if (waterArea == null)
        {
            if (waterSurfaceRenderer != null)
                return ClampToWaterSurface(worldPosition);

            return new Vector3(worldPosition.x, GetSurfaceY(worldPosition), worldPosition.z);
        }

        Vector3 localPoint = waterArea.transform.InverseTransformPoint(worldPosition) - waterArea.center;
        Vector3 scale = waterArea.transform.lossyScale;
        Vector3 scaledSize = new Vector3(
            Mathf.Abs(waterArea.size.x * scale.x),
            Mathf.Abs(waterArea.size.y * scale.y),
            Mathf.Abs(waterArea.size.z * scale.z)
        );
        Vector3 halfSize = scaledSize * 0.5f;

        float dynamicPadding = boundaryPadding;
        if (hullCollider != null)
            dynamicPadding += Mathf.Max(hullCollider.bounds.extents.x, hullCollider.bounds.extents.z);

        float xLimit = Mathf.Max(0f, halfSize.x - dynamicPadding);
        float zLimit = Mathf.Max(0f, halfSize.z - dynamicPadding);

        localPoint.x = Mathf.Clamp(localPoint.x, -xLimit, xLimit);
        localPoint.z = Mathf.Clamp(localPoint.z, -zLimit, zLimit);

        Vector3 clampedWorld = waterArea.transform.TransformPoint(localPoint + waterArea.center);
        clampedWorld.y = GetSurfaceY(clampedWorld);

        return clampedWorld;
    }

    private Vector3 ClampToWaterSurface(Vector3 worldPosition)
    {
        Bounds bounds = waterSurfaceRenderer.bounds;
        float dynamicPadding = boundaryPadding + Mathf.Max(GetPlanarExtent(currentForward), GetPlanarExtent(GetPlanarRight()));

        float minX = bounds.min.x + dynamicPadding;
        float maxX = bounds.max.x - dynamicPadding;
        float minZ = bounds.min.z + dynamicPadding;
        float maxZ = bounds.max.z - dynamicPadding;

        if (minX > maxX)
        {
            minX = bounds.center.x;
            maxX = bounds.center.x;
        }

        if (minZ > maxZ)
        {
            minZ = bounds.center.z;
            maxZ = bounds.center.z;
        }

        return new Vector3(
            Mathf.Clamp(worldPosition.x, minX, maxX),
            GetSurfaceY(worldPosition),
            Mathf.Clamp(worldPosition.z, minZ, maxZ)
        );
    }

    private void SnapToWaterSurface()
    {
        Vector3 position = transform.position;
        position.y = GetSurfaceY(position);
        transform.position = position;
    }

    private float GetSurfaceY(Vector3 worldPosition)
    {
        if (!followWaveMotion || WaveManager.instance == null)
            return baseSurfaceY;

        return baseSurfaceY + (WaveManager.instance.GetWaveHeight(worldPosition.x, worldPosition.z) * waveHeightScale);
    }

    private Vector3 GetPlanarBoatForward()
    {
        Vector3 forward = Vector3.ProjectOnPlane(-transform.up, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);

        return forward.normalized;
    }

    private Vector3 GetPlanarRight()
    {
        Vector3 right = Vector3.Cross(Vector3.up, currentForward);
        if (right.sqrMagnitude < 0.0001f)
            right = Vector3.right;

        return right.normalized;
    }

    private float GetPlanarExtent(Vector3 direction)
    {
        if (hullCollider == null)
            return 0f;

        Vector3 planarDirection = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
        if (planarDirection.sqrMagnitude < 0.0001f)
            return 0f;

        Bounds bounds = hullCollider.bounds;
        return
            (Mathf.Abs(planarDirection.x) * bounds.extents.x) +
            (Mathf.Abs(planarDirection.z) * bounds.extents.z);
    }

    private bool IsInsidePlanarBounds(Bounds bounds, Vector3 worldPosition)
    {
        return
            worldPosition.x >= bounds.min.x &&
            worldPosition.x <= bounds.max.x &&
            worldPosition.z >= bounds.min.z &&
            worldPosition.z <= bounds.max.z;
    }

    private float GetPlanarDistanceToBounds(Bounds bounds, Vector3 worldPosition)
    {
        float clampedX = Mathf.Clamp(worldPosition.x, bounds.min.x, bounds.max.x);
        float clampedZ = Mathf.Clamp(worldPosition.z, bounds.min.z, bounds.max.z);
        Vector2 delta = new Vector2(worldPosition.x - clampedX, worldPosition.z - clampedZ);
        return delta.sqrMagnitude;
    }

    public void SetRiderState(bool isRidden)
    {
        hasRider = isRidden;

        if (!hasRider)
            currentSpeed = 0f;
    }

    public void EnsureIdleState()
    {
        CacheReferences();
        ResolveWaterReferences();
        CacheRotationOffset();
        baseSurfaceY = transform.position.y;
        hasRider = false;
        currentSpeed = 0f;
        PrepareRigidBody();
        SnapToWaterSurface();
    }
}
