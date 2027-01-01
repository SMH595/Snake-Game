using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class EnemySnake : MonoBehaviour
{
    private enum BrainState
    {
        Patrol,
        Hunt
    }

    private const float DetectionRange = 52f;
    private const float GiveUpRange = 72f;
    private const float LoseTargetDelay = 2.8f;
    private const float HomeRadius = 5.5f;
    private const float BiteDistance = 1.25f;
    private const float BiteBreakDistance = 1.9f;
    private const float BiteWindup = 0.48f;
    private const float BiteCooldown = 1.65f;
    private const float MotionInterval = 1f / 30f;
    private static readonly float[] DetourAngles =
        { 22f, -22f, 42f, -42f, 68f, -68f, 95f, -95f, 132f, -132f, 180f };

    private static readonly List<EnemySnake> activeEnemies = new List<EnemySnake>();
    public static IReadOnlyList<EnemySnake> ActiveEnemies => activeEnemies;

    private playerscript target;
    private PlayArea area;
    private Vector3 home;
    private Transform head;
    private SnakeBodyMesh body;
    private BrainState state;
    private float targetLostTime;
    private float biteWindupRemaining = -1f;
    private float biteCooldownRemaining;
    private float motionElapsed;
    private float patrolPhase;
    private float stuckTime;
    private Vector3 lastSafePosition;

    internal static bool TrySpawnPair(Transform parent, playerscript player, PlayArea area)
    {
        Vector3 center = player.transform.position;
        Vector3 forward = Vector3.ProjectOnPlane(player.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.forward;

        // Give the player a short, readable head start while keeping both hunters in view.
        for (int ring = 0; ring < 3; ring++)
        {
            float radius = 25f + ring * 7f;
            for (int step = 0; step < 16; step++)
            {
                Vector3 axis = Quaternion.AngleAxis(step * 22.5f, Vector3.up) * forward;
                if (!TryHome(area, center + radius * axis, out RaycastHit first))
                    continue;

                for (int arc = 0; arc < 5; arc++)
                {
                    float angle = arc % 2 == 0 ? arc / 2 * 22.5f : -(arc + 1) / 2 * 22.5f;
                    Vector3 opposite = Quaternion.AngleAxis(angle, Vector3.up) * -axis;
                    if (!TryHome(area, center + radius * opposite, out RaycastHit second))
                        continue;

                    Spawn(parent, player, area, first, -axis, 0);
                    Spawn(parent, player, area, second, -opposite, 1);
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryHome(PlayArea area, Vector3 point, out RaycastHit ground)
    {
        return area.TryGetSurface(point, true, out ground) &&
            !Physics.CheckSphere(ground.point + ground.normal * 0.65f, 0.25f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    private static void Spawn(Transform parent, playerscript player, PlayArea area,
        RaycastHit surface, Vector3 forward, int index)
    {
        var snake = new GameObject(index == 0 ? "Copper Viper" : "Amber Viper").AddComponent<EnemySnake>();
        snake.transform.SetParent(parent, false);
        snake.target = player;
        snake.area = area;
        snake.home = surface.point;
        snake.patrolPhase = index * Mathf.PI;
        snake.transform.SetPositionAndRotation(
            surface.point + surface.normal * SnakeHead.Clearance,
            Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, surface.normal), surface.normal));
        snake.lastSafePosition = snake.transform.position;

        snake.head = SnakeHead.Create(snake.transform);
        snake.head.localScale *= 1.35f;
        snake.body = new SnakeBodyMesh(snake.transform, SnakeHead.BodyMaterial, 0.58f, 0.25f);
        snake.body.SetSegmentCount(5);
        snake.body.ResetPath(area, snake.transform.position, snake.transform.forward,
            surface.normal, SnakeHead.Clearance);
        snake.body.Update(0f, SnakeHead.Clearance, Array.Empty<Transform>());

        var skin = new MaterialPropertyBlock();
        bool copper = index == 0;
        skin.SetColor("_BaseColor", copper
            ? new Color(0.76f, 0.22f, 0.10f)
            : new Color(0.13f, 0.43f, 0.32f));
        skin.SetColor("_StripeColor", copper
            ? new Color(0.18f, 0.045f, 0.025f)
            : new Color(0.035f, 0.14f, 0.12f));
        skin.SetColor("_RimColor", copper
            ? new Color(1f, 0.28f, 0.08f)
            : new Color(0.18f, 1f, 0.66f));
        skin.SetFloat("_RimStrength", 0.5f);
        skin.SetFloat("_GlowStrength", 0.12f);
        foreach (Renderer part in snake.GetComponentsInChildren<Renderer>())
            part.SetPropertyBlock(skin);
    }

    private void OnEnable()
    {
        if (!activeEnemies.Contains(this))
            activeEnemies.Add(this);
    }

    private void OnDisable()
    {
        activeEnemies.Remove(this);
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f || target == null || area == null)
            return;

        if (!target.isActiveAndEnabled)
        {
            enabled = false;
            return;
        }

        Vector3 playerHead = target.HeadPosition;
        Vector3 toPlayer = playerHead - transform.position;
        float distanceToPlayer = toPlayer.magnitude;

        if (state == BrainState.Patrol && distanceToPlayer <= DetectionRange)
        {
            state = BrainState.Hunt;
            targetLostTime = 0f;
        }
        else if (state == BrainState.Hunt)
        {
            if (distanceToPlayer > GiveUpRange)
                targetLostTime += deltaTime;
            else
                targetLostTime = 0f;

            if (targetLostTime >= LoseTargetDelay)
            {
                state = BrainState.Patrol;
                targetLostTime = 0f;
                biteWindupRemaining = -1f;
                head.localRotation = Quaternion.identity;
            }
        }

        biteCooldownRemaining = Mathf.Max(0f, biteCooldownRemaining - deltaTime);
        if (state == BrainState.Hunt && biteWindupRemaining >= 0f)
        {
            UpdateBite(playerHead, distanceToPlayer, deltaTime);
            return;
        }

        if (state == BrainState.Hunt && distanceToPlayer <= BiteDistance && biteCooldownRemaining <= 0f)
        {
            biteWindupRemaining = BiteWindup;
            FacePlayer(toPlayer, deltaTime);
            return;
        }

        motionElapsed += deltaTime;
        if (motionElapsed < MotionInterval)
            return;

        float step = Mathf.Min(motionElapsed, 0.1f);
        motionElapsed = 0f;

        if (state == BrainState.Hunt)
        {
            Vector3 playerForward = Vector3.ProjectOnPlane(target.transform.forward, transform.up);
            Vector3 lead = playerForward.sqrMagnitude > 0.001f
                ? playerForward.normalized * Mathf.Clamp(distanceToPlayer * 0.11f, 0.25f, 1.4f)
                : Vector3.zero;
            float huntSpeed = Mathf.Max(5.4f, target.speed * (distanceToPlayer < 7f ? 1.26f : 1.08f));
            MoveToward(playerHead + lead, huntSpeed, step);
        }
        else
        {
            patrolPhase += step * 0.42f;
            Vector3 patrolPoint = home + new Vector3(
                Mathf.Cos(patrolPhase) * HomeRadius,
                0f,
                Mathf.Sin(patrolPhase) * HomeRadius);
            MoveToward(patrolPoint, 1.7f, step);
        }
    }

    private void UpdateBite(Vector3 playerHead, float distanceToPlayer, float deltaTime)
    {
        FacePlayer(playerHead - transform.position, deltaTime);
        biteWindupRemaining -= deltaTime;
        float progress = Mathf.Clamp01(1f - biteWindupRemaining / BiteWindup);
        float tell = Mathf.Sin(progress * Mathf.PI);
        head.localRotation = Quaternion.Euler(-20f * tell, 0f, 0f);

        if (distanceToPlayer > BiteBreakDistance)
        {
            biteWindupRemaining = -1f;
            head.localRotation = Quaternion.identity;
            return;
        }

        if (biteWindupRemaining <= 0f)
        {
            biteWindupRemaining = -1f;
            head.localRotation = Quaternion.identity;
            biteCooldownRemaining = BiteCooldown;
            if (distanceToPlayer <= BiteDistance + 0.15f)
                target.LoseLife();
        }
    }

    private void FacePlayer(Vector3 toPlayer, float deltaTime)
    {
        Vector3 facing = Vector3.ProjectOnPlane(toPlayer, transform.up);
        if (facing.sqrMagnitude < 0.001f)
            return;

        Quaternion desired = Quaternion.LookRotation(facing.normalized, transform.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, 420f * deltaTime);
    }

    private void MoveToward(Vector3 destination, float moveSpeed, float deltaTime)
    {
        Vector3 direction = Vector3.ProjectOnPlane(destination - transform.position, transform.up);
        if (direction.sqrMagnitude < 0.04f)
            return;

        Vector3 wanted = direction.normalized;
        Vector3 forward = Vector3.RotateTowards(transform.forward, wanted, 4.2f * deltaTime, 0f);
        float stepDistance = Mathf.Min(moveSpeed * deltaTime, direction.magnitude);

        if (TryStep(forward, stepDistance, deltaTime))
            return;

        float turnBias = Vector3.Dot(Vector3.Cross(transform.forward, wanted), transform.up);
        float side = turnBias >= 0f ? 1f : -1f;
        for (int i = 0; i < DetourAngles.Length; i++)
        {
            Vector3 candidate = Vector3.ProjectOnPlane(
                Quaternion.AngleAxis(DetourAngles[i] * side, transform.up) * forward,
                transform.up).normalized;
            if (TryStep(candidate, stepDistance * 0.8f, deltaTime))
                return;
        }

        stuckTime += deltaTime;
        if (stuckTime >= 1.2f)
            RecoverFromStall();
    }

    private bool TryStep(Vector3 direction, float stepDistance, float deltaTime)
    {
        if (IsBlocked(direction, stepDistance + 0.35f) ||
            !area.TryGetSurface(transform.position + direction * stepDistance,
                true, out RaycastHit surface))
        {
            return false;
        }

        Vector3 position = surface.point + surface.normal * SnakeHead.Clearance;
        Vector3 surfaceForward = Vector3.ProjectOnPlane(direction, surface.normal);
        if (surfaceForward.sqrMagnitude < 0.001f)
            return false;

        transform.SetPositionAndRotation(
            position,
            Quaternion.LookRotation(surfaceForward.normalized, surface.normal));
        body.Record(position, surface.normal, SnakeHead.Clearance);
        body.Update(deltaTime, SnakeHead.Clearance, Array.Empty<Transform>());
        lastSafePosition = position;
        stuckTime = 0f;
        return true;
    }

    private bool IsBlocked(Vector3 direction, float distance)
    {
        if (direction.sqrMagnitude < 0.001f || distance <= 0f)
            return false;

        Vector3 origin = transform.position + transform.up * 0.12f;
        if (!Physics.SphereCast(origin, 0.23f, direction.normalized, out RaycastHit hit,
            distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return false;

        if (hit.collider == null ||
            hit.transform == transform ||
            hit.transform.IsChildOf(transform) ||
            hit.collider.GetComponentInParent<playerscript>() != null ||
            hit.collider.GetComponentInParent<SpawnedObjectHandler>() != null ||
            hit.collider.GetComponentInParent<EnemySnake>() != null)
        {
            return false;
        }

        return !area.IsTerrainOrRoadCollider(hit.collider);
    }

    private void RecoverFromStall()
    {
        if (area.TryGetSurface(lastSafePosition, true, out RaycastHit surface))
        {
            Vector3 position = surface.point + surface.normal * SnakeHead.Clearance;
            Vector3 escapeDirection = Vector3.ProjectOnPlane(
                Quaternion.AngleAxis(145f, surface.normal) * transform.forward,
                surface.normal);
            if (escapeDirection.sqrMagnitude > 0.001f)
                transform.SetPositionAndRotation(
                    position,
                    Quaternion.LookRotation(escapeDirection.normalized, surface.normal));
            else
                transform.position = position;

            body.ResetPath(area, transform.position, transform.forward,
                surface.normal, SnakeHead.Clearance);
            body.Update(0f, SnakeHead.Clearance, Array.Empty<Transform>());
        }

        stuckTime = 0f;
    }

    private void OnDestroy()
    {
        activeEnemies.Remove(this);
        body?.Dispose();
    }
}
