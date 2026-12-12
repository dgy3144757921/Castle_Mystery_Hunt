using System;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 密码锁逻辑回归测试（不进入 Play 模式，直接驱动 CombinationLock 的内部流程）。
/// 覆盖 PPT UI3「Combination Check」+ UI4 状态显示的调用链：
///   CheckCombo -> UnlockCombo -> ResetUserValues
/// 已按需求移除「重设密码」功能，本测试额外断言相关字段/方法确实不存在。
/// 只读场景，不保存，不污染工程。
/// </summary>
public static class CombinationLockSelfTest
{
    static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void RunFromCommandLine()
    {
        try
        {
            EditorSceneManager.OpenScene(CombinationLockBuilder.ScenePath, OpenSceneMode.Single);

            var panel = GameObject.Find(CombinationLockBuilder.RootName);
            if (panel == null) throw new Exception("场景中找不到 " + CombinationLockBuilder.RootName);

            var lockComp = panel.GetComponent<CombinationLock>();
            if (lockComp == null) throw new Exception("面板上缺少 CombinationLock 组件");

            var t = typeof(CombinationLock);
            var fInput = t.GetField("inputValue", Flags);
            var fCur = t.GetField("currentPressNum", Flags);
            var fCombo = t.GetField("comboValue", Flags);
            var mCheck = t.GetMethod("CheckCombo", Flags);
            var mReset = t.GetMethod("ResetUserValues", Flags);

            if (fInput == null || fCur == null || fCombo == null || mCheck == null || mReset == null)
                throw new Exception("反射字段/方法未找到，脚本结构可能已变更");

            var sb = new StringBuilder();
            sb.AppendLine("===== 密码锁逻辑回归 =====");
            int pass = 0, fail = 0;

            // 用例 0：重设密码相关实现应已彻底移除
            Check(sb, ref pass, ref fail, "已移除 isResettable 字段",
                t.GetField("isResettable", Flags) == null, "字段仍存在");
            Check(sb, ref pass, ref fail, "已移除 resetFlag 字段",
                t.GetField("resetFlag", Flags) == null, "字段仍存在");
            Check(sb, ref pass, ref fail, "已移除 ResetCombo 方法",
                t.GetMethod("ResetCombo", Flags) == null, "方法仍存在");
            Check(sb, ref pass, ref fail, "已移除 LockCombo 方法",
                t.GetMethod("LockCombo", Flags) == null, "方法仍存在");

            // 初始密码应为 7-3-5
            var code = (int[])fCombo.GetValue(lockComp);
            Check(sb, ref pass, ref fail, "初始密码 = 7,3,5",
                code.Length == 3 && code[0] == 7 && code[1] == 3 && code[2] == 5,
                string.Join(",", code));

            Check(sb, ref pass, ref fail, "初始状态为锁定", lockComp.IsLocked, "isLocked=" + lockComp.IsLocked);

            // 用例 1：错误密码 1-2-3 -> 保持锁定，输入被清空
            SimulateInput(mReset, fInput, fCur, lockComp, mCheck, new[] { 1, 2, 3 });
            Check(sb, ref pass, ref fail, "错误密码后保持锁定", lockComp.IsLocked, "isLocked=" + lockComp.IsLocked);
            Check(sb, ref pass, ref fail, "错误密码后输入已清空",
                (int)fCur.GetValue(lockComp) == 0, "currentPressNum=" + fCur.GetValue(lockComp));

            // 用例 2：正确密码 7-3-5 -> 解锁
            SimulateInput(mReset, fInput, fCur, lockComp, mCheck, new[] { 7, 3, 5 });
            Check(sb, ref pass, ref fail, "输入 7-3-5 后解锁", !lockComp.IsLocked, "isLocked=" + lockComp.IsLocked);
            Check(sb, ref pass, ref fail, "解锁后输入已清空（不进入重设流程）",
                (int)fCur.GetValue(lockComp) == 0, "currentPressNum=" + fCur.GetValue(lockComp));

            // 用例 3：解锁后密码不会被改动
            var code2 = (int[])fCombo.GetValue(lockComp);
            Check(sb, ref pass, ref fail, "解锁后密码保持 7,3,5 不变",
                code2[0] == 7 && code2[1] == 3 && code2[2] == 5, string.Join(",", code2));

            // 用例 4：解锁状态下再输入不会重新上锁，也不会改密码
            SimulateInput(mReset, fInput, fCur, lockComp, mCheck, new[] { 9, 9, 9 });
            Check(sb, ref pass, ref fail, "解锁状态下仍保持解锁", !lockComp.IsLocked, "isLocked=" + lockComp.IsLocked);
            var code3 = (int[])fCombo.GetValue(lockComp);
            Check(sb, ref pass, ref fail, "解锁状态下密码未被覆盖",
                code3[0] == 7 && code3[1] == 3 && code3[2] == 5, string.Join(",", code3));

            // 用例 5：走真实按键路径（XRButtonInteractable.Pressed -> CombinationLock）
            // 这条用例覆盖射线点击真正使用的那条链路，不经过内部方法直调。
            var fBtns = t.GetField("comboButtons", Flags);
            var fLocked = t.GetField("isLocked", Flags);
            var fInputText = t.GetField("inputText", Flags);
            var mStart = t.GetMethod("Start", Flags);
            var mFire = typeof(XRButtonInteractable).GetMethod("Fire",
                BindingFlags.Instance | BindingFlags.NonPublic);

            bool pathOk = fBtns != null && fLocked != null && mStart != null && mFire != null;
            Check(sb, ref pass, ref fail, "按键事件入口可用（Pressed -> Fire）", pathOk, "反射缺失");

            if (pathOk)
            {
                fLocked.SetValue(lockComp, true);
                mStart.Invoke(lockComp, null);            // 重新接线 Pressed 事件

                var btns = (XRButtonInteractable[])fBtns.GetValue(lockComp);
                var b7 = FindButton(btns, 7);
                Check(sb, ref pass, ref fail, "能找到 key=7 的按键", b7 != null, "null");

                if (b7 != null)
                {
                    Fire(b7, mFire);
                    int n1 = (int)fCur.GetValue(lockComp);
                    Check(sb, ref pass, ref fail, "按一次 7 后输入位数为 1", n1 == 1, "n=" + n1);

                    string shown = "(无输入框引用)";
                    if (fInputText != null && fInputText.GetValue(lockComp) is TMPro.TMP_Text it)
                        shown = it.text;
                    Check(sb, ref pass, ref fail, "输入框显示 \"7\"", shown == "7", "显示=" + shown);

                    Fire(FindButton(btns, 3), mFire);
                    Fire(FindButton(btns, 5), mFire);
                    Check(sb, ref pass, ref fail, "通过按键输入 7-3-5 后解锁",
                        !lockComp.IsLocked, "isLocked=" + lockComp.IsLocked);
                }
            }

            sb.AppendLine("-------------------------");
            sb.AppendLine(fail == 0 ? $"全部通过：{pass}/{pass}" : $"通过 {pass}，失败 {fail}");
            sb.AppendLine("===== 回归结束 =====");

            if (fail == 0)
            {
                Debug.Log(sb.ToString());
                Debug.Log("[LockTest] PASS");
            }
            else
            {
                Debug.LogError(sb.ToString());
                Debug.LogError("[LockTest] FAIL");
                EditorApplication.Exit(1);
            }
        }
        catch (Exception e)
        {
            Debug.LogError("[LockTest] EXCEPTION: " + e);
            EditorApplication.Exit(1);
        }
    }

    static void SimulateInput(MethodInfo reset, FieldInfo inputF, FieldInfo curF, CombinationLock target,
                              MethodInfo check, int[] digits)
    {
        reset.Invoke(target, null);                     // 等价于 ResetUserValues()
        inputF.SetValue(target, (int[])digits.Clone()); // 缓存输入值
        curF.SetValue(target, digits.Length);           // 已输入位数达到密码长度
        check.Invoke(target, null);                     // 触发校验
    }

    static XRButtonInteractable FindButton(XRButtonInteractable[] btns, int key)
    {
        if (btns == null) return null;
        for (int i = 0; i < btns.Length; i++)
            if (btns[i] != null && btns[i].KeyValue == key) return btns[i];
        return null;
    }

    static void Fire(XRButtonInteractable btn, MethodInfo fire)
    {
        if (btn == null || fire == null) return;
        fire.Invoke(btn, new object[] { "自检" });
    }

    static void Check(StringBuilder sb, ref int pass, ref int fail, string name, bool ok, string actual)
    {
        if (ok) { pass++; sb.AppendLine($"[PASS] {name}"); }
        else { fail++; sb.AppendLine($"[FAIL] {name}  -> 实际: {actual}"); }
    }
}
