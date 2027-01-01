using UnityEngine;
using UnityEngine.Rendering;

public sealed class RainSpawner : MonoBehaviour
{
    private const int GridSize = 5;
    private const int RimSides = 12;
    private const float CellSize = 5.5f;
    private const int PatchCount = GridSize * GridSize;
    private const int Stride = RimSides + 1;

    [SerializeField, Range(0, 800)] private int rainAmount = 500;
    [SerializeField, Min(1f)] private float fallSpeed = 20f;
    [SerializeField, Min(2f)] private float spawnHeight = 13f;
    [SerializeField, Min(0f)] private float windStrength = 2.2f;
    [SerializeField, Min(0f)] private float gustStrength = 2f;
    [SerializeField, Range(0f, 1f)] private float snowPatchChance = 0.72f;

    private readonly Vector2Int[] cellOrder = new Vector2Int[PatchCount];
    private readonly Vector2Int[] cellKeys = new Vector2Int[PatchCount];
    private readonly bool[] occupied = new bool[PatchCount];
    private readonly Vector3[] vertices = new Vector3[PatchCount * Stride];
    private readonly Vector2[] uv = new Vector2[PatchCount * Stride];
    private readonly Vector2[] rippleSeeds = new Vector2[PatchCount * Stride];
    private readonly Vector2Int[] snowCellKeys = new Vector2Int[PatchCount];
    private readonly bool[] snowOccupied = new bool[PatchCount];
    private readonly Vector3[] snowVertices = new Vector3[PatchCount * Stride];
    private readonly Vector2[] snowUv = new Vector2[PatchCount * Stride];
    private readonly Color[] snowColors = new Color[PatchCount * Stride];
    private Transform player;
    private PlayArea area;
    private ParticleSystem rain;
    private MeshFilter puddles;
    private MeshRenderer waterRenderer;
    private MeshFilter snowPatches;
    private MeshRenderer snowRenderer;
    private Mesh mesh;
    private Mesh snowMesh;
    private Material rainMaterial;
    private Material waterMaterial;
    private Material snowMaterial;
    private WindZone windZone;
    private Vector2Int center;
    private int nextCell;
    private int nextSnowCell;
    private float wetness;

    private void Start()
    {
        player = FindFirstObjectByType<playerscript>()?.transform;
        if (player == null || rainAmount <= 0)
        {
            enabled = false;
            return;
        }
        area = PlayArea.EnsureExists();
        CreateRain();
        CreatePuddles();
        CreateSnowPatches();
        center = CellAt(player.position);
        UpdateWind();
        rain.Play();
    }

    private void CreateRain()
    {
        var emitter = new GameObject("Rain Streaks");
        emitter.transform.SetParent(transform, false);
        emitter.transform.SetPositionAndRotation(player.position + Vector3.up * spawnHeight, Quaternion.identity);
        rain = emitter.AddComponent<ParticleSystem>();
        rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = rain.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = rainAmount;
        main.startLifetime = (spawnHeight + 6f) / fallSpeed;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.032f, 0.056f);
        main.startColor = new Color(0.72f, 0.83f, 0.94f, 0.78f);
        var shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(30f, 0.15f, 30f);
        var velocity = rain.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = 0f;
        velocity.y = -fallSpeed;
        velocity.z = 0f;
        var emission = rain.emission;
        emission.rateOverTime = rainAmount / main.startLifetime.constant;
        var collision = rain.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.quality = ParticleSystemCollisionQuality.Medium;
        collision.enableDynamicColliders = false;
        collision.lifetimeLoss = 1f;
        collision.bounce = 0f;
        collision.sendCollisionMessages = false;
        collision.voxelSize = 1f;
        var renderer = rain.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.035f;
        renderer.lengthScale = 2f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        rainMaterial = new Material(Resources.Load<Shader>("Weather/Rain Streaks"));
        renderer.sharedMaterial = rainMaterial;

        GameObject windObject = new GameObject("Weather Wind");
        windObject.transform.SetParent(transform, false);
        windZone = windObject.AddComponent<WindZone>();
        windZone.mode = WindZoneMode.Directional;
        windZone.windPulseFrequency = 0.25f;
    }

    private void CreatePuddles()
    {
        var surface = new GameObject("Rain Puddles", typeof(MeshFilter), typeof(MeshRenderer));
        surface.transform.SetParent(transform, false);
        puddles = surface.GetComponent<MeshFilter>();
        waterRenderer = surface.GetComponent<MeshRenderer>();
        waterRenderer.shadowCastingMode = ShadowCastingMode.Off;
        waterMaterial = new Material(Resources.Load<Shader>("Weather/Puddle Water"));
        waterMaterial.SetFloat("_Wetness", 0f);
        waterRenderer.sharedMaterial = waterMaterial;
        mesh = new Mesh { name = "Terrain Puddles" };
        mesh.MarkDynamic();
        puddles.sharedMesh = mesh;
        var triangles = new int[PatchCount * RimSides * 3];
        int index = 0;
        for (int patch = 0; patch < PatchCount; patch++)
        {
            int first = patch * Stride;
            for (int j = 0; j < RimSides; j++)
            {
                float angle = j * (2f * Mathf.PI / RimSides);
                uv[first + j + 1] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                triangles[index++] = first;
                triangles[index++] = first + 1 + (j + 1) % RimSides;
                triangles[index++] = first + 1 + j;
            }
        }
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;

        // Fill the player's cell first, then the surrounding rings.
        int count = 0;
        for (int ring = 0; ring <= GridSize / 2; ring++)
            for (int z = -ring; z <= ring; z++)
                for (int x = -ring; x <= ring; x++)
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) == ring)
                        cellOrder[count++] = new Vector2Int(x, z);
    }

    private void CreateSnowPatches()
    {
        var surface = new GameObject("Snow Patches", typeof(MeshFilter), typeof(MeshRenderer));
        surface.transform.SetParent(transform, false);
        snowPatches = surface.GetComponent<MeshFilter>();
        snowRenderer = surface.GetComponent<MeshRenderer>();
        snowRenderer.shadowCastingMode = ShadowCastingMode.Off;
        snowRenderer.receiveShadows = true;
        snowMaterial = new Material(Resources.Load<Shader>("Weather/Snow Patches"));
        snowRenderer.sharedMaterial = snowMaterial;
        snowMesh = new Mesh { name = "Terrain Snow Patches" };
        snowMesh.MarkDynamic();
        snowPatches.sharedMesh = snowMesh;

        var triangles = new int[PatchCount * RimSides * 3];
        int index = 0;
        for (int patch = 0; patch < PatchCount; patch++)
        {
            int first = patch * Stride;
            for (int j = 0; j < RimSides; j++)
            {
                float angle = j * (2f * Mathf.PI / RimSides);
                snowUv[first + j + 1] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                triangles[index++] = first;
                triangles[index++] = first + 1 + (j + 1) % RimSides;
                triangles[index++] = first + 1 + j;
            }
        }

        snowMesh.vertices = snowVertices;
        snowMesh.uv = snowUv;
        snowMesh.colors = snowColors;
        snowMesh.triangles = triangles;
    }

    private void LateUpdate()
    {
        if (player == null || Time.deltaTime <= 0f)
            return;
        rain.transform.position = player.position + Vector3.up * spawnHeight;
        UpdateWind();
        Vector2Int current = CellAt(player.position);
        if (current != center)
        {
            if ((current - center).sqrMagnitude >= GridSize * GridSize)
                rain.Clear();
            center = current;
            nextCell = 0;
            nextSnowCell = 0;
        }

        if (wetness < 1f)
        {
            wetness = Mathf.Min(1f, wetness + Time.deltaTime / 9f);
            waterMaterial.SetFloat("_Wetness", wetness);
        }
        while (nextCell < PatchCount)
        {
            Vector2Int cell = center + cellOrder[nextCell++];
            int slot = Wrap(cell.x) + GridSize * Wrap(cell.y);
            if (occupied[slot] && cellKeys[slot] == cell)
                continue;
            cellKeys[slot] = cell;
            occupied[slot] = true;
            FillPatch(slot, cell);
            mesh.vertices = vertices;
            mesh.uv2 = rippleSeeds;
            // Empty slots have degenerate triangles at the origin and need not expand the visible bounds.
            mesh.bounds = new Bounds(puddles.transform.InverseTransformPoint(player.position), new Vector3(44f, 36f, 44f));
            break;
        }

        while (nextSnowCell < PatchCount)
        {
            Vector2Int cell = center + cellOrder[nextSnowCell++];
            int slot = Wrap(cell.x) + GridSize * Wrap(cell.y);
            if (snowOccupied[slot] && snowCellKeys[slot] == cell)
                continue;
            snowCellKeys[slot] = cell;
            snowOccupied[slot] = true;
            FillSnowPatch(slot, cell);
            snowMesh.vertices = snowVertices;
            snowMesh.uv = snowUv;
            snowMesh.colors = snowColors;
            snowMesh.RecalculateNormals();
            snowMesh.bounds = new Bounds(
                snowPatches.transform.InverseTransformPoint(player.position),
                new Vector3(44f, 36f, 44f));
            break;
        }
    }

    private void UpdateWind()
    {
        float time = Time.time;
        float direction = Mathf.PerlinNoise(time * 0.025f, 0.37f) * Mathf.PI * 2f;
        float gust = Mathf.SmoothStep(0f, 1f, Mathf.PerlinNoise(0.19f, time * 0.16f));
        Vector3 windDirection = new Vector3(Mathf.Cos(direction), 0f, Mathf.Sin(direction));
        Vector3 velocity = windDirection * (windStrength + gustStrength * gust);

        var velocityModule = rain.velocityOverLifetime;
        velocityModule.x = velocity.x;
        velocityModule.y = -fallSpeed;
        velocityModule.z = velocity.z;

        windZone.transform.rotation = Quaternion.LookRotation(windDirection, Vector3.up);
        windZone.windMain = velocity.magnitude * 0.12f;
        windZone.windTurbulence = gust * 0.8f;
        windZone.windPulseMagnitude = 0.2f + gust * 0.45f;
    }

    private void FillSnowPatch(int slot, Vector2Int cell)
    {
        int first = slot * Stride;
        Vector3 localPlayer = snowPatches.transform.InverseTransformPoint(player.position);
        for (int i = first; i < first + Stride; i++)
        {
            snowVertices[i] = localPlayer;
            snowUv[i] = Vector2.zero;
        }

        if (Noise(cell, 30) > snowPatchChance)
            return;

        Vector3 candidate = new Vector3(
            (cell.x + Mathf.Lerp(0.18f, 0.82f, Noise(cell, 31))) * CellSize,
            player.position.y,
            (cell.y + Mathf.Lerp(0.18f, 0.82f, Noise(cell, 32))) * CellSize);
        if (!TryGround(candidate, out RaycastHit centerHit) || centerHit.normal.y < 0.72f)
            return;

        Vector3 origin = centerHit.point;
        Vector3 axis = Quaternion.Euler(0f, Noise(cell, 33) * 180f, 0f) * Vector3.right;
        Vector3 across = Vector3.Cross(axis, centerHit.normal).normalized;
        float width = Mathf.Lerp(1.15f, 2.35f, Noise(cell, 34));
        float depth = width * Mathf.Lerp(0.55f, 0.88f, Noise(cell, 35));
        var terrain = centerHit.collider as TerrainCollider;
        snowVertices[first] = snowPatches.transform.InverseTransformPoint(origin + centerHit.normal * 0.035f);

        for (int j = 1; j < Stride; j++)
        {
            float angle = (j - 1) * (2f * Mathf.PI / RimSides);
            float cosine = Mathf.Cos(angle);
            float sine = Mathf.Sin(angle);
            float variation = Mathf.Lerp(0.82f, 1.18f, Noise(cell, 40 + j));
            Vector3 point = origin + (axis * (cosine * width) + across * (sine * depth)) * variation;
            if (!FitRim(terrain, centerHit, ref point))
            {
                for (int i = first; i < first + Stride; i++)
                    snowVertices[i] = snowVertices[first];
                return;
            }

            snowVertices[first + j] = snowPatches.transform.InverseTransformPoint(point + centerHit.normal * 0.035f);
            snowUv[first + j] = new Vector2(cosine, sine) * variation;
        }

        Color patchColor = Color.Lerp(
            new Color(0.79f, 0.87f, 0.94f),
            new Color(0.98f, 0.99f, 1f),
            Noise(cell, 60));
        for (int i = first; i < first + Stride; i++)
            snowColors[i] = patchColor;
    }

    private void FillPatch(int slot, Vector2Int cell)
    {
        int first = slot * Stride;
        Vector3 localPlayer = puddles.transform.InverseTransformPoint(player.position);
        for (int i = first; i < first + Stride; i++)
            vertices[i] = localPlayer;
        RaycastHit best = default;
        for (int i = 0; i < 3; i++)
        {
            Vector3 candidate = new Vector3(
                (cell.x + Mathf.Lerp(0.24f, 0.76f, Noise(cell, i * 2))) * CellSize, player.position.y,
                (cell.y + Mathf.Lerp(0.24f, 0.76f, Noise(cell, i * 2 + 1))) * CellSize);
            if (TryGround(candidate, out RaycastHit hit) && hit.normal.y >= 0.94f &&
                (best.collider == null || hit.point.y < best.point.y))
                best = hit;
        }
        if (best.collider == null)
            return;

        Vector3 origin = best.point;
        Vector3 axis = Quaternion.Euler(0f, Noise(cell, 6) * 180f, 0f) * Vector3.right;
        Vector3 across = Vector3.Cross(axis, Vector3.up);
        float width = Mathf.Lerp(1.05f, 2.05f, Noise(cell, 7));
        float depth = width * Mathf.Lerp(0.43f, 0.78f, Noise(cell, 8));
        var terrain = best.collider as TerrainCollider;
        var seed = new Vector2(Noise(cell, 9), Noise(cell, 10));
        vertices[first] = puddles.transform.InverseTransformPoint(origin + Vector3.up * 0.025f);
        for (int j = 1; j < Stride; j++)
        {
            Vector2 disk = uv[first + j];
            float variation = Mathf.Lerp(0.79f, 1.14f, Noise(cell, 10 + j));
            Vector3 point = origin + (axis * (disk.x * width) + across * (disk.y * depth)) * variation;
            if (!FitRim(terrain, best, ref point))
            {
                for (int i = 1; i < Stride; i++)
                    vertices[first + i] = vertices[first];
                return;
            }
            vertices[first + j] = puddles.transform.InverseTransformPoint(point + Vector3.up * 0.025f);
        }
        for (int i = 0; i < Stride; i++)
            rippleSeeds[first + i] = seed;
    }

    private bool FitRim(TerrainCollider terrain, RaycastHit centerHit, ref Vector3 point)
    {
        float expected = centerHit.point.y - Vector3.Dot(centerHit.normal, point - centerHit.point) / centerHit.normal.y;
        if (terrain != null && terrain.terrainData != null)
        {
            Vector3 local = terrain.transform.InverseTransformPoint(point);
            TerrainData data = terrain.terrainData;
            float x = local.x / data.size.x;
            float z = local.z / data.size.z;
            if (x < 0f || x > 1f || z < 0f || z > 1f)
                return false;
            local.y = data.GetInterpolatedHeight(x, z);
            point = terrain.transform.TransformPoint(local);
        }
        else
        {
            if (!TryGround(point, out RaycastHit hit) || hit.collider != centerHit.collider)
                return false;
            point = hit.point;
        }
        return Mathf.Abs(point.y - expected) <= 0.12f;
    }

    private bool TryGround(Vector3 position, out RaycastHit hit)
    {
        return area.TryGetSurface(position, false, out hit) || area.TryGetSurface(position, true, out hit);
    }

    private static Vector2Int CellAt(Vector3 p) =>
        new Vector2Int(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize));

    private static int Wrap(int n) => (n % GridSize + GridSize) % GridSize;

    private static float Noise(Vector2Int cell, int salt)
    {
        unchecked
        {
            uint hash = (uint)cell.x * 73856093u ^ (uint)cell.y * 19349663u ^ (uint)(salt + 1) * 83492791u;
            hash = (hash ^ (hash >> 16)) * 2246822519u;
            return ((hash ^ (hash >> 13)) & 65535u) / 65535f;
        }
    }

    private void OnDisable()
    {
        if (rain != null)
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (waterRenderer != null)
            waterRenderer.enabled = false;
        if (snowRenderer != null)
            snowRenderer.enabled = false;
    }

    private void OnEnable()
    {
        if (rain != null)
            rain.Play();
        if (waterRenderer != null)
            waterRenderer.enabled = true;
        if (snowRenderer != null)
            snowRenderer.enabled = true;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (snowMesh != null) Destroy(snowMesh);
        if (rainMaterial != null) Destroy(rainMaterial);
        if (waterMaterial != null) Destroy(waterMaterial);
        if (snowMaterial != null) Destroy(snowMaterial);
    }
}
