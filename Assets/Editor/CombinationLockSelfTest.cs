using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>批处理回归真实键盘、密码与反馈，不保存场景。</summary>
public static class CombinationLockSelfTest
{
    public static void RunFromCommandLine()
    {
        if (!Application.isBatchMode) return;
        try
        {
            Run();
            Debug.Log("[LockTest] PASS");
        }
        catch (Exception error)
        {
            Debug.LogError("[LockTest] FAIL " + error);
            EditorApplication.Exit(1);
        }
    }

    static void Run()
    {
        var scene = EditorSceneManager.OpenScene(CombinationLockBuilder.ScenePath, OpenSceneMode.Single);
        var panel = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<CombinationLock>(true)).Single();
        var buttons = panel.GetComponentsInChildren<XRButtonInteractable>(true)
            .ToDictionary(key => key.KeyValue);
        CombinationLockBuilder.RefreshLayout(panel);
        Check(buttons.Count == 10 && Enumerable.Range(0, 10).All(buttons.ContainsKey),
            "0 至 9 各有一个按键");
        Check(buttons.Values.All(key => key.GetComponent<Collider>() && key.GetComponent<Image>()),
            "按键均有碰撞体和 Image");
        Check(buttons.Values.Select(key => key.transform.position).Distinct().Count() == 10,
            "所有按键位置互异");
        var input = new SerializedObject(panel).FindProperty("inputText").objectReferenceValue as TMP_Text;
        int successes = 0, errors = 0, accepted = 0;
        panel.Unlocked += () => successes++;
        panel.onWrongCode.AddListener(() => errors++);
        panel.DigitEntered += _ => accepted++;
        panel.Initialize();
        panel.Initialize();
        Check(panel.IsLocked && panel.CodeLength == 3, "初始为三位密码锁");
        Check(!panel.EnterDigit(-1) && !panel.EnterDigit(10), "拒绝无效数字");
        panel.EnterDigit(5);
        panel.ClearInput();
        Check(panel.EnteredCount == 0, "手动清空");
        panel.EnterDigit(1);
        panel.EnterDigit(2);
        panel.EnterDigit(3);
        Check(panel.IsLocked && errors == 1 && panel.EnteredCount == 0, "输错后可立即重试");
        // 通过真实按键和 Pressed 事件校验线索房对应的 3、4、0。
        Check(buttons[3].TryPress() && !buttons[3].TryPress(), "同次触发去重");
        Check(panel.EnteredCount == 1 && input && input.text == "3", "输入回显和重复接线保护");
        buttons[4].TryPress();
        buttons[0].TryPress();
        Check(!panel.IsLocked && successes == 1 && input.text == "340", "正确输入只解锁一次");
        Check(!panel.EnterDigit(9) && accepted == 7 && !panel.IsLocked, "解锁后不再接收输入");
        Debug.Log("[LockTest] 面板、按键、密码与反馈测试通过。");
    }

    static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        Debug.Log("[LockTest] 通过 · " + label);
    }
}
