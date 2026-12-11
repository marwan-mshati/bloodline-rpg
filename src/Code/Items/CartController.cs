using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class CartController : Rideable
{
    [Header("Movement")]
    [SerializeField] private float pushSpeed = 3f;
    [SerializeField] private float pullSpeed = 1.5f;
    [SerializeField] private float turnSpeed = 90f;
    [SerializeField] private float gravity = -20f;

    [Header("Interaction Points")]
    [SerializeField] private Transform handlePoint;
    [SerializeField] private Transform dismountPoint;

    [Header("Cart Model")]
    [Tooltip("The cart model child. When pushed, it tilts level. When idle, it returns to rest tilt.")]
    [SerializeField] private Transform cartModel;
    [SerializeField] private Vector3 idleModelEuler = new Vector3(10, 0, 0);
    [SerializeField] private Vector3 pushingModelEuler = new Vector3(22, 0, 0);

    private CharacterController _cc;
    private float _verticalVelocity;
    private bool _isBeingPushed;
    private bool _movementPaused;

    // Player references — _rider is always the ROOT player object (with PlayerController),
    // not the mesh child that may have the "Player" tag too.
    private GameObject _rider;
    private Transform _riderPreviousParent;
    private PlayerController _riderController;
    private CharacterController _riderCC;
    private GameManager _gm;

    public bool IsBeingPushed => _isBeingPushed;
    public GameObject Rider => _rider;

    private void Awake()
    {
        _cc = GetComponent<CharacterController>();
        interactable = true;
        controlled = false;
        _cc.enabled = false;
    }

    private void Update()
    {
        if (_isBeingPushed && !_movementPaused)
            HandleMovement();
    }

    public void StartPushing(GameObject player)
    {
        if (_isBeingPushed) return;

        // The trigger may have detected a child of the player (the mesh has the Player tag too).
        // Walk up to the actual player root that owns the PlayerController/CharacterController.
        GameObject playerRoot = ResolvePlayerRoot(player);
        if (playerRoot == null) return;

        _rider = playerRoot;
        _riderController = playerRoot.GetComponent<PlayerController>();
        _riderCC = playerRoot.GetComponent<CharacterController>();
        _gm = GameManager.Instance;

        if (_riderController == null || _gm == null) return;

        _riderPreviousParent = _rider.transform.parent;

        _isBeingPushed = true;
        controlled = true;
        _verticalVelocity = 0f;
        _cc.enabled = true;

        SnapToGround();

        _gm.LockPlayer();
        if (_riderCC != null) _riderCC.enabled = false;

        if (handlePoint != null)
        {
            _rider.transform.SetParent(handlePoint, worldPositionStays: false);
            _rider.transform.localPosition = Vector3.zero;
            _rider.transform.localRotation = Quaternion.identity;
            _gm.MountCamera(handlePoint);
        }

        // Level the cart model while being pushed
        if (cartModel != null)
            cartModel.localEulerAngles = pushingModelEuler;
    }

    public void StopPushing()
    {
        if (!_isBeingPushed) return;

        _isBeingPushed = false;
        controlled = false;
        _movementPaused = false;

        if (_rider != null)
        {
            // Restore player to its original parent (or scene root) — NOT to the cart
            _rider.transform.SetParent(_riderPreviousParent, worldPositionStays: false);

            Vector3 targetPos = dismountPoint != null
                ? dismountPoint.position
                : transform.position - transform.forward * 1.5f;
            _rider.transform.position = targetPos;
            _rider.transform.rotation = Quaternion.identity;

            if (_riderCC != null) _riderCC.enabled = true;
        }

        if (_gm != null)
        {
            _gm.UnlockPlayer();
            _gm.DismountCamera();
        }

        // Return cart model to rest tilt
        if (cartModel != null)
            cartModel.localEulerAngles = idleModelEuler;

        _cc.enabled = false;
        _rider = null;
        _riderPreviousParent = null;
    }

    public void PauseMovement()
    {
        _movementPaused = true;
    }

    public void ResumeMovement()
    {
        _movementPaused = false;
    }

    private void HandleMovement()
    {
        Vector2 moveInput = InputManager.Instance != null
            ? InputManager.Instance.GetPlayerMovement()
            : new Vector2(GameInput.GetAxisRaw(GameInput.Horizontal), GameInput.GetAxisRaw(GameInput.Vertical));

        if (Mathf.Abs(moveInput.x) > 0.1f)
            transform.Rotate(Vector3.up, moveInput.x * turnSpeed * Time.deltaTime);

        float speed = moveInput.y > 0 ? pushSpeed : pullSpeed;

        if (_cc.isGrounded)
            _verticalVelocity = -2f;
        else
            _verticalVelocity += gravity * Time.deltaTime;

        Vector3 move = transform.forward * (moveInput.y * speed) + Vector3.up * _verticalVelocity;
        _cc.Move(move * Time.deltaTime);

        if (_rider != null && handlePoint != null)
        {
            _rider.transform.localPosition = Vector3.zero;
            _rider.transform.localRotation = Quaternion.identity;
        }
    }

    private void SnapToGround()
    {
        if (_cc.enabled)
            _cc.Move(Vector3.down * 0.1f);
    }

    private GameObject ResolvePlayerRoot(GameObject candidate)
    {
        if (candidate == null) return null;

        // Prefer the GameObject that actually owns the PlayerController
        var pc = candidate.GetComponentInParent<PlayerController>();
        if (pc != null) return pc.gameObject;

        // Fall back to walking up to the topmost ancestor that is tagged "Player"
        Transform t = candidate.transform;
        Transform best = t;
        while (t != null)
        {
            if (t.CompareTag("Player")) best = t;
            t = t.parent;
        }
        return best.gameObject;
    }
}
