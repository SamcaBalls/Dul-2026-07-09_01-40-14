using UnityEngine;

public class SimpleEnemyAI : MonoBehaviour
{
    public ZmrdCrawlerBody crawlerBody;
    public Transform playerTransform;
    public float chaseDistance = 15f;

    void Update()
    {
        if (crawlerBody == null || playerTransform == null) return;

        float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);

        // Pokud je hráè v dosahu, jdi po nìm
        if (distanceToPlayer <= chaseDistance)
        {
            crawlerBody.SetDestination(playerTransform.position);
        }
    }
}