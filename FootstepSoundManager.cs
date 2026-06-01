using UnityEngine;

/// <summary>
/// Main orchestrator for the footstep sound system.
/// Detects player movement, determines ground surface via raycast,
/// and places spatial sound casters at foot-plant positions.
///
/// Walk ↔ Run blending:
///  - A float blendFactor smoothly lerps between 0 (walk) and 1 (run)
///  - Volume, pitch, and step interval are interpolated via the profile
///  - No abrupt switches — sprint transitions feel natural
///
/// Optimised for zero per-frame allocations:
///  - No coroutines (timer-based delay instead)
///  - No new Vector2/string — manual sqrMagnitude math
///  - Raycast only when a step triggers (not every frame)
///  - Debug logs stripped from builds via #if UNITY_EDITOR
///
/// Attach to the same GameObject as FPSController / CharacterController.
/// </summary>
public class FootstepSoundManager : MonoBehaviour
{
    [Header("Sound Profile")]
    [Tooltip("Default footstep profile used when no GroundSurface component is found on the ground.")]
    public FootstepSoundProfile defaultProfile;

    [Header("Surface Detection")]
    [Tooltip("How far down to raycast for ground detection.")]
    public float raycastDistance = 3f;
    [Tooltip("Physics layers to include in the ground raycast.")]
    public LayerMask groundLayer = ~0;
    [Tooltip("Vertical offset from player pivot for the raycast origin.")]
    public float raycastOriginOffset = 0.1f;

    [Header("Step Settings")]
    [Tooltip("Minimum input magnitude to count as 'moving' (prevents steps when idle).")]
    public float minSpeedThreshold = 0.1f;
    [Tooltip("Short delay (seconds) before the sound plays — simulates the foot reaching the ground.")]
    [Range(0f, 0.15f)]
    public float placementDelay = 0.05f;

    [Header("Sound Caster Pool")]
    [Tooltip("Number of spatial sound casters kept alive. Old ones are recycled.")]
    [Range(2, 8)]
    public int casterPoolSize = 4;

    [Header("Sprint Detection")]
    [Tooltip("Sprint key for keyboard input.")]
    public KeyCode sprintKey = KeyCode.LeftShift;
    [Tooltip("Sprint button for controller input.")]
    public KeyCode sprintButton = KeyCode.JoystickButton8;

    [Header("Walk ↔ Run Blending")]
    [Tooltip("How fast the blend transitions between walk (0) and run (1). Higher = snappier.")]
    public float blendSpeed = 5f;

#if UNITY_EDITOR
    [Header("Debug (Editor Only)")]
    [Tooltip("Enable to print footstep debug info to the Console. Stripped from builds.")]
    public bool debugMode = true;
#endif

    // --- Runtime state ---
    private CharacterController characterController;
    private FootstepSoundCaster[] casterPool;
    private int nextCasterIndex;
    private int stepIndex;
    private float stepTimer;
    private FootstepSoundProfile currentProfile;
    private bool wasMoving;
    private float minSpeedSqr; // Cached squared threshold

    // --- Blend factor (0 = walk, 1 = run) ---
    private float blendFactor;

    // --- Delayed step (replaces coroutine) ---
    private bool delayPending;
    private float delayTimer;
    private AudioClip delayedClip;
    private float delayedPitch;
    private float delayedVolume;
    private Vector3 delayedGroundPos;

    // --- Cached raycast result ---
    private RaycastHit cachedHit;

    void Start()
    {
        characterController = GetComponent<CharacterController>();
        if (characterController == null)
        {
            Debug.LogError("FootstepSoundManager: No CharacterController found on this GameObject!");
            enabled = false;
            return;
        }

        if (defaultProfile == null)
        {
            Debug.LogError("FootstepSoundManager: No default FootstepSoundProfile assigned!");
            enabled = false;
            return;
        }

        currentProfile = defaultProfile;
        minSpeedSqr = minSpeedThreshold * minSpeedThreshold;
        blendFactor = 0f;
        CreateCasterPool();

#if UNITY_EDITOR
        if (debugMode) Debug.Log($"FootstepSoundManager: Initialized with profile '{defaultProfile.surfaceName}', pool size {casterPoolSize}");
#endif
    }

    /// <summary>
    /// Creates the pool of FootstepSoundCaster GameObjects at scene root
    /// (NOT parented to the player, so they stay at their world positions).
    /// </summary>
    private void CreateCasterPool()
    {
        casterPool = new FootstepSoundCaster[casterPoolSize];
        for (int i = 0; i < casterPoolSize; i++)
        {
            GameObject casterObj = new GameObject($"FootstepCaster_{i}");
            DontDestroyOnLoad(casterObj); // Prevent destruction when levels are additively unloaded
            casterObj.AddComponent<AudioSource>();
            casterPool[i] = casterObj.AddComponent<FootstepSoundCaster>();
        }
        nextCasterIndex = 0;
        stepIndex = 0;
    }

    void Update()
    {
        // Process pending delayed step (zero-alloc replacement for coroutine)
        if (delayPending)
        {
            delayTimer -= Time.deltaTime;
            if (delayTimer <= 0f)
            {
                delayPending = false;
                PlayOnCaster(delayedClip, delayedPitch, delayedVolume, delayedGroundPos);
            }
        }

        if (characterController == null) return;

        // Only tick when grounded
        if (!characterController.isGrounded) return;

        // Movement detection via input axes (avoids script execution order issues)
        // Manual sqrMagnitude — no Vector2 allocation
        float inputH = Input.GetAxis("Horizontal");
        float inputV = Input.GetAxis("Vertical");
        float inputSqr = inputH * inputH + inputV * inputV;
        bool isMoving = inputSqr > minSpeedSqr;

        // Determine walk vs run target and smoothly blend
        bool isSprinting = Input.GetKey(sprintKey) || Input.GetKey(sprintButton);
        float blendTarget = (isMoving && isSprinting) ? 1f : 0f;
        blendFactor = Mathf.MoveTowards(blendFactor, blendTarget, blendSpeed * Time.deltaTime);

        // Get blended step interval from the current profile
        float stepInterval = currentProfile.GetBlendedStepInterval(blendFactor);

        // Tick the step timer only while moving
        if (isMoving)
        {
            stepTimer -= Time.deltaTime;

            if (stepTimer <= 0f)
            {
                // Raycast + surface detect only when a step triggers (not every frame)
                DetectGroundSurface();
                TriggerFootstep();

                // Re-read interval in case surface changed
                stepInterval = currentProfile.GetBlendedStepInterval(blendFactor);
                stepTimer = stepInterval;
            }
        }
        else if (wasMoving)
        {
            // Small reset: next step starts at half-interval for a snappy first step
            stepTimer = stepInterval * 0.5f;
        }

        wasMoving = isMoving;
    }

    /// <summary>
    /// Raycasts straight down to find the ground surface and its profile.
    /// Called only when a step triggers — not every frame.
    /// </summary>
    private void DetectGroundSurface()
    {
        Vector3 origin = transform.position;
        origin.y += raycastOriginOffset;

        if (Physics.Raycast(origin, Vector3.down, out cachedHit, raycastDistance, groundLayer))
        {
            GroundSurface surface = cachedHit.collider.GetComponent<GroundSurface>();
            currentProfile = (surface != null && surface.soundProfile != null)
                ? surface.soundProfile
                : defaultProfile;
        }
        else
        {
            currentProfile = defaultProfile;
        }
    }

    /// <summary>
    /// Triggers a single footstep: picks a clip, uses the blendFactor to
    /// interpolate pitch/volume between walk and run, finds the ground
    /// position, and dispatches to the next caster in the pool.
    /// </summary>
    private void TriggerFootstep()
    {
        AudioClip clip = currentProfile.GetRandomClip();

        if (clip == null)
        {
#if UNITY_EDITOR
            if (debugMode) Debug.LogWarning($"FootstepSoundManager: No clip found in profile '{currentProfile.surfaceName}'.");
#endif
            return;
        }

        // Blended pitch and volume (walk ↔ run via blendFactor)
        float pitch  = currentProfile.GetBlendedPitch(stepIndex, blendFactor);
        float volume = currentProfile.GetBlendedVolume(blendFactor);

        // Ground position from the cached raycast hit (already done in DetectGroundSurface)
        Vector3 groundPos = cachedHit.collider != null ? cachedHit.point : transform.position;

#if UNITY_EDITOR
        if (debugMode) Debug.Log($"FootstepSoundManager: STEP #{stepIndex} — clip='{clip.name}', pitch={pitch:F3}, vol={volume:F2}, blend={blendFactor:F2}, surface='{currentProfile.surfaceName}'");
#endif

        // Dispatch to caster (with timer-based delay — zero allocation)
        if (placementDelay > 0.001f)
        {
            delayPending = true;
            delayTimer = placementDelay;
            delayedClip = clip;
            delayedPitch = pitch;
            delayedVolume = volume;
            delayedGroundPos = groundPos;
        }
        else
        {
            PlayOnCaster(clip, pitch, volume, groundPos);
        }

        stepIndex++;
    }

    private void PlayOnCaster(AudioClip clip, float pitch, float volume, Vector3 groundPos)
    {
        // Fade out the previous caster quickly to smooth the transition and prevent muddy overlaps
        int lastCasterIndex = (nextCasterIndex - 1 + casterPoolSize) % casterPoolSize;
        FootstepSoundCaster lastCaster = casterPool[lastCasterIndex];
        if (lastCaster.IsPlaying)
        {
            lastCaster.FadeOut(0.1f);
        }

        FootstepSoundCaster caster = casterPool[nextCasterIndex];

        // Recycle if still playing
        if (caster.IsPlaying)
        {
            caster.StopAndReset();
        }

        caster.Play(clip, pitch, volume, groundPos,
                     currentProfile.spatialBlend,
                     currentProfile.minDistance,
                     currentProfile.maxDistance,
                     currentProfile.spread,
                     currentProfile.dopplerLevel,
                     currentProfile.rolloffMode);

        // Advance the circular index
        nextCasterIndex = (nextCasterIndex + 1) % casterPoolSize;
    }

#if UNITY_EDITOR
    /// <summary>
    /// Debug visualisation for the ground raycast in the Scene view.
    /// Only compiled in editor — zero cost in builds.
    /// </summary>
    void OnDrawGizmosSelected()
    {
        Vector3 origin = transform.position;
        origin.y += raycastOriginOffset;

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(origin, origin + Vector3.down * raycastDistance);
        Gizmos.DrawWireSphere(origin + Vector3.down * raycastDistance, 0.08f);

        if (casterPool != null)
        {
            Gizmos.color = Color.yellow;
            for (int i = 0; i < casterPool.Length; i++)
            {
                if (casterPool[i] != null)
                {
                    Gizmos.DrawWireSphere(casterPool[i].transform.position, 0.12f);
                }
            }
        }
    }
#endif
}
