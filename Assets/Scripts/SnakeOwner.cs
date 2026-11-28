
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

    public void ApplyKnockback(Vector2 direction, float force, float duration)
    {
        if (movement != null)
            movement.ApplyKnockback(direction, force, duration);
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        SnakeOwner otherOwner = other.GetComponentInParent<SnakeOwner>();

        if (otherOwner == null)
            return;

        // Vlastní tìlo ignorujeme
        if (otherOwner == this)
            return;

        // Náraz hlava do hlavy ignorujeme
        if (other.transform == otherOwner.head)
            return;

        // Potøebujeme znát útoèící hlavu
        if (head == null)
            return;

        // Smìr odstrèení od útoèníka k zasaženému tìlu
        Vector2 hitPoint = other.ClosestPoint(head.position);
        Vector2 direction = hitPoint - (Vector2)head.position;

        if (direction.sqrMagnitude < 0.0001f)
            direction = other.transform.position - head.position;

        Debug.Log("ZÁSAH DO TÌLA SOUPEØE!");

        otherOwner.ApplyKnockback(
            direction.normalized,
            movement.knockbackForce,
            movement.knockbackDuration
        );
    }
}
