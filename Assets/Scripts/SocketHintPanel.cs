using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Socket 机关指引面板：挂在场景的 SocketHintPanel (XR UI) 上。
/// 根据两幅画的挂入进度与密道开启状态，实时提示玩家在插孔机关处的操作。
/// 面板只做展示，不拦截射线。
/// </summary>
public class SocketHintPanel : MonoBehaviour
{
    [Header("界面引用")]
    [SerializeField] Text titleText;
    [SerializeField] Text bodyText;

    [Header("进度来源（留空时运行时自动查找）")]
    [SerializeField] PaintingWallReveal paintingReveal;

    [Header("标题颜色")]
    [SerializeField] Color normalTitleColor = new Color(0.93f, 0.76f, 0.42f, 1f);
    [SerializeField] Color doneTitleColor = new Color(0.5f, 0.86f, 0.55f, 1f);

    const float RefreshInterval = 0.2f;

    int lastStage = -1;
    int lastSeated = -1;
    int lastTotal = -1;
    float nextRefreshTime;

    void Start()
    {
        if (paintingReveal == null) paintingReveal = FindObjectOfType<PaintingWallReveal>();
        Refresh(true);
    }

    void Update()
    {
        if (Time.time < nextRefreshTime) return;
        nextRefreshTime = Time.time + RefreshInterval;
        Refresh(false);
    }

    /// <summary>统计插孔机关已完成的数量与总数。</summary>
    void CountSockets(out int seated, out int total)
    {
        seated = 0;
        total = 0;
        if (paintingReveal == null) return;

        PaintingWallReveal.Binding[] bindings = paintingReveal.GetBindings();
        if (bindings == null) return;

        for (int i = 0; i < bindings.Length; i++)
        {
            if (bindings[i] == null) continue;
            total++;
            if (bindings[i].seated) seated++;
        }
    }

    void Refresh(bool force)
    {
        int seated, total;
        CountSockets(out seated, out total);

        bool revealed = paintingReveal != null && paintingReveal.Revealed;

        int stage;
        if (revealed || (total > 0 && seated >= total)) stage = 2;
        else if (seated > 0) stage = 1;
        else stage = 0;

        if (!force && stage == lastStage && seated == lastSeated && total == lastTotal) return;
        lastStage = stage;
        lastSeated = seated;
        lastTotal = total;

        string title;
        string body;
        Color titleColor = normalTitleColor;

        switch (stage)
        {
            case 0:
                title = "任务2：Socket 插孔机关";
                body =
                    "把两幅画分别挂进墙上的两个 Socket 插孔\n" +
                    "\n" +
                    "① 左手对准画，按住 G 抓取\n" +
                    "② 把画移到 Socket 插孔处，松开 G 挂上\n" +
                    "③ 两幅画都挂好后，密道就会打开\n" +
                    "\n" +
                    "插孔进度：" + seated + " / " + total;
                break;

            case 1:
                title = "任务2：Socket 插孔机关";
                body =
                    "已挂入 " + seated + " / " + total + " 幅画，还差最后一幅\n" +
                    "\n" +
                    "① 找到剩下的那幅画，按住 G 抓起\n" +
                    "② 将它放进还空着的 Socket 插孔\n" +
                    "③ 两幅画都挂好后，密道就会打开\n" +
                    "\n" +
                    "插孔进度：" + seated + " / " + total;
                break;

            default:
                title = "机关已解开";
                titleColor = doneTitleColor;
                body =
                    "两幅画都已归位，密道已经打开\n" +
                    "\n" +
                    "进入墙后的密室，寻找密码线索\n" +
                    "然后前往终点的密码锁";
                break;
        }

        if (titleText != null)
        {
            titleText.text = title;
            titleText.color = titleColor;
        }
        if (bodyText != null) bodyText.text = body;

        Debug.Log(string.Format("[SocketHintPanel] 阶段 {0}，插孔 {1}/{2}", stage, seated, total), this);
    }
}
