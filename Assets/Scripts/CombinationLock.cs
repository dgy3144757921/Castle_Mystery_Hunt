using System;
using System.Collections;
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
///
/// 解锁联动：密码正确后延时 1 秒，让最终门 Wall_Straight_FINAL_DOOR 渐隐 3 秒，
/// 渐隐完成后关闭门（含子物体）的碰撞体。门是 prefab 内部子物体，按名字查找。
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

    [Header("解锁后最终门渐隐")]
    [Tooltip("密码正确后要渐隐的门对象名。prefab 内部子物体按名字查找即可，无需拖引用。")]
    [SerializeField] string finalDoorName = "Wall_Straight_FINAL_DOOR";

    [Tooltip("密码正确后等待多少秒才开始渐隐。")]
    [SerializeField] float fadeDelay = 1f;

    [Tooltip("门的渐隐时长（秒）。")]
    [SerializeField] float fadeSeconds = 3f;

    [Tooltip("渐隐完成后关闭门（含子物体）的碰撞体。")]
    [SerializeField] bool disableColliderAfterFade = true;

    [Header("调试")]
    [Tooltip("开启后：Play 模式按 U 自动输入正确密码解锁；按 I 直接把金币设为目标值。")]
    [SerializeField] bool debugMode = true;

    [Tooltip("Debug 按 I 时金币设定的目标值。")]
    [SerializeField] int debugCoinTarget = 500;

    [Header("事件（可在 Inspector 接线，例如解锁后播放开门动画）")]
    public UnityEvent onUnlocked = new UnityEvent();
    public UnityEvent onWrongCode = new UnityEvent();

    /// <summary>密码正确时触发（供 FinalDoorUnlock 等脚本订阅，无需在 Inspector 手动接线）。</summary>
    public event Action Unlocked;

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

    void Update()
    {
        if (!debugMode) return;

        if (DebugCoinPressed())
        {
            DebugGrantCoins();
        }

        if (!DebugUnlockPressed()) return;
        if (!isLocked) return;

        Debug.Log("[CombinationLock] Debug：U 键自动输入正确密码", this);

        // 把正确密码逐位写入缓存，走与手动按键完全一致的校验流程，
        // 这样解锁事件与最终门渐隐联动都会正常触发。
        ResetUserValues();
        if (inputText != null) inputText.text = string.Empty;
        for (int i = 0; i < comboValue.Length; i++)
        {
            inputValue[i] = comboValue[i];
            currentPressNum++;
            if (inputText != null) inputText.text += comboValue[i].ToString();
        }
        CheckCombo();
    }

    /// <summary>读取 Debug 解锁键（兼容新旧 Input System）。</summary>
    static bool DebugUnlockPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.uKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.U);
#else
        return false;
#endif
    }

    /// <summary>读取 Debug 加金币键（兼容新旧 Input System）。</summary>
    static bool DebugCoinPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.iKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.I);
#else
        return false;
#endif
    }

    /// <summary>Debug 把金币补到目标值，走正常加币接口以同步更新 HUD。</summary>
    void DebugGrantCoins()
    {
        PlayerAttributes attributes = FindObjectOfType<PlayerAttributes>();
        if (attributes == null)
        {
            Debug.LogWarning("[CombinationLock] Debug：场景中找不到 PlayerAttributes，无法设置金币", this);
            return;
        }

        int delta = debugCoinTarget - attributes.coin;
        if (delta > 0)
        {
            attributes.AddCoin(delta);
        }
        else if (delta < 0)
        {
            // 目标值低于当前金币时直接回写，并主动刷新 HUD
            attributes.coin = debugCoinTarget;
            if (attributes.gameEnding != null) attributes.gameEnding.UpdateCoin();
        }

        Debug.Log(string.Format("[CombinationLock] Debug：I 键设置金币 = {0}（目标 {1}）",
            attributes.coin, debugCoinTarget), this);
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
        Unlocked?.Invoke();
        onUnlocked?.Invoke();
        ResetUserValues();

        // 密码正确：先延时，再让最终门渐隐并在结束后关闭碰撞体
        StartCoroutine(FadeFinalDoorAfterUnlock());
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

    /// <summary>密码正确后：等待 fadeDelay，再用 fadeSeconds 把最终门渐隐，结束后关碰撞。</summary>
    IEnumerator FadeFinalDoorAfterUnlock()
    {
        if (fadeDelay > 0f)
            yield return new WaitForSeconds(fadeDelay);

        GameObject door = FindByNameInScene(finalDoorName);
        if (door == null)
        {
            Debug.LogWarning(string.Format("[CombinationLock] 找不到最终门：{0}", finalDoorName), this);
            yield break;
        }

        // 先切到透明渲染（只改运行时实例材质，不影响 prefab 资产）
        Renderer[] renderers = door.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Material[] mats = renderers[i].materials;
            for (int m = 0; m < mats.Length; m++)
                if (mats[m] != null) PrepareTransparent(mats[m]);
            renderers[i].materials = mats;
        }

        float duration = Mathf.Max(0.01f, fadeSeconds);
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            SetDoorAlpha(door, 1f - Mathf.Clamp01(t / duration));
            yield return null;
        }
        SetDoorAlpha(door, 0f);

        // 渐隐完成后才关碰撞，避免玩家提前穿门
        if (disableColliderAfterFade)
        {
            Collider[] colliders = door.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = false;
        }

        Debug.Log(string.Format("[CombinationLock] 最终门 {0} 渐隐完成（{1:F2}s），碰撞体已关闭",
            door.name, duration), this);
    }

    static void PrepareTransparent(Material mat)
    {
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);          // URP: Transparent
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);              // Alpha 混合
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    static void SetDoorAlpha(GameObject door, float alpha)
    {
        Renderer[] renderers = door.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Material[] mats = renderers[i].materials;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null) continue;
                if (mat.HasProperty("_BaseColor"))
                {
                    Color c = mat.GetColor("_BaseColor"); c.a = alpha; mat.SetColor("_BaseColor", c);
                }
                if (mat.HasProperty("_Color"))
                {
                    Color c = mat.GetColor("_Color"); c.a = alpha; mat.SetColor("_Color", c);
                }
            }
            renderers[i].materials = mats;
        }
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
