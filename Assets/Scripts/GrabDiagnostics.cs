using System.Text;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>临时挂在可抓取物体上。先看悬停，再看选择，最后检查刚体与距离。</summary>
public class GrabDiagnostics : MonoBehaviour
{
    [Tooltip("进入游戏时检查组件和交互层")]
    public bool runOnStart = true;
    [Tooltip("按间隔打印刚体状态及各交互器的距离")]
    public bool logRuntime = true;
    [Min(0f)] public float logInterval = 1f;
    public bool printInteractorDetails = true;

    XRGrabInteractable grab;
    float nextLog;

    void OnEnable()
    {
        if (!TryGetComponent(out grab))
        {
            Debug.LogWarning("[抓取诊断] 缺少 XRGrabInteractable，无法监听抓取事件。", this);
            return;
        }
        grab.hoverEntered.AddListener(HoverEnter);
        grab.hoverExited.AddListener(HoverExit);
        grab.selectEntered.AddListener(SelectEnter);
        grab.selectExited.AddListener(SelectExit);
    }

    void OnDisable()
    {
        if (!grab) return;
        grab.hoverEntered.RemoveListener(HoverEnter);
        grab.hoverExited.RemoveListener(HoverExit);
        grab.selectEntered.RemoveListener(SelectEnter);
        grab.selectExited.RemoveListener(SelectExit);
    }

    void HoverEnter(HoverEnterEventArgs e) => LogEvent("HOVER ENTER", e.interactorObject);
    void HoverExit(HoverExitEventArgs e) => LogEvent("HOVER EXIT", e.interactorObject);
    void SelectEnter(SelectEnterEventArgs e) => LogEvent("SELECT ENTER", e.interactorObject);
    void SelectExit(SelectExitEventArgs e) => LogEvent("SELECT EXIT", e.interactorObject);
    void LogEvent(string action, IXRInteractor source) =>
        Debug.Log($"[抓取诊断] {name} {action} {source.GetType().Name} / {source.transform.name}", this);

    void Start()
    {
        if (runOnStart) DiagnoseStatic();
    }

    void Update()
    {
        if (!logRuntime || Time.time < nextLog) return;
        nextLog = Time.time + logInterval;
        Report(true);
    }

    [ContextMenu("运行静态检查")]
    public void DiagnoseStatic() => Report(false);

    // 禁用的碰撞体没有有效 bounds。常用形状按自身轴向计算，便于排查过薄的画框。
    static Vector3 WorldSize(Collider c)
    {
        var scale = c.transform.lossyScale;
        scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        if (c is BoxCollider box) return Vector3.Scale(box.size, scale);
        if (c is SphereCollider ball) return Vector3.one * (2f * ball.radius * Mathf.Max(scale.x, scale.y, scale.z));
        if (!(c is CapsuleCollider cap)) return c.bounds.size;
        int axis = cap.direction;
        float diameter = 2f * cap.radius * Mathf.Max(scale[(axis + 1) % 3], scale[(axis + 2) % 3]);
        var size = Vector3.one * diameter;
        size[axis] = Mathf.Max(diameter, cap.height * scale[axis]);
        return size;
    }

    void Report(bool runtime)
    {
        var log = new StringBuilder($"[抓取诊断] {name} 位置 {transform.position:F2} 静态标记 {gameObject.isStatic}\n");
        var item = GetComponent<XRGrabInteractable>();
        if (!item) log.AppendLine("缺少 XRGrabInteractable");
        else if (!runtime)
            log.AppendLine($"抓取启用 {item.enabled} 层 {item.interactionLayers.value} 模式 {item.selectMode} 抛掷倍率 {item.throwVelocityScale}");
        if (TryGetComponent(out Rigidbody body))
            log.AppendLine($"刚体运动学 {body.isKinematic} 重力 {body.useGravity} 休眠 {body.IsSleeping()}");
        else log.AppendLine("缺少 Rigidbody");

        var colliders = GetComponentsInChildren<Collider>(true);
        if (!runtime)
        {
            log.AppendLine($"碰撞体 {colliders.Length} 个");
            foreach (var c in colliders)
            {
                var size = WorldSize(c);
                float thickness = Mathf.Min(size.x, size.y, size.z);
                log.AppendLine($"{c.name} {c.GetType().Name} 启用 {c.enabled} 触发器 {c.isTrigger} 世界尺寸 {size:F3} 最短边 {thickness:F3} m");
            }
        }

        var hands = FindObjectsByType<XRBaseInteractor>(FindObjectsSortMode.None);
        log.AppendLine($"交互器 {hands.Length} 个");
        foreach (var hand in hands)
        {
            int layers = hand.interactionLayers.value;
            bool overlap = item && (item.interactionLayers.value & layers) != 0;
            log.Append($"{hand.name} {hand.GetType().Name} 启用 {hand.enabled} 层 {layers} 匹配 {overlap}");
            if (runtime)
            {
                var point = hand.transform.position;
                float distance = float.PositiveInfinity;
                foreach (var c in colliders)
                {
                    if (!c.enabled || !c.gameObject.activeInHierarchy) continue;
                    var closest = c is MeshCollider mesh && !mesh.convex ? c.bounds.ClosestPoint(point) : c.ClosestPoint(point);
                    distance = Mathf.Min(distance, Vector3.Distance(point, closest));
                }
                log.Append($" 中心 {Vector3.Distance(point, transform.position):F2} m");
                log.Append(float.IsInfinity(distance) ? " 无有效碰撞体" : $" 表面 {distance:F2} m");
            }
            if (printInteractorDetails && hand is XRDirectInteractor)
            {
                var trigger = hand.GetComponent<Collider>();
                float radius = trigger is SphereCollider s ? s.radius : trigger is CapsuleCollider cap ? cap.radius : 0f;
                log.Append(trigger ? $" {trigger.GetType().Name} 触发器 {trigger.isTrigger} 半径 {radius:F3} m" : " 缺少 Collider");
            }
            log.AppendLine();
        }
        Debug.Log(log.ToString(), this);
    }
}
