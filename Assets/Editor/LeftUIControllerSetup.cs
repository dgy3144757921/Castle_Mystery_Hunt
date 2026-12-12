using System;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// 为左手配置专用的 UI Controller（对应 PPT UI1 第 14~16 页）。
/// 做法：以场景里已有的 Left Ray Controller 为模板复制一份，改造为只管 UI 的射线，
/// 并把原射线的 UI 互动关掉，避免同一次 Trigger 同时触发两条射线。
///
/// 菜单：Tools/古堡寻秘/配置左手 UI Controller
/// 命令行：-executeMethod LeftUIControllerSetup.SetupFromCommandLine
/// </summary>
public static class LeftUIControllerSetup
{
    public const string ScenePath = "Assets/Scenes/Main.unity";
    public const string LeftControllerPath = "XR Origin (XR Rig)/Camera Offset/Left Controller";
    public const string TemplateName = "Left Ray Controller";
    public const string UIControllerName = "Left UI Controller";

    const int UILayer = 5;

    [MenuItem("Tools/古堡寻秘/配置左手 UI Controller", false, 11)]
    public static void SetupMenu()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        var go = Setup();
        if (go != null)
        {
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[UI-Ctrl] 左手 UI Controller 已配置并保存。");
        }
    }

    public static void SetupFromCommandLine()
    {
        try
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var go = Setup();
            if (go == null) throw new Exception("配置失败");

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new Exception("场景保存失败");

            Debug.Log(Report());
            Debug.Log("[UI-Ctrl] SUCCESS");
        }
        catch (Exception e)
        {
            Debug.LogError("[UI-Ctrl] FAILED: " + e);
            EditorApplication.Exit(1);
        }
    }

    /// <summary>执行配置，返回新建的 UI Controller。已存在时会先删除重建，可重复运行。</summary>
    public static GameObject Setup()
    {
        var origin = GameObject.Find("XR Origin (XR Rig)");
        if (origin == null) { Debug.LogError("[UI-Ctrl] 找不到 XR Origin"); return null; }

        var left = origin.transform.Find("Camera Offset/Left Controller");
        if (left == null) { Debug.LogError("[UI-Ctrl] 找不到 Left Controller"); return null; }

        var template = left.Find(TemplateName);
        if (template == null) { Debug.LogError("[UI-Ctrl] 找不到模板 " + TemplateName); return null; }

        // 幂等：删掉旧的
        var old = left.Find(UIControllerName);
        if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);

        // 以现有射线控制器为模板复制（Instantiate 会自动重映射内部引用，如 LineRenderer / InteractionManager）
        var uiGO = UnityEngine.Object.Instantiate(template.gameObject, left);
        uiGO.name = UIControllerName;
        uiGO.SetActive(true);

        int uiMask = 1 << UILayer;

        // 1) UI 射线：只打 UI 层，开启 UI 互动，射程收短
        var ray = uiGO.GetComponent<XRRayInteractor>();
        if (ray == null) { Debug.LogError("[UI-Ctrl] 模板上没有 XRRayInteractor"); return null; }

        ray.raycastMask = uiMask;
        ray.interactionLayers = -1;            // 按钮的 Interaction Layer 是 Default，全开即可
        ray.maxRaycastDistance = 6f;
        ray.enableUIInteraction = true;
        ray.allowHoveredActivate = false;
        ray.hitClosestOnly = false;
        ray.attachTransform = null;
        ray.rayOriginTransform = null;

        // 2) 视觉：改成青色细线，与指物射线区分（PPT 第 16 页「改变射线样式以便区分」）
        var lr = uiGO.GetComponent<LineRenderer>();
        if (lr != null)
        {
            var cyan = new Color(0.25f, 0.85f, 0.95f, 1f);
            lr.startColor = cyan;
            lr.endColor = new Color(cyan.r, cyan.g, cyan.b, 0.35f);
            lr.startWidth = 0.003f;
            lr.endWidth = 0.002f;
        }
        var lv = uiGO.GetComponent<XRInteractorLineVisual>();
        if (lv != null)
        {
            lv.lineWidth = 0.003f;
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.25f, 0.85f, 0.95f), 0f),
                    new GradientColorKey(new Color(0.25f, 0.85f, 0.95f), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.25f, 1f) });
            lv.validColorGradient = g;
        }

        // 3) 原射线（主射线）：保留扳机做 3D 交互，但掩码不再剔除 UI 层。
        //    原因：面板在 UI 层，掩码剔除 UI 后主射线物理上打不到按钮，
        //    表现就是「看得见面板、扣扳机没反应」。UI 互动仍关闭，避免与 UI 射线重复投递 UI Press。
        var srcRay = template.GetComponent<XRRayInteractor>();
        if (srcRay != null)
        {
            srcRay.raycastMask = ~0;
            srcRay.enableUIInteraction = false;
            EditorUtility.SetDirty(srcRay);
        }

        EditorUtility.SetDirty(uiGO);
        Debug.Log("[UI-Ctrl] 已创建 " + UIControllerName + "，原 " + TemplateName + " 已关闭 UI 互动。");
        return uiGO;
    }

    public static string Report()
    {
        var sb = new StringBuilder();
        sb.AppendLine("===== 左手 UI Controller 自检 =====");

        var origin = GameObject.Find("XR Origin (XR Rig)");
        var left = origin != null ? origin.transform.Find("Camera Offset/Left Controller") : null;
        sb.AppendLine("Left Controller: " + (left != null ? "OK" : "缺失"));
        if (left == null) return sb.ToString();

        var ui = left.Find(UIControllerName);
        sb.AppendLine("Left UI Controller: " + (ui != null ? "OK" : "缺失"));
        if (ui != null)
        {
            var ray = ui.GetComponent<XRRayInteractor>();
            sb.AppendLine("  XRRayInteractor: " + (ray != null ? "OK" : "缺失"));
            if (ray != null)
            {
                sb.AppendLine("  enableUIInteraction = " + ray.enableUIInteraction);
                sb.AppendLine("  raycastMask = " + ray.raycastMask.value + "（期望 " + (1 << UILayer) + " = UI 层）");
                sb.AppendLine("  maxDistance = " + ray.maxRaycastDistance);
                sb.AppendLine("  lineType = " + ray.lineType);
            }
            sb.AppendLine("  ActionBasedController: " + (ui.GetComponent<XRBaseController>() != null ? "OK" : "缺失"));
            sb.AppendLine("  XRInteractorLineVisual: " + (ui.GetComponent<XRInteractorLineVisual>() != null ? "OK" : "缺失"));
        }

        var tpl = left.Find(TemplateName);
        if (tpl != null)
        {
            var r = tpl.GetComponent<XRRayInteractor>();
            if (r != null)
            {
                sb.AppendLine("原射线 enableUIInteraction = " + r.enableUIInteraction + "（期望 False）");
                sb.AppendLine("原射线 raycastMask = " + r.raycastMask.value + "（期望 全部层，可命中 UI 层 5）");
                sb.AppendLine("原射线可命中 UI 层? " + ((r.raycastMask.value & (1 << UILayer)) != 0) + "（期望 True）");
            }
        }
        sb.AppendLine("===== 自检结束 =====");
        return sb.ToString();
    }
}
