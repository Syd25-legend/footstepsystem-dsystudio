using UnityEngine;

/// <summary>
/// ScriptableObject that holds audio data for one ground surface type.
/// Create via Assets → Create → Audio → Footstep Sound Profile.
///
/// Walk and run share a single clip pool (footstepClips) but each has
/// fully independent volume, pitch, foot-offset, and step-interval
/// controls. The manager blends smoothly between them at runtime.
///
/// Per-profile spatial audio overrides let different surfaces have
/// distinct distance / spread / rolloff characteristics.
///
/// Clips are pre-filtered on load (OnEnable) to strip null entries,
/// so runtime lookups are a single Random.Range with zero null-checks.
/// </summary>
[CreateAssetMenu(fileName = "New Footstep Profile", menuName = "Audio/Footstep Sound Profile")]
public class FootstepSoundProfile : ScriptableObject
{
    [Tooltip("Human-readable label for this surface (e.g. Concrete, Wood, Grass).")]
    public string surfaceName = "Default";

    // ── Clip Pool ────────────────────────────────────────────────────

    [Header("Footstep Clips (shared by Walk & Run)")]
    [Tooltip("Pool of footstep clips. A random clip is picked each step for both walk and run.")]
    public AudioClip[] footstepClips;

    // ── Walk Controls ────────────────────────────────────────────────

    [Header("Walk — Volume & Pitch")]
    [Tooltip("Random volume range per walk step (x = min, y = max).")]
    public Vector2 walkVolumeRange = new Vector2(0.6f, 0.8f);

    [Tooltip("Random pitch range per walk step (x = min, y = max).")]
    public Vector2 walkPitchRange = new Vector2(0.9f, 1.1f);

    [Tooltip("Subtle pitch offset applied per foot (L/R alternation) while walking.")]
    public float walkFootPitchOffset = 0.015f;

    [Header("Walk — Timing")]
    [Tooltip("Seconds between footsteps when walking.")]
    public float walkStepInterval = 0.5f;

    // ── Run Controls ─────────────────────────────────────────────────

    [Header("Run — Volume & Pitch")]
    [Tooltip("Random volume range per run step (x = min, y = max).")]
    public Vector2 runVolumeRange = new Vector2(0.8f, 1.0f);

    [Tooltip("Random pitch range per run step (x = min, y = max).")]
    public Vector2 runPitchRange = new Vector2(0.85f, 1.15f);

    [Tooltip("Subtle pitch offset applied per foot (L/R alternation) while running.")]
    public float runFootPitchOffset = 0.02f;

    [Header("Run — Timing")]
    [Tooltip("Seconds between footsteps when running.")]
    public float runStepInterval = 0.32f;

    // ── Spatial Audio Overrides (per-profile) ────────────────────────

    [Header("Spatial Audio")]
    [Tooltip("0 = fully 2D, 1 = fully 3D. Controls directionality of the sound.")]
    [Range(0f, 1f)]
    public float spatialBlend = 0.75f;

    [Tooltip("Within this radius the volume stays flat (no rolloff). " +
             "Set above head-to-foot distance (~1.8 m) so the listener never leaves the flat zone.")]
    public float minDistance = 2.5f;

    [Tooltip("Beyond this distance the step is inaudible. Determines how far the sound travels.")]
    public float maxDistance = 20f;

    [Tooltip("Stereo spread in degrees. Wider = step fills 'below' rather than pinpointing a direction.")]
    [Range(0f, 360f)]
    public float spread = 120f;

    [Tooltip("Doppler effect intensity. 0 = none, 1 = full. Usually 0 for footsteps.")]
    [Range(0f, 5f)]
    public float dopplerLevel = 0f;

    [Tooltip("How the volume decreases with distance.")]
    public AudioRolloffMode rolloffMode = AudioRolloffMode.Logarithmic;

    // ── Pre-filtered cache ───────────────────────────────────────────

    private AudioClip[] validClips;

    void OnEnable()
    {
        RebuildValidClips();
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        RebuildValidClips();
    }
#endif

    /// <summary>
    /// Strips null entries from the clip array into a cached array.
    /// Called once on load and in-editor on change — never at runtime.
    /// </summary>
    private void RebuildValidClips()
    {
        validClips = FilterNulls(footstepClips);
    }

    private static AudioClip[] FilterNulls(AudioClip[] source)
    {
        if (source == null || source.Length == 0) return System.Array.Empty<AudioClip>();

        int count = 0;
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] != null) count++;
        }
        if (count == source.Length) return source; // No nulls — reuse original array
        if (count == 0) return System.Array.Empty<AudioClip>();

        AudioClip[] result = new AudioClip[count];
        int idx = 0;
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] != null) result[idx++] = source[i];
        }
        return result;
    }

    // ── Public API ───────────────────────────────────────────────────

    /// <summary>
    /// Returns true if this profile has any valid footstep clips assigned.
    /// </summary>
    public bool HasClips => validClips != null && validClips.Length > 0;

    /// <summary>
    /// Returns a random footstep clip. Zero allocation, zero null-checks at runtime.
    /// </summary>
    public AudioClip GetRandomClip()
    {
        if (validClips.Length == 0) return null;
        return validClips[Random.Range(0, validClips.Length)];
    }

    /// <summary>
    /// Returns a randomised pitch for a step, blended between walk and run ranges.
    /// blendFactor: 0 = walk, 1 = run.
    /// stepIndex: used for L/R foot alternation.
    /// </summary>
    public float GetBlendedPitch(int stepIndex, float blendFactor)
    {
        float walkPitch = Random.Range(walkPitchRange.x, walkPitchRange.y);
        float runPitch  = Random.Range(runPitchRange.x, runPitchRange.y);
        float basePitch = Mathf.Lerp(walkPitch, runPitch, blendFactor);

        float walkOffset = walkFootPitchOffset;
        float runOffset  = runFootPitchOffset;
        float footOffset = Mathf.Lerp(walkOffset, runOffset, blendFactor);
        footOffset = (stepIndex & 1) == 0 ? -footOffset : footOffset;

        return basePitch + footOffset;
    }

    /// <summary>
    /// Returns a randomised volume for a step, blended between walk and run ranges.
    /// blendFactor: 0 = walk, 1 = run.
    /// </summary>
    public float GetBlendedVolume(float blendFactor)
    {
        float walkVol = Random.Range(walkVolumeRange.x, walkVolumeRange.y);
        float runVol  = Random.Range(runVolumeRange.x, runVolumeRange.y);
        return Mathf.Lerp(walkVol, runVol, blendFactor);
    }

    /// <summary>
    /// Returns the step interval blended between walk and run.
    /// blendFactor: 0 = walk, 1 = run.
    /// </summary>
    public float GetBlendedStepInterval(float blendFactor)
    {
        return Mathf.Lerp(walkStepInterval, runStepInterval, blendFactor);
    }
}
