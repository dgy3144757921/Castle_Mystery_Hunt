using System;
using Unity.XR.CoreUtils;
using Unity.XR.MockHMD;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using Controller = UnityEngine.InputSystem.XR.XRController;

/// <summary>头显、课堂模拟器与桌面共用一个角色。移动 XR Origin，保留真机头部姿态。</summary>
[DefaultExecutionOrder(-150)]
[RequireComponent(typeof(XROrigin), typeof(CharacterController))]
public class CastleRig : MonoBehaviour, IXRSelectFilter
{
    [SerializeField] PlayerAttributes player;
    [SerializeField] GameObject simulator;
    [SerializeField] GameObject[] hands;
    [Tooltip("无头显时用课堂 XR Device Simulator，取消则使用键鼠")]
    [SerializeField] bool useSimulator;
    [SerializeField] float walkSpeed = 1.85f;

    public bool Desktop { get; private set; }
    public bool Simulated => deviceSimulator != null;
    public bool SimulatorIdle => Simulated && !deviceSimulator.manipulatingFPS &&
        !deviceSimulator.manipulatingLeftDevice && !deviceSimulator.manipulatingRightDevice;
    public bool JournalOpen { get; private set; }
    public bool HeadBlocked { get; private set; }
    public bool canProcess => isActiveAndEnabled;
    readonly RaycastHit[] hits = new RaycastHit[32];
    readonly Collider[] nearby = new Collider[32];
    Vector3 safeHead;
    bool hasSafeHead;
    public bool CanLook => Desktop && Cursor.lockState == CursorLockMode.Locked && !JournalOpen && Time.frameCount != capturedAt;

    XROrigin origin;
    CharacterController motor;
    XRDeviceSimulator deviceSimulator;
    XRBaseInteractor[] interactors;
    XRInteractorLineVisual leftRay, rightRay;
    Transform head;
    bool turned, journalPressed, suspended;
    float pitch, previousScale;
    int capturedAt = -1;

    void Awake()
    {
        origin = GetComponent<XROrigin>();
        motor = GetComponent<CharacterController>();
        head = origin.Camera.transform;
        var loader = XRGeneralSettings.Instance?.Manager?.activeLoader;
        bool live = loader != null && !(loader is MockHMDLoader);
        if (!live) ConfigureScreen(loader is MockHMDLoader);
        simulator.SetActive(Simulated);
        foreach (var hand in hands) hand.SetActive(!Desktop);
        interactors = GetComponentsInChildren<XRBaseInteractor>();
        foreach (var hand in interactors)
            if (hand is XRDirectInteractor || hand is XRRayInteractor) hand.selectFilters.Add(this);
        if (live)
        {
            leftRay = hands[0].GetComponentInChildren<XRInteractorLineVisual>();
            rightRay = hands[1].GetComponentInChildren<XRInteractorLineVisual>();
        }
        Debug.Log("[古堡寻秘] " + (Desktop ? "桌面模式" : Simulated ? "XR 模拟器" : "OpenXR 头显"));
    }

    void ConfigureScreen(bool mock)
    {
        if (mock) XRGeneralSettings.Instance.Manager.StopSubsystems();
        origin.enabled = false;
        origin.Camera.GetUniversalAdditionalCameraData().allowXRRendering = false;
        head.parent.localPosition = Vector3.up * 1.55f;
        head.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        var tracking = head.GetComponent<TrackedPoseDriver>();
        Desktop = !useSimulator && Array.IndexOf(Environment.GetCommandLineArgs(), "-simulator") < 0;
        if (Desktop)
        {
            tracking.enabled = false;
            SetCursor(true);
            return;
        }

        // 模拟器默认直接平移头部，能穿墙。只让它驱动朝向和手柄，身体仍通过 Move 碰撞。
        deviceSimulator = simulator.GetComponent<XRDeviceSimulator>();
        deviceSimulator.keyboardBodyTranslateMultiplier = 0;
        deviceSimulator.deviceSimulatorUI = null;
        // Tab 专用于开合手记。保留 U / T / Y，避免翻页时同时切换控制对象。
        deviceSimulator.cycleDevicesAction = null;
        tracking.trackingType = TrackedPoseDriver.TrackingType.RotationOnly;
    }

    bool Obstacle(Collider hit, Transform target)
    {
        if (hit.transform.IsChildOf(transform) || (target && hit.transform.IsChildOf(target))) return false;
        // 手持画作靠近脸部时不应引起黑屏。
        return target || !hit.attachedRigidbody;
    }

    bool PathBlocked(Vector3 from, Vector3 to, float radius, Transform target = null)
    {
        var delta = to - from;
        if (delta.sqrMagnitude < .000001f) return false;
        int count = radius > 0
            ? Physics.SphereCastNonAlloc(from, radius, delta.normalized, hits, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            : Physics.RaycastNonAlloc(from, delta.normalized, hits, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (Obstacle(hits[i].collider, target)) return true;
        return count == hits.Length;
    }

    public bool Process(IXRSelectInteractor hand, IXRSelectInteractable item)
    {
        if (!(item is XRGrabInteractable grab) || hand.IsSelecting(item)) return true;
        if (HeadBlocked || PathBlocked(head.position, hand.transform.position, 0, grab.transform)) return false;
        Vector3 point = grab.transform.position;
        if (hand is XRRayInteractor ray && ray.TryGetCurrent3DRaycastHit(out var hit) &&
            hit.transform.IsChildOf(grab.transform)) point = hit.point;
        return !PathBlocked(head.position, point, 0, grab.transform) &&
               !PathBlocked(hand.transform.position, point, 0, grab.transform);
    }

    void CheckHead()
    {
        // 保留上一次安全位置，探头穿过整堵薄墙后仍须原路退出。
        const float radius = .09f;
        var eye = head.position;
        if (!hasSafeHead)
        {
            if (eye.y < transform.position.y + radius) return;
            safeHead = transform.position;
            safeHead.y = eye.y;
            hasSafeHead = true;
        }
        int count = Physics.OverlapSphereNonAlloc(eye, radius, nearby, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        HeadBlocked = count == nearby.Length || PathBlocked(safeHead, eye, radius);
        for (int i = 0; !HeadBlocked && i < count; i++) HeadBlocked = Obstacle(nearby[i], null);
        if (!HeadBlocked) safeHead = eye;
    }

    void Update()
    {
        if (!Desktop && !Simulated) CheckHead();
        if (player.InputLocked)
        {
            SetJournal(false);
            SuspendHands(true);
        }
        else if (Desktop) ReadDesktop();
        else ReadXR();
    }

    void ReadDesktop()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (JournalOpen) SetJournal(false);
            else SetCursor(false);
            return;
        }
        if (Input.GetKeyDown(KeyCode.Tab)) SetJournal(!JournalOpen);
        if (!CanLook)
        {
            if (!JournalOpen && Input.GetMouseButtonDown(0)) SetCursor(true);
            return;
        }
        transform.Rotate(0, Input.GetAxisRaw("Mouse X") * 2.4f, 0);
        pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2.2f, -78f, 80f);
        head.localRotation = Quaternion.Euler(pitch, 0, 0);
        Move(KeyboardAxis(), Input.GetKey(KeyCode.LeftShift) ? 1.6f : 1f);
    }

    Vector2 KeyboardAxis() => new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));

    public static bool PrimaryButton(XRNode node)
    {
        var controller = node == XRNode.LeftHand ? Controller.leftHand : Controller.rightHand;
        if (controller is XRSimulatedController simulated) return simulated.primaryButton.isPressed;
        var device = InputDevices.GetDeviceAtXRNode(node);
        if (!device.TryGetFeatureValue(CommonUsages.primaryButton, out bool pressed))
            device.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out pressed);
        return pressed;
    }

    void ReadXR()
    {
        bool pressed = PrimaryButton(XRNode.LeftHand);
        if ((pressed && !journalPressed) || (Simulated && Input.GetKeyDown(KeyCode.Tab)))
            SetJournal(!JournalOpen);
        journalPressed = pressed;
        if (JournalOpen) return;
        var move = Simulated && deviceSimulator.manipulatingFPS ? KeyboardAxis() : Stick(XRNode.LeftHand);
        float turn = Stick(XRNode.RightHand).x;
        if (!turned && Mathf.Abs(turn) > 0.72f)
        {
            origin.RotateAroundCameraUsingOriginUp(30 * Mathf.Sign(turn));
            turned = true;
        }
        if (Mathf.Abs(turn) < 0.3f) turned = false;
        Move(move, 0.85f);
    }

    // 手柄离线时射线会从眼前原点射出。仅隐藏线条，保留追踪和抓取状态。
    void UpdateRay(XRInteractorLineVisual ray, Controller hand)
    {
        if (!ray) return;
        bool visible = !suspended && hand != null && hand.isTracked.isPressed;
        if (ray.enabled != visible) ray.enabled = visible;
    }

    Vector2 Stick(XRNode node)
    {
        if (Simulated)
        {
            // 切手后旧手柄仍可能保留上一帧摇杆值，只读取当前选中的控制器。
            bool left = node == XRNode.LeftHand;
            if (left ? !deviceSimulator.manipulatingLeftController : !deviceSimulator.manipulatingRightController)
                return Vector2.zero;
            var hand = left ? Controller.leftHand : Controller.rightHand;
            return hand is XRSimulatedController tracked ? tracked.primary2DAxis.ReadValue() : Vector2.zero;
        }
        InputDevices.GetDeviceAtXRNode(node).TryGetFeatureValue(CommonUsages.primary2DAxis, out var axis);
        return axis;
    }

    void SetJournal(bool open)
    {
        if (open == JournalOpen) return;
        JournalOpen = open;
        if (open) previousScale = Time.timeScale;
        Time.timeScale = open ? 0f : previousScale;
        SuspendHands(open || player.InputLocked);
    }

    // 手记期间保留头部和手柄追踪，停止射线停留输入、抓取和受伤。
    void SuspendHands(bool pause)
    {
        if (pause == suspended) return;
        suspended = pause;
        foreach (var hand in interactors)
            if (hand) hand.enabled = !pause;
    }

    void Move(Vector2 input, float scale)
    {
        if (HeadBlocked) return;
        Vector3 heading = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        Vector3 motion = heading * input.y + Vector3.Cross(Vector3.up, heading) * input.x;
        if (motion.sqrMagnitude < 0.025f) motion = Vector3.zero;
        motion = Vector3.ClampMagnitude(motion, 1f) * (walkSpeed * scale);
        motor.Move((motion - Vector3.up * 2f) * Mathf.Min(Time.deltaTime, 0.05f));
    }

    void LateUpdate()
    {
        if (!Desktop && !Simulated)
        {
            UpdateRay(leftRay, Controller.leftHand);
            UpdateRay(rightRay, Controller.rightHand);
            CheckHead();
            if (HeadBlocked) return;
        }
        Vector3 feet = transform.InverseTransformPoint(head.position);
        feet.y = 0;
        player.transform.localPosition = feet;
        if (!Desktop)
        {
            motor.height = Mathf.Clamp(head.position.y - transform.position.y + .08f, 1f, 2.1f);
            motor.center = feet + Vector3.up * (motor.height * .5f);
        }
    }

    void SetCursor(bool capture)
    {
        if (Application.isBatchMode) return;
        Cursor.lockState = capture ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !capture;
        if (capture) capturedAt = Time.frameCount;
    }

    void OnDisable()
    {
        SetJournal(false);
        if (Desktop) SetCursor(false);
    }

    void OnDestroy()
    {
        if (interactors == null) return;
        foreach (var hand in interactors)
            if (hand && (hand is XRDirectInteractor || hand is XRRayInteractor))
                hand.selectFilters.Remove(this);
    }
}
