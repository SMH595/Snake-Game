using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class MiniMapUI : MonoBehaviour
{
    private const float RefreshInterval = 0.1f;
    private const float MapSize = 250f;
    private const float RadarRange = 45f;
    private static Sprite whiteSprite;
    private static Sprite appleSprite;
    private static Sprite bombSprite;
    private static Sprite arrowSprite;

    private readonly Dictionary<SpawnedObjectHandler, Image> objectMarkers =
        new Dictionary<SpawnedObjectHandler, Image>();
    private readonly Dictionary<EnemySnake, Image> snakeMarkers =
        new Dictionary<EnemySnake, Image>();

    private playerscript player;
    private RectTransform mapRect;
    private RectTransform playerMarker;
    private float refreshRemaining;

    public void Initialize(playerscript controlledPlayer)
    {
        player = controlledPlayer;

        if (mapRect == null)
            CreateMap();
    }

    private void Update()
    {
        if (mapRect == null || player == null)
            return;

        SetMarkerPosition(playerMarker, player.transform.position);
        playerMarker.localEulerAngles = new Vector3(0f, 0f, -player.transform.eulerAngles.y);

        refreshRemaining -= Time.deltaTime;
        if (refreshRemaining <= 0f)
        {
            refreshRemaining = RefreshInterval;
            RefreshObjectMarkers();
            RefreshSnakeMarkers();
        }
    }

    private void CreateMap()
    {
        GameObject canvasObject = new GameObject("Minimap Canvas",
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform panel = CreateRect("Minimap Panel", canvasObject.transform);
        panel.anchorMin = new Vector2(1f, 1f);
        panel.anchorMax = new Vector2(1f, 1f);
        panel.pivot = new Vector2(1f, 1f);
        panel.anchoredPosition = new Vector2(-20f, -20f);
        panel.sizeDelta = new Vector2(280f, 280f);
        SetImage(panel.gameObject, new Color(0.025f, 0.045f, 0.055f, 0.96f));

        RectTransform mapFrame = CreateRect("Map Border", panel);
        mapFrame.anchorMin = new Vector2(0.5f, 1f);
        mapFrame.anchorMax = new Vector2(0.5f, 1f);
        mapFrame.pivot = new Vector2(0.5f, 1f);
        mapFrame.anchoredPosition = new Vector2(0f, -8f);
        mapFrame.sizeDelta = new Vector2(MapSize + 8f, MapSize + 8f);
        SetImage(mapFrame.gameObject, new Color(0.24f, 0.82f, 0.66f, 1f));

        mapRect = CreateRect("Map Area", panel);
        mapRect.anchorMin = new Vector2(0.5f, 1f);
        mapRect.anchorMax = new Vector2(0.5f, 1f);
        mapRect.pivot = new Vector2(0.5f, 1f);
        mapRect.anchoredPosition = new Vector2(0f, -12f);
        mapRect.sizeDelta = new Vector2(MapSize, MapSize);
        SetImage(mapRect.gameObject, new Color(0.12f, 0.2f, 0.17f, 1f));

        CreateGridLine(mapRect, true);
        CreateGridLine(mapRect, false);

        playerMarker = CreateIconMarker(mapRect, GetArrowSprite(), new Color(0.25f, 0.9f, 1f), 19f);
        playerMarker.SetAsLastSibling();
    }

    private void RefreshObjectMarkers()
    {
        IReadOnlyList<SpawnedObjectHandler> activeObjects = SpawnedObjectHandler.ActiveObjects;
        for (int i = 0; i < activeObjects.Count; i++)
        {
            SpawnedObjectHandler spawnedObject = activeObjects[i];
            if (spawnedObject == null)
                continue;

            if (!objectMarkers.TryGetValue(spawnedObject, out Image marker))
            {
                RectTransform markerRect = spawnedObject.IsCoin
                    ? CreateIconMarker(mapRect, GetAppleSprite(), Color.white, 21f)
                    : CreateIconMarker(mapRect, GetBombSprite(), Color.white, 21f);
                marker = markerRect.GetComponent<Image>();
                objectMarkers.Add(spawnedObject, marker);
            }

            SetMarkerPosition(marker.rectTransform, spawnedObject.transform.position);
        }

        List<SpawnedObjectHandler> removedObjects = null;
        foreach (KeyValuePair<SpawnedObjectHandler, Image> entry in objectMarkers)
        {
            if (entry.Key != null && activeObjects.Contains(entry.Key))
                continue;

            if (removedObjects == null)
                removedObjects = new List<SpawnedObjectHandler>();
            removedObjects.Add(entry.Key);
        }

        if (removedObjects == null)
            return;

        for (int i = 0; i < removedObjects.Count; i++)
        {
            Image marker = objectMarkers[removedObjects[i]];
            if (marker != null)
                Destroy(marker.gameObject);
            objectMarkers.Remove(removedObjects[i]);
        }
    }

    private void RefreshSnakeMarkers()
    {
        IReadOnlyList<EnemySnake> enemies = EnemySnake.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemySnake enemy = enemies[i];
            if (enemy == null)
                continue;

            if (!snakeMarkers.TryGetValue(enemy, out Image marker))
            {
                RectTransform markerRect = CreateIconMarker(
                    mapRect, GetArrowSprite(), new Color(1f, 0.66f, 0.25f), 19f);
                marker = markerRect.GetComponent<Image>();
                snakeMarkers.Add(enemy, marker);
            }

            SetMarkerPosition(marker.rectTransform, enemy.transform.position);
            marker.rectTransform.localEulerAngles =
                new Vector3(0f, 0f, -enemy.transform.eulerAngles.y);
        }

        List<EnemySnake> removed = null;
        foreach (KeyValuePair<EnemySnake, Image> entry in snakeMarkers)
        {
            if (entry.Key != null && enemies.Contains(entry.Key))
                continue;
            if (removed == null)
                removed = new List<EnemySnake>();
            removed.Add(entry.Key);
        }

        if (removed == null)
            return;

        for (int i = 0; i < removed.Count; i++)
        {
            Image marker = snakeMarkers[removed[i]];
            if (marker != null)
                Destroy(marker.gameObject);
            snakeMarkers.Remove(removed[i]);
        }
    }

    private void SetMarkerPosition(RectTransform marker, Vector3 worldPosition)
    {
        Vector3 offset = worldPosition - player.transform.position;
        Vector2 normalizedPosition = new Vector2(
            offset.x / RadarRange,
            offset.z / RadarRange);
        float furthestAxis = Mathf.Max(
            Mathf.Abs(normalizedPosition.x),
            Mathf.Abs(normalizedPosition.y));
        if (furthestAxis > 1f)
            normalizedPosition /= furthestAxis;

        marker.anchoredPosition = new Vector2(
            normalizedPosition.x * MapSize * 0.5f,
            normalizedPosition.y * MapSize * 0.5f);
    }

    private static void CreateGridLine(RectTransform parent, bool vertical)
    {
        RectTransform line = CreateRect(vertical ? "Vertical Grid Line" : "Horizontal Grid Line", parent);
        line.anchorMin = new Vector2(0.5f, 0.5f);
        line.anchorMax = new Vector2(0.5f, 0.5f);
        line.sizeDelta = vertical ? new Vector2(1f, MapSize) : new Vector2(MapSize, 1f);
        SetImage(line.gameObject, new Color(1f, 1f, 1f, 0.12f));
    }

    private static RectTransform CreateMarker(RectTransform parent, Color color, float size)
    {
        RectTransform marker = CreateRect("Map Marker", parent);
        marker.anchorMin = new Vector2(0.5f, 0.5f);
        marker.anchorMax = new Vector2(0.5f, 0.5f);
        marker.sizeDelta = new Vector2(size, size);
        SetImage(marker.gameObject, color);
        return marker;
    }

    private static RectTransform CreateIconMarker(
        RectTransform parent, Sprite sprite, Color color, float size)
    {
        RectTransform marker = CreateMarker(parent, color, size);
        Image image = marker.GetComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = true;
        image.color = color;
        return marker;
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject element = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        element.transform.SetParent(parent, false);
        return element.GetComponent<RectTransform>();
    }

    private static void SetImage(GameObject element, Color color)
    {
        Image image = element.GetComponent<Image>();
        if (whiteSprite == null)
        {
            whiteSprite = Sprite.Create(Texture2D.whiteTexture,
                new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
        }

        image.sprite = whiteSprite;
        image.color = color;
        image.raycastTarget = false;
    }

    private static Sprite GetAppleSprite()
    {
        if (appleSprite == null)
            appleSprite = CreateIconSprite(false);
        return appleSprite;
    }

    private static Sprite GetBombSprite()
    {
        if (bombSprite == null)
            bombSprite = CreateIconSprite(true);
        return bombSprite;
    }

    private static Sprite GetArrowSprite()
    {
        if (arrowSprite == null)
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size * 2f - 1f;
                float ny = (y + 0.5f) / size * 2f - 1f;
                float halfWidth = Mathf.Lerp(0.48f, 0.06f, Mathf.Clamp01((ny + 0.55f) / 1.5f));
                texture.SetPixel(x, y, ny > -0.65f && Mathf.Abs(nx) <= halfWidth
                    ? Color.white : Color.clear);
            }
            texture.Apply();
            arrowSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f), size);
        }
        return arrowSprite;
    }

    private static Sprite CreateIconSprite(bool bomb)
    {
        const int size = 48;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float px = ((x + 0.5f) / size - 0.5f) * 2f;
            float py = ((y + 0.5f) / size - 0.5f) * 2f;
            Color color = Color.clear;
            if (bomb)
            {
                float bodyDistance = px * px + (py + 0.12f) * (py + 0.12f);
                bool fuse = DistanceToSegment(px, py, 0.18f, 0.28f, 0.36f, 0.52f) < 0.07f;
                bool spark = Mathf.Abs(px - 0.39f) < 0.08f && py > 0.48f && py < 0.68f;
                if (bodyDistance < 0.31f)
                    color = bodyDistance > 0.25f ? new Color(0.04f, 0.055f, 0.065f) :
                        new Color(0.14f, 0.18f, 0.2f);
                if (fuse)
                    color = new Color(0.83f, 0.56f, 0.25f);
                if (spark)
                    color = new Color(1f, 0.86f, 0.26f);
                if (bodyDistance >= 0.31f && bodyDistance < 0.38f)
                    color = new Color(0.025f, 0.03f, 0.035f);
            }
            else
            {
                bool body = IsAppleBody(px, py);
                bool outline = IsAppleBody(px * 1.13f, py * 1.13f);
                bool leaf = IsEllipse(px, py, 0.23f, 0.62f, 0.21f, 0.09f);
                bool stem = DistanceToSegment(px, py, 0f, 0.37f, 0.04f, 0.65f) < 0.045f;
                if (outline)
                    color = body ? new Color(0.88f, 0.12f, 0.12f) : new Color(0.045f, 0.055f, 0.045f);
                if (body)
                    color = px < -0.2f ? new Color(1f, 0.3f, 0.25f) : new Color(0.91f, 0.12f, 0.13f);
                if (stem)
                    color = new Color(0.39f, 0.22f, 0.1f);
                if (leaf)
                    color = new Color(0.2f, 0.78f, 0.28f);
            }
            texture.SetPixel(x, y, color);
        }
        texture.Apply();
        return Sprite.Create(texture, new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f), size);
    }

    private static bool IsAppleBody(float x, float y)
    {
        bool lobes = IsEllipse(x, y, -0.17f, -0.03f, 0.3f, 0.39f) ||
            IsEllipse(x, y, 0.17f, -0.03f, 0.3f, 0.39f) ||
            IsEllipse(x, y, 0f, -0.22f, 0.33f, 0.3f);
        return lobes && !(Mathf.Abs(x) < 0.09f && y > 0.28f);
    }

    private static bool IsEllipse(float x, float y, float centerX, float centerY, float radiusX, float radiusY)
    {
        float dx = (x - centerX) / radiusX;
        float dy = (y - centerY) / radiusY;
        return dx * dx + dy * dy <= 1f;
    }

    private static float DistanceToSegment(float x, float y, float startX, float startY, float endX, float endY)
    {
        float dx = endX - startX;
        float dy = endY - startY;
        float t = Mathf.Clamp01(((x - startX) * dx + (y - startY) * dy) / (dx * dx + dy * dy));
        return Vector2.Distance(new Vector2(x, y), new Vector2(startX + t * dx, startY + t * dy));
    }

}
