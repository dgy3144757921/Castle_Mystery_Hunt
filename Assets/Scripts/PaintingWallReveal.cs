using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// 挂画机关：两幅画【同时】挂到各自 Socket 上时，两面墙一起渐隐，
/// 3 秒渐隐结束后关闭墙上（含子物体）所有 Collider，露出通道。
///
/// 设计要点：
///   - 每个绑定项 = 一个 Socket + 一幅正确的画 + 一面墙。画可以留空（任意画挂入都算）。
///   - 墙是 Level.prefab 实例的内部子物体，场景里没有独立 fileID，
///     所以优先用 Inspector 里绑定的 wall 引用；为空时按 wallName 在场景中查找。
///   - 触发条件是"所有绑定项都挂着正确的画"，而不是任意一幅画单独触发。
///   - 事件由 XRSocketInteractor.selectEntered / selectExited 驱动；启动时也会检查已挂好的画。
///   - 渐隐兼容 URP/Lit 与标准材质：实例化材质后切到 Transparent 再降 alpha。
///   - 机关默认单向触发（取下画不恢复），可用 restoreOnRemove 打开反向逻辑。
///
/// 挂载位置：场景中任意常驻 GameObject（搭建脚本会创建 "Painting Wall Reveal"）。
/// </summary>
public class PaintingWallReveal : MonoBehaviour
{
    [Serializable]
    public class Binding
    {
        [Header("机关插孔")]
        [Tooltip("墙上的 XRSocketInteractor。画挂进来时触发。")]
        public XRSocketInteractor socket;

        [Tooltip("插孔对象名兜底：socket 引用为空时按名字查找。")]
        public string socketName = string.Empty;

        [Header("正确的画")]
        [Tooltip("需要挂到该插孔上的画（XRGrabInteractable）。留空 = 任意物体挂入都算。")]
        public XRGrabInteractable painting;

        [Tooltip("画对象名兜底：painting 引用为空时按名字匹配。")]
        public string paintingName = string.Empty;

        [Header("要渐隐的墙")]
        [Tooltip("墙对象。Level.prefab 内部子物体可留空，用下面的 wallName 查找。")]
        public GameObject wall;

        [Tooltip("墙对象名兜底：wall 引用为空时按名字查找。")]
        public string wallName = string.Empty;

        [NonSerialized] public bool seated;
    }

    [Header("机关绑定（全部画都挂上才触发）")]
    [SerializeField] Binding[] bindings = new Binding[0];

    [Header("渐隐参数")]
    [Tooltip("所有画都挂上后，两面墙一起渐隐的时长（秒）。")]
    [SerializeField] float fadeSeconds = 3f;

    [Tooltip("渐隐结束后同时关闭墙上的 Renderer（alpha 已为 0，可选）。")]
    [SerializeField] bool disableRendererAfterFade;

    [Tooltip("把任意一幅画取下时恢复墙（碰撞体重新启用）。默认关闭：机关不可逆。")]
    [SerializeField] bool restoreOnRemove;

    [Header("事件（可接门/音效等）")]
    public UnityEvent onRevealed = new UnityEvent();

    // 事件回调与所属 Socket 一起保存，保证 OnDestroy 时精确解绑（与绑定数组索引无关）
    class HandlerPair
    {
        public XRSocketInteractor socket;
        public UnityAction<SelectEnterEventArgs> onEnter;
        public UnityAction<SelectExitEventArgs> onExit;
    }
    readonly List<HandlerPair> handlers = new List<HandlerPair>();

    Coroutine fadeRoutine;
    bool revealed;

    void Awake()
    {
        if (bindings == null) bindings = new Binding[0];

        for (int i = 0; i < bindings.Length; i++)
        {
            Binding b = bindings[i];
            if (b == null) continue;

            // 引用兜底：场景里没连线的情况下按名字补齐
            if (b.socket == null && !string.IsNullOrEmpty(b.socketName))
            {
                GameObject go = FindByNameInScene(b.socketName);
                if (go != null) b.socket = go.GetComponent<XRSocketInteractor>();
            }
            if (b.wall == null && !string.IsNullOrEmpty(b.wallName))
                b.wall = FindByNameInScene(b.wallName);
            if (b.painting == null && !string.IsNullOrEmpty(b.paintingName))
            {
                GameObject go = FindByNameInScene(b.paintingName);
                if (go != null) b.painting = go.GetComponent<XRGrabInteractable>();
            }

            b.seated = false;
            if (b.socket == null) continue;

            // 用闭包捕获索引，事件触发时知道是哪个绑定
            int index = i;
            HandlerPair pair = new HandlerPair { socket = b.socket };
            pair.onEnter = delegate (SelectEnterEventArgs args)
            {
                if (IsCorrectPainting(bindings[index], args.interactableObject))
                {
                    bindings[index].seated = true;
                    Evaluate();
                }
            };
            pair.onExit = delegate (SelectExitEventArgs args)
            {
                if (IsCorrectPainting(bindings[index], args.interactableObject))
                {
                    bindings[index].seated = false;
                    Evaluate();
                }
            };

            b.socket.selectEntered.AddListener(pair.onEnter);
            b.socket.selectExited.AddListener(pair.onExit);
            handlers.Add(pair);
        }
    }

    void Start()
    {
        // 场景里可能已经把画挂好了：启动时补一次检测
        for (int i = 0; i < bindings.Length; i++)
        {
            Binding b = bindings[i];
            if (b == null || b.socket == null) continue;

            b.seated = false;
            if (!b.socket.hasSelection) continue;

            IXRSelectInteractable selected = b.socket.interactablesSelected.Count > 0
                ? b.socket.interactablesSelected[0]
                : null;
            b.seated = IsCorrectPainting(b, selected);
        }

        Evaluate();

        int wired = 0;
        for (int i = 0; i < bindings.Length; i++)
        {
            Binding b = bindings[i];
            if (b != null && b.socket != null && (b.painting != null || !string.IsNullOrEmpty(b.paintingName)))
                wired++;
        }
        Debug.Log(string.Format("[PaintingWallReveal] 就绪：机关 {0}/{1} 已接线，{2} 幅画齐挂后渐隐 {3:F2}s",
            wired, bindings.Length, bindings.Length, fadeSeconds), this);
    }

    void OnDestroy()
    {
        for (int i = 0; i < handlers.Count; i++)
        {
            HandlerPair pair = handlers[i];
            if (pair.socket == null) continue;
            pair.socket.selectEntered.RemoveListener(pair.onEnter);
            pair.socket.selectExited.RemoveListener(pair.onExit);
        }
        handlers.Clear();
    }

    /// <summary>进入插孔的是不是这幅机关要求的画。</summary>
    bool IsCorrectPainting(Binding b, IXRSelectInteractable interactable)
    {
        if (b == null || interactable == null) return false;
        Transform t = interactable.transform;
        if (t == null) return false;

        if (b.painting != null) return t == b.painting.transform || t.gameObject == b.painting.gameObject;

        // 未绑定画时按名字判断（避免任意物体触发）
        if (!string.IsNullOrEmpty(b.paintingName))
            return t.gameObject.name == b.paintingName;

        return true; // 两者都为空：任意物体挂入都算
    }

    /// <summary>重新判定机关条件：所有绑定项都挂着正确的画才触发。</summary>
    void Evaluate()
    {
        bool allSeated = bindings != null && bindings.Length > 0;
        for (int i = 0; i < bindings.Length; i++)
        {
            Binding b = bindings[i];
            if (b == null || !b.seated)
            {
                allSeated = false;
                break;
            }
        }

        if (allSeated && !revealed) RevealAll();
        else if (!allSeated && revealed && restoreOnRemove) RestoreAll();
    }

    /// <summary>所有画齐挂：两面墙一起渐隐，结束后关碰撞。</summary>
    public void RevealAll()
    {
        if (revealed) return;

        List<GameObject> walls = CollectWalls();
        if (walls.Count == 0)
        {
            Debug.LogWarning("[PaintingWallReveal] 找不到任何墙，机关未触发", this);
            return;
        }

        revealed = true;
        fadeRoutine = StartCoroutine(FadeAllAndDisable(walls));

        string names = string.Empty;
        for (int i = 0; i < walls.Count; i++)
            names += (i > 0 ? ", " : string.Empty) + walls[i].name;
        Debug.Log(string.Format("[PaintingWallReveal] {0} 幅画齐挂：{1} 渐隐中（{2:F2}s）",
            bindings.Length, names, fadeSeconds), this);
        onRevealed?.Invoke();
    }

    /// <summary>恢复机关（仅在 restoreOnRemove 打开时由退出事件调用）。</summary>
    public void RestoreAll()
    {
        if (!revealed) return;

        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }

        List<GameObject> walls = CollectWalls();
        for (int i = 0; i < walls.Count; i++)
        {
            SetWallAlpha(walls[i], 1f);
            SetColliders(walls[i], true);
            if (disableRendererAfterFade) SetRenderers(walls[i], true);
        }
        revealed = false;
        Debug.Log("[PaintingWallReveal] 有画被取下，墙已恢复", this);
    }

    /// <summary>收集所有绑定项对应的墙（去重），兼容只填了 wallName 的情况。</summary>
    List<GameObject> CollectWalls()
    {
        List<GameObject> walls = new List<GameObject>();
        if (bindings == null) return walls;

        for (int i = 0; i < bindings.Length; i++)
        {
            Binding b = bindings[i];
            if (b == null) continue;

            GameObject wall = b.wall != null ? b.wall : FindByNameInScene(b.wallName);
            if (wall == null)
            {
                Debug.LogWarning(string.Format("[PaintingWallReveal] 机关 {0} 找不到墙：{1}",
                    i, b.wallName), this);
                continue;
            }
            b.wall = wall;
            if (!walls.Contains(wall)) walls.Add(wall);
        }
        return walls;
    }

    IEnumerator FadeAllAndDisable(List<GameObject> walls)
    {
        if (walls == null || walls.Count == 0) yield break;

        // 先把墙切到透明渲染（只改运行时实例，不影响 prefab 资产）
        for (int i = 0; i < walls.Count; i++)
        {
            Renderer[] renderers = walls[i].GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Material[] mats = renderers[r].materials;
                for (int m = 0; m < mats.Length; m++)
                    if (mats[m] != null) PrepareTransparent(mats[m]);
                renderers[r].materials = mats;
            }
        }

        float duration = Mathf.Max(0.01f, fadeSeconds);
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float alpha = 1f - Mathf.Clamp01(t / duration);
            for (int i = 0; i < walls.Count; i++) SetWallAlpha(walls[i], alpha);
            yield return null;
        }
        for (int i = 0; i < walls.Count; i++) SetWallAlpha(walls[i], 0f);

        // 渐隐完成后再去掉碰撞，避免玩家提前穿墙
        for (int i = 0; i < walls.Count; i++)
        {
            if (disableRendererAfterFade) SetRenderers(walls[i], false);
            SetColliders(walls[i], false);
        }
        Debug.Log(string.Format("[PaintingWallReveal] 渐隐完成（{0:F2}s），{1} 面墙碰撞体已关闭",
            duration, walls.Count), this);
        fadeRoutine = null;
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

    static void SetWallAlpha(GameObject wall, float alpha)
    {
        Renderer[] renderers = wall.GetComponentsInChildren<Renderer>(true);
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

    static void SetColliders(GameObject wall, bool enabled)
    {
        Collider[] colliders = wall.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = enabled;
    }

    static void SetRenderers(GameObject wall, bool enabled)
    {
        Renderer[] renderers = wall.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = enabled;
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

    // 供 Editor 搭建脚本在保存前注入绑定
    public void Configure(Binding[] newBindings, float duration, bool disableRenderer, bool restore)
    {
        bindings = newBindings ?? new Binding[0];
        fadeSeconds = Mathf.Max(0.01f, duration);
        disableRendererAfterFade = disableRenderer;
        restoreOnRemove = restore;
    }

    public Binding[] GetBindings() { return bindings; }
    public float FadeSeconds { get { return fadeSeconds; } }

    /// <summary>机关是否已经触发（两面墙开始渐隐后为 true）。</summary>
    public bool Revealed { get { return revealed; } }
}
