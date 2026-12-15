using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MiraesChronicle.View
{
    /// <summary>
    /// 画面ごとのダイアログ管理と ESC の一元処理（v0.6 §9.3）。
    /// - InputField にフォーカスがある（このフレームか前のフレーム）か IME 変換中なら ESC は無視
    ///   （Legacy InputField は ESC で入力を元に戻す。画面の「戻る」は動かさない）
    /// - ダイアログがあれば一番上のダイアログの「キャンセル」
    /// - なければ OnBack
    /// </summary>
    public sealed class ModalStack : MonoBehaviour
    {
        public sealed class Dialog
        {
            public GameObject Root;
            public Action Cancel;
            public ModalStack Owner;
            public void Close() { if (Owner != null) Owner.Remove(this); }
        }

        readonly List<Dialog> stack = new List<Dialog>();
        int lastFocusFrame = -100;
        int createdFrame;
        public Action OnBack;
        public RectTransform Host;

        public int Count { get { return stack.Count; } }

        public static ModalStack Attach(RectTransform host, Action onBack)
        {
            var m = host.gameObject.AddComponent<ModalStack>();
            m.Host = host; m.OnBack = onBack;
            m.createdFrame = Time.frameCount; // 前の画面の ESC で作られた同じフレームでは反応しない
            return m;
        }

        public static bool TextInputFocused()
        {
            var es = EventSystem.current;
            var go = es != null ? es.currentSelectedGameObject : null;
            var f = go != null ? go.GetComponent<InputField>() : null;
            if (f != null && f.isFocused) return true;
            return !string.IsNullOrEmpty(Input.compositionString);
        }

        void Update()
        {
            if (TextInputFocused()) lastFocusFrame = Time.frameCount;
            if (!Input.GetKeyDown(KeyCode.Escape)) return;
            if (Time.frameCount - lastFocusFrame <= 1) return;
            if (Time.frameCount <= createdFrame) return;
            if (stack.Count > 0)
            {
                var top = stack[stack.Count - 1];
                if (top.Cancel != null) top.Cancel(); else top.Close();
                return;
            }
            if (OnBack != null) OnBack();
        }

        void Remove(Dialog d)
        {
            stack.Remove(d);
            if (d.Root != null) Destroy(d.Root);
        }

        public void CloseAll()
        {
            for (int i = stack.Count - 1; i >= 0; i--) Remove(stack[i]);
        }

        /// <summary>モーダル枠を作って積む。戻り値の Panel に中身を作る。</summary>
        public Dialog Push(string name, float w, float h, out RectTransform panel, Action cancel = null)
        {
            panel = HowToPanel.Modal(Host, name, w, h);
            var d = new Dialog { Root = panel.parent.gameObject, Owner = this };
            d.Cancel = cancel ?? (() => d.Close());
            stack.Add(d);
            return d;
        }

        public struct Choice
        {
            public string Label; public Color Color; public Action Action; public bool IsCancel;
            public Choice(string label, Color color, Action action, bool isCancel = false) { Label = label; Color = color; Action = action; IsCancel = isCancel; }
        }

        /// <summary>
        /// 確認ダイアログ。ボタンを押すとダイアログを閉じてから Action を実行する。
        /// ESC は IsCancel のボタン（無ければ単に閉じる）。危険な操作は既定（Enter）を割り当てない。
        /// </summary>
        public Dialog Confirm(string title, string body, params Choice[] choices)
        {
            RectTransform p;
            float w = Mathf.Max(760, choices.Length * 260 + 80), h = 400;
            Dialog d = null;
            Action cancel = null;
            foreach (var c in choices) if (c.IsCancel) { var a = c.Action; cancel = () => { d.Close(); if (a != null) a(); }; }
            d = Push("Confirm", w, h, out p, cancel);
            var t = UIFactory.Text(p, "Title", title, 34, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(t.rectTransform, 0, 22, w, 56);
            var b = UIFactory.Text(p, "Body", body, 24, Palette.Text, TextAnchor.UpperCenter);
            UIFactory.Place(b.rectTransform, 40, 96, w - 80, 170);
            b.supportRichText = false;
            float bw = 230, gap = 24, x0 = (w - (choices.Length * bw + (choices.Length - 1) * gap)) / 2;
            for (int i = 0; i < choices.Length; i++)
            {
                var c = choices[i];
                var btn = UIFactory.Button(p, "Choice" + i, c.Label, 24, c.Color, () => { d.Close(); if (c.Action != null) c.Action(); });
                UIFactory.Place((RectTransform)btn.transform, x0 + i * (bw + gap), h - 104, bw, 72);
            }
            return d;
        }

        /// <summary>OK だけのお知らせ。</summary>
        public Dialog Notice(string title, string body, Action onClose = null)
        {
            return Confirm(title, body, new Choice("OK", Palette.Button, onClose, true));
        }
    }

    /// <summary>画面下部に出す短いお知らせ（BattleScreen.ShowToast と同じ体験）。</summary>
    public sealed class Toast : MonoBehaviour
    {
        Text text;
        CanvasGroup group;
        float until;

        public static Toast Create(RectTransform parent, float x, float y, float w, float h)
        {
            var bg = UIFactory.Image(parent, "Toast", new Color(0.05f, 0.05f, 0.08f, 0.92f), SpriteFactory.Rounded);
            UIFactory.Place(bg.rectTransform, x, y, w, h);
            UIFactory.AddOutline(bg, Palette.Target, 2f);
            var tt = bg.gameObject.AddComponent<Toast>();
            tt.group = bg.gameObject.AddComponent<CanvasGroup>();
            tt.group.alpha = 0; tt.group.blocksRaycasts = false; tt.group.interactable = false;
            tt.text = UIFactory.Text(bg.transform, "Text", "", 26, Palette.Text);
            tt.text.supportRichText = false;
            UIFactory.Stretch(tt.text.rectTransform, 16, 4, 16, 4);
            return tt;
        }

        public string Current { get { return group != null && group.alpha > 0 ? text.text : ""; } }

        public void Show(string msg, float seconds = 1.6f)
        {
            if (string.IsNullOrEmpty(msg)) return;
            text.text = msg;
            group.alpha = 1;
            until = Time.unscaledTime + seconds;
            transform.SetAsLastSibling();
        }

        void Update()
        {
            if (group.alpha <= 0) return;
            float left = until - Time.unscaledTime;
            if (left < 0) group.alpha = Mathf.Max(0, 1 + left / 0.3f);
        }
    }
}
