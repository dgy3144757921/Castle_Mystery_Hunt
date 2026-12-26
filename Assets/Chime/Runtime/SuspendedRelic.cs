using UnityEngine;

/// <summary>只移动拾取物的外观，触发范围保持固定。</summary>
public sealed class SuspendedRelic : MonoBehaviour
{
    Vector3 anchor;
    Quaternion start;
    float phase;

    void Start()
    {
        anchor = transform.position;
        start = transform.rotation;
        phase = anchor.x + anchor.z;
    }

    void Update()
    {
        float t = Time.time + phase;
        transform.SetPositionAndRotation(anchor + Vector3.up * (0.055f * Mathf.Sin(t * 1.8f)),
            start * Quaternion.Euler(8f, t * 39f, 5f * Mathf.Sin(t)));
    }
}
