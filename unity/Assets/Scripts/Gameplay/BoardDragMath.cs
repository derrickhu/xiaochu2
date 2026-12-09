using System;

namespace PetTower.Gameplay
{
    public readonly struct SwapTargetResult
    {
        public readonly bool Found;
        public readonly int TargetRow;
        public readonly int TargetCol;
        public readonly bool IsDiagonal;

        public SwapTargetResult(bool found, int targetRow, int targetCol, bool isDiagonal)
        {
            Found = found;
            TargetRow = targetRow;
            TargetCol = targetCol;
            IsDiagonal = isDiagonal;
        }
    }

    /// <summary>
    /// 顶级转珠 8 向（正交 + 精准斜拉走廊）换珠纯数学判定器。
    /// 严格平衡「高手稳定斜拉穿插」与「日常横竖滑珠零误触」：
    ///   1. 斜拉走廊：双轴均越过格子边角（>= 0.56 * cell）且纵横比 >= 0.58（约 30°~60° 对角扇区），直达对角邻格；
    ///   2. 正交滑位：欧氏位移 >= 0.54 * cell，优先主轴，主轴遇封印/边界时按 0.36 * cell 顺滑回退次轴；
    ///   3. 封印脱困斜拉：双正交均受阻时放宽对角脱困阈值至 0.44 * cell，彻底消除卡死滞涩感。
    /// </summary>
    public static class BoardDragMath
    {
        public const float DiagonalMinAxisFrac = 0.56f;
        public const float DiagonalMinAspect = 0.58f;
        public const float DiagonalEscapeAxisFrac = 0.44f;
        public const float OrthoTriggerDistFrac = 0.54f;
        public const float OrthoSecondaryFallbackFrac = 0.36f;

        public static SwapTargetResult PickSwapTarget(
            int curR,
            int curC,
            int rows,
            int cols,
            float cellSize,
            float x750,
            float y750,
            Func<int, int, bool> isLocked = null)
        {
            if (cellSize <= 0.01f) return default;

            float centerX = (curC + 0.5f) * cellSize;
            float centerY = (curR + 0.5f) * cellSize;
            float dx = x750 - centerX;
            float dy = y750 - centerY;
            float absDx = Math.Abs(dx);
            float absDy = Math.Abs(dy);
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);

            int stepR = dy > 0f ? 1 : -1;
            int stepC = dx > 0f ? 1 : -1;

            // 1. PAD 级 8 向斜拉精准走廊（约 30°~60° 对角切入，且双轴均跨过边角）
            float minAxis = Math.Min(absDx, absDy);
            float maxAxis = Math.Max(absDx, absDy);
            if (maxAxis > 0.001f
                && absDx >= cellSize * DiagonalMinAxisFrac
                && absDy >= cellSize * DiagonalMinAxisFrac
                && (minAxis / maxAxis) >= DiagonalMinAspect)
            {
                int dr = curR + stepR;
                int dc = curC + stepC;
                if (IsOpen(dr, dc, rows, cols, isLocked))
                {
                    return new SwapTargetResult(true, dr, dc, isDiagonal: true);
                }
            }

            // 2. 常规正交主轴滑位
            if (dist < cellSize * OrthoTriggerDistFrac) return default;

            bool horizFirst = absDx >= absDy;
            int pR = horizFirst ? curR : curR + stepR;
            int pC = horizFirst ? curC + stepC : curC;
            if (IsOpen(pR, pC, rows, cols, isLocked))
            {
                return new SwapTargetResult(true, pR, pC, isDiagonal: false);
            }

            // 3. 主轴遇封印/边界：顺滑回退次轴
            float secDisp = horizFirst ? absDy : absDx;
            if (secDisp >= cellSize * OrthoSecondaryFallbackFrac)
            {
                int sR = horizFirst ? curR + stepR : curR;
                int sC = horizFirst ? curC : curC + stepC;
                if (IsOpen(sR, sC, rows, cols, isLocked))
                {
                    return new SwapTargetResult(true, sR, sC, isDiagonal: false);
                }
            }

            // 4. 双正交均被封印/边界封死时，允许对角脱困穿越
            if (absDx >= cellSize * DiagonalEscapeAxisFrac && absDy >= cellSize * DiagonalEscapeAxisFrac)
            {
                int dr = curR + stepR;
                int dc = curC + stepC;
                if (IsOpen(dr, dc, rows, cols, isLocked))
                {
                    return new SwapTargetResult(true, dr, dc, isDiagonal: true);
                }
            }

            return default;
        }

        private static bool IsOpen(int r, int c, int rows, int cols, Func<int, int, bool> isLocked)
        {
            if (r < 0 || r >= rows || c < 0 || c >= cols) return false;
            return isLocked == null || !isLocked(r, c);
        }
    }
}
