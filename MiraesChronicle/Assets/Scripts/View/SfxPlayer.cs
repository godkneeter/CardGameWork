using System.Collections.Generic;
using UnityEngine;

namespace MiraesChronicle.View
{
    public enum Sfx { Click, Draw, Charge, Play, Attack, Damage, Destroy, Heal, Turn, Win, Lose, Error, Buff }

    /// <summary>効果音を AudioClip.Create で手続き生成して再生する（外部素材なし）。</summary>
    public sealed class SfxPlayer : MonoBehaviour
    {
        static SfxPlayer instance;
        AudioSource source;
        readonly Dictionary<Sfx, AudioClip> clips = new Dictionary<Sfx, AudioClip>();
        public static float Volume = 0.5f;
        const int Rate = 44100;

        public static void Init(GameObject host)
        {
            if (instance != null) return;
            instance = host.AddComponent<SfxPlayer>();
            instance.source = host.AddComponent<AudioSource>();
            instance.source.playOnAwake = false;
            instance.Build();
        }

        public static void Play(Sfx s)
        {
            if (instance == null) return;
            AudioClip c;
            if (instance.clips.TryGetValue(s, out c)) instance.source.PlayOneShot(c, Volume);
        }

        void Build()
        {
            clips[Sfx.Click] = Tone("click", 0.05f, t => Sine(t, 900) * Env(t, 0.05f, 0.002f));
            clips[Sfx.Draw] = Tone("draw", 0.12f, t => Noise() * 0.35f * Env(t, 0.12f, 0.01f) + Sine(t, 1400 + 2000 * t) * 0.15f * Env(t, 0.12f, 0.005f));
            clips[Sfx.Charge] = Tone("charge", 0.35f, t => (Sine(t, 300 + 900 * t) * 0.5f + Sine(t, 600 + 1800 * t) * 0.2f) * Env(t, 0.35f, 0.01f));
            clips[Sfx.Play] = Tone("play", 0.30f, t => (Noise() * 0.25f + Sine(t, 520) * 0.3f + Sine(t, 780) * 0.2f) * Env(t, 0.30f, 0.005f));
            clips[Sfx.Attack] = Tone("attack", 0.25f, t => (Sine(t, 140 - 80 * t) * 0.8f + Noise() * 0.3f) * Env(t, 0.25f, 0.003f));
            clips[Sfx.Damage] = Tone("damage", 0.18f, t => Noise() * 0.6f * Env(t, 0.18f, 0.002f) + Square(t, 110) * 0.15f * Env(t, 0.18f, 0.002f));
            clips[Sfx.Destroy] = Tone("destroy", 0.45f, t => (Square(t, 300 - 400 * t) * 0.25f + Noise() * 0.35f) * Env(t, 0.45f, 0.005f));
            clips[Sfx.Heal] = Tone("heal", 0.5f, t => (Sine(t, 880) * 0.3f + Sine(t, 1320) * 0.2f * (t > 0.12f ? 1 : 0) + Sine(t, 1760) * 0.15f * (t > 0.24f ? 1 : 0)) * Env(t, 0.5f, 0.01f));
            clips[Sfx.Buff] = Tone("buff", 0.3f, t => Sine(t, 500 + 700 * t) * 0.4f * Env(t, 0.3f, 0.01f));
            clips[Sfx.Turn] = Tone("turn", 0.45f, t => (t < 0.2f ? Sine(t, 660) : Sine(t, 990)) * 0.35f * Env(t, 0.45f, 0.01f));
            clips[Sfx.Error] = Tone("error", 0.18f, t => Square(t, 160) * 0.2f * Env(t, 0.18f, 0.005f));
            clips[Sfx.Win] = Tone("win", 1.2f, t => Arp(t, new[] { 523f, 659f, 784f, 1047f }, 0.18f) * 0.35f * Env(t, 1.2f, 0.01f));
            clips[Sfx.Lose] = Tone("lose", 1.2f, t => Arp(t, new[] { 392f, 349f, 311f, 262f }, 0.25f) * 0.35f * Env(t, 1.2f, 0.01f));
        }

        static readonly System.Random rng = new System.Random(7);
        static float Noise() { return (float)(rng.NextDouble() * 2 - 1); }
        static float Sine(float t, float f) { return Mathf.Sin(2 * Mathf.PI * f * t); }
        static float Square(float t, float f) { return Mathf.Sign(Mathf.Sin(2 * Mathf.PI * f * t)); }
        static float Env(float t, float len, float attack) { float a = Mathf.Clamp01(t / attack); float d = 1 - Mathf.Clamp01(t / len); return a * d * d; }
        static float Arp(float t, float[] notes, float step) { int i = Mathf.Min(notes.Length - 1, (int)(t / step)); return Sine(t, notes[i]) * 0.7f + Sine(t, notes[i] * 2) * 0.2f; }

        static AudioClip Tone(string name, float len, System.Func<float, float> f)
        {
            int n = (int)(Rate * len);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
