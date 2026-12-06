using System;
using System.Collections;
using UnityEngine;

namespace PetTower.Core
{
    /// <summary>
    /// 轻量协程宿主，保证 WebGL / 微信单线程环境下异步网络与延时调度安全。
    /// </summary>
    public sealed class GameCoroutineRunner : MonoBehaviour
    {
        private static GameCoroutineRunner _instance;

        public static GameCoroutineRunner Instance
        {
            get
            {
                if (_instance == null && Application.isPlaying)
                {
                    var go = new GameObject("GameCoroutineRunner");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<GameCoroutineRunner>();
                }
                return _instance;
            }
        }

        public static Coroutine Run(IEnumerator routine)
        {
            var inst = Instance;
            return inst != null ? inst.StartCoroutine(routine) : null;
        }

        public static void Stop(Coroutine c)
        {
            if (_instance != null && c != null)
            {
                _instance.StopCoroutine(c);
            }
        }

        public static Coroutine Delay(float seconds, Action action)
        {
            return Run(DelayRoutine(seconds, action));
        }

        private static IEnumerator DelayRoutine(float seconds, Action action)
        {
            if (seconds > 0f) yield return new WaitForSeconds(seconds);
            action?.Invoke();
        }
    }
}
