
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SnakeMovement : MonoBehaviour
{
    [Header("Movement")]
    public float speed = 5f;
    public float rotationSpeed = 360f;

    [Header("Controls")]
    public bool useWASD = true;

    [Header("Eating")]
    public KeyCode biteKey = KeyCode.G;
    public float eatingSpeedMultiplier = 0.65f;
    public float biteInterval = 0.08f;
    public LeafDamage leafDamage;

    private float biteTimer = 0f;

    [Header("Body")]
    public Transform[] bodyParts;
    public float bodySpacing = 0.5f;
    public float recordStep = 0.05f;

    [Header("Collision Knockback")]
    public float knockbackForce = 8f;
    public float knockbackDuration = 0.35f;

    [Header("Falling and Lives")]
    public int startingLives = 3;
    public float fallDuration = 0.6f;
    public float respawnDelay = 2f;

    private int lives;
    private bool isFalling = false;
    private bool gameOver = false;

    private Transform snakeRoot;
    private Vector3 startHeadPosition;
    private Quaternion startHeadRotation;
    private Vector3 originalRootScale;

    private List<Vector3> path = new List<Vector3>();
    private Vector2 moveDirection = Vector2.right;

    private Vector2 knockbackVelocity = Vector2.zero;
    private float knockbackDecay = 0f;

    void Start()
    {
        if (leafDamage == null)
            leafDamage = FindFirstObjectByType<LeafDamage>();

        SnakeOwner owner = GetComponentInParent<SnakeOwner>();

        snakeRoot = owner != null ? owner.transform : transform;

        startHeadPosition = transform.position;
        startHeadRotation = transform.rotation;
        originalRootScale = snakeRoot.localScale;

        lives = startingLives;

        InitializePath();

        Debug.Log("Slimák zaèíná s životy: " + lives);
    }

    void Update()
    {
        if (isFalling || gameOver)
            return;

        MoveHead();

        // Kontrola díry nebo prostoru mimo list.
        if (leafDamage != null &&
            leafDamage.IsHoleAt(transform.position))
        {
            StartCoroutine(FallAndRespawn());
            return;
        }

        RecordPosition();
        UpdateBody();
    }

    void InitializePath()
    {
        path.Clear();

        path.Add(transform.position);

        for (int i = 1; i <= 200; i++)
        {
            path.Add(transform.position -
                (Vector3)moveDirection * (recordStep * i));
        }

        UpdateBody();
    }

    void MoveHead()
    {
        Vector2 input = Vector2.zero;

        if (useWASD)
        {
            if (Input.GetKey(KeyCode.W)) input.y = 1;
            if (Input.GetKey(KeyCode.S)) input.y = -1;
            if (Input.GetKey(KeyCode.A)) input.x = -1;
            if (Input.GetKey(KeyCode.D)) input.x = 1;
        }
        else
        {
            if (Input.GetKey(KeyCode.UpArrow)) input.y = 1;
            if (Input.GetKey(KeyCode.DownArrow)) input.y = -1;
            if (Input.GetKey(KeyCode.LeftArrow)) input.x = -1;
            if (Input.GetKey(KeyCode.RightArrow)) input.x = 1;
        }

        if (input.sqrMagnitude > 0.01f)
        {
            float targetAngle = Mathf.Atan2(input.y, input.x) * Mathf.Rad2Deg;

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

        bool isBiting = Input.GetKey(biteKey);

        float currentSpeed = isBiting
            ? speed * eatingSpeedMultiplier
            : speed;

        if (isBiting && leafDamage != null)
        {
            biteTimer -= Time.deltaTime;

            if (biteTimer <= 0f)
            {
                leafDamage.Bite(transform.position);
                biteTimer = biteInterval;
            }
        }
        else
        {
            biteTimer = 0f;
        }

        knockbackVelocity = Vector2.MoveTowards(
            knockbackVelocity,
            Vector2.zero,
            knockbackDecay * Time.deltaTime
        );

        Vector2 totalMovement =
            moveDirection * currentSpeed + knockbackVelocity;

        transform.position +=
            (Vector3)(totalMovement * Time.deltaTime);

        transform.rotation = Quaternion.Euler(
            0f,
            0f,
            Mathf.Atan2(moveDirection.y, moveDirection.x) * Mathf.Rad2Deg
        );
    }

    IEnumerator FallAndRespawn()
    {
        isFalling = true;

        lives--;

        Debug.Log("SLIMÁK SPADL! Zbývající životy: " + lives);

        knockbackVelocity = Vector2.zero;
        biteTimer = 0f;

        // Zmenšení celého slimáka.
        float elapsed = 0f;

        while (elapsed < fallDuration)
        {
            elapsed += Time.deltaTime;

            float progress = Mathf.Clamp01(elapsed / fallDuration);

            snakeRoot.localScale = Vector3.Lerp(
                originalRootScale,
                Vector3.zero,
                progress
            );

            yield return null;
        }

        snakeRoot.localScale = Vector3.zero;

        // Pokud nezbývají životy, hra pro tohoto slimáka konèí.
        if (lives <= 0)
        {
            gameOver = true;
            Debug.Log("SLIMÁK VYÈERPAL VŠECHNY ŽIVOTY!");
            yield break;
        }

        // Pauza pøed návratem.
        yield return new WaitForSeconds(respawnDelay);

        // Návrat na pùvodní pozici.
        snakeRoot.localScale = originalRootScale;

        transform.position = startHeadPosition;
        transform.rotation = startHeadRotation;

        knockbackVelocity = Vector2.zero;
        biteTimer = 0f;

        moveDirection = Vector2.right;

        InitializePath();

        isFalling = false;

        Debug.Log("SLIMÁK SE VRÁTIL DO HRY!");
    }

    public void ApplyKnockback(
        Vector2 direction,
        float force,
        float duration)
    {
        if (isFalling || gameOver)
            return;

        if (direction.sqrMagnitude < 0.0001f)
            return;

        direction.Normalize();

        knockbackVelocity = direction * force;

        knockbackDecay = force / Mathf.Max(duration, 0.01f);
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (isFalling || gameOver)
            return;

        SnakeOwner otherOwner = other.GetComponentInParent<SnakeOwner>();
        SnakeOwner myOwner = GetComponentInParent<SnakeOwner>();

        Debug.Log("NARAZIL JSEM DO: " + other.name);

        if (otherOwner == null || myOwner == null)
        {
            Debug.Log("Chybi SnakeOwner!");
            return;
        }

        if (otherOwner == myOwner)
            return;

        if (other.transform == otherOwner.head)
        {
            Debug.Log("Narazil jsem do hlavy!");
            return;
        }

        Debug.Log("NARAZIL JSEM DO TELA SOUPERe!");

        Vector2 pushDirection =
            (Vector2)other.transform.position -
            (Vector2)transform.position;

        otherOwner.ApplyKnockback(
            pushDirection,
            knockbackForce,
            knockbackDuration
        );
    }

    void RecordPosition()
    {
        if (Vector3.Distance(transform.position, path[0]) >= recordStep)
        {
            path.Insert(0, transform.position);

            int maxPoints = Mathf.CeilToInt(
                bodySpacing * bodyParts.Length / recordStep
            ) + 10;

            if (path.Count > maxPoints)
                path.RemoveRange(maxPoints, path.Count - maxPoints);
        }
    }

    Vector3 GetPositionBehind(float distance)
    {
        Vector3 previous = transform.position;
        float traveled = 0f;

        for (int i = 0; i < path.Count; i++)
        {
            float segmentDistance = Vector3.Distance(previous, path[i]);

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

            bodyParts[i].position = GetPositionBehind(distance);

            Vector3 direction =
                GetPositionBehind(distance - 0.1f) -
                GetPositionBehind(distance + 0.1f);

            if (direction.sqrMagnitude > 0.0001f)
            {
                float angle = Mathf.Atan2(
                    direction.y,
                    direction.x
                ) * Mathf.Rad2Deg;

                bodyParts[i].rotation = Quaternion.Euler(
                    0f,
                    0f,
                    angle
                );
            }
        }
    }
}
