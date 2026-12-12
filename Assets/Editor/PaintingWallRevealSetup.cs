using System;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// 一键搭建「两幅画齐挂 → 墙渐隐失碰撞」机关。
/// 在 Main 场景里查找 Socket(1)/Painting(1)、Socket (2)/Painting(2) 与两面可变化墙，
/// 写入 PaintingWallReveal 并保存。两幅画都挂上时才触发，渐隐 3 秒。
///
/// 注意：重跑时若已有绑定，会保留其 socket/painting/wall 引用与名字，
/// 不覆盖用户在 Inspector 里微调过的对应关系。
///
/// 菜单：Tools/古堡寻秘/一键搭建挂画渐隐墙机关
/// 命令行：-executeMethod PaintingWallRevealSetup.BuildFromCommandLine
/// </summary>
public static class PaintingWallRevealSetup
{
    public const string ScenePath = "Assets/Scenes/Main.unity";
    public const string RootName = "Painting Wall Reveal";

    const string S1 = "Socket(1)";
    const string P1 = "Painting(1)";
    const string W1 = "Wall_Straight_Can_Change_01";
    const string S2 = "Socket (2)";
    const string P2 = "Painting(2)";
    const string W2 = "Wall_Straight_Can_Change_02";

    [MenuItem("Tools/古堡寻秘/一键搭建挂画渐隐墙机关", false, 20)]
    public static void BuildMenu()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        var root = BuildInternal();
        if (root == null) return;

        Selection.activeGameObject = root;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("[PaintingWallSetup] 机关已写入并保存：" + ScenePath);
        Debug.Log(VerifyAndReport());
    }

    /// <summary>只读自检：不修改场景，打印组件实际反序列化后的触发条件与渐隐时长。</summary>
    public static void VerifyFromCommandLine()
    {
        try
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var report = VerifyAndReport();
            Debug.Log(report);
            Debug.Log("[PaintingWallSetup] VERIFY_SUCCESS");
        }
        catch (Exception e)
        {
            Debug.LogError("[PaintingWallSetup] VERIFY_FAILED: " + e);
            EditorApplication.Exit(1);
        }
    }

    public static void BuildFromCommandLine()
    {
        try
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (BuildInternal() == null) throw new Exception("BuildInternal 返回空对象");
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new Exception("场景保存失败: " + ScenePath);

            Debug.Log(VerifyAndReport());
            Debug.Log("[PaintingWallSetup] SUCCESS");
        }
        catch (Exception e)
        {
            Debug.LogError("[PaintingWallSetup] FAILED: " + e);
            EditorApplication.Exit(1);
        }
    }

    static GameObject BuildInternal()
    {
        var s1 = FindByName(S1) != null ? FindByName(S1).GetComponent<XRSocketInteractor>() : null;
        var s2 = FindByName(S2) != null ? FindByName(S2).GetComponent<XRSocketInteractor>() : null;
        var p1 = FindByName(P1) != null ? FindByName(P1).GetComponent<XRGrabInteractable>() : null;
        var p2 = FindByName(P2) != null ? FindByName(P2).GetComponent<XRGrabInteractable>() : null;
        var w1 = FindByName(W1);
        var w2 = FindByName(W2);

        // 复用已有挂载节点，避免重复搭建
        GameObject root = GameObject.Find(RootName);
        if (root == null)
            root = new GameObject(RootName);

        var reveal = root.GetComponent<PaintingWallReveal>();
        if (reveal == null) reveal = root.AddComponent<PaintingWallReveal>();

        // 优先复用已有绑定，保留用户在 Inspector 里微调过的对应关系
        var old = reveal.GetBindings();
        var bindings = new PaintingWallReveal.Binding[2];
        bindings[0] = Merge(old != null && old.Length > 0 ? old[0] : null, s1, S1, p1, P1, w1, W1);
        bindings[1] = Merge(old != null && old.Length > 1 ? old[1] : null, s2, S2, p2, P2, w2, W2);

        // 两幅画齐挂后渐隐 3s；保留渲染器（alpha=0 即可）；机关不反向恢复
        reveal.Configure(bindings, 3f, false, false);
        EditorUtility.SetDirty(root);
        EditorUtility.SetDirty(reveal);
        return root;
    }

    /// <summary>已有绑定优先：非空引用/名字一律保留，只在缺失时用默认查找结果补齐。</summary>
    static PaintingWallReveal.Binding Merge(
        PaintingWallReveal.Binding prev,
        XRSocketInteractor socket, string socketName,
        XRGrabInteractable painting, string paintingName,
        GameObject wall, string wallName)
    {
        var b = new PaintingWallReveal.Binding();
        b.socket = prev != null && prev.socket != null ? prev.socket : socket;
        b.socketName = Pick(prev != null ? prev.socketName : null, socketName);
        b.painting = prev != null && prev.painting != null ? prev.painting : painting;
        b.paintingName = Pick(prev != null ? prev.paintingName : null, paintingName);
        b.wall = prev != null && prev.wall != null ? prev.wall : wall;
        b.wallName = Pick(prev != null ? prev.wallName : null, wallName);
        return b;
    }

    static string Pick(string preferred, string fallback)
    {
        return string.IsNullOrEmpty(preferred) ? fallback : preferred;
    }

    static GameObject FindByName(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var scene = SceneManager.GetActiveScene();
        var roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            var all = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < all.Length; j++)
                if (all[j].name == name) return all[j].gameObject;
        }
        return null;
    }

    static string VerifyAndReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("===== 挂画渐隐墙机关自检 =====");
        var root = GameObject.Find(RootName);
        sb.AppendLine("挂载节点: " + (root != null ? "OK" : "缺失"));
        if (root == null) return sb.ToString();

        var reveal = root.GetComponent<PaintingWallReveal>();
        sb.AppendLine("PaintingWallReveal: " + (reveal != null ? "OK" : "缺失"));
        if (reveal == null) return sb.ToString();
        sb.AppendLine(string.Format("触发条件: {0} 幅画齐挂 | 渐隐 {1:F2}s",
            reveal.GetBindings().Length, reveal.FadeSeconds));

        foreach (var b in reveal.GetBindings())
        {
            if (b == null) continue;
            sb.AppendLine(string.Format("  插孔 {0}={1} | 画 {2}={3} | 墙 {4}={5}",
                b.socketName, b.socket != null ? "OK" : "缺失",
                b.paintingName, b.painting != null ? "OK" : "缺失",
                b.wallName, b.wall != null ? "OK" : "缺失"));
        }
        sb.AppendLine("===== 自检结束 =====");
        return sb.ToString();
    }
}
