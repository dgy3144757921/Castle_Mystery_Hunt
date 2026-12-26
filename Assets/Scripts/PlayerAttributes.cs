using System;
using UnityEngine;

public class PlayerAttributes : MonoBehaviour
{
    public float hp = 100f;
    public float maxHp = 100f;
    public int coin;
    public GameEnding gameEnding;

    public bool IsAlive => hp > 0f;
    public bool InputLocked { get; set; }
    public event Action<float> HealthChanged;
    public event Action<int> CoinChanged;

    void Awake()
    {
        maxHp = Mathf.Max(1f, maxHp);
        hp = Mathf.Clamp(hp, 0f, maxHp);
    }

    // XR 手柄与身体会一起进入触发区，只认带 Player 标记的身体。
    public static bool IsPlayerBody(Collider body, ref PlayerAttributes player)
    {
        if (!body.CompareTag("Player")) return false;
        if (!player) player = body.GetComponentInParent<PlayerAttributes>();
        return player && player.IsAlive && !player.InputLocked && body.transform.IsChildOf(player.transform);
    }

    public void Hurt(float damage) => ChangeHealth(-Mathf.Max(0f, damage));
    public void AddHp(float med) => ChangeHealth(Mathf.Max(0f, med));

    void ChangeHealth(float delta)
    {
        if (InputLocked || !IsAlive) return;
        float previous = hp;
        hp = Mathf.Clamp(hp + delta, 0f, maxHp);
        if (hp == previous) return;
        if (gameEnding) gameEnding.UpdateHp();
        HealthChanged?.Invoke(hp - previous);
        if (!IsAlive && gameEnding) gameEnding.Caught();
    }

    public void AddCoin(int coinValue)
    {
        if (InputLocked || !IsAlive || coinValue <= 0) return;
        coin += coinValue;
        if (gameEnding) gameEnding.UpdateCoin();
        CoinChanged?.Invoke(coinValue);
    }
}
