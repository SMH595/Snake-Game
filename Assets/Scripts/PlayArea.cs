using UnityEngine;
using UnityEngine.Rendering;

public class PlayArea : MonoBehaviour
{
    public enum RoadMode
    {
        AnywhereOnTerrain,
        PaintedTerrainLayer,
        RoadColliders
    }

    private const float RaycastStartHeight = 10000f;
    private const float RaycastDistance = 20000f;
    private const float MinimumWalkableNormal = 0.5f;
    private const int FallbackHeightmapResolution = 257;
    private const int FallbackTextureResolution = 128;
    private const float FallbackTerrainSize = 1200f;
    private const float FallbackTerrainHeight = 160f;
    private readonly RaycastHit[] raycastHits = new RaycastHit[64];

    [SerializeField] private RoadMode roadMode = RoadMode.AnywhereOnTerrain;
    [SerializeField] private int roadTerrainLayerIndex;
    [SerializeField, Range(0f, 1f)] private float roadTextureThreshold = 0.25f;
    [SerializeField] private LayerMask roadLayers;

    private bool warnedAboutRoadSetup;
    private Terrain generatedTerrain;
    private TerrainData generatedTerrainData;
    private TerrainLayer generatedTerrainLayer;
    private Texture2D generatedTerrainTexture;
    private Material boundaryMaterial;

    public static PlayArea Instance { get; private set; }

    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        EnsureTerrainExists();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
        if (generatedTerrain != null)
            Destroy(generatedTerrain.gameObject);
        if (generatedTerrainData != null)
            Destroy(generatedTerrainData);
        if (generatedTerrainLayer != null)
            Destroy(generatedTerrainLayer);
        if (generatedTerrainTexture != null)
            Destroy(generatedTerrainTexture);
        if (boundaryMaterial != null)
            Destroy(boundaryMaterial);
    }

    public static PlayArea EnsureExists()
    {
        if (Instance != null)
        {
            Instance.EnsureTerrainExists();
            return Instance;
        }

        Instance = FindFirstObjectByType<PlayArea>();
        if (Instance != null)
        {
            Instance.EnsureTerrainExists();
            return Instance;
        }

        Instance = new GameObject("PlayArea").AddComponent<PlayArea>();
        Instance.EnsureTerrainExists();
        return Instance;
    }

    private void EnsureTerrainExists()
    {
        if (generatedTerrain != null || FindFirstObjectByType<Terrain>() != null)
            return;

        generatedTerrainData = new TerrainData
        {
            heightmapResolution = FallbackHeightmapResolution,
            size = new Vector3(FallbackTerrainSize, FallbackTerrainHeight, FallbackTerrainSize)
        };
        generatedTerrainData.SetHeights(0, 0, CreateFallbackHeights());
        generatedTerrainTexture = CreateFallbackTexture();
        generatedTerrainLayer = new TerrainLayer
        {
            diffuseTexture = generatedTerrainTexture,
            tileSize = new Vector2(42f, 42f)
        };
        generatedTerrainData.terrainLayers = new[] { generatedTerrainLayer };

        generatedTerrain = Terrain.CreateTerrainGameObject(generatedTerrainData)
            .GetComponent<Terrain>();
        generatedTerrain.name = "FPS Game Terrain";
        generatedTerrain.basemapDistance = 1500f;
        generatedTerrain.heightmapPixelError = 6f;
        CreateTerrainBoundary();
    }

    private static float[,] CreateFallbackHeights()
    {
        int resolution = FallbackHeightmapResolution;
        var heights = new float[resolution, resolution];
        for (int z = 0; z < resolution; z++)
        for (int x = 0; x < resolution; x++)
        {
            float u = x / (float)(resolution - 1);
            float v = z / (float)(resolution - 1);
            float broad = Mathf.PerlinNoise(u * 3.2f + 12.7f, v * 3.2f + 6.4f);
            float detail = Mathf.PerlinNoise(u * 11.5f + 3.1f, v * 11.5f + 19.8f);
            heights[z, x] = 0.22f + (broad - 0.5f) * 0.16f + (detail - 0.5f) * 0.025f;
        }
        return heights;
    }

    private static Texture2D CreateFallbackTexture()
    {
        var texture = new Texture2D(
            FallbackTextureResolution,
            FallbackTextureResolution,
            TextureFormat.RGB24,
            true);
        texture.name = "FPS Game Terrain Texture";
        texture.wrapMode = TextureWrapMode.Repeat;
        for (int y = 0; y < FallbackTextureResolution; y++)
        for (int x = 0; x < FallbackTextureResolution; x++)
        {
            float noise = Mathf.PerlinNoise(x * 0.085f + 17f, y * 0.085f + 31f);
            float fleck = Mathf.PerlinNoise(x * 0.42f + 9f, y * 0.42f + 4f);
            Color grass = Color.Lerp(
                new Color(0.13f, 0.25f, 0.12f),
                new Color(0.28f, 0.39f, 0.18f),
                noise);
            Color soil = new Color(0.32f, 0.29f, 0.2f);
            Color ground = Color.Lerp(grass, soil, Mathf.SmoothStep(0.74f, 0.95f, fleck) * 0.42f);
            texture.SetPixel(x, y, ground);
        }
        texture.Apply(true, false);
        return texture;
    }

    private void CreateTerrainBoundary()
    {
        if (generatedTerrain == null)
            return;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            Debug.LogError("Could not find a shader for the visible terrain boundary.", this);
            return;
        }

        boundaryMaterial = new Material(shader);
        Color boundaryColor = new Color(1f, 0.68f, 0.18f, 1f);
        if (boundaryMaterial.HasProperty("_BaseColor"))
            boundaryMaterial.SetColor("_BaseColor", boundaryColor);
        if (boundaryMaterial.HasProperty("_Color"))
            boundaryMaterial.SetColor("_Color", boundaryColor);

        Vector3 origin = generatedTerrain.transform.position;
        Vector3 size = generatedTerrain.terrainData.size;
        GameObject boundary = new GameObject("Visible Terrain Boundary");
        boundary.transform.SetParent(transform, true);
        const int samplesPerSide = 32;
        var points = new Vector3[samplesPerSide * 4 + 1];
        for (int i = 0; i < points.Length - 1; i++)
        {
            int side = i / samplesPerSide;
            float t = (i % samplesPerSide) / (float)samplesPerSide;
            Vector3 point;
            switch (side)
            {
                case 0:
                    point = new Vector3(origin.x + size.x * t, 0f, origin.z);
                    break;
                case 1:
                    point = new Vector3(origin.x + size.x, 0f, origin.z + size.z * t);
                    break;
                case 2:
                    point = new Vector3(origin.x + size.x * (1f - t), 0f, origin.z + size.z);
                    break;
                default:
                    point = new Vector3(origin.x, 0f, origin.z + size.z * (1f - t));
                    break;
            }
            point.y = generatedTerrain.SampleHeight(point) + origin.y + 0.8f;
            points[i] = point;
        }
        points[points.Length - 1] = points[0];

        LineRenderer line = boundary.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.loop = false;
        line.positionCount = points.Length;
        line.SetPositions(points);
        line.startWidth = 1.5f;
        line.endWidth = 1.5f;
        line.sharedMaterial = boundaryMaterial;
        line.startColor = boundaryColor;
        line.endColor = boundaryColor;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
    }

    public bool TryGetSurface(Vector3 position, bool requireRoad, out RaycastHit surface)
    {
        int layerMask = requireRoad && roadMode == RoadMode.RoadColliders
            ? roadLayers.value
            : Physics.DefaultRaycastLayers;

        if (layerMask == 0)
        {
            WarnAboutRoadSetup("Road Colliders mode is selected, but no Road Layers are assigned.");
            surface = default;
            return false;
        }

        Vector3 origin = position + Vector3.up * RaycastStartHeight;
        int hitCount = Physics.RaycastNonAlloc(
            origin,
            Vector3.down,
            raycastHits,
            RaycastDistance,
            layerMask,
            QueryTriggerInteraction.Ignore);

        RaycastHit[] hits = raycastHits;
        if (hitCount == raycastHits.Length)
        {
            hits = Physics.RaycastAll(
                origin,
                Vector3.down,
                RaycastDistance,
                layerMask,
                QueryTriggerInteraction.Ignore);
            hitCount = hits.Length;
        }

        float nearestDistance = float.PositiveInfinity;
        surface = default;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = hits[i];
            if (!IsUsableHit(hit) || hit.distance >= nearestDistance)
                continue;

            if (requireRoad && !IsRoad(hit))
                continue;

            if (!requireRoad && !(hit.collider is TerrainCollider))
                continue;

            nearestDistance = hit.distance;
            surface = hit;
        }

        return nearestDistance < float.PositiveInfinity;
    }

    public bool TryGetSurfaceAlongRay(Ray ray, out RaycastHit surface)
    {
        int hitCount = Physics.RaycastNonAlloc(
            ray,
            raycastHits,
            RaycastDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        RaycastHit[] hits = raycastHits;
        if (hitCount == raycastHits.Length)
        {
            hits = Physics.RaycastAll(
                ray,
                RaycastDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            hitCount = hits.Length;
        }

        float nearestDistance = float.PositiveInfinity;
        surface = default;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.distance >= nearestDistance ||
                !IsUsableHit(hit) ||
                !IsTerrainOrRoadCollider(hit.collider))
                continue;

            nearestDistance = hit.distance;
            surface = hit;
        }

        return nearestDistance < float.PositiveInfinity;
    }

    public bool IsTerrainOrRoadCollider(Collider collider)
    {
        if (collider == null)
            return false;

        if (collider is TerrainCollider)
            return true;

        return roadMode == RoadMode.RoadColliders &&
               (roadLayers.value & (1 << collider.gameObject.layer)) != 0;
    }

    private bool IsUsableHit(RaycastHit hit)
    {
        Collider hitCollider = hit.collider;
        return hitCollider != null &&
               hit.normal.y >= MinimumWalkableNormal &&
               hitCollider.GetComponentInParent<playerscript>() == null &&
               hitCollider.GetComponentInParent<SpawnedObjectHandler>() == null;
    }

    private bool IsRoad(RaycastHit hit)
    {
        switch (roadMode)
        {
            case RoadMode.AnywhereOnTerrain:
                return hit.collider is TerrainCollider;

            case RoadMode.PaintedTerrainLayer:
                return IsPaintedRoad(hit);

            case RoadMode.RoadColliders:
                return (roadLayers.value & (1 << hit.collider.gameObject.layer)) != 0;

            default:
                return false;
        }
    }

    private bool IsPaintedRoad(RaycastHit hit)
    {
        TerrainCollider terrainCollider = hit.collider as TerrainCollider;
        Terrain terrain = terrainCollider != null ? terrainCollider.GetComponent<Terrain>() : null;
        TerrainData terrainData = terrainCollider != null ? terrainCollider.terrainData : null;
        if (terrain == null || terrainData == null)
            return false;

        TerrainLayer[] terrainLayers = terrainData.terrainLayers;
        if (roadTerrainLayerIndex < 0 || roadTerrainLayerIndex >= terrainLayers.Length)
        {
            WarnAboutRoadSetup(
                $"Road Terrain Layer Index {roadTerrainLayerIndex} is outside the terrain's layer list.");
            return false;
        }

        Vector3 localPosition = hit.point - terrain.transform.position;
        int alphamapResolution = terrainData.alphamapResolution;
        int mapX = Mathf.Clamp(
            Mathf.FloorToInt(localPosition.x / terrainData.size.x * alphamapResolution),
            0,
            alphamapResolution - 1);
        int mapZ = Mathf.Clamp(
            Mathf.FloorToInt(localPosition.z / terrainData.size.z * alphamapResolution),
            0,
            alphamapResolution - 1);
        float[,,] weights = terrainData.GetAlphamaps(mapX, mapZ, 1, 1);

        return weights[0, 0, roadTerrainLayerIndex] >= roadTextureThreshold;
    }

    private void WarnAboutRoadSetup(string message)
    {
        if (warnedAboutRoadSetup)
            return;

        warnedAboutRoadSetup = true;
        Debug.LogWarning(message, this);
    }
}
