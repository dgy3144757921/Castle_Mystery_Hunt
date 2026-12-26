using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

/// <summary>保留场景内的密码锁。只有整块面板缺失时才从新版预制件恢复。</summary>
public static class CombinationLockBuilder
{
    public const string ScenePath = "Assets/Scenes/Main.unity";
    public const string RootName = "LockPanel (XR UI)";
    public const string EventSystemName = "EventSystem";
    public static readonly Vector3 PanelPosition = new Vector3(1.1f, 1.34f, 11.13f);
    public static readonly Vector3 PanelEuler = Vector3.zero;
    const string PrefabPath = "Assets/Chime/Prefabs/LockPanel.prefab";

    [MenuItem("Tools/古堡寻秘/检查或创建密码锁面板", false, 10)]
    public static void BuildMenu() => RunOnMain(false, "LockSetup", Build);
    public static void BuildFromCommandLine() => RunOnMain(true, "LockSetup", Build);

    // 两个工具共用场景入口。菜单不自动保存同学尚未保存的其他修改。
    internal static void RunOnMain(bool batch, string tag, Func<(GameObject target, bool changed)> run)
    {
        int undoGroup = -1;
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请退出运行模式再配置场景。");
            var scene = SceneManager.GetActiveScene();
            if (batch || scene.path != ScenePath || SceneManager.sceneCount != 1)
            {
                if (!batch && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            bool wasDirty = scene.isDirty;
            Undo.IncrementCurrentGroup();
            undoGroup = Undo.GetCurrentGroup();
            var (target, changed) = run();
            if (!batch) Selection.activeGameObject = target;
            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                if (!batch && wasDirty) Debug.Log($"[{tag}] 已更新，保留场景未保存状态。");
                else if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("场景保存失败。");
            }
            Undo.CollapseUndoOperations(undoGroup);
            Debug.Log($"[{tag}] SUCCESS");
        }
        catch (Exception error)
        {
            if (undoGroup >= 0) Undo.RevertAllDownToGroup(undoGroup);
            Debug.LogError($"[{tag}] FAILED {error}");
            if (batch) EditorApplication.Exit(1);
        }
    }

    static T Find<T>() where T : Component =>
        Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).SingleOrDefault();

    static (GameObject, bool) Build()
    {
        var panel = Find<CombinationLock>();
        bool restore = !panel;
        if (restore)
        {
            if (SceneManager.GetActiveScene().GetRootGameObjects().Any(go => go.name == RootName))
                throw new InvalidOperationException("同名面板缺少 CombinationLock，已保留原对象。");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (!prefab || !prefab.GetComponent<CombinationLock>() || !prefab.GetComponent<Canvas>() || !Camera.main)
                throw new InvalidOperationException("请检查 Main Camera 与密码锁预制件 " + PrefabPath);
            var root = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(root, "恢复密码锁");
            root.name = RootName;
            var rect = (RectTransform)root.transform;
            rect.anchoredPosition3D = PanelPosition;
            rect.localEulerAngles = PanelEuler;
            panel = root.GetComponent<CombinationLock>();
            var canvas = root.GetComponent<Canvas>();
            canvas.worldCamera = Camera.main;
            PrefabUtility.RecordPrefabInstancePropertyModifications(root);
            PrefabUtility.RecordPrefabInstancePropertyModifications(canvas);
            PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
        }

        RefreshLayout(panel);
        var view = panel.GetComponent<Canvas>();
        var data = new SerializedObject(panel);
        var buttons = data.FindProperty("comboButtons");
        if (!view || view.renderMode != RenderMode.WorldSpace || !panel.GetComponent<TrackedDeviceGraphicRaycaster>() ||
            !data.FindProperty("inputText").objectReferenceValue || panel.CodeLength != 3 || buttons.arraySize != 10)
            throw new InvalidOperationException("请检查世界空间画布、三位密码和面板引用。");
        var keys = panel.GetComponentsInChildren<XRButtonInteractable>(true);
        if (keys.Length != 10 || keys.Select(k => k.transform.position).Distinct().Count() != 10)
            throw new InvalidOperationException("按键缺失或位置重叠。");
        for (int i = 0; i < 10; i++)
        {
            var key = buttons.GetArrayElementAtIndex(i).objectReferenceValue as XRButtonInteractable;
            if (!key || key.KeyValue != i || !keys.Contains(key) || !key.GetComponent<Image>() || !key.GetComponent<BoxCollider>())
                throw new InvalidOperationException($"请检查数字键 {i} 的绑定、图像和碰撞体。");
        }
        if (!view.worldCamera) Debug.LogWarning("[LockSetup] 现有画布未指定事件相机，请检查 Main Camera。", view);

        Connect<FinalDoorUnlock>("lockPanel", panel, restore);
        Connect<CastleHUD>("lockPanel", panel, restore);
        Connect<DesktopActions>("keypad", panel, restore);
        CheckEventSystem(restore);
        Debug.Log(restore ? "[LockSetup] 已恢复密码锁并接通场景引用。" : "[LockSetup] 已验证，保留现有面板。", panel);
        return (panel.gameObject, restore);
    }

    static void Connect<T>(string field, CombinationLock panel, bool restore) where T : Component
    {
        var owner = Find<T>();
        if (!owner) throw new InvalidOperationException($"缺少 {typeof(T).Name}。");
        var data = new SerializedObject(owner);
        var link = data.FindProperty(field);
        if (link.objectReferenceValue == panel) return;
        if (!restore) throw new InvalidOperationException($"请检查 {typeof(T).Name}.{field} 的面板引用。");
        link.objectReferenceValue = panel;
        data.ApplyModifiedProperties();
    }

    static void CheckEventSystem(bool restore)
    {
        var events = Find<EventSystem>();
        if (!events && restore)
        {
            var go = new GameObject(EventSystemName, typeof(EventSystem));
            Undo.RegisterCreatedObjectUndo(go, "恢复事件系统");
            events = go.GetComponent<EventSystem>();
        }
        if (!events) throw new InvalidOperationException("缺少 EventSystem。");
        var xr = events.GetComponent<XRUIInputModule>();
        var old = events.GetComponent<StandaloneInputModule>();
        if (restore)
        {
            if (!xr) xr = Undo.AddComponent<XRUIInputModule>(events.gameObject);
            Undo.RegisterFullObjectHierarchyUndo(events.gameObject, "启用 XR 输入");
            if (old) old.enabled = false;
            events.gameObject.SetActive(true);
            events.enabled = xr.enabled = true;
            xr.enableXRInput = xr.enableMouseInput = true;
            xr.enableTouchInput = false;
        }
        if (!events.gameObject.activeInHierarchy || !events.enabled || !xr || !xr.enabled || !xr.enableXRInput || (old && old.enabled))
            throw new InvalidOperationException("请检查 EventSystem 和 XRUIInputModule。");
    }

    // 批处理没有下一帧的 Canvas 排版，需主动刷新各数字键所在的网格。
    public static void RefreshLayout(Component panel)
    {
        foreach (var grid in panel.GetComponentsInChildren<GridLayoutGroup>())
            if (grid.isActiveAndEnabled) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)grid.transform);
        Canvas.ForceUpdateCanvases();
    }
}
