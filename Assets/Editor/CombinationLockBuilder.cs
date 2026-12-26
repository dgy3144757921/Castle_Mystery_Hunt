using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// 检查或创建密码锁面板（复刻课堂 PPT UI1~UI4 的 Combination Lock）。
/// 生成内容：World Space XR Canvas + 数字键盘 + 状态显示 + CombinationLock 控制器，
/// 并补齐 XR UI 所需的 EventSystem / XRUIInputModule 配置。
///
/// 菜单：Tools/古堡寻秘/检查或创建密码锁面板
/// 命令行：-executeMethod CombinationLockBuilder.BuildFromCommandLine
/// </summary>
public static class CombinationLockBuilder
{
    public const string ScenePath = "Assets/Scenes/Main.unity";
    public const string RootName = "LockPanel (XR UI)";
    public const string EventSystemName = "EventSystem";

    // 仅用于面板缺失时的初始位置；保留场景内已经编辑好的面板和引用。
    public static readonly Vector3 PanelPosition = new Vector3(-1.214f, 1.35f, 11.399f);
    public static readonly Vector3 PanelEuler = Vector3.zero;
    static readonly int[] DefaultCode = { 3, 4, 0 };

    static readonly Color PanelBg = new Color(0.086f, 0.078f, 0.090f, 0.97f);
    static readonly Color PanelEdge = new Color(0.42f, 0.325f, 0.176f, 1f);
    static readonly Color KeyNormal = new Color(0.157f, 0.145f, 0.176f, 1f);
    static readonly Color KeyHover = new Color(0.361f, 0.290f, 0.161f, 1f);
    static readonly Color KeyPressed = new Color(0.757f, 0.580f, 0.200f, 1f);
    static readonly Color LockRed = new Color(0.55f, 0.14f, 0.12f, 1f);
    static readonly Color UnlockGreen = new Color(0.12f, 0.52f, 0.26f, 1f);
    static readonly Color TextLight = new Color(0.929f, 0.878f, 0.757f, 1f);
    static readonly Color InputBg = new Color(0.031f, 0.031f, 0.043f, 1f);

    const float CanvasW = 640f;
    const float CanvasH = 800f;

    [MenuItem("Tools/古堡寻秘/检查或创建密码锁面板", false, 10)]
    public static void BuildMenu()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        var existing = UnityEngine.Object.FindObjectOfType<CombinationLock>(true);
        if (existing)
        {
            Selection.activeGameObject = existing.gameObject;
            Debug.Log("[LockSetup] 保留现有面板及其引用。");
            return;
        }
        var root = BuildInternal();
        if (root != null)
        {
            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[LockSetup] 密码锁面板已生成并保存到 " + ScenePath);
        }
    }

    public static void BuildFromCommandLine()
    {
        try
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (UnityEngine.Object.FindObjectOfType<CombinationLock>(true))
            {
                Debug.Log(VerifyAndReport());
                return;
            }
            var root = BuildInternal();
            if (root == null) throw new Exception("BuildInternal 返回空对象");

            EditorSceneManager.MarkSceneDirty(scene);
            bool ok = EditorSceneManager.SaveScene(scene, ScenePath);
            if (!ok) throw new Exception("场景保存失败: " + ScenePath);

            Debug.Log(VerifyAndReport());
            Debug.Log("[LockSetup] SUCCESS");
        }
        catch (Exception e)
        {
            Debug.LogError("[LockSetup] FAILED: " + e);
            EditorApplication.Exit(1);
        }
    }

    // ---------------------------------------------------------------- 主流程

    static GameObject BuildInternal()
    {
        if (GameObject.Find(RootName))
            throw new InvalidOperationException("同名对象缺少 CombinationLock，请先检查原始面板。");

        int uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer < 0) uiLayer = 5;

        TMP_FontAsset font = LoadDisplayFont();
        Sprite panelSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
        Sprite keySprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        // ---- 根节点：World Space Canvas
        var root = new GameObject(RootName, typeof(RectTransform));
        var rootRT = root.GetComponent<RectTransform>();
        rootRT.sizeDelta = new Vector2(CanvasW, CanvasH);
        rootRT.localScale = Vector3.one * 0.001f;      // 1 local unit = 1mm -> 0.64m x 0.80m
        rootRT.localPosition = PanelPosition;
        rootRT.localEulerAngles = PanelEuler;

        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;

        // XR UI 射线命中 UGUI 必需（与 PPT「UI Canvas 附带 XR 相关脚本」一致）
        root.AddComponent<TrackedDeviceGraphicRaycaster>();

        // ---- 底板
        var bg = CreateImage("Background", rootRT, panelSprite, PanelBg, Image.Type.Simple,
            new Vector2(CanvasW, CanvasH), Vector2.zero);
        Stretch(bg.rectTransform);
        var outline = bg.gameObject.AddComponent<Outline>();
        outline.effectColor = PanelEdge;
        outline.effectDistance = new Vector2(4f, 4f);

        // ---- 标题
        var title = CreateText("TitleText", rootRT, "Enter 3 digits", 34f,
            new Vector2(560f, 80f), new Vector2(0f, 330f), TextLight, font);
        title.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        title.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);

        // ---- 输入显示框
        var inputPanel = CreateImage("InputPanel", rootRT, keySprite, InputBg, Image.Type.Sliced,
            new Vector2(520f, 120f), new Vector2(0f, 205f));
        var inputText = CreateText("InputText", inputPanel.rectTransform, "-  -  -", 56f,
            new Vector2(500f, 110f), Vector2.zero, TextLight, font);
        Stretch(inputText.rectTransform, 8f);

        // ---- 状态徽标
        var statusBadge = CreateImage("StatusBadge", rootRT, keySprite, LockRed, Image.Type.Sliced,
            new Vector2(340f, 58f), new Vector2(0f, 105f));
        var statusText = CreateText("StatusText", statusBadge.rectTransform, "Locked", 30f,
            new Vector2(320f, 54f), Vector2.zero, Color.white, font);
        Stretch(statusText.rectTransform, 4f);

        // ---- 数字键 1-9（Grid Layout Group，3 列）
        var gridGO = new GameObject("KeyPad", typeof(RectTransform), typeof(GridLayoutGroup));
        var gridRT = gridGO.GetComponent<RectTransform>();
        gridRT.SetParent(rootRT, false);
        gridRT.anchorMin = gridRT.anchorMax = new Vector2(0.5f, 0.5f);
        gridRT.pivot = new Vector2(0.5f, 0.5f);
        gridRT.sizeDelta = new Vector2(414f, 312f);
        gridRT.anchoredPosition = new Vector2(0f, -110f);

        var grid = gridGO.GetComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(130f, 96f);
        grid.spacing = new Vector2(12f, 12f);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 3;
        grid.childAlignment = TextAnchor.MiddleCenter;
        grid.padding = new RectOffset(0, 0, 0, 0);

        var buttons = new XRButtonInteractable[10];
        for (int key = 1; key <= 9; key++)
        {
            buttons[key] = CreateKeyButton(gridRT, key, keySprite, font);

            // GridLayoutGroup 的排布依赖 Canvas 布局时序，批处理/无渲染环境下不会执行，
            // 导致 9 个键全部叠在中心且坐标存成 0。这里显式算出 3×3 的位置并写死，
            // 与 Grid 的 MiddleCenter 结果一致；运行时 Grid 即使重算也是同样的位置。
            int idx = key - 1;
            int col = idx % 3;
            int row = idx / 3;
            var keyRT = buttons[key].GetComponent<RectTransform>();
            keyRT.anchorMin = keyRT.anchorMax = new Vector2(0.5f, 0.5f);
            keyRT.pivot = new Vector2(0.5f, 0.5f);
            keyRT.anchoredPosition = new Vector2((col - 1) * 142f, (1 - row) * 108f);
        }

        // ---- 数字键 0（单独一行居中，宽度对齐三列）
        buttons[0] = CreateKeyButton(rootRT, 0, keySprite, font);
        var zeroRT = buttons[0].GetComponent<RectTransform>();
        zeroRT.sizeDelta = new Vector2(414f, 96f);
        zeroRT.anchoredPosition = new Vector2(0f, -326f);

        // ---- 控制器
        var lockComp = root.AddComponent<CombinationLock>();
        lockComp.Bind(buttons, title, inputText, statusText, statusBadge, DefaultCode);

        // ---- XR UI 事件系统
        EnsureEventSystem();

        // ---- 左手 UI Controller（PPT UI1 第 14~16 页）
        LeftUIControllerSetup.Setup();

        SetLayerRecursive(root, uiLayer);

        EditorUtility.SetDirty(root);
        foreach (var b in buttons)
        {
            if (b != null) EditorUtility.SetDirty(b.GetComponent<RectTransform>());
        }
        return root;
    }

    // ---------------------------------------------------------------- 组件创建

    static XRButtonInteractable CreateKeyButton(Transform parent, int key, Sprite sprite, TMP_FontAsset font)
    {
        var go = new GameObject("Btn_" + key, typeof(RectTransform), typeof(Image));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(130f, 96f);
        rt.anchoredPosition = Vector2.zero;

        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.color = KeyNormal;
        image.raycastTarget = false;   // 交互交给 XRSimpleInteractable + Collider，避免 UGUI 抢事件

        var label = CreateText("Label", rt, key.ToString(), 46f,
            new Vector2(130f, 96f), Vector2.zero, TextLight, font);
        Stretch(label.rectTransform);

        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(key == 0 ? 414f : 130f, 96f, 10f);
        col.center = new Vector3(0f, 0f, -5f);

        var btn = go.AddComponent<XRButtonInteractable>();
        btn.Configure(key, image);
        return btn;
    }

    static Image CreateImage(string name, Transform parent, Sprite sprite, Color color,
                             Image.Type type, Vector2 size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;

        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.type = type;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static TextMeshProUGUI CreateText(string name, Transform parent, string content, float fontSize,
                                      Vector2 size, Vector2 pos, Color color, TMP_FontAsset font)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableWordWrapping = false;
        tmp.raycastTarget = false;
        if (font != null) tmp.font = font;
        return tmp;
    }

    static void Stretch(RectTransform rt, float padding = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(padding, padding);
        rt.offsetMax = new Vector2(-padding, -padding);
    }

    static TMP_FontAsset LoadDisplayFont()
    {
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/MyFonts/CHILLER SDF.asset");
        if (font == null)
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        if (font == null) font = TMP_Settings.defaultFontAsset;
        return font;
    }

    static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform child in go.transform)
            SetLayerRecursive(child.gameObject, layer);
    }

    // ---------------------------------------------------------------- EventSystem

    static void EnsureEventSystem()
    {
        EventSystem es = null;
#if UNITY_2023_1_OR_NEWER
        es = UnityEngine.Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);
#else
        es = UnityEngine.Object.FindObjectOfType<EventSystem>(true);
#endif
        if (es == null)
        {
            var go = new GameObject(EventSystemName, typeof(EventSystem), typeof(XRUIInputModule));
            es = go.GetComponent<EventSystem>();
            Debug.Log("[LockSetup] 场景无 EventSystem，已新建。");
        }

        // StandaloneInputModule 与 XRUIInputModule 同时启用会冲突，保留组件但禁用
        var standalone = es.GetComponent<StandaloneInputModule>();
        if (standalone != null && standalone.enabled)
        {
            standalone.enabled = false;
            Debug.Log("[LockSetup] 已禁用 StandaloneInputModule（改用 XRUIInputModule）。");
        }

        var xrModule = es.GetComponent<XRUIInputModule>();
        if (xrModule == null) xrModule = es.gameObject.AddComponent<XRUIInputModule>();

        var so = new SerializedObject(xrModule);
        SetBool(so, "m_EnableXRInput", true);
        SetBool(so, "m_EnableMouseInput", true);   // 编辑器内用模拟器/鼠标可测
        SetBool(so, "m_EnableTouchInput", false);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(xrModule);
    }

    static void SetBool(SerializedObject so, string prop, bool value)
    {
        var p = so.FindProperty(prop);
        if (p != null && p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value;
    }

    // ---------------------------------------------------------------- 清理与自检

    // 无渲染的批处理不会触发下一帧 Canvas 排版，需要对具体的 Grid 主动刷新。
    public static void RefreshLayout(Component panel)
    {
        foreach (var grid in panel.GetComponentsInChildren<GridLayoutGroup>())
            if (grid.isActiveAndEnabled) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)grid.transform);
        Canvas.ForceUpdateCanvases();
    }

    static string VerifyAndReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("===== 密码锁自检 =====");

        var root = GameObject.Find(RootName);
        sb.AppendLine("面板对象: " + (root != null ? "OK" : "缺失"));
        if (root == null) return sb.ToString();

        RefreshLayout(root.transform);
        var canvas = root.GetComponent<Canvas>();
        sb.AppendLine("Canvas 渲染模式: " + (canvas != null ? canvas.renderMode.ToString() : "缺失"));
        sb.AppendLine("TrackedDeviceGraphicRaycaster: " +
            (root.GetComponent<TrackedDeviceGraphicRaycaster>() != null ? "OK" : "缺失"));
        sb.AppendLine("世界尺寸: " + (root.transform.localScale.x * CanvasW).ToString("F2") + "m x " +
                      (root.transform.localScale.y * CanvasH).ToString("F2") + "m");
        sb.AppendLine("位置: " + root.transform.position.ToString("F2"));

        var lockComp = root.GetComponent<CombinationLock>();
        sb.AppendLine("CombinationLock: " + (lockComp != null ? "OK，密码位数 " + lockComp.CodeLength : "缺失"));

        var btns = root.GetComponentsInChildren<XRButtonInteractable>(true);
        sb.AppendLine("按键数量: " + btns.Length + "（期望 10）");

        // Grid 未排布时 9 个键会完全重叠，这里用世界坐标去重来暴露该问题
        var distinctPos = new HashSet<Vector3>();
        foreach (var b in btns) distinctPos.Add(b.transform.position);
        sb.AppendLine("不同位置的按键数: " + distinctPos.Count + "（期望 10；小于 10 说明 Grid Layout 未生效）");

        var cam = Camera.main;
        if (cam != null)
        {
            Vector3 toCam = (cam.transform.position - root.transform.position).normalized;
            float dot = Vector3.Dot(root.transform.forward, toCam);
            sb.AppendLine("面板正面朝向相机: " + (dot < 0f ? "是" : "否（玩家看到的是背面，无法交互）") +
                          "，dot=" + dot.ToString("F2"));
        }

        int noCollider = 0, noImage = 0;
        foreach (var b in btns)
        {
            if (b.GetComponent<Collider>() == null) noCollider++;
            if (b.GetComponent<Image>() == null) noImage++;
        }
        sb.AppendLine("缺碰撞体按键: " + noCollider + "，缺 Image 按键: " + noImage);

        var es = UnityEngine.Object.FindObjectOfType<EventSystem>(true);
        sb.AppendLine("EventSystem: " + (es != null ? "OK" : "缺失"));
        if (es != null)
        {
            var xrModule = es.GetComponent<XRUIInputModule>();
            sb.AppendLine("XRUIInputModule: " + (xrModule != null ? (xrModule.enabled ? "OK" : "被禁用") : "缺失"));
            var standalone = es.GetComponent<StandaloneInputModule>();
            sb.AppendLine("StandaloneInputModule: " + (standalone == null ? "无" : (standalone.enabled ? "仍启用（冲突）" : "已禁用")));
        }

        int wrongLayer = 0;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.gameObject.layer != 5) wrongLayer++;
        sb.AppendLine("非 UI 层对象: " + wrongLayer + "（期望 0）");

        sb.AppendLine("===== 自检结束 =====");
        return sb.ToString();
    }
}
