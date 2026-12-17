using System;

namespace PetTower.Gameplay
{
    public readonly struct SwapTargetResult
    {
        public readonly bool Found;
        public readonly int TargetRow;
        public readonly int TargetCol;
        public readonly bool IsDiagonal;
        public readonly bool IsEscape;

        public SwapTargetResult(bool found, int targetRow, int targetCol, bool isDiagonal, bool isEscape = false)
        {
            Found = found;
            TargetRow = targetRow;
            TargetCol = targetCol;
            IsDiagonal = isDiagonal;
            IsEscape = isEscape;
        }
    }

    /// <summary>
    /// 单步转珠。按轴过界，不按半径；仅在 45° 窄走廊且靠近格缝（maxAxis &lt; 0.62）时短暂等待斜切，
    /// 一旦主轴深入邻格（&gt;= 0.62）或抬手终判即刻正交换珠，彻底消除邻格内部 13.8% 死区。双封印仍可斜出。
    /// </summary>
    public static class BoardDragMath
    {
        public const float DiagonalMinAxisFrac = 0.56f;
        public const float DiagonalMinAspect = 0.72f;
        public const float DiagonalWaitMaxAxisFrac = 0.62f;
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
            Func<int, int, bool> isLocked = null,
            bool isFinalRelease = false)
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
                bool isEscape = !horizontal && !vertical;
                float threshold = isEscape ? DiagonalEscapeAxisFrac : DiagonalMinAxisFrac;
                if (minAxis >= cellSize * threshold)
                {
                    return new SwapTargetResult(true, curR + stepR, curC + stepC, isDiagonal: true, isEscape: isEscape);
                }
                // 仅在真正 45° 格缝附近（maxAxis < 0.62）且非抬手终判时短暂等待双轴入对角；
                // 主轴已深入邻格（>= 0.62）或玩家在此松手时绝不吞步，立即回落正交邻格换珠！
                if (!isFinalRelease && maxAxis < cellSize * DiagonalWaitMaxAxisFrac - 1e-5f)
                {
                    return default;
                }
            }

            // 主轴受阻时，次轴也须真实过界，不能在封印旁来回换珠（1e-5 容差防 IEEE-754 边界 1 ULP 截断）。
            float orthoThresh = cellSize * OrthoTriggerDistFrac - 1e-5f;
            bool horizFirst = absDx >= absDy;
            if (horizontal && (horizFirst || !vertical) && absDx >= orthoThresh)
                return new SwapTargetResult(true, curR, curC + stepC, isDiagonal: false);
            if (vertical && absDy >= orthoThresh)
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
