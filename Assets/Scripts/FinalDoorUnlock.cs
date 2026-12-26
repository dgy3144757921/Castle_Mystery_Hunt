using UnityEngine;
using UnityEngine.Events;

/// <summary>密码、挂画、金币可以按不同顺序完成。任一条件变化时统一判定出口。</summary>
public class FinalDoorUnlock : HingedDoorPuzzle
{
    [SerializeField] string finalDoorRootName = "final_door";
    [SerializeField] Transform finalDoorRoot;
    [SerializeField] CombinationLock lockPanel;
    [SerializeField] PaintingDoorUnlock paintingDoor;
    [SerializeField] PlayerAttributes playerAttributes;
    [SerializeField] int requiredCoin = 500;
    public UnityEvent onFinalDoorUnlocked = new UnityEvent();

    public bool IsCodeEntered => lockPanel && !lockPanel.IsLocked;
    public int RequiredCoin => requiredCoin;

    void Awake()
    {
        SetupDoors(finalDoorRootName, finalDoorRoot);
        if (!lockPanel) lockPanel = FindObjectOfType<CombinationLock>();
        if (!paintingDoor) paintingDoor = FindObjectOfType<PaintingDoorUnlock>();
        if (!playerAttributes) playerAttributes = FindObjectOfType<PlayerAttributes>();
        if (!lockPanel || !paintingDoor || !playerAttributes)
        {
            Debug.LogError("出口需要绑定密码锁、挂画机关和玩家属性。", this);
            return;
        }

        lockPanel.Unlocked += Evaluate;
        paintingDoor.onDoorsUnlocked.AddListener(Evaluate);
        playerAttributes.CoinChanged += OnCoinChanged;
    }

    void Start() => Evaluate();
    void OnCoinChanged(int delta) => Evaluate();

    void Evaluate()
    {
        if (IsUnlocked || !IsCodeEntered || !paintingDoor || !paintingDoor.IsUnlocked ||
            !playerAttributes || !playerAttributes.IsAlive || playerAttributes.coin < requiredCoin) return;
        SetUnlocked(true);
        onFinalDoorUnlocked?.Invoke();
    }

    protected override void OnDestroy()
    {
        if (lockPanel) lockPanel.Unlocked -= Evaluate;
        if (paintingDoor) paintingDoor.onDoorsUnlocked.RemoveListener(Evaluate);
        if (playerAttributes) playerAttributes.CoinChanged -= OnCoinChanged;
        base.OnDestroy();
    }
}
