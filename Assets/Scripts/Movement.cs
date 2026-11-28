

using System.Collections.Generic;
using UnityEngine;

public class SnakeMovement : MonoBehaviour
{
    [Header("Movement")]
    public float speed = 5f;
    public float rotationSpeed = 360f;

    [Header("Body")]
    public Transform[] bodyParts;
    public float bodySpacing = 0.5f;
    public float recordStep = 0.05f;

    private List<Vector3> path = new List<Vector3>();

    private Vector2 moveDirection = Vector2.right;

    void Start()
    {
        path.Add(transform.position);

        // Poèáteèní trajektorie za hlavou
        for (int i = 1; i <= 200; i++)
        {
            path.Add(
                transform.position -
                (Vector3)moveDirection * (recordStep * i)
            );
        }

        UpdateBody();
    }

    void Update()
    {
        MoveHead();
        RecordPosition();
        UpdateBody();
    }

    void MoveHead()
    {
        Vector3 mouse = Camera.main.ScreenToWorldPoint(
            Input.mousePosition
        );

        mouse.z = 0f;

        Vector2 direction = mouse - transform.position;

        if (direction.magnitude > 0.05f)
        {
            float targetAngle = Mathf.Atan2(
                direction.y,
                direction.x
            ) * Mathf.Rad2Deg;

            float currentAngle = Mathf.Atan2(
                moveDirection.y,
                moveDirection.x
            ) * Mathf.Rad2Deg;

            float newAngle = Mathf.MoveTowardsAngle(
                currentAngle,
                targetAngle,
                rotationSpeed * Time.deltaTime
            );

            float radians = newAngle * Mathf.Deg2Rad;

            moveDirection = new Vector2(
                Mathf.Cos(radians),
                Mathf.Sin(radians)
            );
        }

        transform.position +=
            (Vector3)(moveDirection * speed * Time.deltaTime);

        transform.rotation = Quaternion.Euler(
            0f,
            0f,
            Mathf.Atan2(moveDirection.y, moveDirection.x)
            * Mathf.Rad2Deg
        );
    }

    void RecordPosition()
    {
        if (Vector3.Distance(transform.position, path[0])
            >= recordStep)
        {
            path.Insert(0, transform.position);

            int maxPoints = Mathf.CeilToInt(
                bodySpacing * bodyParts.Length / recordStep
            ) + 10;

            if (path.Count > maxPoints)
            {
                path.RemoveRange(
                    maxPoints,
                    path.Count - maxPoints
                );
            }
        }
    }

    Vector3 GetPositionBehind(float distance)
    {
        Vector3 previous = transform.position;
        float traveled = 0f;

        for (int i = 0; i < path.Count; i++)
        {
            float segmentDistance =
                Vector3.Distance(previous, path[i]);

            if (traveled + segmentDistance >= distance)
            {
                float remaining = distance - traveled;

                if (segmentDistance < 0.0001f)
                    return previous;

                return Vector3.Lerp(
                    previous,
                    path[i],
                    remaining / segmentDistance
                );
            }

            traveled += segmentDistance;
            previous = path[i];
        }

        return path[path.Count - 1];
    }

    void UpdateBody()
    {
        for (int i = 0; i < bodyParts.Length; i++)
        {
            float distance = bodySpacing * (i + 1);

            // Pozice èlánku
            bodyParts[i].position =
                GetPositionBehind(distance);

            // Smìr natoèení èlánku
            Vector3 direction =
                GetPositionBehind(distance - 0.1f) -
                GetPositionBehind(distance + 0.1f);

            if (direction.sqrMagnitude > 0.0001f)
            {
                float angle = Mathf.Atan2(
                    direction.y,
                    direction.x
                ) * Mathf.Rad2Deg;

                bodyParts[i].rotation =
                    Quaternion.Euler(0f, 0f, angle);
            }
        }
    }
}
