using UnityEngine;

namespace C__Classes.Activites
{
    [DisallowMultipleComponent]
    public class TreasureChestLidAnimator : MonoBehaviour
    {
        private const string DefaultLidName = "SM_TreasureChest_Lid";

        [Header("References")]
        [SerializeField] private string lidName = DefaultLidName;
        [SerializeField] private Transform lid;
        [SerializeField] private ChestStealInventory chestInventory;

        [Header("Open Pose")]
        [SerializeField] private Vector3 openLocalPosition = new Vector3(0f, 0.309f, -0.273f);
        [SerializeField] private Vector3 openLocalEulerAngles = new Vector3(-80f, 0f, 0f);

        [Header("Timing")]
        [SerializeField, Min(0.01f)] private float openDuration = 0.35f;

        private Vector3 closedLocalPosition;
        private Quaternion closedLocalRotation;
        private Vector3 transitionStartPosition;
        private Quaternion transitionStartRotation;
        private float transitionElapsed;
        private bool targetOpen;
        private bool isTransitioning;
        private bool hasCapturedClosedPose;
        private bool hasAppliedInitialState;
        private bool loggedMissingLid;

        private void Reset()
        {
            ResolveReferences();
        }

        private void Awake()
        {
            ResolveReferences();
            CaptureClosedPose();
        }

        private void Start()
        {
            ApplyState(ShouldBeOpen(), true);
        }

        private void Update()
        {
            if (lid == null)
            {
                ResolveReferences();
                if (lid == null)
                    return;
            }

            if (!hasAppliedInitialState)
            {
                ApplyState(ShouldBeOpen(), true);
                return;
            }

            bool shouldBeOpen = ShouldBeOpen();
            if (shouldBeOpen != targetOpen)
                BeginTransition(shouldBeOpen);

            if (isTransitioning)
                AdvanceTransition();
        }

        [ContextMenu("Snap Closed")]
        private void SnapClosed()
        {
            ApplyState(false, true);
        }

        [ContextMenu("Snap Open")]
        private void SnapOpen()
        {
            ApplyState(true, true);
        }

        private void ResolveReferences()
        {
            if (chestInventory == null)
                chestInventory = GetComponent<ChestStealInventory>();

            if (lid != null)
                return;

            Transform[] children = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                Transform candidate = children[i];
                if (candidate == transform)
                    continue;

                if (candidate.name != lidName)
                    continue;

                lid = candidate;
                loggedMissingLid = false;
                return;
            }

            if (!loggedMissingLid)
            {
                Debug.LogWarning($"[TreasureChestLidAnimator] {name}: could not find lid child '{lidName}'.");
                loggedMissingLid = true;
            }
        }

        private void CaptureClosedPose()
        {
            if (hasCapturedClosedPose || lid == null)
                return;

            closedLocalPosition = lid.localPosition;
            closedLocalRotation = lid.localRotation;
            hasCapturedClosedPose = true;
        }

        private bool ShouldBeOpen()
        {
            return chestInventory != null && chestInventory.IsLooted;
        }

        private void BeginTransition(bool open)
        {
            CaptureClosedPose();
            if (lid == null || !hasCapturedClosedPose)
                return;

            targetOpen = open;
            transitionStartPosition = lid.localPosition;
            transitionStartRotation = lid.localRotation;
            transitionElapsed = 0f;
            isTransitioning = true;
        }

        private void AdvanceTransition()
        {
            transitionElapsed += Time.deltaTime;
            float duration = Mathf.Max(0.01f, openDuration);
            float t = Mathf.Clamp01(transitionElapsed / duration);
            float eased = t * t * (3f - 2f * t);

            Vector3 targetPosition = targetOpen ? openLocalPosition : closedLocalPosition;
            Quaternion targetRotation = targetOpen ? Quaternion.Euler(openLocalEulerAngles) : closedLocalRotation;

            lid.localPosition = Vector3.LerpUnclamped(transitionStartPosition, targetPosition, eased);
            lid.localRotation = Quaternion.SlerpUnclamped(transitionStartRotation, targetRotation, eased);

            if (t >= 1f)
                isTransitioning = false;
        }

        private void ApplyState(bool open, bool instant)
        {
            ResolveReferences();
            CaptureClosedPose();
            if (lid == null || !hasCapturedClosedPose)
                return;

            targetOpen = open;
            hasAppliedInitialState = true;

            if (!instant)
            {
                BeginTransition(open);
                return;
            }

            isTransitioning = false;
            lid.localPosition = open ? openLocalPosition : closedLocalPosition;
            lid.localRotation = open ? Quaternion.Euler(openLocalEulerAngles) : closedLocalRotation;
        }
    }
}
