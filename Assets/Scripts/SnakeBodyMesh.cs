using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class SnakeBodyMesh
{
    public const float LengthPerPickup = 0.9f;

    private const float StartingLength = 1.15f;
    private const float PathSpacing = 0.11f;
    private const float RingSpacing = 0.095f;
    private const float BendSmoothing = 0.7f;
    private const float SkinTileLength = 4.2f;
    private const int Sides = 24;
    private const int RingStride = Sides + 1;

    private struct PathSample
    {
        public double Distance;
        public Vector3 Ground;
        public Vector3 Up;

        public PathSample(double distance, Vector3 ground, Vector3 up)
        {
            Distance = distance;
            Ground = ground;
            Up = up;
        }

        public static PathSample Interpolate(PathSample a, PathSample b, double distance)
        {
            float t = (float)((distance - a.Distance) / (b.Distance - a.Distance));
            return new PathSample(
                distance, Vector3.Lerp(a.Ground, b.Ground, t), Vector3.Slerp(a.Up, b.Up, t));
        }
    }

    private struct Ring
    {
        public Vector3 Center;
        public Vector3 Up;
        public float Radius;
    }

    private readonly List<PathSample> path = new List<PathSample>();
    private readonly List<Ring> rings = new List<Ring>();
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Vector3> normals = new List<Vector3>();
    private readonly List<Vector4> tangents = new List<Vector4>();
    private readonly List<Vector2> uv = new List<Vector2>();
    private readonly List<int> indices = new List<int>();
    private readonly Vector2[] crossSection = new Vector2[RingStride];
    private readonly Mesh mesh;
    private readonly Transform root;
    private readonly float radius;
    private readonly float growthDuration;

    private PathSample head;
    private float length = StartingLength;
    private float growthStart = StartingLength;
    private float growthTarget = StartingLength;
    private float growthElapsed;
    private float ringStep;
    private int oldestSample;
    private int indexedRingCount;

    public SnakeBodyMesh(Transform parent, Material material, float diameter, float growthDuration)
    {
        radius = Mathf.Clamp(diameter, 0.52f, 0.62f) * 0.5f;
        this.growthDuration = Mathf.Max(0.01f, growthDuration);

        var body = new GameObject("Continuous Snake Body", typeof(MeshFilter), typeof(MeshRenderer));
        root = body.transform;
        root.SetParent(parent, false);
        body.GetComponent<MeshRenderer>().sharedMaterial = material;
        mesh = new Mesh { name = "Snake Body Tube" };
        mesh.MarkDynamic();
        body.GetComponent<MeshFilter>().sharedMesh = mesh;

        for (int side = 0; side < Sides; side++)
        {
            float angle = side * (2f * Mathf.PI / Sides);
            crossSection[side] = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
        }
        crossSection[Sides] = crossSection[0];
    }

    public void ResetPath(PlayArea playArea, Vector3 position, Vector3 forward, Vector3 up, float clearance)
    {
        path.Clear();
        oldestSample = 0;
        length = growthTarget;
        growthStart = length;
        growthElapsed = growthDuration;

        Vector3 ground = position - up * clearance;
        int sampleCount = Mathf.CeilToInt((length + BendSmoothing + 2f * LengthPerPickup) / PathSpacing);
        for (int i = sampleCount; i > 0; i--)
        {
            float distance = i * PathSpacing;
            Vector3 groundGuess = ground - forward * distance;
            PathSample sample = new PathSample(-distance, groundGuess, up);
            if (playArea.TryGetSurface(groundGuess, false, out RaycastHit surface))
                sample = new PathSample(-distance, surface.point, surface.normal);
            path.Add(sample);
        }

        head = new PathSample(0d, ground, up);
        path.Add(head);
    }

    public void Record(Vector3 position, Vector3 up, float clearance)
    {
        Vector3 ground = position - up * clearance;
        PathSample nextHead = new PathSample(head.Distance + Vector3.Distance(head.Ground, ground), ground, up);
        double nextDistance = path[path.Count - 1].Distance + PathSpacing;
        while (nextDistance <= nextHead.Distance)
        {
            path.Add(PathSample.Interpolate(head, nextHead, nextDistance));
            nextDistance += PathSpacing;
        }
        head = nextHead;

        double cutoff = head.Distance - Mathf.Max(length, growthTarget) - BendSmoothing - 2f * LengthPerPickup;
        while (oldestSample + 1 < path.Count && path[oldestSample + 1].Distance < cutoff)
            oldestSample++;
        if (oldestSample >= 128)
        {
            path.RemoveRange(0, oldestSample);
            oldestSample = 0;
        }
    }

    public void SetSegmentCount(int count)
    {
        growthStart = length;
        growthTarget = StartingLength + count * LengthPerPickup;
        growthElapsed = 0f;
    }

    public void Update(float deltaTime, float headClearance, IReadOnlyList<Transform> segments)
    {
        growthElapsed = Mathf.Min(growthElapsed + deltaTime, growthDuration);
        length = Mathf.SmoothStep(growthStart, growthTarget, growthElapsed / growthDuration);

        BuildRings(headClearance);
        WriteMesh();
        UpdateHitboxes(segments);
    }

    private int FindEarlierSample(double distance)
    {
        int lower = oldestSample;
        int upper = path.Count - 1;
        if (distance >= path[upper].Distance)
            return upper;

        while (upper - lower > 1)
        {
            int middle = (lower + upper) / 2;
            if (path[middle].Distance <= distance)
                lower = middle;
            else
                upper = middle;
        }

        return lower;
    }

    private PathSample ReadPath(double distance, int earlierIndex)
    {
        PathSample earlier = path[earlierIndex];
        if (distance < earlier.Distance)
        {
            // Several simultaneous pickups can extend the tail beyond the recorded history.
            Vector3 direction = (path[earlierIndex + 1].Ground - earlier.Ground).normalized;
            return new PathSample(distance, earlier.Ground + direction * (float)(distance - earlier.Distance), earlier.Up);
        }

        PathSample later = earlierIndex + 1 < path.Count ? path[earlierIndex + 1] : head;
        return later.Distance > earlier.Distance ? PathSample.Interpolate(earlier, later, distance) : earlier;
    }

    private Vector3 GetBendOffset(PathSample sample, float distanceBehindHead, out Vector3 forward)
    {
        float width = Mathf.Min(distanceBehindHead, BendSmoothing);
        if (width < 0.001f)
        {
            forward = root.forward;
            return Vector3.zero;
        }

        double start = sample.Distance - width;
        double end = sample.Distance + width;
        int earlier = FindEarlierSample(start);
        PathSample first = ReadPath(start, earlier);
        PathSample last = ReadPath(end, FindEarlierSample(end));
        PathSample previous = first;
        Vector3 integral = Vector3.zero;
        Vector3 twiceOrigin = sample.Ground * 2f;
        int index = earlier + 1;
        if (path[earlier].Distance > start)
            index = earlier;

        // Integrate the piecewise linear path over the bend so a sudden turn has a rounded centerline.
        while (index < path.Count && path[index].Distance < end)
        {
            PathSample next = path[index++];
            integral += (previous.Ground + next.Ground - twiceOrigin) * (float)(next.Distance - previous.Distance);
            previous = next;
        }
        integral += (previous.Ground + last.Ground - twiceOrigin) * (float)(last.Distance - previous.Distance);
        forward = last.Ground - first.Ground;
        return integral / (4f * width);
    }

    private void BuildRings(float headClearance)
    {
        rings.Clear();
        int spanCount = Mathf.CeilToInt(length / RingSpacing);
        ringStep = length / spanCount;
        float taperLength = Mathf.Clamp(length * 0.32f, 0.5f, 2.1f);
        float slitherPhase = (float)(head.Distance % 2.8d);

        for (int i = 0; i <= spanCount; i++)
        {
            float distance = i * ringStep;
            double pathDistance = head.Distance - distance;
            PathSample alongPath = ReadPath(pathDistance, FindEarlierSample(pathDistance));
            Vector3 bendOffset = GetBendOffset(alongPath, distance, out Vector3 forward);

            // Round sharp steering inputs in the surface plane so the belly stays close to the ground.
            Vector3 offset = Vector3.ProjectOnPlane(bendOffset, alongPath.Up);
            Vector3 across = Vector3.Cross(alongPath.Up, forward).normalized;
            float neckBlend = Mathf.SmoothStep(0f, 1f, distance / 0.75f);
            float sway = 0.09f * neckBlend * Mathf.Sin((slitherPhase - distance) * (2f * Mathf.PI / 2.8f));
            float tail = Mathf.Clamp01((length - distance) / taperLength);
            float bodyRadius = radius * Mathf.Lerp(0.55f, 1f, neckBlend) *
                Mathf.Pow(Mathf.SmoothStep(0f, 1f, tail), 0.65f);
            if (i == spanCount)
                bodyRadius = 0f;

            float lift = Mathf.Lerp(headClearance, bodyRadius * 0.86f + 0.018f, neckBlend);
            rings.Add(new Ring
            {
                Center = alongPath.Ground + offset * neckBlend + across * sway + alongPath.Up * lift,
                Up = alongPath.Up,
                Radius = bodyRadius
            });
        }
    }

    private void WriteMesh()
    {
        vertices.Clear();
        normals.Clear();
        tangents.Clear();
        uv.Clear();

        Matrix4x4 worldToLocal = root.worldToLocalMatrix;
        Matrix4x4 normalToLocal = root.localToWorldMatrix.transpose;
        int tip = rings.Count - 1;
        for (int i = 0; i < tip; i++)
        {
            Ring ring = rings[i];
            Ring before = rings[Mathf.Max(0, i - 1)];
            Ring after = rings[i + 1];
            Vector3 longitudinal = (after.Center - before.Center).normalized;
            if (longitudinal.sqrMagnitude < 0.01f)
                longitudinal = -root.forward;
            Vector3 side = Vector3.Cross(longitudinal, ring.Up).normalized;
            if (side.sqrMagnitude < 0.01f)
                side = Vector3.Cross(longitudinal, root.forward).normalized;
            Vector3 up = Vector3.Cross(side, longitudinal);
            float radiusSlope = (after.Radius - before.Radius) /
                Mathf.Max(0.01f, Vector3.Distance(before.Center, after.Center));

            for (int j = 0; j < RingStride; j++)
            {
                Vector2 radial = crossSection[j];
                Vector3 direction = side * radial.x + up * (radial.y * 0.86f);
                Vector3 normal = side * radial.x + up * (radial.y / 0.86f) - longitudinal * radiusSlope;
                Vector3 tangent = -side * radial.y + up * (radial.x * 0.86f);
                AddVertex(ring.Center + direction * ring.Radius, normal, tangent,
                    j / (float)Sides, i * ringStep, worldToLocal, normalToLocal);
            }
        }

        Vector3 headDirection = (rings[0].Center - rings[1].Center).normalized;
        Vector3 tailDirection = (rings[tip].Center - rings[tip - 1].Center).normalized;
        AddVertex(rings[0].Center, headDirection, root.right, 0.5f, 0f, worldToLocal, normalToLocal);
        AddVertex(rings[tip].Center, tailDirection, root.right, 0.5f, length, worldToLocal, normalToLocal);

        bool topologyChanged = indexedRingCount != tip;
        if (topologyChanged)
        {
            mesh.Clear(false);
            mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            BuildTriangles(tip);
            indexedRingCount = tip;
        }

        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTangents(tangents);
        mesh.SetUVs(0, uv);
        if (topologyChanged)
            mesh.SetTriangles(indices, 0, false);
        mesh.RecalculateBounds();
    }

    private void AddVertex(
        Vector3 position, Vector3 normal, Vector3 tangent, float across, float distance,
        Matrix4x4 worldToLocal, Matrix4x4 normalToLocal)
    {
        vertices.Add(worldToLocal.MultiplyPoint3x4(position));
        normals.Add(normalToLocal.MultiplyVector(normal).normalized);
        Vector3 localTangent = worldToLocal.MultiplyVector(tangent).normalized;
        tangents.Add(new Vector4(localTangent.x, localTangent.y, localTangent.z, -1f));
        uv.Add(new Vector2(across, distance / SkinTileLength));
    }

    private void BuildTriangles(int ringCount)
    {
        indices.Clear();
        for (int i = 0; i < ringCount - 1; i++)
        {
            for (int j = 0; j < Sides; j++)
            {
                int a = i * RingStride + j;
                int b = a + RingStride;
                indices.Add(a);
                indices.Add(b);
                indices.Add(a + 1);
                indices.Add(a + 1);
                indices.Add(b);
                indices.Add(b + 1);
            }
        }

        int frontCenter = ringCount * RingStride;
        int tailCenter = frontCenter + 1;
        int lastRing = (ringCount - 1) * RingStride;
        for (int j = 0; j < Sides; j++)
        {
            indices.Add(frontCenter);
            indices.Add(j);
            indices.Add(j + 1);
            indices.Add(lastRing + j);
            indices.Add(tailCenter);
            indices.Add(lastRing + j + 1);
        }
    }

    private Ring InterpolateRing(float distance)
    {
        float ringIndex = Mathf.Clamp(distance / ringStep, 0f, rings.Count - 1);
        int before = Mathf.Min((int)ringIndex, rings.Count - 2);
        return new Ring
        {
            Center = Vector3.Lerp(rings[before].Center, rings[before + 1].Center, ringIndex - before),
            Radius = Mathf.Lerp(rings[before].Radius, rings[before + 1].Radius, ringIndex - before)
        };
    }

    private void UpdateHitboxes(IReadOnlyList<Transform> segments)
    {
        for (int i = 0; i < segments.Count; i++)
        {
            Transform segment = segments[i];
            float start = StartingLength * 0.5f + i * LengthPerPickup;
            float end = Mathf.Min(start + LengthPerPickup, length - 0.12f);
            CapsuleCollider collider = segment.GetComponent<CapsuleCollider>();
            collider.enabled = end > start + 0.04f;
            if (!collider.enabled)
                continue;

            Ring before = InterpolateRing(start);
            Ring middle = InterpolateRing((start + end) * 0.5f);
            Ring after = InterpolateRing(end);
            Vector3 axis = before.Center - after.Center;
            segment.position = middle.Center;
            if (axis.sqrMagnitude > 0.0001f)
                segment.rotation = Quaternion.LookRotation(axis);

            // The legacy trigger is scaled by the player. Match its radius and length to the world-space mesh.
            Vector3 scale = segment.lossyScale;
            float widthScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
            collider.radius = middle.Radius / Mathf.Max(0.001f, widthScale);
            collider.height = Mathf.Max(collider.radius * 2f, axis.magnitude / Mathf.Max(0.001f, Mathf.Abs(scale.z)));
        }
    }

    public void Dispose()
    {
        Object.Destroy(mesh);
        if (root != null)
            Object.Destroy(root.gameObject);
    }
}
