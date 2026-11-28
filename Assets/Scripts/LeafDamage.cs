
using UnityEngine;
using System.Collections.Generic;

public class LeafDamage : MonoBehaviour
{
    [Header("Reference")]
    public SpriteRenderer leafVisual;

    // Už se nepoužívá k urèování hlavní èásti listu.
    // Mùže zùstat pøiøazený v Inspectoru.
    public Transform leafAnchor;

    [Header("Kousani")]
    public float biteRadius = 0.35f;

    [Header("Odtrzeni listu")]
    public float warningDuration = 2f;
    public float topologyCheckInterval = 0.25f;

    private Texture2D damageTexture;
    private Sprite damagedSprite;
    private Sprite originalSprite;

    private Color32[] pixelBuffer;
    private bool[] originalLeafPixels;
    private bool[] safePixels;

    private bool[] visited;
    private int[] oldRegionOwners;

    private int textureWidth;
    private int textureHeight;
    private float pixelsPerUnit;

    private float topologyTimer;
    private bool topologyCheckPending;

    private Queue<int> floodQueue = new Queue<int>();

    private class DetachedRegion
    {
        public List<int> pixels = new List<int>();
        public float remainingTime;
    }

    private List<DetachedRegion> detachedRegions =
        new List<DetachedRegion>();

    void Start()
    {
        if (leafVisual == null)
        {
            Debug.LogError("LeafDamage: Neni prirazen LeafVisual!");
            return;
        }

        originalSprite = leafVisual.sprite;

        if (originalSprite == null)
        {
            Debug.LogError("LeafDamage: LeafVisual nema Sprite!");
            return;
        }

        pixelsPerUnit = originalSprite.pixelsPerUnit;

        Rect textureRect = originalSprite.textureRect;

        textureWidth = Mathf.RoundToInt(textureRect.width);
        textureHeight = Mathf.RoundToInt(textureRect.height);

        int pixelCount = textureWidth * textureHeight;

        Color[] originalPixels = originalSprite.texture.GetPixels(
            Mathf.RoundToInt(textureRect.x),
            Mathf.RoundToInt(textureRect.y),
            textureWidth,
            textureHeight
        );

        pixelBuffer = new Color32[pixelCount];
        originalLeafPixels = new bool[pixelCount];
        safePixels = new bool[pixelCount];

        visited = new bool[pixelCount];
        oldRegionOwners = new int[pixelCount];

        for (int i = 0; i < pixelCount; i++)
        {
            pixelBuffer[i] = originalPixels[i];

            originalLeafPixels[i] =
                originalPixels[i].a > 0.01f;

            safePixels[i] = originalLeafPixels[i];

            oldRegionOwners[i] = -1;
        }

        damageTexture = new Texture2D(
            textureWidth,
            textureHeight,
            TextureFormat.RGBA32,
            false
        );

        damageTexture.filterMode =
            originalSprite.texture.filterMode;

        damageTexture.wrapMode = TextureWrapMode.Clamp;

        damageTexture.SetPixels32(pixelBuffer);
        damageTexture.Apply();

        Vector2 pivot = new Vector2(
            originalSprite.pivot.x / originalSprite.rect.width,
            originalSprite.pivot.y / originalSprite.rect.height
        );

        damagedSprite = Sprite.Create(
            damageTexture,
            new Rect(0, 0, textureWidth, textureHeight),
            pivot,
            pixelsPerUnit
        );

        leafVisual.sprite = damagedSprite;

        topologyTimer = 0f;
    }

    void Update()
    {
        if (damageTexture == null)
            return;

        UpdateDetachedRegions();

        if (topologyCheckPending)
        {
            topologyTimer -= Time.deltaTime;

            if (topologyTimer <= 0f)
            {
                topologyTimer = topologyCheckInterval;
                topologyCheckPending = false;

                CheckDetachedAreas();
            }
        }
    }

    public void Bite(Vector2 worldPosition)
    {
        if (damageTexture == null || leafVisual == null)
            return;

        Transform visualTransform = leafVisual.transform;

        Vector3 localPosition =
            visualTransform.InverseTransformPoint(worldPosition);

        Bounds bounds = damagedSprite.bounds;

        int centerX = Mathf.RoundToInt(
            (localPosition.x - bounds.min.x) * pixelsPerUnit
        );

        int centerY = Mathf.RoundToInt(
            (localPosition.y - bounds.min.y) * pixelsPerUnit
        );

        Vector3 scale = visualTransform.lossyScale;

        int radiusX = Mathf.CeilToInt(
            biteRadius * pixelsPerUnit / Mathf.Abs(scale.x)
        );

        int radiusY = Mathf.CeilToInt(
            biteRadius * pixelsPerUnit / Mathf.Abs(scale.y)
        );

        bool changed = false;

        for (int x = centerX - radiusX; x <= centerX + radiusX; x++)
        {
            for (int y = centerY - radiusY; y <= centerY + radiusY; y++)
            {
                if (x < 0 || x >= textureWidth ||
                    y < 0 || y >= textureHeight)
                    continue;

                Vector3 pixelLocalPosition = new Vector3(
                    bounds.min.x + (x + 0.5f) / pixelsPerUnit,
                    bounds.min.y + (y + 0.5f) / pixelsPerUnit,
                    0
                );

                Vector2 pixelWorldPosition =
                    visualTransform.TransformPoint(pixelLocalPosition);

                if (Vector2.Distance(
                    pixelWorldPosition,
                    worldPosition
                ) > biteRadius)
                    continue;

                int index = y * textureWidth + x;

                if (originalLeafPixels[index] && safePixels[index])
                {
                    Color32 pixel = pixelBuffer[index];
                    pixel.a = 0;

                    pixelBuffer[index] = pixel;
                    safePixels[index] = false;

                    changed = true;
                }
            }
        }

        if (changed)
        {
            damageTexture.SetPixels32(pixelBuffer);
            damageTexture.Apply();

            topologyCheckPending = true;
        }
    }

    void CheckDetachedAreas()
    {
        // Zapamatujeme si predchozi oblasti a jejich casovace.
        for (int i = 0; i < oldRegionOwners.Length; i++)
            oldRegionOwners[i] = -1;

        for (int r = 0; r < detachedRegions.Count; r++)
        {
            foreach (int pixel in detachedRegions[r].pixels)
                oldRegionOwners[pixel] = r;
        }

        System.Array.Clear(visited, 0, visited.Length);

        List<DetachedRegion> allRegions =
            new List<DetachedRegion>();

        int mainRegionIndex = -1;
        int bestBoundaryScore = -1;
        int bestArea = -1;

        // Najdeme vsechny souvisle casti listu.
        for (int i = 0; i < safePixels.Length; i++)
        {
            if (!safePixels[i] || visited[i])
                continue;

            DetachedRegion region = new DetachedRegion();

            floodQueue.Clear();
            floodQueue.Enqueue(i);
            visited[i] = true;

            int boundaryScore = 0;

            while (floodQueue.Count > 0)
            {
                int index = floodQueue.Dequeue();

                region.pixels.Add(index);

                if (TouchesOriginalOuterEdge(index))
                    boundaryScore++;

                int x = index % textureWidth;
                int y = index / textureWidth;

                AddComponentNeighbor(x - 1, y);
                AddComponentNeighbor(x + 1, y);
                AddComponentNeighbor(x, y - 1);
                AddComponentNeighbor(x, y + 1);
            }

            int regionIndex = allRegions.Count;
            allRegions.Add(region);

            // Hlavni cast urcujeme podle puvodniho vnejsiho obrysu.
            // Pri shode rozhoduje velikost oblasti.
            if (boundaryScore > bestBoundaryScore ||
                (boundaryScore == bestBoundaryScore &&
                 region.pixels.Count > bestArea))
            {
                bestBoundaryScore = boundaryScore;
                bestArea = region.pixels.Count;
                mainRegionIndex = regionIndex;
            }
        }

        List<DetachedRegion> newRegions =
            new List<DetachedRegion>();

        // Hlavni cast zachovame.
        // Ostatni oddelene oblasti dostanou odpocet.
        for (int r = 0; r < allRegions.Count; r++)
        {
            if (r == mainRegionIndex)
                continue;

            DetachedRegion region = allRegions[r];

            float preservedTime = warningDuration;

            foreach (int pixel in region.pixels)
            {
                int oldOwner = oldRegionOwners[pixel];

                if (oldOwner >= 0 &&
                    oldOwner < detachedRegions.Count)
                {
                    preservedTime = Mathf.Min(
                        preservedTime,
                        detachedRegions[oldOwner].remainingTime
                    );
                }
            }

            region.remainingTime = preservedTime;
            newRegions.Add(region);
        }

        detachedRegions = newRegions;
    }

    // Kontroluje, jestli pixel sousedi s puvodnim vnejsim
    // pruhlednym okolim listu.
    bool TouchesOriginalOuterEdge(int index)
    {
        int x = index % textureWidth;
        int y = index / textureWidth;

        return IsOutsideOriginalLeaf(x - 1, y) ||
               IsOutsideOriginalLeaf(x + 1, y) ||
               IsOutsideOriginalLeaf(x, y - 1) ||
               IsOutsideOriginalLeaf(x, y + 1);
    }

    bool IsOutsideOriginalLeaf(int x, int y)
    {
        if (x < 0 || x >= textureWidth ||
            y < 0 || y >= textureHeight)
            return true;

        int index = y * textureWidth + x;

        return !originalLeafPixels[index];
    }

    void AddComponentNeighbor(int x, int y)
    {
        if (x < 0 || x >= textureWidth ||
            y < 0 || y >= textureHeight)
            return;

        int index = y * textureWidth + x;

        if (!safePixels[index] || visited[index])
            return;

        visited[index] = true;
        floodQueue.Enqueue(index);
    }

    void UpdateDetachedRegions()
    {
        if (detachedRegions.Count == 0)
            return;

        bool textureChanged = false;

        for (int r = detachedRegions.Count - 1; r >= 0; r--)
        {
            DetachedRegion region = detachedRegions[r];

            region.remainingTime -= Time.deltaTime;

            if (region.remainingTime > 0f)
                continue;

            foreach (int index in region.pixels)
            {
                if (!safePixels[index])
                    continue;

                safePixels[index] = false;

                Color32 pixel = pixelBuffer[index];
                pixel.a = 0;

                pixelBuffer[index] = pixel;

                textureChanged = true;
            }

            Debug.Log("LIST: Oddelena cast se utrhla!");

            detachedRegions.RemoveAt(r);
            topologyCheckPending = true;
        }

        if (textureChanged)
        {
            damageTexture.SetPixels32(pixelBuffer);
            damageTexture.Apply();
        }
    }

    public bool IsSafeAt(Vector2 worldPosition)
    {
        if (damageTexture == null || damagedSprite == null ||
            leafVisual == null)
            return false;

        Vector3 localPosition =
            leafVisual.transform.InverseTransformPoint(worldPosition);

        Bounds bounds = damagedSprite.bounds;

        int x = Mathf.FloorToInt(
            (localPosition.x - bounds.min.x) * pixelsPerUnit
        );

        int y = Mathf.FloorToInt(
            (localPosition.y - bounds.min.y) * pixelsPerUnit
        );

        if (x < 0 || x >= textureWidth ||
            y < 0 || y >= textureHeight)
            return false;

        int index = y * textureWidth + x;

        return safePixels[index];
    }

    public bool IsHoleAt(Vector2 worldPosition)
    {
        return !IsSafeAt(worldPosition);
    }
}
