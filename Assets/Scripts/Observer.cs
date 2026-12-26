using UnityEngine;

public class Observer : MonoBehaviour
{
    public Transform Player;
    public PlayerAttributes playerAttributes;
    public float damage = 25f;
    public float damageInterval = 1f;
    float nextHit;

    // 只在视野体相交时检测，传送、禁用玩家或多个触发体不会留下持续扣血状态。
    void OnTriggerStay(Collider other)
    {
        if (!isActiveAndEnabled || Time.time < nextHit ||
            !PlayerAttributes.IsPlayerBody(other, ref playerAttributes)) return;

        // 检测到身体中心的有限线段。跳过拾取范围和手柄触发器，实体墙与门仍能遮挡。
        if (Physics.Linecast(transform.position, other.bounds.center, out var hit,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            !other.transform.IsChildOf(hit.collider.transform)) return;

        nextHit = Time.time + Mathf.Max(Time.fixedDeltaTime, damageInterval);
        playerAttributes.Hurt(damage);
    }
}
