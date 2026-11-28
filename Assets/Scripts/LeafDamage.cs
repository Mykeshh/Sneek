
using UnityEngine;
using System.Collections.Generic;

public class LeafDamage : MonoBehaviour
{
    [Header("Reference")]
    public SpriteRenderer leafVisual;
    public Transform leafAnchor;

    [Header("Kousani")]
    public float biteRadius = 0.35f;

    [Header("Odtrzeni listu")]
    public float warningDuration = 2f;
    public float topologyCheckInterval = 0.75f;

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

    private readonly Queue<int> floodQueue = new Queue<int>();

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
            enabled = false;
            return;
        }

        originalSprite = leafVisual.sprite;

        if (originalSprite == null)
        {
            Debug.LogError("LeafDamage: LeafVisual nema Sprite!");
            enabled = false;
            return;
        }

        pixelsPerUnit = originalSprite.pixelsPerUnit;

        Rect textureRect = originalSprite.textureRect;

        textureWidth = Mathf.RoundToInt(textureRect.width);
        textureHeight = Mathf.RoundToInt(textureRect.height);

        int pixelCount = textureWidth * textureHeight;

        // Unity 6: nacteme celou texturu.
        // Následnì z ní vybereme pouze pixely našeho sprite.
        Color32[] fullTexturePixels =
            originalSprite.texture.GetPixels32();

        int fullTextureWidth =
            originalSprite.texture.width;

        int startX = Mathf.RoundToInt(textureRect.x);
        int startY = Mathf.RoundToInt(textureRect.y);

        pixelBuffer = new Color32[pixelCount];

        for (int y = 0; y < textureHeight; y++)
        {
            int sourceStart =
                (startY + y) * fullTextureWidth + startX;

            int destinationStart =
                y * textureWidth;

            System.Array.Copy(
                fullTexturePixels,
                sourceStart,
                pixelBuffer,
                destinationStart,
                textureWidth
            );
        }

        originalLeafPixels = new bool[pixelCount];
        safePixels = new bool[pixelCount];

        visited = new bool[pixelCount];
        oldRegionOwners = new int[pixelCount];

        for (int i = 0; i < pixelCount; i++)
        {
            bool isLeaf = pixelBuffer[i].a > 2;

            originalLeafPixels[i] = isLeaf;
            safePixels[i] = isLeaf;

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
        damageTexture.Apply(false, false);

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

        topologyTimer = topologyCheckInterval;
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

        float scaleX = Mathf.Abs(visualTransform.lossyScale.x);
        float scaleY = Mathf.Abs(visualTransform.lossyScale.y);

        scaleX = Mathf.Max(scaleX, 0.0001f);
        scaleY = Mathf.Max(scaleY, 0.0001f);

        float radiusX = biteRadius * pixelsPerUnit / scaleX;
        float radiusY = biteRadius * pixelsPerUnit / scaleY;

        int minX = Mathf.Max(
            0, Mathf.FloorToInt(centerX - radiusX)
        );

        int maxX = Mathf.Min(
            textureWidth - 1,
            Mathf.CeilToInt(centerX + radiusX)
        );

        int minY = Mathf.Max(
            0, Mathf.FloorToInt(centerY - radiusY)
        );

        int maxY = Mathf.Min(
            textureHeight - 1,
            Mathf.CeilToInt(centerY + radiusY)
        );

        float radiusSquared = biteRadius * biteRadius;

        bool changed = false;

        for (int y = minY; y <= maxY; y++)
        {
            float pixelLocalY =
                bounds.min.y + (y + 0.5f) / pixelsPerUnit;

            float dy =
                (pixelLocalY - localPosition.y) * scaleY;

            float dySquared = dy * dy;

            if (dySquared > radiusSquared)
                continue;

            int rowStart = y * textureWidth;

            for (int x = minX; x <= maxX; x++)
            {
                int index = rowStart + x;

                if (!originalLeafPixels[index] ||
                    !safePixels[index])
                    continue;

                float pixelLocalX =
                    bounds.min.x + (x + 0.5f) / pixelsPerUnit;

                float dx =
                    (pixelLocalX - localPosition.x) * scaleX;

                if (dx * dx + dySquared > radiusSquared)
                    continue;

                Color32 pixel = pixelBuffer[index];
                pixel.a = 0;

                pixelBuffer[index] = pixel;
                safePixels[index] = false;

                changed = true;
            }
        }

        if (changed)
        {
            damageTexture.SetPixels32(pixelBuffer);
            damageTexture.Apply(false, false);

            topologyCheckPending = true;
        }
    }

    void CheckDetachedAreas()
    {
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
            damageTexture.Apply(false, false);
        }
    }

    public bool IsSafeAt(Vector2 worldPosition)
    {
        if (damageTexture == null ||
            damagedSprite == null ||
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
