using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// VR 密码锁控制器。
/// 复刻课堂 PPT：UI3「Combination Lock」的输入暂存与位数限制 + UI4 的状态显示。
/// 挂载在锁面板根节点（Canvas）上，统一监听所有数字键的 Pressed 事件
/// （XRButtonInteractable 把「扳机选中」与「悬停停留」两种输入都归一到 Pressed）。
///
/// 交互流程：
///   按键 x N -> CheckCombo -> 正确则 UnlockCombo（保持解锁），错误则清空输入重来。
/// 注：按需求已移除「解锁后重设密码」功能，解锁状态一经达成就保持。
/// </summary>
public class CombinationLock : MonoBehaviour
{
    [Header("按键（保持 0-9 顺序，便于兜底识别）")]
    [SerializeField] XRButtonInteractable[] comboButtons = new XRButtonInteractable[10];

    [Header("界面引用")]
    [SerializeField] TMP_Text titleText;
    [SerializeField] TMP_Text inputText;
    [SerializeField] TMP_Text statusText;
    [SerializeField] Image statusImage;

    [Header("密码")]
    [Tooltip("正确密码，逐位填写。长度即密码位数。")]
    [SerializeField] int[] comboValue = { 7, 3, 5 };
    [Tooltip("当前是否处于锁定状态")]
    [SerializeField] bool isLocked = true;

    [Header("状态颜色")]
    [SerializeField] Color unlockColor = new Color(0.12f, 0.52f, 0.26f, 1f);
    [SerializeField] Color lockColor = new Color(0.55f, 0.14f, 0.12f, 1f);

    [Header("界面文案（可改中文）")]
    [SerializeField] string titleFormat = "Enter {0} Num to Unlock";
    [SerializeField] string idleText = "Wait Enter Num";
    [SerializeField] string unlockText = "Unlocked";
    [SerializeField] string lockText = "Locked";
    [SerializeField] string wrongText = "Try Again";

    [Header("解锁联动（可选）")]
    [Tooltip("锁定期间禁用、解锁后启用的组件。例：把门的 DoorInteractable 拖进来，密码正确后才能抓门开门。")]
    [SerializeField] Behaviour[] enableOnUnlock;

    [Header("事件（可在 Inspector 接线，例如解锁后播放开门动画）")]
    public UnityEvent onUnlocked = new UnityEvent();
    public UnityEvent onWrongCode = new UnityEvent();

    // 输入暂存（对应 PPT UI3 第 13 页的四个变量）
    int[] inputValue;
    int maxPressNum;
    int currentPressNum;

    /// <summary>密码锁当前是否锁定。</summary>
    public bool IsLocked => isLocked;

    /// <summary>密码位数。</summary>
    public int CodeLength => comboValue != null ? comboValue.Length : 0;

    void Start()
    {
        if (comboButtons != null)
        {
            for (int i = 0; i < comboButtons.Length; i++)
            {
                if (comboButtons[i] != null)
                    comboButtons[i].Pressed += OnButtonPressed;
            }
        }

        ResetUserValues();
        RefreshLockVisual();

        // 启动自检：在 Console 打一行，用来快速判断「场景是不是旧的 / 引用有没有丢」
        int wired = 0, empty = 0;
        if (comboButtons != null)
        {
            for (int i = 0; i < comboButtons.Length; i++)
            {
                if (comboButtons[i] != null) wired++; else empty++;
            }
        }
        Debug.Log(string.Format(
            "[CombinationLock] 就绪：按键接线 {0}/{1}（空槽 {2}），密码 {3} 位，面板位置 {4}",
            wired, comboButtons != null ? comboButtons.Length : 0, empty, CodeLength, transform.position), this);
    }

    void OnDestroy()
    {
        if (comboButtons == null) return;
        for (int i = 0; i < comboButtons.Length; i++)
        {
            if (comboButtons[i] != null)
                comboButtons[i].Pressed -= OnButtonPressed;
        }
    }

    /// <summary>一次按键：缓存输入、刷新显示、满位后校验。</summary>
    void OnButtonPressed(XRButtonInteractable btn)
    {
        // 已解锁后忽略按键（锁已开，保持开）
        if (!isLocked) return;
        if (btn == null) return;
        if (maxPressNum <= 0 || currentPressNum >= maxPressNum) return;

        int key = btn.KeyValue;
        if (key < 0) return;

        if (currentPressNum == 0 && inputText != null)
            inputText.text = string.Empty;

        if (inputText != null)
            inputText.text += key.ToString();

        inputValue[currentPressNum] = key;
        currentPressNum++;

        // 其余按键清理高亮残留
        for (int i = 0; i < comboButtons.Length; i++)
        {
            if (comboButtons[i] == null) continue;
            if (comboButtons[i] != btn) comboButtons[i].ResetColor();
        }

        if (currentPressNum >= maxPressNum)
            CheckCombo();
    }

    /// <summary>密码校验入口（PPT UI4 第 13 页强调调用顺序）。</summary>
    void CheckCombo()
    {
        int matches = 0;
        for (int i = 0; i < comboValue.Length; i++)
        {
            if (inputValue != null && i < inputValue.Length && inputValue[i] == comboValue[i])
                matches++;
        }

        if (matches == comboValue.Length)
        {
            UnlockCombo();
        }
        else
        {
            ResetUserValues();
            if (inputText != null) inputText.text = wrongText;
            onWrongCode?.Invoke();
        }
    }

    /// <summary>解锁：更新状态显示并清空本次输入。解锁状态保持。</summary>
    void UnlockCombo()
    {
        isLocked = false;
        RefreshLockVisual();
        onUnlocked?.Invoke();
        ResetUserValues();
    }

    /// <summary>清空输入缓存与计数，为下一次输入做准备。</summary>
    void ResetUserValues()
    {
        maxPressNum = comboValue != null ? comboValue.Length : 0;
        inputValue = new int[maxPressNum];
        currentPressNum = 0;
        if (inputText != null) inputText.text = idleText;
    }

    /// <summary>刷新标题、状态文字、状态底色，以及门等联动组件的可用状态。</summary>
    void RefreshLockVisual()
    {
        if (titleText != null) titleText.text = string.Format(titleFormat, CodeLength);
        if (statusText != null) statusText.text = isLocked ? lockText : unlockText;
        if (statusImage != null) statusImage.color = isLocked ? lockColor : unlockColor;

        if (enableOnUnlock != null)
        {
            for (int i = 0; i < enableOnUnlock.Length; i++)
            {
                if (enableOnUnlock[i] != null)
                    enableOnUnlock[i].enabled = !isLocked;
            }
        }
    }

    /// <summary>供外部按钮/脚本调用：手动清空当前输入。</summary>
    public void ClearInput()
    {
        if (!isLocked) return;
        ResetUserValues();
    }

    /// <summary>由搭建脚本调用，注入全部引用。</summary>
    public void Bind(XRButtonInteractable[] buttons, TMP_Text title, TMP_Text input,
                     TMP_Text status, Image statusBg, int[] code)
    {
        comboButtons = buttons;
        titleText = title;
        inputText = input;
        statusText = status;
        statusImage = statusBg;
        if (code != null && code.Length > 0) comboValue = (int[])code.Clone();
    }
}
