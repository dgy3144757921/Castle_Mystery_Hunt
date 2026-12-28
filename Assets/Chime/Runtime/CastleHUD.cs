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
    [SerializeField] Text health, coins, chapter, objective, prompt, message;
    [SerializeField] RectTransform healthBar;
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

    bool visited;
    string coinGoal, gateProgress, missingCoins;
    float collectedUntil;
    bool InChamber => head.position.x < -19.6f;
    bool InGallery => head.position.x < -15f && !InChamber;
    float toastUntil, hurtUntil, endTime;
    bool VR => !rig.Desktop && !rig.Simulated;

    void Start()
    {
        if (VR) ConfigureVisor();
        reticle.enabled = rig.Desktop;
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

    RawImage headShade;

    void ConfigureVisor()
    {
        var canvas = GetComponent<Canvas>();
        GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = head.GetComponent<Camera>();
        // 手记会停在世界坐标中，遮挡层须始终跟随双眼。
        var cover = new GameObject("Head Occlusion", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
        cover.transform.SetParent(head, false);
        cover.renderMode = RenderMode.WorldSpace;
        cover.worldCamera = canvas.worldCamera;
        cover.sortingOrder = short.MaxValue;
        float depth = Mathf.Max(.3f, cover.worldCamera.nearClipPlane + .1f);
        cover.transform.localPosition = Vector3.forward * depth;
        headShade = new GameObject("Shade", typeof(RawImage)).GetComponent<RawImage>();
        headShade.transform.SetParent(cover.transform, false);
        headShade.rectTransform.sizeDelta = Vector2.one * (depth * 10);
        headShade.material = stereoOverlay;
        headShade.raycastTarget = false;
        headShade.color = Color.clear;
        headShade.enabled = false;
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
        if (headShade && (rig.HeadBlocked || headShade.enabled))
        {
            float alpha = rig.HeadBlocked ? 1f : Mathf.MoveTowards(headShade.color.a, 0, Time.unscaledDeltaTime * 6);
            headShade.color = new Color(0, 0, 0, alpha);
            headShade.enabled = alpha > 0;
        }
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
        if (InChamber) visited = true;
        bool atGate = head.position.z > 9 && Mathf.Abs(head.position.x) < 2.4f;
        ShowTask(atGate);
        ShowPrompt(GetPrompt(explore, atGate));
        toast.alpha = Mathf.Clamp01((toastUntil - Time.time) * 2.4f);
        damage.enabled = Time.time < hurtUntil;
        if (damage.enabled) damage.color = new Color(.84f, .04f, .09f, (hurtUntil - Time.time) * .61f);
    }

    void ShowTask(bool atGate)
    {
        const string pictures = "I     /     晨 昏 归 位";
        const string minute = "II     /     借 来 的 一 分 钟";
        const string bell = "III     /     最 后 一 响";

        if (gate.IsUnlocked) SetTask(bell, "拉开终门，逃离古堡");
        else if (atGate && VR && !gate.IsCodeEntered) SetTask("终 门 密 码", gateProgress);
        else if (!gallery.IsUnlocked)
        {
            if (gallery.SeatedCount == 1)
                SetTask(pictures, gallery.IsSeated(0) ? "将《初阳》挂回日纹画框" : "将《暮月》挂回月纹画框");
            else SetTask(pictures, InGallery ? "将两幅画挂回对应画框" : "去左廊找地上的两幅画");
        }
        else if (gate.IsCodeEntered) SetTask(bell, coinGoal);
        else if (atGate) SetTask(bell, "在右侧锁盘输入三位密码");
        else if (InChamber) SetTask(minute, "查看长桌，算出三位密码");
        else if (!visited) SetTask(minute, "拉开门环，进密室找密码");
        else SetTask(bell, "去北面终门输入三位密码");
    }

    void SetTask(string title, string goal)
    {
        if (chapter.text == title && objective.text == goal) return;
        chapter.text = title;
        objective.text = goal;
    }

    string GetPrompt(bool explore, bool atGate)
    {
        if (!explore) return "";
        if (rig.Desktop)
            reticle.texture = actions.InReach ? active : normal;

        // 锁盘只验证密码。即使瞄准了数字键，也要能看出门还缺什么条件。
        if (atGate)
        {
            if (gate.IsUnlocked) return "大门已解锁，拉开门环离开古堡";
            if (gate.IsCodeEntered)
            {
                if (!gallery.IsUnlocked) return "密码正确，先回画廊挂好两幅画";
                return missingCoins;
            }
            // 头显下把进度放在任务栏，避免挡住锁盘数字。
            if (VR) return "";
            if (player.coin < gate.RequiredCoin) return gateProgress;
            return "金币已集齐，在右侧锁盘输入三位密码";
        }

        if (Time.time < collectedUntil) return "已集齐全部金币";
        if (rig.Desktop && actions.Prompt.Length > 0) return actions.Prompt;
        if (InGallery)
        {
            if (!gallery.IsUnlocked)
            {
                if (gallery.IsHeld(0)) return "将《暮月》挂到月纹画框";
                if (gallery.IsHeld(1)) return "将《初阳》挂到日纹画框";
                return gallery.SeatedCount == 0 ? "在地上寻找《初阳》和《暮月》" : "还有一幅画在地上";
            }
            if (!visited && gallery.GetDoorAngle(0) < 24 && gallery.GetDoorAngle(1) < 24)
                return "机关已解锁，拉开黄铜门环进入密室";
        }
        if (InChamber && !gate.IsCodeEntered) return "从近到远，数烛枝、椅脚和球的支脚";
        return "";
    }

    void ShowPrompt(string text)
    {
        var band = prompt.transform.parent.gameObject;
        if (band.activeSelf != (text.Length > 0)) band.SetActive(text.Length > 0);
        if (prompt.text != text) prompt.text = text;
    }

    void OnHealth(float delta)
    {
        health.text = "生命   " + Mathf.CeilToInt(player.hp);
        healthBar.sizeDelta = new Vector2(152 * player.hp / player.maxHp, 9);
        if (delta < 0) hurtUntil = Time.time + .72f;
        if (delta > 0)
        {
            feedback.PlayOneShot(coinSound, .36f);
            Say("拾取疗愈徽章     生命  +" + Mathf.RoundToInt(delta), 1.8f);
        }
    }

    void OnCoin(int delta)
    {
        int count = player.coin / 100;
        int total = gate.RequiredCoin / 100;
        coins.text = $"{count} / {total}";
        coinGoal = $"还需收集 {total - count} 枚金币";
        gateProgress = count < total ? $"开门需{total}枚金币，已有{count}枚" : "金币已齐，输入三位密码";
        missingCoins = $"密码正确，再收集 {total - count} 枚金币就能开门";
        if (delta <= 0) return;
        if (count == total) collectedUntil = Time.time + 2.5f;
        feedback.PlayOneShot(coinSound, .5f);
        Say(journal.Latest, 3.35f);
    }

    void Click(int digit) => feedback.PlayOneShot(buttonSound, .38f);
    void WrongCode()
    {
        // 头显直接读取锁盘上的错码反馈，避免文字挡住下一次输入。
        if (!VR) Say("密码错误，按密室长桌上的编号顺序重新检查。", 2.8f);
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
