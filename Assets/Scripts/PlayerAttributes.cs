using System;
using UnityEngine;

public class PlayerAttributes : MonoBehaviour
{
    public float hp = 100f;
    public float maxHp = 100f;
    public int coin;
    [SerializeField, Min(0.1f)] float warningTime = .62f;
    float lastSeen = -1f, nextHit, exposure;

    public float Alert => Time.fixedTime - lastSeen <= .08f ? exposure : 0f;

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

    // 同一物理帧只累计一次。脱离视线即清零，多名守卫共用受击间隔。
    public void InSight(float damage, float interval)
    {
        float now = Time.fixedTime;
        if (InputLocked || !IsAlive || now < nextHit || now == lastSeen) return;
        if (now - lastSeen > .08f) exposure = 0f;
        lastSeen = now;
        exposure += Time.fixedDeltaTime / warningTime;
        if (exposure < 1f) return;
        exposure = 0f;
        nextHit = now + Mathf.Max(Time.fixedDeltaTime, interval);
        Hurt(damage);
    }

    void ChangeHealth(float delta)
    {
        if (InputLocked || !IsAlive) return;
        float previous = hp;
        hp = Mathf.Clamp(hp + delta, 0f, maxHp);
        if (hp == previous) return;
        HealthChanged?.Invoke(hp - previous);
    }

    public void AddCoin(int coinValue)
    {
        if (InputLocked || !IsAlive || coinValue <= 0) return;
        coin += coinValue;
        CoinChanged?.Invoke(coinValue);
    }
}
