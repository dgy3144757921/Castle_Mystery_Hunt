using UnityEngine;

/// <summary>向前走时，开场铭牌升入拱顶。玩家始终可以自由转头和移动。</summary>
public sealed class FoyerNotice : MonoBehaviour
{
    [SerializeField] Transform head;
    [SerializeField, Min(0.2f)] float liftTime = 1.15f;

    Vector3 origin;
    float elapsed;
    public bool Reading { get; private set; } = true;

    void Start() => origin = transform.position;

    void Update()
    {
        if (Reading)
        {
            if (head.position.z < origin.z - 1.96f && Mathf.Abs(head.position.x - origin.x) < 1.6f)
                return;
            Reading = false;
        }

        elapsed += Time.deltaTime;
        transform.position = origin + Vector3.up * Mathf.SmoothStep(0, 3.2f, elapsed / liftTime);
        if (elapsed >= liftTime) gameObject.SetActive(false);
    }
}
