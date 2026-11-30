using UnityEngine;

public class ZmrdLimb : MonoBehaviour
{
    [Header("Transforms & Visuals")]
    public Transform shoulder;
    public Transform ikTarget;
    [Tooltip("Sem pøetáhni objekt s meshem konèetiny")]
    public Transform limbMeshRoot;

    [Header("Limiting & Reach")]
    public float maxArmLength = 1.9f;
    public float minArmFraction = 0.35f;
    [Tooltip("Jak moc dopøedu ve smìru pohybu se ruka natáhne pøi novém chytu")]
    public float reachForwardBias = 0.95f;

    [Header("Frequent Re-Grabbing")]
    [Tooltip("Jak daleko se musí posunout ideální bod, aby se ruka pustila a pøehmátla")]
    public float regrabDistance = 0.45f;
    [Tooltip("Minimální doba držení jednoho chytu pøi pohybu (s)")]
    public float minHoldTime = 0.18f;
    [Tooltip("Maximální doba držení jednoho chytu pøi pohybu (s)")]
    public float maxHoldTime = 0.42f;
    [Tooltip("Jak dlouho trvá pøesun ruky na nový chyt (s)")]
    public float regrabDelayMin = 0.06f;
    public float regrabDelayMax = 0.15f;

    [Header("Visibility & Regrab Motion")]
    [Tooltip("Po jaké dobì bez chytu (ve vzduchu / idle) mesh zmizí (s). Bìhem rychlého pøehmátnutí zùstane viditelný.")]
    public float hideMeshAfterIdleTime = 0.4f;
    [Tooltip("Rychlost pøesunu viditelné ruky vzduchem pøi pøehmatávání")]
    public float regrabMoveSpeed = 22f;
    [Tooltip("Jak vysoko se ruka zvedne od stìny pøi pøehmatávání")]
    public float regrabLiftHeight = 0.18f;

    [Header("Grab Feel & Randomness")]
    [Tooltip("Náhodný rozptyl místa chytu na stìnì (m)")]
    public float grabRandomRadius = 0.22f;
    [Tooltip("Rychlost zacvaknutí ruky do stìny")]
    public float snapSpeed = 32f;
    [Tooltip("Lehké zhoupnutí/zapružení ruky hned po pøisátí")]
    public float grabDigInDepth = 0.06f;

    [Header("Organic Idle (Vzduch)")]
    [Tooltip("Rychlost plavání/zpoždìní ruky za tìlem, když visí v prostoru")]
    public float idleMoveSpeed = 4f;
    [Tooltip("Jak moc se ruka houpe/vlní, když nenajde stìnu")]
    public float idleSwayAmount = 0.15f;
    [Tooltip("Rychlost pøirozeného houpání")]
    public float idleSwaySpeed = 2f;

    [Header("Cave Detection")]
    public Vector3 rayDirection = new Vector3(-0.4f, -0.2f, 0.8f);
    public float rayDistance = 2.8f;
    public float sphereCastRadius = 0.25f;
    public LayerMask environmentLayer;

    private Renderer[] cachedRenderers;
    private bool isGrabbed = false;
    private bool isMeshVisible = true;

    private Vector3 plantedPos;
    private Quaternion plantedRot;
    private Vector3 lastValidNormal = Vector3.up;

    private Vector3 currentMoveDir = Vector3.forward;
    private bool bodyIsMoving = false;

    private float holdTimer = 0f;
    private float currentMaxHoldTime = 0.3f;
    private float ungrabbedTimer = 0f;
    private float totalUngrabbedTime = 0f;
    private float currentRegrabDelay = 0.1f;
    private float grabImpactTimer = 1f;

    private float swayPhaseOffset;

    public bool IsGrounded => isGrabbed;
    public Vector3 LastValidNormal => lastValidNormal;

    void Awake()
    {
        if (limbMeshRoot != null)
        {
            cachedRenderers = limbMeshRoot.GetComponentsInChildren<Renderer>(true);
        }
        else
        {
            cachedRenderers = GetComponentsInChildren<Renderer>(true);
        }
    }

    void Start()
    {
        swayPhaseOffset = Random.Range(0f, 100f);

        if (shoulder != null)
        {
            lastValidNormal = shoulder.up;
        }

        holdTimer = Random.Range(0f, maxHoldTime);
        currentMaxHoldTime = Random.Range(minHoldTime, maxHoldTime);

        if (!TryGrabSurface(0.2f))
        {
            isGrabbed = false;
            totalUngrabbedTime = hideMeshAfterIdleTime;
            SetMeshVisible(false);
        }
    }

    public void UpdateMovementContext(Vector3 moveDir, bool isMoving)
    {
        bodyIsMoving = isMoving;
        if (moveDir.sqrMagnitude > 0.001f)
        {
            currentMoveDir = moveDir.normalized;
        }
    }

    public void ForceAttemptGrab()
    {
        if (!isGrabbed)
        {
            TryGrabSurface(reachForwardBias);
        }
    }

    public void TriggerRegrab()
    {
        ReleaseHand();
    }

    void LateUpdate()
    {
        if (shoulder == null || ikTarget == null) return;

        float dt = Mathf.Max(Time.deltaTime, 0.0001f);

        if (isGrabbed)
        {
            totalUngrabbedTime = 0f;
            SetMeshVisible(true);

            holdTimer += dt;
            grabImpactTimer = Mathf.Min(1f, grabImpactTimer + dt * 10f);

            float distFromShoulder = Vector3.Distance(shoulder.position, plantedPos);
            bool overstretched = distFromShoulder > maxArmLength * 1.02f;

            if (bodyIsMoving)
            {
                FindCaveSurface(currentMoveDir, reachForwardBias, out Vector3 idealPos, out _, out bool hitFound);
                float distToIdeal = Vector3.Distance(plantedPos, idealPos);

                bool shouldRegrab = overstretched ||
                                    (holdTimer >= minHoldTime && distToIdeal > regrabDistance) ||
                                    (holdTimer >= currentMaxHoldTime && hitFound);

                if (shouldRegrab)
                {
                    ReleaseHand();
                    return;
                }
            }
            else if (overstretched)
            {
                ReleaseHand();
                return;
            }

            float impactOffset = Mathf.Sin(grabImpactTimer * Mathf.PI) * (1f - grabImpactTimer) * grabDigInDepth;
            Vector3 finalPos = plantedPos - lastValidNormal * impactOffset;

            ikTarget.position = Vector3.Lerp(ikTarget.position, finalPos, dt * snapSpeed);
            ikTarget.rotation = Quaternion.Slerp(ikTarget.rotation, plantedRot, dt * snapSpeed);
        }
        else
        {
            totalUngrabbedTime += dt;
            if (totalUngrabbedTime >= hideMeshAfterIdleTime)
            {
                SetMeshVisible(false);
            }

            ungrabbedTimer += dt;

            float bias = bodyIsMoving ? reachForwardBias : 0.25f;
            FindCaveSurface(currentMoveDir, bias, out Vector3 previewPos, out Vector3 previewNormal, out bool hitFound);

            bool canReach = hitFound && (Vector3.Distance(shoulder.position, previewPos) <= maxArmLength * 1.05f);

            Vector3 liftedTarget;
            Quaternion targetRot;
            float currentSpeed;

            if (canReach)
            {
                liftedTarget = previewPos + previewNormal * regrabLiftHeight;
                targetRot = CalculateGripRotation(previewNormal);
                currentSpeed = regrabMoveSpeed;
            }
            else
            {
                Vector3 baseDir = shoulder.TransformDirection(rayDirection.normalized);
                Vector3 searchDir = (baseDir + currentMoveDir * bias).normalized;

                targetRot = Quaternion.LookRotation(searchDir, shoulder.up);

                float t = (Time.time + swayPhaseOffset) * idleSwaySpeed;
                Vector3 sway = new Vector3(Mathf.Sin(t), Mathf.Cos(t * 1.3f), Mathf.Sin(t * 1.7f)) * idleSwayAmount;
                sway = shoulder.TransformDirection(sway);

                liftedTarget = shoulder.position + searchDir * (maxArmLength * 0.75f) + sway;
                currentSpeed = idleMoveSpeed;
            }

            liftedTarget = ClampToArmReach(liftedTarget);

            ikTarget.position = Vector3.Lerp(ikTarget.position, liftedTarget, dt * currentSpeed);
            ikTarget.rotation = Quaternion.Slerp(ikTarget.rotation, targetRot, dt * currentSpeed);

            if (ungrabbedTimer >= currentRegrabDelay)
            {
                if (!TryGrabSurface(bias))
                {
                    ungrabbedTimer = 0f;
                    currentRegrabDelay = Random.Range(regrabDelayMin, regrabDelayMax);
                }
            }
        }
    }

    private void ReleaseHand()
    {
        isGrabbed = false;
        ungrabbedTimer = 0f;
        currentRegrabDelay = Random.Range(regrabDelayMin, regrabDelayMax);
    }

    private bool TryGrabSurface(float forwardBias)
    {
        FindCaveSurface(currentMoveDir, forwardBias, out Vector3 hitPos, out Vector3 hitNormal, out bool hitFound);

        if (hitFound)
        {
            Vector3 randomOffset = Vector3.ProjectOnPlane(Random.insideUnitSphere * grabRandomRadius, hitNormal);
            Vector3 candidatePos = ClampToArmReach(hitPos + randomOffset);

            if (Vector3.Distance(shoulder.position, candidatePos) <= maxArmLength)
            {
                plantedPos = candidatePos;
                lastValidNormal = hitNormal;
                plantedRot = CalculateGripRotation(hitNormal);

                holdTimer = 0f;
                currentMaxHoldTime = Random.Range(minHoldTime, maxHoldTime);
                grabImpactTimer = 0f;

                isGrabbed = true;
                totalUngrabbedTime = 0f;
                SetMeshVisible(true);
                return true;
            }
        }

        isGrabbed = false;
        return false;
    }

    private void SetMeshVisible(bool visible)
    {
        if (isMeshVisible == visible) return;
        isMeshVisible = visible;

        if (cachedRenderers != null)
        {
            for (int i = 0; i < cachedRenderers.Length; i++)
            {
                if (cachedRenderers[i] != null)
                {
                    cachedRenderers[i].enabled = visible;
                }
            }
        }
    }

    private void FindCaveSurface(Vector3 moveDir, float forwardBias, out Vector3 bestPos, out Vector3 bestNormal, out bool hitFound)
    {
        Vector3 baseDir = shoulder.TransformDirection(rayDirection.normalized);
        Vector3 searchDir = (baseDir + moveDir * forwardBias).normalized;

        Vector3 castOrigin = shoulder.position - searchDir * 0.15f;
        float totalCastDist = rayDistance + 0.15f;

        if (Physics.Raycast(castOrigin, searchDir, out RaycastHit hit, totalCastDist, environmentLayer, QueryTriggerInteraction.Ignore))
        {
            bestPos = hit.point;
            bestNormal = hit.normal;
            hitFound = true;
            return;
        }

        if (Physics.SphereCast(castOrigin, sphereCastRadius, searchDir, out hit, totalCastDist, environmentLayer, QueryTriggerInteraction.Ignore))
        {
            bestPos = hit.point;
            bestNormal = hit.normal;
            hitFound = true;
            return;
        }

        Vector3 fallbackOrigin = shoulder.position + lastValidNormal * 0.15f;
        if (Physics.Raycast(fallbackOrigin, -lastValidNormal, out hit, totalCastDist, environmentLayer, QueryTriggerInteraction.Ignore))
        {
            bestPos = hit.point;
            bestNormal = hit.normal;
            hitFound = true;
            return;
        }

        bestPos = shoulder.position + searchDir * (maxArmLength * 0.75f);
        bestNormal = shoulder.up;
        hitFound = false;
    }

    private Vector3 ClampToArmReach(Vector3 worldPos)
    {
        Vector3 offset = worldPos - shoulder.position;
        float dist = offset.magnitude;
        float minLen = maxArmLength * minArmFraction;

        if (dist < minLen && dist > 0.0001f)
            return shoulder.position + offset.normalized * minLen;
        if (dist > maxArmLength)
            return shoulder.position + offset.normalized * maxArmLength;

        return worldPos;
    }

    private Quaternion CalculateGripRotation(Vector3 surfaceNormal)
    {
        if (surfaceNormal.sqrMagnitude < 0.001f)
            surfaceNormal = Vector3.up;

        Vector3 forward = Vector3.ProjectOnPlane(shoulder.forward, surfaceNormal);
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.ProjectOnPlane(shoulder.up, surfaceNormal);
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.ProjectOnPlane(shoulder.right, surfaceNormal);

        return Quaternion.LookRotation(forward.normalized, surfaceNormal.normalized);
    }

    private void OnDrawGizmosSelected()
    {
        if (shoulder == null) return;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(shoulder.position, maxArmLength);

        Vector3 worldRayDir = shoulder.TransformDirection(rayDirection.normalized);
        Gizmos.color = isGrabbed ? Color.green : Color.red;
        Gizmos.DrawRay(shoulder.position, worldRayDir * rayDistance);
    }
}