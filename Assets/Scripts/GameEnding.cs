using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

/// <summary>出口只判定结果。解锁交给双扇门，界面和叙事监听 OnFinished。</summary>
public class GameEnding : MonoBehaviour
{
    public PlayerAttributes playerAttributes;
    [SerializeField] FinalDoorUnlock finalDoor;
    [SerializeField] AudioSource winAudio;
    [SerializeField] AudioSource failAudio;
    [SerializeField] float retryDelay = 3.5f;

    public bool Finished { get; private set; }
    public bool Won { get; private set; }
    public event Action<bool> OnFinished;
    float elapsed;
    bool restartReady;

    void OnEnable() => playerAttributes.HealthChanged += CheckHealth;
    void OnDisable() => playerAttributes.HealthChanged -= CheckHealth;

    void CheckHealth(float delta)
    {
        if (!playerAttributes.IsAlive) Finish(false);
    }

    void OnTriggerStay(Collider other)
    {
        if (Finished || !PlayerAttributes.IsPlayerBody(other, ref playerAttributes)) return;
        if (!finalDoor.IsUnlocked || playerAttributes.coin < finalDoor.RequiredCoin) return;
        if (Mathf.Max(finalDoor.GetDoorAngle(0), finalDoor.GetDoorAngle(1)) >= 25f) Finish(true);
    }

    void Finish(bool won)
    {
        if (Finished) return;
        Finished = true;
        Won = won;
        playerAttributes.InputLocked = true;
        var sound = won ? winAudio : failAudio;
        if (sound) sound.Play();
        OnFinished?.Invoke(won);
    }

    void Update()
    {
        if (!Finished) return;
        elapsed += Time.deltaTime;
        if (!Won && elapsed >= retryDelay) Restart();
        if (!Won || elapsed < 2.2f) return;
        // 穿门时可能仍握住按键。字幕淡入结束后，松手再按才会重开。
        bool pressed = CastleRig.PrimaryButton(XRNode.RightHand);
        if ((restartReady && pressed) || Input.GetKeyDown(KeyCode.R)) Restart();
        restartReady = !pressed;
        if (Input.GetKeyDown(KeyCode.Escape))
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    void Restart()
    {
        enabled = false;
        SceneManager.LoadScene(gameObject.scene.name);
    }
}
