using UnityEngine;

/// <summary>只按角色的水平位移播放脚步，不把头显转动或俯身当作行走。</summary>
[RequireComponent(typeof(AudioSource))]
public sealed class CastleFootsteps : MonoBehaviour
{
    AudioSource steps;
    Vector3 last;

    void Awake()
    {
        steps = GetComponent<AudioSource>();
        last = transform.position;
    }

    void LateUpdate()
    {
        Vector3 offset = transform.position - last;
        last = transform.position;
        offset.y = 0;
        float speed = offset.magnitude / Mathf.Max(.001f, Time.unscaledDeltaTime);
        bool walking = speed > .18f && Time.timeScale > 0;
        steps.volume = Mathf.MoveTowards(steps.volume, walking ? .29f : 0, 1.7f * Time.unscaledDeltaTime);
        if (walking)
        {
            steps.pitch = Mathf.Clamp(.68f + speed * .18f, .86f, 1.25f);
            if (!steps.isPlaying) steps.Play();
        }
        else if (steps.isPlaying && steps.volume == 0) steps.Stop();
    }
}
