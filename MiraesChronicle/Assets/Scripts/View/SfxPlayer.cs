using System.Collections.Generic;
using MiraesChronicle.Core.Presentation;
using UnityEngine;

namespace MiraesChronicle.View
{
    public enum Sfx { Click, Draw, Charge, Play, Attack, Damage, Destroy, Heal, Turn, Win, Lose, Error, Buff, Resonance, Reaction }

    public sealed class SfxPlayer : MonoBehaviour
    {
        const float FadeSeconds = 0.4f;
        const float BattleFadeSeconds = 0.25f; // アウト・インで計0.5秒
        float fadeSeconds = FadeSeconds;
        static SfxPlayer instance;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        AudioSource effects, music;
        string current, requested;
        float fade;

        internal static bool MusicMuted => instance.music.volume == 0f;
        internal static bool EffectsMuted => instance.effects.volume == 0f;

        public static void Init(GameObject host)
        {
            if (instance != null) return;
            instance = host.AddComponent<SfxPlayer>();
            instance.effects = host.AddComponent<AudioSource>();
            instance.music = host.AddComponent<AudioSource>();
            instance.effects.playOnAwake = instance.music.playOnAwake = false;
        }

        AudioClip Clip(string name)
        {
            if (!clips.TryGetValue(name, out var clip))
                clips[name] = clip = Resources.Load<AudioClip>("Audio/" + name);
            return clip;
        }

        public static void Play(Sfx sound)
        {
            if (instance == null || SettingsStore.Se == 0) return;
            // 納品対象外の旧通知音は鳴らさない。
            if (sound == Sfx.Turn || sound == Sfx.Error || sound == Sfx.Buff) return;
            string key = sound == Sfx.Click ? "button" : sound.ToString().ToLowerInvariant();
            var clip = instance.Clip("se_" + key);
            instance.effects.volume = SettingsStore.Se / 100f;
            if (clip != null) instance.effects.PlayOneShot(clip);
        }

        public static void Menu()
        {
            if (instance != null) instance.requested = "bgm_title";
        }

        public static void Battle(BoardMirror state, MiraesChronicle.Core.CardColor? fieldColor)
        {
            if (instance == null || state.IsOver) return;
            instance.requested = BattleMusic.Track(fieldColor, BattleMusic.ShouldPlayTrump(state));
        }

        public static void Result(int winner, int human)
        {
            if (instance == null) return;
            instance.requested = winner < 0 ? null : winner == human ? "jingle_win" : "jingle_lose";
            if (winner >= 0) Play(winner == human ? Sfx.Win : Sfx.Lose);
        }

        static bool IsFieldMusic(string key) =>
            key != null && (key.EndsWith("_normal") || key.EndsWith("_trump"));

        void Update()
        {
            effects.volume = SettingsStore.Se / 100f;
            if (current != requested)
                fadeSeconds = IsFieldMusic(current) && IsFieldMusic(requested) ? BattleFadeSeconds : FadeSeconds;
            fade = Mathf.MoveTowards(fade, current == requested ? 1f : 0f, Time.unscaledDeltaTime / fadeSeconds);
            if (current != requested && (fade == 0 || !music.isPlaying))
            {
                fade = 0;
                music.Stop();
                current = requested;
                music.clip = current == null ? null : Clip(current);
                music.loop = current != null && current.StartsWith("bgm_");
                if (music.clip != null) music.Play();
            }
            music.volume = fade * SettingsStore.Bgm / 100f;
        }
    }
}
