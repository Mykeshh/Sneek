
using UnityEngine;
using System.Collections.Generic;

public class LeafDamage : MonoBehaviour
{
    [Header("Reference")]
    public SpriteRenderer leafVisual;

    [Header("Maska kousnuti")]
    public Texture2D biteMaskTexture;

    [Tooltip("Sirka a vyska kousnuti ve svetovych jednotkach.")]
    public float biteMaskWorldSize = 0.7f;

    [Range(0, 255)]
    public int biteMaskAlphaThreshold = 10;

    [Header("Opravny sliz")]
    public Sprite slimeSprite;
    public float repairRadius = 0.45f;

    [Header("Stinovani okraju der")]
    [Range(1, 8)]
    public int edgeWidthPixels = 3;

    [Range(0f, 1f)]
    public float edgeDarkness = 0.55f;

    [Header("Optimalizace")]
    [Range(0.25f, 1f)]
    public float damageResolutionScale = 0.5f;

    [Header("Odtrzeni listu")]
    public float warningDuration = 2f;
    public float topologyCheckInterval = 0.75f;

    private Texture2D damageTexture;
    private Sprite damagedSprite;

    private Color32[] pixels;
    private Color32[] basePixels;
    private Color32[] slimePixels;
    private Color32[] biteMaskPixels;

    private int slimeTextureWidth;
    private Rect slimeRect;

    private int biteMaskWidth;
    private int biteMaskHeight;

    private bool[] originalPixels;
    private bool[] safePixels;
    private bool[] slimeMask;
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

        // Nacteni PNG masky kousnuti.
        if (biteMaskTexture == null)
        {
            Debug.LogError("LeafDamage: Prirad Bite Mask Texture v Inspectoru!");
            enabled = false;
            return;
        }

        if (!biteMaskTexture.isReadable)
        {
            Debug.LogError("LeafDamage: U Bite Mask Texture zapni Read/Write!");
            enabled = false;
            return;
        }

        biteMaskPixels = biteMaskTexture.GetPixels32();
        biteMaskWidth = biteMaskTexture.width;
        biteMaskHeight = biteMaskTexture.height;

        if (slimeSprite != null)
        {
            Texture2D slimeTexture = slimeSprite.texture;

            if (!slimeTexture.isReadable)
            {
                Debug.LogError("LeafDamage: U textury slizu zapni Read/Write!");
                enabled = false;
                return;
            }

            slimePixels = slimeTexture.GetPixels32();
            slimeTextureWidth = slimeTexture.width;
            slimeRect = slimeSprite.textureRect;
        }

        Sprite sourceSprite = leafVisual.sprite;
        Texture2D sourceTexture = sourceSprite.texture;

        if (!sourceTexture.isReadable)
        {
            Debug.LogError("LeafDamage: Na PNG listu zapni Read/Write!");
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

        basePixels = (Color32[])pixels.Clone();

        originalPixels = new bool[pixelCount];
        safePixels = new bool[pixelCount];
        slimeMask = new bool[pixelCount];
        visited = new bool[pixelCount];
        oldRegionOwners = new int[pixelCount];

        for (int i = 0; i < pixelCount; i++)
        {
            bool isLeaf = pixels[i].a > 2;

            originalPixels[i] = isLeaf;
            safePixels[i] = isLeaf;
            slimeMask[i] = false;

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

    void RefreshEdgeShading(
        int minX, int maxX,
        int minY, int maxY)
    {
        int searchRadius = Mathf.Max(1, edgeWidthPixels);

        int startX = Mathf.Max(0, minX - searchRadius);
        int endX = Mathf.Min(width - 1, maxX + searchRadius);

        int startY = Mathf.Max(0, minY - searchRadius);
        int endY = Mathf.Min(height - 1, maxY + searchRadius);

        int radiusSquared = searchRadius * searchRadius;

        for (int y = startY; y <= endY; y++)
        {
            for (int x = startX; x <= endX; x++)
            {
                int index = y * width + x;

                if (!originalPixels[index] || !safePixels[index])
                    continue;

                Color32 original = basePixels[index];

                int nearestDistanceSquared = radiusSquared + 1;

                for (int oy = -searchRadius; oy <= searchRadius; oy++)
                {
                    for (int ox = -searchRadius; ox <= searchRadius; ox++)
                    {
                        int distanceSquared = ox * ox + oy * oy;

                        if (distanceSquared == 0 ||
                            distanceSquared > radiusSquared ||
                            distanceSquared >= nearestDistanceSquared)
                            continue;

                        int nx = x + ox;
                        int ny = y + oy;

                        if (nx < 0 || nx >= width ||
                            ny < 0 || ny >= height)
                            continue;

                        int neighborIndex = ny * width + nx;

                        if (originalPixels[neighborIndex] &&
                            !safePixels[neighborIndex])
                        {
                            nearestDistanceSquared = distanceSquared;
                        }
                    }
                }

                if (nearestDistanceSquared > radiusSquared)
                {
                    pixels[index] = original;
                    continue;
                }

                float distance = Mathf.Sqrt(nearestDistanceSquared);

                float strength = edgeDarkness *
                    (1f - (distance - 1f) / searchRadius);

                strength = Mathf.Clamp01(strength);

                Color32 shadow = new Color32(
                    (byte)(original.r * 0.48f),
                    (byte)(original.g * 0.38f),
                    (byte)(original.b * 0.30f),
                    original.a
                );

                pixels[index] = Color32.Lerp(
                    original,
                    shadow,
                    strength
                );
            }
        }
    }

    public bool Bite(Vector2 worldPosition)
    {
        if (damageTexture == null ||
            leafVisual == null ||
            biteMaskPixels == null)
            return false;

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

        float halfSize = biteMaskWorldSize * 0.5f;

        float radiusX =
            halfSize * damagePixelsPerUnit / scaleX;

        float radiusY =
            halfSize * damagePixelsPerUnit / scaleY;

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

        bool changed = false;

        for (int y = minY; y <= maxY; y++)
        {
            float pixelY =
                bounds.min.y + (y + 0.5f) / damagePixelsPerUnit;

            float dy = (pixelY - localPosition.y) * scaleY;

            if (Mathf.Abs(dy) > halfSize)
                continue;

            float v = dy / biteMaskWorldSize + 0.5f;

            int maskY = Mathf.Clamp(
                Mathf.FloorToInt(v * biteMaskHeight),
                0,
                biteMaskHeight - 1
            );

            int row = y * width;

            for (int x = minX; x <= maxX; x++)
            {
                int index = row + x;

                if (!safePixels[index])
                    continue;

                float pixelX =
                    bounds.min.x + (x + 0.5f) / damagePixelsPerUnit;

                float dx = (pixelX - localPosition.x) * scaleX;

                if (Mathf.Abs(dx) > halfSize)
                    continue;

                float u = dx / biteMaskWorldSize + 0.5f;

                int maskX = Mathf.Clamp(
                    Mathf.FloorToInt(u * biteMaskWidth),
                    0,
                    biteMaskWidth - 1
                );

                Color32 maskPixel =
                    biteMaskPixels[maskY * biteMaskWidth + maskX];

                // Pouzivame pouze pruhlednost PNG.
                // Barva masky se ve hre nikdy nevykresluje.
                if (maskPixel.a <= biteMaskAlphaThreshold)
                    continue;

                Color32 pixel = pixels[index];
                pixel.a = 0;

                pixels[index] = pixel;
                safePixels[index] = false;
                slimeMask[index] = false;

                changed = true;
            }
        }

        if (changed)
        {
            RefreshEdgeShading(minX, maxX, minY, maxY);

            damageTexture.SetPixels32(pixels);
            damageTexture.Apply(false, false);

            topologyPending = true;
        }

        return changed;
    }

    public bool Repair(Vector2 worldPosition)
    {
        if (damageTexture == null ||
            slimePixels == null ||
            leafVisual == null)
            return false;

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
            repairRadius * damagePixelsPerUnit / scaleX;

        float radiusY =
            repairRadius * damagePixelsPerUnit / scaleY;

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

        bool changed = false;

        int slimeStartX = Mathf.RoundToInt(slimeRect.x);
        int slimeStartY = Mathf.RoundToInt(slimeRect.y);
        int slimeWidth = Mathf.RoundToInt(slimeRect.width);
        int slimeHeight = Mathf.RoundToInt(slimeRect.height);

        for (int y = minY; y <= maxY; y++)
        {
            int row = y * width;

            for (int x = minX; x <= maxX; x++)
            {
                int index = row + x;

                if (!originalPixels[index])
                    continue;

                if (slimeMask[index])
                    continue;

                float pixelX =
                    bounds.min.x + (x + 0.5f) / damagePixelsPerUnit;

                float pixelY =
                    bounds.min.y + (y + 0.5f) / damagePixelsPerUnit;

                float dx = (pixelX - localPosition.x) * scaleX;
                float dy = (pixelY - localPosition.y) * scaleY;

                float distanceSquared = dx * dx + dy * dy;

                if (distanceSquared > repairRadius * repairRadius)
                    continue;

                float u = Mathf.Clamp01(
                    dx / (2f * repairRadius) + 0.5f
                );

                float v = Mathf.Clamp01(
                    dy / (2f * repairRadius) + 0.5f
                );

                int slimeX = Mathf.Clamp(
                    slimeStartX + Mathf.FloorToInt(u * slimeWidth),
                    slimeStartX,
                    slimeStartX + slimeWidth - 1
                );

                int slimeY = Mathf.Clamp(
                    slimeStartY + Mathf.FloorToInt(v * slimeHeight),
                    slimeStartY,
                    slimeStartY + slimeHeight - 1
                );

                Color32 slimeColor =
                    slimePixels[slimeY * slimeTextureWidth + slimeX];

                if (slimeColor.a < 10)
                {
                    slimeColor = new Color32(127, 143, 94, 255);
                }
                else
                {
                    slimeColor.a = 255;
                }

                basePixels[index] = slimeColor;
                pixels[index] = slimeColor;

                safePixels[index] = true;
                slimeMask[index] = true;

                changed = true;
            }
        }

        if (changed)
        {
            RefreshEdgeShading(minX, maxX, minY, maxY);

            damageTexture.SetPixels32(pixels);
            damageTexture.Apply(false, false);

            topologyPending = true;
        }

        return changed;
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

        int minX = width;
        int maxX = 0;
        int minY = height;
        int maxY = 0;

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
                slimeMask[index] = false;

                Color32 pixel = pixels[index];
                pixel.a = 0;
                pixels[index] = pixel;

                int x = index % width;
                int y = index / width;

                minX = Mathf.Min(minX, x);
                maxX = Mathf.Max(maxX, x);
                minY = Mathf.Min(minY, y);
                maxY = Mathf.Max(maxY, y);

                changed = true;
            }

            Debug.Log("LIST: Oddelena cast se utrhla!");

            detachedRegions.RemoveAt(r);
            topologyPending = true;
        }

        if (changed)
        {
            RefreshEdgeShading(minX, maxX, minY, maxY);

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
