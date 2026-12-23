using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// 挂画解锁双开门机关（取代已废除的 PaintingWallReveal）。
///
/// 机关流程：
///   1. 两幅画【同时】挂到各自 XRSocketInteractor 上时，两个门把手解锁；
///   2. 未解锁时门把手的 interactionLayers 置空，VR 手柄无法抓取；
///   3. 抓取把手时，记录「手柄初始姿态 + 门上的抓取点」；拖动过程中按手柄姿态变化
///      把该抓取点带到目标位置，再换算成绕铰链 Y 轴的开门角度（0~maxAngle），
///      因此直接用 VR 手柄绕铰链往外拉即可开门，往回推可归零；
///   4. 松手后保持当前开合角度。
///
/// 说明：
///   - 门扇与把手可直接在 Inspector 绑定；留空时按名字在场景中自动查找，
///     适合 door.prefab 内部的 FixedLeaf / RightPivot 这类没有独立场景引用的对象。
///   - 把手禁用 XRI 的位姿跟随与抛掷（throwOnDetach），改为由本脚本驱动门扇旋转，
///     避免 kinematic Rigidbody 抛掷报错与 XRI 重设父级造成的卡顿/跳变。
/// </summary>
public class PaintingDoorUnlock : MonoBehaviour
{
    /// <summary>铰链的确定方式。</summary>
    public enum HingeMode
    {
        /// <summary>门扇自身 Transform 的位置就是铰链（例如 RightPivot 这类专门的枢轴节点）。</summary>
        OwnTransform,
        /// <summary>按门扇渲染边界的外侧边缘自动计算铰链（例如 FixedLeaf 这类直接挂网格的门扇）。</summary>
        MeshOuterEdge
    }

    [Serializable]
    public class PaintingBinding
    {
        [Header("插孔")]
        [Tooltip("墙上的 XRSocketInteractor")]
        public XRSocketInteractor socket;
        [Tooltip("socket 引用为空时按此名字查找")]
        public string socketName = string.Empty;

        [Header("正确的画")]
        [Tooltip("需要挂入的 XRGrabInteractable；留空表示任意物体挂入都算")]
        public XRGrabInteractable painting;
        [Tooltip("painting 引用为空时按此名字匹配")]
        public string paintingName = string.Empty;

        [NonSerialized] public bool seated;
    }

    [Serializable]
    public class DoorBinding
    {
        [Header("门把手")]
        [Tooltip("可被 VR 手柄抓取的 XRGrabInteractable")]
        public XRGrabInteractable handle;
        [Tooltip("handle 引用为空时按此名字查找")]
        public string handleName = string.Empty;

        [Header("门扇与铰链")]
        [Tooltip("需要绕 Y 轴旋转的门扇（FixedLeaf / RightPivot）")]
        public Transform doorLeaf;
        [Tooltip("doorLeaf 引用为空时按此名字查找")]
        public string doorLeafName = string.Empty;
        [Tooltip("门扇与把手的共同父级（door 根节点）。留空自动取 doorLeaf.parent")]
        public Transform doorRoot;
        [Tooltip("OwnTransform=用门扇自身位置作铰链；MeshOuterEdge=按网格外侧边自动计算")]
        public HingeMode hingeMode = HingeMode.MeshOuterEdge;

        [Header("开合参数")]
        [Tooltip("开门方向 +1 或 -1。若拉扯时门朝里开，改成另一个符号即可。")]
        public float openSign = 1f;
        [Tooltip("最大打开角度（度）")]
        public float maxAngle = 60f;
        [Tooltip("角度增益：1=手柄与门 1:1 跟随，>1 更灵敏")]
        public float angularGain = 1.6f;
        [Tooltip("跟随平滑速度，越大越跟手（建议 15~25）")]
        public float followSharpness = 20f;

        // 兼容旧场景序列化的字段（驱动方式已改为绕铰链角度拖动）
        public float degreesPerMeter = 90f;
        public Vector3 pullAxisLocal = Vector3.zero;
        public float pushBackMultiplier = 1.2f;

        // 运行时状态（不序列化）
        [NonSerialized] public Transform runtimeRoot;
        [NonSerialized] public Vector3 hingeLocal;
        [NonSerialized] public Vector3 hingeWorld;
        [NonSerialized] public Vector3 initialLocalPos;
        [NonSerialized] public Quaternion initialLocalRot;
        [NonSerialized] public Vector3 initialHandleLocalPos;
        [NonSerialized] public Quaternion initialHandleLocalRot;
        [NonSerialized] public Vector3 pullAxisWorld;
        [NonSerialized] public InteractionLayerMask unlockedLayers;
        [NonSerialized] public bool grabbed;
        [NonSerialized] public Transform grabAttach;
        [NonSerialized] public Matrix4x4 grabStartMatrix;
        [NonSerialized] public Vector3 grabStartPoint;
        [NonSerialized] public float grabStartAngle;
        [NonSerialized] public float targetAngle;
        [NonSerialized] public float angle;
        [NonSerialized] public bool reachedMax;
        [NonSerialized] public Transform originalHandleParent;
        [NonSerialized] public Rigidbody handleRigidbody;
        [NonSerialized] public bool originalKinematic;
        [NonSerialized] public bool originalUseGravity;
        [NonSerialized] public bool originalTrackPosition;
        [NonSerialized] public bool originalTrackRotation;
        [NonSerialized] public bool originalTrackScale;
        [NonSerialized] public bool originalThrowOnDetach;
    }

    [Header("挂画机关（全部挂上才解锁门把手）")]
    [SerializeField] PaintingBinding[] paintings = new PaintingBinding[0];

    [Header("双开门（左门 / 右门）")]
    [SerializeField] DoorBinding[] doors = new DoorBinding[0];

    [Header("机关选项")]
    [Tooltip("取下一幅画时是否重新锁门（门角度保持）。默认关闭：机关单向解锁。")]
    [SerializeField] bool relockOnRemove;

    [Header("事件")]
    public UnityEvent onDoorsUnlocked = new UnityEvent();
    public UnityEvent onDoorFullyOpen = new UnityEvent();

    class SocketHandler
    {
        public XRSocketInteractor socket;
        public UnityAction<SelectEnterEventArgs> onEnter;
        public UnityAction<SelectExitEventArgs> onExit;
    }

    class HandleHandler
    {
        public XRGrabInteractable handle;
        public UnityAction<SelectEnterEventArgs> onEnter;
        public UnityAction<SelectExitEventArgs> onExit;
    }

    readonly List<SocketHandler> socketHandlers = new List<SocketHandler>();
    readonly List<HandleHandler> handleHandlers = new List<HandleHandler>();
    readonly List<SimpleHingeInteractable> legacyHingeInteractables = new List<SimpleHingeInteractable>();
    readonly List<bool> legacyHingeEnabled = new List<bool>();

    bool unlocked;

    void Awake()
    {
        if (paintings == null) paintings = new PaintingBinding[0];
        if (doors == null) doors = new DoorBinding[0];

        // 门 prefab 自带的 Hinge / DoorInteractable 球形触发器会绕过挂画机关直接转 RightPivot，
        // 且会抢走射线抓取；本脚本接管双门后将其禁用，避免绕过锁定与双系统打架
        GameObject[] allRoots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
        for (int i = 0; i < allRoots.Length; i++)
        {
            SimpleHingeInteractable[] hinges = allRoots[i].GetComponentsInChildren<SimpleHingeInteractable>(true);
            for (int j = 0; j < hinges.Length; j++)
            {
                legacyHingeInteractables.Add(hinges[j]);
                legacyHingeEnabled.Add(hinges[j].enabled);
                hinges[j].interactionLayers = 0;
                hinges[j].enabled = false;
            }
        }

        // 场景内 Direct 交互器的交互层并集：让左手直接抓取也能抓门把手
        // （射线交互器本身已覆盖把手原来的层，且常为全层掩码，不能并入，否则把手会误入插孔）
        int grabberLayers = 0;
        GameObject[] roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            XRDirectInteractor[] directInteractors = roots[i].GetComponentsInChildren<XRDirectInteractor>(true);
            for (int j = 0; j < directInteractors.Length; j++)
                grabberLayers |= directInteractors[j].interactionLayers.value;
        }

        // ---- 插孔与画 ----
        for (int i = 0; i < paintings.Length; i++)
        {
            PaintingBinding b = paintings[i];
            if (b == null) continue;

            if (b.socket == null && !string.IsNullOrEmpty(b.socketName))
            {
                GameObject go = FindByNameInScene(b.socketName);
                if (go != null) b.socket = go.GetComponent<XRSocketInteractor>();
            }
            if (b.painting == null && !string.IsNullOrEmpty(b.paintingName))
            {
                GameObject go = FindByNameInScene(b.paintingName);
                if (go != null) b.painting = go.GetComponent<XRGrabInteractable>();
            }
            b.seated = false;

            if (b.socket == null) continue;
            int index = i;
            SocketHandler h = new SocketHandler { socket = b.socket };
            h.onEnter = delegate (SelectEnterEventArgs args)
            {
                if (IsCorrectPainting(paintings[index], args.interactableObject))
                {
                    paintings[index].seated = true;
                    Evaluate();
                }
            };
            h.onExit = delegate (SelectExitEventArgs args)
            {
                if (IsCorrectPainting(paintings[index], args.interactableObject))
                {
                    paintings[index].seated = false;
                    Evaluate();
                }
            };
            b.socket.selectEntered.AddListener(h.onEnter);
            b.socket.selectExited.AddListener(h.onExit);
            socketHandlers.Add(h);
        }

        // ---- 门把手与门扇 ----
        for (int i = 0; i < doors.Length; i++)
        {
            DoorBinding d = doors[i];
            if (d == null) continue;

            if (d.handle == null && !string.IsNullOrEmpty(d.handleName))
            {
                GameObject go = FindByNameInScene(d.handleName);
                if (go != null) d.handle = go.GetComponent<XRGrabInteractable>();
            }
            if (d.doorLeaf == null && !string.IsNullOrEmpty(d.doorLeafName))
            {
                GameObject go = FindByNameInScene(d.doorLeafName);
                if (go != null) d.doorLeaf = go.transform;
            }
            if (d.doorLeaf == null)
            {
                Debug.LogWarning("[PaintingDoorUnlock] 找不到门扇：" + d.doorLeafName, this);
                continue;
            }

            d.runtimeRoot = d.doorRoot != null ? d.doorRoot : d.doorLeaf.parent;
            if (d.runtimeRoot == null)
            {
                Debug.LogWarning("[PaintingDoorUnlock] 门扇没有父级：" + d.doorLeaf.name, this);
                continue;
            }

            // 记录关门状态下的初始位姿与铰链
            d.initialLocalPos = d.runtimeRoot.InverseTransformPoint(d.doorLeaf.position);
            d.initialLocalRot = Quaternion.Inverse(d.runtimeRoot.rotation) * d.doorLeaf.rotation;
            d.hingeLocal = ComputeHingeLocal(d.runtimeRoot, d.doorLeaf, d.hingeMode, d.initialLocalPos);
            d.hingeWorld = d.runtimeRoot.TransformPoint(d.hingeLocal);
            d.angle = 0f;
            d.targetAngle = 0f;
            d.reachedMax = false;

            // 门外法线（仅用于日志/诊断，角度驱动已改用绕铰链旋转）
            Vector3 axis = d.pullAxisLocal;
            if (axis.sqrMagnitude < 0.0001f && d.handle != null)
            {
                Vector3 handleLocal = d.runtimeRoot.InverseTransformPoint(d.handle.transform.position);
                axis = handleLocal.z >= 0f ? Vector3.forward : Vector3.back;
            }
            d.pullAxisWorld = axis.sqrMagnitude < 0.0001f
                ? d.runtimeRoot.forward
                : d.runtimeRoot.TransformDirection(axis.normalized).normalized;

            if (d.handle == null)
            {
                Debug.LogWarning("[PaintingDoorUnlock] 找不到门把手：" + d.handleName, this);
                continue;
            }

            // 保存原始交互层；解锁后并入所有抓取交互器的层（Direct + Ray）
            d.unlockedLayers = d.handle.interactionLayers;
            d.unlockedLayers.value |= grabberLayers;

            // 关闭 XRI 的位姿跟随与抛掷：把手由本脚本随门扇驱动
            // （否则 kinematic Rigidbody 松手时会报 "Cannot throw a kinematic Rigidbody"）
            d.originalTrackPosition = d.handle.trackPosition;
            d.originalTrackRotation = d.handle.trackRotation;
            d.originalTrackScale = d.handle.trackScale;
            d.originalThrowOnDetach = d.handle.throwOnDetach;
            d.handle.trackPosition = false;
            d.handle.trackRotation = false;
            d.handle.trackScale = false;
            d.handle.throwOnDetach = false;

            // 把手留在原有的 door 根节点下（FixedLeaf 带 100 倍缩放与 -90° X 旋转，
            // 把把手挂到它下面会造成父子非均匀缩放/剪切导致位姿误差）；
            // 开门时在 ApplyDoorAngle 中按同一铰链把把手一起旋过去
            d.originalHandleParent = d.handle.transform.parent;
            d.initialHandleLocalPos = d.runtimeRoot.InverseTransformPoint(d.handle.transform.position);
            d.initialHandleLocalRot = Quaternion.Inverse(d.runtimeRoot.rotation) * d.handle.transform.rotation;

            d.handleRigidbody = d.handle.GetComponent<Rigidbody>();
            if (d.handleRigidbody != null)
            {
                d.originalKinematic = d.handleRigidbody.isKinematic;
                d.originalUseGravity = d.handleRigidbody.useGravity;
                d.handleRigidbody.isKinematic = true;
                d.handleRigidbody.useGravity = false;
            }

            int index = i;
            HandleHandler h = new HandleHandler { handle = d.handle };
            h.onEnter = delegate (SelectEnterEventArgs args)
            {
                DoorBinding door = doors[index];
                if (!unlocked || door == null || door.doorLeaf == null) return;

                // XRI 的 Grab() 会把把手暂时 SetParent(null)；这里立即挂回 door 根节点，
                // 避免拖动过程中把手脱离门扇、松手时跳变
                if (door.handle.transform.parent != door.runtimeRoot)
                    door.handle.transform.SetParent(door.runtimeRoot, true);

                door.grabbed = true;
                IXRInteractor interactor = args.interactorObject;
                door.grabAttach = interactor != null
                    ? interactor.GetAttachTransform(args.interactableObject)
                    : null;
                if (door.grabAttach == null) door.grabAttach = interactor != null ? interactor.transform : null;
                door.grabStartMatrix = door.grabAttach != null
                    ? door.grabAttach.localToWorldMatrix
                    : Matrix4x4.identity;

                // 优先使用射线命中点，直接抓取则取把手位置
                door.grabStartPoint = door.handle.transform.position;
                XRRayInteractor ray = interactor as XRRayInteractor;
                if (ray != null)
                {
                    Vector3 hitPoint;
                    Vector3 hitNormal;
                    int hitIndex;
                    bool isValidTarget;
                    if (ray.TryGetHitInfo(out hitPoint, out hitNormal, out hitIndex, out isValidTarget)
                        && isValidTarget)
                    {
                        door.grabStartPoint = hitPoint;
                    }
                }

                door.grabStartAngle = door.angle;
                door.targetAngle = door.angle;
                Debug.Log(string.Format("[PaintingDoorUnlock] 抓取把手 {0}，当前角度 {1:F1}°",
                    door.handle.name, door.angle), this);
            };
            h.onExit = delegate (SelectExitEventArgs args)
            {
                DoorBinding door = doors[index];
                if (door == null) return;
                door.grabbed = false;
                door.grabAttach = null;
                Debug.Log(string.Format("[PaintingDoorUnlock] 松开把手 {0}，角度 {1:F1}°",
                    door.handle.name, door.angle), this);
            };
            d.handle.selectEntered.AddListener(h.onEnter);
            d.handle.selectExited.AddListener(h.onExit);
            handleHandlers.Add(h);

            // 初始锁定
            d.handle.interactionLayers = 0;
        }

        unlocked = false;
    }

    void Start()
    {
        // 场景里可能已经把画挂好了：启动时补一次检测
        for (int i = 0; i < paintings.Length; i++)
        {
            PaintingBinding b = paintings[i];
            if (b == null || b.socket == null) continue;
            b.seated = false;
            if (!b.socket.hasSelection) continue;
            IXRSelectInteractable selected = b.socket.interactablesSelected.Count > 0
                ? b.socket.interactablesSelected[0]
                : null;
            b.seated = IsCorrectPainting(b, selected);
        }

        Evaluate();
        Debug.Log(string.Format("[PaintingDoorUnlock] 就绪：{0}/{1} 幅画已挂入，门把手{2}",
            CountSeated(), paintings.Length, unlocked ? "已解锁" : "锁定中"), this);
    }

    /// <summary>在 XRI 动态更新之后、渲染之前驱动门扇，避免落后一帧造成卡顿。</summary>
    void LateUpdate()
    {
        if (!unlocked) return;

        for (int i = 0; i < doors.Length; i++)
        {
            DoorBinding d = doors[i];
            if (d == null || !d.grabbed || d.grabAttach == null || d.doorLeaf == null) continue;

            // 手柄从抓取开始到现在的世界变换增量
            Matrix4x4 delta = d.grabAttach.localToWorldMatrix * d.grabStartMatrix.inverse;
            Vector3 desiredPoint = delta.MultiplyPoint3x4(d.grabStartPoint);

            // 把「抓取点」与「目标点」投影到 doorRoot 的水平面，换算绕铰链的角度差
            Vector3 up = d.runtimeRoot.up;
            Vector3 right = d.runtimeRoot.right;
            Vector3 forward = d.runtimeRoot.forward;
            Vector3 v0 = Vector3.ProjectOnPlane(d.grabStartPoint - d.hingeWorld, up);
            Vector3 v1 = Vector3.ProjectOnPlane(desiredPoint - d.hingeWorld, up);
            if (v0.sqrMagnitude < 0.000001f || v1.sqrMagnitude < 0.000001f) continue;

            float a0 = Mathf.Atan2(Vector3.Dot(v0, forward), Vector3.Dot(v0, right)) * Mathf.Rad2Deg;
            float a1 = Mathf.Atan2(Vector3.Dot(v1, forward), Vector3.Dot(v1, right)) * Mathf.Rad2Deg;
            float deltaAzimuth = Mathf.DeltaAngle(a0, a1);

            // 绕 +Y 正向旋转会使该方位角减小，因此角度增量 = -Δ方位角 * openSign
            float target = d.grabStartAngle - deltaAzimuth * d.openSign * Mathf.Max(0.1f, d.angularGain);
            d.targetAngle = Mathf.Clamp(target, 0f, Mathf.Max(0f, d.maxAngle));

            float dt = Time.deltaTime > 0f ? Time.deltaTime : (1f / 60f);
            float smooth = 1f - Mathf.Exp(-Mathf.Max(1f, d.followSharpness) * dt);
            float angle = Mathf.Lerp(d.angle, d.targetAngle, smooth);
            if (Mathf.Approximately(angle, d.angle)) continue;

            d.angle = angle;
            ApplyDoorAngle(d);

            if (d.angle >= d.maxAngle - 0.01f && !d.reachedMax)
            {
                d.reachedMax = true;
                Debug.Log(string.Format("[PaintingDoorUnlock] 门扇 {0} 已完全打开（{1:F1}°）",
                    d.doorLeaf.name, d.angle), this);
                onDoorFullyOpen?.Invoke();
            }
            else if (d.angle < d.maxAngle - 0.01f)
            {
                d.reachedMax = false;
            }
        }
    }

    void OnDestroy()
    {
        for (int i = 0; i < socketHandlers.Count; i++)
        {
            SocketHandler h = socketHandlers[i];
            if (h.socket == null) continue;
            h.socket.selectEntered.RemoveListener(h.onEnter);
            h.socket.selectExited.RemoveListener(h.onExit);
        }
        socketHandlers.Clear();

        for (int i = 0; i < handleHandlers.Count; i++)
        {
            HandleHandler h = handleHandlers[i];
            if (h.handle == null) continue;
            h.handle.selectEntered.RemoveListener(h.onEnter);
            h.handle.selectExited.RemoveListener(h.onExit);
        }
        handleHandlers.Clear();

        for (int i = 0; i < doors.Length; i++)
        {
            DoorBinding d = doors[i];
            if (d == null) continue;
            if (d.handle != null)
            {
                if (d.originalHandleParent != null && d.handle.transform.parent != d.originalHandleParent)
                    d.handle.transform.SetParent(d.originalHandleParent, true);
                d.handle.trackPosition = d.originalTrackPosition;
                d.handle.trackRotation = d.originalTrackRotation;
                d.handle.trackScale = d.originalTrackScale;
                d.handle.throwOnDetach = d.originalThrowOnDetach;
            }
            if (d.handleRigidbody != null)
            {
                d.handleRigidbody.isKinematic = d.originalKinematic;
                d.handleRigidbody.useGravity = d.originalUseGravity;
            }
        }

        for (int i = 0; i < legacyHingeInteractables.Count; i++)
        {
            if (legacyHingeInteractables[i] != null)
                legacyHingeInteractables[i].enabled = legacyHingeEnabled[i];
        }
    }

    /// <summary>进入插孔的是不是这幅机关要求的画。</summary>
    bool IsCorrectPainting(PaintingBinding b, IXRSelectInteractable interactable)
    {
        if (b == null || interactable == null) return false;
        Transform t = interactable.transform;
        if (t == null) return false;

        if (b.painting != null) return t == b.painting.transform || t.gameObject == b.painting.gameObject;
        if (!string.IsNullOrEmpty(b.paintingName)) return t.gameObject.name == b.paintingName;
        return true;
    }

    int CountSeated()
    {
        int count = 0;
        for (int i = 0; i < paintings.Length; i++)
            if (paintings[i] != null && paintings[i].seated) count++;
        return count;
    }

    /// <summary>所有画都挂上才解锁；取画时按 relockOnRemove 决定是否重新锁定。</summary>
    void Evaluate()
    {
        bool allSeated = paintings != null && paintings.Length > 0 && CountSeated() == paintings.Length;

        if (allSeated && !unlocked) SetDoorsLocked(false);
        else if (!allSeated && unlocked && relockOnRemove) SetDoorsLocked(true);
    }

    void SetDoorsLocked(bool locked)
    {
        unlocked = !locked;
        for (int i = 0; i < doors.Length; i++)
        {
            DoorBinding d = doors[i];
            if (d == null || d.handle == null) continue;
            d.handle.interactionLayers = locked ? 0 : d.unlockedLayers;
            if (locked)
            {
                d.grabbed = false;
                d.grabAttach = null;
            }
        }
        Debug.Log(string.Format("[PaintingDoorUnlock] {0} 幅画齐挂：门把手{1}",
            CountSeated(), locked ? "重新锁定" : "已解锁"), this);
        if (!locked) onDoorsUnlocked?.Invoke();
    }

    /// <summary>绕铰链 Y 轴旋转门扇与门把手（在 doorRoot 局部空间内计算，不改动 prefab 层级）。</summary>
    void ApplyDoorAngle(DoorBinding d)
    {
        Quaternion swing = Quaternion.AngleAxis(d.angle * d.openSign, Vector3.up);
        Vector3 localPos = d.hingeLocal + swing * (d.initialLocalPos - d.hingeLocal);
        d.doorLeaf.position = d.runtimeRoot.TransformPoint(localPos);
        d.doorLeaf.rotation = d.runtimeRoot.rotation * swing * d.initialLocalRot;

        if (d.handle != null)
        {
            Vector3 handleLocal = d.hingeLocal + swing * (d.initialHandleLocalPos - d.hingeLocal);
            d.handle.transform.position = d.runtimeRoot.TransformPoint(handleLocal);
            d.handle.transform.rotation = d.runtimeRoot.rotation * swing * d.initialHandleLocalRot;
        }
    }

    /// <summary>计算铰链在 doorRoot 局部空间中的位置。</summary>
    static Vector3 ComputeHingeLocal(Transform root, Transform leaf, HingeMode mode, Vector3 leafLocalPos)
    {
        if (mode == HingeMode.OwnTransform) return leafLocalPos;

        Renderer rend = leaf.GetComponentInChildren<Renderer>(true);
        if (rend == null || rend.bounds.size.sqrMagnitude < 0.000001f) return leafLocalPos;

        Bounds b = rend.bounds;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3(
                (i & 1) == 0 ? b.min.x : b.max.x,
                (i & 2) == 0 ? b.min.y : b.max.y,
                (i & 4) == 0 ? b.min.z : b.max.z);
            Vector3 local = root.InverseTransformPoint(corner);
            min = Vector3.Min(min, local);
            max = Vector3.Max(max, local);
        }

        Vector3 center = (min + max) * 0.5f;
        // 门宽沿 doorRoot 的局部 X 轴：取离门中心更远的外侧边作为铰链
        float hingeX = leafLocalPos.x >= 0f ? max.x : min.x;
        return new Vector3(hingeX, center.y, center.z);
    }

    /// <summary>在当前场景（含非激活子物体）里按名字查找对象。</summary>
    static GameObject FindByNameInScene(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        GameObject[] roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] all = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < all.Length; j++)
                if (all[j].name == name) return all[j].gameObject;
        }
        return null;
    }

    public bool IsUnlocked { get { return unlocked; } }
    public float GetDoorAngle(int index)
    {
        return index >= 0 && index < doors.Length && doors[index] != null ? doors[index].angle : 0f;
    }
}
