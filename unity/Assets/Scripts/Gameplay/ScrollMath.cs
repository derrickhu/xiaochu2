using System;

namespace PetTower.Gameplay
{
    /// <summary>
    /// 全局竖向滚动保位与可见网格区间纯数学引擎（无 Unity 原生依赖，Unity 运行时与无头 NUnit 测试共享同一份实现）。
    /// </summary>
    public static class ScrollMath
    {
        /// <summary>安全裁剪竖向像素偏移（防负值 / NaN / Infinity / 内容缩短越底留白）。</summary>
        public static float ComputeClampedScrollY(float savedContentY, float contentHeight, float viewportHeight)
        {
            if (float.IsNaN(savedContentY) || float.IsInfinity(savedContentY)) return 0f;
            if (float.IsNaN(contentHeight) || float.IsInfinity(contentHeight)) return 0f;
            if (float.IsNaN(viewportHeight) || float.IsInfinity(viewportHeight)) return 0f;
            float maxScroll = Math.Max(0f, contentHeight - Math.Max(0f, viewportHeight));
            if (savedContentY <= 0f) return 0f;
            return savedContentY >= maxScroll ? maxScroll : savedContentY;
        }

        /// <summary>计算当前视口滚动位置下应优先同步实例化的网格索引区间 [startIndex, endExclusive)，消除深滚还原时的短暂空白。</summary>
        public static (int startIndex, int endExclusive) ComputeVisibleGridRange(
            float scrollY,
            float viewportHeight,
            float padTop,
            float rowHeight,
            float rowGap,
            int cols,
            int totalCount,
            int minSyncCount = 12)
        {
            if (totalCount <= 0 || cols <= 0) return (0, 0);
            float step = Math.Max(1f, rowHeight + rowGap);
            float clampedY = (float.IsNaN(scrollY) || float.IsInfinity(scrollY) || scrollY < 0f) ? 0f : scrollY;
            float viewH = Math.Max(step, (float.IsNaN(viewportHeight) || float.IsInfinity(viewportHeight)) ? step : viewportHeight);
            int totalRows = (totalCount + cols - 1) / cols;
            int rawFirstRow = (int)Math.Floor((clampedY - padTop) / step) - 1;
            int firstRow = Math.Max(0, Math.Min(Math.Max(0, totalRows - 1), rawFirstRow));
            int visRows = Math.Max(1, (int)Math.Ceiling(viewH / step) + 2);
            int lastRow = Math.Min(totalRows - 1, firstRow + visRows - 1);
            int start = firstRow * cols;
            int end = Math.Min(totalCount, (lastRow + 1) * cols);
            int minNeed = Math.Min(totalCount, Math.Max(cols, minSyncCount));
            if (end - start < minNeed)
            {
                end = Math.Min(totalCount, start + minNeed);
                if (end - start < minNeed)
                {
                    start = Math.Max(0, end - minNeed);
                }
            }
            return (start, end);
        }
    }
}
