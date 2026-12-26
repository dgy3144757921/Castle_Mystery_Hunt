using System.Collections;
using UnityEngine;

/// <summary>挂画门与终门共用的解封反馈。由机关的解锁事件调用。</summary>
public sealed class ClockRelease : MonoBehaviour
{
    [SerializeField] Transform minuteHand;
    [SerializeField] Light ringLight;
    [SerializeField] AudioSource latch;

    public void Release()
    {
        latch.Play();
        StartCoroutine(Turn());
    }

    IEnumerator Turn()
    {
        float from = minuteHand.localEulerAngles.z;
        for (float t = 0; t < 1; t += Time.deltaTime / 1.5f)
        {
            minuteHand.localRotation = Quaternion.Euler(0, 0, Mathf.SmoothStep(from, -360f, t));
            ringLight.intensity = t + 1.35f * Mathf.Sin(t * Mathf.PI);
            yield return null;
        }
        minuteHand.localRotation = Quaternion.identity;
        ringLight.intensity = 1f;
    }
}
