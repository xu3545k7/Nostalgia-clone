using System.Collections;
using UnityEngine;

/// <summary>
/// Pulses a renderer's emission whenever the judgment line should light up.
/// Assign the glow material in the inspector and call TriggerGlow() after each hit.
/// </summary>
/// <remarks>
/// **現在沒有人叫它了**（2026-12-03）。三條路徑都改掉了：
///
/// * <c>HitParticleManager</c> 和 <c>ParticleEffectPlayer</c> 的每一次打擊
/// * <c>BeatLineController</c> 的每一條拍子線
///
/// 理由是這個元件**連鍵道參數都沒有**：不管打第 3 格還是第 25 格，整條線一模
/// 一樣地亮。一個每次都一樣的反應不帶任何資訊，而它又夠亮（shader 的
/// <c>_PulseStrength</c> 是 3.5，拍子那一下的強度 1.35，乘起來 4.7），於是
/// 180 BPM 下一秒閃三次 —— 使用者的說法是「一直閃比較廉價」，那是對的。
///
/// 判定線的反應改由 <see cref="Effects.JudgmentLineWave"/> 接手：那邊是幾何不是
/// 亮度，而且**彈了什麼就做什麼**（擊鍵、長押、斷奏、滑奏、拍點各有自己的記號）。
///
/// 這支留著是因為它是一個通用的 API（材質的 emission 脈衝），而且
/// <c>JudgmentLineBar</c> 還會自己掛上來。要用的人照舊能用。
/// </remarks>
[DefaultExecutionOrder(-15)]
public class JudgmentLineGlow : MonoBehaviour
{
    public static JudgmentLineGlow Instance { get; private set; }

    [SerializeField, Tooltip("Renderer that uses the glowing material (defaults to this GameObject).")]
    private Renderer targetRenderer;

    [SerializeField, Tooltip("Shader property name used for emission color.")]
    private string emissionColorProperty = "_EmissionColor";

    [SerializeField, Tooltip("Color multiplied by the intensity curve while glowing.")]
    private Color glowColor = new Color(1f, 0.5f, 1f, 1f);

    [SerializeField, Tooltip("Curve controlling how the glow fades in/out over the pulse.")]
    private AnimationCurve intensityCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 0f);

    [SerializeField, Tooltip("Default duration for the glow pulse."), Min(0.01f)]
    private float defaultDuration = 0.18f;

    private Coroutine glowRoutine;
    private MaterialPropertyBlock propertyBlock;
    private int emissionColorPropertyId = -1;

    public static JudgmentLineGlow GetOrCreate()
    {
        if (Instance != null) return Instance;
        GameObject line = GameObject.Find("JudgmentLine");
        if (line == null) return null;
        var glow = line.GetComponent<JudgmentLineGlow>();
        if (glow == null) glow = line.AddComponent<JudgmentLineGlow>();
        return glow;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<Renderer>();
        }
        CachePropertyId();
        EnsurePropertyBlock();
        ApplyIntensity(0f);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnDisable()
    {
        if (glowRoutine != null)
        {
            StopCoroutine(glowRoutine);
            glowRoutine = null;
        }
        ApplyIntensity(0f);
    }

    private void CachePropertyId()
    {
        if (string.IsNullOrEmpty(emissionColorProperty))
        {
            emissionColorProperty = "_EmissionColor";
        }
        emissionColorPropertyId = Shader.PropertyToID(emissionColorProperty);
    }

    private void EnsurePropertyBlock()
    {
        if (propertyBlock == null)
        {
            propertyBlock = new MaterialPropertyBlock();
        }
    }

    /// <summary>
    /// Triggers the glow pulse. Call this when a judgment occurs.
    /// </summary>
    /// <param name="duration">Optional override for the pulse duration.</param>
    public void TriggerGlow(float duration = -1f)
    {
        if (!isActiveAndEnabled || targetRenderer == null)
        {
            return;
        }

        float resolvedDuration = duration > 0f ? duration : defaultDuration;
        if (glowRoutine != null)
        {
            StopCoroutine(glowRoutine);
        }
        glowRoutine = StartCoroutine(GlowRoutine(resolvedDuration));
    }

    /// <summary>Small white pulse used when a beat guide reaches the line.</summary>
    public void TriggerBeatPulse(float duration = 0.09f)
    {
        if (!isActiveAndEnabled || targetRenderer == null) return;
        if (glowRoutine != null) StopCoroutine(glowRoutine);
        glowRoutine = StartCoroutine(BeatPulseRoutine(Mathf.Max(0.03f, duration)));
    }

    private IEnumerator BeatPulseRoutine(float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            float t = Mathf.Clamp01(elapsed / duration);
            // One-frame-fast attack followed by a very short quadratic fade.
            float attack = Mathf.Clamp01(t / 0.12f);
            float fade = 1f - Mathf.Clamp01((t - 0.12f) / 0.88f);
            // A measure/beat line should produce a clearly visible platinum-white sweep,
            // even over bright notes. The shader shapes this into its edge and centre core.
            float intensity = attack * fade * fade * 1.35f;
            ApplyColor(new Color(0.92f, 1f, 1f, 1f), intensity);
            elapsed += Time.deltaTime;
            yield return null;
        }
        ApplyIntensity(0f);
        glowRoutine = null;
    }

    private IEnumerator GlowRoutine(float duration)
    {
        if (duration <= 0f)
        {
            duration = 0.01f;
        }

        float t = 0f;
        while (t < duration)
        {
            float normalized = t / duration;
            float attack = Mathf.Clamp01(normalized / 0.1f);
            float fade = 1f - Mathf.Clamp01((normalized - 0.1f) / 0.9f);
            float intensity = attack * fade * fade;
            ApplyColor(new Color(1f, 0.97f, 0.82f, 1f), intensity);
            t += Time.deltaTime;
            yield return null;
        }

        ApplyIntensity(0f);
        glowRoutine = null;
    }

    private void ApplyIntensity(float intensity)
    {
        ApplyColor(glowColor, intensity);
    }

    private void ApplyColor(Color color, float intensity)
    {
        EnsurePropertyBlock();
        if (targetRenderer == null) return;
        if (emissionColorPropertyId < 0) CachePropertyId();

        targetRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor(emissionColorPropertyId, color * intensity);
        targetRenderer.SetPropertyBlock(propertyBlock);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<Renderer>();
        }
        CachePropertyId();
    }
#endif
}
