using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;

/// <summary>两幅画分别挂到对应的 XR 插槽后，才可拉开线索房的门。</summary>
public class PaintingDoorUnlock : HingedDoorPuzzle
{
    [Serializable]
    public class PaintingBinding : IXRSelectFilter, IXRHoverFilter
    {
        public XRSocketInteractor socket;
        public string socketName;
        public XRGrabInteractable painting;
        public string paintingName;

        Rigidbody body;
        Pose home;
        BoxCollider frame;
        Pose carryTarget;
        PaintingDoorUnlock puzzle;

        public bool Loose => body && !body.isKinematic && !Carried && painting && !painting.isSelected;
        public bool Carried { get; private set; }
        public bool Seated => socket && painting && socket.IsSelecting(painting);
        public bool Near => Vector3.Distance(painting.transform.position, socket.transform.position) <= puzzle.snapDistance;
        public bool canProcess => true;

        // 两个插槽共用同一交互层。只显示并接受对应的画，不让错画或把手占用插槽。
        bool Accept(IXRInteractor interactor, IXRInteractable target)
        {
            if (Carried || !ReferenceEquals(target, painting)) return false;
            if (ReferenceEquals(interactor, socket)) return Seated || Near;
            return !puzzle.lockOnSeat || !Seated;
        }

        public bool Process(IXRSelectInteractor hand, IXRSelectInteractable item) => Accept(hand, item);
        public bool Process(IXRHoverInteractor hand, IXRHoverInteractable item) => Accept(hand, item);

        public void Connect(PaintingDoorUnlock owner)
        {
            puzzle = owner;
            if (!socket) socket = GameObject.Find(socketName)?.GetComponent<XRSocketInteractor>();
            if (!painting) painting = GameObject.Find(paintingName)?.GetComponent<XRGrabInteractable>();
            if (!socket || !painting)
            {
                Debug.LogError($"挂画机关缺少配置：{paintingName} / {socketName}", owner);
                return;
            }

            home = new Pose(painting.transform.position, painting.transform.rotation);
            body = painting.GetComponent<Rigidbody>();
            frame = painting.GetComponent<BoxCollider>();
            painting.trackScale = false;
            painting.throwOnDetach = false;
            painting.selectFilters.Add(this);
            painting.hoverFilters.Add(this);
            painting.selectExited.AddListener(AfterRelease);

            // 插槽的可视标记很小，将触发体单独扩大，精确吸附范围由 Near 统一判断。
            if (socket.TryGetComponent(out BoxCollider box) && box.isTrigger)
            {
                var scale = socket.transform.lossyScale;
                box.size = new Vector3(0.55f / scale.x, 0.55f / scale.y, 2f * owner.snapDistance / scale.z);
            }
            socket.selectFilters.Add(this);
            socket.hoverFilters.Add(this);
            socket.selectEntered.AddListener(OnSeated);
            socket.selectExited.AddListener(OnRemoved);
        }

        public void Disconnect()
        {
            if (!body) return;
            if (Carried) ResetPose();
            if (painting)
            {
                painting.selectFilters.Remove(this);
                painting.hoverFilters.Remove(this);
                painting.selectExited.RemoveListener(AfterRelease);
            }
            if (!socket) return;
            socket.selectFilters.Remove(this);
            socket.hoverFilters.Remove(this);
            socket.selectEntered.RemoveListener(OnSeated);
            socket.selectExited.RemoveListener(OnRemoved);
        }

        void OnSeated(SelectEnterEventArgs args) => puzzle.Evaluate();
        void OnRemoved(SelectExitEventArgs args) => puzzle.Evaluate();
        void AfterRelease(SelectExitEventArgs args)
        {
            // XR 松手会恢复抓取前的刚体状态。初始画架上的画是固定的，松手后要解除固定。
            if (!painting.isSelected && !Carried) Drop();
        }

        void Drop()
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.velocity = body.angularVelocity = Vector3.zero;
            body.WakeUp();
        }

        public void PhysicsStep()
        {
            if (!body || body.isKinematic || Seated) return;
            if (!Carried && !painting.isSelected)
            {
                // 掉在地面的画可以再次拾取。只有掉出关卡才回画架。
                if (body.position.y < -1f) ResetPose();
                return;
            }

            float dt = Time.fixedDeltaTime;
            if (Carried)
            {
                body.velocity = (carryTarget.position - body.position) / dt;
                var rotation = carryTarget.rotation * Quaternion.Inverse(body.rotation);
                rotation.ToAngleAxis(out float angle, out Vector3 axis);
                body.angularVelocity = axis * (Mathf.DeltaAngle(0, angle) * Mathf.Deg2Rad / dt);
            }

            // 主场景地板在 y=0。按下一物理帧的朝向计算最低角，防止转动画框时边角穿地。
            Vector3 spin = Vector3.ClampMagnitude(body.angularVelocity, body.maxAngularVelocity);
            Quaternion next = body.rotation;
            if (spin.sqrMagnitude > .0001f)
                next = Quaternion.AngleAxis(spin.magnitude * dt * Mathf.Rad2Deg, spin.normalized) * next;
            Vector3 up = Quaternion.Inverse(next) * Vector3.up;
            Vector3 half = Vector3.Scale(frame.size, frame.transform.lossyScale) * .5f;
            float reach = Mathf.Abs(up.x) * half.x + Mathf.Abs(up.y) * half.y + Mathf.Abs(up.z) * half.z;
            Vector3 velocity = body.velocity;
            velocity.y = Mathf.Max(velocity.y, (reach - body.worldCenterOfMass.y) / dt);
            body.velocity = Vector3.ClampMagnitude(velocity, 8f);
        }

        public void SetCarried(bool carried)
        {
            Carried = carried;
            if (!carried) { Drop(); return; }
            carryTarget = new Pose(body.position, body.rotation);
            body.isKinematic = false;
            body.useGravity = false;
        }

        public void Follow(Vector3 position, Quaternion rotation)
        {
            carryTarget = new Pose(position, rotation);
        }

        public void ResetPose()
        {
            Carried = false;
            body.isKinematic = true;
            body.useGravity = false;
            body.position = home.position;
            body.rotation = home.rotation;
        }
    }

    [SerializeField] PaintingBinding[] paintings = Array.Empty<PaintingBinding>();
    [SerializeField] bool relockOnRemove;
    [SerializeField] bool lockOnSeat = true;
    [SerializeField, Min(0.1f)] float snapDistance = 0.60f;
    public UnityEvent onDoorsUnlocked = new UnityEvent();
    public int PaintingCount => paintings.Length;
    public int SeatedCount { get; private set; }
    public int CarriedIndex { get; private set; } = -1;

    void Awake()
    {
        SetupDoors("door");
        foreach (var item in paintings) item?.Connect(this);
    }

    void Start() => Evaluate();

    void FixedUpdate()
    {
        foreach (var item in paintings) item?.PhysicsStep();
    }

    void Evaluate()
    {
        SeatedCount = 0;
        foreach (var item in paintings)
            if (item != null && item.Seated) SeatedCount++;

        bool complete = PaintingCount > 0 && SeatedCount == PaintingCount;
        if (complete == IsUnlocked || (!complete && !relockOnRemove)) return;
        SetUnlocked(complete);
        if (complete) onDoorsUnlocked?.Invoke();
    }

    protected override void OnDestroy()
    {
        foreach (var item in paintings) item?.Disconnect();
        base.OnDestroy();
    }

    PaintingBinding GetItem(int index) => index >= 0 && index < PaintingCount ? paintings[index] : null;
    public Transform GetPainting(int index) => GetItem(index)?.painting?.transform;
    public Transform GetSocket(int index) => GetItem(index)?.socket?.transform;
    public bool IsSeated(int index) => GetItem(index)?.Seated == true;

    public bool IsHeld(int index)
    {
        var item = GetItem(index);
        return item != null && (item.Carried || (item.painting && item.painting.isSelected && !item.Seated));
    }

    public bool CanCarry(int index)
    {
        var item = GetItem(index);
        return CarriedIndex < 0 && item != null && item.socket && item.painting &&
            item.painting.isActiveAndEnabled && (!item.painting.isSelected || (!lockOnSeat && item.Seated));
    }

    public bool TryBeginCarry(int index)
    {
        if (!CanCarry(index)) return false;
        var item = paintings[index];
        if (item.Seated)
            item.socket.interactionManager.SelectExit((IXRSelectInteractor)item.socket, item.painting);
        item.SetCarried(true);
        CarriedIndex = index;
        return true;
    }

    public void MoveCarried(Vector3 position, Quaternion rotation)
    {
        if (CarriedIndex >= 0) paintings[CarriedIndex].Follow(position, rotation);
    }

    public void DropCarried()
    {
        if (CarriedIndex < 0) return;
        paintings[CarriedIndex].SetCarried(false);
        CarriedIndex = -1;
    }

    public bool CanSeat(int paintingIndex, int socketIndex)
    {
        return CarriedIndex >= 0 && paintingIndex == CarriedIndex && paintingIndex == socketIndex &&
            !paintings[socketIndex].socket.hasSelection && paintings[paintingIndex].Near;
    }

    public bool TrySeat(int paintingIndex, int socketIndex)
    {
        if (!CanSeat(paintingIndex, socketIndex)) return false;
        var item = paintings[paintingIndex];
        var manager = item.socket.interactionManager;
        IXRSelectInteractor socket = item.socket;
        if (!manager || !item.socket.isActiveAndEnabled) return false;

        // 不模拟控制器输入。桌面释放也经过 XR 选择过滤、原生吸附及 selectEntered 事件。
        item.SetCarried(false);
        if (manager.CanSelect(socket, item.painting)) manager.SelectEnter(socket, item.painting);
        if (!item.Seated)
        {
            item.SetCarried(true);
            return false;
        }
        CarriedIndex = -1;
        return true;
    }

    public int RecallLoosePaintings()
    {
        int count = 0;
        for (int i = 0; i < PaintingCount; i++)
            if (paintings[i]?.Loose == true && ResetPainting(i)) count++;
        return count;
    }

    public bool ResetPainting(int index)
    {
        var item = GetItem(index);
        if (item == null || !item.painting || item.painting.isSelected) return false;
        if (CarriedIndex == index) CarriedIndex = -1;
        item.ResetPose();
        return true;
    }
}
