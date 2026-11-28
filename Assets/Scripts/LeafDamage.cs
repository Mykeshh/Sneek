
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

        // Získáme oblast pùvodního obrázku.
        Rect textureRect = originalSprite.textureRect;

        textureWidth = Mathf.RoundToInt(textureRect.width);
        textureHeight = Mathf.RoundToInt(textureRect.height);

        // Vytvoøíme kopii pùvodních pixelù.
        Color[] originalPixels = originalSprite.texture.GetPixels(
            Mathf.RoundToInt(textureRect.x),
            Mathf.RoundToInt(textureRect.y),
            textureWidth,
            textureHeight
        );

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

        // Zachováme pùvodní pivot a Pixels Per Unit.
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

        Bounds spriteBounds = damagedSprite.bounds;

        int centerX = Mathf.RoundToInt(
            (localPosition.x - spriteBounds.min.x) * pixelsPerUnit
        );

        int centerY = Mathf.RoundToInt(
            (localPosition.y - spriteBounds.min.y) * pixelsPerUnit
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
                    spriteBounds.min.x + (x + 0.5f) / pixelsPerUnit,
                    spriteBounds.min.y + (y + 0.5f) / pixelsPerUnit,
                    0
                );

                Vector2 pixelWorldPosition =
                    visualTransform.TransformPoint(pixelLocalPosition);

                if (Vector2.Distance(pixelWorldPosition, worldPosition) > biteRadius)
                    continue;

                Color pixel = damageTexture.GetPixel(x, y);

                // Prùhledné okolí listu necháme beze zmìny.
                if (pixel.a > 0)
                {
                    pixel.a = 0;
                    damageTexture.SetPixel(x, y, pixel);
                }
            }
        }

        damageTexture.Apply();
    }
}
