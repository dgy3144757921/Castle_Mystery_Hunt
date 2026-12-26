using System;
using Unity.XR.CoreUtils;
using Unity.XR.MockHMD;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using Controller = UnityEngine.InputSystem.XR.XRController;

/// <summary>头显、课堂模拟器与桌面共用同一个角色和碰撞体。移动 XR Origin，绝不改写真机头部姿态。</summary>
[DefaultExecutionOrder(-150)]
[RequireComponent(typeof(XROrigin), typeof(CharacterController))]
public class CastleRig : MonoBehaviour
{
    [SerializeField] PlayerAttributes player;
    [SerializeField] GameObject simulator;
    [SerializeField] GameObject[] hands;
    [Tooltip("无头显时用课堂 XR Device Simulator，取消则使用键鼠")]
    [SerializeField] bool useSimulator;
    [SerializeField] float walkSpeed = 1.85f;

    public bool Desktop { get; private set; }
    public bool JournalOpen { get; private set; }
    public bool CanLook => Desktop && Cursor.lockState == CursorLockMode.Locked && !JournalOpen;

    XROrigin origin;
    CharacterController motor;
    Transform head;
    bool turned, journalPressed;
    float pitch;

    void Awake()
    {
        origin = GetComponent<XROrigin>();
        motor = GetComponent<CharacterController>();
        head = origin.Camera.transform;
        var loader = XRGeneralSettings.Instance?.Manager?.activeLoader;
        bool device = loader != null && !(loader is MockHMDLoader);
        bool simulated = !device && (useSimulator || Array.IndexOf(Environment.GetCommandLineArgs(), "-simulator") >= 0);
        Desktop = !device && !simulated;
        simulator.SetActive(simulated);
        foreach (var hand in hands) hand.SetActive(!Desktop);
        if (Desktop)
        {
            if (loader is MockHMDLoader) XRGeneralSettings.Instance.Manager.StopSubsystems();
            origin.enabled = false;
            origin.Camera.GetUniversalAdditionalCameraData().allowXRRendering = false;
            head.GetComponent<TrackedPoseDriver>().enabled = false;
            head.parent.localPosition = Vector3.up * 1.55f;
            head.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            SetCursor(true);
        }
        Debug.Log("[古堡寻秘] " + (Desktop ? "桌面模式" : simulated ? "XR 模拟器" : "OpenXR 头显"));
    }

    void Update()
    {
        if (player.InputLocked)
        {
            JournalOpen = false;
            return;
        }
        if (Desktop)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (JournalOpen) JournalOpen = false;
                else SetCursor(false);
                return;
            }
            if (Input.GetKeyDown(KeyCode.Tab)) JournalOpen = !JournalOpen;
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (Input.GetMouseButtonDown(0)) SetCursor(true);
                return;
            }
            if (JournalOpen) return;
            transform.Rotate(0, Input.GetAxisRaw("Mouse X") * 2.4f, 0);
            pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2.2f, -78f, 80f);
            head.localRotation = Quaternion.Euler(pitch, 0, 0);
            Move(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")),
                Input.GetKey(KeyCode.LeftShift) ? 1.6f : 1f);
        }
        else
        {
            var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            left.TryGetFeatureValue(CommonUsages.primaryButton, out bool pressed);
            left.TryGetFeatureValue(CommonUsages.primary2DAxis, out var move);
            right.TryGetFeatureValue(CommonUsages.primary2DAxis, out var turn);
            if (Controller.leftHand is XRSimulatedController simLeft)
            {
                move = simLeft.primary2DAxis.ReadValue();
                pressed = simLeft.primaryButton.isPressed;
            }
            if (Controller.rightHand is XRSimulatedController simRight)
                turn = simRight.primary2DAxis.ReadValue();
            if (pressed && !journalPressed) JournalOpen = !JournalOpen;
            journalPressed = pressed;
            if (JournalOpen) return;
            if (!turned && Mathf.Abs(turn.x) > 0.72f)
            {
                origin.RotateAroundCameraUsingOriginUp(30 * Mathf.Sign(turn.x));
                turned = true;
            }
            if (Mathf.Abs(turn.x) < 0.3f) turned = false;
            Move(move, 0.85f);
        }
    }

    void Move(Vector2 input, float scale)
    {
        Vector3 heading = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        Vector3 motion = heading * input.y + Vector3.Cross(Vector3.up, heading) * input.x;
        if (motion.sqrMagnitude < 0.025f) motion = Vector3.zero;
        motion = Vector3.ClampMagnitude(motion, 1f) * (walkSpeed * scale);
        motor.Move((motion - Vector3.up * 2f) * Mathf.Min(Time.deltaTime, 0.05f));
    }

    // 随实物头显在房间中的水平偏移更新脚底。俯身、抬头均不再改变拾取与受击范围。
    void LateUpdate()
    {
        Vector3 feet = transform.InverseTransformPoint(head.position);
        feet.y = 0;
        player.transform.localPosition = feet;
        if (!Desktop)
        {
            motor.height = Mathf.Clamp(head.position.y - transform.position.y + .08f, 1f, 2.1f);
            motor.center = feet + Vector3.up * (motor.height * .5f);
        }
    }

    static void SetCursor(bool capture)
    {
        if (Application.isBatchMode) return;
        Cursor.lockState = capture ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !capture;
    }

    void OnDisable()
    {
        if (Desktop) SetCursor(false);
    }
}
