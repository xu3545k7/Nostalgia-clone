# -*- coding: utf-8 -*-
"""
遊玩畫面左上那塊難度牌的兩張貼圖。

    python tools/bake_difficulty_plate.py

寫出
    Assets/Resources/UI/DifficultyPlateFrame.png   黃銅框（含倒角、鉚釘、投影）
    Assets/Resources/UI/DifficultyPlateCloth.png   凹場裡的綢（中性色，執行期染難度色）
    tools/preview_difficulty_plate.png             四個難度的合成預覽

形狀是書本邊上那種防撞的黃銅護片：上底長、下底短的等腰梯形，兩端各一顆鉚釘，
中間凹下去一塊嵌綢標，字燙金壓在綢上。

畫法上有三件事不能省：

1. **金屬的樣子是反射來的，不是乘出來的。** 先建高度場（倒角、凹場、鉚釘、織紋
   都在裡面），從高度場求法線，再讓法線去反射一個「上天空、下紙面、中間一條硬邊」
   的環境。平塗加一條漸層得到的是塑膠。
2. **牌面要有一點鼓起。** 完全平的面法線到處一樣，反射也就到處一樣，硬邊根本掃
   不過去。鼓起之後亮帶才會橫過牌面。
3. **布要織出來。** 經緯一上一下的高度場，光澤跟著線的隆起斷開；一張噪訊貼圖
   做不出這件事。

綢烘的是 0.30 的中性灰，執行期乘上難度色。這等於把漫射項算對了
（0.30 × theme × 光 == 以 theme × 0.30 當 albedo），代價是光澤那一項也會被染色；
真絲的光澤有一部分是白的。四個難度色都試過，差別看不出來。
"""
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FONTS = os.path.join(ROOT, 'Assets', 'TextMesh Pro', 'Resources', 'Fonts & Materials')
OUT_DIR = os.path.join(ROOT, 'Assets', 'Resources', 'UI')

PW, PH = 190.0, 52.0          # 牌子本體（卡片單位＝UI 像素）
# 52 不是隨便挑的：凹場要裝得下 34pt 的字，而書寫體的下伸是 0.300 em
# （Playball 的 p、g），一行要 34 × (0.706 + 0.300) = 34.2 高。
# 44 的牌子扣掉兩道凹緣只剩 28.8，Expert 的 p 尾會穿出去壓在下面那道框上。
PAD = 6.0                     # 貼圖四周留給投影的邊
TAPER = 8.5                   # 上底比下底每邊多出來的量
CHAMFER = 2.6
# 凹場**左右內縮得比上下多**：兩端要留出放鉚釘的耳。上下只縮 5，因為那一軸
# 是字的高度在搶空間（見 PH 的註解）。
INSET_X, INSET_Y, LIP = 11.0, 5.0, 1.6
RIVET_X = TAPER / 2 + 5.5     # 耳的中線
BASELINE_FROM_TOP = 32.9      # 基線離牌子上緣多遠（字的量體在凹場裡上下置中）
TEXT_LEFT = 20.0              # 字的左界離牌子左緣多遠。要和 .cs 的 DifficultyTextLeft 一致
SCALE = 3                     # 貼圖是 3 倍，給高解析度螢幕留餘裕
SS = 4                        # 內部超取樣

BRASS = np.array([0.82, 0.64, 0.32])
CLOTH_NEUTRAL = 0.30
SHADOW = np.array([0.18, 0.13, 0.09])

LIGHTS = [  # 方向（y 往下為正）、顏色、強度
    (np.array([-0.42, -0.72, 0.55]), np.array([1.00, 0.94, 0.82]), 1.00),   # 暖主光
    (np.array([0.62, 0.42, 0.66]),  np.array([0.52, 0.64, 0.86]), 0.42),   # 冷補光
    (np.array([0.02, 0.92, 0.39]),  np.array([0.86, 0.66, 0.30]), 0.34),   # 紙面的回光
]


def nrm(v):
    return v / np.linalg.norm(v)


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def blur(a, radius):
    return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
                      .filter(ImageFilter.GaussianBlur(radius))).astype(np.float64) / 255.0


def trapezoid_edges(X, Y):
    """
    上底長、下底短的等腰梯形。回傳四條邊各自的「往內多遠」（上、右、下、左）。
    分開回傳是為了讓凹場可以左右內縮得比上下多；整個取 min 就是一般的距離場。
    """
    verts = [(0.0, 0.0), (PW, 0.0), (PW - TAPER, PH), (TAPER, PH)]
    out = []
    for i in range(4):
        x0, y0 = verts[i]
        x1, y1 = verts[(i + 1) % 4]
        ex, ey = x1 - x0, y1 - y0
        L = (ex * ex + ey * ey) ** 0.5
        out.append(-((X - x0) * (ey / L) + (Y - y0) * (-ex / L)))
    return out                       # [上, 右, 下, 左]


def weave(X, Y, period=1.15):
    """平紋：經緯一上一下，在上的那條蓋住另一條。"""
    u, v = X / period, Y / period
    i, j = np.floor(u), np.floor(v)
    fu, fv = u - i - 0.5, v - j - 0.5
    warp = np.sqrt(np.clip(1 - (2 * fv) ** 2, 0, 1))
    weft = np.sqrt(np.clip(1 - (2 * fu) ** 2, 0, 1))
    over = (((i + j) % 2) == 0)
    return np.maximum(np.where(over, warp, weft), np.where(over, weft, warp) * 0.55)


def env_of(N):
    """上天空、下紙面，中間一條硬邊的環境。"""
    R = 2.0 * N[..., 2:3] * N - np.array([0.0, 0.0, 1.0])
    t = R[..., 1]
    sky_lo, sky_hi = np.array([0.80, 0.86, 1.00]), np.array([1.26, 1.22, 1.12])
    gnd_hi, gnd_lo = np.array([0.62, 0.50, 0.34]), np.array([0.13, 0.10, 0.07])
    sky = sky_lo + (sky_hi - sky_lo) * smoothstep(-0.55, 0.0, t)[..., None]
    gnd = gnd_hi + (gnd_lo - gnd_hi) * smoothstep(0.0, 0.45, t)[..., None]
    env = np.where((t < 0)[..., None], sky, gnd)
    return env + np.array([1.0, 0.97, 0.90]) * (0.55 * np.exp(-((t / 0.045) ** 2)))[..., None]


def metal_shade(N, albedo, grain):
    env = env_of(N)
    fres = 0.04 + 0.96 * (1 - np.clip(N[..., 2], 0, 1)) ** 4
    col = albedo * env * (0.78 + 0.5 * fres[..., None])
    rough = 0.22 + 0.16 * (1 - grain)
    V = np.array([0.0, 0.0, 1.0])
    for Ld, lc, inten in LIGHTS:
        Ld = nrm(Ld)
        ndl = np.clip(N @ Ld, 0, 1)
        ndh = np.clip(N @ nrm(Ld + V), 0, 1)
        spec = ndh ** np.clip(2.0 / rough ** 2 - 2.0, 2, 400)
        col = col + inten * lc * albedo * spec[..., None] * 1.15 * ndl[..., None]
    return col


def cloth_shade(N, albedo, crown):
    """綢：漫射為主，一道寬軟的光澤，再加絨毛的掠射輝光。三盞燈各帶自己的顏色。"""
    V = np.array([0.0, 0.0, 1.0])
    col = albedo * 0.22
    for Ld, lc, inten in LIGHTS:
        Ld = nrm(Ld)
        ndl = np.clip(N @ Ld, 0, 1)
        sheen = np.clip(N @ nrm(Ld + V), 0, 1) ** 18.0
        col = col + inten * lc * (albedo * ndl[..., None] * 0.78 +
                                  (albedo * 0.45 + 0.55) * sheen[..., None] * 0.30)
    col = col + albedo * 0.35 * ((1 - np.clip(N[..., 2], 0, 1)) ** 2)[..., None]
    return col * (0.80 + 0.20 * crown)[..., None]


def bake():
    s = SCALE * SS
    pad = int(PAD * s)
    W = int(PW * s) + pad * 2
    H = int(PH * s) + pad * 2
    yy, xx = np.mgrid[0:H, 0:W]
    X = (xx - pad) / s
    Y = (yy - pad) / s

    top, right, bottom, left = trapezoid_edges(X, Y)
    d = np.minimum(np.minimum(top, bottom), np.minimum(left, right))
    h = smoothstep(0.0, CHAMFER, d)
    rd = np.minimum(np.minimum(top, bottom) - INSET_Y,
                    np.minimum(left, right) - INSET_X)
    h = h - 0.42 * smoothstep(0.0, LIP, rd)
    h = h + 0.10 * np.exp(-((rd / 0.9) ** 2))          # 凹緣的亮唇
    field = smoothstep(0.0, 0.9, rd)
    h = h + 0.14 * weave(X, Y) * field

    for rx in (RIVET_X, PW - RIVET_X):
        rr = np.sqrt((X - rx) ** 2 + (Y - PH / 2) ** 2)
        h = h + 0.30 * np.sqrt(np.clip(1 - (rr / 2.9) ** 2, 0, 1))
        h = h - 0.12 * np.exp(-(((rr - 3.1) / 0.6) ** 2))

    rng = np.random.default_rng(7)
    g = rng.normal(0, 1.0, (H, 1)) * np.ones((1, W))
    g = blur((g - g.min()) / (np.ptp(g) + 1e-9), 0.6 * s)
    h = h + 0.035 * (g - 0.5)                           # 拉絲橫紋

    u = (Y - PH / 2) / (PH / 2)
    crown = np.clip(1 - u * u, 0, 1)
    h_detail = h
    h = h + 6.4 * crown * smoothstep(0.0, CHAMFER, d)   # 牌面的鼓起

    gy, gx = np.gradient(h * (0.60 * s))
    L = np.sqrt(gx * gx + gy * gy + 1.0)
    N = np.stack([-gx / L, -gy / L, np.ones_like(h) / L], axis=-1)

    metal = metal_shade(N, np.broadcast_to(BRASS, (H, W, 3)).copy(), g)
    metal = metal * (0.55 + 0.45 * smoothstep(-0.1, 0.9, h_detail))[..., None]

    cloth = cloth_shade(N, np.full((H, W, 3), CLOTH_NEUTRAL), crown)
    cloth = cloth * (0.62 + 0.38 * smoothstep(-0.2, 0.8, h_detail))[..., None]

    a_plate = np.clip(d * s + 0.5, 0, 1)
    a_cloth = a_plate * field
    a_frame = a_plate * (1 - field)

    # 投影：往右下偏一點的柔影，烘進框那一張，這樣牌子一放上去就坐在紙上
    off = max(1, int(1.1 * s))
    sh = np.zeros_like(a_plate)
    sh[off:, off:] = blur(a_plate, 1.6 * s)[:-off, :-off]
    a_sh = 0.30 * sh * (1 - a_plate)

    outA = a_frame + a_sh * (1 - a_frame)
    safe = np.maximum(outA, 1e-6)
    outRGB = (metal * a_frame[..., None] +
              SHADOW * (a_sh * (1 - a_frame))[..., None]) / safe[..., None]

    frame = np.concatenate([np.clip(outRGB, 0, 1), outA[..., None]], axis=-1)
    clothRGBA = np.concatenate([np.clip(cloth, 0, 1), a_cloth[..., None]], axis=-1)

    size = (W // SS, H // SS)
    fi = Image.fromarray((frame * 255).astype(np.uint8), 'RGBA').resize(size, Image.LANCZOS)
    ci = Image.fromarray((clothRGBA * 255).astype(np.uint8), 'RGBA').resize(size, Image.LANCZOS)
    return fi, ci


META = """fileFormatVersion: 2
guid: %s
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  npotScale: 0
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: 0
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {x: 0.5, y: 0.5}
  spritePixelsToUnits: 100
  spriteBorder: {x: 0, y: 0, z: 0, w: 0}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 1
  spriteTessellationDetail: -1
  textureType: 0
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 1
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    customData:
    physicsShape: []
    bones: []
    spriteID:
    internalID: 0
    vertices: []
    indices:
    edges: []
    weights: []
    secondaryTextures: []
    spriteCustomMetadata:
      entries: []
    nameFileIdTable: {}
  mipmapLimitGroupName:
  pSDRemoveMatte: 0
  userData:
  assetBundleName:
  assetBundleVariant:
"""


def write_meta(png_path):
    meta = png_path + '.meta'
    if os.path.exists(meta):
        return False
    import uuid
    open(meta, 'w', encoding='utf-8', newline='\n').write(META % uuid.uuid4().hex)
    return True


def preview(frame, cloth):
    """四個難度的合成預覽：1 倍與 3 倍，字用真的字型。"""
    paper = (240, 230, 209)
    themes = [('Normal', (0.34, 0.70, 0.43), 4),
              ('Hard',   (0.90, 0.68, 0.22), 8),
              ('Expert', (0.82, 0.27, 0.25), 11),
              ('Master', (0.66, 0.37, 0.86), 15)]
    script = ImageFont.truetype(os.path.join(FONTS, 'Playball-Regular.ttf'), 34 * 2)
    roman = ImageFont.truetype(os.path.join(FONTS, 'Cinzel-SemiBold.ttf'), 34 * 2)
    small_s = ImageFont.truetype(os.path.join(FONTS, 'Playball-Regular.ttf'), 34)
    small_r = ImageFont.truetype(os.path.join(FONTS, 'Cinzel-SemiBold.ttf'), 34)

    def one(theme, name, level, k):
        w, h = frame.width * k // SCALE, frame.height * k // SCALE
        img = Image.new('RGBA', (w, h), paper + (255,))
        c = cloth.resize((w, h), Image.LANCZOS)
        tint = Image.new('RGBA', (w, h),
                         tuple(int(round(v * 255)) for v in theme) + (255,))
        c = Image.fromarray((np.asarray(c).astype(np.float64) *
                             np.asarray(tint).astype(np.float64) / 255.0
                             ).astype(np.uint8), 'RGBA')
        img.alpha_composite(c)
        img.alpha_composite(frame.resize((w, h), Image.LANCZOS))
        d = ImageDraw.Draw(img)
        fs, fr = (script, roman) if k == 2 else (small_s, small_r)
        # 燙金：上亮下暗，所以畫兩次疊出一條分界（預覽用；遊戲裡是 TMP 的頂點漸層）
        x = (PAD + TEXT_LEFT) * k
        base = (PAD + BASELINE_FROM_TOP) * k
        for dy, col in ((1 * k, (72, 48, 16, 190)), (0, (247, 221, 140, 255))):
            d.text((x + dy, base + dy), name, font=fs, fill=col, anchor='ls')
            r = d.textbbox((x, base), name, font=fs, anchor='ls')[2]
            d.text((r + 8 * k + dy, base + dy), str(level), font=fr, fill=col, anchor='ls')
        return img.convert('RGB')

    bigs = [one(c, n, lv, 2) for n, c, lv in themes]
    smalls = [one(c, n, lv, 1) for n, c, lv in themes]
    cw = 16 + bigs[0].width + 28 + smalls[0].width + 16
    ch = 16 + sum(b.height + 10 for b in bigs)
    sheet = Image.new('RGB', (cw, ch), paper)
    y = 12
    for b, s_ in zip(bigs, smalls):
        sheet.paste(b, (16, y))
        sheet.paste(s_, (16 + b.width + 28, y + (b.height - s_.height) // 2))
        y += b.height + 10
    return sheet


if __name__ == '__main__':
    frame, cloth = bake()
    os.makedirs(OUT_DIR, exist_ok=True)
    fp = os.path.join(OUT_DIR, 'DifficultyPlateFrame.png')
    cp = os.path.join(OUT_DIR, 'DifficultyPlateCloth.png')
    frame.save(fp)
    cloth.save(cp)
    for p in (fp, cp):
        print(('寫出 ' if write_meta(p) else '覆寫 ') + p + '  %dx%d' % Image.open(p).size)
    pv = os.path.join(ROOT, 'tools', 'preview_difficulty_plate.png')
    preview(frame, cloth).save(pv)
    print('預覽 ' + pv)
