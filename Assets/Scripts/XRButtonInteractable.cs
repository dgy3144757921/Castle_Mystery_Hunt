using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>把 XR 选择、扳机、UI 按下与悬停停留统一成一次数字输入。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider))]
public class XRButtonInteractable : XRSimpleInteractable, IPointerDownHandler, IPointerUpHandler
{
    [SerializeField, Range(0, 9)] int keyValue;
    [SerializeField] Image buttonImage;
    [SerializeField] Color normalColor = new Color(0.16f, 0.145f, 0.175f);
    [SerializeField] Color hoveredColor = new Color(0.36f, 0.29f, 0.16f);
    [SerializeField] Color pressedColor = new Color(0.76f, 0.58f, 0.20f);
    [SerializeField] bool pollControllerTrigger = true;
    [Tooltip("辅助输入。双手操作时建议关闭，以免另一只手在相邻数字上意外输入。")]
    [SerializeField] bool dwellEnabled;
    [SerializeField, Min(0.1f)] float dwellSeconds = 0.9f;
    [SerializeField, Min(0.01f)] float refireGuard = 0.25f;

    public event Action<XRButtonInteractable> Pressed;
    public int KeyValue => keyValue;
    public bool IsPressed => isSelected || controllerHeld || pointerHeld;

    bool controllerHeld;
    bool pointerHeld;
    float dwellAt = float.PositiveInfinity;
    float nextPress;
    float flashUntil;

    protected override void Awake()
    {
        base.Awake();
        if (!buttonImage) buttonImage = GetComponent<Image>();
        ResetColor();
        FitCollider();
    }

    // 数字 0 横跨三列。GridLayoutGroup 完成排版后按实际按键宽高修正命中区域。
    void OnRectTransformDimensionsChange() => FitCollider();

    void FitCollider()
    {
        if (!Application.isPlaying || !buttonImage || !TryGetComponent(out BoxCollider box)) return;
        var size = buttonImage.rectTransform.rect.size;
        if (size.x > 0 && size.y > 0) box.size = new Vector3(size.x, size.y, box.size.z);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        pointerHeld = controllerHeld = false;
        dwellAt = float.PositiveInfinity;
    }

    void Update()
    {
        if (isHovered)
        {
            bool held = pollControllerTrigger && ReadController();
            if (held && !controllerHeld) TryPress();
            controllerHeld = held;
            if (dwellEnabled && !IsPressed && Time.unscaledTime >= dwellAt) TryPress();
        }

        if (!buttonImage) return;
        Color color = IsPressed || Time.unscaledTime < flashUntil
            ? pressedColor : isHovered ? hoveredColor : normalColor;
        if (buttonImage.color != color) buttonImage.color = color;
    }

    bool ReadController()
    {
        foreach (var interactor in interactorsHovering)
        {
            if (!(interactor is XRBaseControllerInteractor source) || !source.xrController) continue;
            var controller = source.xrController;
            if (controller.selectInteractionState.active || controller.activateInteractionState.active ||
                controller.uiPressInteractionState.active) return true;
        }
        return false;
    }

    protected override void OnHoverEntered(HoverEnterEventArgs args)
    {
        base.OnHoverEntered(args);
        if (interactorsHovering.Count != 1) return;
        // 多条射线同时命中只启动一个计时器。按住扳机扫过面板时禁止停留输入。
        controllerHeld = pollControllerTrigger && ReadController();
        dwellAt = controllerHeld ? float.PositiveInfinity : Time.unscaledTime + Mathf.Max(0.1f, dwellSeconds);
    }

    protected override void OnHoverExited(HoverExitEventArgs args)
    {
        base.OnHoverExited(args);
        if (isHovered) return;
        controllerHeld = false;
        dwellAt = float.PositiveInfinity;
    }

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        TryPress();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        pointerHeld = true;
        TryPress();
    }

    public void OnPointerUp(PointerEventData eventData) => pointerHeld = false;

    public bool TryPress()
    {
        dwellAt = float.PositiveInfinity;
        if (Time.unscaledTime < nextPress) return false;
        nextPress = Time.unscaledTime + Mathf.Max(0.01f, refireGuard);
        flashUntil = Time.unscaledTime + 0.12f;
        Pressed?.Invoke(this);
        return true;
    }

    public void ResetColor()
    {
        if (buttonImage) buttonImage.color = normalColor;
    }

    public void Configure(int key, Image targetImage)
    {
        keyValue = key;
        buttonImage = targetImage;
        ResetColor();
    }
}
