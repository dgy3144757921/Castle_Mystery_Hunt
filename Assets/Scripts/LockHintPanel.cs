using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 密码锁指引面板：挂在场景的 LockHintPanel (XR UI) 上。
/// 根据密码锁的锁定状态，提示玩家在密码锁处的操作与解锁后的下一步。
/// 面板只做展示，不拦截射线。
/// </summary>
public class LockHintPanel : MonoBehaviour
{
    [Header("界面引用")]
    [SerializeField] Text titleText;
    [SerializeField] Text bodyText;

    [Header("进度来源（留空时运行时自动查找）")]
    [SerializeField] CombinationLock combinationLock;
    [SerializeField] GameEnding gameEnding;

    [Header("标题颜色")]
    [SerializeField] Color normalTitleColor = new Color(0.93f, 0.76f, 0.42f, 1f);
    [SerializeField] Color doneTitleColor = new Color(0.5f, 0.86f, 0.55f, 1f);

    const float RefreshInterval = 0.2f;

    int lastLocked = -1;
    int lastCodeLength = -1;
    int lastMinCoin = -1;
    float nextRefreshTime;

    void Start()
    {
        if (combinationLock == null) combinationLock = FindObjectOfType<CombinationLock>();
        if (gameEnding == null) gameEnding = FindObjectOfType<GameEnding>();
        Refresh(true);
    }

    void Update()
    {
        if (Time.time < nextRefreshTime) return;
        nextRefreshTime = Time.time + RefreshInterval;
        Refresh(false);
    }

    void Refresh(bool force)
    {
        bool locked = combinationLock == null || combinationLock.IsLocked;
        int codeLength = combinationLock != null ? combinationLock.CodeLength : 3;
        int minCoin = gameEnding != null ? gameEnding.exitMinCoin : 500;

        int lockedFlag = locked ? 1 : 0;
        if (!force && lockedFlag == lastLocked && codeLength == lastCodeLength && minCoin == lastMinCoin) return;
        lastLocked = lockedFlag;
        lastCodeLength = codeLength;
        lastMinCoin = minCoin;

        string title;
        string body;
        Color titleColor = normalTitleColor;

        if (locked)
        {
            title = "任务4：密码锁";
            body =
                "在按键区依次输入 " + codeLength + " 位密码\n" +
                "\n" +
                "① 左手柄指向数字键，扣动扳机按下\n" +
                "② 输入正确后，密码锁会显示 Unlocked\n" +
                "③ 密码线索藏在密道墙上的提示面板\n" +
                "\n" +
                "当前状态：已锁定";
        }
        else
        {
            title = "密码锁已解开";
            titleColor = doneTitleColor;
            body =
                "出口大门已经打开\n" +
                "\n" +
                "① 确认金币数量达到 " + minCoin + "\n" +
                "② 穿过大门，到达终点达成胜利\n" +
                "\n" +
                "当前状态：已解锁";
        }

        if (titleText != null)
        {
            titleText.text = title;
            titleText.color = titleColor;
        }
        if (bodyText != null) bodyText.text = body;

        Debug.Log(string.Format("[LockHintPanel] 锁定={0}，密码位数={1}，金币目标={2}", locked, codeLength, minCoin), this);
    }
}
