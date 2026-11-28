
using UnityEngine;
using System.Collections.Generic;

public class LeafDamage : MonoBehaviour
{
    [Header("Reference")]
    public SpriteRenderer leafVisual;

    [Header("Kousani")]
    public float biteRadius = 0.35f;

    [Header("Optimalizace")]
    [Range(0.25f, 1f)]
    public float damageResolutionScale = 0.5f;

    [Header("Odtrzeni listu")]
    public float warningDuration = 2f;
    public float topologyCheckInterval = 0.75f;

    private Texture2D damageTexture;
    private Sprite damagedSprite;

    private Color32[] pixels;
    private bool[] originalPixels;
    private bool[] safePixels;
    private bool[] visited;
    private int[] oldRegionOwners;

    private int width;
    private int height;
    private float damagePixelsPerUnit;

    private float topologyTimer;
    private bool topologyPending;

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
        if (leafVisual == null || leafVisual.sprite == null)
        {
            Debug.LogError("LeafDamage: Chybi LeafVisual nebo Sprite!");
            enabled = false;
            return;
        }

        Sprite sourceSprite = leafVisual.sprite;
        Texture2D sourceTexture = sourceSprite.texture;

        if (!sourceTexture.isReadable)
        {
            Debug.LogError("LeafDamage: Na PNG zapni Read/Write!");
            enabled = false;
            return;
        }

        Rect rect = sourceSprite.textureRect;

        int sourceWidth = Mathf.RoundToInt(rect.width);
        int sourceHeight = Mathf.RoundToInt(rect.height);

        width = Mathf.Max(
            1, Mathf.RoundToInt(sourceWidth * damageResolutionScale)
        );

        height = Mathf.Max(
            1, Mathf.RoundToInt(sourceHeight * damageResolutionScale)
        );

        damagePixelsPerUnit =
            sourceSprite.pixelsPerUnit *
            ((float)width / sourceWidth);

        Color32[] sourcePixels = sourceTexture.GetPixels32();

        int textureWidth = sourceTexture.width;
        int startX = Mathf.RoundToInt(rect.x);
        int startY = Mathf.RoundToInt(rect.y);

        int pixelCount = width * height;

        pixels = new Color32[pixelCount];

        // Prevod puvodniho obrazku do mensi pracovni textury.
        for (int y = 0; y < height; y++)
        {
            int sourceY = startY +
                Mathf.Min(
                    sourceHeight - 1,
                    Mathf.FloorToInt(
                        (y + 0.5f) * sourceHeight / height
                    )
                );

            for (int x = 0; x < width; x++)
            {
                int sourceX = startX +
                    Mathf.Min(
                        sourceWidth - 1,
                        Mathf.FloorToInt(
                            (x + 0.5f) * sourceWidth / width
                        )
                    );

                pixels[y * width + x] =
                    sourcePixels[sourceY * textureWidth + sourceX];
            }
        }

        originalPixels = new bool[pixelCount];
        safePixels = new bool[pixelCount];
        visited = new bool[pixelCount];
        oldRegionOwners = new int[pixelCount];

        for (int i = 0; i < pixelCount; i++)
        {
            bool isLeaf = pixels[i].a > 2;

            originalPixels[i] = isLeaf;
            safePixels[i] = isLeaf;

            oldRegionOwners[i] = -1;
        }

        damageTexture = new Texture2D(
            width,
            height,
            TextureFormat.RGBA32,
            false
        );

        damageTexture.filterMode = FilterMode.Bilinear;
        damageTexture.wrapMode = TextureWrapMode.Clamp;

        damageTexture.SetPixels32(pixels);
        damageTexture.Apply(false, false);

        Vector2 pivot = new Vector2(
            sourceSprite.pivot.x / sourceSprite.rect.width,
            sourceSprite.pivot.y / sourceSprite.rect.height
        );

        damagedSprite = Sprite.Create(
            damageTexture,
            new Rect(0, 0, width, height),
            pivot,
            damagePixelsPerUnit
        );

        leafVisual.sprite = damagedSprite;

        topologyTimer = topologyCheckInterval;
    }

    void Update()
    {
        if (damageTexture == null)
            return;

        UpdateDetachedRegions();

        if (topologyPending)
        {
            topologyTimer -= Time.deltaTime;

            if (topologyTimer <= 0f)
            {
                topologyTimer = topologyCheckInterval;
                topologyPending = false;

                CheckDetachedAreas();
            }
        }
    }

    public void Bite(Vector2 worldPosition)
    {
        if (damageTexture == null || leafVisual == null)
            return;

        Transform visual = leafVisual.transform;

        Vector3 localPosition =
            visual.InverseTransformPoint(worldPosition);

        Bounds bounds = damagedSprite.bounds;

        int centerX = Mathf.RoundToInt(
            (localPosition.x - bounds.min.x) *
            damagePixelsPerUnit
        );

        int centerY = Mathf.RoundToInt(
            (localPosition.y - bounds.min.y) *
            damagePixelsPerUnit
        );

        float scaleX = Mathf.Max(
            0.0001f, Mathf.Abs(visual.lossyScale.x)
        );

        float scaleY = Mathf.Max(
            0.0001f, Mathf.Abs(visual.lossyScale.y)
        );

        float radiusX =
            biteRadius * damagePixelsPerUnit / scaleX;

        float radiusY =
            biteRadius * damagePixelsPerUnit / scaleY;

        int minX = Mathf.Max(
            0, Mathf.FloorToInt(centerX - radiusX)
        );

        int maxX = Mathf.Min(
            width - 1, Mathf.CeilToInt(centerX + radiusX)
        );

        int minY = Mathf.Max(
            0, Mathf.FloorToInt(centerY - radiusY)
        );

        int maxY = Mathf.Min(
            height - 1, Mathf.CeilToInt(centerY + radiusY)
        );

        float radiusSquared = biteRadius * biteRadius;

        bool changed = false;

        for (int y = minY; y <= maxY; y++)
        {
            float pixelY =
                bounds.min.y + (y + 0.5f) / damagePixelsPerUnit;

            float dy = (pixelY - localPosition.y) * scaleY;
            float dySquared = dy * dy;

            if (dySquared > radiusSquared)
                continue;

            int row = y * width;

            for (int x = minX; x <= maxX; x++)
            {
                int index = row + x;

                if (!safePixels[index])
                    continue;

                float pixelX =
                    bounds.min.x + (x + 0.5f) / damagePixelsPerUnit;

                float dx = (pixelX - localPosition.x) * scaleX;

                if (dx * dx + dySquared > radiusSquared)
                    continue;

                Color32 pixel = pixels[index];
                pixel.a = 0;

                pixels[index] = pixel;
                safePixels[index] = false;

                changed = true;
            }
        }

        if (changed)
        {
            // Aktualizujeme pouze mensi texturu.
            damageTexture.SetPixels32(pixels);
            damageTexture.Apply(false, false);

            topologyPending = true;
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

        int mainRegion = -1;
        int bestBoundary = -1;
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

                int x = index % width;
                int y = index / width;

                AddNeighbor(x - 1, y);
                AddNeighbor(x + 1, y);
                AddNeighbor(x, y - 1);
                AddNeighbor(x, y + 1);
            }

            int regionIndex = allRegions.Count;
            allRegions.Add(region);

            if (boundaryScore > bestBoundary ||
                (boundaryScore == bestBoundary &&
                 region.pixels.Count > bestArea))
            {
                bestBoundary = boundaryScore;
                bestArea = region.pixels.Count;
                mainRegion = regionIndex;
            }
        }

        List<DetachedRegion> newRegions =
            new List<DetachedRegion>();

        for (int r = 0; r < allRegions.Count; r++)
        {
            if (r == mainRegion)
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
        int x = index % width;
        int y = index / width;

        return IsOutsideOriginal(x - 1, y) ||
               IsOutsideOriginal(x + 1, y) ||
               IsOutsideOriginal(x, y - 1) ||
               IsOutsideOriginal(x, y + 1);
    }

    bool IsOutsideOriginal(int x, int y)
    {
        if (x < 0 || x >= width || y < 0 || y >= height)
            return true;

        return !originalPixels[y * width + x];
    }

    void AddNeighbor(int x, int y)
    {
        if (x < 0 || x >= width || y < 0 || y >= height)
            return;

        int index = y * width + x;

        if (!safePixels[index] || visited[index])
            return;

        visited[index] = true;
        floodQueue.Enqueue(index);
    }

    void UpdateDetachedRegions()
    {
        if (detachedRegions.Count == 0)
            return;

        bool changed = false;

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

                Color32 pixel = pixels[index];
                pixel.a = 0;
                pixels[index] = pixel;

                changed = true;
            }

            Debug.Log("LIST: Oddelena cast se utrhla!");

            detachedRegions.RemoveAt(r);
            topologyPending = true;
        }

        if (changed)
        {
            damageTexture.SetPixels32(pixels);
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
            (localPosition.x - bounds.min.x) *
            damagePixelsPerUnit
        );

        int y = Mathf.FloorToInt(
            (localPosition.y - bounds.min.y) *
            damagePixelsPerUnit
        );

        if (x < 0 || x >= width || y < 0 || y >= height)
            return false;

        return safePixels[y * width + x];
    }

    public bool IsHoleAt(Vector2 worldPosition)
    {
        return !IsSafeAt(worldPosition);
    }
}
