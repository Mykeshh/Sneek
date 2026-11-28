
using UnityEngine;

public class SnakeOwner : MonoBehaviour
{
    public SnakeMovement movement;
    public Transform head;

    void Awake()
    {
        if (movement == null)
            movement = GetComponentInChildren<SnakeMovement>();

        if (movement != null)
            head = movement.transform;
    }

    public void ApplyKnockback(
        Vector2 direction,
        float force,
        float duration)
    {
        if (movement != null)
            movement.ApplyKnockback(direction, force, duration);
    }
}
