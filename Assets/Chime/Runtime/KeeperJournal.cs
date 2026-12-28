using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

/// <summary>地图标注以原场景的 X、Z 为准。只在翻开手记时刷新拾取物。</summary>
public sealed class KeeperJournal : MonoBehaviour
{
    [SerializeField] RectTransform plan, compass;
    [SerializeField] Transform head;
    [SerializeField] Transform[] items;
    [SerializeField] RectTransform[] markers;
    [SerializeField] Text seals, clue, note, keys, close;
    [SerializeField] GameObject map, memories;
    [SerializeField] Text pageHint, caption;
    [SerializeField] Text[] entries;
    [SerializeField] CastleRig rig;
    [SerializeField] PaintingDoorUnlock gallery;
    [SerializeField] FinalDoorUnlock gate;
    [SerializeField] PlayerAttributes player;
    bool rightWasDown, recallArmed;
    float recallTime;
    string controls;

    static readonly string[] Lines = {
        "那晚，师父在钟楼顶上等我。\n而我又迟了一步。",
        "“第十二声一响，城门就会合拢。”",
        "“火逼到桥头时，桥上还有人。”",
        "“我拔掉擒纵轮，借走了最后一分钟。”",
        "“那群守卫一直在替我守着城门。”",
        "“学徒，最后跑过桥的那个人，是你。”"
    };

    int Collected => Mathf.Clamp(player.coin / 100, 0, Lines.Length - 1);
    public string Latest => Lines[Collected];

    // 2048 × 1024 的地图上，原点为左下方起算的 (1120, 384)，一米对应 37 像素。
    Vector2 Position(Vector3 point)
    {
        var size = plan.rect.size;
        return new Vector2((96 + 37 * point.x) * size.x / 2048f, (37 * point.z - 128) * size.y / 1024f);
    }

    void RefreshMarkers()
    {
        for (int i = 0; i < items.Length; i++)
        {
            bool visible = items[i] && items[i].gameObject.activeInHierarchy;
            markers[i].gameObject.SetActive(visible);
            if (visible) markers[i].anchoredPosition = Position(
                items[i].TryGetComponent<Rigidbody>(out var body) ? body.position : items[i].position);
        }
    }

    public void Show(bool inChamber)
    {
        gameObject.SetActive(true);
        RefreshMarkers();
        string code = gate.IsCodeEntered ? "已核对" : "待核对";
        seals.text = $"双画  {gallery.SeatedCount} / 2     金币  {player.coin / 100} / 5     口令{code}";
        clue.text = NextClue(inChamber);
        note.text = Latest;
        rightWasDown = CastleRig.PrimaryButton(XRNode.RightHand);
        recallArmed = false;
        recallTime = 0;
        keys.text = controls;
        ShowMemories(false);
        UpdateCompass();
    }

    // 只在第一次展开时设置操作说明。玩家的输入模式在同一局中不会改变。
    void Awake()
    {
        close.text = rig.Desktop || rig.Simulated ? "TAB    收起手记" : "左手主键    收起手记";
        if (rig.Desktop)
            keys.text = "WASD  移动      Shift  快走      鼠标  环视      E / 左键  交互      Q / 右键  放回画作      退格  清空口令";
        else if (rig.Simulated)
            keys.text = "U  身体    WASD  移动    T  左手    Y  右手    G  握持    左键  扳机    R  切换平移与旋转    滚轮  远近";
        else
            keys.text = "左摇杆  移动       右摇杆  转向       握把  抓画或拉门环       松开  挂画       扳机  输入数字";
        controls = keys.text + (rig.Desktop || rig.Simulated ? "    长按 Home 找回画作" : "    长按右手扳机找回画作");
    }

    string NextClue(bool inChamber)
    {
        if (gate.IsUnlocked) return "钟楼的门环亮了。\n穿过终门，替我敲响第十三声。";
        if (!gallery.IsUnlocked) return "沿西廊抵达双画廊。\n把初阳和暮月挂回同纹的空框。\n两幅都挂好，再拉开门环。";
        if (gate.IsCodeEntered) return "口令已核对。收齐五枚刻时金币，\n在北面终门拉开门环。";
        if (!inChamber) return "双画已归位，打开画廊的门。\n密室的长桌藏着终门口令。";
        return "从近到远数烛枝、椅脚、球的支脚。\n每件取一位，悬空也算一位。\n到北面终门右侧的锁盘输入。";
    }

    void Update()
    {
        bool right = CastleRig.PrimaryButton(XRNode.RightHand);
        if ((right && !rightWasDown) || Input.GetKeyDown(KeyCode.F))
            ShowMemories(!memories.activeSelf);
        rightWasDown = right;
        bool pressed = rig.Desktop || rig.Simulated
            ? Input.GetKey(KeyCode.Home)
            : InputDevices.GetDeviceAtXRNode(XRNode.RightHand).TryGetFeatureValue(CommonUsages.triggerButton, out bool down) && down;
        UpdateRecall(pressed, Time.unscaledDeltaTime);
    }

    void UpdateRecall(bool pressed, float elapsed)
    {
        if (!pressed || !map.activeSelf)
        {
            recallArmed = map.activeSelf;
            recallTime = 0;
            keys.text = controls;
            return;
        }
        if (!recallArmed) return;
        recallTime += elapsed;
        if (recallTime < 1f) return;
        recallArmed = false;
        int count = gallery.RecallLoosePaintings();
        if (count > 0) RefreshMarkers();
        keys.text = count > 0 ? $"已找回 {count} 幅画" : "无需找回画作";
    }

    // 避开危险后也能慢慢读完所有已拾取的回忆。未解锁的行不透露结局。
    void ShowMemories(bool open)
    {
        memories.SetActive(open);
        map.SetActive(!open);
        string key = rig.Desktop || rig.Simulated ? "F" : "右手主键";
        pageHint.text = key + (open ? "    回到地图" : "    翻阅回忆");
        if (!open) return;
        int count = Collected;
        for (int i = 0; i < entries.Length; i++)
        {
            bool read = i < count;
            entries[i].text = read ? Lines[i + 1] : "尚未找回";
            entries[i].color = read ? new Color32(255, 235, 191, 255) : new Color32(123, 152, 170, 255);
        }
        caption.text = count < entries.Length ? "每枚刻时金币，都藏着师父的一句话。" : "原来师父停下钟摆，是为了等我。";
    }

    void LateUpdate()
    {
        if (map.activeSelf) UpdateCompass();
    }

    void UpdateCompass()
    {
        compass.anchoredPosition = Position(head.position);
        compass.localRotation = Quaternion.Euler(0, 0, -head.eulerAngles.y);
    }
}
