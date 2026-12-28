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
        bool initialKinematic;
        float returnAt;
        PaintingDoorUnlock puzzle;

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
            initialKinematic = body.isKinematic;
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
        void AfterRelease(SelectExitEventArgs args) => returnAt = Time.time + 8f;

        public void RecoverIfLost()
        {
            if (!body || Carried || painting.isSelected) return;
            if (body.position.y < home.position.y - 1f || (returnAt > 0f && Time.time >= returnAt))
                ResetPose();
        }

        // 桌面携带发生在相机前方。暂时取消碰撞，避免手持的画卡住人物或自行落入插槽。
        public void SetCarried(bool carried)
        {
            Carried = carried;
            body.detectCollisions = !carried;
            body.isKinematic = carried || initialKinematic;
            returnAt = 0f;
        }

        public void ResetPose()
        {
            SetCarried(false);
            if (!body.isKinematic) body.velocity = body.angularVelocity = Vector3.zero;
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
        foreach (var item in paintings) item?.RecoverIfLost();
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

    public bool ResetPainting(int index)
    {
        var item = GetItem(index);
        if (item == null || !item.painting || item.painting.isSelected) return false;
        if (CarriedIndex == index) CarriedIndex = -1;
        item.ResetPose();
        return true;
    }
}
