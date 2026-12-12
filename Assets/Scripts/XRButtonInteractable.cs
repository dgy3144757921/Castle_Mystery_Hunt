using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// 密码锁按键。继承 XRSimpleInteractable，把 Hover / Select 的视觉反馈做在 UGUI Image 上。
/// 对应课堂 PPT：UI2「Dynamic Customized XR Button」、UI3「事件参数」。
///
/// 输入有四条路，任意一条成功都能输入数字：
///   1) 扳机直读（推荐）—— 悬停时直接读控制器 selectInteractionState / uiPressInteractionState
///      的按下沿。这两个状态由 ActionBasedController 每帧无条件写入，不经过 XRI 的 select 管线，
///      因此即使 select 事件链断掉（射线命中但 selectEntered 不来）也照样能输入。
///   2) 扳机选中（selectEntered）—— XRI 的标准 3D 交互路径，正常时与第 1 条并行（去重后只算一次）
///   3) UGUI 点击（IPointerClickHandler）—— XRUIInputModule 的 UI 指针路径
///   4) 悬停停留（dwell）—— 射线指住按键停留 N 秒自动输入，完全不依赖扳机，作为兜底
/// 四条路最终都汇到 Pressed 事件，密码锁只监听 Pressed，因此不绑定任何单一事件链。
/// 同一按键在 refireGuard 秒内只会真正输入一次，避免多条路径同时触发造成重复数字。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public class XRButtonInteractable : XRSimpleInteractable, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
{
    [Header("按键标识")]
    [Tooltip("该按键代表的数字（0-9），密码锁按此值记录输入")]
    [SerializeField] int keyValue = 0;

    [Header("视觉")]
    [SerializeField] Image buttonImage;
    [SerializeField] Color normalColor = new Color(0.16f, 0.145f, 0.175f, 1f);
    [SerializeField] Color hoveredColor = new Color(0.36f, 0.29f, 0.16f, 1f);
    [SerializeField] Color pressedColor = new Color(0.76f, 0.58f, 0.20f, 1f);

    [Header("输入方式")]
    [Tooltip("扳机直读：悬停时直接读控制器扳机状态，不依赖 XRI 的 select 事件（推荐开启）")]
    [SerializeField] bool pollControllerTrigger = true;
    [Tooltip("悬停停留即输入：射线指住按键停一会儿就自动输入，不依赖扳机（兜底）")]
    [SerializeField] bool dwellEnabled = true;
    [Tooltip("停留多久算一次输入（秒），建议 0.6~1.2")]
    [SerializeField] float dwellSeconds = 0.9f;
    [Tooltip("同一按键的去重时间（秒）：多条输入路径同时触发时只算一次")]
    [SerializeField] float refireGuard = 0.25f;
    [Tooltip("在 Console 打印悬停 / 扳机 / 输入日志，方便排查交互问题")]
    [SerializeField] bool logEvents = true;

    /// <summary>每产生一个数字就触发一次。扳机与悬停停留都走这里。</summary>
    public event Action<XRButtonInteractable> Pressed;

    bool isPressed;
    float hoverStartTime = -1f;
    float lastFireTime = -100f;
    bool triggerFiredThisHover;
    bool dwellFiredThisHover;
    bool controllerHeldPrev;

    /// <summary>按键代表的数字。</summary>
    public int KeyValue => keyValue;

    /// <summary>当前是否处于按下状态（供外部判断）。</summary>
    public bool IsPressed => isPressed;

    // 必须 override 并调用 base.Awake()：
    // 基类在此做碰撞体收集与交互管理器注册，直接写 void Awake() 会把它顶掉（CS0114），
    // 表现为按键能变颜色但拿不到 Hover/Select 事件。
    protected override void Awake()
    {
        base.Awake();

        if (buttonImage == null)
            buttonImage = GetComponent<Image>();
    }

    void Start()
    {
        isPressed = false;
        ResetColor();
    }

    void Update()
    {
        if (!isHovered) return;

        // 路径 1：扳机直读（不依赖 XRI 的 select 事件）
        if (pollControllerTrigger) PollControllerPress();

        // 路径 4：悬停停留（兜底）
        TryDwell();
    }

    /// <summary>
    /// 直接读取悬停它的那个交互器所属控制器的扳机状态。
    /// selectInteractionState / uiPressInteractionState 由 ActionBasedController 每帧从输入动作写入，
    /// 与 XRI 的 select 事件链完全无关，因此这条路径在「射线能命中但 selectEntered 不来」时仍然有效。
    /// 用「按住沿」判定：悬停期间扳机从松到按的那一帧输入一次，按住不放不会连发。
    /// </summary>
    void PollControllerPress()
    {
        bool heldNow = ComputeControllerHeld();

        if (heldNow && !controllerHeldPrev)

        if (heldNow && !controllerHeldPrev)
        {
            isPressed = true;
            SetColor(pressedColor);
            dwellFiredThisHover = true;   // 扳机已输入，本次悬停不再用停留补一次
            Fire("扳机（控制器直读）");
        }
        else if (!heldNow && controllerHeldPrev)
        {
            isPressed = false;
            SetColor(isHovered ? hoveredColor : normalColor);
        }

        controllerHeldPrev = heldNow;
    }

    /// <summary>悬停它的控制器里是否有任意一个处于「按下」状态（扳机 / 激活 / UI 按下）。</summary>
    bool ComputeControllerHeld()
    {
        var hoverers = interactorsHovering;   // XRI 2.5：hoveringInteractors 已废弃
        for (int i = 0; i < hoverers.Count; i++)
        {
            XRBaseController ctrl = ResolveController(hoverers[i]);
            if (ctrl == null) continue;

            if (ctrl.selectInteractionState.active ||
                ctrl.activateInteractionState.active ||
                ctrl.uiPressInteractionState.active)
                return true;
        }
        return false;
    }

    /// <summary>悬停停留兜底：指住按键停够时间就输入一次，整次悬停只算一次。</summary>
    void TryDwell()
    {
        if (!dwellEnabled || triggerFiredThisHover || dwellFiredThisHover) return;
        if (hoverStartTime < 0f) return;

        // 序列化值为 0（历史场景里没这个字段）时用 0.9s 兜底，避免"指上去立刻输入"
        float need = dwellSeconds > 0.05f ? dwellSeconds : 0.9f;
        if (Time.time - hoverStartTime >= need)
        {
            dwellFiredThisHover = true;
            Fire("悬停停留 " + need.ToString("0.0") + "s");
        }
    }

    /// <summary>从悬停交互器反查它所属的 XR 控制器（射线/直取交互器都是 XRBaseControllerInteractor）。</summary>
    static XRBaseController ResolveController(IXRHoverInteractor interactor)
    {
        if (interactor is XRBaseControllerInteractor controllerInteractor && controllerInteractor.xrController != null)
            return controllerInteractor.xrController;

        // 兜底：沿父级找
        var mb = interactor as MonoBehaviour;
        return mb != null ? mb.GetComponentInParent<XRBaseController>() : null;
    }

    protected override void OnHoverEntered(HoverEnterEventArgs args)
    {
        base.OnHoverEntered(args);

        hoverStartTime = Time.time;
        triggerFiredThisHover = false;
        dwellFiredThisHover = false;

        // 进入悬停时若扳机已经按住，先记为「已按住」，避免按住扳机扫过键盘时一路连发；
        // 松开再按才算一次输入。
        controllerHeldPrev = ComputeControllerHeld();

        if (!isPressed) SetColor(hoveredColor);
        if (logEvents)
        {
            Debug.Log("[XRButton] 悬停 " + gameObject.name + "（key=" + keyValue + "），停留 " +
                      (dwellSeconds > 0.05f ? dwellSeconds : 0.9f).ToString("0.0") + "s 即输入", this);

            // 诊断：这次悬停是谁给的、它的控制器找到了没、各路按下状态是什么
            var hoverers = interactorsHovering;
            for (int i = 0; i < hoverers.Count; i++)
            {
                var hi = hoverers[i];
                var ctrl = ResolveController(hi);
                Debug.Log("[XRButton] 悬停来源 " + hi.GetType().Name +
                          " | 控制器=" + (ctrl != null ? ctrl.GetType().Name : "未找到") +
                          " | select=" + (ctrl != null && ctrl.selectInteractionState.active) +
                          " | activate=" + (ctrl != null && ctrl.activateInteractionState.active) +
                          " | uiPress=" + (ctrl != null && ctrl.uiPressInteractionState.active), this);
            }
        }
    }

    protected override void OnHoverExited(HoverExitEventArgs args)
    {
        base.OnHoverExited(args);

        hoverStartTime = -1f;
        controllerHeldPrev = false;
        if (!isPressed) ResetColor();
        if (logEvents) Debug.Log("[XRButton] 离开 " + gameObject.name, this);
    }

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);

        isPressed = true;
        SetColor(pressedColor);
        triggerFiredThisHover = true;
        if (logEvents)
            Debug.Log("[XRButton] 扳机选中 " + gameObject.name + "（key=" + keyValue + "）", this);
        Fire("扳机");
    }

    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        base.OnSelectExited(args);

        isPressed = false;
        if (isHovered) SetColor(hoveredColor);
        else ResetColor();
    }

    // ---- UGUI 指针路径（XRUIInputModule + TrackedDeviceGraphicRaycaster 派发）----
    // 这条路径与 3D select 完全独立，扳机经由 UI Press 动作触发。

    public void OnPointerDown(PointerEventData eventData)
    {
        isPressed = true;
        SetColor(pressedColor);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isPressed = false;
        if (isHovered) SetColor(hoveredColor);
        else ResetColor();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        Fire("UI 点击");
    }

    /// <summary>统一输入出口：扳机选中、UI 点击、悬停停留都走这里。</summary>
    void Fire(string source)
    {
        float guard = refireGuard > 0.01f ? refireGuard : 0.25f;
        if (Time.time - lastFireTime < guard) return;   // 去重：同一瞬间多条路径只算一次
        lastFireTime = Time.time;

        if (logEvents)
            Debug.Log("[XRButton] 输入 " + keyValue + "（来源：" + source + "）", this);

        Pressed?.Invoke(this);

        // Edit 模式（自检）不支持协程，跳过闪烁即可
        if (Application.isPlaying) StartCoroutine(FlashPress());
    }

    IEnumerator FlashPress()
    {
        SetColor(pressedColor);
        yield return new WaitForSeconds(0.12f);
        if (!isPressed) SetColor(isHovered ? hoveredColor : normalColor);
    }

    /// <summary>复位到常态颜色（供密码锁在其余按键被点击时统一清理）。</summary>
    public void ResetColor()
    {
        SetColor(normalColor);
    }

    /// <summary>由搭建脚本调用，注入键值与目标 Image。</summary>
    public void Configure(int key, Image targetImage)
    {
        keyValue = key;
        buttonImage = targetImage;
        ResetColor();
    }

    void SetColor(Color c)
    {
        if (buttonImage != null) buttonImage.color = c;
    }
}
