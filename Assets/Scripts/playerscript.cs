using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using System.Collections.Generic;

[RequireComponent(typeof(CharacterController))]
public class playerscript : MonoBehaviour
{
    private const int StartingLives = 3;
    private static readonly float[] DetourAngles =
        { 22f, -22f, 42f, -42f, 68f, -68f, 95f, -95f, 132f, -132f, 180f };
    private static readonly float[] EscapeAngles = { 75f, -75f, 125f, -125f, 180f };

    [Header("Movement")]
    public float speed = 5f;
    [SerializeField, Min(0f)] private float runSpeed = 9f;
    [SerializeField] private float hazardInvulnerability = 1f;
    [SerializeField] private float eatingAnimationDuration = 0.24f;
    [SerializeField, Min(1f)] private float turnSpeed = 540f;
    [SerializeField, Min(0.1f)] private float movementAcceleration = 18f;
    [SerializeField, Min(0.1f)] private float movementDeceleration = 24f;
    [SerializeField, Range(0.1f, 0.5f)] private float obstacleProbeRadius = 0.32f;
    [SerializeField, Min(0.1f)] private float stuckRecoveryDelay = 0.85f;

    [Header("Snake Body")]
    [SerializeField, FormerlySerializedAs("segmentSize"), Range(0.52f, 0.62f)]
    private float bodyDiameter = 0.58f;
    [SerializeField] private float segmentGrowAnimationDuration = 0.28f;

    [Header("Camera")]
    [SerializeField] private Vector3 cameraOffset = new Vector3(0f, 5f, -7.5f);
    [SerializeField] private Vector3 cameraLookOffset = new Vector3(0.75f, 1.25f, 2.4f);
    [SerializeField, Range(0f, 89f)] private float minimumCameraPitch = 10f;
    [SerializeField, Range(1f, 89f)] private float maximumCameraPitch = 75f;
    [SerializeField, Min(0f)] private float cameraSmoothTime = 0.14f;
    [SerializeField, FormerlySerializedAs("cameraDragSensitivity"), Range(0.05f, 1f)]
    private float mouseSensitivity = 0.2f;
    [SerializeField, Min(0.001f)] private float cameraZoomSensitivity = 0.01f;
    [SerializeField, Min(0f)] private float minimumCameraDistance = 7f;
    [SerializeField, Min(0f)] private float maximumCameraDistance = 19f;
    [SerializeField, Range(0.05f, 0.5f)] private float cameraObstructionMargin = 0.3f;
    [Header("Camera Feel")]
    [SerializeField, Range(55f, 95f)] private float walkFieldOfView = 74f;
    [SerializeField, Range(55f, 100f)] private float runFieldOfView = 80f;
    [SerializeField, Min(0.1f)] private float fieldOfViewTransitionSpeed = 8f;
    [SerializeField, Range(0f, 0.12f)] private float walkCameraBob = 0.035f;
    [SerializeField, Range(0f, 0.18f)] private float runCameraBob = 0.06f;
    [SerializeField, Min(0.1f)] private float walkCameraBobFrequency = 5f;
    [SerializeField, Min(0.1f)] private float runCameraBobFrequency = 7f;
    [SerializeField, Range(0f, 5f)] private float maximumCameraTilt = 2f;
    [SerializeField, Min(0.1f)] private float cameraTiltSmoothness = 10f;

    [Header("Burst")]
    [SerializeField, Min(1f)] private float burstMultiplier = 1.65f;
    [SerializeField, Min(0.1f)] private float burstDuration = 0.72f;
    [SerializeField, Min(0.1f)] private float burstCooldown = 3.2f;

    [Header("UI")]
    [SerializeField] private CoinCollectedUI coinCollectedUI;
    private PauseMenuUI pauseMenuUI;

    [Header("Audio")]
    [SerializeField] private AudioClip coinSound;
    [SerializeField] private float coinSoundDuration = 2f;

    private CharacterController characterController;
    private Vector3 movementDirection = Vector3.forward;
    private bool obstacleHitDuringMove;
    private Vector3 obstacleContactNormal;
    private float currentMovementSpeed;
    private float stuckTime;
    private Vector3 lastSafePosition;
    private Camera mainCamera;
    private PlayArea playArea;
    private float cameraYaw;
    private float targetCameraYaw;
    private float cameraPitch;
    private float targetCameraPitch;
    private float cameraDistance;
    private float targetCameraDistance;
    private Vector3 cameraVelocity;
    private bool cameraInitialized;
    private bool isSprinting;
    private float cameraBobTimer;
    private float cameraRoll;
    private float previousHeadingYaw;
    private float burstRemaining;
    private float burstCooldownRemaining;
    private int livesRemaining = StartingLives;
    private readonly List<Transform> bodySegments = new List<Transform>();
    private SnakeBodyMesh bodyMesh;
    private Vector3 startingPosition;
    private Vector3 startingDirection = Vector3.forward;
    private float invulnerabilityRemaining;
    private bool gameOver;
    private float eatingAnimationRemaining;
    private Transform snakeVisual;
    private Vector3 snakeVisualBasePosition;
    private Vector3 snakeVisualBaseScale = Vector3.one;

    private AudioSource audioSource;
    private AudioClip trimmedCoinSound;
    private readonly RaycastHit[] cameraObstructionHits = new RaycastHit[16];
    private readonly RaycastHit[] movementObstacleHits = new RaycastHit[16];

    public IReadOnlyList<Transform> BodySegments => bodySegments;
    public Vector3 HeadPosition => transform.TransformPoint(snakeVisualBasePosition);
    public float MouseSensitivity => mouseSensitivity;
    public float CameraDistance => targetCameraDistance > 0f ? targetCameraDistance :
        new Vector2(cameraOffset.y, cameraOffset.z).magnitude;

    public void SetMouseSensitivity(float value)
    {
        mouseSensitivity = Mathf.Clamp(value, 0.05f, 1f);
        PlayerPrefs.SetFloat("WildCoil.MouseSensitivity", mouseSensitivity);
        PlayerPrefs.Save();
    }

    public void SetCameraDistance(float value)
    {
        targetCameraDistance = Mathf.Clamp(value, minimumCameraDistance, maximumCameraDistance);
        if (!cameraInitialized)
            cameraDistance = targetCameraDistance;
        PlayerPrefs.SetFloat("WildCoil.CameraDistance", targetCameraDistance);
        PlayerPrefs.Save();
    }

    void Awake()
    {
        mouseSensitivity = Mathf.Clamp(
            PlayerPrefs.GetFloat("WildCoil.MouseSensitivity", mouseSensitivity), 0.05f, 1f);
        characterController = GetComponent<CharacterController>();
        if (characterController == null)
            characterController = gameObject.AddComponent<CharacterController>();

        Rigidbody previousRigidbody = GetComponent<Rigidbody>();
        if (previousRigidbody != null)
        {
            previousRigidbody.isKinematic = true;
            previousRigidbody.useGravity = false;
            previousRigidbody.detectCollisions = false;
            Destroy(previousRigidbody);
        }

        SetupSnakeAppearance();
        playArea = PlayArea.EnsureExists();
        movementDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (movementDirection.sqrMagnitude <= 0.001f)
            movementDirection = Vector3.forward;
        movementDirection.Normalize();

        startingPosition = transform.position;
        if (playArea.TryGetSurface(startingPosition, true, out RaycastHit startingSurface))
        {
            startingPosition = startingSurface.point + startingSurface.normal * GetHeadSurfaceOffset();
            movementDirection = Vector3.ProjectOnPlane(movementDirection, startingSurface.normal);
            if (movementDirection.sqrMagnitude <= 0.001f)
                movementDirection = Vector3.ProjectOnPlane(Vector3.forward, startingSurface.normal);
            movementDirection.Normalize();
            transform.rotation = Quaternion.LookRotation(movementDirection, startingSurface.normal);
        }
        else
            Debug.LogWarning("Player start is not on a valid PlayArea surface.", this);

        startingDirection = movementDirection;
        transform.position = startingPosition;
        lastSafePosition = startingPosition;
        currentMovementSpeed = Mathf.Max(0f, speed);
        bodyMesh = new SnakeBodyMesh(transform, SnakeHead.BodyMaterial,
            bodyDiameter, segmentGrowAnimationDuration);
        ResetBodyPath();
        mainCamera = Camera.main;

        if (coinCollectedUI == null)
            coinCollectedUI = FindFirstObjectByType<CoinCollectedUI>();

        if (coinCollectedUI != null)
        {
            coinCollectedUI.SetLives(livesRemaining);
            coinCollectedUI.SetLength(1);
        }

        // Setup AudioSource
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f; // 2D sound for consistent volume

#if UNITY_EDITOR
        if (coinSound == null)
        {
            coinSound = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/CoinCollect.mp3");
        }
#endif

        PrepareTrimmedSound();

        MiniMapUI miniMap = GetComponent<MiniMapUI>();
        if (miniMap == null)
            miniMap = gameObject.AddComponent<MiniMapUI>();
        miniMap.Initialize(this);

        pauseMenuUI = GetComponent<PauseMenuUI>();
        if (pauseMenuUI == null)
            pauseMenuUI = gameObject.AddComponent<PauseMenuUI>();
    }

    private void PrepareTrimmedSound()
    {
        if (coinSound == null)
            return;

        // If clip is longer than coinSoundDuration, create a 2-second subclip in memory
        if (coinSound.length > coinSoundDuration + 0.1f)
        {
            try
            {
                int sampleCount = Mathf.Min((int)(coinSound.frequency * coinSoundDuration), coinSound.samples);
                int totalElements = sampleCount * coinSound.channels;
                float[] data = new float[totalElements];
                if (coinSound.GetData(data, 0))
                {
                    trimmedCoinSound = AudioClip.Create("Coin_Trimmed_2s", sampleCount, coinSound.channels, coinSound.frequency, false);
                    trimmedCoinSound.SetData(data, 0);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Could not create trimmed clip in memory: " + ex.Message);
            }
        }
        else
        {
            trimmedCoinSound = coinSound;
        }
    }

    public void CollectCoin()
    {
        if (coinCollectedUI == null)
            coinCollectedUI = FindFirstObjectByType<CoinCollectedUI>();

        if (coinCollectedUI != null)
            coinCollectedUI.AddCoin();

        AddBodySegment();
        eatingAnimationRemaining = eatingAnimationDuration;
        PlayCoinSound();
    }

    private void PlayCoinSound()
    {
        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        if (audioSource == null)
            return;

        AudioClip clipToPlay = trimmedCoinSound != null ? trimmedCoinSound : coinSound;
        if (clipToPlay == null)
            return;

        if (trimmedCoinSound != null)
        {
            audioSource.PlayOneShot(trimmedCoinSound);
        }
        else
        {
            // Direct playback with 2-second stop safeguard
            audioSource.Stop();
            audioSource.time = 0f;
            audioSource.clip = clipToPlay;
            audioSource.Play();
            CancelInvoke(nameof(StopCoinSound));
            Invoke(nameof(StopCoinSound), coinSoundDuration);
        }
    }

    private void StopCoinSound()
    {
        if (audioSource != null && audioSource.isPlaying)
            audioSource.Stop();
    }

    public void LoseLife()
    {
        if (gameOver || invulnerabilityRemaining > 0f)
            return;

        livesRemaining--;
        invulnerabilityRemaining = hazardInvulnerability;

        if (coinCollectedUI != null)
            coinCollectedUI.SetLives(livesRemaining);

        if (livesRemaining == 0)
        {
            Debug.Log("GAME OVER!");
            gameOver = true;
            characterController.enabled = false;
            enabled = false;
            Renderer[] snakeRenderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < snakeRenderers.Length; i++)
                snakeRenderers[i].enabled = false;

            for (int i = bodySegments.Count - 1; i >= 0; i--)
            {
                if (bodySegments[i] != null)
                {
                    bodySegments[i].gameObject.SetActive(false);
                    Destroy(bodySegments[i].gameObject);
                }
            }

            bodySegments.Clear();
            if (pauseMenuUI != null)
                pauseMenuUI.ShowGameOver();
        }
        else
        {
            Debug.Log($"PLAYER HIT! {livesRemaining} lives remaining.");
            RemoveTailSegment();
            characterController.enabled = false;
            transform.position = startingPosition;

            Vector3 surfaceNormal = Vector3.up;
            if (playArea.TryGetSurface(startingPosition, true, out RaycastHit surface))
                surfaceNormal = surface.normal;

            movementDirection = Vector3.ProjectOnPlane(GetCameraPlanarForward(), surfaceNormal);
            if (movementDirection.sqrMagnitude <= 0.001f)
                movementDirection = startingDirection;
            movementDirection.Normalize();
            transform.rotation = Quaternion.LookRotation(movementDirection, surfaceNormal);
            characterController.enabled = true;
            lastSafePosition = transform.position;
            stuckTime = 0f;
            currentMovementSpeed = Mathf.Max(0f, speed);
            ResetBodyPath();
        }
    }

    void Update()
    {
        if (Time.timeScale == 0f)
            return;

        invulnerabilityRemaining = Mathf.Max(0f, invulnerabilityRemaining - Time.deltaTime);
        UpdateEatingAnimation();
        UpdateBurst();

        UpdateMovement();
    }

    private void UpdateBurst()
    {
        float deltaTime = Time.deltaTime;
        burstRemaining = Mathf.Max(0f, burstRemaining - deltaTime);
        burstCooldownRemaining = Mathf.Max(0f, burstCooldownRemaining - deltaTime);

        Keyboard keyboard = Keyboard.current;
        bool burstPressed = keyboard != null &&
            keyboard.spaceKey.wasPressedThisFrame;
        if (burstPressed && burstCooldownRemaining <= 0f)
        {
            burstRemaining = burstDuration;
            burstCooldownRemaining = burstCooldown;
        }

        if (coinCollectedUI != null)
        {
            float charge = burstCooldown > 0f
                ? 1f - burstCooldownRemaining / burstCooldown
                : 1f;
            coinCollectedUI.SetBoostState(burstRemaining > 0f, charge);
        }
    }

    private Vector3 ReadMovementDirection(Vector3 surfaceNormal)
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            bool left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed;
            bool right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed;
            bool forward = keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed;
            bool backward = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed;
            Vector3 keyboardDirection = Vector3.zero;

            if (left != right)
            {
                Vector3 cameraRight = mainCamera != null
                    ? Vector3.ProjectOnPlane(mainCamera.transform.right, surfaceNormal)
                    : Vector3.Cross(surfaceNormal, movementDirection);
                if (cameraRight.sqrMagnitude > 0.001f)
                    keyboardDirection += cameraRight.normalized * (right ? 1f : -1f);
            }

            if (forward != backward)
            {
                Vector3 cameraForward = Vector3.ProjectOnPlane(GetCameraPlanarForward(), surfaceNormal);
                if (cameraForward.sqrMagnitude > 0.001f)
                    keyboardDirection += cameraForward.normalized * (forward ? 1f : -1f);
            }

            if (keyboardDirection.sqrMagnitude > 0.001f)
                return keyboardDirection.normalized;
        }

        if (TryGetMouseAimDirection(surfaceNormal, out Vector3 mouseDirection))
            return mouseDirection;

        return movementDirection;
    }

    private bool TryGetMouseAimDirection(Vector3 surfaceNormal, out Vector3 direction)
    {
        direction = Vector3.zero;
        if (mainCamera == null || playArea == null || Mouse.current == null ||
            !Mouse.current.leftButton.isPressed)
            return false;

        UnityEngine.EventSystems.EventSystem eventSystem =
            UnityEngine.EventSystems.EventSystem.current;
        bool cursorLocked = Cursor.lockState == CursorLockMode.Locked;
        if (!cursorLocked && eventSystem != null && eventSystem.IsPointerOverGameObject())
            return false;

        Vector2 pointerPosition = cursorLocked
            ? mainCamera.pixelRect.center
            : Mouse.current.position.ReadValue();
        if (!mainCamera.pixelRect.Contains(pointerPosition))
            return false;

        Ray aimRay = mainCamera.ScreenPointToRay(pointerPosition);
        if (playArea.TryGetSurfaceAlongRay(aimRay, out RaycastHit surface))
            direction = Vector3.ProjectOnPlane(surface.point - HeadPosition, surfaceNormal);

        if (direction.sqrMagnitude <= 0.16f)
        {
            Plane aimPlane = new Plane(surfaceNormal, HeadPosition);
            if (aimPlane.Raycast(aimRay, out float distance) && distance > 0f)
                direction = Vector3.ProjectOnPlane(aimRay.GetPoint(distance) - HeadPosition, surfaceNormal);
            else
                direction = Vector3.ProjectOnPlane(aimRay.direction, surfaceNormal);
        }

        if (direction.sqrMagnitude <= 0.001f)
            return false;

        direction.Normalize();
        return true;
    }

    private Vector3 GetCameraPlanarForward()
    {
        Vector3 forward = mainCamera != null
            ? Vector3.ProjectOnPlane(mainCamera.transform.forward, Vector3.up)
            : Quaternion.Euler(
                0f,
                cameraInitialized ? cameraYaw : transform.eulerAngles.y,
                0f) * Vector3.forward;

        if (forward.sqrMagnitude <= 0.001f)
            forward = Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.forward;

        return forward.normalized;
    }

    private void UpdateMovement()
    {
        if (gameOver)
            return;

        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f ||
            !playArea.TryGetSurface(transform.position, false, out RaycastHit currentSurface))
            return;

        Vector3 surfaceNormal = currentSurface.normal;
        Vector3 currentHeading = Vector3.ProjectOnPlane(movementDirection, surfaceNormal);
        if (currentHeading.sqrMagnitude <= 0.001f)
            currentHeading = Vector3.ProjectOnPlane(transform.forward, surfaceNormal);
        if (currentHeading.sqrMagnitude <= 0.001f)
            currentHeading = Vector3.ProjectOnPlane(Vector3.forward, surfaceNormal);

        Vector3 desiredDirection = Vector3.ProjectOnPlane(
            ReadMovementDirection(surfaceNormal), surfaceNormal);
        if (desiredDirection.sqrMagnitude > 0.001f)
        {
            Quaternion currentRotation = Quaternion.LookRotation(currentHeading.normalized, surfaceNormal);
            Quaternion desiredRotation = Quaternion.LookRotation(desiredDirection.normalized, surfaceNormal);
            Quaternion nextRotation = Quaternion.RotateTowards(
                currentRotation, desiredRotation, turnSpeed * deltaTime);
            movementDirection = Vector3.ProjectOnPlane(nextRotation * Vector3.forward, surfaceNormal).normalized;
        }
        else
            movementDirection = currentHeading.normalized;

        Keyboard keyboard = Keyboard.current;
        isSprinting = keyboard != null &&
            (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
        float baseSpeed = isSprinting ? Mathf.Max(speed, runSpeed) : Mathf.Max(0f, speed);
        float desiredSpeed = baseSpeed * (burstRemaining > 0f ? burstMultiplier : 1f);
        float speedChange = desiredSpeed > currentMovementSpeed
            ? movementAcceleration
            : movementDeceleration;
        currentMovementSpeed = Mathf.MoveTowards(
            currentMovementSpeed, desiredSpeed, speedChange * deltaTime);
        float stepDistance = currentMovementSpeed * deltaTime;
        if (!TryGetNextPosition(
                transform.position,
                movementDirection,
                stepDistance,
                surfaceNormal,
                out Vector3 nextPosition,
                out RaycastHit surface,
                out Vector3 travelDirection))
        {
            stuckTime += deltaTime;
            if (stuckTime >= stuckRecoveryDelay)
                RecoverFromStall(surfaceNormal);
            return;
        }

        nextPosition = surface.point + surface.normal * GetHeadSurfaceOffset();

        Vector3 forwardOnSurface = Vector3.ProjectOnPlane(travelDirection, surface.normal);
        if (forwardOnSurface.sqrMagnitude <= 0.001f)
            return;
        movementDirection = forwardOnSurface.normalized;
        transform.rotation = Quaternion.LookRotation(movementDirection, surface.normal);

        obstacleHitDuringMove = false;
        obstacleContactNormal = Vector3.zero;
        Vector3 previousPosition = transform.position;
        characterController.Move(nextPosition - transform.position);

        if (obstacleHitDuringMove)
        {
            Vector3 slideDirection = Vector3.ProjectOnPlane(
                movementDirection, obstacleContactNormal.normalized);
            if (slideDirection.sqrMagnitude <= 0.001f)
                slideDirection = Vector3.Cross(surface.normal, movementDirection);
            if (slideDirection.sqrMagnitude > 0.001f)
            {
                movementDirection = slideDirection.normalized;
                transform.rotation = Quaternion.LookRotation(movementDirection, surface.normal);
            }
        }

        float movedDistance = Vector3.ProjectOnPlane(
            transform.position - previousPosition, surface.normal).magnitude;
        if (movedDistance >= Mathf.Max(0.025f, stepDistance * 0.2f))
        {
            stuckTime = 0f;
            lastSafePosition = transform.position;
        }
        else
        {
            stuckTime += deltaTime;
            if (stuckTime >= stuckRecoveryDelay)
            {
                RecoverFromStall(surface.normal);
                return;
            }
        }

        bodyMesh.Record(HeadPosition, surface.normal, VisualClearance);
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        Collider hitCollider = hit.collider;
        if (gameOver || hitCollider == null ||
            hitCollider.GetComponentInParent<SpawnedObjectHandler>() != null ||
            hitCollider.GetComponentInParent<SnakeBodySegment>() != null ||
            hitCollider.GetComponentInParent<playerscript>() != null)
        {
            return;
        }

        if (playArea != null && playArea.IsTerrainOrRoadCollider(hitCollider))
            return;

        obstacleHitDuringMove = true;
        obstacleContactNormal += hit.normal;
    }

    private bool TryGetNextPosition(
        Vector3 currentPosition,
        Vector3 heading,
        float stepDistance,
        Vector3 surfaceNormal,
        out Vector3 nextPosition,
        out RaycastHit surface,
        out Vector3 travelDirection)
    {
        Vector3 forward = Vector3.ProjectOnPlane(heading, surfaceNormal).normalized;
        if (TryGetCandidatePosition(currentPosition, forward, stepDistance,
            surfaceNormal, out nextPosition, out surface))
        {
            travelDirection = forward;
            return true;
        }

        float turnBias = Vector3.Dot(Vector3.Cross(movementDirection, forward), surfaceNormal);
        float side = turnBias >= 0f ? 1f : -1f;
        for (int i = 0; i < DetourAngles.Length; i++)
        {
            float angle = DetourAngles[i] * side;
            Vector3 candidate = Vector3.ProjectOnPlane(
                Quaternion.AngleAxis(angle, surfaceNormal) * forward, surfaceNormal).normalized;
            if (TryGetCandidatePosition(currentPosition, candidate, stepDistance,
                surfaceNormal, out nextPosition, out surface))
            {
                travelDirection = candidate;
                return true;
            }
        }

        nextPosition = currentPosition;
        surface = default;
        travelDirection = forward;
        return false;
    }

    private bool TryGetCandidatePosition(
        Vector3 currentPosition,
        Vector3 direction,
        float stepDistance,
        Vector3 surfaceNormal,
        out Vector3 nextPosition,
        out RaycastHit surface)
    {
        nextPosition = currentPosition + direction * stepDistance;
        surface = default;
        if (IsMovementPathBlocked(currentPosition, direction, stepDistance, surfaceNormal) ||
            !playArea.TryGetSurface(nextPosition, false, out surface))
            return false;

        nextPosition = surface.point + surface.normal * GetHeadSurfaceOffset();
        return true;
    }

    private bool IsMovementPathBlocked(
        Vector3 currentPosition,
        Vector3 direction,
        float stepDistance,
        Vector3 surfaceNormal)
    {
        if (direction.sqrMagnitude <= 0.001f)
            return true;

        Vector3 origin = currentPosition + surfaceNormal * 0.02f;
        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            obstacleProbeRadius,
            direction.normalized,
            movementObstacleHits,
            stepDistance + obstacleProbeRadius + 0.18f,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            Collider hitCollider = movementObstacleHits[i].collider;
            if (hitCollider == null ||
                hitCollider.transform == transform ||
                hitCollider.transform.IsChildOf(transform) ||
                hitCollider.GetComponentInParent<SpawnedObjectHandler>() != null ||
                hitCollider.GetComponentInParent<EnemySnake>() != null ||
                (playArea != null && playArea.IsTerrainOrRoadCollider(hitCollider)))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private void RecoverFromStall(Vector3 surfaceNormal)
    {
        float escapeStep = Mathf.Clamp(currentMovementSpeed * 0.22f, 0.35f, 0.8f);
        Vector3 current = transform.position;
        for (int i = 0; i < EscapeAngles.Length; i++)
        {
            Vector3 escapeDirection = Vector3.ProjectOnPlane(
                Quaternion.AngleAxis(EscapeAngles[i], surfaceNormal) * movementDirection,
                surfaceNormal).normalized;
            if (!TryGetCandidatePosition(current, escapeDirection, escapeStep,
                surfaceNormal, out Vector3 escapePosition, out RaycastHit escapeSurface))
            {
                continue;
            }

            characterController.enabled = false;
            transform.SetPositionAndRotation(
                escapePosition,
                Quaternion.LookRotation(
                    Vector3.ProjectOnPlane(escapeDirection, escapeSurface.normal).normalized,
                    escapeSurface.normal));
            characterController.enabled = true;
            movementDirection = escapeDirection;
            lastSafePosition = escapePosition;
            stuckTime = 0f;
            ResetBodyPath();
            return;
        }

        if (playArea.TryGetSurface(lastSafePosition, false, out RaycastHit safeSurface))
        {
            characterController.enabled = false;
            transform.position = safeSurface.point + safeSurface.normal * GetHeadSurfaceOffset();
            characterController.enabled = true;
            movementDirection = Vector3.ProjectOnPlane(
                Quaternion.AngleAxis(135f, safeSurface.normal) * movementDirection,
                safeSurface.normal).normalized;
            lastSafePosition = transform.position;
            ResetBodyPath();
        }

        stuckTime = 0f;
    }

    private float GetHeadSurfaceOffset()
    {
        Vector3 scale = transform.lossyScale;
        return characterController.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
    }

    private void UpdateEatingAnimation()
    {
        if (eatingAnimationRemaining <= 0f)
        {
            if (snakeVisual != null)
            {
                snakeVisual.localPosition = snakeVisualBasePosition;
                snakeVisual.localScale = snakeVisualBaseScale;
            }
            return;
        }

        eatingAnimationRemaining = Mathf.Max(0f, eatingAnimationRemaining - Time.deltaTime);
        float duration = Mathf.Max(0.01f, eatingAnimationDuration);
        float progress = 1f - eatingAnimationRemaining / duration;
        float pulse = Mathf.Sin(progress * Mathf.PI);

        if (snakeVisual != null)
        {
            float stretch = 1f + pulse * 0.12f;
            float squash = 1f - pulse * 0.08f;
            snakeVisual.localScale = Vector3.Scale(
                snakeVisualBaseScale,
                new Vector3(stretch, squash, stretch));

            Vector3 lunge = transform.InverseTransformDirection(movementDirection) *
                (pulse * 0.12f);
            snakeVisual.localPosition = snakeVisualBasePosition +
                Vector3.Scale(lunge, new Vector3(1f, 0f, 1f));
        }
    }

    private void AddBodySegment()
    {
        GameObject segment = new GameObject($"Snake Segment {bodySegments.Count + 1}",
            typeof(CapsuleCollider), typeof(Rigidbody), typeof(SnakeBodySegment));
        segment.transform.SetParent(transform, true);
        segment.transform.position = bodySegments.Count > 0
            ? bodySegments[bodySegments.Count - 1].position
            : transform.position - movementDirection * SnakeBodyMesh.LengthPerPickup;

        CapsuleCollider segmentCollider = segment.GetComponent<CapsuleCollider>();
        segmentCollider.direction = 2;
        segmentCollider.isTrigger = true;
        segmentCollider.enabled = false;

        Rigidbody segmentRigidbody = segment.GetComponent<Rigidbody>();
        segmentRigidbody.isKinematic = true;
        segmentRigidbody.useGravity = false;
        segmentRigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        segment.GetComponent<SnakeBodySegment>().Initialize(this);

        bodySegments.Add(segment.transform);
        bodyMesh.SetSegmentCount(bodySegments.Count);

        if (coinCollectedUI != null)
            coinCollectedUI.SetLength(bodySegments.Count + 1);
    }

    private void RemoveTailSegment()
    {
        if (bodySegments.Count > 0)
        {
            int tailIndex = bodySegments.Count - 1;
            bodySegments[tailIndex].gameObject.SetActive(false);
            Destroy(bodySegments[tailIndex].gameObject);
            bodySegments.RemoveAt(tailIndex);
            bodyMesh.SetSegmentCount(bodySegments.Count);
        }

        if (coinCollectedUI != null)
            coinCollectedUI.SetLength(bodySegments.Count + 1);
    }

    private void ResetBodyPath()
    {
        bodyMesh.ResetPath(playArea, HeadPosition,
            transform.forward, transform.up, VisualClearance);
        bodyMesh.Update(0f, VisualClearance, bodySegments);
    }

    private void LateUpdate()
    {
        if (Time.deltaTime > 0f)
            bodyMesh.Update(Time.deltaTime, VisualClearance, bodySegments);
        UpdateThirdPersonCamera();
    }

    private void SetupSnakeAppearance()
    {
        characterController.radius = 0.5f;
        characterController.height = 1f;
        characterController.center = Vector3.zero;
        characterController.skinWidth = 0.05f;
        characterController.minMoveDistance = 0f;
        characterController.stepOffset = 0.1f;
        characterController.slopeLimit = 80f;

        Collider[] rootColliders = GetComponents<Collider>();
        for (int i = 0; i < rootColliders.Length; i++)
        {
            if (rootColliders[i] != characterController)
                rootColliders[i].enabled = false;
        }
        characterController.enabled = true;

        if (TryGetComponent(out MeshRenderer placeholder))
            placeholder.enabled = false;

        snakeVisual = SnakeHead.Create(transform);
        snakeVisual.localScale *= 1.35f;
        float verticalScale = Mathf.Max(0.001f, Mathf.Abs(transform.lossyScale.y));
        snakeVisualBasePosition = Vector3.up * ((VisualClearance - GetHeadSurfaceOffset()) / verticalScale);
        snakeVisual.localPosition = snakeVisualBasePosition;
        snakeVisualBaseScale = snakeVisual.localScale;
    }

    private float VisualClearance => SnakeHead.Clearance * Mathf.Abs(transform.lossyScale.y);

    private void OnDestroy()
    {
        bodyMesh?.Dispose();
        if (trimmedCoinSound != null && trimmedCoinSound != coinSound)
            Destroy(trimmedCoinSound);
    }

    private void UpdateThirdPersonCamera()
    {
        if (mainCamera == null)
            mainCamera = Camera.main;

        if (mainCamera == null)
            return;

        if (!cameraInitialized)
        {
            cameraYaw = targetCameraYaw = transform.eulerAngles.y;
            cameraPitch = targetCameraPitch = Mathf.Clamp(
                Mathf.Atan2(
                    Mathf.Max(0f, cameraOffset.y),
                    Mathf.Max(0.01f, Mathf.Abs(cameraOffset.z))) * Mathf.Rad2Deg,
                minimumCameraPitch,
                maximumCameraPitch);
            cameraDistance = targetCameraDistance = Mathf.Clamp(
                PlayerPrefs.GetFloat("WildCoil.CameraDistance",
                    new Vector2(cameraOffset.y, cameraOffset.z).magnitude),
                minimumCameraDistance,
                maximumCameraDistance);
            previousHeadingYaw = transform.eulerAngles.y;
            mainCamera.fieldOfView = walkFieldOfView;
            cameraInitialized = true;
        }

        float deltaTime = Time.unscaledDeltaTime;
        Vector3 flatForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        float headingYaw = flatForward.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(flatForward, Vector3.up).eulerAngles.y
            : transform.eulerAngles.y;

        Mouse mouse = Mouse.current;
        if (mouse != null && Time.timeScale > 0f)
        {
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 look = mouse.delta.ReadValue();
                targetCameraYaw += look.x * mouseSensitivity;
                targetCameraPitch = Mathf.Clamp(
                    targetCameraPitch - look.y * mouseSensitivity,
                    minimumCameraPitch,
                    maximumCameraPitch);
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                targetCameraDistance = Mathf.Clamp(
                    targetCameraDistance - scroll * cameraZoomSensitivity,
                    minimumCameraDistance,
                    maximumCameraDistance);
            }

            if (mouse.middleButton.wasPressedThisFrame)
            {
                targetCameraYaw = headingYaw;
                targetCameraPitch = Mathf.Clamp(
                    Mathf.Atan2(Mathf.Max(0f, cameraOffset.y), Mathf.Max(0.01f, Mathf.Abs(cameraOffset.z))) * Mathf.Rad2Deg,
                    minimumCameraPitch,
                    maximumCameraPitch);
                targetCameraDistance = Mathf.Clamp(
                    new Vector2(cameraOffset.y, cameraOffset.z).magnitude,
                    minimumCameraDistance,
                    maximumCameraDistance);
            }
        }

        float blend = 1f - Mathf.Exp(-24f * deltaTime);
        cameraYaw = Mathf.LerpAngle(cameraYaw, targetCameraYaw, blend);
        cameraPitch = Mathf.Lerp(cameraPitch, targetCameraPitch, blend);
        cameraDistance = Mathf.Lerp(cameraDistance, targetCameraDistance, blend);

        float moveBlend = Time.timeScale > 0f
            ? Mathf.Clamp01(currentMovementSpeed / Mathf.Max(0.01f, runSpeed))
            : 0f;
        bool runningCamera = Time.timeScale > 0f && (isSprinting || burstRemaining > 0f);
        float bobFrequency = runningCamera ? runCameraBobFrequency : walkCameraBobFrequency;
        float bobAmount = runningCamera ? runCameraBob : walkCameraBob;
        cameraBobTimer += deltaTime * bobFrequency * moveBlend;
        float bobY = Mathf.Sin(cameraBobTimer * Mathf.PI * 2f) * bobAmount * moveBlend;
        float bobX = Mathf.Sin(cameraBobTimer * Mathf.PI) * bobAmount * 0.28f * moveBlend;

        float headingTurn = Mathf.DeltaAngle(previousHeadingYaw, headingYaw);
        previousHeadingYaw = headingYaw;
        float turnScale = Mathf.Max(1f, turnSpeed * Mathf.Max(deltaTime, 0.001f));
        float targetRoll = Mathf.Clamp(-headingTurn / turnScale, -1f, 1f) * maximumCameraTilt;
        cameraRoll = Mathf.Lerp(cameraRoll, targetRoll,
            1f - Mathf.Exp(-cameraTiltSmoothness * deltaTime));

        float targetFov = runningCamera ? runFieldOfView : walkFieldOfView;
        mainCamera.fieldOfView = Mathf.Lerp(
            mainCamera.fieldOfView,
            targetFov,
            1f - Mathf.Exp(-fieldOfViewTransitionSpeed * deltaTime));

        Vector3 focusOffset = Quaternion.Euler(0f, cameraYaw, 0f) * cameraLookOffset;
        Vector3 focus = transform.position + focusOffset +
            transform.up * bobY + transform.right * bobX;
        Quaternion orbitRotation = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
        Vector3 cameraDirection = orbitRotation * Vector3.back;
        Vector3 desiredPosition = focus + cameraDirection * cameraDistance;

        int hitCount = Physics.SphereCastNonAlloc(
            focus,
            0.2f,
            cameraDirection,
            cameraObstructionHits,
            cameraDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        float nearestObstruction = float.PositiveInfinity;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = cameraObstructionHits[i];
            if (hit.collider == null ||
                hit.transform == transform ||
                hit.transform.IsChildOf(transform) ||
                hit.collider.GetComponentInParent<SnakeBodySegment>() != null ||
                hit.collider.GetComponentInParent<SpawnedObjectHandler>() != null ||
                hit.collider.GetComponentInParent<EnemySnake>() != null ||
                hit.distance >= nearestObstruction)
            {
                continue;
            }

            nearestObstruction = hit.distance;
        }

        if (nearestObstruction < float.PositiveInfinity)
        {
            float safeDistance = Mathf.Max(0.25f, nearestObstruction - cameraObstructionMargin);
            desiredPosition = focus + cameraDirection * safeDistance;
            float currentDistance = Vector3.Dot(
                mainCamera.transform.position - focus, cameraDirection);
            if (currentDistance > safeDistance + 0.03f)
            {
                // Pull in immediately only if the camera has crossed into the obstacle.
                cameraVelocity = Vector3.zero;
                mainCamera.transform.position = desiredPosition;
            }
            else
            {
                mainCamera.transform.position = Vector3.SmoothDamp(
                    mainCamera.transform.position,
                    desiredPosition,
                    ref cameraVelocity,
                    cameraSmoothTime,
                    Mathf.Infinity,
                    deltaTime);
            }
        }
        else
        {
            mainCamera.transform.position = Vector3.SmoothDamp(
                mainCamera.transform.position,
                desiredPosition,
                ref cameraVelocity,
                cameraSmoothTime,
                Mathf.Infinity,
                deltaTime);
        }

        mainCamera.transform.rotation = Quaternion.LookRotation(
            focus - mainCamera.transform.position,
            Vector3.up) * Quaternion.Euler(0f, 0f, cameraRoll);
    }

}

public sealed class SnakeBodySegment : MonoBehaviour
{
    public playerscript Owner { get; private set; }

    public void Initialize(playerscript owner)
    {
        Owner = owner;
    }
}
