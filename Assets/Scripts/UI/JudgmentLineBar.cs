using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Restyles the JudgmentLine into a HOLLOW glowing bar:
///   • spans the track, with a Z-depth (thickness) that matches a note (defaultNoteScale.z ≈ 0.5),
///   • hollow centre (it is a rectangular frame / outline, not a filled quad),
///   • ALWAYS drawn on top of the keyboard (ZTest Always via the JudgmentLineOverlay shader), sitting
///     a touch above the keyboard,
///   • flashes white when a beat / measure line reaches it — that pulse is already wired
///     (BeatLineController -> JudgmentLineGlow.TriggerBeatPulse), and this bar exposes the emissive
///     renderer that the pulse writes to, so it works with no extra hookup.
///
/// Usage: attach to the scene's "JudgmentLine" GameObject. Every look/size value is tunable live in the
/// Inspector — OnValidate rebuilds the mesh so you can dial it in with immediate feedback in Play mode.
/// </summary>
[ExecuteAlways]
public class JudgmentLineBar : MonoBehaviour
{
    [Header("Mode")]
    [Tooltip("OFF (default): leave the existing judgment-line visual untouched — this component ONLY " +
             "anchors its screen height. Turn ON to also replace the line with the hollow glowing bar " +
             "(overlay shader + frame mesh). Keep it OFF until the anchor works, so attaching this never " +
             "makes the line disappear.")]
    public bool buildBarMesh = false;

    [Header("Span")]
    [Tooltip("Take the width from the 'Track' object; otherwise use manualWidth.")]
    public bool autoResolveTrackWidth = true;
    [Tooltip("Used when autoResolveTrackWidth is off, or when no Track is found.")]
    public float manualWidth = 10f;
    [Tooltip("Extra width added to EACH side beyond the track.")]
    public float widthPadding = 0.15f;

    [Header("Bar shape")]
    [Tooltip("Depth along Z. Match your note depth (NoteSpawner.defaultNoteScale.z, ~0.5) so the bar is 'as thick as a note'.")]
    public float thickness = 1.0f;
    [Tooltip("已經沒有用了：線不再是「中空的框」，而是一片照位置算亮度的光。留著只是為了不讓場景裡既有的值變成遺失欄位。")]
    public float outlineWidth = 0.08f;
    [Tooltip("Local Y lift so the bar sits just above the keyboard. Baked into the mesh (no per-frame drift).")]
    public float heightOffset = 0.05f;

    [Header("Look")]
    public Color baseColor = new Color(0.82f, 0.93f, 1f, 0.26f);
    [Tooltip("Resting glow strength (before any beat pulse).")]
    [Range(0f, 8f)] public float intensity = 1.4f;
    [Tooltip("Higher = drawn later. Overlay range so it sits over other transparent FX.")]
    public int renderQueue = 2990;

    [Header("Camera height anchor")]
    [Tooltip("Lock the judgment line to a fixed HEIGHT on screen, so changing the camera angle no longer " +
             "slides it up/down. Each frame the line's depth (Z) is recomputed from the camera so it " +
             "projects to targetViewportY, while staying on the note plane (its own Y). Turn OFF to place " +
             "the line manually (the 'unless individually configured' case).")]
    public bool anchorToCameraHeight = false;
    [Tooltip("Capture the height the line ALREADY has on screen at your reference camera angle, and hold " +
             "THAT height when the angle changes (so it 'returns to' the original observed height). Use the " +
             "context-menu 'Capture reference height' to re-grab it at the current angle. Turn OFF to pin to " +
             "the manual targetViewportY instead.")]
    public bool autoCaptureReferenceHeight = true;
    [Tooltip("Manual screen height to pin to when autoCapture is OFF. Viewport space: 0 = bottom, 1 = top.")]
    [Range(0f, 1f)] public float targetViewportY = 0.28f;
    [Tooltip("Horizontal viewport point used for the anchor ray (0.5 = centre).")]
    [Range(0f, 1f)] public float anchorViewportX = 0.5f;
    [Tooltip("Print anchor diagnostics to the Console (throttled). Turn off once it works.")]
    public bool debugLog = false;

    /// <summary>抖起來的時候整條線切幾段。</summary>
    /// <remarks>
    /// 要解析的最細的東西是包絡（最長的 reach 約 3.2 格鍵道 ＝ 12 個世界單位）
    /// 和相位的落後，兩個都很粗，所以 128 段（約 0.8 單位一段）綽綽有餘。
    /// 258 個頂點一幀，和它省下來的那六層 overdraw 比起來不算什麼。
    /// </remarks>
    private const int TremorSegments = 256;

    private bool _tremorBuilt;
    private bool _capturedHeight;
    private float _referenceViewportY;
    private bool _capturedWorldAnchor;
    private Vector3 _worldAnchor;

    private MeshFilter _mf;
    private MeshRenderer _mr;
    private Material _mat;
    private Mesh _mesh;

    // 抖的時候每一幀都要重建這張網格。**緩衝區留著重用** —— 一幀三個
    // List 配置（514 個頂點、514 個 uv、1536 個索引）就是每一幀的垃圾。
    private readonly List<Vector3> _rv = new List<Vector3>();
    private readonly List<Vector2> _ru = new List<Vector2>();
    private readonly List<int> _rt = new List<int>();

    void OnEnable()
    {
        _capturedHeight = false;
        if (!_capturedWorldAnchor)
        {
            _worldAnchor = transform.position;
            _capturedWorldAnchor = true;
        }
        Rebuild();
    }
    void OnValidate(){ if (isActiveAndEnabled) Rebuild(); }

    // Pin the line to a fixed screen height. Runs in LateUpdate (after the camera settings have been
    // applied for the frame): cast a ray from the camera through (anchorViewportX, targetY), intersect it
    // with the note plane (the line's own Y), and slide the line in Z to that point — so whatever the
    // camera angle, the line projects to the same on-screen height.
    // Notes read judgmentZ from this line when they spawn, so they converge onto the anchored line too.
    void LateUpdate()
    {
        using var _hp = HitchProbe.Measure("lineBar");
        PlaceNow();
        RefreshTremor();
    }

    /// <summary>
    /// 被打到的那一點附近往下陷一下、在那裡震幾下，然後彈回來。
    /// </summary>
    /// <remarks>
    /// **動的是網格的頂點，不是 transform。** 判定、音符的落點、拍子線的收束、
    /// 所有讀 `JudgmentLine.transform.position` 的東西（而且有很多）都必須完全
    /// 不受影響 —— 判定線抖一下是視覺，不是規則。
    ///
    /// 位移統一跟 <see cref="Effects.JudgmentLineWave.TremorAt"/> 要，線上面的
    /// 打擊特效問的是同一個，所以它們一起動。各自算一份的話，光線束會浮在
    /// 抖動的線旁邊。
    ///
    /// 沒有人在抖的時候退回那一片四邊形：不要每一幀白送一個 514 頂點的上傳。
    ///
    /// 段數要夠密才解析得出凹陷。凹陷只有一格鍵道上下寬（全線 28 格），所以
    /// 256 段（每格約 9.1 段）在最窄的那一側（高音，σ 0.55 格）的 ±1σ 內有
    /// 10 個取樣點、整個看得見的凹陷有 20 幾個 —— 夠畫出一條平滑的高斯。
    /// 原本「一條弦」那版的 128 段會把凹陷畫成一個折角。
    /// `preview_judgment_rail.py --check` 會把這個數字和 σ 對一遍。
    /// </remarks>
    private void RefreshTremor()
    {
        if (!buildBarMesh || _mf == null) return;
        bool wants = Effects.JudgmentLineWave.HasTremor;
        if (!wants)
        {
            if (!_tremorBuilt) return;
            _tremorBuilt = false;
            _mf.sharedMesh = BuildRailMesh(ResolveWidth(), thickness, heightOffset,
                transform.lossyScale);
            return;
        }
        _tremorBuilt = true;
        _mf.sharedMesh = BuildRailMesh(ResolveWidth(), thickness, heightOffset,
            transform.lossyScale, TremorSegments);
    }

    /// <summary>
    /// 立刻把自己挪到該在的 Z。冪等（結果只和鏡頭有關），重複呼叫沒有副作用。
    /// </summary>
    /// <remarks>
    /// 這件事本來只在 LateUpdate 做，但音符是在 Update 擺位置的——拋物線是照
    /// 判定線反解出來的，於是變成「用這一幀的鏡頭去瞄上一幀的判定線」，鏡頭一動
    /// 落點就會晃。所以讓要用它的人可以先把它叫醒。
    /// </remarks>
    public void PlaceNow()
    {
        // Runs in EDIT mode too (ExecuteAlways) so it works whether you change the angle live in the
        // editor or in Play via the settings UI.
        if (!anchorToCameraHeight) { MaybeLog("SKIP: anchorToCameraHeight is OFF"); return; }
        var cam = ResolveCamera();
        if (cam == null) { MaybeLog("SKIP: no Camera found (Camera.main null and none in scene)"); return; }

        // Capture the line's CURRENT on-screen height once, then hold it.
        if (autoCaptureReferenceHeight && !_capturedHeight)
        {
            _referenceViewportY = cam.WorldToViewportPoint(transform.position).y;
            _capturedHeight = true;
            MaybeLog($"captured reference viewport Y = {_referenceViewportY:F3} at rotX={cam.transform.eulerAngles.x:F1}");
        }
        float targetY = autoCaptureReferenceHeight ? _referenceViewportY : targetViewportY;

        float planeY = transform.position.y;                       // stay on the note plane
        var plane = new Plane(Vector3.up, new Vector3(0f, planeY, 0f));
        var ray = cam.ViewportPointToRay(new Vector3(anchorViewportX, targetY, 0f));
        if (plane.Raycast(ray, out float dist) && dist > 0f)
        {
            Vector3 hit = ray.GetPoint(dist);
            MaybeLog($"cam={cam.name} rotX={cam.transform.eulerAngles.x:F1} targetY={targetY:F3} planeY={planeY:F2} curZ={transform.position.z:F2} -> newZ={hit.z:F2}");
            if (Mathf.Abs(transform.position.z - hit.z) > 0.0001f)   // avoid dirtying the scene when static
            {
                var p = transform.position;
                p.z = hit.z;                                        // only depth changes; X/Y stay
                transform.position = p;
            }
        }
        else
        {
            MaybeLog($"raycast MISS dist={dist:F2} targetY={targetY:F3} rotX={cam.transform.eulerAngles.x:F1} — target height is above the plane horizon at this angle");
        }
    }

    private static Camera ResolveCamera()
    {
        if (Camera.main != null) return Camera.main;
        return Object.FindAnyObjectByType<Camera>();
    }

    public void ApplyCameraZResponsiveAnchor(Camera camera)
    {
        if (camera == null) return;
        if (!_capturedWorldAnchor)
        {
            _worldAnchor = transform.position;
            _capturedWorldAnchor = true;
        }

        // Follow the natural projection of the authored judgment-line position,
        // but clamp it to a playable part of the screen. Camera Z therefore has
        // a visible effect without allowing the line to disappear off-screen.
        float naturalY = camera.WorldToViewportPoint(_worldAnchor).y;
        targetViewportY = Mathf.Clamp(naturalY, 0.12f, 0.48f);
        anchorToCameraHeight = true;
        autoCaptureReferenceHeight = false;
        _capturedHeight = false;
    }

    /// <summary>這一條現在實際落在畫面的哪個高度。弧線要瞄的是這個，不是設定值。</summary>
    public float MeasuredViewportY(Camera cam)
    {
        if (cam == null) cam = ResolveCamera();
        if (cam == null) return targetViewportY;
        Vector3 v = cam.WorldToViewportPoint(transform.position);
        return v.z > 0.001f ? v.y : targetViewportY;
    }

    public void SetScreenHeight(float viewportY)
    {
        targetViewportY = Mathf.Clamp(viewportY, 0.12f, 0.55f);
        anchorToCameraHeight = true;
        autoCaptureReferenceHeight = false;
        _capturedHeight = false;
    }

    private void MaybeLog(string msg)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!debugLog) return;
        if (Time.frameCount % 30 != 0) return;   // throttle
        Debug.Log($"[JudgmentLineBar] {msg}");
#endif
    }

    // Grab the line's current on-screen height as the reference to hold. Run this (right-click the
    // component header -> Capture reference height) while the camera is at the angle whose height you want.
    [ContextMenu("Capture reference height at current camera")]
    private void CaptureReferenceHeight()
    {
        var cam = Camera.main;
        if (cam == null) { Debug.LogWarning("[JudgmentLineBar] No Camera.main to capture from."); return; }
        _referenceViewportY = cam.WorldToViewportPoint(transform.position).y;
        _capturedHeight = true;
        Debug.Log($"[JudgmentLineBar] Captured reference viewport Y = {_referenceViewportY:F3}");
    }
    void OnDestroy()
    {
        if (_mesh != null) { if (Application.isPlaying) Destroy(_mesh); else DestroyImmediate(_mesh); }
        if (_mat  != null) { if (Application.isPlaying) Destroy(_mat);  else DestroyImmediate(_mat);  }
    }

    private void Rebuild()
    {
        // Anchor-only mode: do NOT touch the existing line's mesh/material (that is what made the line
        // vanish when this got attached). The screen-height anchor in LateUpdate runs regardless.
        if (!buildBarMesh) return;

        _mf = GetComponent<MeshFilter>();  if (_mf == null) _mf = gameObject.AddComponent<MeshFilter>();
        _mr = GetComponent<MeshRenderer>(); if (_mr == null) _mr = gameObject.AddComponent<MeshRenderer>();

        // --- material (ZTest Always overlay shader) ---
        if (_mat == null)
        {
            var sh = Shader.Find("Nostalgia/JudgmentLineOverlay");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit"); // safe fallback
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh == null && _mr.sharedMaterial != null) sh = _mr.sharedMaterial.shader;
            if (sh == null)
            {
                // A visual-only component must never abort GameObject activation:
                // HideSelection enables the gameplay root immediately before
                // StartSong, so throwing here also prevents chart/audio startup.
                Debug.LogError("[JudgmentLineBar] No usable shader was included in this Player build; keeping the authored judgment-line renderer unchanged.");
                _mr.enabled = _mr.sharedMaterial != null;
                return;
            }
            _mat = new Material(sh) { name = "JudgmentLineBar (instance)", hideFlags = HideFlags.DontSave };
        }
        _mat.renderQueue = renderQueue;
        if (_mat.HasProperty("_BaseColor")) _mat.SetColor("_BaseColor", baseColor);
        if (_mat.HasProperty("_Intensity")) _mat.SetFloat("_Intensity", intensity);
        _mr.sharedMaterial = _mat;
        _mr.enabled = true;
        _mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _mr.receiveShadows = false;
        _mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;

        // --- 一片帶 uv 的光（compensated for the object's own scale so world size is correct） ---
        float width = ResolveWidth();
        _mf.sharedMesh = BuildRailMesh(width, thickness, heightOffset, transform.lossyScale);

        // --- make sure the beat-pulse driver exists on this object ---
        if (GetComponent<JudgmentLineGlow>() == null) gameObject.AddComponent<JudgmentLineGlow>();

        if (debugLog)
        {
            var b = _mf.sharedMesh != null ? _mf.sharedMesh.bounds.size : Vector3.zero;
            Debug.Log($"[JudgmentLineBar] BUILD shader='{_mat.shader.name}' width={width:F2} thickness={thickness} " +
                      $"lossyScale={transform.lossyScale} meshVerts={_mf.sharedMesh?.vertexCount} meshWorldSize≈{Vector3.Scale(b, transform.lossyScale)} " +
                      $"worldPos={transform.position} rot={transform.eulerAngles} rendererEnabled={_mr.enabled}");
        }
    }

    private float ResolveWidth()
    {
        float w = manualWidth;
        if (autoResolveTrackWidth)
        {
            try
            {
                var track = GameObject.Find("Track");
                if (track != null) w = PianoVisualLayout.ResolveTrackWidth(track.transform);
            }
            catch { }
        }
        return Mathf.Max(0.01f, w) + widthPadding * 2f;
    }

    /// <summary>四邊形比線本身深幾倍。多出來的那一圈是留給光暈的。</summary>
    /// <remarks>
    /// **光暈需要地方可以淡。** 原本四邊形就是線本身的大小，所以亮度在多邊形
    /// 邊界上從滿值直接掉到 0 —— 那一刀就是「硬」。把四邊形加深，線的可見範圍
    /// 不變（shader 的 _PlateOuter 決定板子到哪），多出來的全部拿去淡。
    /// </remarks>
    private const float GlowSpan = 2.6f;

    /// <summary>
    /// 判定線＝**一片**帶 uv 的四邊形，亮度交給 shader 逐像素算。
    /// </summary>
    /// <remarks>
    /// 原本是 7 片疊起來的四邊形（整條帶子 ＋ 四個邊框 ＋ 兩條內軌），而且
    /// **一個 uv 都沒有設**，shader 又是每個像素同一個值 —— 所以那 7 片的唯一
    /// 效果是把邊框那幾排加亮一倍。量出來：整條線在畫面上約 12 px 高，
    /// 邊框 0.08 世界單位 ＝ 0.96 px、內軌 ＝ 0.27 px，兩個都解析不出來。
    ///
    /// 一片取代七片，順便省掉六層 overdraw；形狀全部在 fragment 裡算，
    /// 每一個像素有自己的亮度，邊緣才會化開。
    /// </remarks>
    private Mesh BuildRailMesh(float width, float depth, float y, Vector3 lossy, int segments = 1)
    {
        if (_mesh == null) { _mesh = new Mesh { name = "JudgmentLineBarMesh" }; _mesh.hideFlags = HideFlags.DontSave; }
        _mesh.Clear();

        segments = Mathf.Clamp(segments, 1, 512);
        float hw = Mathf.Max(0.001f, width) * 0.5f;
        float hd = Mathf.Max(0.001f, depth) * 0.5f * GlowSpan;
        float sx = Mathf.Abs(lossy.x) > 1e-4f ? lossy.x : 1f;
        float sy = Mathf.Abs(lossy.y) > 1e-4f ? lossy.y : 1f;
        float sz = Mathf.Abs(lossy.z) > 1e-4f ? lossy.z : 1f;

        List<Vector3> vertices = _rv; vertices.Clear();
        List<Vector2> uvs = _ru; uvs.Clear();
        List<int> triangles = _rt; triangles.Clear();

        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float worldX = Mathf.Lerp(-hw, hw, u);
            // 凹陷的位移。世界 y -> 本地 y 要除掉自己的縮放（這個物件的 scale.y
            // 是 0.02，不除的話抖動會放大 50 倍）。
            float lift = segments > 1 ? Effects.JudgmentLineWave.TremorAt(worldX) : 0f;
            float yy = (y + lift) / sy;
            vertices.Add(new Vector3(worldX / sx, yy,  hd / sz));
            vertices.Add(new Vector3(worldX / sx, yy, -hd / sz));
            uvs.Add(new Vector2(u, 1f));
            uvs.Add(new Vector2(u, 0f));
        }
        for (int i = 0; i < segments; i++)
        {
            int a = i * 2;
            triangles.Add(a); triangles.Add(a + 2); triangles.Add(a + 3);
            triangles.Add(a); triangles.Add(a + 3); triangles.Add(a + 1);
        }

        _mesh.SetVertices(vertices);
        _mesh.SetUVs(0, uvs);
        _mesh.SetTriangles(triangles, 0);
        // 法線只有建立的時候算一次。覆蓋層的 shader 是 unlit，抖動的那條路每一幀
        // 重算 386 個頂點的法線是純白工。
        if (segments <= 1) _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();
        return _mesh;
    }
}
