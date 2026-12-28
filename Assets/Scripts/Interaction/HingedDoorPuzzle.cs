using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>画廊和出口共用的双扇铰链门。子类只负责解锁条件。</summary>
public abstract class HingedDoorPuzzle : MonoBehaviour
{
    public enum HingeMode { OwnTransform, MeshOuterEdge }

    [Serializable]
    public class DoorBinding
    {
        public XRGrabInteractable handle;
        public string handleName;
        public Transform doorLeaf;
        public string doorLeafName;
        public Transform doorRoot;
        public HingeMode hingeMode;
        public float openSign = 1f;
        [Range(1f, 120f)] public float maxAngle = 60f;
        [Min(0.1f)] public float angularGain = 1.6f;
        [Min(1f)] public float followSharpness = 20f;

        Transform pivot;
        Vector3 leafCenter, halfSize;
        readonly Collider[] contacts = new Collider[32];
        Transform hand;
        InteractionLayerMask handLayers;
        Vector3 startPoint, pointInHand;
        float startAngle, targetAngle;
        public float Angle { get; private set; }

        public void Connect(Transform frame, int directLayers)
        {
            // 同一预制体在场景中有两套同名门扇，只在该门内查找。
            var root = doorRoot ? doorRoot : frame.parent;
            if (!handle) handle = root.Find(handleName)?.GetComponent<XRGrabInteractable>();
            if (!doorLeaf) doorLeaf = root.Find(doorLeafName);
            if (!handle || !doorLeaf)
            {
                Debug.LogError($"[{root.name}] 门扇或把手缺失：{doorLeafName} / {handleName}", root);
                return;
            }

            // 将网格包围盒的八角转换到门框坐标系。两座门朝向不同，均以本地 X 确定外缘。
            var mesh = doorLeaf.GetComponentInChildren<MeshRenderer>();
            var local = mesh.localBounds;
            var toFrame = frame.worldToLocalMatrix * mesh.localToWorldMatrix;
            var bounds = new Bounds(toFrame.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? local.min.x : local.max.x,
                    (i & 2) == 0 ? local.min.y : local.max.y, (i & 4) == 0 ? local.min.z : local.max.z);
                bounds.Encapsulate(toFrame.MultiplyPoint3x4(corner));
            }

            pivot = new GameObject(doorLeafName + " Hinge").transform;
            pivot.SetParent(frame, false);
            pivot.localPosition = hingeMode == HingeMode.OwnTransform
                ? frame.InverseTransformPoint(doorLeaf.position)
                : bounds.center + Vector3.right * (Mathf.Sign(bounds.center.x) * bounds.extents.x);
            doorLeaf.SetParent(pivot, true);
            handle.transform.SetParent(pivot, true);
            leafCenter = bounds.center - pivot.localPosition;
            halfSize = bounds.extents;

            // 原始门扇只有网格。实体碰撞随转轴一起转动，关门时既挡玩家也挡视线。
            if (!doorLeaf.GetComponentInChildren<Collider>())
            {
                var box = pivot.gameObject.AddComponent<BoxCollider>();
                box.center = leafCenter;
                box.size = bounds.size;
            }

            handLayers = handle.interactionLayers;
            handLayers.value |= directLayers;
            handle.trackPosition = handle.trackRotation = handle.trackScale = false;
            handle.throwOnDetach = false;
            handle.forceGravityOnDetach = false;
            var body = handle.GetComponent<Rigidbody>();
            // 插值会把手柄拉回上一帧的世界坐标，阻塞已经打开的门洞。
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
            body.useGravity = false;
            handle.selectEntered.AddListener(Grab);
            handle.selectExited.AddListener(Release);
            AllowGrab(false);
        }

        public void AllowGrab(bool allowed)
        {
            if (!handle) return;
            handle.interactionLayers = allowed ? handLayers : 0;
            if (!allowed) hand = null;
        }

        public void Disconnect()
        {
            if (!handle) return;
            handle.selectEntered.RemoveListener(Grab);
            handle.selectExited.RemoveListener(Release);
        }

        void Grab(SelectEnterEventArgs args)
        {
            // XRI 会先解除父子关系。把手应始终跟随门扇，而非自由跟随手柄。
            handle.transform.SetParent(pivot, true);
            var interactor = args.interactorObject;
            hand = interactor.GetAttachTransform(args.interactableObject);
            if (!hand) hand = interactor.transform;
            startPoint = handle.transform.position;
            if (interactor is XRRayInteractor ray &&
                ray.TryGetHitInfo(out var hit, out _, out _, out bool valid) && valid)
                startPoint = hit;
            pointInHand = hand.InverseTransformPoint(startPoint);
            startAngle = targetAngle = Angle;
        }

        void Release(SelectExitEventArgs args)
        {
            hand = null;
            // 松手后保留角度；已经拉至限位的门完成最后一小段缓动。
            if (targetAngle < maxAngle) targetAngle = Angle;
        }

        public bool Open()
        {
            if (!pivot || hand || targetAngle >= maxAngle) return false;
            targetAngle = maxAngle;
            return true;
        }

        bool Blocked(float angle)
        {
            var rotation = pivot.parent.rotation * Quaternion.Euler(0f, openSign * angle, 0f);
            int count = Physics.OverlapBoxNonAlloc(pivot.position + rotation * leafCenter,
                halfSize, contacts, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = contacts[i];
                if (hit.transform.IsChildOf(pivot)) continue;
                // 只拦玩家和可移动实体，忽略门框、地面和手柄模型。
                if (hit is CharacterController || (hit.attachedRigidbody && !hit.attachedRigidbody.isKinematic))
                    return true;
            }
            return count == contacts.Length;
        }

        public bool Tick()
        {
            if (!pivot) return false;
            if (hand)
            {
                var axis = pivot.up;
                var start = Vector3.ProjectOnPlane(startPoint - pivot.position, axis);
                var now = Vector3.ProjectOnPlane(hand.TransformPoint(pointInHand) - pivot.position, axis);
                float swing = Vector3.SignedAngle(start, now, axis);
                targetAngle = Mathf.Clamp(startAngle + swing * openSign * angularGain, 0f, maxAngle);
            }

            if (Angle == targetAngle) return false;
            float rate = hand ? followSharpness : 6f;
            float next = Mathf.Lerp(Angle, targetAngle, 1f - Mathf.Exp(-rate * Time.deltaTime));
            if (Mathf.Abs(next - targetAngle) < 0.05f) next = targetAngle;
            // 分段检查扫过的区域，低帧率下也不能直接跨过薄画框。
            while (Angle != next)
            {
                float step = Mathf.MoveTowards(Angle, next, 1f);
                if (Blocked(step)) break;
                Angle = step;
            }
            pivot.localRotation = Quaternion.Euler(0f, openSign * Angle, 0f);
            return Angle == maxAngle && targetAngle == maxAngle;
        }
    }

    [SerializeField] DoorBinding[] doors = Array.Empty<DoorBinding>();
    public UnityEvent onDoorFullyOpen = new UnityEvent();
    public bool IsUnlocked { get; private set; }

    protected void SetupDoors(string rootName, Transform root = null)
    {
        if (!root) root = GameObject.Find(rootName)?.transform;
        if (!root)
        {
            Debug.LogError("找不到双扇门 " + rootName, this);
            return;
        }

        foreach (var legacy in root.GetComponentsInChildren<SimpleHingeInteractable>(true))
            legacy.gameObject.SetActive(false);

        // 两套门宽度和厚度的缩放不同，先抵消父级缩放以免开门时叶片变形。
        var frame = new GameObject("Hinges").transform;
        frame.SetPositionAndRotation(root.position, root.rotation);
        frame.SetParent(root, true);
        int layers = 0;
        foreach (var hand in FindObjectsOfType<XRDirectInteractor>(true))
            layers |= hand.interactionLayers.value;
        foreach (var door in doors) door?.Connect(frame, layers);
    }

    protected void SetUnlocked(bool unlocked)
    {
        IsUnlocked = unlocked;
        foreach (var door in doors) door?.AllowGrab(unlocked);
    }

    protected virtual void LateUpdate()
    {
        if (!IsUnlocked) return;
        foreach (var door in doors)
            if (door != null && door.Tick()) onDoorFullyOpen?.Invoke();
    }

    protected virtual void OnDestroy()
    {
        foreach (var door in doors) door?.Disconnect();
    }

    DoorBinding GetDoor(int index) => index >= 0 && index < doors.Length ? doors[index] : null;
    public Transform GetHandle(int index) => GetDoor(index)?.handle?.transform;
    public float GetDoorAngle(int index) => GetDoor(index)?.Angle ?? 0f;
    public bool TryOpenDoor(int index) => IsUnlocked && GetDoor(index)?.Open() == true;
}
