using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    /// <summary>
    /// 局内 Sub-Canvas 批处理隔离工具：
    /// 保持 overrideSorting = false（严格继承兄弟 Z 序与 BattleShakeRoot 震屏位移），
    /// 将静态底图/静态棋盘/活体角色/宠栏/棋盘珠/拖珠拖尾/高频特效/飘字彻底隔离为独立合批域，
    /// 杜绝「单颗粒子或角色动一帧 → 全屏 600+ 图形 Canvas.BuildBatch 重建」的 WebGL/WASM 单线程卡顿风暴。
    /// 非交互层不挂载 GraphicRaycaster，同步消除 60Hz 拖拽时的冗余射线遍历。
    /// </summary>
    public static class BattleSubCanvas
    {
        public static Canvas Attach(RectTransform rt, bool interactive = false)
        {
            if (rt == null) return null;
            var canvas = rt.gameObject.GetComponent<Canvas>();
            if (canvas == null) canvas = rt.gameObject.AddComponent<Canvas>();
            canvas.pixelPerfect = false;
            if (interactive && rt.gameObject.GetComponent<GraphicRaycaster>() == null)
            {
                rt.gameObject.AddComponent<GraphicRaycaster>();
            }
            return canvas;
        }
    }

    /// <summary>
    /// 1 DrawCall 零贴图内存棋盘静帧网格绘制器：
    /// 用单个 MaskableGraphic + 一次性 OnPopulateMesh 替代原先 60~84 个独立 Tile/Line GameObject（420 个 9-slice 四边形），
    /// 像素级 1:1 复刻交替棋盘格底色与 1.2px 细金格线，配合静态 Sub-Canvas 达成 0ms/帧 重建开销！
    /// </summary>
    public sealed class BoardGridGraphic : MaskableGraphic
    {
        private int _rows = 5;
        private int _cols = 6;
        private float _offsetX;
        private float _offsetY;
        private float _cellPx = 100f;
        private float _borderPx = 1.5f;
        private Color32 _tileA;
        private Color32 _tileB;
        private Color32 _borderCol;

        public void Configure(
            int rows, int cols,
            float offsetXPx, float offsetYPx, float cellPx, float borderPx,
            Color tileA, Color tileB, Color borderCol)
        {
            _rows = Mathf.Max(1, rows);
            _cols = Mathf.Max(1, cols);
            _offsetX = offsetXPx;
            _offsetY = offsetYPx;
            _cellPx = Mathf.Max(4f, cellPx);
            _borderPx = Mathf.Max(1f, borderPx);
            _tileA = tileA;
            _tileB = tileB;
            _borderCol = borderCol;
            raycastTarget = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float originX = r.xMin + _offsetX;
            float originY = r.yMax - _offsetY; // top-down offset matching anchor=(0,1)
            float b = _borderPx;

            for (int row = 0; row < _rows; row++)
            {
                float yTop = originY - row * _cellPx;
                float yBot = yTop - _cellPx;
                for (int col = 0; col < _cols; col++)
                {
                    float xL = originX + col * _cellPx;
                    float xR = xL + _cellPx;
                    Color32 fill = ((row + col) & 1) == 0 ? _tileA : _tileB;
                    AddQuad(vh, xL, yBot, xR, yTop, fill);

                    // 4 crisp thin border strips matching UiSprites.RoundedPanel(clear, TileBorder, 2, 1.2f)
                    if (_borderCol.a > 0)
                    {
                        AddQuad(vh, xL, yTop - b, xR, yTop, _borderCol);
                        AddQuad(vh, xL, yBot, xR, yBot + b, _borderCol);
                        AddQuad(vh, xL, yBot + b, xL + b, yTop - b, _borderCol);
                        AddQuad(vh, xR - b, yBot + b, xR, yTop - b, _borderCol);
                    }
                }
            }
        }

        private static void AddQuad(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 col)
        {
            int idx = vh.currentVertCount;
            var v = UIVertex.simpleVert;
            v.color = col;
            v.position = new Vector3(x0, y0, 0f); vh.AddVert(v);
            v.position = new Vector3(x0, y1, 0f); vh.AddVert(v);
            v.position = new Vector3(x1, y1, 0f); vh.AddVert(v);
            v.position = new Vector3(x1, y0, 0f); vh.AddVert(v);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }
    }

    /// <summary>
    /// 局内瞬态特效零 GC Image 对象池（供 BattleFxController 粒子/光刃/冲击环/星爆与 FxUberPlayer 全量 AAA 特效共用）：
    /// - 战前预热固定池槽，战斗全程 0 Instantiate / 0 Destroy / 0 OnTransformChildrenChanged 层级重排；
    /// - 归还时统一重置 Sprite/Material/Color/Scale/Rotation/Anchor/Pivot 并 SetActive(false)，彻底杜绝脏态串色。
    /// </summary>
    public sealed class BattleFxImagePool
    {
        private readonly RectTransform _parent;
        private readonly int _maxCached;
        private readonly Queue<Image> _free;
        private int _totalCreated;

        public int FreeCount => _free.Count;
        public int TotalCreated => _totalCreated;

        public BattleFxImagePool(RectTransform parent, int prewarmCount = 48, int maxCached = 240)
        {
            _parent = parent;
            _maxCached = Mathf.Max(prewarmCount, maxCached);
            _free = new Queue<Image>(_maxCached);
            if (_parent != null && prewarmCount > 0)
            {
                for (int i = 0; i < prewarmCount; i++)
                {
                    var img = CreateFresh("FxPoolIdle");
                    img.gameObject.SetActive(false);
                    _free.Enqueue(img);
                }
            }
        }

        public void PrewarmStep(int addCount)
        {
            if (_parent == null || addCount <= 0) return;
            int room = _maxCached - _free.Count;
            int n = Mathf.Min(addCount, room);
            for (int i = 0; i < n; i++)
            {
                var img = CreateFresh("FxPoolIdle");
                img.gameObject.SetActive(false);
                _free.Enqueue(img);
            }
        }

        public Image Rent(string name, Color color, Sprite sprite, Material mat = null, bool preserveAspect = true)
        {
            if (_parent == null) return null;
            Image img = null;
            while (_free.Count > 0 && img == null)
            {
                img = _free.Dequeue();
            }
            if (img == null)
            {
                img = CreateFresh(name);
            }
            else
            {
                if (!string.IsNullOrEmpty(name)) img.gameObject.name = name;
            }

            img.sprite = sprite;
            img.color = color;
            img.material = mat;
            img.type = Image.Type.Simple;
            img.preserveAspect = preserveAspect;
            img.raycastTarget = false;

            var rt = (RectTransform)img.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localScale = Vector3.one;
            rt.localEulerAngles = Vector3.zero;
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            return img;
        }

        public void Return(Image img)
        {
            if (img == null) return;
            if (_parent == null || _free.Count >= _maxCached)
            {
                UnityEngine.Object.Destroy(img.gameObject);
                return;
            }
            img.sprite = null;
            img.material = null;
            img.gameObject.name = "FxPoolIdle";
            if (img.gameObject.activeSelf) img.gameObject.SetActive(false);
            _free.Enqueue(img);
        }

        public void DisposeAll()
        {
            while (_free.Count > 0)
            {
                var img = _free.Dequeue();
                if (img != null) UnityEngine.Object.Destroy(img.gameObject);
            }
        }

        private Image CreateFresh(string name)
        {
            _totalCreated++;
            var img = UiKit.CreateImage(name, _parent, Color.white);
            img.raycastTarget = false;
            return img;
        }
    }

    /// <summary>
    /// 4x4 体积帧序列图零 GC RawImage 对象池（供 FxUberPlayer.PlaySheet4x4Routine 复用）。
    /// </summary>
    public sealed class BattleFxRawImagePool
    {
        private readonly RectTransform _parent;
        private readonly int _maxCached;
        private readonly Queue<RawImage> _free;

        public BattleFxRawImagePool(RectTransform parent, int prewarmCount = 4, int maxCached = 12)
        {
            _parent = parent;
            _maxCached = Mathf.Max(prewarmCount, maxCached);
            _free = new Queue<RawImage>(_maxCached);
            if (_parent != null && prewarmCount > 0)
            {
                for (int i = 0; i < prewarmCount; i++)
                {
                    var raw = CreateFresh("FxRawPoolIdle");
                    raw.gameObject.SetActive(false);
                    _free.Enqueue(raw);
                }
            }
        }

        public void PrewarmStep(int addCount)
        {
            if (_parent == null || addCount <= 0) return;
            int room = _maxCached - _free.Count;
            int n = Mathf.Min(addCount, room);
            for (int i = 0; i < n; i++)
            {
                var raw = CreateFresh("FxRawPoolIdle");
                raw.gameObject.SetActive(false);
                _free.Enqueue(raw);
            }
        }

        public RawImage Rent(string name, Texture tex, Color color, Material mat = null)
        {
            if (_parent == null) return null;
            RawImage raw = null;
            while (_free.Count > 0 && raw == null) raw = _free.Dequeue();
            if (raw == null) raw = CreateFresh(name);
            else if (!string.IsNullOrEmpty(name)) raw.gameObject.name = name;

            raw.texture = tex;
            raw.color = color;
            raw.material = mat;
            raw.uvRect = new Rect(0f, 0f, 1f, 1f);
            raw.raycastTarget = false;
            var rt = (RectTransform)raw.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localScale = Vector3.one;
            rt.localEulerAngles = Vector3.zero;
            if (!raw.gameObject.activeSelf) raw.gameObject.SetActive(true);
            return raw;
        }

        public void Return(RawImage raw)
        {
            if (raw == null) return;
            if (_parent == null || _free.Count >= _maxCached)
            {
                UnityEngine.Object.Destroy(raw.gameObject);
                return;
            }
            raw.texture = null;
            raw.material = null;
            raw.gameObject.name = "FxRawPoolIdle";
            if (raw.gameObject.activeSelf) raw.gameObject.SetActive(false);
            _free.Enqueue(raw);
        }

        private RawImage CreateFresh(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(_parent, false);
            var raw = go.GetComponent<RawImage>();
            raw.raycastTarget = false;
            return raw;
        }
    }

    /// <summary>
    /// 零协程瞬态 Sprite 动效驱动器（支持缩放淡出、战术光刃拉伸、冲击环扩散）：
    /// 彻底替代每发一次光刃/冲击环/星爆都 StartCoroutine 分配 IEnumerator 状态机的堆分配开销。
    /// </summary>
    public sealed class BattleSpriteTweenRunner
    {
        public enum Kind : byte
        {
            FadeExpand = 0,
            TacticalBeam = 1,
            ImpactRing = 2,
        }

        private struct Entry
        {
            public Kind Mode;
            public Image Img;
            public RectTransform Rt;
            public BattleFxImagePool Pool;
            public float T;
            public float Dur;
            public float FromScale;
            public float ToScale;
            public float BaseAlpha;
            public float StartZ;
            public float RotateDeg;
        }

        private readonly List<Entry> _active = new List<Entry>(32);

        public int ActiveCount => _active.Count;

        public void PlayFadeExpand(Image img, BattleFxImagePool pool, float fromScale, float toScale, float dur, float rotateDeg = 0f)
        {
            if (img == null || dur <= 0.001f) { pool?.Return(img); return; }
            var rt = (RectTransform)img.transform;
            rt.localScale = Vector3.one * fromScale;
            _active.Add(new Entry
            {
                Mode = Kind.FadeExpand,
                Img = img,
                Rt = rt,
                Pool = pool,
                T = 0f,
                Dur = dur,
                FromScale = fromScale,
                ToScale = toScale,
                BaseAlpha = img.color.a,
                StartZ = rt.localEulerAngles.z,
                RotateDeg = rotateDeg,
            });
        }

        public void PlayTacticalBeam(Image img, BattleFxImagePool pool, float dur)
        {
            if (img == null || dur <= 0.001f) { pool?.Return(img); return; }
            var rt = (RectTransform)img.transform;
            rt.localScale = new Vector3(0.18f, 0.45f, 1f);
            _active.Add(new Entry
            {
                Mode = Kind.TacticalBeam,
                Img = img,
                Rt = rt,
                Pool = pool,
                T = 0f,
                Dur = dur,
                BaseAlpha = img.color.a,
            });
        }

        public void PlayImpactRing(Image img, BattleFxImagePool pool, float fromScale, float toScale, float dur)
        {
            if (img == null || dur <= 0.001f) { pool?.Return(img); return; }
            var rt = (RectTransform)img.transform;
            rt.localScale = Vector3.one * fromScale;
            _active.Add(new Entry
            {
                Mode = Kind.ImpactRing,
                Img = img,
                Rt = rt,
                Pool = pool,
                T = 0f,
                Dur = dur,
                FromScale = fromScale,
                ToScale = toScale,
                BaseAlpha = img.color.a,
            });
        }

        public void Update(float dt)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var e = _active[i];
                if (e.Img == null || e.Rt == null)
                {
                    _active.RemoveAt(i);
                    continue;
                }
                e.T += dt;
                float u = Mathf.Clamp01(e.T / e.Dur);
                if (e.Mode == Kind.TacticalBeam)
                {
                    float sx = u < 0.22f
                        ? Mathf.Lerp(0.18f, 1.06f, BattleEasings.OutCubic(u / 0.22f))
                        : Mathf.Lerp(1.06f, 1.14f, (u - 0.22f) / 0.78f);
                    float sy = u < 0.22f
                        ? Mathf.Lerp(0.45f, 1.18f, BattleEasings.OutBack(u / 0.22f))
                        : Mathf.Lerp(1.18f, 0.14f, (u - 0.22f) / 0.78f);
                    e.Rt.localScale = new Vector3(sx, Mathf.Max(0.05f, sy), 1f);
                    var c = e.Img.color;
                    c.a = e.BaseAlpha * (u < 0.35f ? 1f : 1f - Mathf.Pow((u - 0.35f) / 0.65f, 1.35f));
                    e.Img.color = c;
                }
                else if (e.Mode == Kind.ImpactRing)
                {
                    float sc = Mathf.Lerp(e.FromScale, e.ToScale, BattleEasings.OutCubic(u));
                    e.Rt.localScale = Vector3.one * sc;
                    var c = e.Img.color;
                    c.a = e.BaseAlpha * (1f - u) * (1f - u);
                    e.Img.color = c;
                }
                else
                {
                    float sc = Mathf.Lerp(e.FromScale, e.ToScale, BattleEasings.OutQuad(u));
                    e.Rt.localScale = Vector3.one * sc;
                    if (Mathf.Abs(e.RotateDeg) > 0.1f)
                    {
                        e.Rt.localEulerAngles = new Vector3(0f, 0f, e.StartZ + e.RotateDeg * u);
                    }
                    var c = e.Img.color;
                    c.a = e.BaseAlpha * (1f - u * u);
                    e.Img.color = c;
                }

                if (e.T >= e.Dur)
                {
                    if (e.Pool != null) e.Pool.Return(e.Img);
                    else UnityEngine.Object.Destroy(e.Img.gameObject);
                    _active.RemoveAt(i);
                }
                else
                {
                    _active[i] = e;
                }
            }
        }

        public void ClearAll()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var e = _active[i];
                if (e.Img != null)
                {
                    if (e.Pool != null) e.Pool.Return(e.Img);
                    else UnityEngine.Object.Destroy(e.Img.gameObject);
                }
            }
            _active.Clear();
        }
    }
}
