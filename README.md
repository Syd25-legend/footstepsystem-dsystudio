# Footstep Sound System

A high-performance, **zero-allocation**, and highly customizable dynamic footstep audio system developed for **Antim-Yatra**. 

In the pitch-black environment of **Antim-Yatra** (where there is **absolutely no environmental light** and the player must rely solely on a **handheld torch**), spatial audio becomes the primary feedback channel for spatial orientation, player speed, and environmental awareness. This system is engineered to provide premium, immersive audio propagation while maintaining strict performance thresholds suitable for high-fidelity PC gaming in India and global markets.

---

## Core Features

*   **Zero-Allocation Runtime Loop**: Replaces garbage-collection-heavy Unity patterns (like Coroutines, string manipulation, or frequent `Vector2`/`Vector3` instantiations) with optimized timer variables and square-magnitude calculations.
*   **Dynamic Walk ↔ Sprint Blending**: Uses a mathematical `blendFactor` to interpolate volume, pitch, and stepping interval values dynamically on speed transition rather than abruptly switching audio clips.
*   **Decoupled Spatial Emitter Pooling**: Uses an independent, non-parented audio emitter pool (`FootstepSoundCaster`). Emitters are left at foot-plant coordinates to naturally fade out via 3D spatial rolloff as the player moves away.
*   **Raycast-on-Trigger Ground Detection**: Downward raycasting runs **only** when a step is physically triggered rather than on every frame update, minimizing CPU overhead.
*   **ScriptableObject-Driven Profiles**: Surface behaviors, clip lists, and 3D spatial curves are configured via modular `FootstepSoundProfile` assets.
*   **Flexible Trigger Overrides**: Incorporates trigger-based overrides for areas where downward raycasting is insufficient (e.g., transition thresholds, low-lying water, or overhead mesh walks).

---

## Architecture & Script Breakdown

The system is comprised of **five C# components**, each with dedicated responsibilities:

| Component | Class Type | Description |
| :--- | :--- | :--- |
| **[FootstepSoundManager.cs](file:///c:/My%20Games/Antim-Yatra/Assets/scripts/FootstepSoundSystem/FootstepSoundManager.cs)** | `MonoBehaviour` | Main controller. Detects locomotion velocity, handles timing intervals, triggers raycasts, manages the emitter pool, and blends states. |
| **[FootstepSoundProfile.cs](file:///c:/My%20Games/Antim-Yatra/Assets/scripts/FootstepSoundSystem/FootstepSoundProfile.cs)** | `ScriptableObject` | Configures audio clips, walk/run variables (volume, pitch, timing, foot offsets), and per-surface 3D spatial properties. |
| **[FootstepSoundCaster.cs](file:///c:/My%20Games/Antim-Yatra/Assets/scripts/FootstepSoundSystem/FootstepSoundCaster.cs)** | `MonoBehaviour` | A pooled spatial audio emitter. Operates at absolute world coordinates, managing spatial rolloff, pitch/volume overrides, and clean fade-outs. |
| **[GroundSurface.cs](file:///c:/My%20Games/Antim-Yatra/Assets/scripts/FootstepSoundSystem/GroundSurface.cs)** | `MonoBehaviour` | Utility component attached to ground colliders to map them directly to a specific `FootstepSoundProfile`. |
| **[FootstepZoneTrigger.cs](file:///c:/My%20Games/Antim-Yatra/Assets/scripts/FootstepSoundSystem/FootstepZoneTrigger.cs)** | `MonoBehaviour` | Trigger volume component that overrides the default profile when the player enters a specific physical boundary. |

---

## Component Configuration & APIs

### 1. FootstepSoundManager
Manages character tracking and emitter coordination. Attach this directly to the player GameObject containing the `CharacterController` or `FPSController`.

#### Key Fields & Settings:
*   **`defaultProfile`** (`FootstepSoundProfile`): Fallback audio profile applied when the ground collider lacks a `GroundSurface` component.
*   **`raycastDistance`** (`float`): Vertical distance to raycast downward for surface registration. Default is `3.0f`.
*   **`groundLayer`** (`LayerMask`): Physics layers representing walking surfaces.
*   **`minSpeedThreshold`** (`float`): Speed cutoff below which step cycles are halted.
*   **`placementDelay`** (`float`): Small delay (typically `0.05s`) before emitting sound to match the physical moment of foot-plant.
*   **`casterPoolSize`** (`int`): Maximum circular pool limit for spatial audio sources. Default is `4` (adjustable from `2` to `8`).
*   **`blendSpeed`** (`float`): Snappiness of walk ↔ run interpolation. Default is `5.0f`.

---

### 2. FootstepSoundProfile
A modular configuration asset. Create profiles by navigating to `Assets → Create → Audio → Footstep Sound Profile` in the Unity Editor.

#### Configuration Options:
*   **Shared Pool**: Both walking and sprinting share a central pool of `AudioClip[]` array entries to reduce memory overhead. Null references are filtered out automatically at load/editor edit (`OnValidate`) into a private cached array (`validClips`).
*   **Walk & Run Ranges**: Set independent `Vector2` limits for random volume and pitch distributions.
*   **Foot-Pitch Offset**: Simulates left/right foot alternation by introducing a tiny pitch offset:
    $$\text{pitch}_{\text{left}} = \text{basePitch} - \text{offset}$$
    $$\text{pitch}_{\text{right}} = \text{basePitch} + \text{offset}$$
*   **Spatial Audio Overrides**: Controls spatial directionality (`spatialBlend`), minimum/maximum audibility distances, stereo `spread` (default `120` degrees), and the attenuation curves (`AudioRolloffMode`).

---

### 3. FootstepSoundCaster
Controls individual spatial playback. GameObjects are generated dynamically at startup, registered to the system's circular pool, marked as `DontDestroyOnLoad` to prevent accidental cleanup during scene changes, and kept at the absolute root level.

#### Key APIs:
*   **`Play(...)`**: Sets positions, mixes sound profile parameters, and triggers the `AudioSource`.
*   **`FadeOut(float fadeTime)`**: Linearly decreases volume to prevent harsh clicks when an emitter is aggressively recycled or when steps overlap closely.
*   **`StopAndReset()`**: Instantly interrupts audio, resetting the emitter state.

---

### 4. GroundSurface
An ultra-lightweight tag component placed on environmental meshes, terrains, or structural assets.

```csharp
public class GroundSurface : MonoBehaviour
{
    public FootstepSoundProfile soundProfile;
}
```

---

### 5. FootstepZoneTrigger
Used to temporarily shift ambient step layers inside special trigger volumes.

*   When the player triggers `OnTriggerEnter`, the manager caches the previous default profile and overrides it with `zoneProfile`.
*   Upon `OnTriggerExit`, the system gracefully restores the previous profile.

---

## Technical Details: Blending Mathematics

Locomotion changes are updated smoothly through a linear interpolation sequence:

```csharp
// Smoothly interpolate walk/run states
float blendTarget = (isMoving && isSprinting) ? 1f : 0f;
blendFactor = Mathf.MoveTowards(blendFactor, blendTarget, blendSpeed * Time.deltaTime);

// Interpolate stepping interval
float stepInterval = currentProfile.GetBlendedStepInterval(blendFactor);
```

#### Calculated Output Parameters:
1.  **Audible Volume**:
    $$\text{Volume} = \text{Lerp}(\text{WalkVolume}, \text{RunVolume}, \text{blendFactor})$$
2.  **Playback Pitch**:
    $$\text{Pitch} = \text{Lerp}(\text{WalkPitch}, \text{RunPitch}, \text{blendFactor}) \pm \text{FootOffset}$$
3.  **Step Cadence**:
    $$\text{Cadence} = \text{Lerp}(\text{WalkInterval}, \text{RunInterval}, \text{blendFactor})$$

This produces an incredibly responsive transitions, removing standard snapping artifacts when moving from a creep to a sprint.

---

## Debugging

*   **Gizmo Renderer**: While selected in the editor, the `FootstepSoundManager` draws a cyan vector indicating the ground raycast line and displays yellow spheres highlighting the current world coordinates of all cached emitters.
*   **Debug Console logs**: Set `debugMode` to true to log detailed statistics on steps, including surface materials, pitches, volumes, and active blend factors. These logs are automatically omitted in release builds via compiler preprocessors to optimize performance.
