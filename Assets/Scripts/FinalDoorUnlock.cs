using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// 密码锁解锁最终门（final_door）机关。
///
/// 与 PaintingDoorUnlock 的区别只在解锁条件：
///   - PaintingDoorUnlock：两幅画同时挂上后解锁 door 的两个把手；
///   - FinalDoorUnlock：LockPanel (XR UI) / CombinationLock 密码正确【且】金币 >= requiredCoin
///     时才解锁 final_door 的两个把手；任一条件未满足都保持锁定，两者都满足后自动解锁。
///
/// final_door 与 door 是同一个 prefab 的两个实例，节点与把手同名，因此本脚本
/// 先定位 final_door 根节点，再在其子级中查找把手与门扇，不会误操作 door 实例。
///
/// 驱动方式与 PaintingDoorUnlock 一致：解锁后把把手的 interactionLayers 打开，
/// 抓取时记录手柄姿态与门上抓取点，在 LateUpdate 按手柄姿态增量换算绕铰链 Y 轴
/// 的开门角度（0~maxAngle），推回可归零；禁用 XRI 位姿跟随与抛掷以避免卡顿与报错。
/// </summary>
public class FinalDoorUnlock : MonoBehaviour
{
    public enum HingeMode
    {
        /// <summary>门扇自身 Transform 的位置就是铰链（RightPivot）。</summary>
        OwnTransform,
        /// <summary>按门扇渲染边界的外侧边缘自动计算铰链（FixedLeaf）。</summary>
        MeshOuterEdge
    }

    [Serializable]
    public class DoorBinding
    {
        [Header("门把手（final_door 子级内查找）")]
        [Tooltip("留空则按 handleName 在 final_door 子级内查找")]
        public XRGrabInteractable handle;
        public string handleName = string.Empty;

        [Header("门扇（final_door 子级内查找）")]
        [Tooltip("留空则按 doorLeafName 在 final_door 子级内查找")]
        public Transform doorLeaf;
        public string doorLeafName = string.Empty;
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

        // 运行时状态（不序列化）
        [NonSerialized] public Transform runtimeRoot;
        [NonSerialized] public Vector3 hingeLocal;
        [NonSerialized] public Vector3 hingeWorld;
        [NonSerialized] public Vector3 initialLocalPos;
        [NonSerialized] public Quaternion initialLocalRot;
        [NonSerialized] public Vector3 initialHandleLocalPos;
        [NonSerialized] public Quaternion initialHandleLocalRot;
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

    [Header("最终门")]
    [Tooltip("final_door 根节点名。把手与门扇都会限定在它的子级内查找，避免与 door 实例同名节点混淆。")]
    [SerializeField] string finalDoorRootName = "final_door";
    [SerializeField] Transform finalDoorRoot;

    [Header("解锁来源")]
    [Tooltip("密码锁所在的 CombinationLock。留空自动在场景中查找。")]
    [SerializeField] CombinationLock lockPanel;
    [Tooltip("玩家属性（提供金币数）。留空自动在场景中查找。")]
    [SerializeField] PlayerAttributes playerAttributes;
    [Tooltip("解锁 final_door 所需的最低金币数（与游戏胜利门槛一致，默认 500）。")]
    [SerializeField] int requiredCoin = 500;

    [Header("两扇门的把手与门扇")]
    [SerializeField] DoorBinding[] doors = new DoorBinding[0];

    [Header("事件")]
    public UnityEvent onFinalDoorUnlocked = new UnityEvent();
    public UnityEvent onDoorFullyOpen = new UnityEvent();

    class HandleHandler
    {
        public XRGrabInteractable handle;
        public UnityAction<SelectEnterEventArgs> onEnter;
        public UnityAction<SelectExitEventArgs> onExit;
    }

    readonly List<HandleHandler> handleHandlers = new List<HandleHandler>();
    readonly List<SimpleHingeInteractable> legacyHingeInteractables = new List<SimpleHingeInteractable>();
    readonly List<bool> legacyHingeEnabled = new List<bool>();

    bool unlocked;
    bool codeEntered;

    void Awake()
    {
        if (doors == null) doors = new DoorBinding[0];

        if (finalDoorRoot == null && !string.IsNullOrEmpty(finalDoorRootName))
        {
            GameObject go = FindByNameInScene(finalDoorRootName);
            if (go != null) finalDoorRoot = go.transform;
        }
        if (finalDoorRoot == null)
        {
            Debug.LogError("[FinalDoorUnlock] 找不到最终门根节点：" + finalDoorRootName, this);
            return;
        }

        // 禁用 final_door 自带的 Hinge / DoorInteractable 球形触发器，
        // 防止它绕过密码锁直接转动门扇，也避免与把手抢夺射线抓取
        SimpleHingeInteractable[] hinges = finalDoorRoot.GetComponentsInChildren<SimpleHingeInteractable>(true);
        for (int i = 0; i < hinges.Length; i++)
        {
            legacyHingeInteractables.Add(hinges[i]);
            legacyHingeEnabled.Add(hinges[i].enabled);
            hinges[i].interactionLayers = 0;
            hinges[i].enabled = false;
        }

        // 场景内 Direct 交互器的交互层并集：让左手直接抓也能拉动把手
        int grabberLayers = 0;
        GameObject[] roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            XRDirectInteractor[] directInteractors = roots[i].GetComponentsInChildren<XRDirectInteractor>(true);
            for (int j = 0; j < directInteractors.Length; j++)
                grabberLayers |= directInteractors[j].interactionLayers.value;
        }

        Transform[] children = finalDoorRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < doors.Length; i++)
        {
            DoorBinding d = doors[i];
            if (d == null) continue;

            if (d.handle == null && !string.IsNullOrEmpty(d.handleName))
            {
                for (int k = 0; k < children.Length; k++)
                {
                    if (children[k].name != d.handleName) continue;
                    d.handle = children[k].GetComponent<XRGrabInteractable>();
                    if (d.handle != null) break;
                }
            }
            if (d.doorLeaf == null && !string.IsNullOrEmpty(d.doorLeafName))
            {
                for (int k = 0; k < children.Length; k++)
                {
                    if (children[k].name == d.doorLeafName)
                    {
                        d.doorLeaf = children[k];
                        break;
                    }
                }
            }
            if (d.doorLeaf == null)
            {
                Debug.LogWarning("[FinalDoorUnlock] 在 final_door 下找不到门扇：" + d.doorLeafName, this);
                continue;
            }

            d.runtimeRoot = finalDoorRoot;
            d.initialLocalPos = d.runtimeRoot.InverseTransformPoint(d.doorLeaf.position);
            d.initialLocalRot = Quaternion.Inverse(d.runtimeRoot.rotation) * d.doorLeaf.rotation;
            d.hingeLocal = ComputeHingeLocal(d.runtimeRoot, d.doorLeaf, d.hingeMode, d.initialLocalPos);
            d.hingeWorld = d.runtimeRoot.TransformPoint(d.hingeLocal);
            d.angle = 0f;
            d.targetAngle = 0f;
            d.reachedMax = false;

            if (d.handle == null)
            {
                Debug.LogWarning("[FinalDoorUnlock] 在 final_door 下找不到门把手：" + d.handleName, this);
                continue;
            }

            d.unlockedLayers = d.handle.interactionLayers;
            d.unlockedLayers.value |= grabberLayers;

            d.originalTrackPosition = d.handle.trackPosition;
            d.originalTrackRotation = d.handle.trackRotation;
            d.originalTrackScale = d.handle.trackScale;
            d.originalThrowOnDetach = d.handle.throwOnDetach;
            d.handle.trackPosition = false;
            d.handle.trackRotation = false;
            d.handle.trackScale = false;
            d.handle.throwOnDetach = false;

            // 把手保持在 final_door 根下；开门时由 ApplyDoorAngle 按同一铰链同步位姿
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

                // XRI 的 Grab() 会暂时 SetParent(null)，立即挂回 final_door 根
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
                Debug.Log(string.Format("[FinalDoorUnlock] 抓取把手 {0}，当前角度 {1:F1}°",
                    door.handle.name, door.angle), this);
            };
            h.onExit = delegate (SelectExitEventArgs args)
            {
                DoorBinding door = doors[index];
                if (door == null) return;
                door.grabbed = false;
                door.grabAttach = null;
                Debug.Log(string.Format("[FinalDoorUnlock] 松开把手 {0}，角度 {1:F1}°",
                    door.handle.name, door.angle), this);
            };
            d.handle.selectEntered.AddListener(h.onEnter);
            d.handle.selectExited.AddListener(h.onExit);
            handleHandlers.Add(h);

            // 初始锁定：交互层置空，任何 VR 手柄都抓不到
            d.handle.interactionLayers = 0;
        }

        unlocked = false;
        codeEntered = false;

        if (lockPanel == null) lockPanel = FindObjectOfType<CombinationLock>();
        if (lockPanel != null) lockPanel.Unlocked += OnLockUnlocked;
        else Debug.LogWarning("[FinalDoorUnlock] 场景中找不到 CombinationLock，无法接收密码解锁信号", this);

        if (playerAttributes == null) playerAttributes = FindObjectOfType<PlayerAttributes>();
        if (playerAttributes == null) Debug.LogWarning("[FinalDoorUnlock] 场景中找不到 PlayerAttributes，无法检查金币", this);
    }

    void Start()
    {
        // 若密码锁在本脚本 Awake 之前就已解锁，补一次解锁判定
        if (lockPanel != null && !lockPanel.IsLocked && !unlocked)
            OnLockUnlocked();

        Debug.Log(string.Format("[FinalDoorUnlock] 就绪：根 {0}，{1} 扇门，门槛金币 {2}，状态{3}",
            finalDoorRoot != null ? finalDoorRoot.name : "null", doors.Length, requiredCoin,
            unlocked ? "已解锁" : "锁定中（等待密码正确且金币达标）"), this);
    }

    void Update()
    {
        // 金币是逐步拾取的，密码正确后每帧检查一次，达标即自动解锁
        if (!unlocked && codeEntered) EvaluateUnlock();
    }

    /// <summary>密码锁正确输入时由 CombinationLock.Unlocked 触发。</summary>
    void OnLockUnlocked()
    {
        if (unlocked) return;
        codeEntered = true;
        if (playerAttributes == null) playerAttributes = FindObjectOfType<PlayerAttributes>();
        if (playerAttributes != null && playerAttributes.coin < requiredCoin)
            Debug.Log(string.Format("[FinalDoorUnlock] 密码已正确，但金币 {0}/{1}，final_door 仍锁定",
                playerAttributes.coin, requiredCoin), this);
        EvaluateUnlock();
    }

    /// <summary>密码正确且金币达标才解锁把手（单向解锁，不重新上锁）。</summary>
    void EvaluateUnlock()
    {
        if (unlocked || !codeEntered) return;
        if (playerAttributes == null) playerAttributes = FindObjectOfType<PlayerAttributes>();
        if (playerAttributes == null) return;
        if (playerAttributes.coin < requiredCoin) return;

        unlocked = true;
        for (int i = 0; i < doors.Length; i++)
        {
            DoorBinding d = doors[i];
            if (d == null || d.handle == null) continue;
            d.handle.interactionLayers = d.unlockedLayers;
        }
        Debug.Log(string.Format("[FinalDoorUnlock] 密码正确且金币 {0} >= {1}：final_door 两扇门把手已解锁",
            playerAttributes.coin, requiredCoin), this);
        onFinalDoorUnlocked?.Invoke();
    }

    /// <summary>在 XRI 动态更新之后、渲染之前驱动门扇，避免落后一帧造成卡顿。</summary>
    void LateUpdate()
    {
        if (!unlocked) return;

        for (int i = 0; i < doors.Length; i++)
        {
            DoorBinding d = doors[i];
            if (d == null || !d.grabbed || d.grabAttach == null || d.doorLeaf == null) continue;

            Matrix4x4 delta = d.grabAttach.localToWorldMatrix * d.grabStartMatrix.inverse;
            Vector3 desiredPoint = delta.MultiplyPoint3x4(d.grabStartPoint);

            Vector3 up = d.runtimeRoot.up;
            Vector3 right = d.runtimeRoot.right;
            Vector3 forward = d.runtimeRoot.forward;
            Vector3 v0 = Vector3.ProjectOnPlane(d.grabStartPoint - d.hingeWorld, up);
            Vector3 v1 = Vector3.ProjectOnPlane(desiredPoint - d.hingeWorld, up);
            if (v0.sqrMagnitude < 0.000001f || v1.sqrMagnitude < 0.000001f) continue;

            float a0 = Mathf.Atan2(Vector3.Dot(v0, forward), Vector3.Dot(v0, right)) * Mathf.Rad2Deg;
            float a1 = Mathf.Atan2(Vector3.Dot(v1, forward), Vector3.Dot(v1, right)) * Mathf.Rad2Deg;
            float deltaAzimuth = Mathf.DeltaAngle(a0, a1);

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
                Debug.Log(string.Format("[FinalDoorUnlock] 门扇 {0} 已完全打开（{1:F1}°）",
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
        if (lockPanel != null) lockPanel.Unlocked -= OnLockUnlocked;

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

    /// <summary>绕铰链 Y 轴旋转门扇与门把手（在 finalDoorRoot 局部空间内计算）。</summary>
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

    /// <summary>计算铰链在 finalDoorRoot 局部空间中的位置。</summary>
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
        float hingeX = leafLocalPos.x >= 0f ? max.x : min.x;
        return new Vector3(hingeX, center.y, center.z);
    }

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
    public bool IsCodeEntered { get { return codeEntered; } }
    public int RequiredCoin { get { return requiredCoin; } }
    public float GetDoorAngle(int index)
    {
        return index >= 0 && index < doors.Length && doors[index] != null ? doors[index].angle : 0f;
    }
}
