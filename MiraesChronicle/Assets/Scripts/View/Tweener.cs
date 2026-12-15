using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace MiraesChronicle.View
{
    /// <summary>自前の簡易トゥイーン（コルーチン）。</summary>
    public static class Tweener
    {
        public static float Speed = 1f;

        public static float EaseOut(float t) { return 1 - (1 - t) * (1 - t) * (1 - t); }
        public static float EaseInOut(float t) { return t < 0.5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2; }

        public static IEnumerator Run(float duration, Action<float> step)
        {
            float d = Mathf.Max(0.0001f, duration / Mathf.Max(0.1f, Speed));
            float t = 0;
            while (t < d)
            {
                step(Mathf.Clamp01(t / d));
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            step(1f);
        }

        public static IEnumerator Wait(float seconds)
        {
            float d = seconds / Mathf.Max(0.1f, Speed);
            float t = 0;
            while (t < d) { t += Time.unscaledDeltaTime; yield return null; }
        }

        public static IEnumerator Move(RectTransform rt, Vector2 from, Vector2 to, float duration)
        {
            return Run(duration, k => { if (rt != null) rt.anchoredPosition = Vector2.LerpUnclamped(from, to, EaseOut(k)); });
        }

        public static IEnumerator Scale(Transform tr, float from, float to, float duration)
        {
            return Run(duration, k => { if (tr != null) tr.localScale = Vector3.one * Mathf.LerpUnclamped(from, to, EaseOut(k)); });
        }

        public static IEnumerator Fade(CanvasGroup g, float from, float to, float duration)
        {
            return Run(duration, k => { if (g != null) g.alpha = Mathf.Lerp(from, to, k); });
        }

        /// <summary>Body を target 方向へ突き出して戻す（攻撃演出）。</summary>
        public static IEnumerator Lunge(RectTransform body, Vector2 worldDir, float dist, float duration)
        {
            if (body == null) yield break;
            Vector2 start = body.anchoredPosition;
            Vector2 dir = worldDir.sqrMagnitude > 0.001f ? worldDir.normalized : Vector2.up;
            yield return Run(duration * 0.45f, k => { if (body != null) body.anchoredPosition = start + dir * dist * EaseInOut(k); });
            yield return Run(duration * 0.55f, k => { if (body != null) body.anchoredPosition = start + dir * dist * (1 - EaseOut(k)); });
        }

        public static IEnumerator Shake(RectTransform body, float amount, float duration, Vector2 start)
        {
            if (body == null) yield break;
            yield return Run(duration, k =>
            {
                if (body == null) return;
                float a = amount * (1 - k);
                body.anchoredPosition = start + new Vector2(Mathf.Sin(k * 60f) * a, Mathf.Cos(k * 47f) * a * 0.5f);
            });
            if (body != null) body.anchoredPosition = start;
        }
    }

    /// <summary>コルーチン実行用の常駐 MonoBehaviour。</summary>
    public sealed class CoroutineHost : MonoBehaviour
    {
        public static CoroutineHost Instance;
        public static void Init(GameObject host) { if (Instance == null) Instance = host.AddComponent<CoroutineHost>(); }
        public static Coroutine Start(IEnumerator e) { return Instance != null ? Instance.StartCoroutine(e) : null; }
    }
}
