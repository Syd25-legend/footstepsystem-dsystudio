using UnityEngine;

/// <summary>
/// A pooled spatial audio emitter placed at a foot-plant position on the ground.
/// After playback finishes it remains at that world position, fading naturally via
/// 3D spatial rolloff as the player walks away. The oldest caster is recycled when
/// the pool limit is reached.
///
/// Every audio property is set per play call from the active FootstepSoundProfile,
/// allowing different surfaces to have distinct spatial characteristics.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class FootstepSoundCaster : MonoBehaviour
{
    private AudioSource audioSource;
    private bool isFadingOut;
    private float fadeSpeed;

    /// <summary>
    /// True while the AudioSource is actively playing a clip.
    /// Checked by the manager only at recycle time — not every frame.
    /// </summary>
    public bool IsPlaying => audioSource.isPlaying;

    void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
    }

    void Update()
    {
        if (isFadingOut)
        {
            audioSource.volume -= fadeSpeed * Time.deltaTime;
            if (audioSource.volume <= 0f)
            {
                StopAndReset();
            }
        }
    }

    /// <summary>
    /// Places this caster at the given world position and plays the clip
    /// with full control over every audio property.
    /// </summary>
    public void Play(AudioClip clip, float pitch, float volume, Vector3 worldPosition,
                     float spatialBlend, float minDist, float maxDist,
                     float spread, float dopplerLevel, AudioRolloffMode rolloff)
    {
        if (clip == null) return;

        isFadingOut = false;
        transform.position = worldPosition;

        audioSource.spatialBlend = spatialBlend;
        audioSource.minDistance  = minDist;
        audioSource.maxDistance  = maxDist;
        audioSource.spread      = spread;
        audioSource.dopplerLevel = dopplerLevel;
        audioSource.rolloffMode = rolloff;

        audioSource.clip   = clip;
        audioSource.pitch  = pitch;
        audioSource.volume = volume;
        audioSource.Play();
    }

    /// <summary>
    /// Stops playback immediately (used when recycling the caster for a new step).
    /// </summary>
    public void StopAndReset()
    {
        isFadingOut = false;
        audioSource.Stop();
    }

    /// <summary>
    /// Fades out the playback smoothly over the specified duration.
    /// </summary>
    public void FadeOut(float fadeTime)
    {
        if (IsPlaying && !isFadingOut && audioSource.volume > 0f)
        {
            isFadingOut = true;
            fadeSpeed = audioSource.volume / fadeTime;
        }
    }
}
