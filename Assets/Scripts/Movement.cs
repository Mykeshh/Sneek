
using UnityEngine;

public class SnakeMovement : MonoBehaviour
{
    [Header("Movement")]
    public float speed = 2f;
    public float rotationSpeed = 240f;

    [Header("Controls")]
    public bool useWASD = true;

    [Header("Eating")]
    public KeyCode biteKey = KeyCode.G;
    public float eatingSpeedMultiplier = 0.65f;
    public float biteInterval = 0.12f;
    public LeafDamage leafDamage;

    [Range(0.5f, 1f)]
    public float bitePositionAlongBody = 0.75f;

    [Header("Zasoba zaplat")]
    public float secondsToEarnPatch = 2.5f;
    public int maxPatches = 1;

    [SerializeField] private int storedPatches = 0;
    [SerializeField] private float eatingProgress = 0f;

    private float biteTimer;

    [Header("Body")]
    public Transform[] bodyParts;
    public float bodySpacing = 0.5f;
    public float recordStep = 0.05f;

    [Header("Collision Knockback")]
    public float knockbackForce = 6f;
    public float knockbackDuration = 0.4f;

    [Header("Elimination")]
    public float sinkDuration = 0.3f;
    public float fallDuration = 1.2f;
    public float fallStartScale = 0.85f;
    public float fallEndScale = 0.35f;
    public float fallAcceleration = 2f;

    [Header("Fall Detection")]
    [Range(0f, 1f)]
    public float unsafeBodyThreshold = 0.6f;

    public float fallCheckInterval = 0.1f;
    public float fallSampleSpacing = 0.15f;

    private Collider2D[] bodyColliders;
    private SpriteRenderer[] snakeRenderers;
    private int[] originalSortingOrders;

    private int leafSortingLayerID;
    private int leafSortingOrder = -10;

    private float fallCheckTimer;

    private Transform snakeRoot;

    private bool isFalling;
    private float fallElapsed;

    private Vector3 deathStartPosition;
    private Vector3 deathStartScale;

    private float fallDistance;

    private Vector3[] pathPoints;
    private int pathCapacity;
    private int newestPathIndex;
    private int pathCount;

    private Vector2 moveDirection = Vector2.right;

    private Vector2 knockbackVelocity;
    private float knockbackDecay;

    void Start()
    {
        if (leafDamage == null)
            leafDamage = FindFirstObjectByType<LeafDamage>();

        SnakeOwner owner = GetComponentInParent<SnakeOwner>();

        snakeRoot = owner != null ? owner.transform : transform;

        bodyColliders = snakeRoot.GetComponentsInChildren<Collider2D>();
        snakeRenderers = snakeRoot.GetComponentsInChildren<SpriteRenderer>(true);

        FindLeafSortingSettings();

        originalSortingOrders = new int[snakeRenderers.Length];

        for (int i = 0; i < snakeRenderers.Length; i++)
        {
            if (snakeRenderers[i] != null)
                originalSortingOrders[i] = snakeRenderers[i].sortingOrder;
        }

        int bodyCount = bodyParts != null ? bodyParts.Length : 0;

        float totalBodyLength = bodySpacing * bodyCount;

        pathCapacity = Mathf.Max(
            32,
            Mathf.CeilToInt(totalBodyLength / Mathf.Max(recordStep, 0.01f)) + 20
        );

        pathPoints = new Vector3[pathCapacity];

        InitializePath();

        Debug.Log("Slimák pøipraven.");
    }

    void FindLeafSortingSettings()
    {
        SpriteRenderer leafRenderer = null;

        GameObject leafObject = GameObject.Find("LeafVisual");

        if (leafObject != null)
            leafRenderer = leafObject.GetComponent<SpriteRenderer>();

        if (leafRenderer != null)
        {
            leafSortingLayerID = leafRenderer.sortingLayerID;
            leafSortingOrder = leafRenderer.sortingOrder;
        }
        else
        {
            Debug.LogWarning(
                "SnakeMovement: Nepodaøilo se najít LeafVisual."
            );

            if (snakeRenderers.Length > 0 && snakeRenderers[0] != null)
                leafSortingLayerID = snakeRenderers[0].sortingLayerID;
        }
    }

    void Update()
    {
        if (isFalling)
        {
            UpdateFall();
            return;
        }

        MoveHead();

        RecordPosition();
        UpdateBody();

        if (leafDamage != null)
        {
            fallCheckTimer -= Time.deltaTime;

            if (fallCheckTimer <= 0f)
            {
                fallCheckTimer = fallCheckInterval;

                if (IsMostlyOutsideLeaf())
                    BeginElimination();
            }
        }
    }

    void InitializePath()
    {
        if (pathPoints == null || pathPoints.Length == 0)
            return;

        newestPathIndex = 0;
        pathCount = pathCapacity;

        Vector3 startPosition = transform.position;

        pathPoints[0] = startPosition;

        for (int i = 1; i < pathCapacity; i++)
        {
            pathPoints[i] = startPosition -
                (Vector3)moveDirection * (recordStep * i);
        }

        UpdateBody();
    }

    void MoveHead()
    {
        Vector2 input = Vector2.zero;

        if (useWASD)
        {
            if (Input.GetKey(KeyCode.W)) input.y += 1;
            if (Input.GetKey(KeyCode.S)) input.y -= 1;
            if (Input.GetKey(KeyCode.A)) input.x -= 1;
            if (Input.GetKey(KeyCode.D)) input.x += 1;
        }
        else
        {
            if (Input.GetKey(KeyCode.UpArrow)) input.y += 1;
            if (Input.GetKey(KeyCode.DownArrow)) input.y -= 1;
            if (Input.GetKey(KeyCode.LeftArrow)) input.x -= 1;
            if (Input.GetKey(KeyCode.RightArrow)) input.x += 1;
        }

        if (input.sqrMagnitude > 0.01f)
        {
            float targetAngle = Mathf.Atan2(input.y, input.x) * Mathf.Rad2Deg;
            float currentAngle = Mathf.Atan2(moveDirection.y, moveDirection.x) * Mathf.Rad2Deg;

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
                float totalBodyLength = bodySpacing *
                    (bodyParts != null ? bodyParts.Length : 0);

                float biteDistance = totalBodyLength * bitePositionAlongBody;

                Vector3 bitePosition = GetPositionBehind(biteDistance);

                bool successfullyBit = leafDamage.Bite(bitePosition);

                if (successfullyBit)
                    RegisterSuccessfulBite();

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

        transform.position += (Vector3)(totalMovement * Time.deltaTime);

        transform.rotation = Quaternion.Euler(
            0f,
            0f,
            Mathf.Atan2(moveDirection.y, moveDirection.x) * Mathf.Rad2Deg
        );
    }

    void RegisterSuccessfulBite()
    {
        if (storedPatches >= maxPatches)
            return;

        eatingProgress += biteInterval;

        if (eatingProgress >= secondsToEarnPatch)
        {
            storedPatches = maxPatches;
            eatingProgress = 0f;

            Debug.Log("SLIMAK ZISKAL ZAPLÁTU!");
        }
    }

    public bool HasPatch()
    {
        return storedPatches > 0;
    }

    public bool UsePatch()
    {
        if (storedPatches <= 0)
            return false;

        storedPatches--;
        eatingProgress = 0f;

        Debug.Log("SLIMAK POUZIL ZAPLÁTU!");

        return true;
    }

    public int GetStoredPatches()
    {
        return storedPatches;
    }

    public float GetEatingProgress()
    {
        return Mathf.Clamp01(eatingProgress / Mathf.Max(0.01f, secondsToEarnPatch));
    }

    void RecordPosition()
    {
        if (pathCount == 0)
            return;

        Vector3 previousPosition = pathPoints[newestPathIndex];

        Vector3 difference = transform.position - previousPosition;

        float distance = difference.magnitude;
        float step = Mathf.Max(recordStep, 0.01f);

        if (distance < step)
            return;

        int steps = Mathf.FloorToInt(distance / step);

        if (steps >= pathCapacity)
        {
            InitializePath();
            return;
        }

        Vector3 direction = difference / distance;

        for (int i = 1; i <= steps; i++)
        {
            Vector3 point = previousPosition + direction * (step * i);

            newestPathIndex = (newestPathIndex + 1) % pathCapacity;

            pathPoints[newestPathIndex] = point;

            if (pathCount < pathCapacity)
                pathCount++;
        }
    }

    Vector3 GetPositionBehind(float distance)
    {
        if (pathCount == 0)
            return transform.position;

        if (distance <= 0f)
            return transform.position;

        Vector3 previous = transform.position;
        float traveled = 0f;

        for (int i = 0; i < pathCount; i++)
        {
            int index = (newestPathIndex - i + pathCapacity) % pathCapacity;

            Vector3 point = pathPoints[index];

            float segmentDistance = Vector3.Distance(previous, point);

            if (traveled + segmentDistance >= distance)
            {
                float remaining = distance - traveled;

                if (segmentDistance < 0.0001f)
                    return previous;

                return Vector3.Lerp(
                    previous,
                    point,
                    remaining / segmentDistance
                );
            }

            traveled += segmentDistance;
            previous = point;
        }

        return previous;
    }

    void UpdateBody()
    {
        if (bodyParts == null)
            return;

        for (int i = 0; i < bodyParts.Length; i++)
        {
            Transform part = bodyParts[i];

            if (part == null)
                continue;

            float distance = bodySpacing * (i + 1);

            part.position = GetPositionBehind(distance);

            Vector3 direction =
                GetPositionBehind(distance - 0.1f) -
                GetPositionBehind(distance + 0.1f);

            if (direction.sqrMagnitude > 0.0001f)
            {
                float angle = Mathf.Atan2(
                    direction.y,
                    direction.x
                ) * Mathf.Rad2Deg;

                part.rotation = Quaternion.Euler(0f, 0f, angle);
            }
        }
    }

    bool IsMostlyOutsideLeaf()
    {
        if (bodyColliders == null || bodyColliders.Length == 0)
            return false;

        int totalSamples = 0;
        int unsafeSamples = 0;

        float spacing = Mathf.Max(0.02f, fallSampleSpacing);

        foreach (Collider2D col in bodyColliders)
        {
            if (col == null || !col.enabled ||
                !col.gameObject.activeInHierarchy)
                continue;

            Bounds bounds = col.bounds;

            int samplesBefore = totalSamples;

            for (float x = bounds.min.x + spacing * 0.5f;
                 x <= bounds.max.x;
                 x += spacing)
            {
                for (float y = bounds.min.y + spacing * 0.5f;
                     y <= bounds.max.y;
                     y += spacing)
                {
                    Vector2 point = new Vector2(x, y);

                    if (!col.OverlapPoint(point))
                        continue;

                    totalSamples++;

                    if (!leafDamage.IsSafeAt(point))
                        unsafeSamples++;
                }
            }

            if (totalSamples == samplesBefore)
            {
                Vector2 point = col.ClosestPoint(bounds.center);

                if (col.OverlapPoint(point))
                {
                    totalSamples++;

                    if (!leafDamage.IsSafeAt(point))
                        unsafeSamples++;
                }
            }
        }

        if (totalSamples == 0)
            return false;

        float unsafePercentage = (float)unsafeSamples / totalSamples;

        return unsafePercentage > unsafeBodyThreshold;
    }

    void BeginElimination()
    {
        if (isFalling)
            return;

        isFalling = true;
        fallElapsed = 0f;

        deathStartPosition = snakeRoot.position;
        deathStartScale = snakeRoot.localScale;

        knockbackVelocity = Vector2.zero;
        biteTimer = 0f;

        foreach (Collider2D col in bodyColliders)
        {
            if (col != null)
                col.enabled = false;
        }

        // Pád bude vždy pøímo dolù po svìtové ose Y.
        fallDistance = CalculateFallDistance(Camera.main);

        Debug.Log("SLIMÁK ZAÈÍNÁ PADAT PØÍMO DOLÙ!");
    }

    float CalculateFallDistance(Camera cam)
    {
        if (cam == null || !cam.orthographic)
            return 15f;

        // Zjistíme skuteèné hranice všech èástí slimáka.
        bool hasBounds = false;
        Bounds snakeBounds = new Bounds();

        foreach (SpriteRenderer sr in snakeRenderers)
        {
            if (sr == null || !sr.enabled || !sr.gameObject.activeInHierarchy)
                continue;

            if (!hasBounds)
            {
                snakeBounds = sr.bounds;
                hasBounds = true;
            }
            else
            {
                snakeBounds.Encapsulate(sr.bounds);
            }
        }

        if (!hasBounds)
            return 15f;

        // Spodní okraj obrazovky pøímo pod slimákem.
        float depth = Mathf.Abs(cam.transform.position.z - snakeRoot.position.z);

        Vector3 screenBottom = cam.ViewportToWorldPoint(
            new Vector3(
                cam.WorldToViewportPoint(snakeBounds.center).x,
                0f,
                depth
            )
        );

        // Vzdálenost od spodního okraje tìla ke spodnímu okraji obrazovky.
        float distance = snakeBounds.min.y - screenBottom.y;

        // Rezerva, aby celý slimák zmizel pod obrazovkou.
        return Mathf.Max(2f, distance + 1f);
    }

    void UpdateFall()
    {
        fallElapsed += Time.deltaTime;

        float safeSinkDuration = Mathf.Max(0.01f, sinkDuration);
        float safeFallDuration = Mathf.Max(0.01f, fallDuration);

        // FÁZE 1: Krátké zanoøení pod list.
        if (fallElapsed < safeSinkDuration)
        {
            float progress = Mathf.Clamp01(fallElapsed / safeSinkDuration);

            snakeRoot.localScale = Vector3.Lerp(
                deathStartScale,
                deathStartScale * fallStartScale,
                progress
            );

            for (int i = 0; i < snakeRenderers.Length; i++)
            {
                SpriteRenderer sr = snakeRenderers[i];

                if (sr == null)
                    continue;

                sr.sortingLayerID = leafSortingLayerID;
                sr.sortingOrder = leafSortingOrder - 1;
            }

            return;
        }

        // FÁZE 2: Pád pouze po ose Y.
        float fallProgress = Mathf.Clamp01(
            (fallElapsed - safeSinkDuration) / safeFallDuration
        );

        float acceleration = Mathf.Max(0.1f, fallAcceleration);

        float easedProgress = Mathf.Pow(fallProgress, acceleration);

        // X a Z zùstávají pøesnì stejné jako pøi zaèátku pádu.
        snakeRoot.position = new Vector3(
            deathStartPosition.x,
            deathStartPosition.y - fallDistance * easedProgress,
            deathStartPosition.z
        );

        snakeRoot.localScale = Vector3.Lerp(
            deathStartScale * fallStartScale,
            deathStartScale * fallEndScale,
            fallProgress
        );

        if (fallProgress >= 1f)
        {
            snakeRoot.gameObject.SetActive(false);
        }
    }

    public void ApplyKnockback(
        Vector2 direction,
        float force,
        float duration)
    {
        if (isFalling)
            return;

        if (direction.sqrMagnitude < 0.0001f)
            return;

        direction.Normalize();

        knockbackVelocity = direction * force;

        knockbackDecay = force / Mathf.Max(duration, 0.01f);
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (isFalling)
            return;

        SnakeOwner otherOwner = other.GetComponentInParent<SnakeOwner>();
        SnakeOwner myOwner = GetComponentInParent<SnakeOwner>();

        if (otherOwner == null || myOwner == null)
            return;

        if (otherOwner == myOwner)
            return;

        if (other.transform == otherOwner.head)
            return;

        Vector2 hitPoint = other.ClosestPoint(transform.position);

        Vector2 direction = hitPoint - (Vector2)transform.position;

        if (direction.sqrMagnitude < 0.0001f)
            direction = other.transform.position - transform.position;

        otherOwner.ApplyKnockback(
            direction,
            knockbackForce,
            knockbackDuration
        );
    }
}
