using UnityEngine;

/// <summary>烛灯的随机明暗或动画曲线。各灯共享原材质，只覆盖当前灯罩的发光色。</summary>
public class LightFlicker : MonoBehaviour
{
    public enum FlickerMode { Random, AnimationCurve }
    public Light flickeringLight;
    public Renderer flickeringRenderer;
    public FlickerMode flickerMode;
    public float lightIntensityMin = 1.25f, lightIntensityMax = 2.25f;
    [Min(.01f)] public float flickerDuration = .075f;
    public AnimationCurve intensityCurve;

    static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    MaterialPropertyBlock properties;
    Color baseColor;
    float elapsed, target;

    void Start()
    {
        if (!flickeringLight) { enabled = false; return; }
        target = flickeringLight.intensity;
        if (!flickeringRenderer) return;
        var material = flickeringRenderer.sharedMaterial;
        if (!material || !material.HasProperty(Emission)) return;
        properties = new MaterialPropertyBlock();
        baseColor = material.GetColor(Emission);
        flickeringRenderer.GetPropertyBlock(properties);
    }

    void Update()
    {
        elapsed += Time.deltaTime;
        if (flickerMode == FlickerMode.AnimationCurve && intensityCurve != null && intensityCurve.length > 0)
        {
            target = intensityCurve.Evaluate(elapsed);
            if (elapsed >= intensityCurve[intensityCurve.length - 1].time) elapsed = intensityCurve[0].time;
            flickeringLight.intensity = target;
        }
        else
        {
            if (elapsed >= flickerDuration)
            {
                target = Random.Range(lightIntensityMin, lightIntensityMax);
                elapsed = 0;
            }
            flickeringLight.intensity = Mathf.Lerp(flickeringLight.intensity, target, Time.deltaTime * 13f);
        }

        if (properties == null) return;
        properties.SetColor(Emission, baseColor * (flickeringLight.intensity / 1.5f));
        flickeringRenderer.SetPropertyBlock(properties);
    }
}
