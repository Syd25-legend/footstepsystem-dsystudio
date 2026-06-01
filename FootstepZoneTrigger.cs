using UnityEngine;

/// <summary>
/// Changes the FootstepSoundManager's default profile when the player enters this trigger zone.
/// Useful for ambient areas where raycasting might not perfectly capture the environment 
/// (e.g., passing through a doorway into a metallic hallway).
/// </summary>
[RequireComponent(typeof(Collider))]
public class FootstepZoneTrigger : MonoBehaviour
{
    [Tooltip("The footstep profile to apply when stepping into this zone.")]
    public FootstepSoundProfile zoneProfile;

    [Tooltip("The tag of the player object.")]
    public string playerTag = "Player";

    private FootstepSoundManager footstepManager;
    private FootstepSoundProfile previousProfile;
    private bool playerInside = false;

    private void Awake()
    {
        Collider col = GetComponent<Collider>();
        col.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag(playerTag) && !playerInside)
        {
            if (footstepManager == null)
            {
                footstepManager = other.GetComponentInChildren<FootstepSoundManager>();
            }

            if (footstepManager != null && zoneProfile != null)
            {
                playerInside = true;
                // Store the current default profile to revert back to it later
                previousProfile = footstepManager.defaultProfile;
                // Override the default profile
                footstepManager.defaultProfile = zoneProfile;
                Debug.Log($"Entered Footstep Zone: Switched profile to {zoneProfile.surfaceName}");
            }
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag(playerTag) && playerInside)
        {
            playerInside = false;
            if (footstepManager != null && previousProfile != null)
            {
                // Revert to whatever profile they had before entering
                footstepManager.defaultProfile = previousProfile;
                Debug.Log($"Exited Footstep Zone: Reverted profile to {previousProfile.surfaceName}");
            }
        }
    }
}
