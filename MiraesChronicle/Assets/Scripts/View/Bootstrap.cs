using System;
using System.Collections;
using System.IO;
using MiraesChronicle.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MiraesChronicle.View
{
    /// <summary>
    /// 起動点。カメラ・AudioListener・EventSystem・キャンバスを実行時に生成する。
    /// シーンに Bootstrap が無い場合も RuntimeInitializeOnLoadMethod で自分を生成する（.meta 破損対策）。
    /// </summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        static bool created;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (created) return;
            if (FindAnyObjectByType<Bootstrap>() != null) return;
            new GameObject("Bootstrap (auto)").AddComponent<Bootstrap>();
        }

        void Awake()
        {
            if (created) { Destroy(gameObject); return; }
            created = true;
            Application.targetFrameRate = 60;

            var camGo = new GameObject("Main Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Bg;
            cam.cullingMask = 0;
            cam.orthographic = true;
            camGo.AddComponent<AudioListener>();
            camGo.tag = "MainCamera";

            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            SfxPlayer.Init(gameObject);
            CoroutineHost.Init(gameObject);

            var canvas = UIFactory.Canvas("MainCanvas", 0);
            var stage = UIFactory.Stage(canvas.transform, "Stage");
            ScreenRouter.Init(stage);

            var font = FontProvider.Font; // 先に解決してフォールバックを記録
            if (FontProvider.UsedFallback) Debug.LogWarning("[EnergyCharge] FONT_FALLBACK");

            bool editorAutoTest = false;
#if UNITY_EDITOR
            editorAutoTest = UnityEditor.EditorPrefs.GetBool(AutoTestRunner.EditorPrefKey, false);
            UnityEditor.EditorPrefs.SetBool(AutoTestRunner.EditorPrefKey, false);
#endif
            if (HasArg("-autotest") || editorAutoTest)
            {
                // ユーザーのデッキを汚さないよう、DeckStore に最初に触る前に保存先を差し替える（エディタ起動も含む）
                AutoTestRunner.Active = true;
                string deckDir = Path.GetFullPath(Path.Combine(AutoTestRunner.ResolveShotDir(), "UserDecks"));
                // -shotdir の指定ミスでユーザーの実データを消さないためのガード
                foreach (var f in DeckStore.UserFileCandidates())
                {
                    string ud = Path.GetFullPath(Path.GetDirectoryName(f));
                    if (string.Equals(ud.TrimEnd('\\', '/'), deckDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                    { deckDir = deckDir + "_autotest"; break; }
                }
                try
                {
                    if (Directory.Exists(deckDir))
                    {
                        // 前回の AutoTest が途中で止まり、読み取り専用のファイルが残っていても消せるように属性を戻す（v08b_code_B O-1）
                        foreach (var f in Directory.GetFiles(deckDir, "*", SearchOption.AllDirectories))
                            try { File.SetAttributes(f, FileAttributes.Normal); } catch (Exception) { }
                        Directory.Delete(deckDir, true);
                    }
                }
                catch (Exception) { }
                DeckStore.OverrideRoot = deckDir;
                gameObject.AddComponent<AutoTestRunner>();
                return;
            }
            SettingsStore.LoadSetupOnce();
            ScreenRouter.ShowTitle();
        }

        public static bool HasArg(string name)
        {
            foreach (var a in Environment.GetCommandLineArgs()) if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string ArgValue(string name, string def)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return def;
        }
    }

    /// <summary>
    /// -autotest モード: タイトルと CPU 同士の対戦を表示し、スクリーンショットと例外数を記録して終了コードで返す。
    /// 引数: -autotest [-shotdir パス] [-games N]
    /// </summary>
    public sealed class AutoTestRunner : MonoBehaviour
    {
        public const string EditorPrefKey = "EnergyCharge.AutoTestInEditor";
        /// <summary>AutoTest 実行中（終了確認を出さない、保存先を差し替え済み）。</summary>
        public static bool Active;

        public static string ResolveShotDir()
        {
            string defDir = Path.Combine(Application.persistentDataPath, "autotest");
#if UNITY_EDITOR
            defDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "logs", "autotest_editor"));
#endif
            return Bootstrap.ArgValue("-shotdir", defDir);
        }

        int errors;
        string shotDir;
        StreamWriter report;

        void Awake()
        {
            Application.logMessageReceived += OnLog;
        }

        void OnDestroy() { Application.logMessageReceived -= OnLog; }
        float startTime = -1;

        // ウォッチドッグ: 例外などで Start が止まっても必ず終了する
        void Update()
        {
            if (startTime < 0) startTime = Time.realtimeSinceStartup;
            if (Time.realtimeSinceStartup - startTime > 1200f)
            {
                try { if (report != null) { report.WriteLine("WATCHDOG timeout"); report.Close(); report = null; } } catch (Exception) { }
                try { File.WriteAllText(Path.Combine(shotDir ?? Application.persistentDataPath, "autotest_exitcode.txt"), "2"); } catch (Exception) { }
                Application.Quit(2);
            }
        }

        void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) errors++;
            if (msg.Contains("FONT_FALLBACK") || msg.Contains("表示と状態のずれ")) errors++;
            if (report != null && type != LogType.Log) report.WriteLine("[" + type + "] " + msg + "\n" + stack);
            if (type != LogType.Log && msg.Contains(SettingsStore.FileName)) settingsWarnings.Add(msg);
        }

        /// <summary>settings.txt についての警告（v0.8b の読み取り専用のテストで、1 行・接頭辞つきかを見る）。</summary>
        readonly System.Collections.Generic.List<string> settingsWarnings = new System.Collections.Generic.List<string>();

        /// <summary>AutoTest 中のアプリ全体の音量（MC-20261217-06: 一喜さんの指定で 10%）。</summary>
        public const float TestAudioVolume = 0.1f;

        IEnumerator Start()
        {
            shotDir = ResolveShotDir();
            int games;
            if (!int.TryParse(Bootstrap.ArgValue("-games", "2"), out games)) games = 2;
            if (FontProvider.UsedFallback) errors++;
            Directory.CreateDirectory(shotDir);
            report = new StreamWriter(Path.Combine(shotDir, "autotest_report.txt"), false, System.Text.Encoding.UTF8);
            report.WriteLine("AutoTest start " + DateTime.Now + " screen " + Screen.width + "x" + Screen.height);
            report.WriteLine("font: " + (FontProvider.Font != null ? FontProvider.Font.name : "null") + " fallback=" + FontProvider.UsedFallback);
            Tweener.Speed = 4f;
            // MC-20261217-06: テストで音を出すときはアプリ自身の音量を 10% にする（OS の音量は変えない。設定ファイルにも書かない）
            AudioListener.volume = TestAudioVolume;
            report.WriteLine("app audio volume (AudioListener) = " + AudioListener.volume.ToString("0.00"));

            var userFiles = SnapshotUserFiles();
            report.WriteLine("deck store (test): " + DeckStore.OverrideRoot);

            ScreenRouter.ShowTitle();
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Shot("01_title");

            // ---- v0.7b: タイトルの「クレジット」から開いて中身とスクロールを確かめる（PROPOSAL_v0.7b §9。タイトルが出ている間に行う）
            yield return CreditsTests();

            // ---- v0.6: 保存の実ファイルテスト → 一覧・編集画面 → マイデッキで 1 戦（対戦より前に置く）
            StorageTests();
            yield return DeckUiTests();

            // ---- v0.8: 属性 7 色・v1.2.0 のファイルの互換・デッキ編集のフィルタ・カード・準備画面（PROPOSAL_v0.8 §9.6）
            ColorChecks();
            FixtureTests();
            yield return V08EditTests();
            yield return CardShowcase();
            yield return SetupTests();
            yield return SevenColorBattleTests();
            yield return CrossingDraftShot();
            yield return TutorialTests();
            yield return PuzzleTests();

            // ---- CPU 同士の対戦。game0 は土×闇（ID を指定。-games 2 でも新しい属性が必ず出る: review_C T-2）
            var decks = DeckDefinitions.All;
            string earthId, darkId, mixedId;
            FindEarthDark(out earthId, out darkId, out mixedId);
            report.WriteLine("[games] earth=" + (earthId ?? "-") + " dark=" + (darkId ?? "-") + " earth+dark=" + (mixedId ?? "-"));
            Expect(earthId != null && darkId != null, "presets with Earth and Dark found");
            int totalDiscard = 0, totalReduced = 0, totalDrain = 0;
            for (int g = 0; g < games; g++)
            {
                string a, b;
                if (g == 0 && earthId != null && darkId != null) { a = earthId; b = darkId; }
                else if (g == 1 && mixedId != null) { a = mixedId; b = decks[0].Id == mixedId ? decks[1].Id : decks[0].Id; }
                else { a = decks[g % decks.Count].Id; b = decks[(g + 1) % decks.Count].Id; }
                var bs = ScreenRouter.StartAuto(a, b, 4242 + g);
                bs.CpuDelay = 0.15f;
                bool done = false;
                bs.OnGameFinished = x => done = true;
                float t0 = Time.realtimeSinceStartup;
                int shots = 0;
                float maxRow = 0, maxRight = 0; bool rowsFit = true; int measured = 0;
                while (!done && Time.realtimeSinceStartup - t0 < 240f)
                {
                    yield return new WaitForSecondsRealtime(2.5f);
                    maxRow = Mathf.Max(maxRow, bs.LastEnergyRowWidth);
                    // 両方の行を実測する（計算上の幅ではなく RectTransform の実際の位置）
                    for (int p = 0; p < 2 && !done; p++)
                    {
                        var m = bs.MeasureEnergyRow(p);
                        if (m.Children == 0) continue;
                        measured++;
                        maxRight = Mathf.Max(maxRight, m.Right);
                        if (!m.Fits) { rowsFit = false; report.WriteLine("    energy row p" + p + " overflow: " + m); }
                    }
                    if (shots < 3) { yield return Shot("game" + g + "_" + shots); shots++; }
                }
                yield return Shot("game" + g + "_end");
                var st = bs.FinalState;
                report.WriteLine("game " + g + ": " + a + " vs " + b + " over=" + (st != null && st.IsOver) + " winner=" + (st != null ? st.Winner : -9) + " turns=" + (st != null ? st.TurnNumber : 0) + " reason=" + (st != null ? st.OverReason.ToString() : "-"));
                report.WriteLine("  shown: discarded=" + bs.CountDiscarded + " sturdy=" + bs.CountReduced + " drainPlayed=" + bs.CountDrainPlayed + " fizzled=" + bs.CountFizzled + " energyRowCalc=" + maxRow.ToString("0") + " energyRowRightMeasured=" + maxRight.ToString("0"));
                totalDiscard += bs.CountDiscarded; totalReduced += bs.CountReduced; totalDrain += bs.CountDrainPlayed;
                Expect(rowsFit && (measured > 0 || done), "game " + g + ": energy rows fit the board, measured " + measured + " times (right " + maxRight.ToString("0") + " <= " + BattleScreen.BoardWidth + ")");
                if (st == null || !st.IsOver) { errors++; report.WriteLine("ERROR: game did not finish"); }
            }
            // seed（4242＋g）も CPU も決定的なので、同じビルドなら毎回同じ回数になる（review_C T-c）。
            // v0.8 のコンテナでの再現（Core・AI だけで同じ 2 戦を回した結果）: game0 土×闇 で sturdy=3・drain=2、game1 で drain=1、discard は 0。
            // discard は対戦では出ないので、SevenColorBattleTests で CardDiscarded・DamageReduced・EffectFizzled を直接流して確かめている。
            // Core・プリセット・CPU を変えて下の判定が落ちたときは、まず同じ 2 戦を dotnet で回して回数を確かめること。
            report.WriteLine("new mechanics shown in games: discard=" + totalDiscard + " sturdy=" + totalReduced + " drain=" + totalDrain);
            if (games >= 2 && earthId != null && darkId != null)
                Expect(totalReduced > 0 && totalDrain > 0, "games show 堅牢 and 吸命 (sturdy=" + totalReduced + " drain=" + totalDrain + "; discard=" + totalDiscard + " is checked by the injected events)");

            Expect(!File.Exists(SettingsPath()), "CPU vs CPU games do not write settings.txt");
            CheckUserFilesUnchanged(userFiles);
            report.WriteLine("elapsed=" + (Time.realtimeSinceStartup - startTime).ToString("0") + "s");
            report.WriteLine("errors=" + errors);
            report.Close(); report = null;
            File.WriteAllText(Path.Combine(shotDir, "autotest_exitcode.txt"), errors == 0 ? "0" : "1");
            yield return new WaitForSecondsRealtime(0.5f);
            AudioListener.volume = 1f; // エディタで続けて遊ぶときに 10% のまま残さない
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(errors == 0 ? 0 : 1);
#endif
        }

        void Expect(bool cond, string what)
        {
            report.WriteLine((cond ? "  ok   " : "  FAIL ") + what);
            if (!cond) errors++;
        }

        // ------------------------------------------------------------ クレジット画面（PROPOSAL_v0.7b §9、B-AT-1〜3・C M-7・R-4）

        /// <summary>用語説明の確認に使うカード（「軽減1」を持つデッキ用カードの先頭）。</summary>
        static string KeywordCardId()
        {
            foreach (var d in CardDatabase.All) if (d.IsDeckCard && (d.Keywords & Keyword.Sturdy) != 0) return d.Id;
            return null;
        }

        IEnumerator CreditsTests()
        {
            report.WriteLine("[credits]");
            // MC-20261215-10: タイトルのメニューは「対戦開始」「デッキ編集」「設定」の 3 つ（裁定2）。クレジットは「設定」の中に移したので、
            // 実際の導線（タイトル → 設定 → クレジット）をたどる。
            Expect(FindInCurrent("Battle") != null && FindInCurrent("MyDecks") != null && FindInCurrent("Settings") != null, "title menu has 対戦開始・デッキ編集・設定");
            var settingsBtn = FindInCurrent("Settings");
            if (settingsBtn != null) settingsBtn.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            var btn = FindInCurrent(TitleScreen.SettingsPanelPath + "/Credits");
            Expect(btn != null, "title > 設定 has the クレジット button");
            if (btn == null) yield break;
            var credBtn = btn.GetComponent<UnityEngine.UI.Button>();
            Expect(credBtn != null, "クレジット is a Button");
            if (credBtn == null) yield break;
            credBtn.onClick.Invoke(); // 実際の導線（タイトルのボタンの onClick）を通す（§9.5）
            yield return null;
            var h = CreditsPanel.Last;
            Expect(h != null && h.IsOpen && h.Body != null && h.Scroll != null, "title > クレジット opens the credits panel");
            if (h == null || !h.IsOpen) yield break;

            // レイアウトを確定させる（ContentSizeFitter は次のレイアウトで効くので 1 フレーム待つ）
            Canvas.ForceUpdateCanvases();
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(h.Content);
            yield return null;
            Canvas.ForceUpdateCanvases();
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot("23_credits_top");

            // 本文の中身（作者名・人数は直書きしない。正本は Resources/Credits.txt）
            var asset = Resources.Load<TextAsset>("Credits");
            string src = asset != null ? asset.text : null;
            string body = string.Concat(h.Parts.ConvertAll(part => part.text));
            Expect(src != null && body == src, "credits body equals Resources/Credits.txt (" + body.Length + " chars)");
            string madeBy = null;
            var iconAuthors = new System.Collections.Generic.List<string>();
            foreach (var raw in body.Split('\n'))
            {
                string l = raw.TrimEnd('\r');
                string tl = l.Trim();
                if (madeBy == null && tl.StartsWith("Icons made by ", StringComparison.Ordinal)) madeBy = tl;
                // アイコンの行: 「   - 作者 / アイコン名  URL」
                if (tl.Contains("://game-icons.net/") && tl.StartsWith("- ", StringComparison.Ordinal) && tl.IndexOf(" / ", StringComparison.Ordinal) > 2)
                {
                    string author = tl.Substring(2, tl.IndexOf(" / ", StringComparison.Ordinal) - 2).Trim();
                    if (author.Length > 0 && !iconAuthors.Contains(author)) iconAuthors.Add(author);
                }
            }
            Expect(madeBy != null, "credits have an \"Icons made by\" line");
            var notListed = new System.Collections.Generic.List<string>();
            if (madeBy != null) foreach (var a in iconAuthors) if (madeBy.IndexOf(a, StringComparison.Ordinal) < 0) notListed.Add(a);
            Expect(madeBy != null && iconAuthors.Count > 0 && notListed.Count == 0,
                "every icon author appears in the \"Icons made by\" line (" + iconAuthors.Count + " authors" + (notListed.Count > 0 ? "; missing: " + string.Join(", ", notListed.ToArray()) : "") + ")");
            Expect(body.Contains("CC BY 3.0") && body.Contains("M PLUS") && body.Contains("OFL"), "credits mention CC BY 3.0, M PLUS and OFL");
            Expect(body.Contains("Copyright 2016 The M+ Project Authors."), "credits have the M+ copyright line");

            // 表示文字がフォントにある（豆腐の検出）。空白と制御文字は除く
            var font = h.Body.font;
            var missingChars = new System.Collections.Generic.List<char>();
            int nonSpace = 0;
            foreach (char c in body)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c)) continue;
                nonSpace++;
                if (font != null && !font.HasCharacter(c) && !missingChars.Contains(c)) missingChars.Add(c);
            }
            string missText = "";
            for (int i = 0; i < missingChars.Count && i < 10; i++) missText += (i > 0 ? " " : "") + "U+" + ((int)missingChars[i]).ToString("X4");
            Expect(font != null && missingChars.Count == 0, "all credit characters are in the font (" + (font != null ? font.name : "null") + (missingChars.Count > 0 ? "; missing " + missingChars.Count + ": " + missText : "") + ")");
            int visible = 0;
            // マスク外の Text は描画が保留されるため、各ブロックを表示してから測る。
            foreach (var part in h.Parts)
            {
                float topY = -part.rectTransform.offsetMax.y;
                float range = Mathf.Max(1f, h.Content.rect.height - h.Viewport.rect.height);
                h.Scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(topY / range);
                yield return null;
                Canvas.ForceUpdateCanvases();
                visible += part.cachedTextGenerator.characterCountVisible;
            }
            Expect(visible >= nonSpace, "credit text is not cut off (visible " + visible + " >= non-space " + nonSpace + ")");
            Expect(body.Contains("Wildfire Games") && body.Contains("CC BY-SA 3.0"), "credits include audio attribution");

            // スクロールの長さ
            float contentH = h.Content.rect.height, viewH = h.Viewport.rect.height;
            Expect(contentH > viewH, "credits need scrolling (content " + contentH.ToString("0") + " > viewport " + viewH.ToString("0") + ")");

            // 末尾までスクロールし、最後の行が Viewport の内側にあること
            h.Scroll.verticalNormalizedPosition = 0f;
            yield return null;
            Canvas.ForceUpdateCanvases();
            yield return null;
            float expectY = Mathf.Max(0f, contentH - viewH);
            float y = h.Content.anchoredPosition.y;
            Expect(Mathf.Abs(y - expectY) <= 1f, "scrolled to the end (content y " + y.ToString("0.0") + " ≈ " + expectY.ToString("0.0") + ")");
            bool lastInside = false;
            string lastInfo = "no lines";
            var lastPart = h.Parts[h.Parts.Count - 1];
            var lines = lastPart.cachedTextGenerator.lines;
            if (lines.Count > 0)
            {
                var li = lines[lines.Count - 1];
                float ppu = lastPart.pixelsPerUnit > 0 ? lastPart.pixelsPerUnit : 1f;
                var brt = lastPart.rectTransform;
                // TextGenerator の座標は Text のローカル座標 × pixelsPerUnit（ピボット基準）
                Vector3 top = brt.TransformPoint(new Vector3(0f, li.topY / ppu, 0f));
                Vector3 bottom = brt.TransformPoint(new Vector3(0f, (li.topY - li.height) / ppu, 0f));
                var vc = new Vector3[4];
                h.Viewport.GetWorldCorners(vc); // 0 = 左下、1 = 左上
                Vector3 vTop = h.Viewport.InverseTransformPoint(vc[1]), vBottom = h.Viewport.InverseTransformPoint(vc[0]);
                Vector3 lTop = h.Viewport.InverseTransformPoint(top), lBottom = h.Viewport.InverseTransformPoint(bottom);
                lastInside = lBottom.y >= vBottom.y - 1f && lTop.y <= vTop.y + 1f;
                lastInfo = "line " + lines.Count + " y " + lBottom.y.ToString("0.0") + ".." + lTop.y.ToString("0.0") + " in viewport " + vBottom.y.ToString("0.0") + ".." + vTop.y.ToString("0.0");
            }
            Expect(lastInside, "after scrolling to the end the last line is inside the viewport (" + lastInfo + ")");
            yield return new WaitForSecondsRealtime(0.2f);
            yield return Shot("24_credits_end");

            // 閉じてタイトルに戻る（後の手順に影響させない）
            Click(h.Close != null ? h.Close.gameObject : null);
            yield return null;
            yield return null;
            Expect(!h.IsOpen && FindInCurrent("CreditsShade") == null && FindInCurrent(TitleScreen.SettingsPanelPath + "/Credits") != null, "closing the credits returns to the settings on the title");
            // 設定を閉じてタイトルに戻る
            var closeSettings = FindInCurrent(TitleScreen.SettingsPanelPath + "/Close");
            Click(closeSettings);
            yield return null;
            yield return null;
            Expect(FindInCurrent("SettingsShade") == null && FindInCurrent("Settings") != null, "closing the settings returns to the title");
        }

        // ------------------------------------------------------------ ユーザーファイルの保護確認

        System.Collections.Generic.List<string> SnapshotUserFiles()
        {
            var l = new System.Collections.Generic.List<string>();
            foreach (var p in DeckStore.UserFileCandidates())
            {
                string full = Path.GetFullPath(p);
                if (DeckStore.OverrideRoot != null && full.StartsWith(Path.GetFullPath(DeckStore.OverrideRoot), StringComparison.OrdinalIgnoreCase)) continue;
                l.Add(full + "|" + (File.Exists(full) ? new FileInfo(full).Length + "|" + File.GetLastWriteTimeUtc(full).Ticks : "none"));
            }
            return l;
        }

        void CheckUserFilesUnchanged(System.Collections.Generic.List<string> before)
        {
            var after = SnapshotUserFiles();
            bool same = before.Count == after.Count;
            for (int i = 0; same && i < before.Count; i++) same = before[i] == after[i];
            Expect(same, "user files unchanged (decks.txt・settings.txt, " + before.Count + " paths)");
            if (!same) { foreach (var s in before) report.WriteLine("    before " + s); foreach (var s in after) report.WriteLine("    after  " + s); }
        }

        // ------------------------------------------------------------ S-1〜S-6（保存の実ファイル）

        static string Key(System.Collections.Generic.IList<string> cards)
        {
            var l = new System.Collections.Generic.List<string>(cards); l.Sort(StringComparer.Ordinal);
            return string.Join(",", l.ToArray());
        }

        void StorageTests()
        {
            report.WriteLine("[storage]");
            try
            {
                var preset = DeckDefinitions.All[0];
                DeckStore.ResetForTest();
                DeckStore.EnsureInit();
                Expect(DeckStore.Decks.Count == 0 && !DeckStore.UsingFallback, "S-0 empty store at override dir");
                string path = DeckStore.FilePath, bak = DeckStore.BakPath, tmp = DeckStore.TmpPath;

                // S-1 初回保存（Move の経路）＋日本語名
                var d = new UserDeck { Id = DeckStore.NewId(), Name = "テスト・デッキ　壱", Cards = new System.Collections.Generic.List<string>(preset.Cards) };
                DeckStore.Upsert(d);
                Expect(File.Exists(path) && !File.Exists(bak), "S-1 first save creates decks.txt without bak");
                byte[] raw = File.ReadAllBytes(path);
                Expect(raw.Length > 3 && !(raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF), "S-1 written without BOM");
                DeckStore.ResetForTest(); DeckStore.EnsureInit();
                Expect(DeckStore.Decks.Count == 1 && DeckStore.Decks[0].Name == "テスト・デッキ　壱" && Key(DeckStore.Decks[0].Cards) == Key(preset.Cards), "S-1 reload matches (name/cards)");
                string first = File.ReadAllText(path);

                // S-2 2 回目（Replace の経路）→ bak = 1 回目
                var d2 = DeckStore.Decks[0].Clone(); d2.Name = "テスト・デッキ　弐";
                DeckStore.Upsert(d2);
                Expect(File.Exists(bak) && File.ReadAllText(bak) == first, "S-2 second save keeps previous as bak");

                // S-3 ロック中は失敗し、ファイルとメモリは変わらない
                string beforeLock = File.ReadAllText(path);
                bool threw = false;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var d3 = DeckStore.Decks[0].Clone(); d3.Name = "ロック中";
                    try { DeckStore.Upsert(d3); } catch (Exception) { threw = true; }
                }
                Expect(threw && File.ReadAllText(path) == beforeLock && !File.Exists(tmp) && DeckStore.Decks[0].Name == "テスト・デッキ　弐", "S-3 locked file: save fails, nothing changes, no tmp");

                // S-4 読み取り専用
                threw = false; Exception ex4 = null;
                File.SetAttributes(path, FileAttributes.ReadOnly);
                try { var d4 = DeckStore.Decks[0].Clone(); d4.Name = "読み取り専用"; DeckStore.Upsert(d4); } catch (Exception e) { threw = true; ex4 = e; }
                File.SetAttributes(path, FileAttributes.Normal);
                Expect(threw && File.ReadAllText(path) == beforeLock, "S-4 read-only file: save fails (" + (ex4 != null ? ex4.GetType().Name : "-") + ")");

                // S-5 予備手順の途中（Delete 直後）で落ちる → 次回起動で tmp から復旧
                DeckStore.TestForceReplaceFailure = true; DeckStore.TestFaultAfterDelete = true;
                threw = false;
                try { var d5 = DeckStore.Decks[0].Clone(); d5.Name = "途中で停止"; DeckStore.Upsert(d5); } catch (Exception) { threw = true; }
                Expect(threw && !File.Exists(path) && File.Exists(tmp), "S-5 crash after delete leaves tmp only");
                DeckStore.ResetForTest(); DeckStore.EnsureInit();
                Expect(File.Exists(path) && DeckStore.Decks.Count == 1 && DeckStore.Decks[0].Name == "途中で停止", "S-5 recovered from tmp on next load");

                // S-6 txt と tmp が両方 → tmp は .tmp.old に
                File.WriteAllText(tmp, "garbage");
                DeckStore.ResetForTest(); DeckStore.EnsureInit();
                Expect(!File.Exists(tmp) && File.Exists(tmp + ".old") && DeckStore.Decks.Count == 1, "S-6 stale tmp moved aside, data intact");

                // 壊れたファイル（Shift-JIS 相当の不正 UTF-8）→ 退避・上書きしない・bak 復元の提案
                DeckStore.Upsert(DeckStore.Decks[0].Clone()); // bak を作る
                byte[] broken = { 0x83, 0x65, 0x83, 0x58, 0x83, 0x67, 0x0A, 0x82, 0xA0 };
                File.WriteAllBytes(path, broken);
                foreach (var f in Directory.GetFiles(DeckStore.Dir, "decks.broken-*")) File.Delete(f);
                DeckStore.ResetForTest(); DeckStore.EnsureInit();
                var ev = Directory.GetFiles(DeckStore.Dir, "decks.broken-*");
                bool evacOk = ev.Length == 1 && File.ReadAllBytes(ev[0]).Length == broken.Length;
                string bakBefore = File.ReadAllText(bak);
                Expect(evacOk && !File.Exists(path) && DeckStore.Decks.Count == 0 && DeckStore.BakRestoreAvailable, "broken file evacuated (original removed), bak restore offered");
                // 「あとで」を選んで新規保存しても、正常な bak は壊れたファイルで上書きされない
                var later = new UserDeck { Id = DeckStore.NewId(), Name = "あとで", Cards = new System.Collections.Generic.List<string>() };
                DeckStore.Upsert(later);
                Expect(File.ReadAllText(bak) == bakBefore, "good bak survives a save after broken load");
                DeckStore.Delete(later.Id);
                File.WriteAllText(bak, bakBefore);
                DeckStore.RestoreFromBak();
                Expect(DeckStore.Decks.Count == 1, "restore from bak");

                // BOM 付き（メモ帳で保存）でも読める
                File.WriteAllText(path, File.ReadAllText(path), new System.Text.UTF8Encoding(true));
                DeckStore.ResetForTest(); DeckStore.EnsureInit();
                Expect(DeckStore.Decks.Count == 1 && DeckStore.Notices.Count == 0, "BOM file loads");
            }
            catch (Exception e)
            {
                errors++;
                report.WriteLine("  FAIL storage exception: " + e);
            }
            finally
            {
                try { File.SetAttributes(DeckStore.FilePath, FileAttributes.Normal); } catch (Exception) { }
            }
        }

        // ------------------------------------------------------------ 一覧・編集画面と、マイデッキでの 1 戦

        IEnumerator DeckUiTests()
        {
            report.WriteLine("[deck ui]");
            // 空の状態
            if (!ClearTestDeckDir("deck ui")) yield break;
            DeckStore.ResetForTest(); DeckStore.EnsureInit();
            var list = ScreenRouter.ShowDeckList();
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("10_decklist_empty");
            Expect(list.DeckCount == 0 && list.EmptyShown && list.ModalCount == 0, "empty list shows guidance");

            // プリセットから 1 個（リッチテキストを含む名前）
            var preset = DeckDefinitions.All[0];
            var deck = new UserDeck { Id = DeckStore.NewId(), Name = "<b>太字</b>テスト", Cards = new System.Collections.Generic.List<string>(preset.Cards) };
            DeckStore.Upsert(deck);
            list = ScreenRouter.ShowDeckList(deck.Id);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("11_decklist_one");
            Expect(list.DeckCount == 1 && list.SelectedId == deck.Id && list.BattleEnabled, "one deck: selected, battle enabled");

            // 編集画面
            var edit = ScreenRouter.ShowDeckEdit(DeckStore.Find(deck.Id).Clone(), false);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Shot("12_edit_default");
            report.WriteLine("  edit build ms=" + edit.BuildMs.ToString("0") + " visible=" + edit.VisiblePoolCount);
            // MC-20261223-01: 用語説明の吹き出しがカード（絵）に重ならない
            var tipDetail = edit.TestDetailWithTooltip(KeywordCardId());
            yield return null;
            yield return Shot("12b_edit_detail_tooltip");
            Expect(tipDetail != null && tipDetail.TooltipClear, "deck edit: the keyword tooltip is outside the card and on screen " + (tipDetail != null ? tipDetail.TooltipBox.ToString() : "(not shown)"));
            if (tipDetail != null) tipDetail.TestHideTooltip();
            Expect(edit.Count == 40 && !edit.IsDirty, "edit opens with 40 cards, not dirty");
            Expect(edit.BuildMs < 1500f, "edit build time < 1500ms");

            // 右クリックで 1 枚減らす（ExecuteEvents で実際のクリック経路を通す）
            string target = preset.Cards[0];
            var cv = edit.PoolView(target);
            var ped = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Right };
            UnityEngine.EventSystems.ExecuteEvents.Execute(cv.gameObject, ped, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("13_edit_39");
            Expect(edit.Count == 39 && edit.IsDirty, "right click removes one; dirty");

            // 左クリックで戻す → 未保存ではなくなる。40 枚から追加を続けて両方の上限を確認
            ped = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
            UnityEngine.EventSystems.ExecuteEvents.Execute(cv.gameObject, ped, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
            Expect(edit.Count == 40 && !edit.IsDirty, "left click adds back; not dirty (snapshot compare)");
            string other = null;
            foreach (var def in CardDatabase.All) if (def.IsDeckCard && !preset.Cards.Contains(def.Id)) { other = def.Id; break; }
            Expect(edit.TryAdd(other) && edit.Count == 41, "41枚目を追加できる");
            Expect(edit.TryAdd(other) && edit.TryAdd(other) && edit.TryAdd(other)
                && DeckRules.CountOf(edit.Cards, other) == 4, "同名4枚目を追加できる");
            Expect(!edit.TryAdd(other) && edit.Count == 44 && edit.ToastText == "同じカードは4枚までです",
                "同名5枚目を拒否：" + edit.ToastText);

            // 同名上限と競合しないよう、61枚目には追加可能な別のカードを使う。
            foreach (var def in CardDatabase.All)
            {
                if (edit.Count >= Rules.DeckSizeMax) break;
                if (def.IsDeckCard && DeckRules.CountOf(edit.Cards, def.Id) == 0) edit.TryAdd(def.Id);
            }
            string extra = null;
            foreach (var def in CardDatabase.All)
                if (def.IsDeckCard && DeckRules.CountOf(edit.Cards, def.Id) < Rules.MaxCopies) { extra = def.Id; break; }
            Expect(edit.Count == 60 && DeckRules.Check(edit.Cards).IsValid, "60枚で対戦できる");
            Expect(extra != null && !edit.TryAdd(extra) && edit.Count == 60 && edit.ToastText == "デッキは60枚までです",
                "61枚目を拒否：" + edit.ToastText);
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot("14_edit_full_reject");

            // マイデッキで CPU 同士 1 戦
            var spec = DeckSpec.FromUser(DeckStore.Find(deck.Id));
            var bs = ScreenRouter.StartAuto(spec, DeckSpec.FromPreset(DeckDefinitions.All[1]), 777);
            Expect(bs != null, "battle with user deck starts");
            if (bs != null)
            {
                bs.CpuDelay = 0.15f;
                bool done = false;
                bs.OnGameFinished = x => done = true;
                float t0 = Time.realtimeSinceStartup;
                while (!done && Time.realtimeSinceStartup - t0 < 240f) yield return new WaitForSecondsRealtime(1f);
                yield return Shot("game_mydeck_end");
                var st = bs.FinalState;
                Expect(st != null && st.IsOver, "user-deck game finished (turns=" + (st != null ? st.TurnNumber : 0) + ")");
            }
            Expect(!File.Exists(SettingsPath()), "auto battle with a user deck does not write settings.txt (StartAuto is not the setup screen)");
            // 不正デッキでは対戦画面を作らない
            var bad = DeckSpec.FromCards("不正", new System.Collections.Generic.List<string>(preset.Cards.GetRange(0, 39)));
            Expect(ScreenRouter.BattleBlockReason(bad) != null, "invalid deck is blocked: " + ScreenRouter.BattleBlockReason(bad));
        }

        // v1.2.0 のマイデッキのファイル（v0.8 で読めること: review_C T-5・T-d）。
        // 正本は dotnet/fixtures/decks_v120.txt（dotnet の V8-53 が読む）。ここはそれと 1 バイトも違わない写し（FixtureTests で
        // UserDeckCodec.Encode の結果とも照合する）。正本を変えたら、ここも同じ内容に直すこと。
        // 出どころ: 手書き。v1.2.0 の UserDeckCodec.Encode の書式どおりに作ったもので、実際の v1.2.0 のビルドで保存したファイルではない
        // （ID が 0123…・fedc… のような手で決めた値、保存時刻が 1764560000000 からの切りのよい値であることから判断。v0.8 の G が確認）。
        // 中身: 1 灼熱の猛進（コピー）＝火風 40 枚（v0.7 の fire_nature と同じ）、2 聖海の守り（コピー）＝水光 40 枚、3 作りかけ（9 枚）、4 マイデッキ2（0 枚）。
        public const string FixtureId1 = "3f2a9c0d1e4b4a5f8c7d6e5f4a3b2c1d", FixtureId2 = "9a8b7c6d5e4f40312a1b2c3d4e5f6a7b",
            FixtureId3 = "0123456789abcdef0123456789abcdef", FixtureId4 = "fedcba9876543210fedcba9876543210";
        public const string FixtureV120 =
            "ECD-DECKS\t1\n" +
            "deck\t" + FixtureId1 + "\t灼熱の猛進（コピー）\t1764560000000\n" +
            "card\tfire_imp\t3\n" +
            "card\tpowder_boy\t2\n" +
            "card\tflame_bolt\t3\n" +
            "card\tberserker\t2\n" +
            "card\tinferno\t1\n" +
            "card\tmercenary\t2\n" +
            "card\tlava_giant\t2\n" +
            "card\tvolcanos\t2\n" +
            "card\tsquirrel\t3\n" +
            "card\tsprout_sprite\t2\n" +
            "card\thorned_boar\t3\n" +
            "card\tgiant_growth\t2\n" +
            "card\ttreant_guard\t2\n" +
            "card\tforest_bear\t2\n" +
            "card\telder_oak\t1\n" +
            "card\tember_scout\t2\n" +
            "card\tfurnace\t1\n" +
            "card\tearth_pulse\t1\n" +
            "card\troot_keeper\t2\n" +
            "card\tharvest_spirit\t2\n" +
            "end\n" +
            "deck\t" + FixtureId2 + "\t聖海の守り（コピー）\t1764560100000\n" +
            "card\ttide_scholar\t3\n" +
            "card\twhirlpool\t2\n" +
            "card\tknowledge_spring\t2\n" +
            "card\tice_guard\t3\n" +
            "card\tmaelstrom\t2\n" +
            "card\tsea_dragon\t2\n" +
            "card\tabyss_beast\t1\n" +
            "card\thealing_prayer\t2\n" +
            "card\tsquire\t3\n" +
            "card\tlight_caller\t2\n" +
            "card\tjudgment_light\t3\n" +
            "card\twhite_knight\t2\n" +
            "card\tseraphina\t2\n" +
            "card\ttidal_cycle\t2\n" +
            "card\tdeep_sage\t2\n" +
            "card\tguiding_light\t2\n" +
            "card\tpilgrim_priest\t3\n" +
            "card\tarchive_keeper\t1\n" +
            "card\tenergy_golem\t1\n" +
            "end\n" +
            "deck\t" + FixtureId3 + "\t作りかけ\t1764560200000\n" +
            "card\tfire_imp\t3\n" +
            "card\tflame_bolt\t2\n" +
            "card\tsquirrel\t3\n" +
            "card\told_golem\t1\n" +
            "end\n" +
            "deck\t" + FixtureId4 + "\tマイデッキ2\t1764560300000\n" +
            "end\n";

        static void Click(GameObject go)
        {
            if (go == null) return;
            var ped = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
            UnityEngine.EventSystems.ExecuteEvents.Execute(go, ped, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
        }

        static GameObject FindInCurrent(string path)
        {
            var cur = ScreenRouter.Current;
            if (cur == null) return null;
            var t = cur.transform.Find(path);
            return t != null ? t.gameObject : null;
        }

        static T CurrentAs<T>() where T : Component
        {
            return ScreenRouter.Current != null ? ScreenRouter.Current.GetComponent<T>() : null;
        }

        /// <summary>単色の土・単色の闇を探す。無ければ土・闇を含むもの。mixed は土×闇の混色（無ければ null）。</summary>
        static void FindEarthDark(out string earth, out string dark, out string mixed)
        {
            earth = null; dark = null; mixed = null;
            string earthAny = null, darkAny = null;
            foreach (var d in DeckDefinitions.All)
            {
                var cs = d.Colors;
                bool hasE = cs.Contains(CardColor.Earth), hasD = cs.Contains(CardColor.Dark);
                if (d.IsMono && d.ColorA == CardColor.Earth && earth == null) earth = d.Id;
                if (d.IsMono && d.ColorA == CardColor.Dark && dark == null) dark = d.Id;
                if (hasE && earthAny == null) earthAny = d.Id;
                if (hasD && darkAny == null) darkAny = d.Id;
                if (!d.IsMono && hasE && hasD && mixed == null) mixed = d.Id;
            }
            if (earth == null) earth = earthAny;
            if (dark == null) dark = darkAny;
        }

        // ------------------------------------------------------------ v0.8 属性 7 色（A-2）と遊び方
        void ColorChecks()
        {
            report.WriteLine("[colors]");
            Expect(Rules.ColorOrder.Count == Rules.ColorCount, "ColorOrder has ColorCount (" + Rules.ColorCount + ") colors");
            int paletteFails = 0, pairs = 0;
            for (int i = 0; i < Rules.ColorOrder.Count; i++)
            {
                var c = Rules.ColorOrder[i];
                var tex = CardArtProvider.ColorIcon(c);
                Expect(tex != null && tex.name == Rules.ColorIconKey(c), "icon for " + Rules.ColorName(c) + " = " + Rules.ColorIconKey(c) + " (" + (tex != null ? tex.name : "null") + ")");
                for (int j = 0; j < i; j++)
                {
                    Color a = Palette.Of(c), b = Palette.Of(Rules.ColorOrder[j]);
                    float dist = Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
                    pairs++;
                    if (dist < 0.08f) { paletteFails++; report.WriteLine("    too close: " + Rules.ColorName(c) + " vs " + Rules.ColorName(Rules.ColorOrder[j]) + " (dist " + dist.ToString("0.000") + ")"); }
                }
            }
            Expect(paletteFails == 0 && pairs == Rules.ColorCount * (Rules.ColorCount - 1) / 2,
                "Palette.Of is distinct for all pairs (" + Rules.ColorCount + " colors, " + pairs + " pairs, " + paletteFails + " too close)");
            var all = new System.Text.StringBuilder();
            for (int i = 0; i < HowToPanel.PageCount; i++) all.Append(HowToPanel.PageText(i));
            string how = all.ToString();
            bool colorsOk = true;
            foreach (var c in Rules.ColorOrder) if (how.IndexOf(Rules.ColorName(c) + "：", StringComparison.Ordinal) < 0) colorsOk = false;
            Expect(colorsOk, "遊び方に7属性を掲載");
            foreach (var term in new[] { "残響", "反応", "チャージ", "境界融合", "交錯", "攻撃誘引", "疾風", "貫通", "吸収", "軽減1", "吸命", "手札破壊", "「対戦開始」" })
                Expect(how.Contains(term), "遊び方に掲載：" + term);
            foreach (var oldTerm in new[] { "守護", "速攻", "堅牢", "森", "炎" })
                Expect(!how.Contains(oldTerm), "遊び方から旧用語を除外：" + oldTerm);
        }

        // ------------------------------------------------------------ v1.2.0 のマイデッキのファイル（T-5）
        void FixtureTests()
        {
            report.WriteLine("[fixture v1.2.0]");
            try
            {
                var r = UserDeckCodec.Decode(FixtureV120);
                Expect(r.HeaderOk && !r.ReadOnly && !r.NeedsBackup && r.Decks.Count == 4 && r.DroppedUnknown == 0 && r.SkippedLines == 0 && r.ClampedCounts == 0, "fixture decodes (decks=" + r.Decks.Count + " droppedUnknown=" + r.DroppedUnknown + ")");
                Expect(UserDeckCodec.Encode(r.Decks) == FixtureV120, "fixture: save after load is identical to the v1.2.0 file (same check as dotnet V8-53)");
                DeckStore.ResetForTest(); DeckStore.EnsureInit();
                if (!ClearTestDeckDir("fixture")) return;
                File.WriteAllText(Path.Combine(DeckStore.Dir, DeckStore.FileName), FixtureV120, new System.Text.UTF8Encoding(false));
                DeckStore.ResetForTest(); DeckStore.EnsureInit();
                Expect(DeckStore.Decks.Count == 4 && DeckStore.Notices.Count == 0 && !DeckStore.ReadOnly, "fixture loads from OverrideRoot (decks=" + DeckStore.Decks.Count + " notices=" + DeckStore.Notices.Count + ")");
                var d1 = DeckStore.Find(FixtureId1);
                var d2 = DeckStore.Find(FixtureId2);
                var d3 = DeckStore.Find(FixtureId3);
                var d4 = DeckStore.Find(FixtureId4);
                Expect(d1 != null && d1.Name == "灼熱の猛進（コピー）" && d2 != null && d2.Name == "聖海の守り（コピー）" && d3 != null && d3.Name == "作りかけ" && d4 != null && d4.Name == "マイデッキ2",
                    "fixture names and ids kept");
                if (d1 != null)
                {
                    var c1 = DeckRules.Check(d1.Cards);
                    int sum = 0; foreach (var n in c1.ColorCounts) sum += n;
                    Expect(c1.IsValid && c1.Count == 40, "fixture deck 1: 40 cards, valid");
                    Expect(c1.ColorCounts.Length == Rules.ColorCount && sum == 40 && c1.ColorCount(CardColor.Earth) == 0 && c1.ColorCount(CardColor.Dark) == 0,
                        "fixture deck 1: ColorCounts length " + c1.ColorCounts.Length + ", sum " + sum + ", no Earth/Dark");
                    string label = DeckStatsPanel.ColorLabel(d1.Cards);
                    Expect(label == "火 × 風", "fixture deck 1 label: " + label + " (expected 火 × 風)");
                }
                if (d2 != null)
                {
                    var c2 = DeckRules.Check(d2.Cards);
                    Expect(c2.IsValid && c2.Count == 40, "fixture deck 2: 40 cards, valid");
                }
                if (d3 != null)
                {
                    var c3 = DeckRules.Check(d3.Cards);
                    Expect(!c3.IsValid && c3.Count == 9 && BattleSetupScreen.ShortReason(c3) == "9 / 40〜60 枚", "fixture deck 3: 9 cards, invalid (" + BattleSetupScreen.ShortReason(c3) + ")");
                }
                if (d4 != null) Expect(d4.Cards.Count == 0 && !DeckRules.Check(d4.Cards).IsValid, "fixture deck 4: empty, invalid");
            }
            catch (Exception e) { errors++; report.WriteLine("  FAIL fixture exception: " + e); }
        }

        /// <summary>
        /// テスト用の保存先（DeckStore.Dir）のファイルを全部消す。Dir が OverrideRoot の下にあることを確かめてから消す（review_C T-f）。
        /// 確かめられなければ消さずに FAIL を記録し、false を返す。
        /// </summary>
        bool ClearTestDeckDir(string who)
        {
            string dir = DeckStore.Dir, root = DeckStore.OverrideRoot;
            if (!IsUnder(dir, root))
            {
                Expect(false, who + ": refuse to clear deck dir outside OverrideRoot (dir=" + (dir ?? "null") + " root=" + (root ?? "null") + ")");
                return false;
            }
            try { foreach (var f in Directory.GetFiles(dir)) File.Delete(f); } catch (Exception) { }
            return true;
        }

        /// <summary>path が root と同じか、その下にあるか（区切りの位置まで見る。大文字小文字は区別しない）。</summary>
        public static bool IsUnder(string path, string root)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root)) return false;
            string p, r;
            try { p = Path.GetFullPath(path).TrimEnd('\\', '/'); r = Path.GetFullPath(root).TrimEnd('\\', '/'); }
            catch (Exception) { return false; }
            if (r.Length == 0) return false;
            if (string.Equals(p, r, StringComparison.OrdinalIgnoreCase)) return true;
            return p.Length > r.Length && p.StartsWith(r, StringComparison.OrdinalIgnoreCase) && (p[r.Length] == '\\' || p[r.Length] == '/');
        }

        /// <summary>DeckStore.Dir の中身の一覧（名前・大きさ・更新時刻）。前後で比べて「ファイルを書いていない」ことを確かめる（review_C T-e）。</summary>
        static string DirSnapshot()
        {
            var sb = new System.Text.StringBuilder();
            try
            {
                var dir = DeckStore.Dir;
                if (dir == null || !Directory.Exists(dir)) return "(none)";
                var entries = new System.Collections.Generic.List<string>();
                foreach (var f in Directory.GetFiles(dir)) { var fi = new FileInfo(f); entries.Add(fi.Name + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks); }
                foreach (var d in Directory.GetDirectories(dir)) entries.Add(Path.GetFileName(d) + "/");
                entries.Sort(StringComparer.Ordinal);
                foreach (var e in entries) sb.Append(e).Append(';');
            }
            catch (Exception e) { sb.Append("error:" + e.GetType().Name); }
            return sb.ToString();
        }

        /// <summary>
        /// 全色のカードを入れた 40 枚のデッキ。ColorOrder の各色から 2 種×2 枚（計 28 枚）を先に入れ、
        /// 残りを同名 4 枚まで（Rules.MaxCopies）で埋める。旧版は色ごとに 4 枚ずつ入れて 5 色目で 40 枚に達し、
        /// 光・闇・無が入らなかった（MC-20261216-02 の失敗6 / MC-20261216-03 B3）。
        /// </summary>
        static System.Collections.Generic.List<string> SevenColorCards()
        {
            var l = new System.Collections.Generic.List<string>();
            foreach (var c in Rules.ColorOrder)
            {
                int kinds = 0;
                foreach (var def in CardDatabase.All)
                {
                    if (!def.IsDeckCard || def.Color != c) continue;
                    for (int k = 0; k < 2 && l.Count < Rules.DeckSize; k++) l.Add(def.Id);
                    if (++kinds >= 2) break;
                }
            }
            foreach (var def in CardDatabase.All)
            {
                if (l.Count >= Rules.DeckSize) break;
                if (!def.IsDeckCard) continue;
                while (l.Count < Rules.DeckSize && DeckRules.CountOf(l, def.Id) < Rules.MaxCopies) l.Add(def.Id);
            }
            return l;
        }

        string sevenId;

        // ------------------------------------------------------------ デッキ編集のフィルタ（E-1・E-2）・統計チップ・プリセットのダイアログ（S-6）
        IEnumerator V08EditTests()
        {
            report.WriteLine("[v0.8 edit]");
            var seven = new UserDeck { Id = DeckStore.NewId(), Name = "七色テスト", Cards = SevenColorCards() };
            sevenId = seven.Id;
            try { DeckStore.Upsert(seven); } catch (Exception e) { Expect(false, "save seven-color deck: " + e.Message); }
            var edit = ScreenRouter.ShowDeckEdit(seven.Clone(), false);
            yield return new WaitForSecondsRealtime(1.0f);
            report.WriteLine("  edit build ms=" + edit.BuildMs.ToString("0") + " pool=" + edit.VisiblePoolCount);
            Expect(edit.BuildMs < 1500f, "edit build time < 1500ms with " + edit.VisiblePoolCount + " cards");
            Expect(edit.ColorFilterButtonCount == 1 + Rules.ColorCount, "color filter buttons = 1 + ColorCount (" + edit.ColorFilterButtonCount + ")");
            bool labelsOk = edit.ColorFilterLabel(0) == "全て";
            for (int i = 0; i < Rules.ColorOrder.Count && i + 1 < edit.ColorFilterButtonCount; i++) labelsOk &= edit.ColorFilterLabel(i + 1) == Rules.ColorName(Rules.ColorOrder[i]);
            Expect(labelsOk, "color filter labels follow ColorOrder");
            Expect(DeckEditScreen.ColorBtnX + Rules.ColorCount * DeckEditScreen.ColorBtnPitch + DeckEditScreen.ColorBtnW <= 990
                && DeckEditScreen.CostBtnX + 6 * DeckEditScreen.CostBtnPitch + DeckEditScreen.CostBtnW <= 990, "filter rows fit the left area (x <= 990)");
            bool chipsOk = edit.Stats.ChipCount == Rules.ColorCount;
            for (int i = 0; chipsOk && i < Rules.ColorCount; i++) chipsOk = edit.Stats.ChipColors[i] == Rules.ColorOrder[i] && edit.Stats.ChipText(i).StartsWith(Rules.ColorName(Rules.ColorOrder[i]), StringComparison.Ordinal);
            Expect(chipsOk, "stats chips: " + Rules.ColorCount + " in ColorOrder with color names");

            // 属性フィルタ: 表示の順と enum の値が違う色（土・光・闇）で、出るカードがその色を持つカードだけであること
            // （MC-20261215-05: 複合属性カードは副属性のフィルタにも出る。例：顕光の壁守は土と光、霧渡りの巫女は水と闇）
            foreach (var c in new[] { CardColor.Earth, CardColor.Light, CardColor.Dark })
            {
                edit.SetColorFilter(c);
                var vis = edit.VisiblePool();
                int expect = 0; foreach (var def in CardDatabase.All) if (def.IsDeckCard && def.HasColor(c)) expect++;
                bool only = vis.Count > 0; foreach (var def in vis) if (!def.HasColor(c)) only = false;
                Expect(only && vis.Count == expect, "filter " + Rules.ColorName(c) + ": " + vis.Count + " cards, all " + c + " (expected " + expect + ")");
                if (c == CardColor.Earth) { yield return new WaitForSecondsRealtime(0.4f); yield return Shot("16_edit_filters"); }
            }
            edit.SetColorFilter(null);

            // 検索の別名（E-b）: カードの文に無い「吸命」「手札破壊」、キーワードの新用語「軽減1」（5 枚）と
            // 旧キーワード名（守護・速攻・堅牢: MC-20261216-03 B2）で、その仕組みを持つカードが全部出る
            foreach (var q in new[] { "吸命", "手札破壊", "軽減1", "堅牢", "守護", "速攻", "攻撃誘引", "疾風" })
            {
                edit.SetSearchText(q);
                var vis = edit.VisiblePool();
                int expect = 0;
                foreach (var def in CardDatabase.All) if (def.IsDeckCard && HasMechanic(def, q)) expect++;
                bool all = vis.Count > 0; foreach (var def in vis) if (!HasMechanic(def, q)) all = false;
                Expect(all && vis.Count == expect, "search \"" + q + "\": " + vis.Count + " cards, all have it (expected " + expect + ")");
            }
            edit.SetSearchText("軽減1");
            Expect(edit.VisiblePool().Count == 5, "search \"軽減1\": " + edit.VisiblePool().Count + " cards (spec: 5)");
            edit.SetSearchText("");

            // 7 色のデッキの統計チップ（一覧）とプリセットのダイアログ
            var list = ScreenRouter.ShowDeckList(sevenId);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("18_color_chips");
            int nonZero = 0; for (int i = 0; i < list.Stats.ChipCount; i++) if (!list.Stats.ChipText(i).EndsWith(" 0", StringComparison.Ordinal)) nonZero++;
            report.WriteLine("  seven-color deck chips with cards: " + nonZero);
            list.OpenPresetPicker();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("20_preset_pick");
            Expect(list.PresetPickButtons == DeckDefinitions.All.Count && list.PresetPickBottom <= DeckListScreen.PresetPickHeight - 96,
                "preset dialog: " + list.PresetPickButtons + " buttons in 2 columns, bottom " + list.PresetPickBottom.ToString("0") + " fits");
            list.Modals.CloseAll();
        }

        static bool HasMechanic(CardDefinition d, string q)
        {
            if (q == "堅牢" || q == "軽減1") return d.Has(Keyword.Sturdy);
            if (q == "守護" || q == "攻撃誘引") return d.Has(Keyword.Guard);
            if (q == "速攻" || q == "疾風") return d.Has(Keyword.Haste);
            var kind = q == "吸命" ? EffectKind.Drain : EffectKind.Discard;
            foreach (var ef in d.Effects) if (ef.Kind == kind) return true;
            return false;
        }

        // ------------------------------------------------------------ 土・闇のカード（属性アイコン付き。炎・水と並べる: C-2）
        IEnumerator CardShowcase()
        {
            ScreenRouter.ShowTitle();
            var panel = UIFactory.Image(ScreenRouter.Stage, "Showcase", new Color(0.08f, 0.09f, 0.13f, 1f), null, true);
            UIFactory.Stretch(panel.rectTransform);
            var colors = new[] { CardColor.Earth, CardColor.Dark, CardColor.Fire, CardColor.Water };
            float y = 20;
            int made = 0, withIcon = 0;
            foreach (var c in colors)
            {
                int perRow = c == CardColor.Earth || c == CardColor.Dark ? 9 : 4;
                float x = c == CardColor.Water ? 980 : 40;   // 炎と水は同じ行に並べる
                var lbl = UIFactory.Text(panel.transform, "L" + c, Rules.ColorName(c), 26, Palette.Light(c), TextAnchor.MiddleLeft, FontStyle.Bold);
                UIFactory.Place(lbl.rectTransform, x, y, 200, 36);
                int n = 0;
                foreach (var def in CardDatabase.All)
                {
                    if (def.IsToken || def.Color != c || n >= perRow) continue;
                    var cv = CardView.Create(panel.transform, def, 0, 0, CardViewMode.Full, 180, 252);
                    UIFactory.Place(cv.Root, x + n * 200, y + 40, 180, 252);
                    made++;
                    if (cv.Body.Find("ColorIcon") != null) withIcon++;
                    n++;
                }
                if (c != CardColor.Fire) y += 300;
            }
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("17_earth_dark_cards");
            Expect(made > 0 && withIcon == made, "cards show color icon (" + withIcon + "/" + made + ")");
            UnityEngine.Object.Destroy(panel.gameObject);
        }

        // ------------------------------------------------------------ 対戦の準備画面（S-1〜S-6、T-1）と、そこから始める対戦
        IEnumerator SetupTests()
        {
            report.WriteLine("[battle setup]");
            ScreenRouter.SetupPlayer = null; ScreenRouter.SetupCpu = null;
            // v0.8b: 前の段の settings.txt を持ち越さない（B M-5-1、C T-5）。OverrideRoot の下であることを確かめてから消す
            Expect(!File.Exists(SettingsPath()), "no settings.txt before the setup tests (earlier tests never save the selection)");
            if (!ResetSettingsFile("setup")) yield break;
            ScreenRouter.ShowTitle();
            yield return new WaitForSecondsRealtime(0.3f);
            string dirBefore = DirSnapshot();   // 準備画面を開く前の保存先の中身（T-e）
            var entriesBefore = DirEntries();
            Click(FindInCurrent("Battle"));   // タイトルの「対戦する」
            yield return new WaitForSecondsRealtime(0.8f);
            var setup = CurrentAs<BattleSetupScreen>();
            Expect(setup != null, "title > 対戦する opens the setup screen");
            if (setup == null) yield break;
            var all = DeckDefinitions.All;
            Expect(setup.CpuTileCount == all.Count + 1, "CPU tiles = random + presets (" + setup.CpuTileCount + ")");
            // MC-20261217-06: CPU の一覧は左と同じ大きさのタイルの縦スクロール。「型」は属性の行の下・枠の中
            Expect(setup.CpuInfoInsideTiles, "CPU tiles: archetype row sits below the color row inside the tile");
            Expect(setup.CpuTileBottom <= setup.CpuListContentHeight, "CPU tiles are inside the scroll content (bottom " + setup.CpuTileBottom.ToString("0") + " <= " + setup.CpuListContentHeight.ToString("0") + ")");
            if (setup.CpuListContentHeight > BattleSetupScreen.ListH)
            {
                setup.ScrollCpuList(0f);
                yield return null;
                float cpuOff = setup.CpuListOffset;
                Expect(cpuOff > 0.5f, "CPU list scrolls to the bottom (offset " + cpuOff.ToString("0") + ")");
                yield return Shot("15b_setup_cpu_scrolled");
                setup.ScrollCpuList(1f);
                yield return null;
            }
            else report.WriteLine("  note CPU list fits without scrolling (content " + setup.CpuListContentHeight.ToString("0") + ")");
            Expect(setup.CurrentTab == BattleSetupScreen.TabPreset && setup.PlayerTileCount == all.Count, "preset tab lists all presets (" + setup.PlayerTileCount + ")");
            Expect(setup.PlayerKey == ScreenRouter.PresetKey(all[0].Id) && setup.CpuKey == null && setup.StartEnabled && setup.SummaryText.Contains("ランダム"),
                "defaults: first preset vs random, start enabled");
            Expect(SettingsStore.Loaded && setup.NoteText == BattleSetupScreen.NoteDefault && !setup.RestoreFallbackShown, "note says the selection is saved on start: " + setup.NoteText);
            bool monoOk = true, mixOk = true; int monos = 0;
            foreach (var d in all)
            {
                string t = setup.TileColorText(ScreenRouter.PresetKey(d.Id)) ?? "";
                if (d.IsMono) { monos++; monoOk &= !t.Contains("×") && t.Contains("単色") && !d.ColorLabel.Contains("×"); }
                else mixOk &= t.Contains("×");
            }
            Expect(monoOk && mixOk, "mono presets have no ×, mixed have × (mono=" + monos + ")");

            string earthId, darkId, mixedId;
            FindEarthDark(out earthId, out darkId, out mixedId);
            if (earthId != null) Expect(setup.SelectPlayer(ScreenRouter.PresetKey(earthId)), "select player " + earthId);
            if (darkId != null) Expect(setup.SelectCpu(darkId), "select CPU " + darkId);
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Shot("15_battle_setup");
            // MC-20261223-01: 選んだ CPU のタイルが一覧の端で見切れない（先頭から順に選んだ場合と、一番下から先頭へ戻った場合）
            Expect(setup.CpuSelectedFullyVisible, "selected CPU tile is fully visible (" + setup.CpuKey + ", offset " + setup.CpuListOffset.ToString("0") + ")");
            string keepCpu = setup.CpuKey, clipped = "";
            setup.SelectCpu(null);
            foreach (var d in all) { setup.SelectCpu(d.Id); if (!setup.CpuSelectedFullyVisible) clipped += d.Id + " "; }
            yield return null;
            yield return Shot("15c_setup_cpu_last_selected");
            setup.SelectCpu(null);
            if (!setup.CpuSelectedFullyVisible) clipped += "random ";
            Expect(clipped.Length == 0, "every CPU tile is fully visible when selected" + (clipped.Length > 0 ? " (clipped: " + clipped + ")" : ""));
            setup.SelectCpu(keepCpu);
            string pk = setup.PlayerKey, ck = setup.CpuKey;

            // 前回の選択を覚える（起動中は static）。選ぶだけではファイルを書かない（書くのは「対戦開始」の後だけ: C T-2）
            ScreenRouter.ShowTitle();
            yield return null;
            setup = ScreenRouter.ShowBattleSetup();
            yield return new WaitForSecondsRealtime(0.3f);
            Expect(setup.PlayerKey == pk && setup.CpuKey == ck, "previous selection restored (" + pk + " / " + (ck ?? "random") + ")");
            // MC-20261217-06: CPU の一覧も、前回の選択へ自動スクロールしたとき行の途中で止まらない
            float cpuListOff = setup.CpuListOffset;
            Expect(Mathf.Abs(cpuListOff - Mathf.Round(cpuListOff / BattleSetupScreen.PTilePitch) * BattleSetupScreen.PTilePitch) < 0.5f,
                "CPU list scroll is aligned to a row (offset " + cpuListOff.ToString("0") + ")");
            // MC-20261216-07: 前回の選択へ自動スクロールしても、先頭の行が途中で切れない（スクロール位置が行の間隔の倍数）
            float listOff = setup.PlayerListOffset;
            Expect(Mathf.Abs(listOff - Mathf.Round(listOff / BattleSetupScreen.PTilePitch) * BattleSetupScreen.PTilePitch) < 0.5f,
                "player list scroll is aligned to a row (offset " + listOff.ToString("0") + ")");
            string dirAfter = DirSnapshot();
            Expect(dirAfter == dirBefore, "selecting alone does not write a file (DeckStore.Dir listing unchanged before/after the setup screen)");
            if (dirAfter != dirBefore) { report.WriteLine("    before " + dirBefore); report.WriteLine("    after  " + dirAfter); }

            // マイデッキのタブ: 無効なデッキは灰色で押せない
            setup.ShowTab(BattleSetupScreen.TabMyDeck);
            yield return null;
            Expect(setup.PlayerTileCount == DeckStore.Decks.Count, "my-deck tab lists all user decks (" + setup.PlayerTileCount + ")");
            Expect(!setup.TileInteractable(ScreenRouter.UserKey(FixtureId3)) && !setup.SelectPlayer(ScreenRouter.UserKey(FixtureId3)) && setup.PlayerKey == pk,
                "invalid user deck tile is disabled and cannot be selected");

            // マイデッキ一覧 →「このデッキで対戦」→ 準備画面（そのデッキを選んだ状態）
            ScreenRouter.ShowDeckList(FixtureId1);
            yield return new WaitForSecondsRealtime(0.5f);
            Click(FindInCurrent("Summary/Battle"));
            yield return new WaitForSecondsRealtime(0.8f);
            setup = CurrentAs<BattleSetupScreen>();
            Expect(setup != null && setup.PlayerKey == ScreenRouter.UserKey(FixtureId1) && setup.CurrentTab == BattleSetupScreen.TabMyDeck && setup.CpuKey == ck,
                "deck list > このデッキで対戦 opens setup with that deck (CPU kept)");
            yield return Shot("19_setup_mydeck");
            if (setup == null) yield break;
            Expect(DirSnapshot() == dirBefore, "still no file before 対戦開始");

            // 準備画面から対戦（人間の操作画面）→ 戻ると準備画面（選択はそのまま）→ 戻ると一覧
            Expect(setup.StartBattle(), "start battle from setup");
            yield return new WaitForSecondsRealtime(3.5f);
            yield return Shot("human_start");
            var bs = CurrentAs<BattleScreen>();
            Expect(bs != null && ScreenRouter.Return == ReturnTo.BattleSetup && bs.PlayerDeck != null && bs.PlayerDeck.UserDeckId == FixtureId1
                && bs.CpuDeck != null && (ck == null || bs.CpuDeck.PresetId == ck), "battle uses the chosen decks, returns to setup");
            Expect(bs != null && bs.PlayerDeck != null && bs.FieldColor.HasValue
                && bs.UsesBackgroundArt && bs.BackgroundTheme == bs.FieldColor.Value
                && bs.FieldColor == MiraesChronicle.Core.Presentation.BattleField.MainColor(bs.PlayerDeck.Cards),
                "対戦準備から自分のデッキの主属性を舞台に反映");
            // 対戦開始の後: 増えたのは settings.txt だけ（decks.txt 不変、settings.bak・tmp 無し）、中身は文字列で確かめる（B M-5-3、C T-2）
            string diff = DirDiff(entriesBefore, DirEntries());
            Expect(diff == "+" + SettingsStore.FileName, "after 対戦開始 only settings.txt is added (diff: " + diff + ")");
            string expected1 = SettingsCodec.HeaderComment + "\nversion=1\nsetup.player=" + ScreenRouter.UserKey(FixtureId1) + "\nsetup.cpu=" + (ck ?? "") + "\n";
            Expect(ReadSettingsRaw() == expected1, "settings.txt content (no BOM, LF): " + Escape(ReadSettingsRaw()));
            ScreenRouter.GoBack();
            yield return new WaitForSecondsRealtime(0.5f);
            setup = CurrentAs<BattleSetupScreen>();
            Expect(setup != null && setup.PlayerKey == ScreenRouter.UserKey(FixtureId1), "back from battle shows setup with the same selection");
            Expect(DirDiff(entriesBefore, DirEntries()) == "+" + SettingsStore.FileName, "back from battle does not write again");
            Click(FindInCurrent("Back"));
            yield return new WaitForSecondsRealtime(0.5f);
            Expect(CurrentAs<DeckListScreen>() != null, "setup back button returns to the deck list");

            yield return SettingsFileTests(pk, ck, earthId, darkId, mixedId);
            // 次の段（七色テスト・CPU 同士）に持ち越さない（C T-5）
            // 同名差し替え時に再生時間の変更・収録漏れを検出する。
            void CheckClip(string key, float seconds)
            {
                var clip = Resources.Load<AudioClip>("Audio/" + key);
                Expect(clip != null && Mathf.Abs(clip.length - seconds) < 0.01f, key + " の長さ " + seconds + "秒");
            }
            CheckClip("bgm_title", 45); CheckClip("bgm_battle", 45); CheckClip("bgm_battle_climax", 45);
            CheckClip("SE/se_draw", 0.214f); // MC-20261217-06: カードを引く擦過音に作り直し
            CheckClip("SE/se_play", 0.094f);
            CheckClip("SE/se_charge", 0.680f);
            CheckClip("SE/se_resonance", 1.200f);
            CheckClip("SE/se_reaction", 0.850f);
            CheckClip("SE/se_attack", 0.278f);
            CheckClip("SE/se_damage", 0.400f);
            CheckClip("SE/se_destroy", 1.450f);
            CheckClip("SE/se_heal", 0.950f);
            CheckClip("SE/se_button", 0.140f);
            CheckClip("SE/se_win", 0.900f);
            CheckClip("SE/se_lose", 0.850f);
            CheckClip("jingle_win", 3.107f);
            CheckClip("jingle_lose", 3.107f);
            CheckClip("SE/se_turn", 0.260f);
            CheckClip("SE/se_error", 0.260f);
            CheckClip("SE/se_buff", 0.750f);
            CheckClip("SE/se_fusion", 1.000f);
            CheckClip("SE/se_trump", 0.983f);
            CheckClip("SE/se_reaction_fire", 0.860f);
            CheckClip("SE/se_reaction_water", 0.940f);
            CheckClip("SE/se_reaction_wind", 0.880f);
            CheckClip("SE/se_reaction_earth", 0.358f);
            CheckClip("SE/se_reaction_light", 0.940f);
            CheckClip("SE/se_reaction_dark", 0.980f);
            CheckClip("SE/se_reaction_none", 0.860f);
            if (!ResetSettingsFile("audio")) yield break;
            Expect(SettingsStore.SaveVolume(SettingsCodec.KeyBgm, 0) && SettingsStore.SaveVolume(SettingsCodec.KeySe, 80), "音量保存");
            SettingsStore.ResetForTest();
            SettingsStore.LoadSetupOnce();
            yield return null;
            Expect(SettingsStore.Bgm == 0 && SettingsStore.Se == 80 && SfxPlayer.MusicMuted, "再起動相当のBGM消音");
            Expect(SettingsStore.SaveVolume(SettingsCodec.KeySe, 0), "効果音保存");
            SettingsStore.ResetForTest();
            SettingsStore.LoadSetupOnce();
            yield return null;
            Expect(SettingsStore.Se == 0 && SfxPlayer.EffectsMuted, "再起動相当の効果音消音");
            // MC-20261217-06: 相手（CPU）の速さ。既定は通常（間あり）、保存して読み直すと高速、通常へ戻せる
            if (!ResetSettingsFile("cpu pace")) yield break;
            SettingsStore.ResetForTest();
            SettingsStore.LoadSetupOnce();
            Expect(!SettingsStore.CpuFast, "相手の速さの既定は通常");
            Expect(SettingsStore.SaveCpuPace(true), "相手の速さ（高速）の保存");
            SettingsStore.ResetForTest();
            SettingsStore.LoadSetupOnce();
            Expect(SettingsStore.CpuFast && ReadSettingsRaw().Contains(SettingsCodec.KeyCpuPace + "=" + SettingsCodec.CpuPaceFast), "再起動相当で相手の速さ（高速）が残る");
            Expect(SettingsStore.SaveCpuPace(false) && !SettingsStore.CpuFast, "相手の速さを通常へ戻す");
            // MC-20261223-02: CPU の強さ。既定は普通。選ぶだけでは書かず、対戦開始で対戦と settings.txt に反映し、起動し直しても戻る
            if (!ResetSettingsFile("cpu level")) yield break;
            var lvSetup = OpenSetupFresh();
            yield return new WaitForSecondsRealtime(0.3f);
            Expect(lvSetup.SelectedLevel == CpuLevel.Normal && lvSetup.SummaryText.Contains("強さ：普通"), "CPU の強さの既定は普通");
            foreach (var level in new[] { CpuLevel.Strong, CpuLevel.Weak })
            {
                Click(FindInCurrent("Level_" + level));
                yield return null;
                string label = "強さ：" + CpuLevels.Name(level);
                Expect(lvSetup.SelectedLevel == level && lvSetup.SummaryText.Contains(label), "ボタンで CPU の強さを選ぶ（" + label + "）");
                string before = File.Exists(SettingsPath()) ? ReadSettingsRaw() : "";
                Expect(!before.Contains(SettingsCodec.KeyCpuLevel + "=" + SettingsCodec.EncodeCpuLevel(level)), "選ぶだけでは強さを保存しない");
                if (level == CpuLevel.Strong) yield return Shot("15d_setup_cpu_level");
                Expect(lvSetup.StartBattle(), "強さを選んで対戦開始（" + label + "）");
                yield return new WaitForSecondsRealtime(1.0f);
                var lvBattle = CurrentAs<BattleScreen>();
                Expect(lvBattle != null && lvBattle.ActiveCpuLevel == level, "対戦の CPU に強さが反映される（" + label + "）");
                Expect(ReadSettingsRaw().Contains(SettingsCodec.KeyCpuLevel + "=" + SettingsCodec.EncodeCpuLevel(level) + "\n"), "強さが settings.txt に残る（" + label + "）");
                lvSetup = OpenSetupFresh();
                yield return new WaitForSecondsRealtime(0.3f);
                Expect(lvSetup.SelectedLevel == level, "再起動相当で CPU の強さが戻る（" + label + "）");
            }
            ScreenRouter.SetupPlayer = null; ScreenRouter.SetupCpu = null; ScreenRouter.SetupLevel = CpuLevels.Default;
            ScreenRouter.ShowTitle();
            yield return null;
            ResetSettingsFile("setup end");
        }

        // ------------------------------------------------------------ v0.8b: settings.txt（PROPOSAL_v0.8b §5 §2、B M-5、C T-1〜T-4）
        IEnumerator SettingsFileTests(string pk, string ck, string earthId, string darkId, string mixedId)
        {
            report.WriteLine("[settings.txt]");
            var all = DeckDefinitions.All;
            string def = ScreenRouter.PresetKey(all[0].Id);
            int errorsBefore = errors;

            // 復元: 起動し直しと同じ状態（static を捨て、読み込み済みのフラグも戻す）→ ファイルの値が戻る（C T-1）
            var setup = OpenSetupFresh();
            Expect(setup.PlayerKey == ScreenRouter.UserKey(FixtureId1) && setup.CpuKey == ck && setup.CurrentTab == BattleSetupScreen.TabMyDeck,
                "restore from file after ResetForTest (" + setup.PlayerKey + " / " + (setup.CpuKey ?? "random") + ")");
            yield return null;
            // 対照: ファイルを消すと既定
            ResetSettingsFile("control");
            setup = OpenSetupFresh();
            Expect(setup.PlayerKey == def && setup.CpuKey == null, "control: no file -> defaults (" + setup.PlayerKey + " / " + (setup.CpuKey ?? "random") + ")");
            yield return null;

            // 手で書いた別の組み合わせ（BOM 付き・CRLF・コメント・知らないキー・形の悪い行）が戻る
            string handPlayer = ScreenRouter.PresetKey(mixedId ?? all[1].Id), handCpu = earthId ?? all[2].Id;
            string hand = "# hand written\r\nfoo.bar = baz=1\r\nsetup.player=" + handPlayer + "\r\n  setup.cpu =  " + handCpu + "  \r\ngarbage line without equals\r\nbad key!=x\r\nversion=1\r\n";
            WriteSettingsBytes(Concat(new byte[] { 0xEF, 0xBB, 0xBF }, System.Text.Encoding.UTF8.GetBytes(hand)));
            setup = OpenSetupFresh();
            Expect(setup.PlayerKey == handPlayer && setup.CpuKey == handCpu, "hand-written file with BOM and CRLF is restored (" + setup.PlayerKey + " / " + (setup.CpuKey ?? "random") + ")");
            // ランダムにして保存 → 知らないキーは 1 回だけ残り、形の悪い行は消え、BOM なし・LF
            setup.SelectCpu(null);
            Expect(setup.StartBattle(), "start battle (CPU random) from the restored selection");
            yield return new WaitForSecondsRealtime(1.0f);
            string raw = ReadSettingsRaw();
            byte[] rawBytes = File.ReadAllBytes(SettingsPath());
            string expectedHand = "# hand written\nfoo.bar=baz=1\nsetup.player=" + handPlayer + "\nsetup.cpu=\nversion=1\n";
            Expect(raw == expectedHand, "write-back keeps comment and unknown key once, drops malformed lines: " + Escape(raw));
            Expect(rawBytes.Length > 3 && rawBytes[0] != 0xEF && raw.IndexOf('\r') < 0, "write-back has no BOM and LF only");
            // 既にあるファイルの置き換え（File.Replace の経路）でも退避と一時ファイルが残らない（v08b_code_C C-1）
            string sdir = Path.GetDirectoryName(SettingsPath());
            Expect(!File.Exists(Path.Combine(sdir, "settings.bak")) && !File.Exists(SettingsPath() + ".tmp"), "replace of an existing settings.txt leaves no settings.bak / settings.txt.tmp");
            ScreenRouter.GoBack();
            yield return new WaitForSecondsRealtime(0.5f);
            // ランダムの往復（前の CPU に戻らない: C U-2 (b)）
            setup = OpenSetupFresh();
            Expect(setup.PlayerKey == handPlayer && setup.CpuKey == null, "random CPU round trip (" + setup.PlayerKey + " / " + (setup.CpuKey ?? "random") + ")");
            yield return null;

            // マイデッキ一覧の「このデッキで対戦」から最初に入っても CPU が戻る（B M-1 の 2、C U-2 (a)）
            string cpuForList = darkId ?? all[3].Id;
            WriteSettingsText("version=1\nsetup.player=" + def + "\nsetup.cpu=" + cpuForList + "\n");
            ScreenRouter.SetupPlayer = null; ScreenRouter.SetupCpu = null; SettingsStore.ResetForTest();
            ScreenRouter.ShowDeckList(FixtureId2);
            yield return new WaitForSecondsRealtime(0.5f);
            Click(FindInCurrent("Summary/Battle"));
            yield return new WaitForSecondsRealtime(0.5f);
            setup = CurrentAs<BattleSetupScreen>();
            Expect(setup != null && setup.PlayerKey == ScreenRouter.UserKey(FixtureId2) && setup.CpuKey == cpuForList,
                "first open via deck list > このデッキで対戦: player = that deck, CPU from file (" + (setup != null ? setup.PlayerKey + " / " + (setup.CpuKey ?? "random") : "null") + ")");

            // 壊れたファイル・無効な値（1 件ずつ。C T-4）。期待値は (自分, CPU)。null は既定（先頭のプリセット／ランダム）
            string valid = ScreenRouter.PresetKey(all[all.Count - 1].Id), validCpu = all[1].Id;
            var cases = new System.Collections.Generic.List<object[]>
            {
                new object[] { "invalid UTF-8", Concat(System.Text.Encoding.UTF8.GetBytes("setup.player=" + valid + "\nsetup.cpu=" + validCpu + "\n"), new byte[] { 0x83, 0x65, 0x83, 0x58, 0x0A }), null, null },
                new object[] { "random garbage", System.Text.Encoding.UTF8.GetBytes("qwe rty\n\u0001\u0002 zz\n=== \n[section]\n"), null, null },
                new object[] { "empty file", new byte[0], null, null },
                new object[] { "comments only", System.Text.Encoding.UTF8.GetBytes("# a\n# b\n"), null, null },
                new object[] { "unknown keys only", System.Text.Encoding.UTF8.GetBytes("foo=1\nbar.baz=2\nnoequals\n"), null, null },
                new object[] { "user deck that does not exist", S("setup.player=user:00000000000000000000000000000000\nsetup.cpu=" + validCpu + "\n"), null, validCpu },
                new object[] { "invalid user deck (9 cards)", S("setup.player=" + ScreenRouter.UserKey(FixtureId3) + "\nsetup.cpu=" + validCpu + "\n"), null, validCpu },
                new object[] { "player foo", S("setup.player=foo\nsetup.cpu=" + validCpu + "\n"), null, validCpu },
                new object[] { "CPU id that does not exist", S("setup.player=" + valid + "\nsetup.cpu=no_such_deck\n"), valid, null },
                new object[] { "CPU user deck", S("setup.player=" + valid + "\nsetup.cpu=" + ScreenRouter.UserKey(FixtureId1) + "\n"), valid, null },
                new object[] { "duplicate keys (last wins)", S("setup.player=foo\nsetup.cpu=bar\nsetup.player=" + valid + "\nsetup.cpu=" + validCpu + "\n"), valid, validCpu },
                new object[] { "over 64KB", S(new string('#', SettingsCodec.MaxBytes) + "\nsetup.player=" + valid + "\nsetup.cpu=" + validCpu + "\n"), null, null },
            };
            foreach (var c in cases)
            {
                WriteSettingsBytes((byte[])c[1]);
                int e0 = errors;
                setup = OpenSetupFresh();
                string ep = (string)c[2] ?? def, ec = (string)c[3];
                Expect(setup.PlayerKey == ep && setup.CpuKey == ec && errors == e0,
                    "settings case \"" + c[0] + "\": " + setup.PlayerKey + " / " + (setup.CpuKey ?? "random") + " (expected " + ep + " / " + (ec ?? "random") + ")");
                yield return null;
            }
            // 保存していたマイデッキが無くなった: 下の注記で知らせる（A U-1）
            WriteSettingsText("setup.player=user:00000000000000000000000000000000\n");
            setup = OpenSetupFresh();
            Expect(setup.RestoreFallbackShown && setup.NoteText.Contains("前回のデッキが使えない"), "missing saved deck is noted: " + setup.NoteText);
            yield return Shot("22_setup_restore_fallback");

            // version=2: 読むが保存しない（B R-3）
            string v2 = "version=2\nsetup.player=" + valid + "\nsetup.cpu=" + validCpu + "\nfuture.key=1\n";
            WriteSettingsText(v2);
            setup = OpenSetupFresh();
            Expect(setup.PlayerKey == valid && setup.CpuKey == validCpu, "version=2: known keys are read (" + setup.PlayerKey + " / " + (setup.CpuKey ?? "random") + ")");
            setup.SelectCpu(null);
            Expect(setup.StartBattle(), "version=2: battle starts");
            yield return new WaitForSecondsRealtime(1.0f);
            Expect(ReadSettingsRaw() == v2 && !SettingsStore.LastSaveWrote, "version=2: file is not rewritten");
            ScreenRouter.GoBack();
            yield return new WaitForSecondsRealtime(0.5f);

            // 同じ値なら書かない（B R-4）
            WriteSettingsText("version=1\nsetup.player=" + valid + "\nsetup.cpu=" + validCpu + "\n# keep\n");
            File.SetLastWriteTimeUtc(SettingsPath(), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            setup = OpenSetupFresh();
            Expect(setup.StartBattle(), "same selection: battle starts");
            yield return new WaitForSecondsRealtime(1.0f);
            Expect(!SettingsStore.LastSaveWrote && File.GetLastWriteTimeUtc(SettingsPath()).Year == 2020, "same selection: settings.txt is not rewritten");
            ScreenRouter.GoBack();
            yield return new WaitForSecondsRealtime(0.5f);
            Expect(errors == errorsBefore, "no error/exception logs in the settings cases");

            // 読み取り専用: 対戦は始まり、例外の行は無い。中身が変わらないことは Windows だけで確かめる（B M-5-5、C T-3）
            string roText = "version=1\nsetup.player=" + def + "\nsetup.cpu=\n";
            WriteSettingsText(roText);
            setup = OpenSetupFresh();
            string roPlayer = ScreenRouter.PresetKey(earthId ?? all[1].Id), roCpu = darkId ?? all[2].Id;
            setup.SelectPlayer(roPlayer); setup.SelectCpu(roCpu);
            string path = SettingsPath();
            int w0 = settingsWarnings.Count, e1 = errors;
            File.SetAttributes(path, FileAttributes.ReadOnly);
            try
            {
                bool started = setup.StartBattle();
                yield return new WaitForSecondsRealtime(1.0f);
                bool windows = Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;
                Expect(started && CurrentAs<BattleScreen>() != null && errors == e1, "read-only settings.txt: battle starts, no error logs");
                Expect(!File.Exists(path + SettingsStore.TmpSuffix), "read-only settings.txt: no tmp left");
                bool oneLine = true;
                for (int i = w0; i < settingsWarnings.Count; i++) oneLine &= settingsWarnings[i].StartsWith("[EnergyCharge]", StringComparison.Ordinal) && settingsWarnings[i].IndexOf('\n') < 0;
                Expect(oneLine && settingsWarnings.Count - w0 <= 1, "read-only settings.txt: at most one warning line, prefixed [EnergyCharge] (" + (settingsWarnings.Count - w0) + ")");
                if (windows)
                {
                    Expect(File.ReadAllText(path) == roText && !SettingsStore.LastSaveWrote && settingsWarnings.Count - w0 == 1, "read-only settings.txt (Windows): content unchanged, one warning");
                }
                else report.WriteLine("  note read-only content check skipped (not Windows: rename ignores the attribute; wrote=" + SettingsStore.LastSaveWrote + ")");
                ScreenRouter.GoBack();
                yield return new WaitForSecondsRealtime(0.5f);
                setup = CurrentAs<BattleSetupScreen>();
                Expect(setup != null && setup.PlayerKey == roPlayer && setup.CpuKey == roCpu, "read-only settings.txt: back to setup keeps the selection in memory");
            }
            finally
            {
                try { File.SetAttributes(path, FileAttributes.Normal); } catch (Exception) { }
            }
            ScreenRouter.ShowTitle();
            yield return new WaitForSecondsRealtime(0.3f);
        }

        static string SettingsPath() { return DeckStore.Dir != null ? Path.Combine(DeckStore.Dir, SettingsStore.FileName) : null; }

        /// <summary>settings.txt と tmp を消し、SettingsStore の「読み込み済み」を戻す（Dir が OverrideRoot の下のときだけ）。</summary>
        bool ResetSettingsFile(string who)
        {
            if (!IsUnder(DeckStore.Dir, DeckStore.OverrideRoot))
            {
                Expect(false, who + ": refuse to delete settings.txt outside OverrideRoot (dir=" + (DeckStore.Dir ?? "null") + ")");
                return false;
            }
            string p = SettingsPath();
            try
            {
                foreach (var f in new[] { p, p + SettingsStore.TmpSuffix })
                    if (File.Exists(f)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
            }
            catch (Exception e) { Expect(false, who + ": delete settings.txt (" + e.GetType().Name + ")"); return false; }
            SettingsStore.ResetForTest();
            return true;
        }

        /// <summary>起動し直したのと同じ状態（static も読み込み済みのフラグも無い）で準備画面を開く。</summary>
        static BattleSetupScreen OpenSetupFresh()
        {
            ScreenRouter.SetupPlayer = null; ScreenRouter.SetupCpu = null; ScreenRouter.SetupLevel = CpuLevels.Default;
            SettingsStore.ResetForTest();
            return ScreenRouter.ShowBattleSetup();
        }

        static byte[] S(string text) { return new System.Text.UTF8Encoding(false).GetBytes(text); }
        static byte[] Concat(byte[] a, byte[] b) { var r = new byte[a.Length + b.Length]; Buffer.BlockCopy(a, 0, r, 0, a.Length); Buffer.BlockCopy(b, 0, r, a.Length, b.Length); return r; }
        static void WriteSettingsBytes(byte[] bytes) { File.WriteAllBytes(SettingsPath(), bytes); }
        static void WriteSettingsText(string text) { WriteSettingsBytes(S(text)); }
        static string ReadSettingsRaw()
        {
            string p = SettingsPath();
            if (p == null || !File.Exists(p)) return "(none)";
            var b = File.ReadAllBytes(p);
            return (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? "(BOM)" : "") + new System.Text.UTF8Encoding(false).GetString(b);
        }
        static string Escape(string s) { return s == null ? "null" : s.Replace("\r", "\\r").Replace("\n", "\\n"); }

        /// <summary>DeckStore.Dir の中身（名前 → 大きさ|更新時刻）。前後の差を DirDiff で見る（B M-5-3）。</summary>
        static System.Collections.Generic.Dictionary<string, string> DirEntries()
        {
            var d = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var dir = DeckStore.Dir;
                if (dir == null || !Directory.Exists(dir)) return d;
                foreach (var f in Directory.GetFiles(dir)) { var fi = new FileInfo(f); d[fi.Name] = fi.Length + "|" + fi.LastWriteTimeUtc.Ticks; }
                foreach (var x in Directory.GetDirectories(dir)) d[Path.GetFileName(x) + "/"] = "dir";
            }
            catch (Exception e) { d["error:" + e.GetType().Name] = ""; }
            return d;
        }

        /// <summary>差の一覧（+ 増えた、- 消えた、~ 変わった。名前順、空白区切り）。差が無ければ ""。</summary>
        static string DirDiff(System.Collections.Generic.Dictionary<string, string> before, System.Collections.Generic.Dictionary<string, string> after)
        {
            var l = new System.Collections.Generic.List<string>();
            foreach (var kv in after) { string v; if (!before.TryGetValue(kv.Key, out v)) l.Add("+" + kv.Key); else if (v != kv.Value) l.Add("~" + kv.Key); }
            foreach (var kv in before) if (!after.ContainsKey(kv.Key)) l.Add("-" + kv.Key);
            l.Sort(StringComparer.Ordinal);
            return string.Join(" ", l.ToArray());
        }

        // ------------------------------------------------------------ 七色テストのデッキで対戦（T-a: エネルギー欄の実測、T-c: 新しい仕組みの演出）
        IEnumerator SevenColorBattleTests()
        {
            report.WriteLine("[seven-color battle]");
            var stored = sevenId != null ? DeckStore.Find(sevenId) : null;
            var cards = stored != null ? stored.Cards : SevenColorCards();
            var spec = DeckSpec.FromCards("七色テスト", cards);
            int colorsInDeck = 0;
            foreach (var c in Rules.ColorOrder) foreach (var id in cards) if (CardDatabase.Get(id).Color == c) { colorsInDeck++; break; }
            Expect(colorsInDeck == Rules.ColorCount, "seven-color deck has all " + Rules.ColorCount + " colors (" + colorsInDeck + ", from " + (stored != null ? "DeckStore " + sevenId : "SevenColorCards") + ")");
            var bs = ScreenRouter.StartAuto(spec, spec, 9090);
            Expect(bs != null, "seven-color battle starts");
            if (bs == null) yield break;
            bs.CpuDelay = 0.05f;
            // 数ターン進め、盤面にユニットがいる状態で止める（止まるのは次の行動の前＝演出が終わった後）
            float t0 = Time.realtimeSinceStartup;
            int owner;
            while (Time.realtimeSinceStartup - t0 < 120f)
            {
                var st = bs.FinalState;
                if (st != null && (st.IsOver || (st.TurnNumber >= 6 && bs.AnyBattleUnitId(out owner) != 0))) break;
                yield return new WaitForSecondsRealtime(0.25f);
            }
            bs.TestPaused = true;
            t0 = Time.realtimeSinceStartup;
            while (!bs.PausedAtCheckpoint && bs.FinalState != null && !bs.FinalState.IsOver && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            yield return null;
            report.WriteLine("  paused at turn " + (bs.FinalState != null ? bs.FinalState.TurnNumber : 0) + " paused=" + bs.PausedAtCheckpoint);

            // (1) 実際の対戦のままの行を測る
            for (int p = 0; p < 2; p++)
            {
                var m = bs.MeasureEnergyRow(p);
                report.WriteLine("  energy row p" + p + " (actual): " + m);
                Expect(m.Fits && m.TextOverIcon == 0, "energy row p" + p + " (actual game) fits the board: right " + m.Right.ToString("0") + " <= " + m.RowWidth.ToString("0"));
            }
            // (2) 7 色すべて・2 桁の数（10/12）で、自分の手番（チャージの表示あり＝いちばん狭い）とそうでないときを描いて測る
            var fake = new MiraesChronicle.Core.Presentation.MirrorPlayer { ChargeAllowance = 2, ChargesUsed = 0 };
            int fid = 900000;
            foreach (var c in Rules.ColorOrder)
            {
                string defId = null;
                foreach (var def in CardDatabase.All) if (def.IsDeckCard && def.Color == c) { defId = def.Id; break; }
                if (defId == null) continue;
                for (int k = 0; k < 12; k++) fake.Energy.Add(new MiraesChronicle.Core.Presentation.MirrorCard { Id = fid++, DefId = defId, Owner = 0, Tapped = k >= 10 });
            }
            foreach (bool active in new[] { true, false })
            {
                bs.TestRenderEnergy(BattleScreen.Human, fake, active);
                var m = bs.MeasureEnergyRow(BattleScreen.Human);
                report.WriteLine("  energy row 7 colors active=" + active + ": " + m + " chipW(calc)=" + bs.LastEnergyChipWidth.ToString("0"));
                Expect(m.Chips == Rules.ColorCount && m.Fits, "energy row with " + Rules.ColorCount + " colors (" + (active ? "own turn" : "other turn") + ") fits the board: chips " + m.Chips
                    + ", sum " + m.SumWidth.ToString("0") + ", left " + m.Left.ToString("0") + ", right " + m.Right.ToString("0") + " <= " + m.RowWidth.ToString("0"));
                Expect(m.TextOverIcon == 0, "energy chips: two-digit text does not overlap the icon (" + (active ? "own turn" : "other turn") + ", named " + m.NamedChips + ")");
                if (active) { yield return Shot("21_energy_seven"); }
            }
            bs.TestRestoreEnergy();

            // (3) 新しい仕組みの演出を 1 回ずつ流す（盤面の写しは変えない。T-c）
            int unitId = bs.AnyBattleUnitId(out owner);
            Expect(unitId != 0, "a unit is on the battlefield for the 堅牢 popup (id " + unitId + ")");
            string discardDef = null;
            foreach (var def in CardDatabase.All) if (def.IsDeckCard && def.Color == CardColor.Fire) { discardDef = def.Id; break; }
            int d0 = bs.CountDiscarded, r0 = bs.CountReduced, f0 = bs.CountFizzled;

            var evD = new GameEvent { Type = MiraesChronicle.Core.EventType.CardDiscarded, Player = BattleScreen.Cpu, CardId = 990001, DefId = discardDef, Message = "（テスト）CPUの手札から捨てられた" };
            bs.StartCoroutine(bs.TestAnimateOnly(evD));
            yield return null; yield return null;
            bool discardShown = bs.OverlayHas("Discarded", "捨てられた");
            yield return Shot("25_injected_discard"); // v0.7b: 22 番の重複（22_setup_restore_fallback）を解消
            yield return new WaitForSecondsRealtime(1.0f);
            Expect(bs.CountDiscarded == d0 + 1 && discardShown, "CardDiscarded is shown face up (count " + (bs.CountDiscarded - d0) + ", shown " + discardShown + ")");

            if (unitId != 0)
            {
                var evR = new GameEvent { Type = MiraesChronicle.Core.EventType.DamageReduced, Player = owner, CardId = unitId, Amount = 1 };
                bs.StartCoroutine(bs.TestAnimateOnly(evR));
                yield return null; yield return null;
                bool sturdyShown = bs.OverlayHas("Popup", "堅牢");
                yield return new WaitForSecondsRealtime(0.6f);
                Expect(bs.CountReduced == r0 + 1 && sturdyShown, "DamageReduced shows the 堅牢 popup (count " + (bs.CountReduced - r0) + ", shown " + sturdyShown + ")");
            }

            const string fizzleMsg = "（テスト）相手の手札がないため不発";
            var evF = new GameEvent { Type = MiraesChronicle.Core.EventType.EffectFizzled, Player = BattleScreen.Human, SourceId = 990002, Message = fizzleMsg };
            bs.StartCoroutine(bs.TestAnimateOnly(evF));
            yield return null; yield return null;
            string toast = bs.VisibleToast;
            yield return new WaitForSecondsRealtime(0.5f);
            Expect(bs.CountFizzled == f0 + 1 && toast == fizzleMsg, "EffectFizzled shows a toast (count " + (bs.CountFizzled - f0) + ", toast \"" + toast + "\")");

            // MC-20261217-06: 右上の詳細のカードをクリックすると前面に大きく出る。閉じる。ログの行のクリックでも同じ前面表示
            Expect(bs.LastCpuPause == 0f, "AutoTest では CPU の所作の後に間を入れない (" + bs.LastCpuPause + ")");
            if (unitId != 0)
            {
                Expect(bs.TestHoverBattleUnit(unitId), "hovering a unit shows the detail (id " + unitId + ")");
                Expect(bs.OpenDetailZoom() && bs.ZoomOpen && bs.ZoomDefId != null, "clicking the detail opens the zoomed card (" + bs.ZoomDefId + ")");
                yield return new WaitForSecondsRealtime(0.3f);
                yield return Shot("26_card_zoom");
                bs.CloseZoom();
                yield return null;
                Expect(!bs.ZoomOpen, "zoomed card closes");
            }
            // MC-20261223-01: 拡大表示の用語説明の吹き出しがカード（絵）に重ならない
            var tipZoom = bs.TestZoomWithTooltip(KeywordCardId());
            yield return null;
            yield return Shot("28_zoom_tooltip");
            Expect(tipZoom != null && tipZoom.TooltipClear, "zoom: the keyword tooltip is outside the card and on screen " + (tipZoom != null ? tipZoom.TooltipBox.ToString() : "(not shown)"));
            bs.CloseZoom();
            yield return null;
            report.WriteLine("  log rows " + bs.LogRowCount + " linked " + bs.LinkedLogRowCount);
            Expect(bs.LinkedLogRowCount > 0, "some log rows are linked to cards (" + bs.LinkedLogRowCount + "/" + bs.LogRowCount + ")");
            if (bs.LinkedLogRowCount > 0)
            {
                Expect(bs.ClickLastLinkedLogRow() && bs.ZoomDefId != null, "clicking a linked log row opens the zoomed card (" + bs.ZoomDefId + ")");
                yield return new WaitForSecondsRealtime(0.3f);
                yield return Shot("27_log_zoom");
                bs.CloseZoom();
                yield return null;
                Expect(!bs.ZoomOpen, "zoom from the log closes");
            }

            bs.TestPaused = false;
            ScreenRouter.ShowTitle();
            yield return new WaitForSecondsRealtime(0.3f);
            Expect(!File.Exists(SettingsPath()), "seven-color auto battle does not write settings.txt");
        }

        // ------------------------------------------------------------ 交錯の選択画面（MC-20261216-03 B5）
        // CPU 同士の対戦を CPU の手番の行動前で止め、融合度を交錯（6）にしてから自分側を人の操作に切り替える。
        // 次の自分のターン開始で交錯の提示（融合カード 2 枚）が出るので、選択パネルを撮る。AutoTest だけの仕掛けで、本番の対戦は変えない。
        IEnumerator CrossingDraftShot()
        {
            report.WriteLine("[crossing draft]");
            var a = DeckSpec.FromPreset(DeckDefinitions.All[0]);
            var b = DeckSpec.FromPreset(DeckDefinitions.All[1]);
            var bs = ScreenRouter.StartAuto(a, b, 6060);
            Expect(bs != null, "crossing battle starts");
            if (bs == null) yield break;
            bs.CpuDelay = 0.05f;
            float t0 = Time.realtimeSinceStartup;
            bool ready = false;
            while (!ready && Time.realtimeSinceStartup - t0 < 60f)
            {
                bs.TestPaused = true;
                float t1 = Time.realtimeSinceStartup;
                while (!bs.PausedAtCheckpoint && bs.FinalState != null && !bs.FinalState.IsOver && Time.realtimeSinceStartup - t1 < 10f) yield return null;
                var st = bs.FinalState;
                if (st == null || st.IsOver) break;
                ready = !st.InMulligan && st.Pending.Kind == PendingChoiceKind.None && st.Active == BattleScreen.Cpu
                    && MiraesChronicle.Core.Interaction.InteractionStateMachine.NextActor(st) == BattleScreen.Cpu;
                if (ready) break;
                bs.TestPaused = false;
                while (bs.PausedAtCheckpoint && Time.realtimeSinceStartup - t1 < 10f) yield return null;
            }
            var s = bs.FinalState;
            Expect(ready && s != null, "crossing: paused before a CPU action (turn " + (s != null ? s.TurnNumber : 0) + ")");
            if (!ready || s == null) { bs.TestPaused = false; ScreenRouter.ShowTitle(); yield break; }
            bs.TestSetFusionGauge((int)FusionStage.Crossing);
            bs.AutoPlay = false;
            bs.TestPaused = false;
            t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 60f && !s.IsOver && !(s.Pending.Kind == PendingChoiceKind.Draft && s.Pending.Player == BattleScreen.Human && bs.ChoicePanelCardCount > 0))
                yield return null;
            yield return new WaitForSecondsRealtime(1.0f);
            int shown = bs.ChoicePanelCardCount;
            report.WriteLine("  stage=" + s.Stage + " pending=" + s.Pending.Kind + " offered=" + (s.Pending.OfferedDefIds != null ? string.Join("/", s.Pending.OfferedDefIds.ToArray()) : "-") + " cards in panel=" + shown);
            Expect(s.Pending.Kind == PendingChoiceKind.Draft && shown == 2 && bs.OverlayHas("ChoicePanel", "交錯"), "crossing draft panel shows 2 fusion cards (" + shown + ")");
            yield return Shot("30_crossing_draft");
            ScreenRouter.ShowTitle();
            yield return new WaitForSecondsRealtime(0.3f);
        }

        // ------------------------------------------------------------ チュートリアル（MC-20261223-07）
        // タイトルの入口 → 目次 → S1〜S5 を画面の操作だけで通す → 保存と再開 → 初戦（接触まで）→ 飛ばす。
        // 音は AutoTest 全体の設定（AudioListener.volume = TestAudioVolume、アプリの音量 10%）のまま。写真は 31 番から。

        IEnumerator TutorialTests()
        {
            report.WriteLine("[tutorial]");
            if (!ResetSettingsFile("tutorial")) yield break;
            SettingsStore.LoadSetupOnce();
            for (int i = 0; i < ScreenRouter.TutorialMisses.Length; i++) ScreenRouter.TutorialMisses[i] = 0;

            // 初回の「対戦開始」の案内（選んだら次からは出ない）
            TitleScreen.PromptInAutoTest = true;
            ScreenRouter.ShowTitle();
            yield return new WaitForSecondsRealtime(0.4f);
            Expect(FindInCurrent("Tutorial") != null, "title menu has チュートリアル");
            Click(FindInCurrent("Battle"));
            yield return new WaitForSecondsRealtime(0.3f);
            Expect(FindInCurrent("ConfirmShade/Confirm/Choice0") != null && CurrentAs<BattleSetupScreen>() == null, "the first 対戦開始 recommends the tutorial");
            yield return Shot("31_tutorial_first_prompt");
            Click(FindInCurrent("ConfirmShade/Confirm/Choice1"));
            yield return new WaitForSecondsRealtime(0.4f);
            Expect(CurrentAs<BattleSetupScreen>() != null, "そのまま対戦する opens the setup screen");
            SettingsStore.ResetForTest();
            ScreenRouter.ShowTitle();
            yield return null;
            Click(FindInCurrent("Battle"));
            yield return new WaitForSecondsRealtime(0.4f);
            Expect(CurrentAs<BattleSetupScreen>() != null, "the recommendation is shown only once (saved)");
            TitleScreen.PromptInAutoTest = false;

            // タイトル → 目次
            ScreenRouter.ShowTitle();
            yield return null;
            Click(FindInCurrent("Tutorial"));
            yield return new WaitForSecondsRealtime(0.4f);
            Expect(CurrentAs<TutorialScreen>() != null && FindInCurrent("Step6/Start") != null, "title > チュートリアル opens the list of 6 steps");
            yield return Shot("32_tutorial_menu");

            // S1〜S5: 光で示す所を画面の部品に対して押して進める
            Click(FindInCurrent("Continue"));
            for (int n = 1; n <= 5; n++)
            {
                yield return null;
                yield return TutorialPlay(n);
                var bs = CurrentAs<BattleScreen>();
                Expect(bs != null && bs.TutorialStepNumber == n && bs.TutorialResultId != null && bs.TutorialResultId.StartsWith("s" + n + "_ok", StringComparison.Ordinal),
                    "S" + n + " reaches its goal through the UI (" + (bs != null ? bs.TutorialResultId : "-") + ")");
                Expect(SettingsStore.Tutorial.StatusOf(n) == MiraesChronicle.Core.Tutorial.TutorialStepStatus.Done && ReadSettingsRaw().Contains("tutorial.s" + n + "=done"), "S" + n + " is saved as done");
                if (n == 3) yield return Shot("36_tutorial_result");
                var next = FindInCurrent("Modal/TutorialResultShade/TutorialResult/Choice0");
                Expect(next != null, "S" + n + " result has the next button");
                if (next == null) yield break;
                if (n == 3)
                {
                    // 途中でやめて起動し直しても、始めたステップから続けられる
                    Click(next);
                    yield return null;
                    SettingsStore.ResetForTest();
                    ScreenRouter.ShowTutorial();
                    yield return new WaitForSecondsRealtime(0.4f);
                    Expect(SettingsStore.Tutorial.Current == 4 && SettingsStore.Tutorial.Next == 4, "resume: S4 is in progress after a restart");
                    yield return Shot("37_tutorial_resume");
                    Click(FindInCurrent("Continue"));
                }
                else Click(next);
            }

            // 目標に届かないとき: S2 をそのままターン終了 → 解説 →（2 回続いたら）手順を光で示す
            for (int i = 0; i < 2; i++)
            {
                var miss = ScreenRouter.StartTutorial(2);
                yield return TutorialWait(miss);
                Click(miss.transform.Find("EndTurn").gameObject);
                float t1 = Time.realtimeSinceStartup;
                while (miss != null && miss.TutorialResultId == null && Time.realtimeSinceStartup - t1 < 10f) yield return null;
                yield return new WaitForSecondsRealtime(0.4f);
                Expect(miss != null && miss.TutorialResultId == "s2_no_charge", "S2 without the goal shows the matching explanation (" + (miss != null ? miss.TutorialResultId : "-") + ")");
            }
            yield return Shot("38_tutorial_missed");
            var guided = ScreenRouter.StartTutorial(2);
            yield return TutorialWait(guided);
            yield return null;
            Expect(guided.transform.Find("HintLayer/Cue") != null && guided.transform.Find("GuideOff").gameObject.activeSelf, "after two misses the next step is shown by light");
            Click(guided.transform.Find("GuideOff").gameObject);
            yield return null; yield return null;
            Expect(guided.transform.Find("HintLayer/Cue") == null, "the light can be turned off");
            Expect(SettingsStore.Tutorial.StatusOf(2) == MiraesChronicle.Core.Tutorial.TutorialStepStatus.Done, "replaying a finished step keeps it done");

            // S6: 説明 → 対戦（接触まで・CPU は弱い）→ 降参では完了にならない
            ScreenRouter.ShowTutorial(true);
            yield return new WaitForSecondsRealtime(0.4f);
            Expect(FindInCurrent("MatchIntroShade/MatchIntro/Start") != null, "S6 shows the explanation before the match");
            yield return Shot("39_tutorial_match_intro");
            var levelBefore = ScreenRouter.SetupLevel;
            Click(FindInCurrent("MatchIntroShade/MatchIntro/Start"));
            yield return null;
            var match = CurrentAs<BattleScreen>();
            yield return TutorialWait(match);
            Expect(match != null && match.FusionCap == (int)FusionStage.Contact && match.ActiveCpuLevel == CpuLevel.Weak, "S6 stops the fusion at 接触 and uses the weak CPU");
            Expect(ScreenRouter.SetupLevel == levelBefore, "S6 does not change the CPU level of the setup screen");
            yield return Shot("40_tutorial_match");
            int guard = 0;
            while (match.HintId != null && guard++ < 10) { Expect(match.TestHintLayoutOk(), "S6 hint " + match.HintId + " fits the screen and does not cover its target"); Click(match.TestHintCloser()); yield return null; yield return null; }
            match.Concede();
            yield return new WaitForSecondsRealtime(1.5f);
            Expect(FindInCurrent("Modal/TutorialResultShade/TutorialResult") != null && SettingsStore.Tutorial.StatusOf(6) == MiraesChronicle.Core.Tutorial.TutorialStepStatus.None && SettingsStore.Tutorial.Next == 6,
                "giving up S6 leaves it in progress");
            yield return Shot("41_tutorial_match_result");

            // 残りをすべて飛ばす（確認つき）
            ScreenRouter.ShowTutorial();
            yield return null;
            Click(FindInCurrent("SkipAll"));
            yield return null;
            Click(FindInCurrent("ConfirmShade/Confirm/Choice1"));
            yield return new WaitForSecondsRealtime(0.3f);
            SettingsStore.ResetForTest();
            Expect(SettingsStore.Tutorial.Complete && SettingsStore.Tutorial.StatusOf(6) == MiraesChronicle.Core.Tutorial.TutorialStepStatus.Skipped
                && SettingsStore.Tutorial.StatusOf(1) == MiraesChronicle.Core.Tutorial.TutorialStepStatus.Done, "すべて飛ばす: finished steps stay done, the rest are skipped (saved)");

            for (int i = 0; i < ScreenRouter.TutorialMisses.Length; i++) ScreenRouter.TutorialMisses[i] = 0;
            ScreenRouter.ShowTitle();
            yield return new WaitForSecondsRealtime(0.3f);
            ScreenRouter.SetupPlayer = null; ScreenRouter.SetupCpu = null; ScreenRouter.SetupLevel = CpuLevels.Default;
            ResetSettingsFile("tutorial end");
        }

        /// <summary>操作待ちになるまで待つ（最大 20 秒）。</summary>
        IEnumerator TutorialWait(BattleScreen bs)
        {
            float t0 = Time.realtimeSinceStartup;
            while (bs != null && !bs.TutorialWaiting && bs.TutorialResultId == null && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            Expect(bs != null && (bs.TutorialWaiting || bs.TutorialResultId != null), "tutorial battle waits for input");
            yield return null;
        }

        /// <summary>固定局面を、解説を閉じながら正解の手順で最後まで進める。</summary>
        IEnumerator TutorialPlay(int n)
        {
            var bs = CurrentAs<BattleScreen>();
            Expect(bs != null && bs.TutorialStepNumber == n, "S" + n + " starts");
            if (bs == null) yield break;
            float t0 = Time.realtimeSinceStartup;
            bool shot = false;
            string lastHint = null;
            while (bs != null && bs.TutorialResultId == null && Time.realtimeSinceStartup - t0 < 60f)
            {
                yield return null;
                if (!bs.TutorialWaiting) continue;
                yield return null; // 解説を出す・光らせる 1 フレーム
                if (bs.HintId != null)
                {
                    if (bs.HintId != lastHint) { lastHint = bs.HintId; Expect(bs.TestHintLayoutOk(), "S" + n + " hint " + bs.HintId + " fits the screen and does not cover its target"); }
                    // 写真: S1 の攻撃の案内、S3 の反応、S5 の候補の読み比べ
                    if (!shot && ((n == 1 && bs.HintId == "H06") || (n == 3 && bs.HintId == "H22") || (n == 5 && (bs.HintId == "H40" || bs.HintId == "H51"))))
                    { shot = true; yield return Shot((n == 1 ? "33" : n == 3 ? "34" : "35") + "_tutorial_s" + n + "_hint"); }
                    Click(bs.TestHintCloser());
                    yield return null;
                    continue;
                }
                if (!bs.TutorialWaiting) continue;
                var target = bs.TestCueTarget();
                if (target == null) { Expect(false, "S" + n + ": no next step to click"); yield break; }
                Click(target);
            }
            yield return new WaitForSecondsRealtime(0.5f);
        }

        // ------------------------------------------------------------ MC-20261231-02: 固定局面（パズル）
        // タイトル → 問題を選ぶ → 失敗と「最初から」→ ヒント 3 段階 → 12 問を光の案内だけで解く → 解放・記録・「すべて開く」。
        // 音は AutoTest 全体の設定（アプリの音量 10%）のまま。写真は 42 番から。

        IEnumerator PuzzleTests()
        {
            report.WriteLine("[puzzle]");
            if (!ResetSettingsFile("puzzle")) yield break;
            SettingsStore.LoadSetupOnce();

            ScreenRouter.ShowTitle();
            yield return new WaitForSecondsRealtime(0.4f);
            Click(FindInCurrent("Puzzle"));
            yield return new WaitForSecondsRealtime(0.4f);
            Expect(CurrentAs<PuzzleScreen>() != null, "title > パズル opens the puzzle list");
            Expect(PuzzleOpen("Level1/P101") && !PuzzleOpen("Level2/P201") && !PuzzleOpen("Level3/P301") && !PuzzleOpen("Level4/P401"), "only 初級 is open at first");
            yield return Shot("42_puzzle_list");

            // 何もせずにターン終了 → 届かない → 最初から（ヒントは 0 のまま）
            Click(FindInCurrent("Level1/P101"));
            yield return null;
            var bs = CurrentAs<BattleScreen>();
            yield return PuzzleWait(bs);
            Expect(bs != null && bs.PuzzleId == "p101" && bs.transform.Find("Goal") != null && bs.transform.Find("RestartPuzzle") != null, "P101 starts with the goal strip and 最初から");
            yield return Shot("43_puzzle_battle");
            Click(bs.transform.Find("EndTurn").gameObject);
            yield return PuzzleResultWait(bs);
            Expect(bs.PuzzleOutcomeNow == MiraesChronicle.Core.Puzzle.PuzzleOutcome.Missed && SettingsStore.Puzzle.ClearedCount == 0, "ending the turn misses the goal and records nothing");
            yield return Shot("44_puzzle_missed");
            Click(FindInCurrent("Modal/PuzzleResultShade/PuzzleResult/Choice0"));
            yield return null;
            bs = CurrentAs<BattleScreen>();
            yield return PuzzleWait(bs);
            Expect(bs != null && bs.PuzzleId == "p101" && bs.PuzzleHintLevel == 0, "最初から restarts the same puzzle");

            // ヒント：枠を開いただけでは使ったことにならない → ①②③ → ③で光が出る → 閉じると消える
            Click(bs.transform.Find("PuzzleHint").gameObject);
            yield return null;
            Expect(bs.PuzzleHintText != null && bs.PuzzleHintLevel == 0, "opening the hint panel does not use a hint");
            for (int level = 1; level <= 3; level++)
            {
                Click(bs.transform.Find("PuzzleHintPanel/Tab" + level).gameObject);
                yield return null; yield return null;
                Expect(bs.PuzzleHintLevel == level && !string.IsNullOrEmpty(bs.PuzzleHintText), "hint " + level + " opens");
                Expect((bs.transform.Find("HintLayer/Cue") != null) == (level == 3), "the light appears only with hint 3 (level " + level + ")");
            }
            yield return Shot("45_puzzle_hint3");
            Click(bs.transform.Find("PuzzleHintPanel/Close").gameObject);
            yield return null; yield return null;
            Expect(bs.transform.Find("PuzzleHintPanel") == null && bs.transform.Find("HintLayer/Cue") == null, "closing the panel turns the light off");
            yield return PuzzlePlay(bs, "p101");
            Expect(SettingsStore.Puzzle.StatusOf("p101") == MiraesChronicle.Core.Puzzle.PuzzleStatus.Clear && ReadSettingsRaw().Contains("puzzle.p101=clear"), "P101 with hints is saved as clear");
            Click(FindInCurrent("Modal/PuzzleResultShade/PuzzleResult/Choice0"));
            yield return null;
            Expect(CurrentAs<BattleScreen>() != null && CurrentAs<BattleScreen>().PuzzleId == "p102", "次の問題へ opens P102");

            // 残り 11 問を、画面の部品を押して解く（ヒントは開かない）
            foreach (var p in MiraesChronicle.Core.Puzzle.Puzzles.All)
            {
                if (p.Id == "p101") continue;
                bs = ScreenRouter.StartPuzzle(p);
                yield return PuzzleWait(bs);
                var intro = FindInCurrent("Modal/PuzzleIntroShade/PuzzleIntro/OK");
                Expect((intro != null) == (p.Intro != null), p.Label + (p.Intro != null ? " explains 融合 first" : " has no intro"));
                if (intro != null) { yield return Shot("46_puzzle_intro"); Click(intro); yield return null; }
                yield return PuzzlePlay(bs, p.Id);
                Expect(SettingsStore.Puzzle.StatusOf(p.Id) == MiraesChronicle.Core.Puzzle.PuzzleStatus.ClearNoHint, p.Label + " is recorded as ヒントなしでクリア");
                if (p.Id == "p102" || p.Id == "p403") yield return Shot(p.Id == "p102" ? "47_puzzle_clear" : "48_puzzle_clear_wipe");
            }
            SettingsStore.ResetForTest(); // 起動し直しても記録が残る
            ScreenRouter.ShowPuzzles();
            yield return new WaitForSecondsRealtime(0.4f);
            Expect(SettingsStore.Puzzle.ClearedCount == 12 && PuzzleOpen("Level4/P403"), "records of 12 puzzles survive a restart");
            yield return Shot("49_puzzle_list_done");

            // 設定の「すべて開く」
            ResetSettingsFile("puzzle unlock");
            ScreenRouter.ShowTitle();
            yield return null;
            Click(FindInCurrent("Settings"));
            yield return null;
            yield return Shot("50_settings_puzzle");
            Click(FindInCurrent(TitleScreen.SettingsPanelPath + "/" + TitleScreen.PuzzleOpenButtonName));
            SettingsStore.ResetForTest();
            ScreenRouter.ShowPuzzles();
            yield return null;
            Expect(PuzzleOpen("Level4/P401") && ReadSettingsRaw().Contains("puzzle.unlock_all=1"), "設定の「すべて開く」 opens every level (saved)");

            ScreenRouter.ShowTitle();
            yield return new WaitForSecondsRealtime(0.3f);
            ResetSettingsFile("puzzle end");
        }

        static bool PuzzleOpen(string path)
        {
            var go = FindInCurrent(path);
            return go != null && go.GetComponent<UnityEngine.UI.Button>().interactable;
        }

        /// <summary>操作待ちになるまで待つ（最大 20 秒）。</summary>
        IEnumerator PuzzleWait(BattleScreen bs)
        {
            float t0 = Time.realtimeSinceStartup;
            while (bs != null && !bs.PuzzleWaiting && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            Expect(bs != null && bs.PuzzleWaiting, "puzzle waits for input");
            yield return null;
        }

        IEnumerator PuzzleResultWait(BattleScreen bs)
        {
            float t0 = Time.realtimeSinceStartup;
            while (bs != null && !bs.PuzzleResultShown && Time.realtimeSinceStartup - t0 < 20f) yield return null;
            yield return new WaitForSecondsRealtime(0.4f);
        }

        /// <summary>想定解の次に押す所を、画面の部品に対して押して最後まで進める。</summary>
        IEnumerator PuzzlePlay(BattleScreen bs, string id)
        {
            float t0 = Time.realtimeSinceStartup;
            while (bs != null && !bs.PuzzleResultShown && Time.realtimeSinceStartup - t0 < 60f)
            {
                yield return null;
                if (!bs.PuzzleWaiting) continue;
                yield return null;
                if (!bs.PuzzleWaiting) continue;
                var target = bs.TestCueTarget();
                if (target == null) { Expect(false, id + ": no next step to click"); yield break; }
                Click(target);
            }
            yield return PuzzleResultWait(bs);
            Expect(bs != null && bs.PuzzleResultShown && bs.PuzzleOutcomeNow == MiraesChronicle.Core.Puzzle.PuzzleOutcome.Cleared, id + " is cleared through the UI");
        }

        IEnumerator Shot(string name)
        {
            // MC-20261215-10: 画面遷移の暗転が明けてから撮る（最大 2 秒）
            float fadeWait = 0;
            while (ScreenFader.Busy && fadeWait < 2f) { fadeWait += Time.unscaledDeltaTime; yield return null; }
            yield return new WaitForEndOfFrame();
            try
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, name + ".png"));
                if (report != null) report.WriteLine("shot: " + name + ".png"); // T3 が実在を照合する
            }
            catch (Exception e) { if (report != null) report.WriteLine("shot failed " + e.Message); }
            yield return null;
            yield return null;
        }
    }
}
