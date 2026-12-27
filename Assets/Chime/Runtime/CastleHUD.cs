using UnityEngine;
using UnityEngine.UI;

/// <summary>把玩家、门和密码锁的状态呈现给玩家。界面不会修改机关的判定。</summary>
public sealed class CastleHUD : MonoBehaviour
{
    [Header("场景")]
    [SerializeField] PlayerAttributes player;
    [SerializeField] CastleRig rig;
    [SerializeField] DesktopActions actions;
    [SerializeField] Transform head;
    [SerializeField] FoyerNotice notice;
    [SerializeField] PaintingDoorUnlock gallery;
    [SerializeField] FinalDoorUnlock gate;
    [SerializeField] CombinationLock lockPanel;
    [SerializeField] GameEnding ending;
    [Header("探索")]
    [SerializeField] GameObject status;
    [SerializeField] Text health, coins, chapter, objective, prompt, message, mapHint;
    [SerializeField] RectTransform healthBar, alertBar;
    [SerializeField] RawImage damage, reticle, endingShade;
    [SerializeField] Texture normal, active;
    [SerializeField] CanvasGroup toast, finale, failure;
    [SerializeField] RectTransform caughtArt;
    [SerializeField] Text outcome, afterword, replay;
    [SerializeField] KeeperJournal journal;
    [SerializeField] Material stereoOverlay;
    [Header("音效")]
    [SerializeField] AudioSource feedback;
    [SerializeField] AudioClip coinSound, buttonSound;

    const string KeypadHint = "射线对准数字，按下扳机";
    string lastAction, actionHint;
    bool visited;
    float toastUntil, hurtUntil, endTime;
    bool VR => !rig.Desktop && !rig.Simulated;

    void Start()
    {
        if (VR) ConfigureVisor();
        reticle.enabled = rig.Desktop;
        if (VR) mapHint.text = "左主键   手记";
        player.HealthChanged += OnHealth;
        player.CoinChanged += OnCoin;
        lockPanel.DigitEntered += Click;
        lockPanel.onWrongCode.AddListener(WrongCode);
        ending.OnFinished += End;
        journal.gameObject.SetActive(false);
        finale.gameObject.SetActive(false);
        failure.gameObject.SetActive(false);
        toast.alpha = 0;
        OnHealth(0);
        OnCoin(0);
    }

    void OnDestroy()
    {
        if (player)
        {
            player.HealthChanged -= OnHealth;
            player.CoinChanged -= OnCoin;
        }
        if (lockPanel)
        {
            lockPanel.DigitEntered -= Click;
            lockPanel.onWrongCode.RemoveListener(WrongCode);
        }
        if (ending) ending.OnFinished -= End;
    }

    void ConfigureVisor()
    {
        var canvas = GetComponent<Canvas>();
        GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = head.GetComponent<Camera>();
        // 给开场铭牌和锁盘留出视野中央，操作提示放在下方。
        ((RectTransform)transform).sizeDelta = new Vector2(1840, 1520);
        prompt.transform.parent.localScale = Vector3.one * 1.18f;
        // 扩大遮罩覆盖双眼视野，保持失败插画在视野中央的原有尺寸。
        const float coverScale = 2.55f;
        damage.rectTransform.localScale = Vector3.one * coverScale;
        failure.transform.localScale = Vector3.one * coverScale;
        caughtArt.localScale = Vector3.one / coverScale;
        var padding = new Vector2(1920, 1820);
        ((RectTransform)journal.transform).sizeDelta = padding;
        ((RectTransform)finale.transform).sizeDelta = padding;
        finale.transform.localScale = Vector3.one * 1.28f;
        // 在标题下方加深遮罩。即使转头面向光源也能读清字幕。
        endingShade.uvRect = new Rect(0, -1.62f, 1f, 4.2f);
        PlaceVisor(false);
        foreach (var item in GetComponentsInChildren<Graphic>(true)) item.material = stereoOverlay;
    }

    // 行走时状态栏跟随头部。翻开手记后让书页停在原处，可以转头或靠近阅读。
    void PlaceVisor(bool reading)
    {
        transform.SetParent(head, false);
        transform.SetLocalPositionAndRotation(Vector3.forward * 1.65f, Quaternion.identity);
        transform.localScale = Vector3.one * (reading ? .00168f : .00132f);
        if (reading) transform.SetParent(rig.transform, true);
    }

    void LateUpdate()
    {
        if (ending.Finished)
        {
            float elapsed = Time.time - endTime;
            if (ending.Won) finale.alpha = Mathf.Clamp01((elapsed - 1.2f) * 1.1f);
            else failure.alpha = Mathf.Clamp01(elapsed);
            return;
        }
        if (rig.JournalOpen != journal.gameObject.activeSelf)
        {
            if (VR) PlaceVisor(rig.JournalOpen);
            if (rig.JournalOpen) journal.Show(visited);
            else journal.gameObject.SetActive(false);
        }
        bool explore = !rig.JournalOpen && !notice.Reading;
        if (status.activeSelf != explore) status.SetActive(explore);
        if (rig.JournalOpen)
        {
            prompt.transform.parent.gameObject.SetActive(false);
            return;
        }
        if (!visited && head.position.x < -19.6f) visited = true;
        bool atGate = head.position.z > 9 && Mathf.Abs(head.position.x) < 2.4f;
        ShowTask(atGate);
        ShowPrompt(GetPrompt(explore, atGate));
        float alert = player.Alert;
        var alarm = alertBar.parent.gameObject;
        if (alarm.activeSelf != (alert > 0)) alarm.SetActive(alert > 0);
        if (alert > 0) alertBar.sizeDelta = new Vector2(290 * alert, 6);
        toast.alpha = Mathf.Clamp01((toastUntil - Time.time) * 2.4f);
        damage.enabled = Time.time < hurtUntil;
        if (damage.enabled) damage.color = new Color(.84f, .04f, .09f, (hurtUntil - Time.time) * .61f);
    }

    void ShowTask(bool atGate)
    {
        const string pictures = "I     /     晨 昏 归 位";
        const string minute = "II     /     借 来 的 一 分 钟";
        const string bell = "III     /     最 后 一 响";

        // 头显能独立转头和瞄准。靠近锁盘时用右上角提示，让出最下排的数字。
        if (VR && atGate && !gate.IsCodeEntered) SetTask("终 门 口 令", KeypadHint);
        else if (gate.IsUnlocked) SetTask(bell, "拉开终门，走向晨光");
        else if (!gallery.IsUnlocked) SetTask(pictures, "前往西廊，挂回日月双画");
        else if (!visited && !gate.IsCodeEntered) SetTask(minute, "拉开门环，查看密室长桌");
        else if (player.coin < gate.RequiredCoin) SetTask(minute, "循手记地图，集齐五枚金币");
        else SetTask(bell, "到北面终门，输入三位口令");
    }

    void SetTask(string title, string goal)
    {
        if (objective.text == goal) return;
        chapter.text = title;
        objective.text = goal;
    }

    string GetPrompt(bool explore, bool atGate)
    {
        if (rig.Desktop && !rig.CanLook && !Application.isBatchMode) return "点击画面继续探索";
        if (rig.SimulatorIdle) return "按 U 恢复身体控制";
        if (!explore)
        {
            if (rig.Desktop) return "WASD   迈步启程     ·     鼠标   环视     ·     TAB   手记";
            if (rig.Simulated) return "U   切换身体     ·     WASD   移动     ·     TAB   手记";
            return "左摇杆   移动     ·     右摇杆   转向     ·     左手主键   手记";
        }
        if (rig.Desktop)
        {
            reticle.texture = actions.InReach ? active : normal;
            if (actions.InReach) return ActionHint();
            if (actions.Prompt.Length > 0) return actions.Prompt;
        }
        if (head.position.x < -15f && head.position.x > -19.5f)
        {
            if (!gallery.IsUnlocked)
                return rig.Desktop ? "对准画作按 E，再对准同纹空框按 E" : "握住画作，移至同纹空框后松开";
            if (gallery.GetDoorAngle(0) < 24 && gallery.GetDoorAngle(1) < 24) return "拉开黄铜门环，进入密室";
        }
        if (!atGate) return "";
        if (gate.IsUnlocked) return "门环已解封，穿过终门";
        if (gate.IsCodeEntered) return "口令已确认，查看手记中的进度";
        if (VR) return "";
        return rig.Desktop ? "面向锁盘，点击数字或使用数字键" : KeypadHint;
    }

    void ShowPrompt(string text)
    {
        var band = prompt.transform.parent.gameObject;
        if (band.activeSelf != (text.Length > 0)) band.SetActive(text.Length > 0);
        if (prompt.text != text) prompt.text = text;
    }

    string ActionHint()
    {
        if (actions.Prompt != lastAction)
        {
            lastAction = actions.Prompt;
            actionHint = "E    /    左键      " + lastAction;
        }
        return actionHint;
    }

    void OnHealth(float delta)
    {
        health.text = "生命   " + Mathf.CeilToInt(player.hp);
        healthBar.sizeDelta = new Vector2(152 * player.hp / player.maxHp, 9);
        if (delta < 0)
        {
            hurtUntil = Time.time + .72f;
            Say("守卫发现了你，离开视线或躲到墙后", 1.8f);
        }
        if (delta > 0)
        {
            feedback.PlayOneShot(coinSound, .36f);
            Say("拾取疗愈徽章     生命  +" + Mathf.RoundToInt(delta), 1.8f);
        }
    }

    void OnCoin(int delta)
    {
        coins.text = player.coin / 100 + " / 5";
        if (delta <= 0) return;
        feedback.PlayOneShot(coinSound, .5f);
        Say(journal.Latest, 3.35f);
    }

    void Click(int digit) => feedback.PlayOneShot(buttonSound, .38f);
    void WrongCode()
    {
        // 头显直接读取锁盘上的错码反馈，避免文字挡住下一次输入。
        if (!VR) Say("口令有误。按长桌上三个编号的顺序再试一次。", 2.8f);
    }

    void Say(string line, float duration)
    {
        if (ending.Finished) return;
        message.text = line;
        toastUntil = Time.time + duration;
    }

    void End(bool won)
    {
        status.SetActive(false);
        journal.gameObject.SetActive(false);
        prompt.transform.parent.gameObject.SetActive(false);
        damage.enabled = false;
        toast.alpha = 0;
        endTime = Time.time;
        if (!won)
        {
            failure.alpha = 0;
            failure.gameObject.SetActive(true);
            return;
        }
        outcome.text = "第 十 三 响";
        afterword.text = "钟声越过长桥。守卫放下了灯，师父终于看见了清晨。";
        replay.text = VR ? "右手主键    再次启程" : "R    再次启程        /        ESC    离开古堡";
        finale.alpha = 0;
        finale.gameObject.SetActive(true);
    }
}
