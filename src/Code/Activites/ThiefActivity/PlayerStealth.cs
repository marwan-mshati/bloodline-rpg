using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;
using C__Classes.Activites;

public class PlayerStealthMode : MonoBehaviour
{
    public bool activeTutorial = false;

    public static PlayerStealthMode Instance { get; private set; }

    [Header("Stealth Settings")]
    [SerializeField] private float stealthDuration = 8f;

    [Header("Movement Changes")]
    [SerializeField] private float stealthSpeedMultiplier = 0.5f;

    [Header("Post-Processing")]
    [Tooltip("Legacy URP/Core Volume kept as a fallback.")]
    [SerializeField] private Volume stealthVolume;
    [Tooltip("Built-in post-processing volume used by the current scene setup.")]
    [SerializeField] private PostProcessVolume stealthPostProcessVolume;

    [Header("GUI Settings")]
    [SerializeField] private float messageDuration = 2f;
    [SerializeField] private int messageFontSize = 24;
    [SerializeField] private Color messageColor = Color.cyan;

    public bool ExitedManually { get; private set; }

    private PlayerController playerController;
    private PlayerStats playerStats;
    private float normalSpeed;

    public bool IsStealthActive => _isActive;

    private bool _isActive;
    private float _stealthEnd;
    private string currentMessage = "";
    private float messageEndTime;
    private bool showMessage;

    private void Awake()
    {
        if (Instance == null || Instance == this)
            Instance = this;
    }

    private void Start()
    {
        playerController = GetComponent<PlayerController>();
        if (playerController == null)
            playerController = GetComponentInChildren<PlayerController>();

        playerStats = GetComponent<PlayerStats>();
        if (playerStats == null)
            playerStats = GetComponentInChildren<PlayerStats>();

        if (playerController != null)
            normalSpeed = playerController.playerSpeed;

        ResolveStealthVolumes();
        SetStealthWeight(0f);
    }

    private void Update()
    {
        if (GameInput.GetButtonDown(GameInput.Stealth))
        {
            if (_isActive && !activeTutorial)
            {
                ExitedManually = true;
                ExitStealth("manual toggle");
            }
            else TryEnterStealth();
        }

        if (_isActive && Time.time >= _stealthEnd)
        {
            ExitedManually = false;
            ExitStealth("duration ended");
        }
    }

    public bool TryEnterStealth()
    {
        ExitedManually = false;

        if (_isActive)
        {
            Debug.Log("[Stealth] Already active.");
            return false;
        }

        if (PoliceSpawnManager.Instance != null && PoliceSpawnManager.Instance.IsChaseActive)
        {
            ShowMessage("Cannot enter stealth while police are chasing you", Color.red);
            Debug.Log("[Stealth] Blocked because police chase is active.");
            return false;
        }

        if (CaughtRespawnUIController.Instance != null && CaughtRespawnUIController.Instance.IsCaughtScreenActive)
        {
            ShowMessage("Cannot enter stealth while caught screen is active", Color.red);
            Debug.Log("[Stealth] Blocked because caught respawn screen is active.");
            return false;
        }

        if (playerStats != null && playerStats.currentHealth <= 0f)
        {
            ShowMessage("Cannot enter stealth while waiting to respawn", Color.red);
            Debug.Log("[Stealth] Blocked because player is in respawn state.");
            return false;
        }

        _isActive = true;
        _stealthEnd = Time.time + stealthDuration;

        ApplyStealthEffects();
        ShowMessage("Stealth Entered", Color.green);
        Debug.Log($"[Stealth] Entered. Duration: {stealthDuration:F1}s");
        return true;
    }

    public void ExitStealth(string reason)
    {
        if (!_isActive) return;

        _isActive = false;

        RemoveStealthEffects();
        ShowMessage("Stealth Exited", Color.yellow);
        Debug.Log($"[Stealth] Exited ({reason}).");
    }

    private void ApplyStealthEffects()
    {
        ResolveStealthVolumes();

        if (playerController != null)
        {
            playerController.playerSpeed = normalSpeed * stealthSpeedMultiplier;
            playerController.SetCrouch(true);
        }

        SetStealthWeight(1f);
    }

    private void RemoveStealthEffects()
    {
        ResolveStealthVolumes();

        if (playerController != null)
        {
            playerController.playerSpeed = normalSpeed;
            playerController.SetCrouch(false);
        }

        SetStealthWeight(0f);
    }

    private void ResolveStealthVolumes()
    {
        if (stealthPostProcessVolume == null)
        {
            foreach (var volume in FindObjectsOfType<PostProcessVolume>(true))
            {
                if (volume != null && volume.gameObject.name == "StealthPostProcessing")
                {
                    stealthPostProcessVolume = volume;
                    break;
                }
            }
        }

        if (stealthVolume == null)
        {
            foreach (var volume in FindObjectsOfType<Volume>(true))
            {
                if (volume != null && volume.gameObject.name == "StealthPostProcessing")
                {
                    stealthVolume = volume;
                    break;
                }
            }
        }
    }

    private void SetStealthWeight(float weight)
    {
        if (stealthPostProcessVolume != null)
            stealthPostProcessVolume.weight = weight;

        if (stealthVolume != null)
            stealthVolume.weight = weight;
    }

    private void ShowMessage(string message, Color color)
    {
        currentMessage = message;
        messageColor = color;
        messageEndTime = Time.time + messageDuration;
        showMessage = true;
    }

    private void OnGUI()
    {
        if (!showMessage) return;

        if (Time.time >= messageEndTime)
        {
            showMessage = false;
            return;
        }

        float timeRemaining = messageEndTime - Time.time;
        float alpha = Mathf.Clamp01(timeRemaining / 0.5f);

        GUIStyle style = new GUIStyle(GUI.skin.label)
        {
            fontSize = messageFontSize,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };

        Color colorWithAlpha = messageColor;
        colorWithAlpha.a = alpha;
        style.normal.textColor = colorWithAlpha;

        GUI.Label(new Rect(0, 100, Screen.width, 50), currentMessage, style);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public float GetRemainingStealthTime()
    {
        if (!_isActive) return 0f;
        return Mathf.Max(0f, _stealthEnd - Time.time);
    }
}
