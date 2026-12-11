using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public class WorkerWateringVisuals : MonoBehaviour
{
    [Header("Watering Can")]
    public GameObject wateringCanPrefab;
    public Material wateringMaterial;
    public string primaryRightHandBoneName = "Hand_R";
    public string secondaryRightHandBoneName = "RightHand";
    public string tertiaryRightHandBoneName = "mixamorig:RightHand";
    public string wateringCanGripPointName = "GripPoint";
    public string wateringCanPourPointName = "PourPoint";
    public Vector3 wateringCanLocalPosition = new Vector3(0.38f, 0.2f, 0.1f);
    public Vector3 wateringCanLocalEulerAngles = new Vector3(90f, 90f, 270f);
    public Vector3 wateringCanLocalScale = new Vector3(0.5f, 0.5f, 0.5f);
    public Vector3 wateringCanGripOffset = new Vector3(-0.01f, 0.01f, 0f);
    public Vector3 wateringStreamOffset = new Vector3(-0.03f, 0.12f, 0f);

    [Header("Water Flow")]
    public Color wateringStreamColor = new Color(0.35f, 0.76f, 1f, 0.65f);
    public int wateringStreamHoleCount = 7;
    public float wateringStreamHoleSpread = 0.045f;
    public float wateringStreamHoleArc = 0.012f;
    public float wateringStreamHoleFanSpread = 0.08f;
    public float wateringStreamWidth = 0.012f;
    public float wateringStreamEndWidth = 0.006f;
    public float wateringStreamLength = 0.34f;
    public float wateringStreamDrop = 0.24f;
    public Vector3 wateringStreamLocalDirection = new Vector3(-1f, -0.18f, 0f);
    public int wateringStreamSegments = 6;
    public float wateringStreamFlowSpeed = 0.9f;
    public float wateringStreamTextureTiling = 1.1f;
    public float wateringStreamSwayAmplitude = 0.004f;
    public float wateringStreamSwaySpeed = 4.6f;
    public float wateringStreamRippleAmplitude = 0.0025f;
    public float wateringStreamRippleFrequency = 4.25f;

    private Transform rightHandBone;
    private GameObject wateringCanInstance;
    private Transform wateringStreamRoot;
    private LineRenderer[] wateringStreams = new LineRenderer[0];
    private Material wateringStreamMaterialInstance;
    private Material sourceWateringMaterial;
    private bool visualsVisible;
    private bool initializationAttempted;

    private void Awake()
    {
        InitializeIfNeeded();
        ApplyVisibility();
    }

    private void LateUpdate()
    {
        if (!InitializeIfNeeded())
            return;

        RefreshVisuals();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying)
            return;

        if (!InitializeIfNeeded())
            return;

        RefreshVisuals();
    }

    private void OnDestroy()
    {
        DestroyWateringMaterialInstance();
    }

    public void SetVisible(bool isVisible)
    {
        visualsVisible = isVisible;
        ApplyVisibility();
    }

    private bool InitializeIfNeeded()
    {
        if (wateringCanInstance != null)
            return true;

        if (initializationAttempted || wateringCanPrefab == null)
            return false;

        initializationAttempted = true;
        rightHandBone = FindHandBone();

        if (rightHandBone == null)
        {
            Debug.LogWarning($"[WorkerWateringVisuals] Could not find a right-hand bone on {name}.");
            return false;
        }

        wateringCanInstance = Instantiate(wateringCanPrefab, rightHandBone);
        wateringCanInstance.name = "WorkerWaterCan";

        foreach (Collider colliderComponent in wateringCanInstance.GetComponentsInChildren<Collider>(true))
            colliderComponent.enabled = false;

        EnsureWateringStreams();
        RefreshVisuals();
        ApplyVisibility();
        return true;
    }

    private void RefreshVisuals()
    {
        if (wateringCanInstance == null)
            return;

        Transform waterCanTransform = wateringCanInstance.transform;
        waterCanTransform.localRotation = Quaternion.Euler(wateringCanLocalEulerAngles);
        waterCanTransform.localScale = wateringCanLocalScale;
        waterCanTransform.localPosition = GetWateringCanHeldLocalPosition(waterCanTransform);

        EnsureWateringStreams();
        RefreshWateringStreamSettings(waterCanTransform);
        ApplyVisibility();
    }

    private void EnsureWateringStreams()
    {
        if (wateringCanInstance == null)
            return;

        EnsureWateringStreamMaterial();

        int desiredHoleCount = Mathf.Max(1, wateringStreamHoleCount);
        if (wateringStreamRoot != null && wateringStreams.Length == desiredHoleCount)
            return;

        RebuildWateringStreams(desiredHoleCount);
    }

    private void RebuildWateringStreams(int holeCount)
    {
        if (wateringStreamRoot != null)
        {
            if (Application.isPlaying)
                Destroy(wateringStreamRoot.gameObject);
            else
                DestroyImmediate(wateringStreamRoot.gameObject);
        }

        GameObject rootObject = new GameObject("WorkerWaterStreams");
        rootObject.transform.SetParent(wateringCanInstance.transform, false);
        rootObject.transform.localPosition = Vector3.zero;
        rootObject.transform.localRotation = Quaternion.identity;
        wateringStreamRoot = rootObject.transform;

        wateringStreams = new LineRenderer[holeCount];
        for (int i = 0; i < holeCount; i++)
            wateringStreams[i] = CreateWateringStreamRenderer(i);
    }

    private LineRenderer CreateWateringStreamRenderer(int index)
    {
        GameObject streamObject = new GameObject($"WorkerWaterStream_{index}");
        streamObject.transform.SetParent(wateringStreamRoot, false);

        LineRenderer lineRenderer = streamObject.AddComponent<LineRenderer>();
        lineRenderer.useWorldSpace = true;
        lineRenderer.alignment = LineAlignment.View;
        lineRenderer.textureMode = LineTextureMode.Tile;
        lineRenderer.numCapVertices = 4;
        lineRenderer.numCornerVertices = 4;
        lineRenderer.shadowCastingMode = ShadowCastingMode.Off;
        lineRenderer.receiveShadows = false;

        if (wateringStreamMaterialInstance != null)
            lineRenderer.material = wateringStreamMaterialInstance;

        lineRenderer.enabled = false;
        return lineRenderer;
    }

    private void EnsureWateringStreamMaterial()
    {
        if (wateringStreamMaterialInstance != null && sourceWateringMaterial == wateringMaterial)
            return;

        DestroyWateringMaterialInstance();
        sourceWateringMaterial = wateringMaterial;

        if (wateringMaterial != null)
        {
            wateringStreamMaterialInstance = new Material(wateringMaterial);
        }
        else
        {
            Shader fallbackShader = Shader.Find("Sprites/Default");
            if (fallbackShader != null)
                wateringStreamMaterialInstance = new Material(fallbackShader);
        }

        foreach (LineRenderer wateringStream in wateringStreams)
        {
            if (wateringStream != null)
                wateringStream.material = wateringStreamMaterialInstance;
        }
    }

    private void DestroyWateringMaterialInstance()
    {
        if (wateringStreamMaterialInstance == null)
            return;

        if (Application.isPlaying)
            Destroy(wateringStreamMaterialInstance);
        else
            DestroyImmediate(wateringStreamMaterialInstance);

        wateringStreamMaterialInstance = null;
        sourceWateringMaterial = null;
    }

    private void RefreshWateringStreamSettings(Transform waterCanTransform)
    {
        if (wateringStreams.Length == 0)
            return;

        if (wateringStreamMaterialInstance != null)
        {
            SetMaterialColor("_Color", wateringStreamColor);
            SetMaterialColor("_BaseColor", wateringStreamColor);

            if (wateringStreamMaterialInstance.HasProperty("_MainTex"))
            {
                wateringStreamMaterialInstance.mainTextureScale =
                    new Vector2(Mathf.Max(0.01f, wateringStreamTextureTiling), 1f);
                float flowOffset = Application.isPlaying
                    ? -(Time.time * Mathf.Max(0f, wateringStreamFlowSpeed))
                    : 0f;
                wateringStreamMaterialInstance.mainTextureOffset = new Vector2(flowOffset, 0f);
            }
        }

        Vector3 baseStartWorld = GetWateringStreamStartWorldPosition(waterCanTransform);
        Vector3 baseFlowDirection = GetBaseFlowDirection(waterCanTransform);
        Vector3 spreadDirection = GetSpreadDirection(waterCanTransform, baseFlowDirection);
        int pointCount = Mathf.Max(2, wateringStreamSegments);
        float holeSpread = Mathf.Max(0f, wateringStreamHoleSpread);
        float holeArc = Mathf.Max(0f, wateringStreamHoleArc);
        float holeFanSpread = Mathf.Max(0f, wateringStreamHoleFanSpread);
        float streamLength = Mathf.Max(0.05f, wateringStreamLength);
        float streamDrop = Mathf.Max(0f, wateringStreamDrop);
        float swayAmplitude = Mathf.Max(0f, wateringStreamSwayAmplitude);
        float rippleAmplitude = Mathf.Max(0f, wateringStreamRippleAmplitude);
        float rippleFrequency = Mathf.Max(0.01f, wateringStreamRippleFrequency);

        for (int streamIndex = 0; streamIndex < wateringStreams.Length; streamIndex++)
        {
            LineRenderer wateringStream = wateringStreams[streamIndex];
            if (wateringStream == null)
                continue;

            ConfigureRendererAppearance(wateringStream, pointCount);

            float strandOffset = wateringStreams.Length == 1
                ? 0f
                : Mathf.Lerp(-1f, 1f, streamIndex / (wateringStreams.Length - 1f));

            Vector3 strandStartWorld =
                baseStartWorld +
                waterCanTransform.TransformVector(new Vector3(0f, -Mathf.Abs(strandOffset) * holeArc, strandOffset * holeSpread * 0.5f));

            Vector3 strandFlowDirection = (baseFlowDirection + (spreadDirection * strandOffset * holeFanSpread)).normalized;
            Vector3 controlPointA = strandStartWorld + (strandFlowDirection * (streamLength * 0.35f));
            Vector3 controlPointB = strandStartWorld + (strandFlowDirection * (streamLength * 0.78f)) + (Vector3.down * (streamDrop * 0.35f));
            Vector3 endWorld = strandStartWorld + (strandFlowDirection * streamLength) + (Vector3.down * streamDrop);
            Vector3 swayDirection = GetSwayDirection(waterCanTransform, strandFlowDirection);
            Vector3 rippleDirection = GetRippleDirection(swayDirection, strandFlowDirection);

            for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
            {
                float t = pointCount == 1 ? 0f : pointIndex / (pointCount - 1f);
                Vector3 point = GetBezierPoint(strandStartWorld, controlPointA, controlPointB, endWorld, t);

                if (Application.isPlaying && pointIndex > 0)
                {
                    float motionWeight = Mathf.SmoothStep(0f, 1f, t);
                    float phase =
                        (Time.time * Mathf.Max(0f, wateringStreamSwaySpeed)) +
                        (t * rippleFrequency * Mathf.PI * 2f) +
                        (streamIndex * 0.55f);
                    point += swayDirection * (Mathf.Sin(phase) * swayAmplitude * motionWeight);
                    point += rippleDirection * (Mathf.Cos((phase * 1.35f) + 0.7f) * rippleAmplitude * motionWeight);
                }

                wateringStream.SetPosition(pointIndex, point);
            }
        }
    }

    private void ConfigureRendererAppearance(LineRenderer wateringStream, int pointCount)
    {
        wateringStream.positionCount = pointCount;
        wateringStream.startWidth = Mathf.Max(0.001f, wateringStreamWidth);
        wateringStream.endWidth = Mathf.Max(0.001f, wateringStreamEndWidth);
        wateringStream.startColor = wateringStreamColor;
        wateringStream.endColor = new Color(
            wateringStreamColor.r,
            wateringStreamColor.g,
            wateringStreamColor.b,
            wateringStreamColor.a * 0.55f);
    }

    private void SetMaterialColor(string propertyName, Color color)
    {
        if (wateringStreamMaterialInstance != null && wateringStreamMaterialInstance.HasProperty(propertyName))
            wateringStreamMaterialInstance.SetColor(propertyName, color);
    }

    private Vector3 GetBaseFlowDirection(Transform waterCanTransform)
    {
        Vector3 localDirection = wateringStreamLocalDirection.sqrMagnitude > 0.0001f
            ? wateringStreamLocalDirection.normalized
            : Vector3.left;
        return waterCanTransform.TransformDirection(localDirection).normalized;
    }

    private Vector3 GetSpreadDirection(Transform waterCanTransform, Vector3 flowDirection)
    {
        Vector3 spreadDirection = waterCanTransform.TransformDirection(Vector3.forward);

        if (spreadDirection.sqrMagnitude < 0.0001f || Mathf.Abs(Vector3.Dot(spreadDirection.normalized, flowDirection)) > 0.95f)
            spreadDirection = waterCanTransform.TransformDirection(Vector3.up);

        if (spreadDirection.sqrMagnitude < 0.0001f)
            spreadDirection = Vector3.Cross(flowDirection, Vector3.up);

        if (spreadDirection.sqrMagnitude < 0.0001f)
            spreadDirection = waterCanTransform.right;

        return spreadDirection.normalized;
    }

    private Vector3 GetSwayDirection(Transform waterCanTransform, Vector3 flowDirection)
    {
        Vector3 swayDirection = Vector3.Cross(flowDirection, Vector3.up);

        if (swayDirection.sqrMagnitude < 0.0001f)
            swayDirection = Vector3.Cross(flowDirection, waterCanTransform.forward);

        if (swayDirection.sqrMagnitude < 0.0001f)
            swayDirection = waterCanTransform.right;

        return swayDirection.normalized;
    }

    private Vector3 GetRippleDirection(Vector3 swayDirection, Vector3 flowDirection)
    {
        Vector3 rippleDirection = Vector3.Cross(swayDirection, flowDirection);
        if (rippleDirection.sqrMagnitude < 0.0001f)
            rippleDirection = Vector3.up;

        return rippleDirection.normalized;
    }

    private Vector3 GetWateringStreamBaseLocalPosition(Transform waterCanTransform)
    {
        Transform pourPoint = FindChildByName(waterCanTransform, wateringCanPourPointName);
        if (pourPoint != null)
            return pourPoint.localPosition;

        MeshFilter meshFilter = waterCanTransform.GetComponentInChildren<MeshFilter>();
        if (meshFilter != null && meshFilter.sharedMesh != null)
        {
            Bounds bounds = meshFilter.sharedMesh.bounds;
            return new Vector3(
                bounds.min.x + (bounds.size.x * 0.08f),
                bounds.center.y + (bounds.extents.y * 0.12f),
                bounds.center.z);
        }

        return new Vector3(0.2f, 0.1f, 0f);
    }

    private Vector3 GetWateringStreamStartWorldPosition(Transform waterCanTransform)
    {
        Vector3 baseLocalPosition = GetWateringStreamBaseLocalPosition(waterCanTransform);
        Vector3 startWorldPosition = waterCanTransform.TransformPoint(baseLocalPosition);
        return startWorldPosition + waterCanTransform.TransformVector(wateringStreamOffset);
    }

    private Vector3 GetWateringCanHeldLocalPosition(Transform waterCanTransform)
    {
        Transform gripPoint = FindChildByName(waterCanTransform, wateringCanGripPointName);
        if (gripPoint != null)
            return wateringCanLocalPosition - Vector3.Scale(gripPoint.localPosition, wateringCanLocalScale) + wateringCanGripOffset;

        MeshFilter meshFilter = waterCanTransform.GetComponentInChildren<MeshFilter>();
        if (meshFilter == null || meshFilter.sharedMesh == null)
            return wateringCanLocalPosition;

        Bounds bounds = meshFilter.sharedMesh.bounds;
        Vector3 handlePosition = new Vector3(bounds.max.x, bounds.center.y + (bounds.extents.y * 0.2f), bounds.center.z);
        handlePosition.Scale(wateringCanLocalScale);
        return wateringCanLocalPosition - handlePosition + wateringCanGripOffset;
    }

    private void ApplyVisibility()
    {
        if (wateringCanInstance != null)
            wateringCanInstance.SetActive(visualsVisible);

        foreach (LineRenderer wateringStream in wateringStreams)
        {
            if (wateringStream != null)
                wateringStream.enabled = visualsVisible;
        }
    }

    private Transform FindHandBone()
    {
        Transform hand = FindChildByName(transform, primaryRightHandBoneName);
        if (hand != null)
            return hand;

        hand = FindChildByName(transform, secondaryRightHandBoneName);
        if (hand != null)
            return hand;

        return FindChildByName(transform, tertiaryRightHandBoneName);
    }

    private Transform FindChildByName(Transform root, string childName)
    {
        if (root == null || string.IsNullOrWhiteSpace(childName))
            return null;

        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == childName)
                return child;
        }

        return null;
    }

    private Vector3 GetBezierPoint(Vector3 start, Vector3 controlA, Vector3 controlB, Vector3 end, float t)
    {
        float oneMinusT = 1f - t;
        return
            (oneMinusT * oneMinusT * oneMinusT * start) +
            (3f * oneMinusT * oneMinusT * t * controlA) +
            (3f * oneMinusT * t * t * controlB) +
            (t * t * t * end);
    }
}
