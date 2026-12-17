using System.Collections.Generic;
using NUnit.Framework;
using PetTower.Gameplay;
#if UNITY_EDITOR
using PetTower.UI.Battle;
using UnityEngine;
using UnityEngine.EventSystems;
#endif

namespace PetTower.Tests
{
    public sealed class BoardDragPathTests
    {
        private readonly List<int> _steps = new List<int>();
        private readonly HashSet<int> _locks = new HashSet<int>();
        private readonly int[] _board = new int[60];

        private BoardDragPath Start(int rows = 5, int cols = 6)
        {
            _steps.Clear();
            _locks.Clear();
            for (int i = 0; i < _board.Length; i++) _board[i] = i;
            var path = new BoardDragPath(rows, cols, (r, c) => _locks.Contains(10 * r + c),
                (r, c, step) =>
                {
                    int from = 10 * r + c;
                    int to = 10 * step.TargetRow + step.TargetCol;
                    _steps.Add(to);
                    int temp = _board[from];
                    _board[from] = _board[to];
                    _board[to] = temp;
                });
            path.Begin(2, 2, 2.5f, 2.5f);
            return path;
        }

        [Test]
        public void Corner_DoesNotExchangeBeforeDiagonalEntry()
        {
            var path = Start();
            Assert.AreEqual(0, path.Move(2.90f, 2.90f));
            Assert.AreEqual(0, path.Move(3.05f, 3.05f));
            path.Move(3.15f, 3.15f);
            path.Finish();
            CollectionAssert.AreEqual(new[] { 33 }, _steps);
            Assert.AreEqual(23, _board[23]);
            Assert.AreEqual(32, _board[32]);
            Assert.AreEqual(33, _board[22]);
        }

        [Test]
        public void SamePolyline_SameExchangesAndFinalBoard()
        {
            foreach (int samples in new[] { 1, 30, 60, 120 }) CheckPolyline(samples);
        }

        private void CheckPolyline(int samples)
        {
            var path = Start(6, 7);
            for (int i = 1; i <= samples; i++)
            {
                float t = i / (float)samples;
                path.Move(2.5f + 3 * t, 2.5f + 3 * t);
            }
            for (int i = 1; i <= samples; i++) path.Move(5.5f - 5f * i / samples, 5.5f);
            for (int i = 1; i <= samples; i++) path.Move(0.5f + 2f * i / samples, 5.5f);
            path.Finish();
            CollectionAssert.AreEqual(new[] { 33, 44, 55, 54, 53, 52, 51, 50, 51, 52 }, _steps);
            Assert.AreEqual(22, _board[52]);
            Assert.AreEqual(33, _board[22]);
            Assert.AreEqual(51, _board[51]);
            Assert.AreEqual(50, _board[50]);
        }

        [Test]
        public void DiagonalOffBoard_PreservesAngleUntilTheEdge()
        {
            foreach (int samples in new[] { 1, 30, 60, 120 })
            {
                var path = Start();
                path.Begin(2, 0, 0.5f, 2.5f);
                for (int i = 1; i <= samples; i++)
                {
                    float distance = 7f * i / samples;
                    path.Move(0.5f + distance, 2.5f + distance);
                }
                path.Finish();
                CollectionAssert.AreEqual(new[] { 31, 42, 43, 44, 45 }, _steps);
            }
        }

        [Test]
        public void FastSwipe_StopsAtSealAndClampsToBoard()
        {
            var path = Start();
            _locks.Add(24);
            path.Move(6000, 2.5f);
            path.Move(-6000, 2.5f);
            path.Finish();
            CollectionAssert.AreEqual(new[] { 23, 22, 21, 20 }, _steps);
            Assert.AreEqual(24, _board[24]);
        }

        [Test]
        public void LockedNeighbors_AllowDiagonalEscapeWithoutRebound()
        {
            var path = Start();
            _locks.Add(23);
            _locks.Add(32);
            path.Move(2.98f, 2.98f);
            path.Move(3.5f, 3.5f);
            path.Finish();
            CollectionAssert.AreEqual(new[] { 33 }, _steps);
        }

        [Test]
        public void Release_FlushesOnlyLastFraction_AndNextPickupStartsClean()
        {
            var path = Start();
            Assert.AreEqual(0, path.Move(3.045f, 2.5f));
            Assert.IsTrue(path.Finish());
            Assert.IsFalse(path.Finish());
            Assert.AreEqual(0, path.Move(4.5f, 2.5f));
            path.Begin(0, 0, 0.5f, 0.5f);
            Assert.IsFalse(path.Finish());
            CollectionAssert.AreEqual(new[] { 23 }, _steps);
        }

        [Test]
        public void AdjacentCellInterior_ZeroDeadZoneOnRelease_AndZeroDeadZonePast062DuringDrag()
        {
            // 四向（右/左/下/上）高密度网格全量扫描，确保邻格内部不再存在 13.8% 斜切死区
            int[,] dirs = { { 0, 1 }, { 0, -1 }, { 1, 0 }, { -1, 0 } };
            for (int d = 0; d < 4; d++)
            {
                int dr = dirs[d, 0], dc = dirs[d, 1];
                for (int mainI = 54; mainI <= 100; mainI++)
                {
                    float main = mainI / 100f;
                    for (int crossI = -50; crossI <= 50; crossI++)
                    {
                        float cross = crossI / 100f;
                        float x = 2.5f + (dc != 0 ? dc * main : cross);
                        float y = 2.5f + (dr != 0 ? dr * main : cross);

                        // 抬手终判：邻格内部 100% 零死区
                        var fin = BoardDragMath.PickSwapTarget(2, 2, 5, 6, 1f, x, y, null, isFinalRelease: true);
                        Assert.IsTrue(fin.Found, $"抬手终判出现死区 dir=({dr},{dc}) main={main:0.00} cross={cross:0.00}");

                        // 实时拖拽：主轴深入 >= 0.62 格后 100% 零死区
                        if (mainI >= 62)
                        {
                            var live = BoardDragMath.PickSwapTarget(2, 2, 5, 6, 1f, x, y, null, isFinalRelease: false);
                            Assert.IsTrue(live.Found, $"拖拽主轴>=0.62出现死区 dir=({dr},{dc}) main={main:0.00} cross={cross:0.00}");
                        }
                    }
                }
            }
        }

        [Test]
        public void OffCenterStraightSwipes_AndThumbArcs_AlwaysSwapAdjacentOrb()
        {
            // 1. 偏下/偏上起手（偏移 ±0.38 格）纯水平直拖入右/左邻珠，必须 100% 换过去
            foreach (float yOff in new[] { -0.38f, 0.38f })
            {
                var pR = Start();
                pR.Begin(2, 2, 2.5f, 2.5f + yOff);
                pR.Move(3.15f, 2.5f + yOff); // dx = +0.65
                pR.Finish();
                CollectionAssert.AreEqual(new[] { 23 }, _steps, $"偏心 yOff={yOff} 水平右滑必须换到 (2,3)");

                var pL = Start();
                pL.Begin(2, 2, 2.5f, 2.5f + yOff);
                pL.Move(1.85f, 2.5f + yOff); // dx = -0.65
                pL.Finish();
                CollectionAssert.AreEqual(new[] { 21 }, _steps, $"偏心 yOff={yOff} 水平左滑必须换到 (2,1)");
            }

            // 2. 单手拇指自然 31° 微弧右拖至邻珠中心（dx=+0.90, dy=+0.54），旧代码必丢步，新代码必换位
            var pArc = Start();
            pArc.Move(3.40f, 3.04f);
            pArc.Finish();
            Assert.IsTrue(_steps.Count >= 1 && _steps[0] == 23, "31° 拇指弧线深入右邻珠必须优先换到 (2,3)");
        }

        [Test]
        public void CornerStraighten_AndCapacitiveReleaseRebound_NeverSwallowSwap()
        {
            // 1. 先进入窄 45° 等候角 (dx=+0.58, dy=+0.48)，再纯垂直拉正回水平 (dx=0, dy=-0.06)，不得被点积吞步
            var p1 = Start();
            p1.Move(3.08f, 2.98f);
            p1.Move(3.08f, 2.92f);
            p1.Finish();
            CollectionAssert.AreEqual(new[] { 23 }, _steps, "脱离斜切等候角后拉正方向必须立刻换到 (2,3)");

            // 2. 在窄 45° 等候角直接抬手，Finish() 终判必须结算邻格换位
            var p2 = Start();
            p2.Move(3.08f, 2.98f);
            Assert.IsTrue(p2.Finish(), "在邻格边角直接抬手必须触发终判换珠");
            CollectionAssert.AreEqual(new[] { 23 }, _steps);

            // 3. 电容屏松手瞬间 2px 反向微回弹（3.045 -> 3.035 不跨线仍回落前一次，3.07 -> 3.05 仍在邻格内）：绝不吞步
            var p3 = Start();
            p3.Move(3.07f, 2.5f);
            p3.Move(3.05f, 2.5f); // 反向 0.02 格微抖动
            p3.Finish();
            CollectionAssert.AreEqual(new[] { 23 }, _steps, "正常换珠后微回弹不得吞步也不得抖回原格");
        }

        [Test]
        public void NormalSwap_HasHysteresis_NoChatterOnMicroJitter()
        {
            var path = Start();
            path.Move(3.05f, 2.5f); // 跨过 0.54 换到 (2,3)，此时距新中心 3.5 为 -0.45（尚有 0.09 格滞回余量）
            path.Move(3.00f, 2.5f); // 轻微回抖 -0.05 格（距新中心 -0.50 < 0.54），绝不能抖回 (2,2)
            path.Move(3.06f, 2.5f);
            path.Finish();
            CollectionAssert.AreEqual(new[] { 23 }, _steps);
        }

        [Test]
        public void BattleBoardView_SourceGuard_LateUpdateWatchdogAndAlignedFloatOffset()
        {
            string dir = System.Environment.CurrentDirectory;
            string boardPath = null;
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
            {
                string cand = System.IO.Path.Combine(dir, "unity/Assets/Scripts/UI/Battle/BattleBoardView.cs");
                if (System.IO.File.Exists(cand)) { boardPath = cand; break; }
                dir = System.IO.Directory.GetParent(dir)?.FullName;
            }
            Assert.IsNotNull(boardPath, "应能定位 BattleBoardView.cs");
            string src = System.IO.File.ReadAllText(boardPath);
            Assert.IsTrue(src.Contains("private void LateUpdate()"),
                "BoardPointerSurface 抬手看门狗必须在 LateUpdate 中执行，避免同帧抢跑于 EventSystem.OnPointerUp 丢弃最终落点");
            Assert.IsFalse(src.Contains("y750 - _cellSize750 * 0.35f"),
                "浮珠上浮偏移不得为过大的 0.35 格，避免视觉越线与逻辑坐标严重脱节");
        }

#if UNITY_EDITOR
        [Test]
        public void PointerUp_ConsumesPrimaryEndpointBeforeReleaseExactlyOnce()
        {
            var go = new GameObject("DragTest");
            try
            {
                var surface = go.AddComponent<BoardPointerSurface>();
                var path = Start();
                int releases = 0;
                surface.OnMove = p => path.Move(p.x, p.y);
                surface.OnUp = () => { path.Finish(); releases++; };
                var primary = new PointerEventData(null) { pointerId = 10, position = new Vector2(2.5f, 2.5f) };
                surface.OnPointerDown(primary);
                surface.OnPointerUp(new PointerEventData(null) { pointerId = 11, position = Vector2.zero });
                Assert.AreEqual(0, releases);
                primary.position = new Vector2(5.5f, 2.5f);
                surface.OnPointerUp(primary);
                surface.OnEndDrag(primary);
                Assert.AreEqual(1, releases);
                CollectionAssert.AreEqual(new[] { 23, 24, 25 }, _steps);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
#endif
    }
}
