using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using C__Classes.PlayerAttributes;

[RequireComponent(typeof(AudioSource))]
[RequireComponent(typeof(NPCController))]
public class WitnessNPCVoice : MonoBehaviour
{
    [System.Serializable]
    public class WitnessVoiceClipEntry
    {
        public AudioClip clip;
        [TextArea(2, 3)] public string caption;
    }

    [Header("Caught Stealing Phrases")]
    public List<string> caughtPhrases = new List<string>
    {
        "Thief! Someone stop them!",
        "I saw that! Guards!",
        "Hey! Put that back!",
        "Stop right there, thief!",
        "Someone call the guards!"
    };

    [Header("Recorded Witness Clips")]
    [SerializeField] private bool preferRecordedWitnessClips = true;
    [SerializeField] private bool fallbackToTtsIfNoClip = true;
    [SerializeField] private List<WitnessVoiceClipEntry> witnessVoiceClips = new List<WitnessVoiceClipEntry>();

    [Header("TTS Fallback Voice Profile")]
    public string voiceModelName = "en_us-bryce-medium.onnx";
    public float vocalVariety = 0.8f;
    public float speakingSpeed = 1.1f;
    public float pitchVariety = 0.8f;

    [Header("Accuse Timing")]
    [SerializeField] private float preAccuseDelay = 0f;
    [SerializeField] private float postSpeechHold = 0.2f;
    [SerializeField] private float returnToOriginalRotationDelay = 10f;
    [SerializeField] private float returnToOriginalRotationDuration = 1.2f;
    [SerializeField] private float minimumAccuseDuration = 1.25f;
    private const float AccuseLeadInBeforeSpeech = 0.15f;
    private const float ResumeConversationAfterAccuseDelay = 4.2f;

    private AudioSource _audioSource;
    private NPCTerminalVoice _ttsManager;
    private ConvoManager _convoManager;
    private NPCController _npcController;

    private bool _isInterrupting = false;
    private int _lastClipIndex = -1;

    private void Awake()
    {
        _audioSource = GetComponent<AudioSource>();
        ConfigureVoiceSource();

        _npcController = GetComponent<NPCController>();
        if (_npcController == null)
            _npcController = GetComponentInParent<NPCController>();
        if (_npcController == null)
            _npcController = GetComponentInChildren<NPCController>();
    }

    private void Start()
    {
        _ttsManager = NPCTerminalVoice.Instance;

        _convoManager = GetComponentInParent<ConvoManager>();
    }

    private void ConfigureVoiceSource()
    {
        if (_audioSource == null)
            return;

        _audioSource.playOnAwake = false;
        _audioSource.loop = false;
        _audioSource.dopplerLevel = 0f;
        if (_audioSource.spatialBlend < 1f)
            _audioSource.spatialBlend = 1f;
    }

    public void SpeakCaughtPhrase(Transform playerTransform = null)
    {
        if (_isInterrupting) return;

        if (!TryBuildWitnessLine(out string phrase, out AudioClip recordedClip))
            return;

        StartCoroutine(InterruptAndSpeak(phrase, recordedClip, playerTransform));
    }

    public void ForceStop()
    {
        StopAllCoroutines();

        if (_audioSource != null && _audioSource.isPlaying)
            _audioSource.Stop();

        if (_npcController != null)
            _npcController.ForceStopSpeech();

        _isInterrupting = false;
    }

    private bool TryBuildWitnessLine(out string phrase, out AudioClip recordedClip)
    {
        phrase = string.Empty;
        recordedClip = null;

        if (preferRecordedWitnessClips)
        {
            if (TryPickRecordedWitnessClip(out WitnessVoiceClipEntry clipEntry, out int clipIndex))
            {
                recordedClip = clipEntry.clip;
                _lastClipIndex = clipIndex;
                phrase = GetWitnessCaption(clipEntry);
                return true;
            }

            if (!fallbackToTtsIfNoClip)
                return false;
        }

        if (caughtPhrases == null || caughtPhrases.Count == 0)
            return recordedClip != null;

        phrase = caughtPhrases[Random.Range(0, caughtPhrases.Count)];
        return !string.IsNullOrWhiteSpace(phrase);
    }

    private bool TryPickRecordedWitnessClip(out WitnessVoiceClipEntry selectedEntry, out int selectedIndex)
    {
        selectedEntry = null;
        selectedIndex = -1;

        if (witnessVoiceClips == null || witnessVoiceClips.Count == 0)
            return false;

        int validCount = 0;
        int validNonRepeatCount = 0;

        for (int i = 0; i < witnessVoiceClips.Count; i++)
        {
            WitnessVoiceClipEntry entry = witnessVoiceClips[i];
            if (entry == null || entry.clip == null)
                continue;

            validCount++;
            if (selectedEntry == null)
            {
                selectedEntry = entry;
                selectedIndex = i;
            }

            if (i != _lastClipIndex)
                validNonRepeatCount++;
        }

        if (validCount == 0)
            return false;

        if (validCount == 1 || validNonRepeatCount == 0)
            return true;

        int pick = Random.Range(0, validNonRepeatCount);
        for (int i = 0; i < witnessVoiceClips.Count; i++)
        {
            WitnessVoiceClipEntry entry = witnessVoiceClips[i];
            if (entry == null || entry.clip == null || i == _lastClipIndex)
                continue;

            if (pick == 0)
            {
                selectedEntry = entry;
                selectedIndex = i;
                return true;
            }

            pick--;
        }

        return selectedEntry != null;
    }

    private string GetWitnessCaption(WitnessVoiceClipEntry clipEntry)
    {
        if (clipEntry == null)
            return string.Empty;

        if (!string.IsNullOrWhiteSpace(clipEntry.caption))
            return clipEntry.caption;

        if (clipEntry.clip == null || string.IsNullOrWhiteSpace(clipEntry.clip.name))
            return string.Empty;

        string clipName = clipEntry.clip.name.Trim();
        int firstSpace = clipName.IndexOf(' ');
        string caption = firstSpace >= 0 && firstSpace < clipName.Length - 1
            ? clipName.Substring(firstSpace + 1).Trim()
            : clipName;

        // Remove imported variant suffixes such as " ... 1" or " ... 2".
        return System.Text.RegularExpressions.Regex.Replace(caption, @"\s+\d+$", string.Empty);
    }

    private IEnumerator InterruptAndSpeak(string phrase, AudioClip recordedClip, Transform playerTarget = null)
    {
        _isInterrupting = true;

        try
        {
            // Re-acquire in case it spawned later
            if (_ttsManager == null)
                _ttsManager = NPCTerminalVoice.Instance;

            // 1) Stop conversation if active
            bool wasConversationActive = false;
            if (_convoManager != null && _convoManager.isConversationActive)
            {
                wasConversationActive = true;
                _convoManager.StopCurrentConversation();
            }

            // 2) Stop TTS/audio if any
            if (_ttsManager != null)
                _ttsManager.ForceStop();
            if (_audioSource != null && _audioSource.isPlaying)
                _audioSource.Stop();

            if (preAccuseDelay > 0f)
                yield return new WaitForSeconds(preAccuseDelay);

            float estimatedDuration = EstimateSpeechDuration(phrase, recordedClip);
            float accuseDuration = estimatedDuration;
            float accuseStartTime = Time.time;
            bool shouldReturnToOriginalRotation = true;
            float returnDelay = Mathf.Max(0f, returnToOriginalRotationDelay);
            float returnDuration = Mathf.Max(0.01f, returnToOriginalRotationDuration);
            bool usedAccuse = false;

            // 3) Animation + bubble
            if (_npcController != null)
            {
                if (playerTarget != null)
                {
                    usedAccuse = _npcController.PlayAccuse(
                        playerTarget,
                        accuseDuration,
                        phrase,
                        "angry",
                        shouldReturnToOriginalRotation,
                        returnDelay,
                        returnDuration
                    );

                    if (!usedAccuse)
                        _npcController.PlayTalking(phrase, estimatedDuration, "angry");
                }
                else
                    _npcController.PlayTalking(phrase, estimatedDuration, "angry");
            }

            // Give animation a short head start before speech begins.
            if (AccuseLeadInBeforeSpeech > 0f)
                yield return new WaitForSeconds(AccuseLeadInBeforeSpeech);

            // 4) Speak with 3D audio
            if (recordedClip != null && _audioSource != null)
            {
                _audioSource.pitch = 1f;
                _audioSource.loop = false;
                _audioSource.clip = recordedClip;
                _audioSource.Play();

                yield return new WaitWhile(() => _audioSource != null && _audioSource.isPlaying);
            }
            else if (!string.IsNullOrWhiteSpace(phrase) && fallbackToTtsIfNoClip && _ttsManager != null)
            {
                npcVoice profile = new npcVoice
                {
                    name = voiceModelName,
                    vocalVariety = vocalVariety,
                    speakingSpeed = speakingSpeed,
                    pitchVariety = pitchVariety
                };

                yield return StartCoroutine(_ttsManager.Speak(phrase, profile, _audioSource));
            }
            else
            {
                yield return new WaitForSeconds(estimatedDuration);
            }

            if (postSpeechHold > 0f)
                yield return new WaitForSeconds(postSpeechHold);

            // 5) Return to idle
            if (!usedAccuse && _npcController != null)
                _npcController.PlayIdle("normal");

            // 6) Resume conversation
            if (wasConversationActive && _convoManager != null)
            {
                float resumeDelay = 1f;
                if (usedAccuse)
                {
                    float fullAccuseTime = accuseDuration;
                    if (shouldReturnToOriginalRotation)
                        fullAccuseTime += returnDelay + returnDuration;

                    float elapsedSinceAccuse = Time.time - accuseStartTime;
                    float remainingAccuseTime = Mathf.Max(0f, fullAccuseTime - elapsedSinceAccuse);
                    resumeDelay = Mathf.Max(ResumeConversationAfterAccuseDelay, remainingAccuseTime);
                }

                if (resumeDelay > 0f)
                    yield return new WaitForSeconds(resumeDelay);
                _convoManager.StartConversation();
            }
        }
        finally
        {
            _isInterrupting = false;
        }
    }

    private float EstimateSpeechDuration(string phrase, AudioClip recordedClip)
    {
        if (recordedClip != null)
            return Mathf.Max(minimumAccuseDuration, recordedClip.length);

        int phraseLength = string.IsNullOrWhiteSpace(phrase) ? 0 : phrase.Length;
        return Mathf.Max(minimumAccuseDuration, phraseLength * 0.08f);
    }
}
