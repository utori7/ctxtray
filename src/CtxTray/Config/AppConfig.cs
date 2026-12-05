using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CtxTray.Collect;
using CtxTray.Core;

namespace CtxTray.Config
{
    /// <summary>
    /// 設定。%LOCALAPPDATA%\ctxtray\config.json
    ///
    /// 閾値の定義はここ 1 か所だけに置く。
    /// HUD の行の色・トレイアイコンの色・通知の発火は、すべて同じ値から導く。
    /// 色と通知で別々の数字を持つと、片方だけ直して食い違う。
    ///
    /// 保存すると再起動なしで反映する（ConfigWatcher）。
    /// </summary>
    internal sealed class AppConfig
    {
        // --- 閾値 -----------------------------------------------------------
        //
        // コンテキストは自動圧縮のウィンドウに対する割合（0〜1）。トレイ・HUD・通知に出す % と同じ基準。
        // 0.3.0 までは「圧縮点までの到達率」だったが、設定の 75 がパネルでは 73 で色が変わり
        // 分かりにくかったので、同じ数字のまま意味だけ変えた（2026-09-26 利用者の決定。換算はしない）。
        // 自動圧縮の位置（AutoCompactWindow）以上にすると、色が変わる前に圧縮される。
        // 設定画面はそのとき赤字で知らせる（値は勝手に直さない）。
        // 既定は 0.14.0 まで 75 / 90。auto の 400K では圧縮が約 92% で起き、90 だと危険の色が出てから
        // 次の依頼で圧縮されることが約半分だった（利用者の依頼 1,237 回の実測）。60 / 80 なら危険から
        // 圧縮まで 47K あり、10 回に 9 回はもう 1 回依頼できる（2026-12-06 利用者の決定）。
        public double ContextWarn = 0.60;
        public double ContextDanger = 0.80;

        // レート枠は 100% が確定した上限なので絶対 % でよい。
        public int FiveHourWarn = 80;
        public int FiveHourDanger = 95;
        public int WeeklyWarn = 80;
        public int WeeklyDanger = 95;

        /// <summary>
        /// 注意・危険を、色だけでなくバーの形（斜めの縞）でも示す。
        ///
        /// 赤と緑の区別が付きにくい人には、5時間枠の「通常」と「危険」が色だけでは見分けられない。
        /// 見た目を静かにしたい人のために切れるようにしてある（既定はオン。2026-09-20 利用者の決定）。
        /// 描き方は Ui/LevelMark.cs。HUD とトレイアイコンで同じ規則。
        /// </summary>
        public bool LevelMarks = true;

        // --- 通知 -----------------------------------------------------------
        // 値ごとに注意・危険のどちらで通知するか（Core/NotifyLevels）。設定ファイルは enabled.context.warn など。
        public NotifyLevels NotifyContext = NotifyLevels.Both;
        public NotifyLevels NotifyFiveHour = NotifyLevels.Both;
        public NotifyLevels NotifyWeekly = NotifyLevels.Both;
        public int NotifyHysteresisPts = 10;
        public int NotifyMinRepeatMinutes = 30;

        // --- 自動圧縮 -------------------------------------------------------
        //
        // 自動圧縮のウィンドウ（トークン数、0 = Claude Code の既定値）。Claude Code の autoCompactWindow と同じ意味で、
        // モデルごとに「この値とモデルの上限の小さい方」。auto はいまの 1M のモデルで 400K（Core/CompactWindow）。
        // % の分母と、自動圧縮までの残りの計算に使う。
        // ctxtray は Claude Code の設定を読まないので、/autocompact で変えた人が同じ値を入れる。
        // 0.9.0 までは割合の compactThreshold（0.967）を全モデルに使っていた。200K のモデルの位置を
        // 193K と少なく見積もり、/autocompact のトークン数とも書き方が合わなかった（2026-10-01 に置き換え）。
        public long AutoCompactWindow = CompactWindow.Auto;

        // --- 動作 -----------------------------------------------------------
        public int PollSeconds = 5;
        public string Hotkey = "Ctrl+Alt+C";
        // クリック透過の切り替えのキー。既定は無し（空）。既定のキーを決めると、ほかのアプリと重なる環境で
        // 起動のたびに「使えない」と知らせることになるので、使う人が選ぶ（2026-09-26）。
        public string ClickThroughHotkey = "";
        public string Language = "auto";       // auto / ja / en

        // --- 表示 -----------------------------------------------------------
        //
        // auto は Windows のライト/ダーク設定に追従する。
        public string Theme = "auto";           // auto / light / dark

        // --- トレイアイコン ---------------------------------------------------
        //
        // single = アイコン 1 個に、選んだ値を横のバーで並べる（数字なし）
        // multi  = 値ごとにアイコンを分け、目印（英字・絵記号・数字）とバーで描く
        //
        // Windows 11 は新しいアイコンを既定で「隠れているインジケーター」に入れる。
        // タスクバーへ出す手間が 1 回で済むので、既定は single（利用者の判断、2026-09-16）。
        public string TrayMode = "single";

        // multi のときの目印。letters = C / 5h / W、glyphs = 吹き出し / 時計 / カレンダー、
        // percent = いまの %（2026-09-25 に追加）。既定は 16px でも読みやすい letters。
        public string TrayLabel = "letters";

        // 表示する値（両モード共通）。部分集合でよい。並びは描画時に正式な順へ揃える。
        // 値: context（動いている中で最も圧縮に近いセッション）/ fiveHour / weekly
        public List<string> TrayValues = new List<string> { "context", "fiveHour", "weekly" };

        public bool TrayMultiMode
        {
            get { return string.Equals(TrayMode, "multi", StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>
        /// 値の正式な並び順。トレイアイコンのスロット順（uID）、バーの上からの順でもある。
        /// HUD・設定画面・ツールチップもこの順に揃える（Claude Desktop の Claude Code の表示に合わせた、2026-09-17）。
        /// </summary>
        public static readonly string[] AllTrayValues = { "context", "fiveHour", "weekly" };

        /// <summary>
        /// 選ばれた値を正式な並び順で返す。空なら context だけ
        /// （アイコンに何も描かれない状態を作らないため）。
        /// </summary>
        public List<string> OrderedTrayValues()
        {
            var list = new List<string>();
            foreach (var known in AllTrayValues)
            {
                foreach (var picked in TrayValues)
                {
                    if (string.Equals(known, picked, StringComparison.OrdinalIgnoreCase))
                    {
                        list.Add(known);
                        break;
                    }
                }
            }

            if (list.Count == 0) list.Add(AllTrayValues[0]);
            return list;
        }

        // --- HUD ------------------------------------------------------------
        public double Opacity = 0.90;
        public bool ClickThrough = false;
        public string ShowResets = Core.ResetDisplay.Warn;   // warn / always / never（5時間枠のリセット時刻。Core/ResetDisplay.cs）

        // 出す節と列。レート枠・セッションの両方を外したときは HUD 側でセッションを出す。
        public bool HudShowRateLimits = true;
        public bool HudShowSessions = true;
        public bool HudShowBar = true;
        public bool HudShowTokens = false;

        // セッションの行にモデル名とエフォートを出すか（札には常に出る）。既定はオフ
        // （更新した人の HUD の大きさを勝手に変えない。2026-09-26 利用者の決定）。
        public bool HudShowModel = false;
        public bool HudShowEffort = false;

        // 承認待ち・回答待ちのセッションの行を、背景の色と「承認待ち」などの文字で強調するか。
        // 状態の丸（行の左）は常に出す。強調は既定オフ（2026-10-03、利用者の決定）。
        public bool HudHighlightWaiting = false;

        // 実行中のサブエージェントの札（名前の列の右端）と、行の詳細の内訳。動いている間しか出ず、
        // パネルの幅も行の高さも変えないので既定オン（2026-10-19、利用者の決定）。
        public bool HudShowSubagents = true;

        /// <summary>
        /// セッションの行の段数。モデルとエフォート・トークン数の両方に効く。
        /// oneLine = どれも 1 段に並べ、オンにした分だけパネルが広がる。
        /// twoLine = 2 段目に小さく出す（モデルとエフォートは名前の下、トークン数は % の下に右揃え）。幅は増えず、行が高くなる。
        /// 0.6.x まではモデルとエフォートだけの設定（modelLayout: column / twoLine）だった。
        /// トークン数も 2 段目に置けるようにし、片方だけオンでも効く「1 段／2 段」にした
        /// （2026-09-29、実寸の見本で利用者が決定。modelLayout は読み込み時に引き継ぐ）。
        /// </summary>
        public string HudRowLayout = "oneLine";
        public static readonly string[] RowLayouts = { "oneLine", "twoLine" };

        // しばらく使っていないセッションを隠す。何週間も触っていないタブが並ぶと
        // 行が増えるだけで役に立たないため（利用者の指摘、2026-09-15）。
        // 隠したものはトレイと通知の対象からも外す（Core/SessionFilter.cs）。
        public bool HideIdleSessions = true;
        public int IdleHours = 24;

        // 止まっているセッション（HUD で淡く出る行）を隠す。既定はオフ＝これまでどおり出す。
        // トレイ・通知は元から動いている行しか見ないので、これは HUD の見た目だけの設定。
        public bool HideStoppedSessions = false;

        // 全画面のアプリ（動画・発表・ゲーム）を使っている間は HUD を隠す。
        // 最前面の窓なので、隠さないと全画面の上に残る。
        // 前面が Claude Desktop のときは隠さない（TrayApp）。
        public bool HideWhenFullscreen = true;

        // 画面共有（Teams・Zoom など）とスクリーンショットに HUD と行の詳細の札を写さない。自分の画面には出る。
        // HUD にはセッション名やプロジェクト名が出るので、会議で画面を共有したときに見られないようにする。
        // 撮影にも写らなくなるが、共有だけ外す手段は Windows に無い。
        // 既定はオン（2026-10-01、利用者の決定。入れたまま忘れていても効くように）。
        public bool HideFromCapture = true;

        // 文字の大きさ。Windows のテキストのサイズに掛ける倍率で、寸法もこの倍率で伸びる。
        // xsmall は HUD がテキストのサイズに従うようになったときに足した（2026-09-27、利用者の要望）。
        public string HudTextSize = "normal";       // xsmall / small / normal / large / xlarge
        public static readonly string[] TextSizes = { "xsmall", "small", "normal", "large", "xlarge" };

        /// <summary>
        /// セッション名の欄の幅（標準の文字サイズ・96 DPI での値）。パネルの幅はこれとオンにした列の合計
        /// （Core/HudLayout.cs）。0.2.0 まではパネルの幅（hudWidth）を設定していた（2026-09-26 に置き換え）。
        /// </summary>
        public int HudNameWidth = Core.HudLayout.DefaultNameWidth;

        public bool HudShowAtStartup = true;

        /// <summary>
        /// HUD の位置が保存されているか。false なら右下の隅に置く（HudX / HudY は使わない）。
        ///
        /// 以前は HudX / HudY の -1 を「未設定」の印にして、マイナスなら未設定と見ていた。
        /// そのため左端からはみ出して置く（主モニタより左のモニタに置く）と未設定扱いになり、
        /// 右下の隅へ飛んでいた（2026-09-29）。ファイルでは hudX / hudY のキーが無ければ未設定。
        /// </summary>
        public bool HasHudPosition = false;
        public int HudX = -1;
        public int HudY = -1;

        /// <summary>
        /// 位置の基準。true なら HudY は HUD の「下端」の座標。
        ///
        /// 画面の下半分に置いた HUD は、セッションが増えたときに上へ伸ばす。
        /// 上端を固定していた頃は、行が増えるとタスクバーの裏や画面の外へ出ていた（2026-09-18）。
        /// このキーが無い旧設定は上端基準として読む。
        /// </summary>
        public bool HudAnchorBottom = false;

        /// <summary>
        /// 設定ファイルが無かった（初めての起動）。ファイルには保存しない。
        /// 初回だけ操作の案内を出すために見る（Ui/TrayApp.cs）。
        /// </summary>
        public bool WasMissing;

        public double HudTextScale
        {
            get
            {
                switch ((HudTextSize ?? "").ToLowerInvariant())
                {
                    case "xsmall": return 0.8;
                    case "small": return 0.9;
                    case "large": return 1.15;
                    case "xlarge": return 1.3;
                    default: return 1.0;
                }
            }
        }

        // --- セッション -----------------------------------------------------
        public bool ExternalSessionsEnabled = true;
        public int ExternalSessionsMax = 20;

        /// <summary>組み込みのモデル分母表への追加・上書き。</summary>
        public Dictionary<string, int> ModelLimits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 上限が分からないモデルを公式ドキュメントで調べる。
        /// ctxtray は「通信しない」を約束しているので、既定はオフ（利用者の決定、2026-09-25）。
        /// </summary>
        public bool FetchModelLimits = false;

        /// <summary>
        /// 新しいバージョンが出ていないか、1 日 1 回 GitHub で確かめる（知らせるだけ。入れ替えは手で）。
        /// 通信するので既定はオフ（利用者の決定、2026-09-29）。
        /// </summary>
        public bool CheckUpdates = false;

        // --------------------------------------------------------------------

        /// <summary>
        /// 複製を作る（一覧と辞書も別物にする）。
        ///
        /// 設定画面やトレイのメニューは、この複製を書き換えて保存し、実行中の設定は再読込で差し替える。
        /// 実行中の設定オブジェクトを直接書き換えていた頃は、次のことが起きた（2026-09-19）。
        ///   - 「変わったか」を前後の設定で比べると常に同じになり、クリック透過が反映されなかった
        ///   - 保存に失敗しても、書き換えた値の一部だけが画面に反映された
        ///   - 設定画面を開いている間に別の場所で変えた値（メニューの透過、パネルの位置）を、OK で古い値に戻した
        /// パネルの位置だけは実行中の状態そのものなので、HudForm が実行中の設定を直接書き換える。
        /// </summary>
        public AppConfig Clone()
        {
            var copy = (AppConfig)MemberwiseClone();
            copy.TrayValues = new List<string>(TrayValues);
            copy.ModelLimits = new Dictionary<string, int>(ModelLimits, StringComparer.OrdinalIgnoreCase);
            copy.WasMissing = false;
            return copy;
        }

        public static string Dir
        {
            get
            {
                // LOCALAPPDATA を優先する。Paths.cs のデータフォルダ解決と揃えるため。
                // GetFolderPath は環境変数を見ないので、片方だけ使うと
                // 「同じ実行なのに参照する場所が違う」状態になる。
                var root = Environment.GetEnvironmentVariable("LOCALAPPDATA");
                if (string.IsNullOrEmpty(root))
                    root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

                return Path.Combine(root, "ctxtray");
            }
        }

        public static string FilePath { get { return Path.Combine(Dir, "config.json"); } }

        /// <summary>
        /// 読み込む。壊れていたら既定値を返し、元のファイルは .bak に退避する。
        /// 黙って上書きしない（利用者が原因を見られるように）。
        /// </summary>
        public static AppConfig Load(out string problem)
        {
            bool failed;
            return Load(out problem, out failed);
        }

        /// <param name="failed">
        /// ファイルはあるのに読めなかった・解析できなかったとき true。
        /// 実行中の再読込では、既定値に切り替えず直前の設定を使い続けるために見る。
        /// </param>
        public static AppConfig Load(out string problem, out bool failed)
        {
            problem = null;
            failed = false;
            var config = new AppConfig();

            // エディタが保存している最中（中身を空にしてから書く等）に読むと、
            // 読めない・途中までしか無い、が起きる。少し待って 1 回だけ読み直す。
            Dictionary<string, object> o = null;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (attempt > 0) System.Threading.Thread.Sleep(250);

                string text;
                try
                {
                    if (!File.Exists(FilePath))
                    {
                        config.WasMissing = true;
                        return config;
                    }
                    using (var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read,
                                                   FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs, new UTF8Encoding(false), true))
                        text = sr.ReadToEnd();
                }
                catch (Exception ex)
                {
                    if (attempt == 0) continue;
                    problem = Strings.Format("config.unreadable", ex.Message);
                    failed = true;
                    return config;
                }

                // README の設定例はコメント付きなので、コメントは取り除いてから読む。
                o = Json.ParseObject(Json.StripComments(text));
                if (o != null) break;
            }

            if (o == null)
            {
                problem = Strings.Get("config.broken");
                failed = true;
                TryBackupBroken();
                return config;
            }

            config.ApplyFrom(o);
            return config;
        }

        private static void TryBackupBroken()
        {
            try
            {
                var bak = FilePath + ".bak";
                File.Copy(FilePath, bak, true);
            }
            catch { }
        }

        private void ApplyFrom(Dictionary<string, object> o)
        {
            var thresholds = Json.Obj(o, "thresholds");
            if (thresholds != null)
            {
                var ctx = Json.Obj(thresholds, "context");
                if (ctx != null)
                {
                    ContextWarn = Dbl(ctx, "warn", ContextWarn);
                    ContextDanger = Dbl(ctx, "danger", ContextDanger);
                }
                var fh = Json.Obj(thresholds, "fiveHour");
                if (fh != null)
                {
                    FiveHourWarn = (int)Json.Long(fh, "warn", FiveHourWarn);
                    FiveHourDanger = (int)Json.Long(fh, "danger", FiveHourDanger);
                }
                var wk = Json.Obj(thresholds, "weekly");
                if (wk != null)
                {
                    WeeklyWarn = (int)Json.Long(wk, "warn", WeeklyWarn);
                    WeeklyDanger = (int)Json.Long(wk, "danger", WeeklyDanger);
                }

                LevelMarks = Json.Bool(thresholds, "marks", LevelMarks);
            }

            var notify = Json.Obj(o, "notify");
            if (notify != null)
            {
                var enabled = Json.Obj(notify, "enabled");
                if (enabled != null)
                {
                    NotifyContext = ReadNotify(enabled, "context", NotifyContext);
                    NotifyFiveHour = ReadNotify(enabled, "fiveHour", NotifyFiveHour);
                    NotifyWeekly = ReadNotify(enabled, "weekly", NotifyWeekly);
                }
                NotifyHysteresisPts = (int)Json.Long(notify, "hysteresisPts", NotifyHysteresisPts);
                NotifyMinRepeatMinutes = (int)Json.Long(notify, "minRepeatMinutes", NotifyMinRepeatMinutes);
            }

            // 自動圧縮のウィンドウ。/autocompact と同じ書き方（"auto"、500000、"500k" など）を読む。
            // 読めない値は既定値のまま（設定画面は範囲外を受けないので、手で書いた場合だけ）。
            // キーが無ければ 0.9.0 までの compactThreshold（割合）を引き継ぐ。次に保存したときに新しいキーになる。
            object window;
            if (o != null && o.TryGetValue("autoCompactWindow", out window) && window != null)
            {
                long tokens;
                if (CompactWindow.TryParse(Convert.ToString(window, CultureInfo.InvariantCulture), out tokens))
                    AutoCompactWindow = tokens;
            }
            else
            {
                var ratio = Dbl(o, "compactThreshold", double.NaN);
                if (!double.IsNaN(ratio)) AutoCompactWindow = CompactWindow.FromOldThreshold(ratio);
            }
            PollSeconds = Math.Max(1, (int)Json.Long(o, "pollSeconds", PollSeconds));
            Hotkey = Json.Str(o, "hotkey") ?? Hotkey;
            ClickThroughHotkey = Json.Str(o, "clickThroughHotkey") ?? ClickThroughHotkey;
            Language = Json.Str(o, "language") ?? Language;

            var tray = Json.Obj(o, "tray");
            if (tray != null)
            {
                TrayMode = Json.Str(tray, "mode") ?? TrayMode;

                var label = Json.Str(tray, "label");
                if (string.Equals(label, "glyphs", StringComparison.OrdinalIgnoreCase)) TrayLabel = "glyphs";
                else if (string.Equals(label, "letters", StringComparison.OrdinalIgnoreCase)) TrayLabel = "letters";
                else if (string.Equals(label, "percent", StringComparison.OrdinalIgnoreCase)) TrayLabel = "percent";

                var values = Json.Arr(tray, "values");
                if (values != null)
                {
                    // 部分集合を許す（「コンテキストと週間枠だけ」を選べるように）。
                    // 知らない名前は捨て、結果が空になったときだけ既定に戻す。
                    var list = new List<string>();
                    foreach (var v in values)
                    {
                        var s = v as string;
                        if (string.IsNullOrEmpty(s) || list.Contains(s)) continue;

                        foreach (var known in AllTrayValues)
                        {
                            if (string.Equals(known, s, StringComparison.OrdinalIgnoreCase))
                            {
                                list.Add(known);
                                break;
                            }
                        }
                    }

                    if (list.Count > 0) TrayValues = list;
                }

                // 旧形式（リング）からの引き継ぎ。1 個にまとめるモードでは、リングの本数だけ
                // 並びの先頭から値を使っていた（ring1 は 1 つ、ring2 は 2 つ、ring3 は 3 つ）。
                // バーにしたとき見える値の数が変わらないよう、同じ数に絞る。
                // style は保存しないので、この引き継ぎは一度きり。
                var style = Json.Str(tray, "style");
                if (style != null && !TrayMultiMode)
                {
                    var keep = string.Equals(style, "ring3", StringComparison.OrdinalIgnoreCase) ? 3
                             : string.Equals(style, "ring2", StringComparison.OrdinalIgnoreCase) ? 2
                             : 1;

                    var padded = new List<string>(TrayValues);
                    foreach (var v in AllTrayValues)
                        if (!padded.Contains(v)) padded.Add(v);

                    TrayValues = padded.GetRange(0, Math.Min(keep, padded.Count));
                }
            }

            var display = Json.Obj(o, "display");
            if (display != null)
            {
                Theme = Json.Str(display, "theme") ?? Theme;
                Opacity = Dbl(display, "opacity", Opacity);
                ClickThrough = Json.Bool(display, "clickThrough", ClickThrough);
                ShowResets = Core.ResetDisplay.Normalize(Json.Str(display, "showResets") ?? ShowResets);
                // 位置は hudX と hudY の両方があるときだけ。0.7.0 までは -1, -1 を未設定として書いていた。
                if (display.ContainsKey("hudX") && display.ContainsKey("hudY"))
                {
                    HudX = (int)Json.Long(display, "hudX", HudX);
                    HudY = (int)Json.Long(display, "hudY", HudY);
                    HasHudPosition = !(HudX == -1 && HudY == -1);
                }
                // キーが無い旧設定は上端基準（これまでと同じ意味）で読む。
                HudAnchorBottom = string.Equals(Json.Str(display, "hudAnchor"), "bottom",
                                                StringComparison.OrdinalIgnoreCase);
                HideWhenFullscreen = Json.Bool(display, "hideWhenFullscreen", HideWhenFullscreen);
                HideFromCapture = Json.Bool(display, "hideFromCapture", HideFromCapture);
                HideStoppedSessions = Json.Bool(display, "hideStoppedSessions", HideStoppedSessions);

                HudShowRateLimits = Json.Bool(display, "showRateLimits", HudShowRateLimits);
                HudShowSessions = Json.Bool(display, "showSessions", HudShowSessions);
                HudShowBar = Json.Bool(display, "showBar", HudShowBar);
                HideIdleSessions = Json.Bool(display, "hideIdleSessions", HideIdleSessions);
                IdleHours = Math.Max(1, (int)Json.Long(display, "idleHours", IdleHours));

                var size = Json.Str(display, "textSize");
                foreach (var known in TextSizes)
                    if (string.Equals(known, size, StringComparison.OrdinalIgnoreCase)) HudTextSize = known;

                // 旧形式からの引き継ぎ（新しいキーが無いときだけ）。
                //   density: "detailed" … トークン数の列を出す、という意味だった
                //   hudVisible          … 前回終了時に HUD が出ていたか
                HudShowTokens = display.ContainsKey("showTokens")
                    ? Json.Bool(display, "showTokens", HudShowTokens)
                    : string.Equals(Json.Str(display, "density"), "detailed", StringComparison.OrdinalIgnoreCase);
                HudShowModel = Json.Bool(display, "showModel", HudShowModel);
                HudShowEffort = Json.Bool(display, "showEffort", HudShowEffort);
                HudHighlightWaiting = Json.Bool(display, "highlightWaiting", HudHighlightWaiting);
                HudShowSubagents = Json.Bool(display, "showSubagents", HudShowSubagents);
                // 知らない値は既定のまま（手で書き換えた設定で行が描けなくならないように）。
                // 0.6.x までの modelLayout（column / twoLine）は、rowLayout が無いときだけ引き継ぐ。
                var layout = display.ContainsKey("rowLayout")
                    ? Json.Str(display, "rowLayout")
                    : (string.Equals(Json.Str(display, "modelLayout"), "twoLine", StringComparison.OrdinalIgnoreCase)
                        ? "twoLine" : null);
                foreach (var l in RowLayouts)
                    if (string.Equals(l, layout, StringComparison.OrdinalIgnoreCase)) HudRowLayout = l;
                HudShowAtStartup = display.ContainsKey("showAtStartup")
                    ? Json.Bool(display, "showAtStartup", HudShowAtStartup)
                    : Json.Bool(display, "hudVisible", HudShowAtStartup);

                // 名前の幅。0.2.0 までの設定（パネルの幅 hudWidth だけ）は、同じ見た目になる名前の幅に換算する。
                // バーとトークン数の設定を読んだ後でないと換算できないので、ここで読む。
                if (display.ContainsKey("nameWidth"))
                    HudNameWidth = Core.HudLayout.ClampName((int)Json.Long(display, "nameWidth", HudNameWidth));
                else if (display.ContainsKey("hudWidth"))
                    HudNameWidth = Core.HudLayout.NameWidthFromPanel(
                        (int)Json.Long(display, "hudWidth", 0), HudShowBar, HudShowTokens);
                // resetLeadMinutes（0.11.0 までの「リセットの 30 分前から」の分数）は使わなくなったので読まない。
            }

            var ext = Json.Obj(o, "externalSessions");
            if (ext != null)
            {
                ExternalSessionsEnabled = Json.Bool(ext, "enabled", ExternalSessionsEnabled);
                ExternalSessionsMax = Math.Max(1, (int)Json.Long(ext, "max", ExternalSessionsMax));
            }

            var models = Json.Obj(o, "modelLimits");
            if (models != null)
            {
                foreach (var kv in models)
                {
                    var limit = (int)Json.ToLong(kv.Value);
                    if (limit > 0) ModelLimits[kv.Key] = limit;
                }
            }

            FetchModelLimits = Json.Bool(o, "fetchModelLimits", FetchModelLimits);
            CheckUpdates = Json.Bool(o, "checkUpdates", CheckUpdates);
        }

        /// <summary>
        /// 通知の設定を読む。{ "warn": true, "danger": true } の形と、0.9.0 までの true / false
        /// （true は両方、false はどちらも通知しない）の両方を受ける。
        /// </summary>
        private static NotifyLevels ReadNotify(Dictionary<string, object> d, string key, NotifyLevels fallback)
        {
            var levels = Json.Obj(d, key);
            if (levels != null)
                return new NotifyLevels(Json.Bool(levels, "warn", fallback.Warn), Json.Bool(levels, "danger", fallback.Danger));

            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return fallback;
            var all = Json.Bool(d, key, fallback.Any);
            return new NotifyLevels(all, all);
        }

        private static JObj NotifyJson(NotifyLevels levels)
        {
            return new JObj().Add("warn", levels.Warn).Add("danger", levels.Danger);
        }

        private static double Dbl(Dictionary<string, object> d, string key, double fallback)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static int Clamp(int v, int lo, int hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        /// <summary>
        /// 保存する。書けなかったら false（呼び出し側が利用者に知らせる）。
        /// 手で書いたコメントは残らない（読み込み時に取り除いているため）。
        /// </summary>
        public bool Save()
        {
            var modelLimits = new JObj();
            foreach (var kv in ModelLimits) modelLimits.Add(kv.Key, kv.Value);

            var display = new JObj()
                .Add("theme", Theme)
                .Add("opacity", Opacity)
                .Add("clickThrough", ClickThrough)
                .Add("textSize", HudTextSize)
                .Add("nameWidth", HudNameWidth)
                .Add("showRateLimits", HudShowRateLimits)
                .Add("showSessions", HudShowSessions)
                .Add("hideIdleSessions", HideIdleSessions)
                .Add("idleHours", IdleHours)
                .Add("hideStoppedSessions", HideStoppedSessions)
                .Add("hideWhenFullscreen", HideWhenFullscreen)
                .Add("hideFromCapture", HideFromCapture)
                .Add("showBar", HudShowBar)
                .Add("showTokens", HudShowTokens)
                .Add("showModel", HudShowModel)
                .Add("showEffort", HudShowEffort)
                .Add("highlightWaiting", HudHighlightWaiting)
                .Add("showSubagents", HudShowSubagents)
                .Add("rowLayout", HudRowLayout)
                .Add("showResets", ShowResets)
                .Add("showAtStartup", HudShowAtStartup);
            // 未設定なら位置のキーを書かない（キーが無い＝右下の隅）。
            if (HasHudPosition) display.Add("hudX", HudX).Add("hudY", HudY);
            display.Add("hudAnchor", HudAnchorBottom ? "bottom" : "top");

            var root = new JObj()
                .Add("thresholds", new JObj()
                    .Add("context", new JObj().Add("warn", ContextWarn).Add("danger", ContextDanger))
                    .Add("fiveHour", new JObj().Add("warn", FiveHourWarn).Add("danger", FiveHourDanger))
                    .Add("weekly", new JObj().Add("warn", WeeklyWarn).Add("danger", WeeklyDanger))
                    .Add("marks", LevelMarks))
                .Add("notify", new JObj()
                    .Add("enabled", new JObj()
                        .Add("context", NotifyJson(NotifyContext))
                        .Add("fiveHour", NotifyJson(NotifyFiveHour))
                        .Add("weekly", NotifyJson(NotifyWeekly)))
                    .Add("hysteresisPts", NotifyHysteresisPts)
                    .Add("minRepeatMinutes", NotifyMinRepeatMinutes))
                .Add("autoCompactWindow", AutoCompactWindow == CompactWindow.Auto ? (object)"auto" : AutoCompactWindow)
                .Add("pollSeconds", PollSeconds)
                .Add("hotkey", Hotkey)
                .Add("clickThroughHotkey", ClickThroughHotkey)
                .Add("language", Language)
                .Add("tray", new JObj()
                    .Add("mode", TrayMode)
                    .Add("label", TrayLabel)
                    .Add("values", OrderedTrayValues().ToArray()))
                .Add("display", display)
                .Add("externalSessions", new JObj()
                    .Add("enabled", ExternalSessionsEnabled)
                    .Add("max", ExternalSessionsMax))
                .Add("modelLimits", modelLimits)
                .Add("fetchModelLimits", FetchModelLimits)
                .Add("checkUpdates", CheckUpdates);

            try
            {
                Directory.CreateDirectory(Dir);
                // 一時ファイルへ書いてから置換する。読み手が半端な内容を掴まないように。
                // 「削除してから移動」だと、その間に読まれたとき「ファイルが無い＝既定値」になるので、
                // 1 回で入れ替わる File.Replace を使う。
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JObj.Write(root), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
