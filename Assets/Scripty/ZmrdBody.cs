using UnityEngine;

public class ZmrdCrawlerBody : MonoBehaviour
{
    [Header("Test Path (LineRenderer)")]
    [Tooltip("Pro testování sem pøetáhni LineRenderer – nepøítel pùjde podle jeho bodù")]
    public LineRenderer testPathLine;
    public bool loopPath = true;
    public bool startAtFirstPoint = true;

    [Header("Movement & AI Settings")]
    public float moveSpeed = 3.8f;
    public float waypointReachDistance = 0.25f;

    [Header("Crawl Rhythm & Randomness")]
    public float pullDuration = 0.24f;
    public float pullDurationVariance = 0.06f;

    public float pauseDuration = 0.26f;
    public float pauseDurationVariance = 0.1f;

    public float pullSpeedMultiplier = 2.5f;
    public float pullSpeedVariance = 0.5f;

    [Range(0f, 1f)]
    public float pauseSpeedMultiplier = 0.08f;

    [Header("Organic Body Sway (Bez rotace)")]
    public float bodySwayAmplitude = 0.12f;
    public float bodySwayFrequency = 2.6f;

    [Header("Limb Groups")]
    public ZmrdLimb[] groupA;
    public ZmrdLimb[] groupB;

    [Header("Debug Info")]
    public Vector3 targetDestination;
    public bool isMovingToTarget = false;

    private Vector3 corePosition;
    private int currentPointIndex = 0;

    private bool isPulling = false;
    private float phaseTimer = 0f;
    private float currentPullDuration;
    private float currentPauseDuration;
    private float currentPullMultiplier;
    private float swaySeed;
    private float idleTwitchTimer = 0f;

    void Start()
    {
        swaySeed = Random.Range(0f, 1000f);
        RollNextPullStats();
        RollNextPauseStats();
        currentPauseDuration *= 0.4f;

        if (testPathLine != null && testPathLine.positionCount > 0)
        {
            currentPointIndex = 0;
            Vector3 firstPoint = GetLinePointWorld(0);

            if (startAtFirstPoint)
            {
                transform.position = firstPoint;
                currentPointIndex = testPathLine.positionCount > 1 ? 1 : 0;
            }

            corePosition = transform.position;
            SetDestination(GetLinePointWorld(currentPointIndex));
        }
        else
        {
            corePosition = transform.position;
            targetDestination = corePosition;
            isMovingToTarget = false;
        }
    }

    void Update()
    {
        UpdateLinePath();

        if (isMovingToTarget)
        {
            MoveTowardsTarget();
        }
        else
        {
            HandleStandingIdle();
        }
    }

    private void UpdateLinePath()
    {
        if (testPathLine == null || testPathLine.positionCount == 0) return;

        targetDestination = GetLinePointWorld(currentPointIndex);

        float dist = Vector3.Distance(corePosition, targetDestination);
        if (dist <= waypointReachDistance)
        {
            currentPointIndex++;

            if (currentPointIndex >= testPathLine.positionCount)
            {
                if (loopPath || testPathLine.loop)
                {
                    currentPointIndex = 0;
                }
                else
                {
                    currentPointIndex = testPathLine.positionCount - 1;
                    isMovingToTarget = false;
                    return;
                }
            }

            targetDestination = GetLinePointWorld(currentPointIndex);
            isMovingToTarget = true;
        }
    }

    private Vector3 GetLinePointWorld(int index)
    {
        Vector3 pos = testPathLine.GetPosition(index);
        return testPathLine.useWorldSpace ? pos : testPathLine.transform.TransformPoint(pos);
    }

    public void SetDestination(Vector3 destination)
    {
        if (!isMovingToTarget)
        {
            corePosition = transform.position;
        }
        targetDestination = destination;
        isMovingToTarget = true;
    }

    public void Stop()
    {
        isMovingToTarget = false;
    }

    private void MoveTowardsTarget()
    {
        Vector3 toTarget = targetDestination - corePosition;
        float distance = toTarget.magnitude;

        if (distance <= waypointReachDistance && testPathLine == null)
        {
            isMovingToTarget = false;
            return;
        }

        Vector3 moveDir = distance > 0.001f ? toTarget.normalized : transform.forward;
        UpdateAllLimbsContext(moveDir, true);

        float speedMult = UpdateCrawlCycle(moveDir);
        corePosition = Vector3.MoveTowards(corePosition, targetDestination, moveSpeed * speedMult * Time.deltaTime);

        Vector3 swayOffset = CalculateOrganicBodySway(moveDir);
        transform.position = corePosition + swayOffset;
    }

    private float UpdateCrawlCycle(Vector3 moveDir)
    {
        phaseTimer += Time.deltaTime;

        if (!isPulling)
        {
            if (phaseTimer >= currentPauseDuration)
            {
                // Pøechod z pauzy do zábìru: volné ruce se okamžitì pøisají ke skále
                isPulling = true;
                phaseTimer = 0f;
                RollNextPullStats();
                ForceGrabAllLimbs();
            }

            return pauseSpeedMultiplier;
        }
        else
        {
            float t = Mathf.Clamp01(phaseTimer / Mathf.Max(0.05f, currentPullDuration));
            float accelCurve = Mathf.Sin(Mathf.Pow(t, 0.65f) * Mathf.PI);
            float currentMult = Mathf.Lerp(pauseSpeedMultiplier, currentPullMultiplier, accelCurve);

            if (phaseTimer >= currentPullDuration)
            {
                isPulling = false;
                phaseTimer = 0f;
                RollNextPauseStats();
            }

            return currentMult;
        }
    }

    private void HandleStandingIdle()
    {
        isPulling = false;
        phaseTimer = 0f;
        UpdateAllLimbsContext(transform.forward, false);

        idleTwitchTimer -= Time.deltaTime;
        if (idleTwitchTimer <= 0f)
        {
            idleTwitchTimer = Random.Range(0.25f, 0.65f);
            ZmrdLimb randomLimb = GetRandomLimb();
            if (randomLimb != null)
            {
                randomLimb.TriggerRegrab();
            }
        }
    }

    private void UpdateAllLimbsContext(Vector3 moveDir, bool isMoving)
    {
        if (groupA != null)
        {
            for (int i = 0; i < groupA.Length; i++)
                if (groupA[i] != null) groupA[i].UpdateMovementContext(moveDir, isMoving);
        }

        if (groupB != null)
        {
            for (int i = 0; i < groupB.Length; i++)
                if (groupB[i] != null) groupB[i].UpdateMovementContext(moveDir, isMoving);
        }
    }

    private void ForceGrabAllLimbs()
    {
        if (groupA != null)
        {
            for (int i = 0; i < groupA.Length; i++)
                if (groupA[i] != null) groupA[i].ForceAttemptGrab();
        }

        if (groupB != null)
        {
            for (int i = 0; i < groupB.Length; i++)
                if (groupB[i] != null) groupB[i].ForceAttemptGrab();
        }
    }

    private ZmrdLimb GetRandomLimb()
    {
        int totalA = groupA != null ? groupA.Length : 0;
        int totalB = groupB != null ? groupB.Length : 0;
        int total = totalA + totalB;
        if (total == 0) return null;

        int index = Random.Range(0, total);
        return index < totalA ? groupA[index] : groupB[index - totalA];
    }

    private void RollNextPullStats()
    {
        currentPullDuration = Mathf.Max(0.1f, pullDuration + Random.Range(-pullDurationVariance, pullDurationVariance));
        currentPullMultiplier = Mathf.Max(0.6f, pullSpeedMultiplier + Random.Range(-pullSpeedVariance, pullSpeedVariance));
    }

    private void RollNextPauseStats()
    {
        currentPauseDuration = Mathf.Max(0.08f, pauseDuration + Random.Range(-pauseDurationVariance, pauseDurationVariance));
    }

    private Vector3 CalculateOrganicBodySway(Vector3 moveDir)
    {
        if (bodySwayAmplitude <= 0.001f) return Vector3.zero;

        float t = Time.time * bodySwayFrequency + swaySeed;
        float n1 = (Mathf.PerlinNoise(t, 0f) - 0.5f) * 2f;
        float n2 = (Mathf.PerlinNoise(0f, t) - 0.5f) * 2f;

        Vector3 right = Vector3.Cross(Vector3.up, moveDir);
        if (right.sqrMagnitude < 0.001f) right = transform.right;
        right.Normalize();

        Vector3 up = Vector3.Cross(moveDir, right).normalized;
        return (right * n1 + up * n2) * bodySwayAmplitude;
    }

    private void OnDrawGizmosSelected()
    {
        if (isMovingToTarget)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawSphere(targetDestination, 0.25f);
            Gizmos.DrawLine(transform.position, targetDestination);
        }
    }
}