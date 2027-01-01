using System.Collections.Generic;
using UnityEngine;

public class Spawner : MonoBehaviour
{
    public static Spawner Instance { get; private set; }

    [Header("Prefabs")]
    public GameObject coin;
    public GameObject hazard;

    [Header("Terrain Spawn Settings")]
    [SerializeField] private int maxCoins = 1;
    [SerializeField] private float gridY = 0.5f;
    [SerializeField] private float minSpawnDistance = 4f;
    [SerializeField] private float maxSpawnDistance = 20f;
    [SerializeField] private int spawnAttempts = 50;

    [Header("Hazards (Optional)")]
    [SerializeField] private bool spawnHazards = true;
    [SerializeField] private float hazardInterval = 6f;
    [SerializeField] private float hazardSpawnHeight = 6f;

    private readonly List<GameObject> activeCoins = new List<GameObject>();
    private playerscript player;
    private PlayArea playArea;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        player = FindFirstObjectByType<playerscript>();
        playArea = PlayArea.EnsureExists();
        SpawnEnemySnakes();

        if (coin == null)
        {
            Debug.LogError("Assign Coin prefab to Spawner!", this);
            enabled = false;
            return;
        }

        // Spawn initial coins on the terrain - coins DO NOT despawn!
        EnsureCoinsSpawned();

        if (spawnHazards && hazard != null)
        {
            InvokeRepeating(nameof(SpawnHazard), hazardInterval, hazardInterval);
        }
    }

    public void EnsureCoinsSpawned()
    {
        // Clean null references
        activeCoins.RemoveAll(c => c == null);

        while (activeCoins.Count < maxCoins)
        {
            if (!TrySpawnCoin())
                break;
        }
    }

    private void SpawnEnemySnakes()
    {
        if (player == null)
            player = FindFirstObjectByType<playerscript>();
        if (player == null || !EnemySnake.TrySpawnPair(transform, player, playArea))
            Invoke(nameof(SpawnEnemySnakes), 3f);
    }

    public void OnCoinCollected(GameObject coinObj)
    {
        activeCoins.Remove(coinObj);
        // Immediately spawn replacement coin in random place on grid
        EnsureCoinsSpawned();
    }

    public void SpawnCoinOnGrid()
    {
        TrySpawnCoin();
    }

    private bool TrySpawnCoin()
    {
        if (coin == null)
            return false;

        if (!TryGetRandomTerrainPosition(out Vector3 surfacePosition))
        {
            Debug.LogWarning("Could not find a clear terrain position near the player for a coin.", this);
            return false;
        }

        Vector3 coinPosition = surfacePosition + Vector3.up * gridY;
        GameObject spawnedCoin = Instantiate(coin, coinPosition, Quaternion.identity);
        spawnedCoin.name = "Apple";

        // Configure physics: kinematic so it sits on grid and doesn't fall/slide
        Rigidbody rb = spawnedCoin.GetComponent<Rigidbody>();
        if (rb == null)
            rb = spawnedCoin.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        // Configure collider as trigger for smooth collection
        Collider col = spawnedCoin.GetComponent<Collider>();
        if (col == null)
            col = spawnedCoin.AddComponent<SphereCollider>();
        col.isTrigger = true;
        FitSphereColliderToVisual(col, spawnedCoin, 0.08f);

        // Handler to manage collection and minimap tracking
        SpawnedObjectHandler handler = spawnedCoin.GetComponent<SpawnedObjectHandler>();
        if (handler == null)
            handler = spawnedCoin.AddComponent<SpawnedObjectHandler>();
        handler.Setup(true, this);

        // NOTE: No Destroy(spawnedCoin, lifetime) — coins NEVER despawn!
        activeCoins.Add(spawnedCoin);
        Debug.Log($"Apple spawned on terrain at {coinPosition}");
        return true;
    }

    private void SpawnHazard()
    {
        if (hazard == null)
            return;

        if (!TryGetRandomTerrainPosition(out Vector3 surfacePosition))
        {
            Debug.LogWarning("Could not find a clear terrain position near the player for a hazard.", this);
            return;
        }

        Vector3 randomPosition = surfacePosition + Vector3.up * hazardSpawnHeight;

        GameObject spawnedHazard = Instantiate(hazard, randomPosition, Quaternion.identity);

        Collider col = spawnedHazard.GetComponent<Collider>();
        if (col == null)
            col = spawnedHazard.AddComponent<SphereCollider>();
        col.isTrigger = false;
        FitSphereColliderToVisual(col, spawnedHazard, 0.08f);

        Rigidbody rb = spawnedHazard.GetComponent<Rigidbody>();
        if (rb == null)
            rb = spawnedHazard.AddComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.useGravity = true;

        SpawnedObjectHandler handler = spawnedHazard.GetComponent<SpawnedObjectHandler>();
        if (handler == null)
            handler = spawnedHazard.AddComponent<SpawnedObjectHandler>();
        handler.Setup(false, this);

        Debug.Log("☠️ A Hazard Spawned!");
    }

    private static void FitSphereColliderToVisual(Collider collider, GameObject spawnedObject, float padding)
    {
        SphereCollider sphere = collider as SphereCollider;
        if (sphere == null)
            return;

        Renderer[] renderers = spawnedObject.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;

        Bounds visualBounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            visualBounds.Encapsulate(renderers[i].bounds);

        Vector3 scale = spawnedObject.transform.lossyScale;
        float largestScale = Mathf.Max(
            Mathf.Abs(scale.x),
            Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        if (largestScale <= 0.001f)
            return;

        sphere.center = spawnedObject.transform.InverseTransformPoint(visualBounds.center);
        sphere.radius = (Mathf.Max(visualBounds.extents.x,
            Mathf.Max(visualBounds.extents.y, visualBounds.extents.z)) + padding) / largestScale;
    }

    private bool TryGetRandomTerrainPosition(out Vector3 surfacePosition)
    {
        if (player == null)
            player = FindFirstObjectByType<playerscript>();

        Vector3 center = player != null ? player.transform.position : transform.position;

        for (int attempt = 0; attempt < spawnAttempts; attempt++)
        {
            Vector2 direction = Random.insideUnitCircle.normalized;
            float distance = Random.Range(minSpawnDistance, maxSpawnDistance);
            Vector3 candidate = new Vector3(
                center.x + direction.x * distance,
                center.y,
                center.z + direction.y * distance);
            if (!playArea.TryGetSurface(candidate, true, out RaycastHit surface))
                continue;
            surfacePosition = surface.point;

            // Don't spawn on or right in front of player
            if (player != null && Vector3.Distance(surfacePosition, player.transform.position) < 1.5f)
                continue;

            // Don't spawn inside body segments
            if (player != null && player.BodySegments != null)
            {
                bool insideSegment = false;
                for (int s = 0; s < player.BodySegments.Count; s++)
                {
                    if (player.BodySegments[s] != null && Vector3.Distance(surfacePosition, player.BodySegments[s].position) < 1f)
                    {
                        insideSegment = true;
                        break;
                    }
                }
                if (insideSegment)
                    continue;
            }

            // Don't spawn on top of an existing coin
            bool tooCloseToCoin = false;
            for (int i = 0; i < activeCoins.Count; i++)
            {
                if (activeCoins[i] != null && Vector3.Distance(surfacePosition, activeCoins[i].transform.position) < 0.8f)
                {
                    tooCloseToCoin = true;
                    break;
                }
            }
            if (tooCloseToCoin)
                continue;

            return true;
        }

        surfacePosition = Vector3.zero;
        return false;
    }
}

public class SpawnedObjectHandler : MonoBehaviour
{
    private static readonly List<SpawnedObjectHandler> activeObjects =
        new List<SpawnedObjectHandler>();

    private bool isCoin;
    private bool collected;
    private Spawner spawner;

    public static IReadOnlyList<SpawnedObjectHandler> ActiveObjects => activeObjects;
    public bool IsCoin => isCoin;

    private void OnEnable()
    {
        activeObjects.Add(this);
    }

    private void OnDisable()
    {
        activeObjects.Remove(this);
    }

    public void Setup(bool coin, Spawner parentSpawner = null)
    {
        isCoin = coin;
        spawner = parentSpawner != null ? parentSpawner : Spawner.Instance;
    }

    private void Update()
    {
        if (isCoin)
        {
            // Gentle continuous coin spin
            transform.Rotate(Vector3.up * 90f * Time.deltaTime, Space.World);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        CheckInteraction(other.gameObject);
    }

    private void OnCollisionEnter(Collision collision)
    {
        CheckInteraction(collision.gameObject);
    }

    private void CheckInteraction(GameObject hitObject)
    {
        if (collected)
            return;

        playerscript player = hitObject.GetComponentInParent<playerscript>();
        if (player == null && !isCoin)
        {
            SnakeBodySegment bodySegment = hitObject.GetComponentInParent<SnakeBodySegment>();
            if (bodySegment != null)
                player = bodySegment.Owner;
        }

        if (player == null)
            return;

        collected = true;

        if (isCoin)
        {
            Debug.Log("APPLE COLLECTED!");
            player.CollectCoin();
            if (spawner != null)
            {
                spawner.OnCoinCollected(gameObject);
            }
            Destroy(gameObject);
        }
        else
        {
            player.LoseLife();
            Destroy(gameObject);
        }
    }
}
