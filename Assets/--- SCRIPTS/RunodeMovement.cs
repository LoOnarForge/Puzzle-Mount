using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class RunodeMovement : MonoBehaviour
{
    [Header("MOVEMENT:")]
    public float moveSpeed = 5f;

    [Header("FALLING:")]
    public float fallAcceleration = 18f;
    public float maxFallSpeed = 10f;

    [Header("ROTATION:")]
    // When false, the player cannot rotate this cube in-game. Random rotation on start is unaffected.
    public bool isRotatable = true;

    [Header("RANDOM ROTATION:")]
    public bool randomRotateOnStart = true;

    [Header("DEBUG:")]
    public bool isMovingPos = false;
    // Set by SlipperySurfaceZone during auto-slide; linear step lerp instead of SmoothStep.
    public bool isSlipping = false;
    // 1 = normal step speed while slipping; zone ramps down over the slide trip.
    public float slipSpeedMultiplier = 1f;
    [SerializeField] private bool isGrounded;
    public bool isRotating { get; private set; }

    public bool IsGrounded => CheckGroundedWithRaycast();
    public bool IsBusy => isMovingPos || isRotating || isFalling;

    [Header("PHYSICS LAYERS:")]
    [SerializeField] private LayerMask groundCheckMask = 0;
    [SerializeField] private LayerMask obstructionCheckMask = 0;

    private Rigidbody rb;
    private Transform visualParent;
    private RunodeCube runodeCube;
    private bool wasGrounded;
    private bool isFalling;
    private bool codeMovementSuspended;
    private const int FallSearchMinY = -256;

    // Stores the rotation as it was set in the Editor
    private Quaternion baseRotation;
    public Quaternion BaseRotation => baseRotation;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (rb == null)
            return;

        visualParent = transform.GetChild(0);

        // Capture the base rotation before any randomization happens
        if (visualParent != null)
        {
            baseRotation = visualParent.localRotation;
        }

        runodeCube = GetComponent<RunodeCube>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.constraints = RigidbodyConstraints.FreezeRotation;
    }
    private void Start()
    {
        if (rb == null)
            return;

        if (randomRotateOnStart)
        {
            ApplyRandomRotation();
        }

        SnapToGrid();
    }

    private void FixedUpdate()
    {
        if (rb == null)
            return;

        isGrounded = CheckGroundedWithRaycast();

        if (!wasGrounded && isGrounded && runodeCube != null)
        {
            runodeCube.RefreshCubeAndAdjacentConnections();
        }

        wasGrounded = isGrounded;

        if (codeMovementSuspended || IsBusy || isGrounded)
            return;

        if (TryGetFallTarget(out Vector3 fallTarget))
            StartCoroutine(FallTo(fallTarget));
        else if (transform.position.y > FallSearchMinY + 0.0001f)
            StartCoroutine(FallTo(default, untilGrounded: true));
    }

    public void SetKinematic(bool kinematic)
    {
        codeMovementSuspended = kinematic;

        if (rb == null)
            return;

        rb.isKinematic = true;
        rb.useGravity = false;
    }

    private void SnapToGrid()
    {
        ApplyGridPosition(transform.position);
    }

    // Rotates the visual mesh only — colliders and triggers stay in place.
    public void RotateVisual(float rotationY)
    {
        if (visualParent != null)
        {
            visualParent.Rotate(0, rotationY, 0);
        }
    }

    // Returns which direction to push based on where Tim is standing relative to this Runode.
    public Vector3 GetRelativePushDirection(Transform pusherTransform)
    {
        Vector3 offset = transform.position - pusherTransform.position;

        if (Mathf.Abs(offset.x) > Mathf.Abs(offset.z))
        {
            return new Vector3(Mathf.Sign(offset.x), 0, 0);
        }
        else
        {
            return new Vector3(0, 0, Mathf.Sign(offset.z));
        }
    }

    // Returns true if this cube is allowed to move one step in the given direction.
    public bool CanPushSingle(Vector3 direction)
    {
        if (rb == null) return false;
        if (IsBusy) return false;
        if (!CheckGroundedWithRaycast()) return false;

        Vector3 pushDir = GetGridDirection(direction);
        if (pushDir == Vector3.zero) return false;

        Vector3 snappedStart = new Vector3(Mathf.Round(transform.position.x), transform.position.y, Mathf.Round(transform.position.z));
        Vector3 destinationCell = snappedStart + pushDir;

        // --- RoughZone: multi-cube stacks cannot move on or through rough cells (see RoughZone.cs) ---
        if (RoughZone.BlocksStackPush(this, snappedStart, destinationCell))
            return false;
        // --- end RoughZone ---

        // --- OneWayZone: allowed push direction only on shark-skin cells (see OneWayZone.cs) ---
        if (OneWayZone.BlocksPush(snappedStart, pushDir))
            return false;
        // --- end OneWayZone ---

        return IsPositionClear(destinationCell);

        // --- RoughZone: multi-cube stacks cannot move on or through rough cells (see RoughZone.cs) ---
        if (RoughZone.BlocksStackPush(this, snappedStart, destinationCell))
            return false;
        // --- end RoughZone ---

        return IsPositionClear(destinationCell);

        // --- RoughZone: multi-cube stacks cannot move on or through rough cells (see RoughZone.cs) ---
        if (RoughZone.BlocksStackPush(this, snappedStart, destinationCell))
            return false;
        // --- end RoughZone ---

        return IsPositionClear(destinationCell);
    }

    // Starts moving this cube one grid step in the given direction.
    public void PushSingle(Vector3 direction)
    {
        if (rb == null) return;

        Vector3 pushDir = GetGridDirection(direction);
        Vector3 snappedStart = new Vector3(Mathf.Round(transform.position.x), transform.position.y, Mathf.Round(transform.position.z));
        StartCoroutine(MoveTo(snappedStart + pushDir, pushDir));
    }

    private bool CheckGroundedWithRaycast()
    {
        return IsGroundedAt(transform.position);
    }

    private bool IsGroundedAt(Vector3 worldPosition)
    {
        int mask = groundCheckMask == 0 ? ~0 : groundCheckMask;
        return Physics.Raycast(worldPosition + Vector3.up * 0.1f, Vector3.down, 0.7f, mask);
    }

    private bool TryGetFallTarget(out Vector3 targetPosition)
    {
        float x = Mathf.Round(transform.position.x);
        float z = Mathf.Round(transform.position.z);
        float currentY = transform.position.y;

        int startCell = Mathf.FloorToInt(currentY);
        for (int cellY = startCell; cellY >= FallSearchMinY; cellY--)
        {
            if (cellY >= currentY - 0.01f)
                continue;

            Vector3 test = new Vector3(x, cellY, z);
            if (!IsGroundedAt(test))
                continue;

            targetPosition = test;
            return true;
        }

        targetPosition = default;
        return false;
    }

    private Vector3 GetGridDirection(Vector3 direction)
    {
        direction.y = 0;
        direction.Normalize();

        if (Mathf.Abs(direction.x) > Mathf.Abs(direction.z))
        {
            return direction.x > 0 ? Vector3.right : Vector3.left;
        }
        else if (Mathf.Abs(direction.z) > 0.1f)
        {
            return direction.z > 0 ? Vector3.forward : Vector3.back;
        }

        return Vector3.zero;
    }

    private bool IsPositionClear(Vector3 position)
    {
        int mask = obstructionCheckMask == 0 ? ~0 : obstructionCheckMask;
        Collider[] overlapping = Physics.OverlapBox(position, Vector3.one * 0.45f, Quaternion.identity, mask);

        foreach (Collider col in overlapping)
        {
            if (col.gameObject == gameObject || col.isTrigger) continue;

            RunodeMovement otherRunode = col.GetComponent<RunodeMovement>();
            if (otherRunode != null)
            {
                Vector3 otherPos = otherRunode.transform.position;

                if (Mathf.Abs(otherPos.x - transform.position.x) < 0.1f &&
                    Mathf.Abs(otherPos.z - transform.position.z) < 0.1f)
                {
                    continue;
                }
            }

            return false;
        }

        return true;
    }

    private System.Collections.IEnumerator MoveTo(Vector3 targetPosition, Vector3 direction)
    {
        RunodeLine[] lines = runodeCube.GetLines();
        foreach (RunodeLine line in lines)
        {
            if (line.IsPowered)
                line.PowerDownLine();
        }

        isMovingPos = true;
        Vector3 startPos = new Vector3(
            Mathf.Round(transform.position.x),
            transform.position.y,
            Mathf.Round(transform.position.z));
        transform.position = startPos;

        targetPosition.y = startPos.y;

        float elapsed = 0f;
        float moveTime = 1f / moveSpeed;
        if (isSlipping)
            moveTime /= Mathf.Max(slipSpeedMultiplier, 0.01f);

        while (elapsed < moveTime)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / moveTime;
            float progress = isSlipping ? t : Mathf.SmoothStep(0f, 1f, t);

            Vector3 currentPos = Vector3.Lerp(startPos, targetPosition, progress);
            currentPos.y = startPos.y; // Strict vertical lock

            transform.position = currentPos;

            yield return null;
        }

        ApplyGridPosition(targetPosition);
        isMovingPos = false;

        if (runodeCube != null)
            runodeCube.RefreshCubeAndAdjacentConnections();
    }

    private IEnumerator FallTo(Vector3 targetPosition, bool untilGrounded = false)
    {
        if (runodeCube != null)
        {
            RunodeLine[] lines = runodeCube.GetLines();
            foreach (RunodeLine line in lines)
            {
                if (line.IsPowered)
                    line.PowerDownLine();
            }
        }

        isFalling = true;

        Vector3 startPos = new Vector3(
            Mathf.Round(transform.position.x),
            transform.position.y,
            Mathf.Round(transform.position.z));
        transform.position = startPos;

        if (!untilGrounded)
            targetPosition = new Vector3(startPos.x, Mathf.Round(targetPosition.y), startPos.z);

        float fallVelocity = 0f;
        float slip = isSlipping ? Mathf.Max(slipSpeedMultiplier, 0.01f) : 1f;
        float acceleration = fallAcceleration * slip;
        float speedCap = maxFallSpeed * slip;
        float targetY = untilGrounded ? FallSearchMinY : targetPosition.y;

        while (untilGrounded
            ? !CheckGroundedWithRaycast() && transform.position.y > FallSearchMinY + 0.0001f
            : transform.position.y > targetY + 0.0001f)
        {
            float dt = Time.deltaTime;
            fallVelocity = Mathf.Min(fallVelocity + acceleration * dt, speedCap);

            float newY = transform.position.y - fallVelocity * dt;
            if (!untilGrounded && newY <= targetY)
                newY = targetY;
            else if (untilGrounded && newY < FallSearchMinY)
                newY = FallSearchMinY;

            transform.position = new Vector3(startPos.x, newY, startPos.z);

            yield return null;
        }

        ApplyGridPosition(untilGrounded ? transform.position : targetPosition);
        isFalling = false;

        if (runodeCube != null)
            runodeCube.RefreshCubeAndAdjacentConnections();
    }

    private void ApplyGridPosition(Vector3 position)
    {
        transform.position = new Vector3(
            Mathf.Round(position.x),
            Mathf.Round(position.y),
            Mathf.Round(position.z));
        Physics.SyncTransforms();
    }

    private void ApplyRandomRotation()
    {
        float xRot = Random.Range(0, 4) * 90f;
        float yRot = Random.Range(0, 4) * 90f;
        float zRot = Random.Range(0, 4) * 90f;

        if (visualParent != null)
        {
            visualParent.localRotation = Quaternion.Euler(xRot, yRot, zRot);
        }
    }

    // === MOVED FROM Tim scripts during merge ===

    private RunodeMovement[] allCubesCache = null;
    private float lastCubesCacheTime = 0f;
    private const float CACHE_REFRESH_INTERVAL = 1.0f;

    private RunodeMovement[] GetAllCubesOptimized()
    {
        float currentTime = Time.time;
        if (allCubesCache == null || currentTime - lastCubesCacheTime > CACHE_REFRESH_INTERVAL)
        {
            allCubesCache = Object.FindObjectsByType<RunodeMovement>();
            lastCubesCacheTime = currentTime;
        }
        return allCubesCache;
    }

    public RunodeMovement[] GetStack()
    {
        List<RunodeMovement> stack = new List<RunodeMovement> { this };
        RunodeMovement[] allCubes = GetAllCubesOptimized();
        Vector3 basePos = transform.position;
        foreach (RunodeMovement cube in allCubes)
        {
            if (cube == null || cube == this) continue;
            Vector3 cubePos = cube.transform.position;
            bool isAligned = Mathf.Abs(cubePos.x - basePos.x) < 0.1f && Mathf.Abs(cubePos.z - basePos.z) < 0.1f;
            bool isAbove = cubePos.y > basePos.y;
            if (isAligned && isAbove) stack.Add(cube);
        }
        stack.Sort((a, b) => a.transform.position.y.CompareTo(b.transform.position.y));
        return stack.ToArray();
    }

    public bool IsInStackRange(int maxDepth)
    {
        RunodeMovement[] stack = GetStack();
        for (int i = 0; i < Mathf.Min(maxDepth, stack.Length); i++)
        {
            if (stack[i] == this) return true;
        }
        return false;
    }

    public bool IsVisibleFrom(Transform observer, Vector3 targetPoint, LayerMask layerMask)
    {
        Vector3 cubeCenter = transform.position;
        Vector3 right = observer.right;
        Vector3 back = -observer.forward;

        Vector3[] origins = new Vector3[]
        {
            observer.position + Vector3.up * 1.7f,
            observer.position + Vector3.up * 1.0f,
            observer.position + Vector3.up * 1.0f + right * 0.35f + back * 0.3f,
            observer.position + Vector3.up * 1.0f - right * 0.35f + back * 0.3f,
            observer.position + Vector3.up * 1.35f + right * 0.35f + back * 0.2f,
            observer.position + Vector3.up * 0.75f - right * 0.35f + back * 0.2f,
        };

        int hitCount = 0;

        foreach (Vector3 origin in origins)
        {
            Vector3 dir = (cubeCenter - origin);
            float maxDist = dir.magnitude;
            Vector3 rayDir = dir.normalized;

            Vector3 currentOrigin = origin;
            float remainingDist = maxDist + 0.1f;

            for (int i = 0; i < 3; i++)
            {
                if (remainingDist <= 0f) break;

                if (!Physics.Raycast(currentOrigin, rayDir, out RaycastHit hit, remainingDist, layerMask))
                    break;

                if (hit.collider.transform.IsChildOf(observer))
                {
                    remainingDist -= hit.distance;
                    currentOrigin = hit.point + rayDir * 0.01f;
                    continue;
                }

                RunodeMovement hitCube = hit.collider.GetComponentInParent<RunodeMovement>();
                if (hitCube == this)
                {
                    hitCount++;
                    break;
                }

                if (hitCube != null && IsSameStackBelow(hitCube))
                {
                    remainingDist -= hit.distance;
                    currentOrigin = hit.point + rayDir * 0.01f;
                    continue;
                }

                break;
            }

            if (hitCount >= 2) return true;
        }

        return hitCount >= 2;
    }

    private bool IsSameStackBelow(RunodeMovement other)
    {
        Vector3 myPos = transform.position;
        Vector3 otherPos = other.transform.position;
        bool isAligned = Mathf.Abs(otherPos.x - myPos.x) < 0.1f && Mathf.Abs(otherPos.z - myPos.z) < 0.1f;
        bool isBelow = otherPos.y < myPos.y;
        return isAligned && isBelow;
    }

    public static Vector3 GetCardinalAxis(Vector3 v)
    {
        float absX = Mathf.Abs(v.x);
        float absY = Mathf.Abs(v.y);
        float absZ = Mathf.Abs(v.z);

        if (absX > absY && absX > absZ) return Vector3.right * Mathf.Sign(v.x);
        if (absY > absX && absY > absZ) return Vector3.up * Mathf.Sign(v.y);
        return Vector3.forward * Mathf.Sign(v.z);
    }

    public IEnumerator RotateVisualSmooth(float degrees, Vector3 worldAxis, float duration, float squashAmount)
    {
        RunodeLine[] lines = runodeCube.GetLines();
        foreach (RunodeLine line in lines)
        {
            if (line.IsPowered)
                line.PowerDownLine();
        }

        if (visualParent == null) yield break;

        isRotating = true;

        Transform targetTransform = visualParent;
        Quaternion startRotation = targetTransform.localRotation;
        Vector3 rotAxis = transform.InverseTransformDirection(worldAxis);

        Quaternion targetRotation = Quaternion.AngleAxis(degrees, rotAxis) * startRotation;

        Vector3 targetEuler = targetRotation.eulerAngles;
        targetEuler.x = Mathf.Round(targetEuler.x / 90f) * 90f;
        targetEuler.y = Mathf.Round(targetEuler.y / 90f) * 90f;
        targetEuler.z = Mathf.Round(targetEuler.z / 90f) * 90f;
        targetRotation = Quaternion.Euler(targetEuler);

        Quaternion overshootRot = Quaternion.AngleAxis(degrees + (degrees > 0 ? 5f : -5f), rotAxis) * startRotation;

        float elapsedTime = 0f;
        Vector3 originalScale = targetTransform.localScale;

        while (elapsedTime < duration)
        {
            elapsedTime += Time.deltaTime;
            float t = elapsedTime / duration;

            if (t < 0.8f) targetTransform.localRotation = Quaternion.Slerp(startRotation, overshootRot, t / 0.8f);
            else targetTransform.localRotation = Quaternion.Slerp(overshootRot, targetRotation, (t - 0.8f) / 0.2f);

            float squash = Mathf.Sin(t * Mathf.PI) * squashAmount;
            targetTransform.localScale = new Vector3(originalScale.x * (1 + squash), originalScale.y * (1 - squash), originalScale.z * (1 + squash));
            yield return null;
        }

        targetTransform.localRotation = targetRotation;

        float bounceTime = duration * 0.5f;
        float bElapsed = 0;
        while (bElapsed < bounceTime)
        {
            bElapsed += Time.deltaTime;
            float bt = bElapsed / bounceTime;
            float bounceSquash = Mathf.Sin(bt * Mathf.PI) * (squashAmount * 0.5f);
            targetTransform.localScale = new Vector3(originalScale.x * (1 - bounceSquash), originalScale.y * (1 + bounceSquash), originalScale.z * (1 - bounceSquash));
            yield return null;
        }
        targetTransform.localScale = originalScale;

        isRotating = false;

        runodeCube.RefreshCubeAndAdjacentConnections();
    }
}