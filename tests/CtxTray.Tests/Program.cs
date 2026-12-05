using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;
using CtxTray.Collect;
using CtxTray.Config;
using CtxTray.Core;
using CtxTray.Notify;
using CtxTray.Ui;

namespace CtxTray.Tests
{
    /// <summary>
    /// 本体の判定ロジックの試験。試験用の枠組み（NuGet のテストフレームワーク）は使わず、
    /// 失敗した項目を数えて終了コードで返すだけにしている。依存を増やさないため。
    /// </summary>
    internal static class Program
    {
        private static int _failed;
        private static int _passed;
        private static string _temp;

        private static int Main()
        {
            Strings.Apply("en");
            _temp = Path.Combine(Path.GetTempPath(), "ctxtray-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temp);

            try
            {
                Run("StripComments", StripComments);
                Run("Config with comments and modelLimits", ConfigLoad);
                Run("Auto-compaction window: config, and compactThreshold carried over", CompactWindowConfig);
                Run("Auto-compaction window: the same forms as /autocompact", CompactWindowParsing);
                Run("Config: notifications for warn and danger separately", NotifyLevelsConfig);
                Run("Broken config", BrokenConfig);
                Run("Config: new display keys and older files without them", NewDisplayKeys);
                Run("Config: hideFromCapture is on unless turned off", HideFromCaptureKey);
                Run("Config: a copy is independent of the original", ConfigClone);
                Run("Config: tray label (letters / glyphs / percent)", TrayLabel);
                Run("Reset time: shown over the warn threshold by default", ResetTimeDisplay);
                Run("Config: showResets (auto from 0.11.0 reads as warn)", ResetTimeConfig);
                Run("Percent text: the same rounding everywhere", PercentRounding);
                Run("ModelLimits lookup", ModelLimitsLookup);
                Run("Model docs: page URL and parsing", ModelDocsParsing);
                Run("Model docs: record, 24-hour retry, one notice", ModelDocsFetching);
                Run("Model docs: names for records from 0.2.0", ModelDocsNameBackfill);
                Run("Updates: tag and version parsing", UpdateParsing);
                Run("Updates: once a day, retry after an hour, one notice per version", UpdateChecking);
                Run("Notify: a notice with its own click action", NotifyClickAction);
                Run("Rate samples: latest org only, incomplete samples skipped", RateSamples);
                Run("Rate samples: in use for 20 minutes without a new sample", RateStalled);
                Run("JSON writer: ASCII-only output", AsciiJson);
                Run("Transcript: latest usage", TranscriptLatest);
                Run("Subagents: running or finished, from the end of the transcript", SubagentRunning);
                Run("Subagents: files, metadata and compactions", SubagentFiles);
                Run("Subagents: the badge on the row", SubagentBadgeForms);
                Run("Config: showSubagents is on unless turned off", ShowSubagentsKey);
                Run("Effort: transcript first, then the tab record", TranscriptEffort);
                Run("HUD widths: the name width, every column widens the panel", HudWidths);
                Run("Model names: checked names only, no guessing", ModelDisplayNames);
                Run("Sessions: a Desktop tab keeps its Desktop process", TabProcessChoice);
                Run("Status watch: only short values, no names or paths", StatusWatchRecord);
                Run("Status watch: transcript tail summary", StatusWatchTail);
                Run("Status watch: change lines", StatusWatchChanges);
                Run("Status watch: polling the session files", StatusWatchPoll);
                Run("Session activity: status, waitingFor and unread", SessionActivityRules);
                Run("Session activity: read from the process and tab records", SessionActivityFiles);
                Run("Config: highlightWaiting is off unless turned on", HighlightWaitingKey);
                Run("HUD widths: the name width that fits the highlight words", BadgeNameWidth);
                Run("Levels with slack", LevelsSlack);
                Run("Levels: context thresholds use the same % as the panel", LevelsContextWindowScale);
                Run("Context %: the auto-compaction window is the denominator, as in Desktop", ContextWindowDenominator);
                Run("Tray: running sessions only", TrayPicksRunning);
                Run("Sessions: hide the ones that are not running", HideStoppedSessions);
                Run("Sessions: the filtered-out rows are kept for the panel", HiddenSessionsKept);
                Run("HUD placement: grows upward in the lower half, stays on screen", Placement);
                Run("Notify: stopped sessions are not reported", NotifySkipsStopped);
                Run("Notify: the context body counts tokens, not a second percentage", NotifyContextBody);
                Run("Notify: warn and danger chosen separately", NotifySeparateLevels);
                Run("Notify: warn then danger within the quiet period", NotifyEscalation);
                Run("Notify: hysteresis", NotifyHysteresis);
                Run("Notify: same level within the quiet period", NotifyQuiet);
                Run("Notify: spacing between balloons", NotifySpacing);
                Run("Hotkeys: the same key however it is written", HotkeySame);
                Run("Config: click-through key (none by default)", ClickThroughHotkeyConfig);
                Run("AutoStart: shortcut target comparison", AutoStartTarget);
                Run("Colors: value colours, amber/red override", ValueColors);
                Run("Colors: the Windows contrast theme", ContrastTheme);
            }
            finally
            {
                try { Directory.Delete(_temp, true); } catch { }
            }

            Console.WriteLine();
            Console.WriteLine("passed: {0}, failed: {1}", _passed, _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            Console.WriteLine("- " + name);
            try { test(); }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("    FAIL (exception) " + ex);
            }
        }

        private static void Check(bool ok, string what)
        {
            if (ok) { _passed++; return; }
            _failed++;
            Console.WriteLine("    FAIL " + what);
        }

        private static void Equal<T>(T expected, T actual, string what)
        {
            Check(EqualityComparer<T>.Default.Equals(expected, actual),
                  what + " (expected " + expected + ", got " + actual + ")");
        }

        // --- 設定・JSON --------------------------------------------------------

        private static void StripComments()
        {
            var text = "{\n  // line comment \"with quotes\"\n  \"a\": \"x // not a comment\", /* block\n comment */\n"
                     + "  \"b\": \"escaped \\\" quote // still a string\",\n  \"c\": 1 // trailing\n}";
            var o = Json.ParseObject(Json.StripComments(text));
            Check(o != null, "parses after stripping");
            if (o == null) return;
            Equal("x // not a comment", Json.Str(o, "a"), "// inside a string is kept");
            Equal("escaped \" quote // still a string", Json.Str(o, "b"), "escaped quote does not end the string");
            Equal(1L, Json.Long(o, "c"), "value before a trailing comment");
            Check(Json.ParseObject(text) == null, "the serializer itself rejects comments (reason for StripComments)");
        }

        private static string UseConfigDir(string name)
        {
            var root = Path.Combine(_temp, name);
            Directory.CreateDirectory(Path.Combine(root, "ctxtray"));
            Environment.SetEnvironmentVariable("LOCALAPPDATA", root);
            return Path.Combine(root, "ctxtray", "config.json");
        }

        private static void ConfigLoad()
        {
            var path = UseConfigDir("config-ok");
            File.WriteAllText(path,
                "{\n  // comment\n  \"language\": \"ja\",\n  \"notify\": { \"hysteresisPts\": 7 },\n"
                + "  \"modelLimits\": { \"claude-example-6\": 123456 } /* end */\n}",
                new UTF8Encoding(false));

            string problem;
            bool failed;
            var c = AppConfig.Load(out problem, out failed);
            Check(!failed && problem == null, "loads without a problem: " + problem);
            Equal("ja", c.Language, "language");
            Equal(7, c.NotifyHysteresisPts, "hysteresisPts");
            Check(c.ModelLimits.ContainsKey("claude-example-6"), "modelLimits entry is read");
            Check(!File.Exists(path + ".bak"), "no backup for a valid file");
            // 通信しないのが既定。書いていない設定ファイルでもオフのまま。
            Check(!c.FetchModelLimits, "fetching from the docs is off by default");
            Check(!c.CheckUpdates, "checking for updates is off by default");

            c.FetchModelLimits = true;
            c.CheckUpdates = true;
            Check(c.Save(), "save succeeds");
            string problem2;
            bool failed2;
            var again = AppConfig.Load(out problem2, out failed2);
            Check(!failed2, "the saved file loads again");
            Equal(123456, again.ModelLimits["claude-example-6"], "modelLimits survives a save");
            Check(again.FetchModelLimits, "fetchModelLimits survives a save");
            Check(again.Clone().FetchModelLimits, "fetchModelLimits is copied");
            Check(again.CheckUpdates, "checkUpdates survives a save");
            Check(again.Clone().CheckUpdates, "checkUpdates is copied");
            Check(!File.Exists(path + ".tmp"), "temporary file is gone after save");
        }

        /// <summary>
        /// 複製は元と切り離されている（設定画面とメニューは複製を書き換えて保存する）。
        /// 一覧や辞書を共有していると、複製への変更が実行中の設定に漏れる。
        /// </summary>
        private static void ConfigClone()
        {
            var original = new AppConfig();
            original.ClickThrough = false;
            original.HudX = 100;
            original.ModelLimits["claude-example-6"] = 1000000;

            var copy = original.Clone();
            Check(!ReferenceEquals(original, copy), "a new object");
            Equal(100, copy.HudX, "values are copied");
            Equal(1000000, copy.ModelLimits["claude-example-6"], "modelLimits are copied");

            copy.ClickThrough = true;
            copy.TrayValues.Clear();
            copy.TrayValues.Add("weekly");
            copy.ModelLimits["claude-example-6"] = 200000;
            copy.ModelLimits["claude-example-7"] = 1;

            Check(!original.ClickThrough, "changing the copy does not change the original");
            Equal(3, original.TrayValues.Count, "the tray values list is not shared");
            Equal(1000000, original.ModelLimits["claude-example-6"], "the modelLimits dictionary is not shared");
            Check(!original.ModelLimits.ContainsKey("claude-example-7"), "entries added to the copy stay in the copy");
            Check(copy.ModelLimits.ContainsKey("CLAUDE-EXAMPLE-6"), "the copy keeps case-insensitive model names");

            original.WasMissing = true;
            Check(!original.Clone().WasMissing, "the first-run mark is not copied (a copy is never a first run)");
        }

        /// <summary>
        /// 値ごとに分けるモードの目印。percent は 2026-09-25 に追加。知らない値は無視して前の値のまま。
        /// </summary>
        private static void TrayLabel()
        {
            var path = UseConfigDir("config-tray-label");
            string problem;
            bool failed;

            File.WriteAllText(path, "{ \"tray\": { \"mode\": \"multi\" } }", new UTF8Encoding(false));
            Equal("letters", AppConfig.Load(out problem, out failed).TrayLabel, "no label means letters");

            File.WriteAllText(path, "{ \"tray\": { \"label\": \"Percent\" } }", new UTF8Encoding(false));
            var c = AppConfig.Load(out problem, out failed);
            Check(!failed, "a percent label loads");
            Equal("percent", c.TrayLabel, "percent is read (any case)");

            Check(c.Save(), "save succeeds");
            Equal("percent", AppConfig.Load(out problem, out failed).TrayLabel, "percent survives a save");

            File.WriteAllText(path, "{ \"tray\": { \"label\": \"digits\" } }", new UTF8Encoding(false));
            Equal("letters", AppConfig.Load(out problem, out failed).TrayLabel, "an unknown label falls back to letters");
        }

        /// <summary>
        /// 5時間枠のリセット時刻は、既定では注意の使用率（行の色が変わる値）を超えたときだけ出す。
        /// リセットまでの残り時間には左右されない（0.11.0 までは残り 30 分からだった）。
        /// </summary>
        private static void ResetTimeDisplay()
        {
            var now = new DateTime(2026, 10, 3, 12, 0, 0, DateTimeKind.Utc);
            var cfg = new AppConfig();   // 5時間枠の注意は 80%
            Equal(ResetDisplay.Warn, cfg.ShowResets, "warn is the default");

            var high = new RateLimitStatus { FiveHourPct = 95, NextFiveHourResetUtc = now.AddHours(3) };
            Check(ResetDisplay.ShouldShow(high, cfg, now), "95% with 3 hours left is shown");

            var low = new RateLimitStatus { FiveHourPct = 10, NextFiveHourResetUtc = now.AddMinutes(10) };
            Check(!ResetDisplay.ShouldShow(low, cfg, now), "10% with 10 minutes left is not shown");

            var atWarn = new RateLimitStatus { FiveHourPct = 80, NextFiveHourResetUtc = now.AddHours(1) };
            Check(ResetDisplay.ShouldShow(atWarn, cfg, now), "exactly the warn value is shown, like the row colour");

            var past = new RateLimitStatus { FiveHourPct = 95, NextFiveHourResetUtc = now.AddMinutes(-5) };
            Check(!ResetDisplay.ShouldShow(past, cfg, now), "a reset that has already passed is not shown");

            var unknown = new RateLimitStatus { FiveHourPct = 95 };
            Check(!ResetDisplay.ShouldShow(unknown, cfg, now), "no estimate, nothing to show");

            cfg.FiveHourWarn = 50;
            var mid = new RateLimitStatus { FiveHourPct = 60, NextFiveHourResetUtc = now.AddHours(2) };
            Check(ResetDisplay.ShouldShow(mid, cfg, now), "follows the warn threshold set by the user");

            cfg.ShowResets = ResetDisplay.Always;
            Check(ResetDisplay.ShouldShow(low, cfg, now), "always shows at a low %");
            cfg.ShowResets = ResetDisplay.Never;
            Check(!ResetDisplay.ShouldShow(high, cfg, now), "never hides it at a high %");
        }

        private static void ResetTimeConfig()
        {
            var path = UseConfigDir("config-show-resets");
            string problem;
            bool failed;

            File.WriteAllText(path, "{ \"display\": { \"showResets\": \"auto\", \"resetLeadMinutes\": { \"fiveHour\": 30 } } }",
                              new UTF8Encoding(false));
            var c = AppConfig.Load(out problem, out failed);
            Check(!failed, "a 0.11.0 file loads");
            Equal(ResetDisplay.Warn, c.ShowResets, "auto from 0.11.0 reads as warn");

            Check(c.Save(), "save succeeds");
            var saved = File.ReadAllText(path);
            Check(!saved.Contains("resetLeadMinutes"), "resetLeadMinutes is no longer written");
            Equal(ResetDisplay.Warn, AppConfig.Load(out problem, out failed).ShowResets, "warn survives a save");

            File.WriteAllText(path, "{ \"display\": { \"showResets\": \"Always\" } }", new UTF8Encoding(false));
            Equal(ResetDisplay.Always, AppConfig.Load(out problem, out failed).ShowResets, "always is read (any case)");

            File.WriteAllText(path, "{ \"display\": { \"showResets\": \"sometimes\" } }", new UTF8Encoding(false));
            Equal(ResetDisplay.Warn, AppConfig.Load(out problem, out failed).ShowResets, "an unknown value falls back to warn");
        }

        /// <summary>
        /// HUD・ツールチップ・アイコンの数字は同じ丸め（x.5 は上へ）。
        /// 以前のツールチップは Math.Round（偶数丸め）で、42.5 が HUD と 1 ずれていた。
        /// </summary>
        private static void PercentRounding()
        {
            Equal("0", PercentText.Format(0), "0");
            Equal("5", PercentText.Format(5), "one digit stays one digit (no leading zero)");
            Equal("42", PercentText.Format(42.4), "42.4");
            Equal("43", PercentText.Format(42.5), "42.5 rounds up like the panel");
            Equal("3", PercentText.Format(2.5), "2.5 rounds up (Math.Round would give 2)");
            Equal("100", PercentText.Format(99.5), "99.5 becomes 100");
            Equal("100", PercentText.Format(100), "100 is not capped at 99");
        }

        /// <summary>
        /// 画面共有・撮影に写さない設定（2026-10-01）。既定はオンなので、キーの無い旧設定もオンで読む。
        /// </summary>
        private static void HideFromCaptureKey()
        {
            var path = UseConfigDir("config-hide-from-capture");
            string problem;
            bool failed;

            File.WriteAllText(path, "{ \"display\": { \"hideWhenFullscreen\": false } }", new UTF8Encoding(false));
            var old = AppConfig.Load(out problem, out failed);
            Check(!failed, "an older config still loads");
            Check(old.HideFromCapture, "no hideFromCapture means on (the default)");

            File.WriteAllText(path, "{ \"display\": { \"hideFromCapture\": false } }", new UTF8Encoding(false));
            var off = AppConfig.Load(out problem, out failed);
            Check(!off.HideFromCapture, "hideFromCapture: false is read");

            Check(off.Save(), "save succeeds");
            Check(!AppConfig.Load(out problem, out failed).HideFromCapture, "off survives a save");
            Check(!off.Clone().HideFromCapture, "Clone keeps it");
        }

        /// <summary>
        /// 2026-09-18 に足した設定（位置の基準、止まっている行を隠す、全画面で隠す）と、
        /// それらのキーが無い旧設定の読み方。
        /// </summary>
        private static void NewDisplayKeys()
        {
            var path = UseConfigDir("config-new-keys");

            // 旧設定（新しいキーが無い）: 位置は上端基準、全画面では隠す、止まっている行は出す。
            File.WriteAllText(path, "{ \"display\": { \"hudX\": 10, \"hudY\": 20 } }", new UTF8Encoding(false));
            string problem;
            bool failed;
            var old = AppConfig.Load(out problem, out failed);
            Check(!failed, "an older config still loads");
            Check(!old.HudAnchorBottom, "no hudAnchor means the top edge (as before)");
            Check(!old.HideStoppedSessions, "stopped sessions are shown by default");
            Check(old.HideWhenFullscreen, "hiding over full-screen apps is on by default");
            Check(!old.WasMissing, "the file was there");

            // 書いた値がそのまま読める。
            File.WriteAllText(path,
                "{ \"display\": { \"hudX\": 30, \"hudY\": 40, \"hudAnchor\": \"bottom\","
                + " \"hideStoppedSessions\": true, \"hideWhenFullscreen\": false } }",
                new UTF8Encoding(false));
            var set = AppConfig.Load(out problem, out failed);
            Check(set.HudAnchorBottom, "hudAnchor: bottom is read");
            Check(set.HideStoppedSessions, "hideStoppedSessions is read");
            Check(!set.HideWhenFullscreen, "hideWhenFullscreen is read");

            // 保存して読み直しても同じ（設定画面の OK で消えない）。
            Check(set.Save(), "save succeeds");
            var back = AppConfig.Load(out problem, out failed);
            Check(back.HudAnchorBottom && back.HideStoppedSessions && !back.HideWhenFullscreen,
                  "the three settings survive a save");
            Equal(40, back.HudY, "the saved position survives too");
            Check(old.HasHudPosition && back.HasHudPosition, "hudX / hudY mean a saved position");

            // 位置の未設定（2026-09-29）: マイナスの座標は有効な位置（左端・左のモニタ）。
            // 以前は -1 を未設定の印にしてマイナスを未設定と見ていたので、左端に置くと右下の隅へ飛んでいた。
            File.WriteAllText(path, "{ \"display\": { \"hudX\": -1800, \"hudY\": 300 } }", new UTF8Encoding(false));
            var left = AppConfig.Load(out problem, out failed);
            Check(left.HasHudPosition, "a negative x is still a saved position");
            Check(left.Save(), "save succeeds");
            var leftBack = AppConfig.Load(out problem, out failed);
            Check(leftBack.HasHudPosition && leftBack.HudX == -1800 && leftBack.HudY == 300,
                  "a negative x survives a save");

            File.WriteAllText(path, "{ \"display\": { \"hudX\": -1, \"hudY\": -1 } }", new UTF8Encoding(false));
            var legacy = AppConfig.Load(out problem, out failed);
            Check(!legacy.HasHudPosition, "the old -1, -1 still means no position");
            Check(legacy.Save(), "save succeeds");
            Check(!File.ReadAllText(path).Contains("\"hudX\""), "no position means no hudX / hudY in the file");
            Check(!AppConfig.Load(out problem, out failed).HasHudPosition, "and it stays unset");

            File.WriteAllText(path, "{ \"display\": { \"theme\": \"dark\" } }", new UTF8Encoding(false));
            Check(!AppConfig.Load(out problem, out failed).HasHudPosition, "no hudX / hudY means no position");

            // モデルとエフォート（2026-09-26）: 既定はオフ。行の段数（2026-09-29）: 既定は 1 段。知らない形は既定のまま。
            Check(!old.HudShowModel && !old.HudShowEffort, "model and effort are off by default");
            Equal("oneLine", old.HudRowLayout, "one line by default");
            File.WriteAllText(path, "{ \"display\": { \"showModel\": true, \"showEffort\": true, \"rowLayout\": \"twoline\" } }",
                              new UTF8Encoding(false));
            var model = AppConfig.Load(out problem, out failed);
            Check(model.HudShowModel && model.HudShowEffort, "showModel / showEffort are read");
            Equal("twoLine", model.HudRowLayout, "the layout is read (case-insensitive)");
            Check(model.Save(), "save succeeds");
            var modelText = File.ReadAllText(path);
            Check(modelText.Contains("\"rowLayout\"") && !modelText.Contains("\"modelLayout\""),
                  "only rowLayout is written back");
            var modelBack = AppConfig.Load(out problem, out failed);
            Check(modelBack.HudShowModel && modelBack.HudShowEffort && modelBack.HudRowLayout == "twoLine",
                  "and survives a save");
            File.WriteAllText(path, "{ \"display\": { \"rowLayout\": \"sideways\" } }", new UTF8Encoding(false));
            Equal("oneLine", AppConfig.Load(out problem, out failed).HudRowLayout, "an unknown layout keeps the default");

            // 0.6.x までの modelLayout は、rowLayout が無いときだけ引き継ぐ（column は 1 段、twoLine は 2 段）。
            File.WriteAllText(path, "{ \"display\": { \"modelLayout\": \"twoLine\" } }", new UTF8Encoding(false));
            Equal("twoLine", AppConfig.Load(out problem, out failed).HudRowLayout, "an old twoLine becomes two lines");
            File.WriteAllText(path, "{ \"display\": { \"modelLayout\": \"column\" } }", new UTF8Encoding(false));
            Equal("oneLine", AppConfig.Load(out problem, out failed).HudRowLayout, "an old column becomes one line");
            File.WriteAllText(path, "{ \"display\": { \"modelLayout\": \"twoLine\", \"rowLayout\": \"oneLine\" } }",
                              new UTF8Encoding(false));
            Equal("oneLine", AppConfig.Load(out problem, out failed).HudRowLayout, "rowLayout wins over modelLayout");

            // 名前の幅（2026-09-26）: 既定 180。0.2.0 までの hudWidth は同じ見た目になるよう換算する。
            Equal(HudLayout.DefaultNameWidth, old.HudNameWidth, "the name width defaults to 180");
            File.WriteAllText(path, "{ \"display\": { \"hudWidth\": 352, \"showBar\": true, \"showTokens\": true } }",
                              new UTF8Encoding(false));
            var fromPanel = AppConfig.Load(out problem, out failed);
            Equal(112, fromPanel.HudNameWidth, "an old hudWidth is converted (352 with tokens -> 112)");
            Check(fromPanel.Save(), "save succeeds");
            var savedText = File.ReadAllText(path);
            Check(savedText.Contains("\"nameWidth\"") && !savedText.Contains("\"hudWidth\""),
                  "only nameWidth is written back");
            Equal(112, AppConfig.Load(out problem, out failed).HudNameWidth, "and it survives a save");
            File.WriteAllText(path, "{ \"display\": { \"nameWidth\": 5, \"hudWidth\": 900 } }", new UTF8Encoding(false));
            Equal(HudLayout.MinNameWidth, AppConfig.Load(out problem, out failed).HudNameWidth,
                  "nameWidth wins over hudWidth and is clamped");

            // 形の手がかり（thresholds.marks）は既定でオン。古い設定にも無いので既定が効く。
            Check(old.LevelMarks, "the shape marks are on by default");
            File.WriteAllText(path, "{ \"thresholds\": { \"marks\": false } }", new UTF8Encoding(false));
            var noMarks = AppConfig.Load(out problem, out failed);
            Check(!noMarks.LevelMarks, "marks: false is read");
            Check(noMarks.Save(), "save succeeds");
            Check(!AppConfig.Load(out problem, out failed).LevelMarks, "and survives a save");

            // ファイルが無いときは「初めての起動」として分かる（初回の案内に使う）。
            var missing = UseConfigDir("config-first-run");
            Check(!File.Exists(missing), "no config file yet");
            var first = AppConfig.Load(out problem, out failed);
            Check(first.WasMissing, "a missing file is reported as the first run");
            Check(!failed && problem == null, "and is not treated as a problem");
        }

        /// <summary>
        /// 自動圧縮のウィンドウ（autoCompactWindow、トークン数）の読み書きと、0.9.0 までの compactThreshold（割合）の引き継ぎ。
        /// </summary>
        private static void CompactWindowConfig()
        {
            Equal(CompactWindow.Auto, new AppConfig().AutoCompactWindow, "default is Claude Code's default");

            var cases = new[]
            {
                // 0.9.0 までの割合。既定値と v0.1.1 までの仮の値は「既定」、利用者の値は 1M のモデルでのトークン数に。
                new { Name = "old-default", Json = "{ \"compactThreshold\": 0.967 }", Expected = CompactWindow.Auto },
                new { Name = "old-placeholder", Json = "{ \"compactThreshold\": 0.92 }", Expected = CompactWindow.Auto },
                new { Name = "old-own", Json = "{ \"compactThreshold\": 0.8 }", Expected = 800000L },
                new { Name = "old-out-of-range", Json = "{ \"compactThreshold\": 0.05 }", Expected = CompactWindow.Auto },
                new { Name = "none", Json = "{ \"language\": \"en\" }", Expected = CompactWindow.Auto },
                // 0.10.0 から。/autocompact と同じ書き方を受ける。
                new { Name = "new-number", Json = "{ \"autoCompactWindow\": 500000 }", Expected = 500000L },
                new { Name = "new-k", Json = "{ \"autoCompactWindow\": \"500k\" }", Expected = 500000L },
                new { Name = "new-auto", Json = "{ \"autoCompactWindow\": \"auto\" }", Expected = CompactWindow.Auto },
                new { Name = "new-unreadable", Json = "{ \"autoCompactWindow\": \"abc\" }", Expected = CompactWindow.Auto },
                new { Name = "new-wins", Json = "{ \"autoCompactWindow\": 300000, \"compactThreshold\": 0.8 }", Expected = 300000L },
            };
            foreach (var c in cases)
            {
                var path = UseConfigDir("compact-" + c.Name);
                File.WriteAllText(path, c.Json, new UTF8Encoding(false));
                string problem;
                bool failed;
                var loaded = AppConfig.Load(out problem, out failed);
                Check(!failed, c.Name + " loads");
                Equal(c.Expected, loaded.AutoCompactWindow, c.Name);
            }

            // 保存は新しいキーだけ。古いキーは書き戻さない。
            var saved = UseConfigDir("compact-saved");
            File.WriteAllText(saved, "{ \"compactThreshold\": 0.8 }", new UTF8Encoding(false));
            string p;
            bool f;
            Check(AppConfig.Load(out p, out f).Save(), "save succeeds");
            var text = File.ReadAllText(saved);
            Check(text.Contains("\"autoCompactWindow\": 800000"), "the carried-over value is written as tokens");
            Check(!text.Contains("compactThreshold"), "the old key is not written back");

            var auto = UseConfigDir("compact-saved-auto");
            File.WriteAllText(auto, "{ \"language\": \"en\" }", new UTF8Encoding(false));
            Check(AppConfig.Load(out p, out f).Save(), "save succeeds (default)");
            Check(File.ReadAllText(auto).Contains("\"autoCompactWindow\": \"auto\""), "the default is written as auto");
        }

        /// <summary>
        /// /autocompact と同じ書き方（公式ドキュメント: 200000、500k / 1M、100〜1000 の数字だけは千の単位、auto）。
        /// 範囲は 100K〜1M。小数・カンマは書かれていないので受けない。
        /// </summary>
        private static void CompactWindowParsing()
        {
            var good = new[]
            {
                new { Text = "500k", Tokens = 500000L },
                new { Text = "500K", Tokens = 500000L },
                new { Text = "1M", Tokens = 1000000L },
                new { Text = "1m", Tokens = 1000000L },
                new { Text = "500000", Tokens = 500000L },
                new { Text = "200", Tokens = 200000L },
                new { Text = "100", Tokens = 100000L },
                new { Text = "1000", Tokens = 1000000L },
                new { Text = " 300k ", Tokens = 300000L },
                new { Text = "auto", Tokens = CompactWindow.Auto },
                new { Text = "AUTO", Tokens = CompactWindow.Auto },
            };
            foreach (var g in good)
            {
                long tokens;
                Check(CompactWindow.TryParse(g.Text, out tokens), "'" + g.Text + "' is accepted");
                Equal(g.Tokens, tokens, "'" + g.Text + "'");
            }

            foreach (var bad in new[] { "50k", "2M", "99", "1001", "0.5M", "500,000", "", "abc", "5 0 0k" })
            {
                long tokens;
                Check(!CompactWindow.TryParse(bad, out tokens), "'" + bad + "' is refused");
            }
            long none;
            Check(!CompactWindow.TryParse(null, out none), "null is refused");

            Equal("500k", CompactWindow.Format(500000), "format 500k");
            Equal("1M", CompactWindow.Format(1000000), "format 1M");
            Equal("967k", CompactWindow.Format(967000), "format 967k");
            Equal("123456", CompactWindow.Format(123456), "format a count that is not whole thousands");

            // ウィンドウ: auto はいまの 1M のモデルで 400K、ほかはモデルの上限。設定した値は上限で切り詰める。
            Equal(400000L, CompactWindow.WindowFor(CompactWindow.Auto, 1000000, "claude-opus-5-5", 0), "auto on Opus 5.5 is 400K");
            Equal(1000000L, CompactWindow.WindowFor(CompactWindow.Auto, 1000000, "claude-opus-4-6", 0), "auto on Opus 4.6 is its limit");
            Equal(1000000L, CompactWindow.WindowFor(CompactWindow.Auto, 1000000, null, 0), "auto with no model is the limit");
            Equal(200000L, CompactWindow.WindowFor(CompactWindow.Auto, 200000, "claude-haiku-4-5", 0), "auto on a 200K model is its limit");
            Equal(1000000L, CompactWindow.WindowFor(1000000, 1000000, "claude-opus-5-5", 0), "/autocompact 1M");
            Equal(500000L, CompactWindow.WindowFor(500000, 1000000, "claude-opus-5-5", 0), "a set window on a 1M model");
            Equal(200000L, CompactWindow.WindowFor(500000, 200000, "claude-sonnet-4-5", 0), "a set window is capped at a smaller model's limit");

            // ウィンドウを超えたセッション（会話の再開・予定タスクなど）は上限をウィンドウとみなす。
            Equal(400000L, CompactWindow.WindowFor(CompactWindow.Auto, 1000000, "claude-opus-5-5", 400000), "at the window it is still 400K");
            Equal(1000000L, CompactWindow.WindowFor(CompactWindow.Auto, 1000000, "claude-opus-5-5", 400001), "past it, the limit");
            Equal(1000000L, CompactWindow.WindowFor(500000, 1000000, "claude-opus-5-5", 600000), "past a set window, the limit");

            // auto が 400K になるモデル（公式ドキュメントが挙げる系統と版）。
            foreach (var m in new[] { "claude-opus-5-5", "claude-opus-5", "claude-opus-4-8", "claude-opus-4-7", "claude-sonnet-5",
                                      "claude-sonnet-5-5", "claude-haiku-5-5", "claude-fable-5", "claude-fable-5-1",
                                      "claude-opus-4-7-20260101", "claude-opus-5-5[1m]", "Claude-Opus-5-5" })
                Check(CompactWindow.AutoIs400K(m), m + " is 400K on auto");
            foreach (var m in new[] { "claude-opus-4-6", "claude-sonnet-4-6", "claude-haiku-4-5-20251001", "claude-opus-4-5-20251101",
                                      "claude-mythos-5", "claude-example-6", "opus", "", null })
                Check(!CompactWindow.AutoIs400K(m), (m ?? "null") + " keeps its limit on auto");

            // 圧縮の位置: 400K と 1M はドキュメントの値、ほかはウィンドウそのもの。
            Equal(367000L, CompactWindow.PointFor(400000), "about 367K on a 400K window");
            Equal(967000L, CompactWindow.PointFor(1000000), "about 967K on a 1M window");
            Equal(200000L, CompactWindow.PointFor(200000), "a 200K model compacts at its limit");
            Equal(500000L, CompactWindow.PointFor(500000), "other windows are taken as they are");
        }

        /// <summary>
        /// % の分母は自動圧縮のウィンドウ（Desktop のインジケーターと同じ。105K / 400K で 26%、2026-12-06 利用者が確認）。
        /// 0.14.0 まではモデルの上限（1M）で、同じ会話を 10% と出していた。
        /// </summary>
        private static void ContextWindowDenominator()
        {
            var path = Path.Combine(_temp, "session-window.jsonl");
            File.WriteAllText(path, Usage("2026-12-06T00:42:00Z", "claude-opus-5-5", 4388, 0, 100000, 5) + "\n",
                              new UTF8Encoding(false));

            var row = SnapshotBuilder.BuildRow(path, "t", "id", "c", null, null, new LimitSources());
            Equal(1000000, row.ContextLimit.Value, "the model's limit is kept");
            Equal(400000, row.ContextWindow.Value, "the window is 400K on auto");
            Equal(26.1, row.ContextPct.Value, "the same % as Desktop (104,388 / 400,000)");

            var full = SnapshotBuilder.BuildRow(path, "t", "id", "c", null, null,
                                                new LimitSources { AutoCompactWindow = 1000000 });
            Equal(1000000, full.ContextWindow.Value, "/autocompact 1M");
            Equal(10.4, full.ContextPct.Value, "a % of 1M");

            var none = SnapshotBuilder.BuildRow(path, "t", "id", "c", null, null, null);
            Equal(400000, none.ContextWindow.Value, "no sources means auto");

            // 既定の 60 / 80 で: 300K は 75%（注意）、330K は 82.5%（危険）。
            var c = new AppConfig();
            Equal(0.60, c.ContextWarn, "the default warn is 60%");
            Equal(0.80, c.ContextDanger, "the default danger is 80%");
            Equal(Level.Warn, Levels.ForContext(new SessionRow { ContextTokens = 300000, ContextLimit = 1000000, ContextWindow = 400000 }, c),
                  "300K of 400K is warn");
            Equal(Level.Danger, Levels.ForContext(new SessionRow { ContextTokens = 330000, ContextLimit = 1000000, ContextWindow = 400000 }, c),
                  "330K of 400K is danger");
            Equal(Level.Normal, Levels.ForContext(new SessionRow { ContextTokens = 230000, ContextLimit = 1000000, ContextWindow = 400000 }, c),
                  "230K of 400K is normal");

            // 自動圧縮までの残りは 367K から（通知の本文）。
            var h = new Harness(30);
            h.Config.NotifyContext = NotifyLevels.Both;
            h.Config.NotifyFiveHour = new NotifyLevels(false, false);
            var snap = new Snapshot();
            var r = Row("w", 300000, 1000000, true);
            r.ContextWindow = 400000;
            r.ContextPct = 75;
            snap.Sessions.Add(r);
            h.Notifier.Check(snap, h.Config);
            h.Notifier.Pump();
            Check(h.Shown.Count == 1 && h.Shown[0].Contains("67,000") && h.Shown[0].Contains("75%"),
                  "367,000 - 300,000 = 67,000 at 75%: " + (h.Shown.Count > 0 ? h.Shown[0] : "(none)"));
        }

        /// <summary>
        /// 通知の設定（注意・危険）。0.9.0 までの true / false も読み、保存は新しい形。
        /// </summary>
        private static void NotifyLevelsConfig()
        {
            var path = UseConfigDir("notify-levels");
            File.WriteAllText(path,
                "{ \"notify\": { \"enabled\": { \"context\": { \"warn\": false, \"danger\": true },"
                + " \"fiveHour\": false, \"weekly\": { \"warn\": false } } } }",
                new UTF8Encoding(false));
            string problem;
            bool failed;
            var c = AppConfig.Load(out problem, out failed);
            Check(!failed, "loads");
            Check(!c.NotifyContext.Warn && c.NotifyContext.Danger, "context: danger only");
            Check(!c.NotifyFiveHour.Warn && !c.NotifyFiveHour.Danger, "an old false turns both off");
            Check(!c.NotifyWeekly.Warn && c.NotifyWeekly.Danger, "a missing level keeps its default (on)");

            var old = UseConfigDir("notify-levels-old");
            File.WriteAllText(old, "{ \"notify\": { \"enabled\": { \"context\": true } } }", new UTF8Encoding(false));
            var o = AppConfig.Load(out problem, out failed);
            Check(o.NotifyContext.Warn && o.NotifyContext.Danger, "an old true turns both on");
            Check(o.Save(), "save succeeds");
            Check(File.ReadAllText(old).Contains("\"warn\": true"), "saved in the new form");

            var d = new AppConfig();
            Check(d.NotifyContext.Warn && d.NotifyContext.Danger && d.NotifyFiveHour.Any && d.NotifyWeekly.Any,
                  "everything is on by default");
        }

        private static void BrokenConfig()
        {
            var path = UseConfigDir("config-broken");
            File.WriteAllText(path, "{ \"language\": ", new UTF8Encoding(false));

            string problem;
            bool failed;
            var c = AppConfig.Load(out problem, out failed);
            Check(failed, "reported as failed");
            Check(problem != null, "a problem message is returned");
            Check(File.Exists(path + ".bak"), "the broken file is kept as .bak");
            Equal("auto", c.Language, "defaults are returned");

            var missing = UseConfigDir("config-missing");
            string problem2;
            bool failed2;
            AppConfig.Load(out problem2, out failed2);
            Check(!failed2 && problem2 == null && !File.Exists(missing), "a missing file is not an error");
        }

        private static void ModelLimitsLookup()
        {
            Equal((int?)1000000, ModelLimits.Lookup("claude-opus-5"), "exact");
            Equal((int?)200000, ModelLimits.Lookup("claude-haiku-4-5-20251001"), "dated suffix");
            Equal((int?)null, ModelLimits.Lookup("claude-opus-4-1-20250805"), "unknown model");
            Equal((int?)null, ModelLimits.Lookup("claude-opus-4"), "a shorter name does not match a longer key");
            Equal((int?)null, ModelLimits.Lookup(null), "null");

            // ★ 前方一致の推測はしない（2026-09-25）。点付きの新しい版は、確かめるまで不明。
            Equal((int?)null, ModelLimits.Lookup("claude-fable-5-2"), "a newer point release is not guessed");
            Equal((int?)null, ModelLimits.Lookup("claude-opus-5-9"), "not guessed from claude-opus-5 either");
            Equal((int?)null, ModelLimits.Lookup("claude-opus-5-extra"), "only an 8-digit date counts as the same model");

            // 組み込みの 14 モデル（公式ドキュメントで確認した値）。
            var expected = new Dictionary<string, int>
            {
                { "claude-fable-5-1", 1000000 }, { "claude-mythos-5-1", 1000000 },
                { "claude-fable-5", 1000000 },   { "claude-mythos-5", 1000000 },
                { "claude-opus-5-5", 1000000 },  { "claude-opus-5", 1000000 },
                { "claude-opus-4-8", 1000000 },  { "claude-opus-4-7", 1000000 },
                { "claude-opus-4-6", 1000000 },  { "claude-opus-4-5-20251101", 200000 },
                { "claude-sonnet-5", 1000000 },  { "claude-sonnet-4-6", 1000000 },
                { "claude-sonnet-4-5-20250929", 200000 }, { "claude-haiku-4-5-20251001", 200000 },
            };
            foreach (var kv in expected)
                Equal((int?)kv.Value, ModelLimits.Lookup(kv.Key), "built in: " + kv.Key);
            var count = 0;
            foreach (var kv in ModelLimits.BuiltIn) count++;
            Equal(14, count, "the built-in table has 14 models");

            var overrides = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "claude-sonnet-5", 200000 },
                { "claude-new", 300000 },
                { "claude-new-2", 400000 },
            };
            Equal((int?)200000, ModelLimits.Lookup("claude-sonnet-5", overrides), "override wins over the table");
            Equal((int?)1000000, ModelLimits.Lookup("claude-opus-5", overrides), "table still used for others");
            Equal((int?)400000, ModelLimits.Lookup("claude-new-2-20270101", overrides), "a dated name matches its key");
            Equal((int?)null, ModelLimits.Lookup("claude-new-3", overrides), "settings are not matched by prefix either");

            // 出どころと、取得済みの値の順番（設定 → 組み込み → 公式ドキュメント）。
            var docs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "claude-future-7", 2000000 },
                { "claude-opus-5", 5 },
            };
            LimitSource source;
            Equal((int?)2000000, ModelLimits.Lookup("claude-future-7", overrides, docs, out source), "value from the docs");
            Equal(LimitSource.Docs, source, "source: docs");
            Equal((int?)1000000, ModelLimits.Lookup("claude-opus-5", overrides, docs, out source), "the built-in table wins over the docs");
            Equal(LimitSource.BuiltIn, source, "source: built in");
            ModelLimits.Lookup("claude-sonnet-5", overrides, docs, out source);
            Equal(LimitSource.Config, source, "source: config");
            ModelLimits.Lookup("claude-nothing-1", overrides, docs, out source);
            Equal(LimitSource.Unknown, source, "source: unknown");
        }

        /// <summary>公式ドキュメントのページの組み立てと読み取り（通信しない）。</summary>
        private static void ModelDocsParsing()
        {
            Equal("https://platform.claude.com/docs/en/models/opus-5-5/overview.md",
                  ModelDocs.PageUrl("claude-opus-5-5"), "page URL");
            Equal("https://platform.claude.com/docs/en/models/haiku-4-5/overview.md",
                  ModelDocs.PageUrl("claude-haiku-4-5-20251001"), "the date is dropped");
            Equal((string)null, ModelDocs.PageUrl("gpt-5"), "only claude- models");
            Equal((string)null, ModelDocs.PageUrl("claude-../../x"), "no odd characters in the URL");
            Equal((string)null, ModelDocs.PageUrl("claude-opus 5"), "no spaces");
            Equal((string)null, ModelDocs.PageUrl(null), "null");

            // 2026-09-25 に取得した実際のページの冒頭と同じ形。
            var opus55 = "---\ntitle: Claude Opus 5.5\n---\n\n# Claude Opus 5.5\n\nModel ID: `claude-opus-5-5`\n\n"
                       + "Context window: 1M tokens · Max output: 128K tokens · Input pricing: $4 / MTok\n";
            Equal((int?)1000000, ModelDocs.ParsePage(opus55, "claude-opus-5-5"), "1M");
            var haiku = "Model ID: `claude-haiku-4-5-20251001`\n\nContext window: 200K tokens · Max output: 64K tokens\n";
            Equal((int?)200000, ModelDocs.ParsePage(haiku, "claude-haiku-4-5"), "200K, dated ID on the page");
            Equal((int?)200000, ModelDocs.ParsePage(haiku, "claude-haiku-4-5-20251001"), "dated name too");
            Equal((int?)1500000, ModelDocs.ParsePage("Model ID: `claude-x-1`\nContext window: 1.5M tokens", "claude-x-1"), "decimal");

            Equal((int?)null, ModelDocs.ParsePage(opus55, "claude-opus-5"), "the page is for another model");
            Equal((int?)null, ModelDocs.ParsePage("Context window: 1M tokens", "claude-opus-5-5"), "no Model ID line");
            Equal((int?)null, ModelDocs.ParsePage("Model ID: `claude-opus-5-5`", "claude-opus-5-5"), "no window line");
            Equal((int?)null, ModelDocs.ParsePage("Model ID: `claude-x-1`\nContext window: 500M tokens", "claude-x-1"), "out of range");
            Equal((int?)null, ModelDocs.ParsePage("<html>Not found</html>", "claude-x-1"), "an error page");
            Equal((int?)null, ModelDocs.ParsePage(null, "claude-x-1"), "nothing downloaded");

            // 名前は front matter の title（2026-09-26 に 14 モデルのページで確認した形）。
            Equal("Claude Opus 5.5", ModelDocs.ParseName(opus55, "claude-opus-5-5"), "title from the front matter");
            Equal("Claude Opus 5.5", ModelDocs.ParseName(opus55.Replace("\n", "\r\n"), "claude-opus-5-5"), "CRLF");
            Equal("Claude X 1", ModelDocs.ParseName("---\ntitle: \"Claude X 1\"\n---\nModel ID: `claude-x-1`", "claude-x-1"),
                  "quotes are removed");
            Equal((string)null, ModelDocs.ParseName(opus55, "claude-opus-5"), "the page is for another model");
            Equal((string)null, ModelDocs.ParseName(haiku, "claude-haiku-4-5"), "no front matter");
            Equal((string)null, ModelDocs.ParseName("---\nurl: x\n---\ntitle: Body\nModel ID: `claude-x-1`", "claude-x-1"),
                  "a title outside the front matter is ignored");
            Equal((string)null, ModelDocs.ParseName("---\ntitle: " + new string('x', 60) + "\n---\nModel ID: `claude-x-1`",
                  "claude-x-1"), "too long");
        }

        /// <summary>取得係: 記録・24 時間の再確認・通知は 1 回だけ（通信は差し替える）。</summary>
        private static void ModelDocsFetching()
        {
            var dir = Path.Combine(_temp, "model-docs");
            var now = new DateTime(2026, 9, 25, 12, 0, 0, DateTimeKind.Utc);
            var requested = new List<string>();

            var f = new ModelDocsFetcher(dir, "test");
            f.Manual = true;
            f.Clock = () => now;
            f.Download = url =>
            {
                requested.Add(url);
                return url.Contains("/future-7/")
                    ? "---\ntitle: Claude Future 7\n---\nModel ID: `claude-future-7`\nContext window: 2M tokens" : null;
            };

            Equal(DocsLookupState.Off, f.StateFor("claude-future-7", false), "off when the setting is off");

            f.Request(new[] { "claude-future-7", "claude-missing-1", "claude-opus-5", "gpt-5" }, false);
            Equal(DocsLookupState.Pending, f.StateFor("claude-missing-1", true), "pending while queued");
            f.RunQueuedNow();

            Equal(2, requested.Count, "built-in and non-claude models are not fetched");
            Check(f.TakeChanged(), "a change is reported");
            Check(!f.TakeChanged(), "and only once");
            Equal(2000000, f.Limits()["claude-future-7"], "found value is kept");
            Equal("Claude Future 7", f.Names()["claude-future-7"], "and the page title with it");
            Equal(DocsLookupState.NotFound, f.StateFor("claude-missing-1", true), "missing model is not found");

            requested.Clear();
            f.Request(new[] { "claude-future-7", "claude-missing-1" }, false);
            f.RunQueuedNow();
            Equal(0, requested.Count, "nothing again within 24 hours, and a found model is never refetched");

            now = now.AddHours(24);
            f.Request(new[] { "claude-missing-1" }, false);
            f.RunQueuedNow();
            Equal(1, requested.Count, "a missing model is checked again after 24 hours");

            requested.Clear();
            f.Request(new[] { "claude-missing-1" }, true);
            f.RunQueuedNow();
            Equal(1, requested.Count, "Check now does not wait");

            Check(f.MarkNotified("claude-missing-1"), "first notice");
            Check(!f.MarkNotified("claude-missing-1"), "no second notice");

            // 記録ファイルから読み直しても同じ。
            var again = new ModelDocsFetcher(dir, "test");
            Equal(2000000, again.Limits()["claude-future-7"], "found value survives a restart");
            Equal("Claude Future 7", again.Names()["claude-future-7"], "the name survives a restart");
            Equal(DocsLookupState.NotFound, again.StateFor("claude-missing-1", true), "missing model survives a restart");
            Check(!again.MarkNotified("claude-missing-1"), "notices survive a restart");
            Check(again.UnknownSoFar().Contains("claude-missing-1"), "listed as unknown for the settings");
            Equal(1, again.Entries().Count, "one entry from the docs");

            File.WriteAllText(Path.Combine(dir, ModelDocsStore.FileName), "{ broken", new UTF8Encoding(false));
            Equal(0, new ModelDocsFetcher(dir, "test").Limits().Count, "a broken file reads as empty");
        }

        /// <summary>更新の確認: タグの読み取りと版の比較。v0.8.0 の形だけ受け付ける。</summary>
        private static void UpdateParsing()
        {
            Equal(new Version(0, 8, 0), UpdateCheck.ParseTag("v0.8.0"), "v0.8.0");
            Equal(new Version(1, 10, 2), UpdateCheck.ParseTag("v1.10.2"), "two-digit parts");
            Equal((Version)null, UpdateCheck.ParseTag("0.8.0"), "no v prefix");
            Equal((Version)null, UpdateCheck.ParseTag("v0.8.0-beta"), "a pre-release tag");
            Equal((Version)null, UpdateCheck.ParseTag("v0.8"), "two parts");
            Equal((Version)null, UpdateCheck.ParseTag(" v0.8.0"), "leading space");

            Equal(new Version(0, 8, 0), UpdateCheck.ParseLatest("{\"tag_name\":\"v0.8.0\",\"html_url\":\"https://example.com/\"}"),
                  "tag_name from the API response");
            Equal((Version)null, UpdateCheck.ParseLatest("{ broken"), "broken JSON");
            Equal((Version)null, UpdateCheck.ParseLatest("{\"message\":\"Not Found\"}"), "no tag_name");
            Equal((Version)null, UpdateCheck.ParseLatest(null), "no response");

            Equal(new Version(0, 7, 1), UpdateCheck.ParseCurrent("0.7.1+2d04e67abcdef"), "commit hash is dropped");
            Equal(new Version(0, 7, 1), UpdateCheck.ParseCurrent("0.7.1.0"), "four parts become three");
            Equal((Version)null, UpdateCheck.ParseCurrent("?"), "unreadable version");
            Check(UpdateCheck.Current != null, "this build's version is readable");

            Check(UpdateCheck.IsNewer(new Version(0, 10, 0), new Version(0, 9, 0)), "0.10.0 is newer than 0.9.0");
            Check(!UpdateCheck.IsNewer(new Version(0, 7, 1), UpdateCheck.ParseCurrent("0.7.1+abc")), "the same version is not newer");
            Check(!UpdateCheck.IsNewer(new Version(0, 7, 0), new Version(0, 7, 1)), "an older release is not newer");
            Check(!UpdateCheck.IsNewer(new Version(0, 8, 0), null), "unknown current version: no notice");

            Equal("https://github.com/utori7/ctxtray/releases/tag/v0.8.0", UpdateCheck.ReleaseUrl(new Version(0, 8, 0)),
                  "the page is built from the checked version");
        }

        /// <summary>更新の確認: 1 日 1 回・失敗なら 1 時間後・同じ版は 1 回だけ知らせる（通信は差し替える）。</summary>
        private static void UpdateChecking()
        {
            var dir = Path.Combine(_temp, "updates");
            var now = new DateTime(2026, 9, 29, 12, 0, 0, DateTimeKind.Utc);
            var requested = new List<string>();
            string response = "{\"tag_name\":\"v0.8.0\"}";

            Func<UpdateChecker> make = () =>
            {
                var c = new UpdateChecker(dir, "test");
                c.Manual = true;
                c.Clock = () => now;
                c.Current = new Version(0, 7, 1);
                c.Download = url => { requested.Add(url); return response; };
                return c;
            };

            var u = make();
            Equal(UpdateState.None, u.Status().State, "nothing checked yet");
            Check(!File.Exists(Path.Combine(dir, UpdateStore.FileName)), "no record file until a check runs");

            u.RequestIfDue();
            Equal(UpdateState.Checking, u.Status().State, "checking");
            u.RunNow();
            Equal(1, requested.Count, "one request");
            Equal(UpdateCheck.LatestUrl, requested[0], "only the GitHub releases API");
            Check(requested[0].StartsWith("https://" + UpdateCheck.Host + "/", StringComparison.Ordinal), "on api.github.com");
            Equal(UpdateState.Available, u.Status().State, "a newer version is available");
            Equal(new Version(0, 8, 0), u.Status().Latest, "latest version");
            Check(u.TakeChanged(), "a change is reported");
            Check(!u.TakeChanged(), "and only once");

            Equal(new Version(0, 8, 0), u.ToNotify(), "to be notified");
            u.MarkNotified(u.ToNotify());
            Equal((Version)null, u.ToNotify(), "not notified twice");

            requested.Clear();
            now = now.AddHours(23);
            u.RequestIfDue();
            u.RunNow();
            Equal(0, requested.Count, "not again within 24 hours");

            now = now.AddHours(1);
            response = null;   // 通信の失敗
            u.RequestIfDue();
            u.RunNow();
            Equal(1, requested.Count, "checked again after 24 hours");
            Equal(UpdateState.Failed, u.Status().State, "a failed check");
            Equal(new Version(0, 8, 0), u.Status().Latest, "the last known version is kept");

            requested.Clear();
            now = now.AddMinutes(59);
            u.RequestIfDue();
            u.RunNow();
            Equal(0, requested.Count, "a failure waits an hour");
            now = now.AddMinutes(1);
            response = "{\"tag_name\":\"v0.8.1\"}";
            u.RequestIfDue();
            u.RunNow();
            Equal(1, requested.Count, "retried after an hour");
            Equal(new Version(0, 8, 1), u.ToNotify(), "a newer release is notified again");

            requested.Clear();
            u.RequestNow();
            u.RunNow();
            Equal(1, requested.Count, "Check now does not wait");

            // 記録ファイルから読み直しても同じ。
            u.MarkNotified(new Version(0, 8, 1));
            var again = make();
            Equal(UpdateState.Available, again.Status().State, "the result survives a restart");
            Equal((Version)null, again.ToNotify(), "notices survive a restart");
            requested.Clear();
            again.RequestIfDue();
            again.RunNow();
            Equal(0, requested.Count, "a restart does not check again within 24 hours");

            // 手元がその版になれば「最新」。
            again.Current = new Version(0, 8, 1);
            Equal(UpdateState.UpToDate, again.Status().State, "up to date after updating");
            Equal((Version)null, again.ToNotify(), "nothing to notify when up to date");

            // 時計が戻されたら待たない。
            now = now.AddDays(-2);
            again.RequestIfDue();
            again.RunNow();
            Equal(1, requested.Count, "a clock moved back does not block checks");

            File.WriteAllText(Path.Combine(dir, UpdateStore.FileName), "{ broken", new UTF8Encoding(false));
            Equal(UpdateState.None, make().Status().State, "a broken file reads as empty");
            File.WriteAllText(Path.Combine(dir, UpdateStore.FileName),
                              "{\"checkedAt\":\"2026-09-29T00:00:00Z\",\"latest\":\"http://evil/\"}", new UTF8Encoding(false));
            Equal((Version)null, make().Status().Latest, "an edited record with a bad version is ignored");
        }

        /// <summary>
        /// 0.2.0 の記録（名前なし）: 名前を埋めるために 1 回だけ読み直す。上限は取り直さない。
        /// 失敗したら 24 時間おく。読めたら title が無くても以後は読まない。
        /// </summary>
        private static void ModelDocsNameBackfill()
        {
            var dir = Path.Combine(_temp, "model-docs-names");
            Directory.CreateDirectory(dir);
            // 0.2.0 が書いた形（name・nameChecked が無い）。
            File.WriteAllText(Path.Combine(dir, ModelDocsStore.FileName),
                "{ \"version\": 1, \"fetched\": {"
                + " \"claude-future-7\": { \"limit\": 2000000, \"fetchedAt\": \"2026-09-25T12:00:00Z\", \"url\": \"u\" },"
                + " \"claude-future-8\": { \"limit\": 1000000, \"fetchedAt\": \"2026-09-25T12:00:00Z\", \"url\": \"u\" },"
                + " \"claude-future-9\": { \"limit\": 1000000, \"fetchedAt\": \"2026-09-25T12:00:00Z\", \"url\": \"u\" } },"
                + " \"notFound\": {}, \"notified\": [] }",
                new UTF8Encoding(false));

            var now = new DateTime(2026, 9, 26, 12, 0, 0, DateTimeKind.Utc);
            var requested = new List<string>();
            var online = false;
            var f = new ModelDocsFetcher(dir, "test");
            f.Manual = true;
            f.Clock = () => now;
            f.Download = url =>
            {
                requested.Add(url);
                if (url.Contains("/future-7/"))
                    return "---\ntitle: Claude Future 7\n---\nModel ID: `claude-future-7`\nContext window: 1M tokens";
                if (url.Contains("/future-8/"))   // title の無いページ
                    return "Model ID: `claude-future-8`\nContext window: 1M tokens";
                return online ? "---\ntitle: Claude Future 9\n---\nModel ID: `claude-future-9`\nContext window: 1M tokens" : null;
            };

            Equal(0, f.Names().Count, "the old record has no names");
            f.RequestNames(new[] { "claude-future-7", "claude-future-8", "claude-future-9", "claude-unknown-1" });
            f.RunQueuedNow();

            Equal(3, requested.Count, "each nameless model is read once (unknown models are not touched here)");
            Equal("Claude Future 7", f.Names()["claude-future-7"], "the name is filled in");
            Equal(2000000, f.Limits()["claude-future-7"], "the window is kept, not refetched (the page says 1M)");
            Check(!f.Names().ContainsKey("claude-future-8"), "a page without a title leaves no name");
            Equal(1000000, f.Limits()["claude-future-9"], "a failed read keeps the window");
            Check(!f.UnknownSoFar().Contains("claude-future-9"), "and is not listed as unknown");

            requested.Clear();
            f.RequestNames(new[] { "claude-future-7", "claude-future-8", "claude-future-9" });
            f.RunQueuedNow();
            Equal(0, requested.Count, "no second read: found, no title, or failed within 24 hours");

            now = now.AddHours(24);
            online = true;
            f.RequestNames(new[] { "claude-future-7", "claude-future-8", "claude-future-9" });
            f.RunQueuedNow();
            Equal(1, requested.Count, "only the failed one is tried again after 24 hours");
            Equal("Claude Future 9", f.Names()["claude-future-9"], "and gets its name");

            var again = new ModelDocsFetcher(dir, "test");
            Equal(2, again.Names().Count, "names survive a restart");
            requested.Clear();
            again.Manual = true;
            again.Download = url => { requested.Add(url); return null; };
            again.RequestNames(new[] { "claude-future-7", "claude-future-8", "claude-future-9" });
            again.RunQueuedNow();
            Equal(0, requested.Count, "the checked mark survives a restart too");
        }

        /// <summary>通知のクリック: 動作を持つ通知はそれを返し、ほかは既定（null）。</summary>
        private static void NotifyClickAction()
        {
            var n = new ThresholdNotifier((t, b, i) => { });
            var now = new DateTime(2026, 9, 25, 0, 0, 0, DateTimeKind.Utc);
            n.Clock = () => now;

            var opened = false;
            n.ShowInfo("title", "body", () => opened = true);
            var action = n.TakeClickAction();
            Check(action != null, "the shown notice carries its action");
            if (action != null) action();
            Check(opened, "the action runs");
            Check(n.TakeClickAction() == null, "taken only once");

            now = now.AddSeconds(10);
            n.ShowInfo("title", "plain");
            Check(n.TakeClickAction() == null, "a plain notice keeps the default");
        }

        private static void RateStalled()
        {
            var stall = new RateStall();
            var sample = new DateTime(2026, 10, 2, 13, 3, 48, DateTimeKind.Utc);
            var t = sample.AddMinutes(1);

            Equal(RateFreshness.Current, stall.Apply(RateFreshness.Current, sample, t), "no use since the sample");

            // 長く使わずに戻ったとき: 記録は古いが、使い始めてからの時間で数える。
            var back = sample.AddHours(2);
            Equal(RateFreshness.Behind, stall.Apply(RateFreshness.Behind, sample, back), "first use after a long break");
            Equal(RateFreshness.Behind, stall.Apply(RateFreshness.Behind, sample, back.AddMinutes(19)), "19 minutes of use");
            Equal(RateFreshness.Stalled, stall.Apply(RateFreshness.Behind, sample, back.AddMinutes(20)), "20 minutes of use");

            // 新しい記録が来たら数え直す。
            var next = back.AddMinutes(31);
            Equal(RateFreshness.Behind, stall.Apply(RateFreshness.Behind, next, next.AddMinutes(1)), "a new sample starts over");
            Equal(RateFreshness.Behind, stall.Apply(RateFreshness.Behind, next, next.AddMinutes(20)), "counted from the first use, not the sample");
            Equal(RateFreshness.Stalled, stall.Apply(RateFreshness.Behind, next, next.AddMinutes(21)), "20 minutes after the first use");

            // Desktop を閉じたら参考値。開き直して同じ記録のままなら、また 0 から数える。
            Equal(RateFreshness.Reference, stall.Apply(RateFreshness.Reference, next, next.AddMinutes(32)), "Desktop closed");
            Equal(RateFreshness.Behind, stall.Apply(RateFreshness.Behind, next, next.AddMinutes(33)), "counting starts over after Reference");

            // 淡く（灰色で）出すのは参考値と止まっているときだけ。パネルとトレイアイコンが同じ判定を見る。
            Check(!RateStall.IsDimmed(RateFreshness.Current), "current rates keep their colour");
            Check(!RateStall.IsDimmed(RateFreshness.Behind), "behind (under 20 minutes) keeps its colour");
            Check(RateStall.IsDimmed(RateFreshness.Stalled), "stalled rates are grey");
            Check(RateStall.IsDimmed(RateFreshness.Reference), "reference rates are grey");
        }

        private static void RateSamples()
        {
            var root = Path.Combine(_temp, "rate");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "plan-usage-history.json"),
                "{\"version\":2,\"samples\":["
                + "{\"t\":1000000000000,\"org\":\"A\",\"u\":{\"fh\":90,\"sd\":50}},"
                + "{\"t\":1000000060000,\"org\":\"B\",\"u\":{\"fh\":10,\"sd\":5}},"
                + "{\"t\":1000000120000,\"org\":\"A\",\"u\":{\"fh\":95,\"sd\":51}},"
                + "{\"t\":1000000180000,\"org\":\"B\",\"u\":{\"fh\":0}},"
                + "{\"t\":1000000240000,\"org\":\"B\",\"u\":{\"fh\":12,\"sd\":6}}"
                + "]}", new UTF8Encoding(false));

            var diag = new Diagnostics();
            var samples = RateLimits.ReadSamples(root, diag);
            Equal(2, samples.Count, "only org B, without the sample that lacks sd");
            if (samples.Count == 2)
            {
                Equal(10, samples[0].FiveHourPct, "first B sample");
                Equal(12, samples[1].FiveHourPct, "latest B sample");
            }
            Check(diag.IsEmpty, "no diagnostics: " + diag.Summary);

            File.WriteAllText(Path.Combine(root, "plan-usage-history.json"),
                "{\"version\":2,\"samples\":[{\"t\":1000000000000,\"u\":{\"x\":1}}]}", new UTF8Encoding(false));
            var diag2 = new Diagnostics();
            Equal(0, RateLimits.ReadSamples(root, diag2).Count, "unknown format gives no samples (not 0%)");
            Check(!diag2.IsEmpty, "and says so in the diagnostics");
        }

        private static void AsciiJson()
        {
            var root = new JObj().Add("title", "認証まわり \"quoted\" 😀").Add("n", 1);
            var ascii = JObj.Write(root, true);
            var plain = JObj.Write(root);

            var onlyAscii = true;
            foreach (var ch in ascii) if (ch > 0x7E || (ch < 0x20 && ch != '\n')) onlyAscii = false;
            Check(onlyAscii, "ASCII-only output contains no other characters");
            Check(plain.Contains("認証"), "normal output keeps the characters");

            var parsed = Json.ParseObject(ascii);
            Equal("認証まわり \"quoted\" 😀", parsed == null ? null : Json.Str(parsed, "title"), "round trip");
        }

        // --- transcript --------------------------------------------------------

        private static void TranscriptLatest()
        {
            var path = Path.Combine(_temp, "session.jsonl");
            var lines = new[]
            {
                "{\"type\":\"user\",\"timestamp\":\"2026-09-16T12:00:00Z\",\"message\":{\"content\":\"hi\"}}",
                Usage("2026-09-16T12:00:05Z", "claude-opus-5", 100, 200, 300, 50),
                Usage("2026-09-16T12:01:00Z", "claude-opus-5", 1000, 2000, 3000, 70),
                // 中断されたターン。全部 0 なので拾わない。
                Usage("2026-09-16T12:02:00Z", "<synthetic>", 0, 0, 0, 0),
            };
            File.WriteAllText(path, string.Join("\n", lines) + "\n", new UTF8Encoding(false));

            var latest = Transcript.ReadLatest(path);
            Check(latest != null, "a usage line is found");
            if (latest == null) return;
            Equal(6000, latest.PromptTokens, "input + cache creation + cache read (output excluded)");
            Equal("claude-opus-5", latest.Model, "model of the last real turn");
            Equal(new DateTime(2026, 9, 16, 12, 1, 0, DateTimeKind.Utc), latest.AtUtc, "timestamp");
        }

        private static string Turn(string stop, string model = "claude-test")
        {
            return "{\"type\":\"assistant\",\"message\":{\"model\":\"" + model + "\",\"stop_reason\":\"" + stop
                 + "\",\"content\":[{\"type\":\"text\",\"text\":\"ok\"}]}}";
        }

        /// <summary>
        /// サブエージェントが動いているかは、最後の user / assistant 行で決める（Collect/Subagents.cs）。
        /// </summary>
        private static void SubagentRunning()
        {
            var now = DateTime.UtcNow;
            var toolResult = "{\"type\":\"user\",\"message\":{\"content\":[{\"type\":\"tool_result\",\"content\":\"x\"}]}}";
            var attachment = "{\"type\":\"attachment\",\"attachment\":{\"type\":\"todo\"}}";
            var meta = "{\"type\":\"user\",\"isMeta\":true,\"message\":{\"content\":\"context\"}}";

            Check(Subagents.JudgeRunning(new[] { Turn("tool_use") }, now, now), "a tool call: running");
            Check(Subagents.JudgeRunning(new[] { Turn("tool_use"), toolResult }, now, now), "a tool result: running");
            Check(!Subagents.JudgeRunning(new[] { Turn("tool_use"), toolResult, Turn("end_turn") }, now, now),
                  "the final answer: finished");
            Check(!Subagents.JudgeRunning(new[] { Turn("end_turn"), attachment, meta }, now, now),
                  "attachment and meta lines after the answer do not count");
            Check(Subagents.JudgeRunning(new[] { Turn("end_turn"),
                  "{\"type\":\"user\",\"message\":{\"content\":\"one more thing\"}}" }, now, now),
                  "resumed with SendMessage: running again");
            Check(!Subagents.JudgeRunning(new[] { Turn("tool_use"),
                  "{\"type\":\"user\",\"message\":{\"content\":\"[Request interrupted by user]\"}}" }, now, now),
                  "interrupted (text): finished");
            Check(!Subagents.JudgeRunning(new[] { Turn("tool_use"),
                  "{\"type\":\"user\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"[Request interrupted by user for tool use]\"}]}}" },
                  now, now), "interrupted (block): finished");
            Check(!Subagents.JudgeRunning(new[] { Turn("tool_use"), Turn("stop_sequence", "<synthetic>") }, now, now),
                  "an error turn: finished");
            Check(Subagents.JudgeRunning(new string[0], now, now), "nothing yet: just started");
            Check(!Subagents.JudgeRunning(new[] { Turn("tool_use") }, now.AddMinutes(-16), now),
                  "no write for 16 minutes: not running, whatever the end says");
            Check(Subagents.JudgeRunning(new[] { Turn("tool_use") }, now.AddMinutes(-14), now),
                  "a long tool call within 15 minutes: still running");

            // サブエージェントは end_turn ではなく SubagentHandback の呼び出しと結果で終わる
            // （Claude Code 2.1.299 の実物の形、2026-10-19）。呼び出しはブロックごとに別の行になる。
            var thinking = "{\"type\":\"assistant\",\"message\":{\"model\":\"claude-test\",\"content\":[{\"type\":\"thinking\",\"thinking\":\"\"}]}}";
            var read = Call("toolu_r", "Read");
            var handback = Call("toolu_h", "SubagentHandback");
            var handbackResult = Result("toolu_h");
            Check(!Subagents.JudgeRunning(new[] { read, Result("toolu_r"), thinking, handback, handbackResult, attachment },
                                          now, now), "the handback result: finished");
            Check(!Subagents.JudgeRunning(new[] { read, Result("toolu_r"), handback }, now, now),
                  "the handback call before its result: finished");
            Check(Subagents.JudgeRunning(new[] { handback, handbackResult, read, Result("toolu_r") }, now, now),
                  "another tool's result: running");
            Check(Subagents.JudgeRunning(new[] { read, Result("toolu_r"), handback, handbackResult,
                  "{\"type\":\"user\",\"message\":{\"content\":\"one more thing\"}}" }, now, now),
                  "resumed after the handback: running again");
            Check(Subagents.JudgeRunning(new[] { handbackResult }, now, now),
                  "a result whose call is out of reach: running");
            Check(Subagents.JudgeRunning(new[] { Call("toolu_a", "Read"), Call("toolu_b", "SubagentHandback"),
                  Result("toolu_a") }, now, now), "the result of a parallel call that is not the handback: running");
        }

        private static string Call(string id, string name)
        {
            return "{\"type\":\"assistant\",\"message\":{\"model\":\"claude-test\",\"stop_reason\":null,\"content\":"
                 + "[{\"type\":\"tool_use\",\"id\":\"" + id + "\",\"name\":\"" + name + "\",\"input\":{}}]}}";
        }

        private static string Result(string id)
        {
            return "{\"type\":\"user\",\"message\":{\"content\":[{\"tool_use_id\":\"" + id
                 + "\",\"type\":\"tool_result\",\"content\":\"ok\"}]}}";
        }

        private static string SubUsage(string stop, int tokens)
        {
            return "{\"type\":\"assistant\",\"timestamp\":\"2026-10-19T10:00:00Z\",\"message\":{\"model\":\"claude-test\","
                 + "\"stop_reason\":\"" + stop + "\",\"usage\":{\"input_tokens\":" + tokens
                 + ",\"cache_creation_input_tokens\":0,\"cache_read_input_tokens\":0,\"output_tokens\":10}}}";
        }

        private static void SubagentFiles()
        {
            var project = Path.Combine(_temp, "sub-project");
            var transcript = Path.Combine(project, "sess-1.jsonl");
            var dir = Path.Combine(project, "sess-1", "subagents");
            Directory.CreateDirectory(dir);
            File.WriteAllText(transcript, "", new UTF8Encoding(false));
            Equal(dir, Subagents.DirFor(transcript), "the folder sits beside the session transcript");

            var compact = "{\"type\":\"system\",\"subtype\":\"compact_boundary\",\"compactMetadata\":{\"trigger\":\"auto\"}}";
            // 本文に同じ言葉が出てくるだけの行は数えない。
            var mention = "{\"type\":\"user\",\"message\":{\"content\":\"what is compact_boundary?\"}}";

            var running = Path.Combine(dir, "agent-a1.jsonl");
            File.WriteAllText(running, string.Join("\n", new[] { mention, SubUsage("tool_use", 50000), compact,
                                                               SubUsage("tool_use", 150000) }) + "\n",
                              new UTF8Encoding(false));
            File.WriteAllText(Path.ChangeExtension(running, ".meta.json"),
                              "{\"agentType\":\"Explore\",\"description\":\"Find the parser\"}", new UTF8Encoding(false));

            var done = Path.Combine(dir, "agent-a2.jsonl");
            File.WriteAllText(done, SubUsage("end_turn", 20000) + "\n", new UTF8Encoding(false));

            var old = Path.Combine(dir, "agent-old.jsonl");
            File.WriteAllText(old, SubUsage("tool_use", 20000) + "\n", new UTF8Encoding(false));
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-1));

            var limits = new LimitSources { Config = new Dictionary<string, int> { { "claude-test", 200000 } } };
            var list = Subagents.Read(transcript, DateTime.UtcNow, limits);
            Equal(2, list.Count, "files not written for 15 minutes are not opened");

            var a1 = list.Find(x => x.AgentId == "a1");
            var a2 = list.Find(x => x.AgentId == "a2");
            Check(a1 != null && a2 != null, "both recent files are read");
            if (a1 == null || a2 == null) return;

            Check(a1.Running, "a1 is running");
            Check(!a2.Running, "a2 has answered");
            Equal("Explore", a1.AgentType, "type from the .meta.json");
            Equal("Find the parser", a1.Description, "description from the .meta.json");
            Check(a2.AgentType == null, "no .meta.json, no type");
            Equal(150000, a1.Tokens.Value, "tokens from the last turn");
            Equal(200000, a1.Limit.Value, "context window looked up like a session's");
            Equal(200000, a1.Window.Value, "the auto-compaction window is the limit for this model");
            Equal(75.0, a1.Pct.Value, "percentage of the window");
            Equal(1, a1.Compactions, "one compact_boundary line");

            // 追記分だけ読む。書きかけの行（改行の無い末尾）は次回に回す。
            File.AppendAllText(running, compact + "\n" + compact, new UTF8Encoding(false));
            Equal(2, Subagents.CountCompactions(running, DateTime.UtcNow), "the appended line is counted");
            File.AppendAllText(running, "\n", new UTF8Encoding(false));
            Equal(3, Subagents.CountCompactions(running, DateTime.UtcNow), "the finished line is counted next time");

            Equal(0, Subagents.Read(Path.Combine(project, "no-such.jsonl"), DateTime.UtcNow, limits).Count,
                  "no subagents folder, no subagents");
        }

        private static SubagentInfo Sub(double? pct, bool running = true, int compactions = 0, int tokens = 1000)
        {
            return new SubagentInfo { Pct = pct, Running = running, Compactions = compactions, Tokens = tokens };
        }

        private static void SubagentBadgeForms()
        {
            var cfg = new AppConfig { ContextWarn = 0.75, ContextDanger = 0.90 };

            var none = new SessionRow { ProcessAlive = true };
            none.Subagents.Add(Sub(40, false));
            Check(SubagentBadge.Summarize(none, cfg) == null, "finished subagents give no badge");

            var stopped = new SessionRow { ProcessAlive = false };
            stopped.Subagents.Add(Sub(40));
            Check(SubagentBadge.Summarize(stopped, cfg) == null, "a session that is not running gives no badge");

            var normal = new SessionRow { ProcessAlive = true };
            normal.Subagents.Add(Sub(41));
            normal.Subagents.Add(Sub(18));
            normal.Subagents.Add(Sub(60, false));
            var sum = SubagentBadge.Summarize(normal, cfg);
            Equal(2, sum.Running, "only running ones are counted");
            Equal(Level.Normal, sum.Level, "41% is normal");
            Equal("Sub 2", SubagentBadge.Text(sum, "Sub"), "normal: the count, without a percentage");

            var warn = new SessionRow { ProcessAlive = true };
            warn.Subagents.Add(Sub(22, true, 1, 2000));
            warn.Subagents.Add(Sub(null, true, 0, 9000));
            warn.Subagents.Add(Sub(84.2));
            sum = SubagentBadge.Summarize(warn, cfg);
            Equal(Level.Warn, sum.Level, "the largest one sets the level");
            Check(sum.Compacted, "a compaction in any of them is shown");
            Equal("Sub 3 · 84% ↻", SubagentBadge.Text(sum, "Sub"), "warn: the percentage and the compaction mark");
            Equal(84.2, sum.Items[0].Pct.Value, "the details list the largest first");
            Check(!sum.Items[2].Pct.HasValue, "and unknown windows last");

            var danger = new SessionRow { ProcessAlive = true };
            danger.Subagents.Add(Sub(93));
            Equal(Level.Danger, SubagentBadge.Summarize(danger, cfg).Level, "93% is danger");

            // 名前の幅の下限は Widest で測る。既定の上限（20 件）までと 99% までの札は、どれも Widest より長くならない
            // （字数で比べる。数字は同じ幅の書体が多く、桁数が同じなら幅も同じ）。
            var longest = 0;
            for (var n = 1; n <= 20; n++)
            {
                var row = new SessionRow { ProcessAlive = true };
                for (var i = 0; i < n; i++) row.Subagents.Add(Sub(i == 0 ? 99.4 : 10, true, 1));
                longest = Math.Max(longest, SubagentBadge.Text(SubagentBadge.Summarize(row, cfg), "Sub").Length);
            }
            Equal(SubagentBadge.Widest("Sub").Length, longest, "the widest label is the one the minimum is measured with");
        }

        private static void ShowSubagentsKey()
        {
            var path = UseConfigDir("config-subagents");
            string problem;
            bool failed;

            File.WriteAllText(path, "{ \"display\": { \"theme\": \"dark\" } }", new UTF8Encoding(false));
            Check(AppConfig.Load(out problem, out failed).HudShowSubagents, "on by default");

            File.WriteAllText(path, "{ \"display\": { \"showSubagents\": false } }", new UTF8Encoding(false));
            var off = AppConfig.Load(out problem, out failed);
            Check(!off.HudShowSubagents, "showSubagents is read");
            Check(off.Save(), "save succeeds");
            Check(!AppConfig.Load(out problem, out failed).HudShowSubagents, "and survives a save");
            Check(!off.Clone().HudShowSubagents, "a copy keeps it");
        }

        /// <summary>
        /// 幅は名前の幅。どの列もオンにした分だけパネルが広がり、名前は縮まない（2026-09-26）。
        /// </summary>
        private static void HudWidths()
        {
            Equal(352, HudLayout.PanelWidth(180, true, false, 0), "the default panel is 352, as before");
            Equal(352 + 78, HudLayout.PanelWidth(180, true, true, 0), "token counts widen the panel");
            // 0.6.x までの 60 では「169k/200k」が切れた。70 あれば収まる（12.5px で 67〜68px、2026-09-29 実測）。
            Equal(70, HudLayout.Tokens, "the token column fits 200k/200k");
            Equal(352 + 132, HudLayout.PanelWidth(180, true, false, HudLayout.ModelColumn(true, true)),
                  "so does the model column");
            Equal(352 - 92, HudLayout.PanelWidth(180, false, false, 0), "turning the bar off narrows it");
            Equal(28 + 70 + 8 + 44, HudLayout.PanelWidth(10, false, false, 0), "the name is never narrower than 70");

            Equal(124, HudLayout.ModelColumn(true, true), "model and effort");
            Equal(72, HudLayout.ModelColumn(true, false), "model only");
            Equal(52, HudLayout.ModelColumn(false, true), "effort only");
            Equal(0, HudLayout.ModelColumn(false, false), "neither");

            // 0.2.0 までの hudWidth からの換算は、当時と同じ見た目になる。
            Equal(180, HudLayout.NameWidthFromPanel(352, true, false), "default settings");
            Equal(112, HudLayout.NameWidthFromPanel(352, true, true), "with token counts (the name was squeezed)");
            // 名前の幅は当時の列の幅（60）で換算するので、名前は当時と同じ。パネルは列が広がった 10 だけ広い。
            Equal(352 + 132 + 10, HudLayout.PanelWidth(HudLayout.NameWidthFromPanel(352, true, true), true, true,
                  HudLayout.ModelColumn(true, true)), "0.2.x with every column on: the same name, a 10 wider token column");
            Equal(70, HudLayout.NameWidthFromPanel(240, true, true), "too narrow becomes 70");
        }

        /// <summary>
        /// エフォート: transcript の行のトップレベルから読み、無ければタブ記録の値（2026-09-26）。
        /// モデル名: 確かめた表示名があればそれ、無ければ null（画面は ID のまま）。
        /// </summary>
        private static void TranscriptEffort()
        {
            var path = Path.Combine(_temp, "session-effort.jsonl");
            var lines = new[]
            {
                Usage("2026-09-26T09:00:00Z", "claude-opus-5-5", 10, 20, 30, 5).Replace("{\"type\"", "{\"effort\":\"medium\",\"type\""),
                Usage("2026-09-26T09:01:00Z", "claude-opus-5-5", 10, 20, 30, 5).Replace("{\"type\"", "{\"effort\":\"xhigh\",\"type\""),
            };
            File.WriteAllText(path, string.Join("\n", lines) + "\n", new UTF8Encoding(false));

            var latest = Transcript.ReadLatest(path);
            Equal("xhigh", latest == null ? null : latest.Effort, "effort of the last turn (switched mid-session)");

            var row = SnapshotBuilder.BuildRow(path, "t", "id", "c", "claude-opus-5", "high", null);
            Equal("xhigh", row.Effort, "the transcript wins over the tab record");
            Equal("claude-opus-5-5", row.Model, "and so does the model");
            Equal("Opus 5.5", row.ModelName, "a checked display name");

            // 古い版の行（effort が無い）なら、タブ記録の値を使う。外部セッションはタブ記録も無いので空。
            var oldPath = Path.Combine(_temp, "session-no-effort.jsonl");
            File.WriteAllText(oldPath, Usage("2026-09-26T09:00:00Z", "claude-example-6", 10, 20, 30, 5) + "\n",
                              new UTF8Encoding(false));
            var old = SnapshotBuilder.BuildRow(oldPath, "t", "id", "c", null, "high", null);
            Equal("high", old.Effort, "falls back to the tab record");
            Equal((string)null, SnapshotBuilder.BuildRow(oldPath, "t", "id", "c", null, null, null).Effort,
                  "nothing to show without either");
            Equal((string)null, old.ModelName, "an unchecked model has no display name (the ID is shown)");
        }

        /// <summary>表示名の照合（分母と同じ規則）と、行・札に出す文字列。</summary>
        private static void ModelDisplayNames()
        {
            Equal("Opus 5.5", ModelLimits.DisplayName("claude-opus-5-5"), "built-in name");
            Equal("Haiku 4.5", ModelLimits.DisplayName("claude-haiku-4-5-20251001"), "dated ID");
            Equal("Opus 5", ModelLimits.DisplayName("claude-opus-5"), "not a prefix match (claude-opus-5 is its own entry)");
            Equal((string)null, ModelLimits.DisplayName("claude-opus-5-9"), "no guessing for an unknown point release");
            Equal((string)null, ModelLimits.DisplayName(null), "null");

            var docs = new Dictionary<string, string> { { "claude-future-7", "Claude Future 7" } };
            Equal("Future 7", ModelLimits.DisplayName("claude-future-7", docs), "a name from the docs");
            Equal("Opus 5.5", ModelLimits.DisplayName("claude-opus-5-5", new Dictionary<string, string>
                  { { "claude-opus-5-5", "Claude Something Else" } }), "the built-in table comes first");

            Equal("Claude", ModelLimits.ShortName("Claude"), "a bare Claude is kept");
            Equal("Example", ModelLimits.ShortName("Example"), "names without the prefix are kept");

            foreach (var kv in ModelLimits.BuiltIn)
                Check(ModelLimits.DisplayName(kv.Key) != null, "every built-in model has a name: " + kv.Key);

            var both = new SessionRow { Model = "claude-opus-5-5", ModelName = "Opus 5.5", Effort = "high" };
            Equal("Opus 5.5 · high", ModelText.Format(both), "name and effort");
            Equal("Opus 5.5", ModelText.Format(both, true, false), "model only (setting)");
            Equal("high", ModelText.Format(both, false, true), "effort only (setting)");
            Equal((string)null, ModelText.Format(both, false, false), "both off");
            Equal("claude-example-6 · high", ModelText.Format(new SessionRow
                  { Model = "claude-example-6", Effort = "high" }), "the ID when there is no name");
            Equal("Opus 5.5", ModelText.Format(new SessionRow
                  { Model = "claude-opus-5-5", ModelName = "Opus 5.5" }), "no effort recorded");
            Equal((string)null, ModelText.Format(new SessionRow()), "neither recorded");
        }

        private static string Usage(string at, string model, int input, int creation, int read, int output)
        {
            return "{\"type\":\"assistant\",\"timestamp\":\"" + at + "\",\"message\":{\"model\":\"" + model
                 + "\",\"usage\":{\"input_tokens\":" + input + ",\"cache_creation_input_tokens\":" + creation
                 + ",\"cache_read_input_tokens\":" + read + ",\"output_tokens\":" + output + "}}}";
        }

        // --- プロセス ----------------------------------------------------------

        private static LiveProcess Proc(int pid, string session, string entrypoint, long startedAt, bool alive = true)
        {
            return new LiveProcess
            {
                Pid = pid,
                SessionId = session,
                Entrypoint = entrypoint,
                StartedAtMs = startedAt,
                Alive = alive,
            };
        }

        private static void TabProcessChoice()
        {
            // 実際に起きた並び: Desktop のプロセスの後に、同じ会話を再開した VS Code のプロセスを読む。
            var procs = new List<LiveProcess>
            {
                Proc(14832, "shared", "claude-desktop", 100),
                Proc(7108, "shared", "claude-vscode", 200),
                Proc(13280, "vscode-only", "claude-vscode", 300),
                Proc(500, "exited", "claude-desktop", 50, false),
                Proc(600, null, "cli", 60),
            };
            var map = Sessions.AliveBySession(procs);
            Equal(14832, map.ContainsKey("shared") ? map["shared"].Pid : 0,
                  "the Desktop process wins over a later VS Code one");
            Equal(13280, map.ContainsKey("vscode-only") ? map["vscode-only"].Pid : 0,
                  "a session with only a VS Code process keeps it");
            Check(!map.ContainsKey("exited"), "exited processes are left out");
            Equal(2, map.Count, "processes without a session id are left out");

            procs.Reverse();
            var reversed = Sessions.AliveBySession(procs);
            Equal(14832, reversed.ContainsKey("shared") ? reversed["shared"].Pid : 0,
                  "the same choice when the files are read in the other order");

            var twoCli = new List<LiveProcess> { Proc(2, "s", "cli", 200), Proc(1, "s", "cli", 100) };
            Equal(2, Sessions.AliveBySession(twoCli)["s"].Pid, "same kind: the later start wins");
            twoCli.Reverse();
            Equal(2, Sessions.AliveBySession(twoCli)["s"].Pid, "same kind, other order");

            Equal(0, Sessions.AliveBySession(null).Count, "null gives an empty map");
        }

        // --- --watch-status ----------------------------------------------------

        private static void StatusWatchRecord()
        {
            // Claude Code 2.1.288 が書いた実物（値は変えてある）。
            var o = Json.ParseObject(
                "{\"pid\":134,\"sessionId\":\"7ad76d82-d9ce-5e22-aaf4-62ba98cbfaba\",\"cwd\":\"C:\\\\Users\\\\me\\\\secret\"," +
                "\"startedAt\":1790998040223,\"procStart\":\"525\",\"version\":\"2.1.288\",\"peerProtocol\":1," +
                "\"peerFeatures\":[\"notify_idle\",\"artifact_yield\"],\"kind\":\"interactive\",\"entrypoint\":\"claude-desktop\"," +
                "\"pidDomain\":\"linux:abc:pid:[4026531836]\",\"messagingSocketPath\":\"/tmp/cc-socks/134.sock\"," +
                "\"name\":\"my-secret-project\",\"nameSource\":\"derived\",\"nameSince\":1790998040223," +
                "\"updatedAt\":1790998068316,\"status\":\"busy\",\"statusUpdatedAt\":1790998068316," +
                "\"note\":\"free text with spaces\",\"extra\":{\"b\":1,\"a\":\"x y\"}}");
            var s = StatusWatch.FromRecord(o);

            Equal("busy", s.Status, "status is read");
            Equal(1790998068316L, s.StatusUpdatedAtMs, "statusUpdatedAt is read");
            Equal("7ad76d82", s.ShortId, "the session id is shortened to 8 characters");
            Equal("claude-desktop", s.Entrypoint, "entrypoint");
            Equal("2.1.288", s.Version, "version");
            Equal("interactive", s.Fields.ContainsKey("kind") ? s.Fields["kind"] : null, "unknown short values are shown");
            Equal("[notify_idle,artifact_yield]", s.Fields.ContainsKey("peerFeatures") ? s.Fields["peerFeatures"] : null,
                  "arrays of short values are shown");
            Equal("1", s.Fields.ContainsKey("peerProtocol") ? s.Fields["peerProtocol"] : null, "numbers that are not times");
            Equal("<text 21>", s.Fields.ContainsKey("note") ? s.Fields["note"] : null, "free text is reduced to its length");
            Equal("<text 3>", s.Fields.ContainsKey("extra.a") ? s.Fields["extra.a"] : null, "objects are opened one level");
            Equal("1", s.Fields.ContainsKey("extra.b") ? s.Fields["extra.b"] : null, "objects are opened one level (2)");
            Check(!s.Fields.ContainsKey("extra"), "an opened object has no line of its own");

            foreach (var key in new[] { "cwd", "name", "sessionId", "messagingSocketPath", "pidDomain",
                                        "startedAt", "updatedAt", "nameSince", "statusUpdatedAt", "status", "pid" })
                Check(!s.Fields.ContainsKey(key), key + " is not in the fields");

            var all = StatusWatch.Describe(s);
            Check(all.IndexOf("secret", StringComparison.Ordinal) < 0, "names and paths never reach the output");

            var old = StatusWatch.FromRecord(Json.ParseObject("{\"pid\":5,\"sessionId\":\"abc\",\"entrypoint\":\"cli\"}"));
            Equal<string>(null, old.Status, "older versions without status give null");
            Equal("abc", old.ShortId, "short ids stay as they are");

            // タブの記録では status も項目として出す。
            var fields = new SortedDictionary<string, string>(StringComparer.Ordinal);
            StatusWatch.Sanitize(Json.ParseObject(
                "{\"sessionId\":\"local_1\",\"cliSessionId\":\"7ad7\",\"title\":\"Fix the secret\",\"cwd\":\"C:\\\\x\"," +
                "\"model\":\"claude-opus-5-5\",\"status\":\"waiting\",\"lastActivityAt\":1790998040223,\"isArchived\":false}"),
                "tab.", fields);
            Equal("waiting", fields.ContainsKey("tab.status") ? fields["tab.status"] : null, "a tab's status is shown");
            Equal("claude-opus-5-5", fields.ContainsKey("tab.model") ? fields["tab.model"] : null, "a tab's model");
            Equal("false", fields.ContainsKey("tab.isArchived") ? fields["tab.isArchived"] : null, "booleans");
            Check(!fields.ContainsKey("tab.title") && !fields.ContainsKey("tab.cwd"), "a tab's title and folder are left out");
            Check(!fields.ContainsKey("tab.lastActivityAt"), "a tab's times are left out");

            // Desktop 2.1.286 のタブの記録の形（値は変えてある）。ID は番号に置き換え、入れ子は 1 段だけ開く。
            var ids = new IdAliases();
            var tabFields = new SortedDictionary<string, string>(StringComparer.Ordinal);
            StatusWatch.Sanitize(Json.ParseObject(
                "{\"bridgeSessionIds\":[\"session_01AbCdEfGhIjKlMnOpQrStUv\"]," +
                "\"lastAssistantUuid\":\"1f0e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b\"," +
                "\"postTurnSummary\":{\"needs_action\":true,\"status_category\":\"awaiting_input\",\"status_detail\":\"Asked about the secret\"," +
                "\"summarizes_uuid\":\"1f0e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b\"}," +
                "\"postTurnSummaryFor\":\"1f0e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b\"," +
                "\"toolSurfaceSnapshot\":{\"recordedAt\":1790998040223,\"familyHashes\":{\"a\":\"x\"}}," +
                "\"spawnSeed\":{},\"permissionMode\":\"skip_all_permission_checks\",\"model\":\"claude-opus-5-5\"}"),
                "tab.", tabFields, ids);
            Func<string, string> get = k => tabFields.ContainsKey(k) ? tabFields[k] : null;
            Equal("[id#1]", get("tab.bridgeSessionIds"), "ids inside arrays are replaced");
            Equal("id#2", get("tab.lastAssistantUuid"), "a uuid is replaced");
            Equal("id#2", get("tab.postTurnSummaryFor"), "the same id gets the same number");
            Equal("id#2", get("tab.postTurnSummary.summarizes_uuid"), "the same id inside an object");
            Equal("true", get("tab.postTurnSummary.needs_action"), "a nested boolean");
            Equal("awaiting_input", get("tab.postTurnSummary.status_category"), "a nested short value");
            Equal("<text 22>", get("tab.postTurnSummary.status_detail"), "nested free text is reduced to its length");
            Equal("{a}", get("tab.toolSurfaceSnapshot.familyHashes"), "deeper objects show their keys only");
            Check(!tabFields.ContainsKey("tab.toolSurfaceSnapshot.recordedAt"), "nested times are left out");
            Equal("{}", get("tab.spawnSeed"), "an empty object");
            Equal("skip_all_permission_checks", get("tab.permissionMode"), "long names with short parts are not ids");
            Equal("claude-opus-5-5", get("tab.model"), "model names are not ids");
            foreach (var kv in tabFields)
                Check(kv.Value.IndexOf("session_01", StringComparison.Ordinal) < 0 &&
                      kv.Value.IndexOf("1f0e2d3c", StringComparison.Ordinal) < 0 &&
                      kv.Value.IndexOf("secret", StringComparison.Ordinal) < 0, kv.Key + " shows no id or text");
            Equal("<id>", StatusWatch.Value("session_01AbCdEfGhIjKlMnOpQrStUv"), "without aliases, ids are hidden");

            // waitingFor だけは、英字と空白の短い定型文なら中身を出す（回答待ちと承認待ちを見分けるため）。
            var waiting = new SortedDictionary<string, string>(StringComparer.Ordinal);
            StatusWatch.Sanitize(Json.ParseObject(
                "{\"waitingFor\":\"tool approval\",\"note\":\"tool approval\"}"), "", waiting);
            Equal("\"tool approval\"", waiting.ContainsKey("waitingFor") ? waiting["waitingFor"] : null, "a waitingFor phrase is shown");
            Equal("<text 13>", waiting.ContainsKey("note") ? waiting["note"] : null, "the same phrase in another field is not");
            foreach (var text in new[] { "edit C:\\Users\\me\\secret.txt", "run rm -rf secret", "approve 3 tools",
                                         "a very long phrase that goes on and on past forty letters" })
            {
                var w = new SortedDictionary<string, string>(StringComparer.Ordinal);
                StatusWatch.Sanitize(new Dictionary<string, object> { { "waitingFor", text } }, "", w);
                Equal("<text " + text.Length + ">", w.ContainsKey("waitingFor") ? w["waitingFor"] : null,
                      "a waitingFor with digits, symbols or paths is reduced to its length: " + text.Length);
            }
            var single = new SortedDictionary<string, string>(StringComparer.Ordinal);
            StatusWatch.Sanitize(new Dictionary<string, object> { { "waitingFor", "approval" } }, "", single);
            Equal("approval", single.ContainsKey("waitingFor") ? single["waitingFor"] : null, "a one-word waitingFor stays a plain value");
        }

        private static void StatusWatchTail()
        {
            const string ToolUse =
                "{\"type\":\"assistant\",\"message\":{\"stop_reason\":\"tool_use\",\"content\":[" +
                "{\"type\":\"thinking\",\"thinking\":\"secret\"},{\"type\":\"tool_use\",\"name\":\"Bash\",\"input\":{\"command\":\"rm secret\"}}]}}";
            const string ToolResult =
                "{\"type\":\"user\",\"message\":{\"content\":[{\"type\":\"tool_result\",\"content\":\"secret\"}]}}";
            const string ToolError =
                "{\"type\":\"user\",\"message\":{\"content\":[{\"type\":\"tool_result\",\"is_error\":true,\"content\":\"secret\"}]}}";
            const string Prompt = "{\"type\":\"user\",\"message\":{\"content\":\"please do the secret thing\"}}";
            const string Interrupt =
                "{\"type\":\"user\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"[Request interrupted by user for tool use]\"}]}}";
            const string EndTurn =
                "{\"type\":\"assistant\",\"message\":{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"text\",\"text\":\"secret\"}]}}";
            const string Meta = "{\"type\":\"user\",\"isMeta\":true,\"message\":{\"content\":\"secret\"}}";
            const string Attachment = "{\"type\":\"attachment\",\"attachment\":{\"type\":\"todo_reminder\"}}";
            const string System = "{\"type\":\"system\",\"subtype\":\"turn_duration\"}";

            Equal("assistant[thinking,tool_use:Bash] stop=tool_use",
                  StatusWatch.SummarizeTail(new[] { Prompt, ToolUse }), "a pending tool call");
            Equal("user[tool_result]", StatusWatch.SummarizeTail(new[] { ToolUse, ToolResult }), "a tool result");
            Equal("user[tool_result:error]", StatusWatch.SummarizeTail(new[] { ToolUse, ToolError }), "a failed tool");
            Equal("user[prompt]", StatusWatch.SummarizeTail(new[] { EndTurn, Prompt }), "a prompt");
            Equal("user[interrupt]", StatusWatch.SummarizeTail(new[] { ToolUse, Interrupt }), "an interrupt");
            Equal("user[meta]", StatusWatch.SummarizeTail(new[] { EndTurn, Meta }), "meta lines");
            Equal("assistant[text] stop=end_turn  +attachment:todo_reminder,system:turn_duration",
                  StatusWatch.SummarizeTail(new[] { Prompt, EndTurn, Attachment, System, "{not json" }),
                  "later lines of other kinds, in order");
            Equal("+system:turn_duration", StatusWatch.SummarizeTail(new[] { System }), "no user or assistant line");
            Equal("empty", StatusWatch.SummarizeTail(new string[0]), "an empty transcript");

            var all = StatusWatch.SummarizeTail(new[] { Prompt, ToolUse, ToolResult, EndTurn, Meta });
            Check(all.IndexOf("secret", StringComparison.Ordinal) < 0, "conversation text never reaches the output");
        }

        private static void StatusWatchChanges()
        {
            Func<string, long, string, WatchedSession> make = (status, at, last) =>
            {
                var w = new WatchedSession { Pid = 1, ShortId = "abcd1234", Status = status, StatusUpdatedAtMs = at, Tail = last };
                w.Fields["kind"] = "interactive";
                return w;
            };
            var now = new DateTime(2026, 10, 3, 0, 0, 10, DateTimeKind.Utc);
            var nowMs = (long)(now - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;

            var busy = make("busy", nowMs - 12500, "user[prompt]");
            var idle = make("idle", nowMs - 300, "assistant[text] stop=end_turn");

            var lines = StatusWatch.Changes(busy, idle, now);
            Equal(1, lines.Count, "one line for a status change");
            Equal("status busy -> idle  after 12.2s  seen 0.3s later  | tail assistant[text] stop=end_turn",
                  lines.Count > 0 ? lines[0] : null, "the status line");

            Equal(0, StatusWatch.Changes(busy, make("busy", nowMs - 12500, "user[prompt]"), now).Count, "no change, no line");

            var again = StatusWatch.Changes(busy, make("busy", nowMs - 1000, "user[prompt]"), now);
            Check(again.Count == 1 && again[0].StartsWith("status busy -> busy (set again)", StringComparison.Ordinal),
                  "the same status written again is shown");

            var tail = StatusWatch.Changes(busy, make("busy", nowMs - 12500, "user[tool_result]"), now);
            Equal("tail user[tool_result]  | status busy", tail.Count == 1 ? tail[0] : null, "a tail change alone");

            var none = StatusWatch.Changes(make(null, 0, null), make("busy", nowMs - 7_200_000, null), now);
            Equal("status (none) -> busy  | tail (none)", none.Count == 1 ? none[0] : null,
                  "old records give no delay");

            var fieldsAfter = make("busy", nowMs - 12500, "user[prompt]");
            fieldsAfter.Fields["kind"] = "background";
            fieldsAfter.Fields["mode"] = "plan";
            fieldsAfter.ShortId = "ffff0000";
            var f = StatusWatch.Changes(busy, fieldsAfter, now);
            Check(f.Contains("session abcd1234 -> ffff0000"), "a new session id in the same process");
            Check(f.Contains("field kind interactive -> background"), "a changed field");
            Check(f.Contains("field mode = plan (new)"), "a new field");
            var back = StatusWatch.Changes(fieldsAfter, busy, now);
            Check(back.Contains("field mode removed (was plan)"), "a removed field");
        }

        private static void StatusWatchPoll()
        {
            var config = Path.Combine(_temp, "watch-config");
            var sessions = Path.Combine(config, "sessions");
            var project = Path.Combine(config, "projects", "C--work-proj");
            var data = Path.Combine(_temp, "watch-data");
            var tabs = Path.Combine(data, "claude-code-sessions", "acct", "org");
            Directory.CreateDirectory(sessions);
            Directory.CreateDirectory(project);
            Directory.CreateDirectory(tabs);

            // 生きているプロセスとして、この試験プログラム自身の pid を使う（procStart を書かなければ時刻は突き合わせない）。
            var me = System.Diagnostics.Process.GetCurrentProcess().Id;
            var mine = Path.Combine(sessions, me + ".json");
            File.WriteAllText(mine,
                "{\"pid\":" + me + ",\"sessionId\":\"s-live-0001\",\"cwd\":\"C:\\\\work\\\\proj\"," +
                "\"entrypoint\":\"claude-desktop\",\"version\":\"2.1.288\",\"status\":\"busy\",\"statusUpdatedAt\":1}");
            File.WriteAllText(Path.Combine(sessions, "999999.json"),
                "{\"pid\":999999,\"sessionId\":\"s-dead\",\"procStart\":\"1\",\"status\":\"busy\"}");
            File.WriteAllText(Path.Combine(project, "s-live-0001.jsonl"),
                "{\"type\":\"user\",\"message\":{\"content\":\"hi\"}}\n" +
                "{\"type\":\"assistant\",\"message\":{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"text\",\"text\":\"ok\"}]}}\n");
            File.WriteAllText(Path.Combine(tabs, "local_1.json"),
                "{\"sessionId\":\"local_1\",\"cliSessionId\":\"s-live-0001\",\"title\":\"t\",\"effort\":\"high\"}");

            var watch = new StatusWatch(config, data);
            var first = watch.Poll(null);
            Equal(1, first.Count, "only the running process");
            WatchedSession s;
            Check(first.TryGetValue(me, out s), "keyed by pid");
            if (s == null) return;
            Equal("busy", s.Status, "its status");
            Equal("assistant[text] stop=end_turn", s.Tail, "its transcript tail");
            Equal("high", s.Fields.ContainsKey("tab.effort") ? s.Fields["tab.effort"] : null, "its Desktop tab's fields");

            // 書き込みの途中で読めなかったときは、前回の様子を引き継ぐ。
            File.WriteAllText(mine, "{\"pid\":" + me + ",\"sessi");
            var second = watch.Poll(first);
            Check(second.ContainsKey(me) && second[me] == s, "a half-written file keeps the previous state");
            Equal(0, watch.Poll(null).Count, "with nothing to carry over, it is skipped");

            Equal(0, new StatusWatch(null, null).Poll(null).Count, "no config folder gives nothing");
        }

        // --- セッションの状態の丸 ------------------------------------------------

        private static void SessionActivityRules()
        {
            // --watch-status で確かめた値（Desktop 2.1.286・ターミナル 2.1.283）。
            Equal(SessionActivity.Busy, SessionActivities.Parse("busy", null), "busy");
            Equal(SessionActivity.Idle, SessionActivities.Parse("idle", null), "idle");
            Equal(SessionActivity.WaitingPermission, SessionActivities.Parse("waiting", "permission prompt"), "an approval");
            Equal(SessionActivity.WaitingInput, SessionActivities.Parse("waiting", "input needed"), "a question");
            Equal(SessionActivity.Waiting, SessionActivities.Parse("waiting", "something new"), "an unknown wait is still a wait");
            Equal(SessionActivity.Waiting, SessionActivities.Parse("waiting", null), "a wait without waitingFor");
            Equal(SessionActivity.Unknown, SessionActivities.Parse(null, null), "older versions write no status");
            Equal(SessionActivity.Unknown, SessionActivities.Parse("sleeping", null), "unknown values are not guessed");
            Equal(SessionActivity.Unknown, SessionActivities.Parse("BUSY", null), "values are matched exactly");
            Check(SessionActivities.IsWaiting(SessionActivity.WaitingInput) && SessionActivities.IsWaiting(SessionActivity.Waiting)
                  && !SessionActivities.IsWaiting(SessionActivity.Busy) && !SessionActivities.IsWaiting(SessionActivity.Unread),
                  "which ones are waits");

            // 未読: 最後に開いた後に応答があり、応答のときは別のタブを見ていた（2026-10-03 実測の並び）。
            //   このタブを開いた 14:51:39.4 → 別のタブを開いた 14:51:49.5 → 応答 14:51:49.8 → Desktop は青い丸。
            const long opened = 1791006699468, otherOpened = 1791006709561, reply = 1791006709800;
            var other = new[] { otherOpened };
            Equal(SessionActivity.Unread, SessionActivities.WithUnread(SessionActivity.Idle, reply, opened, other),
                  "the reply came while another tab was open");
            Equal(SessionActivity.Idle, SessionActivities.WithUnread(SessionActivity.Idle, reply, reply + 8000, other),
                  "opened after the reply");
            Equal(SessionActivity.Idle, SessionActivities.WithUnread(SessionActivity.Idle, reply, opened, new[] { reply + 5000 }),
                  "watched it finish, then moved to another tab");
            Equal(SessionActivity.Idle, SessionActivities.WithUnread(SessionActivity.Idle, reply, opened, new long[0]),
                  "the only tab");
            Equal(SessionActivity.Busy, SessionActivities.WithUnread(SessionActivity.Busy, reply, opened, other),
                  "only finished sessions can be unread");
            Equal(SessionActivity.Idle, SessionActivities.WithUnread(SessionActivity.Idle, 0, opened, other),
                  "no reply, no guess");
            // 古いタブを開くとプロセスが起動して idle を書くが、応答は無い（開いた時刻より前の応答だけ）。
            Equal(SessionActivity.Idle, SessionActivities.WithUnread(SessionActivity.Idle, opened - 86400000L, opened, other),
                  "opening an old tab is not a new reply");
            Equal(SessionActivity.Unread, SessionActivities.WithUnread(SessionActivity.Idle, reply, 0, other),
                  "a tab never opened is unread once it replies");

            // 最後の応答の分類（postTurnSummary.status_category）。blocked の未読は Desktop でアンバー。
            Equal(SessionActivity.UnreadNeedsAction,
                  SessionActivities.WithUnread(SessionActivity.Idle, reply, opened, other, "blocked"),
                  "an unread reply that needs action");
            Equal(SessionActivity.Unread,
                  SessionActivities.WithUnread(SessionActivity.Idle, reply, opened, other, "completed"),
                  "an unread reply that is complete");
            Equal(SessionActivity.Idle,
                  SessionActivities.WithUnread(SessionActivity.Idle, reply, reply + 8000, other, "blocked"),
                  "once opened, a reply that needs action is no longer marked");
            Check(SessionActivities.IsWaiting(SessionActivity.UnreadNeedsAction), "a reply that needs action counts as waiting");
        }

        private static void SessionActivityFiles()
        {
            var config = Path.Combine(_temp, "activity-config");
            var sessions = Path.Combine(config, "sessions");
            var data = Path.Combine(_temp, "activity-data");
            var tabs = Path.Combine(data, "claude-code-sessions", "acct", "org");
            Directory.CreateDirectory(sessions);
            Directory.CreateDirectory(tabs);

            File.WriteAllText(Path.Combine(sessions, "41.json"),
                "{\"pid\":41,\"sessionId\":\"s-1\",\"entrypoint\":\"claude-desktop\",\"status\":\"waiting\"," +
                "\"waitingFor\":\"permission prompt\",\"statusUpdatedAt\":1791006705978}");
            File.WriteAllText(Path.Combine(sessions, "42.json"), "{\"pid\":42,\"sessionId\":\"s-2\",\"entrypoint\":\"cli\"}");
            File.WriteAllText(Path.Combine(tabs, "local_1.json"),
                "{\"sessionId\":\"local_1\",\"cliSessionId\":\"s-1\",\"lastFocusedAt\":1791006699468," +
                "\"postTurnSummary\":{\"needs_action\":\"Answer the secret question\",\"status_category\":\"blocked\"," +
                "\"status_detail\":\"Asked about the secret\"}}");

            var diag = new Diagnostics();
            var procs = Sessions.ReadProcesses(config, diag);
            var p = procs.Find(x => x.Pid == 41);
            Check(p != null, "the process record is read");
            if (p != null)
            {
                Equal("waiting", p.Status, "status");
                Equal("permission prompt", p.WaitingFor, "waitingFor");
            }
            var old = procs.Find(x => x.Pid == 42);
            Check(old != null && old.Status == null && old.WaitingFor == null, "older records without status");

            var t = Sessions.ReadDesktopTabs(data, false, diag);
            Equal(1, t.Count, "the tab record is read");
            if (t.Count == 1)
            {
                Equal(1791006699468L, t[0].LastFocusedMs, "lastFocusedAt");
                Equal("blocked", t[0].TurnCategory, "postTurnSummary.status_category");
            }
        }

        private static void BadgeNameWidth()
        {
            // 実測（2026-10-03、Yu Gothic UI）: Approval は ×1.5 で 88px。欄の右半分に入るには名前の欄が 176px 以上、
            // 丸めの余裕 4px を足して 180px ÷ 1.5 = 120。利用者の画面では 118 未満で切れた。
            Equal(120, HudLayout.MinNameWidthForBadge(88, 1.5), "Approval at 150%");
            Equal(HudLayout.MinNameWidthForBadge(88, 1.5), HudLayout.MinNameWidthForBadge(132, 2.25),
                  "the same word at a larger size needs the same width");
            Equal(HudLayout.MinNameWidth, HudLayout.MinNameWidthForBadge(10, 1.0), "never below the usual minimum");
            Equal(HudLayout.MaxNameWidth, HudLayout.MinNameWidthForBadge(5000, 1.0), "never above the maximum");
            Equal(HudLayout.MinNameWidth, HudLayout.MinNameWidthForBadge(0, 1.0), "nothing measured");

            // 言語によらず同じ下限にするため、全言語の文言を取れること。
            var all = Strings.All("hud.badgePermission");
            Check(all.Length == 2 && Array.IndexOf(all, "承認待ち") >= 0 && Array.IndexOf(all, "Approval") >= 0,
                  "both languages of a badge");
        }

        private static void HighlightWaitingKey()
        {
            var path = UseConfigDir("config-highlight");
            string problem;
            bool failed;

            File.WriteAllText(path, "{ \"display\": { \"theme\": \"dark\" } }", new UTF8Encoding(false));
            var off = AppConfig.Load(out problem, out failed);
            Check(!off.HudHighlightWaiting, "off by default");

            File.WriteAllText(path, "{ \"display\": { \"highlightWaiting\": true } }", new UTF8Encoding(false));
            var on = AppConfig.Load(out problem, out failed);
            Check(on.HudHighlightWaiting, "highlightWaiting is read");
            Check(on.Save(), "save succeeds");
            Check(AppConfig.Load(out problem, out failed).HudHighlightWaiting, "and survives a save");
            Check(on.Clone().HudHighlightWaiting, "a copy keeps it");
        }

        // --- 判定と通知 --------------------------------------------------------

        private static void LevelsSlack()
        {
            var cfg = new AppConfig { FiveHourWarn = 70, FiveHourDanger = 90 };
            var r = new RateLimitStatus { FiveHourPct = 85 };
            Equal(Level.Warn, Levels.ForFiveHour(r, cfg), "85 is warn");
            Equal(Level.Danger, Levels.ForFiveHour(r, cfg, 10), "85 is still danger with 10 points of slack");

            // ウィンドウに対する 81%（境目ちょうどの浮動小数点誤差を避けて、少しだけ上にする）
            var s = new SessionRow { ContextTokens = 810000, ContextLimit = 1000000 };
            var c = new AppConfig { ContextWarn = 0.75, ContextDanger = 0.90 };
            Equal(Level.Warn, Levels.ForContext(s, c), "context 81% of the window is warn");
            Equal(Level.Danger, Levels.ForContext(s, c, 10), "slack is applied in percentage points of the window");
        }

        /// <summary>
        /// コンテキストの閾値はパネルに出る % と同じ基準（ウィンドウに対する割合）。
        /// 0.3.0 までは圧縮点に対する到達率で、設定の 75 がパネルの 73 で色が変わっていた（2026-09-26）。
        /// </summary>
        private static void LevelsContextWindowScale()
        {
            var c = new AppConfig { ContextWarn = 0.75, ContextDanger = 0.90 };

            Equal(Level.Normal, Levels.ForContext(new SessionRow { ContextTokens = 740000, ContextLimit = 1000000 }, c),
                  "74% is normal (it was warn as a reach of 76.5%)");
            Equal(Level.Warn, Levels.ForContext(new SessionRow { ContextTokens = 750000, ContextLimit = 1000000 }, c),
                  "75% of the window is warn");
            Equal(Level.Warn, Levels.ForContext(new SessionRow { ContextTokens = 890000, ContextLimit = 1000000 }, c),
                  "89% is still warn (it was danger as a reach of 92%)");
            Equal(Level.Danger, Levels.ForContext(new SessionRow { ContextTokens = 180000, ContextLimit = 200000 }, c),
                  "90% of a 200K window is danger");

            // 分母は行の自動圧縮のウィンドウ（あれば）。800K のウィンドウで 600K は 75%。
            Equal(Level.Warn, Levels.ForContext(new SessionRow { ContextTokens = 600000, ContextLimit = 1000000, ContextWindow = 800000 }, c),
                  "the row's window is the denominator");
            Equal(800000, Levels.ContextWindowOf(new SessionRow { ContextLimit = 1000000, ContextWindow = 800000 }).Value, "window first");
            Equal(1000000, Levels.ContextWindowOf(new SessionRow { ContextLimit = 1000000 }).Value, "the limit without a window");

            Equal(Level.Normal, Levels.ForContext(new SessionRow { ContextTokens = 950000 }, c), "no limit, no level");
            Check(!Levels.ContextRatio(new SessionRow { ContextTokens = 1, ContextLimit = 0 }).HasValue, "zero limit gives no ratio");
            Equal(0.5, Levels.ContextRatio(new SessionRow { ContextTokens = 100000, ContextLimit = 200000 }).Value, "ratio is tokens over the limit");
        }

        private sealed class Harness
        {
            public readonly List<string> Shown = new List<string>();
            public DateTime Now = new DateTime(2026, 9, 16, 12, 0, 0, DateTimeKind.Utc);
            public readonly ThresholdNotifier Notifier;
            public readonly AppConfig Config;

            public Harness(int minRepeatMinutes)
            {
                Notifier = new ThresholdNotifier((title, text, icon) => Shown.Add(icon + ": " + text));
                Notifier.Clock = () => Now;
                Config = new AppConfig
                {
                    FiveHourWarn = 70,
                    FiveHourDanger = 90,
                    NotifyHysteresisPts = 10,
                    NotifyMinRepeatMinutes = minRepeatMinutes,
                    NotifyContext = new NotifyLevels(false, false),
                    NotifyWeekly = new NotifyLevels(false, false),
                };
            }

            /// <summary>5時間枠の値を渡し、間隔待ちに掛からないよう時間を進めてから出す。</summary>
            public void FiveHour(int pct, int advanceSeconds = 10)
            {
                Now = Now.AddSeconds(advanceSeconds);
                var snap = new Snapshot { RateLimits = new RateLimitStatus { FiveHourPct = pct, WeeklyPct = 0 } };
                Notifier.Check(snap, Config);
                Notifier.Pump();
            }
        }

        private static SessionRow Row(string id, int tokens, int? limit, bool running)
        {
            return new SessionRow
            {
                CliSessionId = id,
                Title = id,
                ContextTokens = tokens,
                ContextLimit = limit,
                ContextPct = limit.HasValue ? 100.0 * tokens / limit.Value : (double?)null,
                ModelKnown = limit.HasValue,
                ProcessAlive = running,
            };
        }

        private static void TrayPicksRunning()
        {
            var cfg = new AppConfig();
            var snap = new Snapshot();
            snap.Sessions.Add(Row("stopped-90", 900000, 1000000, false));
            snap.Sessions.Add(Row("running-50", 500000, 1000000, true));
            snap.Sessions.Add(Row("running-unknown", 950000, null, true));
            snap.Sessions.Add(Row("running-30", 300000, 1000000, true));

            var picked = SessionFilter.MostPressed(snap, cfg);
            Equal("running-50", picked == null ? null : picked.CliSessionId,
                  "the highest running session, not the stopped one");

            // 分母が違っても、割合の高い方を選ぶ（200K の 60% は 1M の 50% より上限に近い）。
            snap.Sessions.Add(Row("running-200k-60", 120000, 200000, true));
            picked = SessionFilter.MostPressed(snap, cfg);
            Equal("running-200k-60", picked == null ? null : picked.CliSessionId, "compared by share of the window");

            var allStopped = new Snapshot();
            allStopped.Sessions.Add(Row("stopped-a", 900000, 1000000, false));
            allStopped.Sessions.Add(Row("stopped-b", 400000, 1000000, false));
            Check(SessionFilter.MostPressed(allStopped, cfg) == null, "nothing when every session is stopped");

            Check(SessionFilter.MostPressed(new Snapshot(), cfg) == null, "nothing when there are no sessions");
            Check(!SessionFilter.IsRunning(null), "null is not running");
        }

        /// <summary>
        /// 「動いていないセッションは隠す」設定（既定はオフ）。
        /// 隠した行は非表示の件数に数え、HUD の見出しに出す。
        /// </summary>
        private static void HideStoppedSessions()
        {
            var now = new DateTime(2026, 9, 18, 12, 0, 0, DateTimeKind.Utc);

            Func<Snapshot> build = () =>
            {
                var s = new Snapshot();
                var running = Row("running", 300000, 1000000, true);
                var stopped = Row("stopped", 900000, 1000000, false);
                running.LastActivityUtc = now.AddMinutes(-1);
                stopped.LastActivityUtc = now.AddMinutes(-2);
                s.Sessions.Add(running);
                s.Sessions.Add(stopped);
                return s;
            };

            var off = new AppConfig { HideStoppedSessions = false, HideIdleSessions = false };
            var kept = build();
            SessionFilter.Apply(kept, off, now);
            Equal(2, kept.Sessions.Count, "off: both rows stay");
            Equal(0, kept.HiddenSessionCount, "off: nothing is hidden");

            var on = new AppConfig { HideStoppedSessions = true, HideIdleSessions = false };
            var filtered = build();
            SessionFilter.Apply(filtered, on, now);
            Equal(1, filtered.Sessions.Count, "on: only the running row stays");
            Equal("running", filtered.Sessions.Count == 1 ? filtered.Sessions[0].CliSessionId : null,
                  "on: the kept row is the running one");
            Equal(1, filtered.HiddenSessionCount, "on: the stopped row is counted as hidden");

            // 動いている行が無ければ 0 件になるが、隠した件数で「動いているものが無い」と分かる。
            var allStopped = new Snapshot();
            allStopped.Sessions.Add(Row("a", 900000, 1000000, false));
            allStopped.Sessions.Add(Row("b", 400000, 1000000, false));
            SessionFilter.Apply(allStopped, on, now);
            Equal(0, allStopped.Sessions.Count, "on: no rows when nothing runs");
            Equal(2, allStopped.HiddenSessionCount, "on: both are counted as hidden");
        }

        /// <summary>
        /// 落とした行は捨てずに取っておく（HUD の「ほか N 件を表示」で描くため）。
        /// Sessions の中身は今までどおりで、トレイ・ツールチップ・通知が見るものは変わらない。
        /// </summary>
        private static void HiddenSessionsKept()
        {
            var now = new DateTime(2026, 9, 20, 12, 0, 0, DateTimeKind.Utc);

            var snap = new Snapshot();
            var running = Row("running", 300000, 1000000, true);
            var stopped = Row("stopped", 900000, 1000000, false);
            running.LastActivityUtc = now.AddMinutes(-1);
            stopped.LastActivityUtc = now.AddMinutes(-2);
            snap.Sessions.Add(running);
            snap.Sessions.Add(stopped);

            var config = new AppConfig { HideStoppedSessions = true, HideIdleSessions = false };
            SessionFilter.Apply(snap, config, now);

            Equal(1, snap.Sessions.Count, "the visible list is unchanged");
            Equal("running", snap.Sessions[0].CliSessionId, "and holds the running row");
            Equal(1, snap.HiddenSessions.Count, "the dropped row is kept aside");
            Equal("stopped", snap.HiddenSessions[0].CliSessionId, "and it is the stopped one");
            Equal(snap.HiddenSessions.Count, snap.HiddenSessionCount, "the count matches the list");

            // 取っておいても、トレイが見る対象は変わらない。
            var worst = SessionFilter.MostPressed(snap, config);
            Equal("running", worst == null ? null : worst.CliSessionId,
                  "the tray still ignores what was filtered out");

            // 何も落とさなければ空のまま。
            var all = new Snapshot();
            all.Sessions.Add(Row("a", 100000, 1000000, true));
            SessionFilter.Apply(all, new AppConfig { HideIdleSessions = false }, now);
            Equal(0, all.HiddenSessions.Count, "nothing is set aside when nothing is dropped");
        }

        // --- HUD の位置 --------------------------------------------------------

        /// <summary>
        /// 行が増えても画面の外へ出ない。下半分に置いた HUD は下端を固定して上へ伸びる。
        /// </summary>
        private static void Placement()
        {
            // 1920x1080 からタスクバー 40px を除いた作業領域。
            var work = new System.Drawing.Rectangle(0, 0, 1920, 1040);

            var upper = new System.Drawing.Rectangle(100, 100, 352, 200);
            var lower = new System.Drawing.Rectangle(100, 800, 352, 200);
            Check(!HudPlacement.AnchorBottom(upper, work), "a HUD in the upper half keeps its top edge");
            Check(HudPlacement.AnchorBottom(lower, work), "a HUD in the lower half keeps its bottom edge");

            // 上端基準: 高さが増えても上端はそのまま（下に余裕がある間）。
            Equal(new System.Drawing.Point(100, 100),
                  HudPlacement.Place(100, 100, false, new System.Drawing.Size(352, 400), work),
                  "top-anchored: the top edge stays");

            // 下端基準: 下端 1000 のまま高さ 200 → 400 で上へ伸びる。
            var anchor = HudPlacement.Anchor(lower, true);
            Equal(new System.Drawing.Point(100, 1000), anchor, "the bottom edge is what gets saved");
            Equal(new System.Drawing.Point(100, 800),
                  HudPlacement.Place(anchor.X, anchor.Y, true, new System.Drawing.Size(352, 200), work),
                  "bottom-anchored: same height, same place");
            Equal(new System.Drawing.Point(100, 600),
                  HudPlacement.Place(anchor.X, anchor.Y, true, new System.Drawing.Size(352, 400), work),
                  "bottom-anchored: a taller HUD grows upward");

            // はみ出しは押し戻す（上端基準で行が増えた場合＝以前は画面外へ出ていた）。
            Equal(new System.Drawing.Point(100, 640),
                  HudPlacement.Place(100, 900, false, new System.Drawing.Size(352, 400), work),
                  "a HUD that would run past the bottom is pushed back inside");
            Equal(new System.Drawing.Point(1568, 100),
                  HudPlacement.Place(1800, 100, false, new System.Drawing.Size(352, 200), work),
                  "same for the right edge");
            Equal(new System.Drawing.Point(0, 0),
                  HudPlacement.Place(-50, -80, false, new System.Drawing.Size(352, 200), work),
                  "and for the left and top edges");

            // 作業領域より大きい HUD は左上に合わせる（頭を切らない）。
            Equal(new System.Drawing.Point(0, 0),
                  HudPlacement.Place(100, 900, true, new System.Drawing.Size(2000, 1200), work),
                  "a HUD larger than the work area starts at its top-left");

            // 左上が負の座標のモニタ（主モニタの左・上にある画面）でも同じ規則。
            var left = new System.Drawing.Rectangle(-1920, -200, 1920, 1040);
            Equal(new System.Drawing.Point(-1800, 400),
                  HudPlacement.Place(-1800, 600, true, new System.Drawing.Size(352, 200), left),
                  "works on a monitor with negative coordinates");
        }

        private static void NotifySkipsStopped()
        {
            var h = new Harness(30);
            h.Config.NotifyContext = NotifyLevels.Both;
            h.Config.NotifyFiveHour = new NotifyLevels(false, false);
            h.Config.ContextWarn = 0.75;
            h.Config.ContextDanger = 0.90;

            var snap = new Snapshot();
            var row = Row("s", 950000, 1000000, false);
            snap.Sessions.Add(row);

            h.Notifier.Check(snap, h.Config);
            h.Notifier.Pump();
            Equal(0, h.Shown.Count, "a stopped session over danger is not reported");

            row.ProcessAlive = true;
            h.Now = h.Now.AddSeconds(10);
            h.Notifier.Check(snap, h.Config);
            h.Notifier.Pump();
            Equal(1, h.Shown.Count, "reported once it runs again");
            if (h.Shown.Count == 1) Check(h.Shown[0].StartsWith("Warning"), "as danger");
        }

        /// <summary>
        /// コンテキストの通知は、残りをトークン数で書く。
        /// 以前は「74.0%（圧縮まで残り 23%）」のように分母の違う % を並べていて、
        /// 足して 100 にならないので丸め誤差に見えた（2026-09-20）。
        /// </summary>
        private static void NotifyContextBody()
        {
            var h = new Harness(30);
            h.Config.NotifyContext = NotifyLevels.Both;
            h.Config.NotifyFiveHour = new NotifyLevels(false, false);
            h.Config.ContextWarn = 0.75;
            h.Config.ContextDanger = 0.90;

            var snap = new Snapshot();
            snap.Sessions.Add(Row("s", 750000, 1000000, true));

            h.Notifier.Check(snap, h.Config);
            h.Notifier.Pump();
            Equal(1, h.Shown.Count, "warn is reported");
            if (h.Shown.Count != 1) return;

            var body = h.Shown[0];
            // 967,000 - 750,000 = 217,000
            Check(body.Contains("217,000"), "the remainder is given in tokens: " + body);
            Check(body.Contains("75%"), "the percentage is the one shown on screen: " + body);
            Check(!body.Contains("% left"), "no second percentage on another scale: " + body);

            // 200K のモデルは上限で圧縮する（0.9.0 までは 193,400 で数え、残りを少なく書いていた）。
            var small = new Harness(30);
            small.Config.NotifyContext = NotifyLevels.Both;
            small.Config.NotifyFiveHour = new NotifyLevels(false, false);
            small.Config.ContextWarn = 0.75;
            small.Config.ContextDanger = 0.90;
            var smallSnap = new Snapshot();
            smallSnap.Sessions.Add(Row("t", 150000, 200000, true));
            small.Notifier.Check(smallSnap, small.Config);
            small.Notifier.Pump();
            Check(small.Shown.Count == 1 && small.Shown[0].Contains("50,000"),
                  "a 200K model counts up to its limit: " + (small.Shown.Count > 0 ? small.Shown[0] : "(none)"));
        }

        /// <summary>
        /// 注意と危険を分けて通知する（2026-10-01）。しきい値は 1 組のまま、出すレベルだけを選ぶ。
        /// 5時間枠で試す（Harness: 注意 70、危険 90）。
        /// </summary>
        private static void NotifySeparateLevels()
        {
            var dangerOnly = new Harness(30);
            dangerOnly.Config.NotifyFiveHour = new NotifyLevels(false, true);
            dangerOnly.FiveHour(75);
            Equal(0, dangerOnly.Shown.Count, "danger only: warn is not reported");
            dangerOnly.FiveHour(92);
            Equal(1, dangerOnly.Shown.Count, "danger only: danger is reported");
            if (dangerOnly.Shown.Count == 1) Check(dangerOnly.Shown[0].StartsWith("Warning"), "as danger");

            var warnOnly = new Harness(30);
            warnOnly.Config.NotifyFiveHour = new NotifyLevels(true, false);
            warnOnly.FiveHour(75);
            Equal(1, warnOnly.Shown.Count, "warn only: warn is reported");
            warnOnly.FiveHour(92, 3600);
            Equal(1, warnOnly.Shown.Count, "warn only: rising to danger adds nothing");

            // 一度に両方を越えた（起動した時点で既に危険）。注意だけ出す設定でも、注意は越えたので知らせる。
            var jump = new Harness(30);
            jump.Config.NotifyFiveHour = new NotifyLevels(true, false);
            jump.FiveHour(95);
            Equal(1, jump.Shown.Count, "warn only: jumping past danger still reports warn");
            if (jump.Shown.Count == 1) Check(jump.Shown[0].StartsWith("Info"), "as warn");

            var off = new Harness(30);
            off.Config.NotifyFiveHour = new NotifyLevels(false, false);
            off.FiveHour(75);
            off.FiveHour(95);
            Equal(0, off.Shown.Count, "both off: nothing");

            // 両方オンは今までどおり（注意 → 危険は間隔待ちでも知らせる）。
            var both = new Harness(30);
            both.FiveHour(75);
            both.FiveHour(92);
            Equal(2, both.Shown.Count, "both on: warn then danger");
        }

        private static void NotifyEscalation()
        {
            var h = new Harness(30);
            h.FiveHour(60);
            Equal(0, h.Shown.Count, "nothing below warn");
            h.FiveHour(75);
            Equal(1, h.Shown.Count, "warn is reported");
            h.FiveHour(92, 60);
            Equal(2, h.Shown.Count, "danger one minute later is reported despite the 30-minute quiet period");
            if (h.Shown.Count == 2) Check(h.Shown[1].StartsWith("Warning"), "danger uses the warning icon");
        }

        private static void NotifyHysteresis()
        {
            var h = new Harness(0);
            h.FiveHour(92);
            Equal(1, h.Shown.Count, "danger reported");
            h.FiveHour(85);
            h.FiveHour(91);
            Equal(1, h.Shown.Count, "a dip to 85 (within 10 points) does not re-arm");
            h.FiveHour(78);
            h.FiveHour(92);
            Equal(2, h.Shown.Count, "a dip to 78 re-arms danger");
            h.FiveHour(3);
            h.FiveHour(75);
            Equal(3, h.Shown.Count, "after a reset, warn is reported again");
        }

        private static void NotifyQuiet()
        {
            var h = new Harness(30);
            h.FiveHour(92);
            h.FiveHour(50);
            h.FiveHour(93, 60);
            Equal(1, h.Shown.Count, "same level again within 30 minutes is not reported");
            h.FiveHour(50);
            h.FiveHour(94, 31 * 60);
            Equal(2, h.Shown.Count, "after 30 minutes it is reported again");
        }

        // --- ホットキー --------------------------------------------------------

        /// <summary>
        /// 2 つのキー（表示／非表示・クリック透過）が同じかの判定。同じキーは 2 つに登録できないので、
        /// 表記が違うだけの同じキーを「違う」と見誤ると、「ほかのアプリが使っている」と誤って知らせてしまう。
        /// </summary>
        private static void HotkeySame()
        {
            Check(HotkeyParser.Same("Ctrl+Alt+C", "ctrl+alt+c"), "case does not matter");
            Check(HotkeyParser.Same("Ctrl+Alt+C", "Alt+Ctrl+C"), "modifier order does not matter");
            Check(HotkeyParser.Same("Control+Alt+C", "Ctrl+Alt+C"), "Control is Ctrl");
            Check(HotkeyParser.Same("Ctrl+Alt+1", "Ctrl+Alt+D1"), "a digit is the D key");
            Check(!HotkeyParser.Same("Ctrl+Alt+C", "Ctrl+Shift+C"), "different modifiers");
            Check(!HotkeyParser.Same("Ctrl+Alt+C", "Ctrl+Alt+T"), "different keys");
            Check(!HotkeyParser.Same("", ""), "two empty keys are not a clash (no key chosen)");
            Check(!HotkeyParser.Same("Ctrl+Alt+C", ""), "an empty key is never the same as a real one");
            Check(!HotkeyParser.Same("C", "C"), "a key without a modifier is not accepted at all");

            // 数字を「その番号のキー」と読まない（"1" が番号 1 = マウスの左ボタンになっていた）。
            uint mods, vk;
            Check(HotkeyParser.TryParse("Ctrl+Alt+1", out mods, out vk) && vk == (uint)Keys.D1,
                  "a digit is the digit key, not the key with that number");
            Check(!HotkeyParser.TryParse("Ctrl+Alt+65", out mods, out vk), "a key number is not accepted");
            Check(HotkeyParser.TryParse("Ctrl+Alt+F1", out mods, out vk) && vk == (uint)Keys.F1, "F1 is still a name");
        }

        /// <summary>クリック透過のキーは既定で無し。決めたキーは保存・読み込みで残り、複製にも写る。</summary>
        private static void ClickThroughHotkeyConfig()
        {
            UseConfigDir("click-through-key");

            string problem;
            bool failed;
            var c = AppConfig.Load(out problem, out failed);
            Equal("", c.ClickThroughHotkey, "no click-through key by default");

            c.ClickThroughHotkey = "Ctrl+Alt+T";
            Check(c.Save(), "save succeeds");
            var again = AppConfig.Load(out problem, out failed);
            Check(!failed, "the saved file loads again");
            Equal("Ctrl+Alt+T", again.ClickThroughHotkey, "the key survives a save");
            Equal("Ctrl+Alt+T", again.Clone().ClickThroughHotkey, "the key is copied");
            Equal("Ctrl+Alt+C", again.Hotkey, "the show/hide key is unchanged");
        }

        // --- 自動起動 ----------------------------------------------------------

        private static void AutoStartTarget()
        {
            var exe = Path.Combine(_temp, "app", "ctxtray.exe");
            Check(AutoStart.PointsTo(exe, exe), "same path");
            Check(AutoStart.PointsTo(exe.ToUpperInvariant(), exe), "case is ignored");
            Check(AutoStart.PointsTo(Path.Combine(_temp, "app", "..", "app", "ctxtray.exe"), exe), "'..' is resolved");
            Check(!AutoStart.PointsTo(Path.Combine(_temp, "old", "ctxtray.exe"), exe), "a moved exe does not match");
            Check(!AutoStart.PointsTo(null, exe), "missing target");
            Check(!AutoStart.PointsTo(string.Empty, exe), "empty target");
            Check(!AutoStart.PointsTo("bad" + (char)0 + "path", exe), "an invalid target does not throw");
        }

        // --- 配色 ----------------------------------------------------------------

        /// <summary>
        /// HUD とトレイが共有する色の規則（Theme.ColorFor）。
        /// 普段は値ごとの色、注意・危険はその色で、値の種類によらない。
        /// </summary>
        private static void ValueColors()
        {
            foreach (var theme in new[] { Theme.Dark(), Theme.Light() })
            {
                var name = theme.IsDark ? "dark" : "light";
                var ids = new Dictionary<string, System.Drawing.Color>
                {
                    { "context", theme.IdContext },
                    { "fiveHour", theme.IdFiveHour },
                    { "weekly", theme.IdWeekly },
                };

                foreach (var kv in ids)
                {
                    Equal(kv.Value.ToArgb(), theme.ColorFor(kv.Key, Level.Normal).ToArgb(), name + " " + kv.Key + " normal");
                    Equal(theme.Warn.ToArgb(), theme.ColorFor(kv.Key, Level.Warn).ToArgb(), name + " " + kv.Key + " warn");
                    Equal(theme.Danger.ToArgb(), theme.ColorFor(kv.Key, Level.Danger).ToArgb(), name + " " + kv.Key + " danger");
                }

                Check(theme.IdContext != theme.IdFiveHour && theme.IdFiveHour != theme.IdWeekly
                      && theme.IdContext != theme.IdWeekly, name + " the three values have distinct colours");
                Equal(theme.IdContext.ToArgb(), theme.ColorFor(null, Level.Normal).ToArgb(),
                      name + " an unknown value uses the context colour");
            }
        }

        /// <summary>
        /// コントラストテーマの配色。色は Windows の組み合わせからだけ取る。
        /// 「自動」のときだけ使い、light / dark を選んだ人の指定は上書きしない。
        /// </summary>
        private static void ContrastTheme()
        {
            var hc = Theme.HighContrast();
            Check(hc.IsHighContrast, "the contrast theme is marked as such");
            Equal(System.Drawing.SystemColors.Window.ToArgb(), hc.Background.ToArgb(),
                  "the background comes from Windows");
            Equal(System.Drawing.SystemColors.WindowText.ToArgb(), hc.TextPrimary.ToArgb(),
                  "so does the text");
            // 値ごとの色は使わない（限られた組み合わせしか使えないので、形で区別する）。
            Equal(hc.IdContext.ToArgb(), hc.IdFiveHour.ToArgb(), "values share one colour");
            Equal(hc.IdFiveHour.ToArgb(), hc.IdWeekly.ToArgb(), "all three of them");

            // 固定の指定はコントラストテーマに乗っ取られない。
            Check(!Theme.Resolve("dark").IsHighContrast, "an explicit dark theme stays dark");
            Check(!Theme.Resolve("light").IsHighContrast, "an explicit light theme stays light");
            Check(!Theme.ResolveForTray("dark").IsHighContrast, "same for the tray");

            // 「自動」はいまの Windows の設定に従う（この PC の状態で判定する）。
            Equal(Theme.HighContrastOn(), Theme.Resolve("auto").IsHighContrast,
                  "auto follows the Windows contrast setting");
        }

        private static void NotifySpacing()
        {
            var h = new Harness(30);
            h.Notifier.ShowInfo("a", "first");
            h.Notifier.ShowInfo("b", "second");
            Equal(1, h.Shown.Count, "only one balloon at a time");
            h.Now = h.Now.AddSeconds(3);
            h.Notifier.Pump();
            Equal(1, h.Shown.Count, "still waiting after 3 seconds");
            h.Now = h.Now.AddSeconds(5);
            h.Notifier.Pump();
            Equal(2, h.Shown.Count, "second one after 7 seconds");
        }
    }
}
