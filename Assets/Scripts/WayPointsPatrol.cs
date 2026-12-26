using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class WayPointsPatrol : MonoBehaviour
{
    public Transform[] wayPoints;
    NavMeshAgent agent;
    int next;
    float retryAfter;

    // 等场景中的 NavMeshSurface 完成 OnEnable，再把巡逻者放上网格。
    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.enabled = true;
    }

    void Update()
    {
        if (!agent.isActiveAndEnabled || !agent.isOnNavMesh || agent.pathPending ||
            wayPoints == null || wayPoints.Length == 0 || Time.time < retryAfter) return;
        if (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + 0.02f) return;

        // 跳过缺失路点；全部不可达时限频重试。
        retryAfter = Time.time + 0.25f;
        for (int i = 0; i < wayPoints.Length; i++)
        {
            var target = wayPoints[next];
            next = (next + 1) % wayPoints.Length;
            if (target && agent.SetDestination(target.position)) break;
        }
    }
}
