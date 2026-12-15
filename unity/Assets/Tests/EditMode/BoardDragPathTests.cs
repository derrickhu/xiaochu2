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
