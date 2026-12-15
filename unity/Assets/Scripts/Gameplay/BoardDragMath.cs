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
    /// 单步转珠。按轴过界，不按半径；处于斜拉走廊时等两轴都进入对角格，
    /// 避免高频采样在 (0.4, 0.4) 处抢先横移。双封印仍可斜出。
    /// </summary>
    public static class BoardDragMath
    {
        public const float DiagonalMinAxisFrac = 0.56f;
        public const float DiagonalMinAspect = 0.58f;
        public const float DiagonalEscapeAxisFrac = 0.44f;
        public const float OrthoTriggerDistFrac = 0.54f;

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
            int stepR = dy > 0f ? 1 : -1;
            int stepC = dx > 0f ? 1 : -1;
            float minAxis = Math.Min(absDx, absDy);
            float maxAxis = Math.Max(absDx, absDy);
            if (maxAxis < cellSize * DiagonalEscapeAxisFrac) return default;
            bool horizontal = IsOpen(curR, curC + stepC, rows, cols, isLocked);
            bool vertical = IsOpen(curR + stepR, curC, rows, cols, isLocked);
            if (minAxis >= maxAxis * DiagonalMinAspect &&
                IsOpen(curR + stepR, curC + stepC, rows, cols, isLocked))
            {
                float threshold = !horizontal && !vertical ? DiagonalEscapeAxisFrac : DiagonalMinAxisFrac;
                if (minAxis < cellSize * threshold) return default;
                return new SwapTargetResult(true, curR + stepR, curC + stepC, isDiagonal: true);
            }

            // 主轴受阻时，次轴也须真实过界，不能在封印旁来回换珠。
            bool horizFirst = absDx >= absDy;
            if (horizontal && (horizFirst || !vertical) && absDx >= cellSize * OrthoTriggerDistFrac)
                return new SwapTargetResult(true, curR, curC + stepC, isDiagonal: false);
            if (vertical && absDy >= cellSize * OrthoTriggerDistFrac)
                return new SwapTargetResult(true, curR + stepR, curC, isDiagonal: false);
            return default;
        }

        private static bool IsOpen(int r, int c, int rows, int cols, Func<int, int, bool> isLocked)
        {
            if (r < 0 || r >= rows || c < 0 || c >= cols) return false;
            return isLocked == null || !isLocked(r, c);
        }
    }
}
