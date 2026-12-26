using UnityEngine;
using UnityEngine.UI;

/// <summary>地图标注以原场景的 X、Z 为准。只在翻开手记时刷新拾取物。</summary>
public sealed class KeeperJournal : MonoBehaviour
{
    [SerializeField] RectTransform plan, compass;
    [SerializeField] Transform head;
    [SerializeField] Transform[] items;
    [SerializeField] RectTransform[] markers;
    [SerializeField] Text seals, clue, note, keys, close;
    [SerializeField] CastleRig rig;
    [SerializeField] PaintingDoorUnlock gallery;
    [SerializeField] FinalDoorUnlock gate;
    [SerializeField] PlayerAttributes player;

    // 2048 × 1024 的地图上，原点为左下方起算的 (1120, 384)，一米对应 37 像素。
    Vector2 Position(Vector3 point)
    {
        var size = plan.rect.size;
        return new Vector2((96 + 37 * point.x) * size.x / 2048f, (37 * point.z - 128) * size.y / 1024f);
    }

    public void Show(bool inChamber, string latest)
    {
        gameObject.SetActive(true);
        for (int i = 0; i < items.Length; i++)
        {
            bool visible = items[i] && items[i].gameObject.activeInHierarchy;
            markers[i].gameObject.SetActive(visible);
            if (visible) markers[i].anchoredPosition = Position(items[i].position);
        }
        string code = gate.IsCodeEntered ? "已核对" : "待核对";
        seals.text = $"双画  {gallery.SeatedCount} / 2     金币  {player.coin / 100} / 5     口令{code}";
        clue.text = gate.IsUnlocked ? "钟楼的门环亮了。\n穿过终门，替我敲响第十三声。" :
            !gallery.IsUnlocked ? "沿西廊抵达双画廊。\n把初阳和暮月挂回同纹的空框。\n两幅都挂好，再拉开门环。" :
            !inChamber && !gate.IsCodeEntered ? "双画已归位，打开画廊的门。\n密室的长桌藏着终门口令。" :
            !gate.IsCodeEntered ? "从近到远数烛枝、椅脚、球的支脚。\n每件取一位，悬空也算一位。\n到北面终门右侧的锁盘输入。" :
            "口令已核对。收齐五枚刻时金币，\n在北面终门拉开门环。";
        note.text = latest;
        close.text = rig.Desktop || rig.Simulated ? "TAB    收起手记" : "左手主键    收起手记";
        keys.text = rig.Desktop ? "WASD  移动      Shift  快走      鼠标  环视      E / 左键  交互      Q / 右键  放回画作      退格  清空口令" :
            rig.Simulated ? "U  身体    WASD  移动    T / Y  选手    G  握持    左键  扳机    R  切换平移与旋转    滚轮  远近" :
            "左摇杆  移动       右摇杆  转向       握把  抓画或拉门环       松开  挂画       扳机  输入数字";
        UpdateCompass();
    }

    void LateUpdate() => UpdateCompass();

    void UpdateCompass()
    {
        compass.anchoredPosition = Position(head.position);
        compass.localRotation = Quaternion.Euler(0, 0, -head.eulerAngles.y);
    }
}
