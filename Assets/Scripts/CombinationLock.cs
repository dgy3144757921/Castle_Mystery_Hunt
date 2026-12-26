using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>课堂组合锁。只负责校验数字与面板反馈，开门条件由 FinalDoorUnlock 判断。</summary>
public class CombinationLock : MonoBehaviour
{
    [Header("密码与按键")]
    [SerializeField] int[] comboValue = { 3, 4, 0 };
    [SerializeField] bool isLocked = true;
    [SerializeField] XRButtonInteractable[] comboButtons = new XRButtonInteractable[10];

    [Header("界面")]
    [SerializeField] TMP_Text titleText;
    [SerializeField] TMP_Text inputText;
    [SerializeField] TMP_Text statusText;
    [SerializeField] Image statusImage;
    [SerializeField] Color unlockColor = new Color(0.12f, 0.52f, 0.26f, 1f);
    [SerializeField] Color lockColor = new Color(0.55f, 0.14f, 0.12f, 1f);
    [SerializeField] string titleFormat = "Enter {0} digits";
    [SerializeField] string idleText = "-  -  -";
    [SerializeField] string unlockText = "Unlocked";
    [SerializeField] string lockText = "Locked";
    [SerializeField] string wrongText = "Try again";

    [Header("联动")]
    [SerializeField] Behaviour[] enableOnUnlock;
    public UnityEvent onUnlocked = new UnityEvent();
    public UnityEvent onWrongCode = new UnityEvent();
    public event Action Unlocked;
    public event Action<int> DigitEntered;

    int[] inputValue;
    public bool IsLocked => isLocked;
    public int CodeLength => comboValue?.Length ?? 0;
    public int EnteredCount { get; private set; }

    void OnEnable() => Initialize();

    // 供面板启用、重新绑定及编辑器自检共用。重复初始化不会叠加事件。
    public void Initialize()
    {
        foreach (var button in comboButtons)
        {
            if (!button) continue;
            button.Pressed -= OnButtonPressed;
            button.Pressed += OnButtonPressed;
        }
        inputValue = new int[CodeLength];
        ClearInput();
        RefreshLockVisual();
    }

    void OnDisable() => DisconnectButtons();

    void DisconnectButtons()
    {
        foreach (var button in comboButtons)
            if (button) button.Pressed -= OnButtonPressed;
    }

    void OnButtonPressed(XRButtonInteractable button) => EnterDigit(button.KeyValue);

    /// <summary>XR 与桌面共用的输入入口。返回值表示是否接受了这一位。</summary>
    public bool EnterDigit(int key)
    {
        if (!isLocked || inputValue == null || key < 0 || key > 9 || EnteredCount >= CodeLength)
            return false;

        inputValue[EnteredCount++] = key;
        if (inputText)
            inputText.text = (EnteredCount == 1 ? "" : inputText.text) + key;

        DigitEntered?.Invoke(key);
        if (EnteredCount == CodeLength) CheckCombo();
        return true;
    }

    void CheckCombo()
    {
        EnteredCount = 0;
        for (int i = 0; i < CodeLength; i++)
        {
            if (inputValue[i] == comboValue[i]) continue;
            if (inputText) inputText.text = wrongText;
            onWrongCode?.Invoke();
            return;
        }

        isLocked = false;
        RefreshLockVisual();
        Unlocked?.Invoke();
        onUnlocked?.Invoke();
    }

    public void ClearInput()
    {
        if (!isLocked) return;
        EnteredCount = 0;
        if (inputText) inputText.text = idleText;
    }

    void RefreshLockVisual()
    {
        if (titleText) titleText.text = titleFormat.Replace("{0}", CodeLength.ToString());
        if (statusText) statusText.text = isLocked ? lockText : unlockText;
        if (statusImage) statusImage.color = isLocked ? lockColor : unlockColor;
        if (enableOnUnlock == null) return;
        foreach (var target in enableOnUnlock)
            if (target) target.enabled = !isLocked;
    }

    public void Bind(XRButtonInteractable[] buttons, TMP_Text title, TMP_Text input,
                     TMP_Text status, Image statusBg, int[] code)
    {
        DisconnectButtons();
        comboButtons = buttons ?? Array.Empty<XRButtonInteractable>();
        titleText = title;
        inputText = input;
        statusText = status;
        statusImage = statusBg;
        if (code != null && code.Length > 0) comboValue = (int[])code.Clone();
        if (isActiveAndEnabled) Initialize();
    }
}
