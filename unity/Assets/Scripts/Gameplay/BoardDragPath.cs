using System;

namespace PetTower.Gameplay
{
    /// <summary>
    /// 以格为单位沿触点折线等距取样，跨事件保留不足一步的余量。
    /// 同一条直线被系统拆成多少次 Move 都不改变判定点；抬手再补最后的短段。
    /// </summary>
    public sealed class BoardDragPath
    {
        private const double Stride = 1.0 / 32;
        private readonly int _rows, _cols;
        private readonly Func<int, int, bool> _isLocked;
        private readonly Action<int, int, SwapTargetResult> _onSwap;
        private double _pointerX, _pointerY;
        private double _x, _y, _remaining;
        private double _sampleX, _sampleY;
        private bool _active;
        private bool _escapeGuardActive;
        private int _escapeFromRow, _escapeFromCol;

        public int Row { get; private set; }
        public int Col { get; private set; }

        public BoardDragPath(int rows, int cols, Func<int, int, bool> isLocked,
            Action<int, int, SwapTargetResult> onSwap)
        {
            _rows = rows;
            _cols = cols;
            _isLocked = isLocked;
            _onSwap = onSwap;
        }

        public void Begin(int row, int col, float x, float y)
        {
            Row = row;
            Col = col;
            _pointerX = x;
            _pointerY = y;
            _x = _sampleX = Clamp(x, _cols);
            _y = _sampleY = Clamp(y, _rows);
            _remaining = Stride;
            _escapeGuardActive = false;
            _active = true;
        }

        public int Move(float x, float y)
        {
            if (!_active) return 0;
            // 先找到原始轨迹与四边的交点，再沿边走。直接钳制远端会把出界斜线压成横线。
            double dx = x - _pointerX, dy = y - _pointerY;
            double t = 0;
            int swaps = 0;
            while (t < 1)
            {
                t = Math.Min(NextEdge(_pointerX, dx, _cols, t), NextEdge(_pointerY, dy, _rows, t));
                swaps += TraceTo(Clamp(_pointerX + dx * t, _cols), Clamp(_pointerY + dy * t, _rows));
            }
            _pointerX = x;
            _pointerY = y;
            return swaps;
        }

        private static double NextEdge(double start, double delta, int size, double after)
        {
            if (delta == 0) return 1;
            double a = -start / delta, b = (size - start) / delta;
            return Math.Min(a > after && a < 1 ? a : 1, b > after && b < 1 ? b : 1);
        }

        private int TraceTo(double endX, double endY)
        {
            double dx = endX - _x, dy = endY - _y;
            double length = Math.Sqrt(dx * dx + dy * dy);
            if (!(length > 0)) return 0;

            int swaps = 0;
            for (; _remaining <= length; _remaining += Stride)
            {
                double t = _remaining / length;
                if (Sample(_x + dx * t, _y + dy * t, isFinalRelease: false)) swaps++;
            }
            _remaining -= length;
            _x = endX;
            _y = endY;
            return swaps;
        }

        public bool Finish()
        {
            if (!_active) return false;
            _active = false;
            bool any = false;
            for (int guard = 0; guard < 4; guard++)
            {
                if (!Sample(_x, _y, isFinalRelease: true)) break;
                any = true;
            }
            return any;
        }

        private bool Sample(double x, double y, bool isFinalRelease)
        {
            double dx = x - _sampleX, dy = y - _sampleY;
            _sampleX = x;
            _sampleY = y;
            if (!isFinalRelease && dx == 0 && dy == 0) return false;

            if (_escapeGuardActive &&
                Math.Abs(x - (Col + 0.5)) < 0.42 &&
                Math.Abs(y - (Row + 0.5)) < 0.42)
            {
                _escapeGuardActive = false;
            }

            var target = BoardDragMath.PickSwapTarget(Row, Col, _rows, _cols, 1f, (float)x, (float)y, _isLocked, isFinalRelease);
            if (!target.Found) return false;

            // 仅在双封印脱困（阈值 0.44 < 半格）后防立即吸回原格；
            // 正常正交/斜切换珠天然带 >=0.08 格滞回，严禁再用末段点积误杀转弯校正或抬手 1px 回弹！
            if (_escapeGuardActive && target.TargetRow == _escapeFromRow && target.TargetCol == _escapeFromCol)
            {
                if ((target.TargetCol - Col) * dx + (target.TargetRow - Row) * dy <= 0) return false;
            }

            int oldRow = Row, oldCol = Col;
            Row = target.TargetRow;
            Col = target.TargetCol;
            if (target.IsEscape)
            {
                _escapeGuardActive = true;
                _escapeFromRow = oldRow;
                _escapeFromCol = oldCol;
            }
            else
            {
                _escapeGuardActive = false;
            }
            _onSwap(oldRow, oldCol, target);
            return true;
        }

        private static double Clamp(double value, int count) => Math.Max(0, Math.Min(count, value));
    }
}
