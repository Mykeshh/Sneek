
using UnityEngine;

public class LeafDamage : MonoBehaviour
{
    [Header("Reference")]
    public SpriteRenderer leafVisual;

    [Header("Kousání")]
    public float biteRadius = 0.35f;

    private Texture2D damageTexture;
    private Sprite damagedSprite;
    private Sprite originalSprite;

    private Color[] originalPixels;
    private bool[] originalLeafPixels;
    private bool[] safePixels;

    private int textureWidth;
    private int textureHeight;
    private float pixelsPerUnit;

    void Start()
    {
        if (leafVisual == null)
        {
            Debug.LogError("LeafDamage: Není pøiøazen LeafVisual!");
            return;
        }

        originalSprite = leafVisual.sprite;

        if (originalSprite == null)
        {
            Debug.LogError("LeafDamage: LeafVisual nemá Sprite!");
            return;
        }

        pixelsPerUnit = originalSprite.pixelsPerUnit;

        Rect textureRect = originalSprite.textureRect;

        textureWidth = Mathf.RoundToInt(textureRect.width);
        textureHeight = Mathf.RoundToInt(textureRect.height);

        originalPixels = originalSprite.texture.GetPixels(
            Mathf.RoundToInt(textureRect.x),
            Mathf.RoundToInt(textureRect.y),
            textureWidth,
            textureHeight
        );

        originalLeafPixels = new bool[originalPixels.Length];
        safePixels = new bool[originalPixels.Length];

        for (int i = 0; i < originalPixels.Length; i++)
        {
            originalLeafPixels[i] = originalPixels[i].a > 0.01f;
            safePixels[i] = originalLeafPixels[i];
        }

        damageTexture = new Texture2D(
            textureWidth,
            textureHeight,
            TextureFormat.RGBA32,
            false
        );

        damageTexture.filterMode = originalSprite.texture.filterMode;
        damageTexture.wrapMode = TextureWrapMode.Clamp;

        damageTexture.SetPixels(originalPixels);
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

                if (Vector2.Distance(pixelWorldPosition, worldPosition) > biteRadius)
                    continue;

                int index = y * textureWidth + x;

                if (originalLeafPixels[index] && safePixels[index])
                {
                    Color pixel = damageTexture.GetPixel(x, y);
                    pixel.a = 0;

                    damageTexture.SetPixel(x, y, pixel);
                    safePixels[index] = false;
                }
            }
        }

        damageTexture.Apply();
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


