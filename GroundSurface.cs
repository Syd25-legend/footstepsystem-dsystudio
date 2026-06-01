using UnityEngine;

/// <summary>
/// Attach to any ground collider to assign it a specific footstep sound profile.
/// The FootstepSoundManager raycasts down and looks for this component on the
/// hit collider to determine which surface clips to use.
/// If no GroundSurface is found, the manager falls back to its default profile.
/// </summary>
public class GroundSurface : MonoBehaviour
{
    [Tooltip("The footstep sound profile for this surface (e.g. Concrete, Wood, Grass).")]
    public FootstepSoundProfile soundProfile;
}
