using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using CtxTray.Config;
using CtxTray.Core;
using CtxTray.Native;

namespace CtxTray.Ui
{
    /// <summary>
    /// 設定ダイアログ。4 つのタブ（HUD／トレイアイコン／しきい値と通知／全般）に分ける。
    ///
    /// 以前は全項目を縦 1 列に並べていたが、長くてスクロールが要り、
    /// どこに何があるか探しにくかった（利用者の指摘、2026-09-15）。
    ///
    /// OK を押すと AppConfig.Save() するだけ。既存の設定ファイル監視がそれを拾って
    /// 反映するので、反映経路を二重に持たない。
    /// 例外は「右下の隅に戻す」で、設定というより操作なので押した時点で動かす。
    ///
    /// ★ 実行中の設定オブジェクトは書き換えない。OK の時点の最新の設定を複製し、
    ///   この画面が受け持つ値だけを載せて保存する（AppConfig.Clone の説明を参照）。
    ///   開いている間にパネルを動かしたりメニューで透過を切り替えたりしても、古い値で上書きしない。
    ///
    /// 圧縮点は観測で較正される値なので編集させず、現在値だけを見せる。
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        /// <summary>行ラベルの列の幅（S で掛ける前の値）。</summary>
        private const int LabelColumn = 180;

        /// <summary>
        /// 窓の中の幅（S で掛ける前の値）。
        /// 560 では英語のラベルや「注意／危険」の行が右端で切れたので広げた。
        /// </summary>
        private const int ContentWidth = 600;

        /// <summary>補助説明のラベルに付ける印。配色で淡くするものを見分ける。</summary>
        private const string HintTag = "hint";

        /// <summary>
        /// この画面が基準にしている設定の複製。画面に入れる値と、表示だけの値（圧縮点など）に使う。
        /// 最初は開いた時点のもので、「適用」で保存するたび、保存したもので置き換える
        /// （言語・配色が変わったかの判定を、実際に反映済みの値と比べるため）。
        /// </summary>
        private AppConfig _config;

        /// <summary>実行中の最新の設定。OK の時点でこれを複製して保存する。</summary>
        private readonly Func<AppConfig> _current;

        private readonly Func<string, TrayGauge> _gaugeFor;
        /// <summary>そのホットキーが空いているかを確かめる（HudForm.IsHotkeyAvailable）。</summary>
        private readonly Func<string, bool> _hotkeyAvailable;
        /// <summary>Windows のライト/ダークが切り替わると入れ替わるので readonly にしない。</summary>
        private Theme _theme;

        /// <summary>
        /// 開いたモニタの表示倍率。窓を作る前に決まっている必要があるので、
        /// 開く場所（マウスのあるモニタ）から引く。プライマリの倍率で固定していた頃は、
        /// 倍率の違う 2 枚目で開くと大きさが合わなかった（2026-09-20）。
        /// 開いたあとに倍率が変わったとき（別のモニタへ動かした・Windows の設定を変えた）は、
        /// その倍率で作り直す（OnDpiChanged）。2026-09-20 には「作り直さない」と決めていたが、
        /// 窓枠だけ Windows が新しい倍率に変え、中身は古い倍率のまま残る半端な状態になったので、
        /// 2026-09-26 に利用者と相談して変えた。
        /// </summary>
        private float _dpiScale;

        /// <summary>
        /// レイアウトの数値（幅・余白・欄の大きさ）の基準にした本文の大きさ（px）。
        /// 数値は、0.4.0 までの利用者の画面（本文 27px・倍率 1.5）で調整したものなので、27 / 1.5 = 18px を 1 倍とする。
        /// </summary>
        private const float DesignFontPixels = 18f;

        /// <summary>
        /// 部品の大きさに掛ける倍率。本文の大きさ ÷ DesignFontPixels。
        ///
        /// ★ 表示倍率ではなく文字の大きさに比例させる（Windows のダイアログ単位と同じ考え方）。
        ///   テキストのサイズだけを上げたときも、ラベルの列や欄の幅が文字と一緒に広がり、はみ出さない。
        ///   テキストのサイズが変わったときは作り直すので readonly にしない（OnSettingChange）。
        /// </summary>
        private float _s;

        /// <summary>本文の文字の大きさ（px）。Windows のメッセージ用フォントのもの。</summary>
        private float _fontPixels;

        /// <summary>
        /// 開いたモニタ。大きさを決めたあとの中央寄せも、この画面の中で行う。
        /// 別のモニタへ動かして作り直したときは、そのモニタに替える。
        /// </summary>
        private Screen _screen;

        /// <summary>利用者が窓をドラッグ（移動・大きさの変更）している最中か。</summary>
        private bool _moving;

        /// <summary>ドラッグ中に倍率が変わった。離したら作り直す。</summary>
        private bool _rescalePending;

        /// <summary>「右下の隅に戻す」が押された。</summary>
        public event EventHandler ResetHudPositionRequested;

        private int S(double v) { return (int)Math.Round(v * _s); }
        private Padding P(int l, int t, int r, int b) { return new Padding(S(l), S(t), S(r), S(b)); }

        // --- タブ ---
        /// <summary>組み立ての根。言語を切り替えたときは、これごと捨てて組み直す。</summary>
        private TableLayoutPanel _root;
        private FlowLayoutPanel _tabStrip;
        private Panel _pageHost;
        private Control _buttons;
        private readonly List<RadioButton> _tabs = new List<RadioButton>();
        private readonly List<ScrollPage> _pages = new List<ScrollPage>();
        private readonly List<ThinScrollBar> _bars = new List<ThinScrollBar>();
        private readonly List<TableLayoutPanel> _grids = new List<TableLayoutPanel>();
        // Row で作った項目名。FitLabelColumn が列の幅を決める。
        private readonly List<Label> _rowLabels = new List<Label>();
        // Hint で作った補足。折り返す幅は FitToContent が窓の幅に合わせる。
        private readonly List<Label> _hints = new List<Label>();

        /// <summary>
        /// 入力欄とその角丸の枠の対応。値の出し入れは部品に対して行い、
        /// 画面に置くときだけ枠に差し替える（Place）。
        /// </summary>
        private readonly Dictionary<Control, FieldFrame> _frames = new Dictionary<Control, FieldFrame>();
        private TableLayoutPanel _grid;   // 組み立て中のタブの格子

        // --- HUD ---
        private CheckBox _hudRate, _hudSessions, _hideIdle, _hideStopped, _external;
        private CheckBox _highlightWaiting;
        private CheckBox _showSubagents;

        /// <summary>強調の文字が入る名前の幅の下限（パネルで測った値。HudForm.BadgeMinNameWidth）。</summary>
        private readonly Func<int> _badgeMinNameWidth;
        /// <summary>サブエージェントの札が入る名前の幅の下限（パネルで測った値。HudForm.SubagentMinNameWidth）。</summary>
        private readonly Func<int> _subagentMinNameWidth;
        private CheckBox _showBar, _showTokens, _clickThrough, _showAtStartup, _hideFullscreen, _hideFromCapture;
        /// <summary>モデルとエフォートをまとめて切り替える（設定ファイルでは showModel と showEffort の 2 つ）。</summary>
        private CheckBox _showModel;
        private ComboBox _rowLayout;

        /// <summary>並べ方（1 段／2 段）は、トークン数かモデルとエフォートがオンのときだけ意味を持つ。</summary>
        private void UpdateRowLayoutEnabled()
        {
            _rowLayout.Enabled = _showTokens.Checked || _showModel.Checked;
        }
        private ThemedNumeric _idleHours, _externalMax, _nameWidth;

        private ComboBox _showResets, _textSize;
        private TrackBar _opacity;
        private Label _opacityValue;
        /// <summary>
        /// 「いま HUD を表示する」。設定ファイルには入らない、いまの表示状態（2026-09-26、利用者の決定）。
        /// クリック透過と同じ並び（チェックボックスの直下に切り替えのキー）にして画面の作りを揃えるために置いた。
        /// 反映は「適用」の時点。開いている間にキーやトレイで切り替えたら SyncHudVisible で合わせる。
        /// </summary>
        private CheckBox _showHud;
        private readonly Func<bool> _hudVisible;
        private readonly Action<bool> _setHudVisible;

        /// <summary>利用者が「いま HUD を表示する」を押して決めた値。押していなければ null（自動起動と同じ扱い）。</summary>
        private bool? _hudWanted;

        /// <summary>表示／非表示のキーの欄。欄には「なし」も出すので、値は _hotkeyValue に持つ。</summary>
        private TextBox _hotkey;
        private Label _hotkeyWarning;
        private string _hotkeyValue = string.Empty;

        /// <summary>クリックを後ろに通すキーの欄。欄には「なし」も出すので、値は _clickThroughKeyValue に持つ。</summary>
        private TextBox _clickThroughKey;
        private Label _clickThroughKeyWarning;
        private string _clickThroughKeyValue = string.Empty;

        // --- トレイアイコン ---
        private RadioButton _modeMulti, _modeSingle;
        private CheckBox _showContext, _showFiveHour, _showWeekly;
        private readonly Dictionary<string, Label> _swatches = new Dictionary<string, Label>();
        private Label _labelHeading;
        private RadioButton _labelLetters, _labelGlyphs, _labelPercent;
        private PictureBox _preview;

        // --- しきい値と通知 ---
        private ThemedNumeric _ctxWarn, _ctxDanger, _fhWarn, _fhDanger, _wkWarn, _wkDanger;
        private ThemedNumeric _hysteresis, _minRepeat;
        private Label _thresholdOrderWarning;
        private Label _ctxOverCompactWarning;
        private CheckBox _levelMarks;
        private CheckBox _notifyCtxWarn, _notifyCtxDanger, _notifyFhWarn, _notifyFhDanger, _notifyWkWarn, _notifyWkDanger;

        // --- 全般 ---
        private ComboBox _themeCombo, _language;
        private ThemedNumeric _poll;

        // 自動圧縮（/autocompact と同じ書き方で入力する。Core/CompactWindow）
        private ComboBox _compactMode;
        private TextBox _compactBox;
        private Label _compactInfo, _compactError;
        /// <summary>「指定する」で最後に正しく読めた値。まだ無ければ Auto（0）。</summary>
        private long _compactCustom;
        /// <summary>欄に案内（「例: 500k」の淡い文字）を出している間は true。</summary>
        private bool _compactPrompting;

        /// <summary>サインイン時の自動起動。設定ファイルではなくスタートアップのショートカット（AutoStart）。</summary>
        private CheckBox _autoStart;

        /// <summary>
        /// 利用者が自動起動のチェックを押して決めた値。押していなければ null で、「適用」で何もしない。
        /// 組み直し（言語・文字の大きさ）の後も、押した値を残す。
        /// </summary>
        private bool? _autoStartWanted;

        // --- モデル ---
        /// <summary>一覧に出すモデル（組み込み・取得済み・設定・使ったのに不明だったもの）。</summary>
        private readonly Func<IList<Collect.ModelEntry>> _models;
        /// <summary>「今すぐ確認」で呼ぶ（上限が分からないモデルを、待たずに公式ドキュメントで確かめる）。</summary>
        private readonly Action _checkNowAction;
        private CheckBox _fetchDocs;
        private Button _checkNow;
        private Label _checkNowStatus;
        private int _modelsTab = -1;
        /// <summary>上限を選べる行（不明・手動）。モデル ID → ドロップダウン。</summary>
        private readonly Dictionary<string, ComboBox> _limitPickers =
            new Dictionary<string, ComboBox>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 選べる上限。今のモデルはこの 2 通りしかないので、数字を打たせず選ばせる
        /// （桁を打ち間違えると、気づかないまま % がずれる）。ほかの値は設定ファイルで書ける。
        /// </summary>
        private static readonly int[] LimitChoices = { 200000, 1000000 };

        // --- 更新の確認（全般タブ） ---
        /// <summary>いまの確認の状態（確認中・最新・新しい版あり・失敗）。</summary>
        private readonly Func<Collect.UpdateStatus> _updateStatus;
        /// <summary>「今すぐ確認」で呼ぶ。</summary>
        private readonly Action _checkUpdatesNow;
        /// <summary>ダウンロードページを開く。</summary>
        private readonly Action _openRelease;
        private CheckBox _checkUpdates;
        private Button _updCheckNow, _updOpen;
        private Label _updStatus;

        public SettingsForm(Func<AppConfig> current, Func<string, TrayGauge> gaugeFor,
                            Func<string, bool> hotkeyAvailable,
                            Func<IList<Collect.ModelEntry>> models = null, Action checkNow = null,
                            Func<bool> hudVisible = null, Action<bool> setHudVisible = null,
                            Func<Collect.UpdateStatus> updateStatus = null, Action checkUpdatesNow = null,
                            Action openRelease = null, Func<int> badgeMinNameWidth = null,
                            Func<int> subagentMinNameWidth = null)
        {
            _badgeMinNameWidth = badgeMinNameWidth;
            _subagentMinNameWidth = subagentMinNameWidth;
            _current = current;
            _config = current().Clone();
            _gaugeFor = gaugeFor;
            _hotkeyAvailable = hotkeyAvailable;
            _models = models;
            _checkNowAction = checkNow;
            _hudVisible = hudVisible;
            _setHudVisible = setHudVisible;
            _updateStatus = updateStatus;
            _checkUpdatesNow = checkUpdatesNow;
            _openRelease = openRelease;
            _theme = Theme.Resolve(_config.Theme);

            // 倍率と置き場所は、窓を作る前にマウスのあるモニタから決める。
            var origin = Cursor.Position;
            _dpiScale = Dpi.ScaleForPoint(origin);
            _screen = Screen.FromPoint(origin);

            // 題名に版を出す。不具合の報告でどの版か分かるように（2026-09-18）。
            Text = Strings.Get("set.title") + " — " + AppVersion.Display;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            // 中央寄せは自分で行う（CenterScreen だと開くモニタを選べない）。
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true;
            // タスクバー・Alt+Tab に出るアイコン。指定しないと WinForms 内蔵の
            // 古い既定アイコンになる（利用者の指摘、2026-09-20）。
            Icon = AppIconRenderer.Load();

            // 倍率は自分で掛ける。WinForms の自動スケールに任せると、
            // .NET Framework では DeviceDpi が 96 のままなので効かない（Dpi.cs 参照）。
            AutoScaleMode = AutoScaleMode.None;
            ApplyTextSize(Dpi.MessageFont(_dpiScale));
            ClientSize = new Size(S(ContentWidth), S(600));
            // 作った時点から開くモニタの上に置く（あとで FitToContent が高さを決めて置き直す）。
            CenterOnScreen();

            // 並べるのは OnLoad の FitToContent で 1 回だけ（Hold の説明を参照）。
            SuspendLayout();
            Build();
            Load_(_config);
            ApplyTheme();
            SelectTab(0);
            ResumeLayout(false);
        }

        /// <summary>
        /// 本文の文字をタイトルバーと同じ系統（Windows のメッセージ用フォント）の大きさにし、部品の倍率を合わせる。
        ///
        /// ★ フォントはピクセル単位で作る。ポイントで作ると WinForms がサインイン時の倍率で換算し直し、
        ///   倍率が二重に掛かる（0.4.0 まで。Dpi.MessageFont の説明を参照）。
        /// ★ 書体も Windows のもの（日本語の Windows なら Yu Gothic UI）。HUD と同じ Theme.FontFamily だと、
        ///   日本語が代替フォントで描かれ、同じ大きさでもタイトルバーより一回り大きく見えた
        ///   （2026-09-26、実寸の見本を見比べて利用者が決定）。取れなかったときだけ Theme.FontFamily。
        /// </summary>
        private void ApplyTextSize(SystemFont font)
        {
            _fontPixels = font.Pixels;
            _s = _fontPixels / DesignFontPixels;
            Font = new Font(font.Face ?? Theme.FontFamily, _fontPixels, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        /// <summary>
        /// Windows の設定が変わった。テキストのサイズ（や書体）が変わっていたら、その大きさで組み直す。
        ///
        /// 変わった場所を知らせる文字列は設定によってまちまちなので当てにせず、
        /// いまの大きさを尋ね直して比べる（安い呼び出しなので、関係ない変更で来ても困らない）。
        /// 表示倍率が変わったとき（OnDpiChanged）もここを通る。
        /// </summary>
        private void OnSettingChange()
        {
            var font = Dpi.MessageFont(_dpiScale);
            if (Math.Abs(font.Pixels - _fontPixels) < 0.5f
                && string.Equals(font.Face ?? Theme.FontFamily, Font.Name, StringComparison.OrdinalIgnoreCase)) return;

            // 画面の値は、倍率を変える前（いまの部品があるうち）に読み取る。
            var values = FromScreen();
            ApplyTextSize(font);
            Rebuild(values);
        }

        /// <summary>
        /// 表示倍率が変わった（別のモニタへ動かした・Windows の拡大縮小を変えた）。新しい倍率で作り直す。
        ///
        /// ドラッグの途中で倍率の境目をまたいだときは、離すまで待つ。作り直しには 1 秒ほどかかり、
        /// ドラッグの途中で行うと窓が引っかかる。
        /// </summary>
        private void OnDpiChanged(int dpi)
        {
            if (dpi >= 48) _dpiScale = dpi / 96f;

            if (_moving)
            {
                _rescalePending = true;
                return;
            }

            _screen = Screen.FromHandle(Handle);
            OnSettingChange();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FitToContent(true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // 窓枠（タイトルバー・枠線）は Windows が描くので、中身とは別に色を渡す。
            WindowChrome.Apply(Handle, _theme);
        }

        protected override void WndProc(ref Message m)
        {
            // Windows のライト/ダークの切り替え。この画面は非モーダルで出しっぱなしにできるので、
            // HUD と同じように開いたまま追従させる（2026-09-20、利用者の決定）。
            if (m.Msg == NativeMethods.WM_SETTINGCHANGE && m.LParam != IntPtr.Zero)
            {
                string area = null;
                try { area = Marshal.PtrToStringAuto(m.LParam); }
                catch { }

                if (string.Equals(area, "ImmersiveColorSet", StringComparison.Ordinal))
                    ReloadTheme();
            }

            // テキストのサイズの変更。組み直すと部品を捨てるので、この窓の処理を終えてから行う。
            if (m.Msg == NativeMethods.WM_SETTINGCHANGE && IsHandleCreated)
                BeginInvoke((Action)OnSettingChange);

            // コントラストテーマの入り切りは別の合図で来る。
            if (m.Msg == NativeMethods.WM_THEMECHANGED) ReloadTheme();

            // 表示倍率の変更。新しい倍率は wParam の下位 16 ビット。
            // 窓の大きさは作り直しのあとで自分で決めるので、Windows の勧める大きさは使わない。
            if (m.Msg == NativeMethods.WM_DPICHANGED && IsHandleCreated)
            {
                var dpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                BeginInvoke((Action)(() => OnDpiChanged(dpi)));
            }

            if (m.Msg == NativeMethods.WM_ENTERSIZEMOVE) _moving = true;
            if (m.Msg == NativeMethods.WM_EXITSIZEMOVE)
            {
                _moving = false;
                if (_rescalePending)
                {
                    _rescalePending = false;
                    BeginInvoke((Action)(() => OnDpiChanged(0)));
                }
            }

            base.WndProc(ref m);
        }

        /// <summary>
        /// 配色を読み直して塗り直す。
        /// 設定のテーマが light / dark 固定なら Theme.Resolve が同じ色を返すので、
        /// Windows の切り替えでは見た目が変わらない（意図どおり）。
        /// </summary>
        private void ReloadTheme()
        {
            _theme = Theme.Resolve(_config.Theme);

            ApplyTheme();
            WindowChrome.Apply(Handle, _theme);
            foreach (var bar in _bars) bar.Theme = _theme;
            Invalidate(true);
        }

        /// <summary>
        /// 窓の幅を中身に、高さをいちばん長いタブが収まる高さに合わせる。
        /// 画面より高くなる場合だけ画面の 9 割で止め、タブの中をスクロールさせる。
        ///
        /// ★ 幅は決め打ち（ContentWidth）を下限にし、上のタブ見出しの列と下のボタンの列が収まるまで広げる。
        ///   英語の見出しは日本語より長く、決め打ちの幅では「General」の右端が切れ、
        ///   あおりで下の「Apply」も窓の外へはみ出していた（2026-09-26、利用者の指摘。0.4.0 から）。
        ///   この 2 列は折り返さないので、窓の方を合わせる。表の中身は折り返すので幅の計算に入れない。
        /// </summary>
        /// <param name="center">
        /// 開いたときは中央へ置く。開いたあとの組み直し（言語・文字の大きさ・倍率）では、
        /// 利用者が置いた場所から動かさず、はみ出した分だけ画面の内側へ戻す。
        /// </param>
        private void FitToContent(bool center)
        {
            var width = Math.Max(S(ContentWidth),
                                 Math.Max(_tabStrip.GetPreferredSize(Size.Empty).Width,
                                          _buttons.GetPreferredSize(Size.Empty).Width));
            ClientSize = new Size(Math.Min(width, (int)(_screen.WorkingArea.Width * 0.9)), ClientSize.Height);
            PerformLayout();

            var inner = ClientSize.Width - S(16) * 2;

            // 補足は窓の幅いっぱいまで使って折り返す。決め打ちの幅（540）だと、窓が広い（タブが 6 つ・英語）ときに
            // 窓の幅よりずっと手前で文の途中が改行され、不自然だった（2026-10-03、利用者の指摘）。
            // ラベルの外側の余白の分だけ狭める。高さが変わるので、いちばん高いタブを測る前に行う。
            foreach (var hint in _hints)
                hint.MaximumSize = new Size(Math.Max(S(200), inner - hint.Margin.Horizontal), 0);

            var tallest = 0;
            foreach (var grid in _grids)
                tallest = Math.Max(tallest, grid.GetPreferredSize(new Size(inner, 0)).Height);

            // ページの上下の余白は表の Padding に入っている（BeginPage）ので、tallest に含まれる。
            var wanted = _tabStrip.Height + _buttons.Height + tallest + S(8);
            var limit = (int)(_screen.WorkingArea.Height * 0.9);
            ClientSize = new Size(ClientSize.Width, Math.Min(wanted, limit));
            if (center) CenterOnScreen();
            else KeepOnScreen();

            // 高さが決まってから、ページと自前のスクロールバーを合わせる。
            PerformLayout();
            LayoutPages();
        }

        /// <summary>
        /// 開いたモニタの作業領域の中央へ置く。
        /// CenterToScreen はいま窓が載っているモニタを見るので、
        /// 別のモニタで開いた直後に呼ぶと意図しない画面へ寄る。
        /// </summary>
        private void CenterOnScreen()
        {
            var work = _screen.WorkingArea;
            Location = new Point(work.Left + (work.Width - Width) / 2,
                                 work.Top + Math.Max(0, (work.Height - Height) / 2));
        }

        /// <summary>いまの場所のまま、はみ出した分だけモニタの作業領域の内側へ戻す（左上を優先して見せる）。</summary>
        private void KeepOnScreen()
        {
            var work = _screen.WorkingArea;
            var x = Math.Max(work.Left, Math.Min(Left, work.Right - Width));
            var y = Math.Max(work.Top, Math.Min(Top, work.Bottom - Height));
            Location = new Point(x, y);
        }

        // --- 組み立て -----------------------------------------------------------

        private void Build()
        {
            _root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(0),
            };
            var root = _root;
            // 列は窓の幅ちょうど。指定しないと列が中身のいちばん広いもの（タブ見出しの列）に合わせて窓より広がり、
            // 同じ列にある下のボタンまで窓の外へ押し出された。
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _tabStrip = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = false,
                Padding = P(12, 10, 12, 0),
                Margin = new Padding(0),
            };
            _pageHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            // 窓の高さが決まった後や、表示倍率が変わった後にも追随させる。
            _pageHost.Resize += (s, e) => LayoutPages();

            Hold(root);
            Hold(_tabStrip);
            Hold(_pageHost);

            BuildHudPage();
            BuildHudContentPage();
            BuildTrayPage();
            BuildThresholdPage();
            BuildModelsPage();
            BuildGeneralPage();

            _buttons = BuildButtons();
            FitLabelColumn();

            root.Controls.Add(_tabStrip, 0, 0);
            root.Controls.Add(_pageHost, 0, 1);
            root.Controls.Add(_buttons, 0, 2);

            // 並べるのは、全部そろってから 1 回だけ（FitToContent）。
            foreach (var c in _held) c.ResumeLayout(false);
            _held.Clear();
            Controls.Add(root);
        }

        /// <summary>組み立て中、並べ直しを止めている入れ物。Build の最後に止めたまま戻す。</summary>
        private readonly List<Control> _held = new List<Control>();

        /// <summary>
        /// 組み立てが終わるまで、この入れ物の並べ直しを止める。
        ///
        /// ★ 止めないと、表に部品を 1 個足すたびに表全体を並べ直し（文字の大きさを測り直す）、
        ///   部品が増えるほど遅くなる。0.4.0 までは開くのに 1 秒以上かかり、その半分近くがこれだった
        ///   （2026-09-26 実測：数値の欄を作り直した後の 0.7 秒が、止めると 0.38 秒。並びは同じ）。
        /// </summary>
        private void Hold(Control c)
        {
            c.SuspendLayout();
            _held.Add(c);
        }

        /// <summary>
        /// パネルのタブ（操作だけ）。表示する内容と見た目は次の「パネルの内容」タブ。
        ///
        /// 1 枚だった頃は中身がほかのタブの約 2 倍の高さで、窓の高さがこのタブに合わせて決まるため、
        /// ほかのタブの下が大きく空いた（2026-10-03、利用者の指摘）。操作と見た目で 2 枚に分けた（実寸の見本 2 案から利用者が選択）。
        /// </summary>
        private void BuildHudPage()
        {
            BeginPage("set.tabHud");
            BuildHudControls();
        }

        private void BuildHudContentPage()
        {
            BeginPage("set.tabHudContent");

            // HUD と同じ並び（セッションごとのコンテキスト → レート枠）。
            // 詳細設定の折りたたみをやめて全部を表に出し、高さは横に並べて抑える（2026-10-03、利用者の提案）。
            Section("set.secHudContent");
            _hudSessions = Check("set.hudShowSessions");
            _hudRate = Check("set.hudShowRate");
            // 両方外すと HUD が空になるので、最後の 1 つは外させない。
            _hudRate.CheckedChanged += (s, e) => { if (!_hudRate.Checked && !_hudSessions.Checked) _hudRate.Checked = true; };
            _hudSessions.CheckedChanged += (s, e) => { if (!_hudRate.Checked && !_hudSessions.Checked) _hudSessions.Checked = true; };
            Full(Side(_hudSessions, _hudRate));

            // 並びは ResetDisplay.Modes と同じで、既定値（注意の値を超えたら）が先頭（2026-10-03、利用者の指摘）。
            _showResets = Combo(Strings.Get("set.resetWarn"),
                                Strings.Get("set.always"),
                                Strings.Get("set.never"));
            // リセット時刻はレート枠の行にだけ出るので、レート枠を出さないときは押せなくする。
            _hudRate.CheckedChanged += (s, e) => _showResets.Enabled = _hudRate.Checked;
            Row("set.showResets", _showResets);

            // 行に出すもの。どれもオンにした分だけパネルが広がる（名前は縮まない。Core/HudLayout.cs）。
            Section("set.secHudColumns");
            _showBar = Check("set.showBar");

            // モデルとエフォート → トークン数 の順。パネルでもモデルとエフォートが左、トークン数が右にあるため
            // （2026-09-29、利用者の指摘。以前はトークン数が先だった）。
            // モデル名とエフォート。出し方は実寸の見本で選んだ 2 つ（2026-09-26）。
            // 別々に選べても使い分ける場面が無いので、1 つのチェックボックスにした（2026-09-27、利用者の提案）。
            _showModel = Check("set.showModel");
            // 「オフでも行の詳細には出る」の補足は、説明を短くしたときに外した（2026-09-26、利用者の指摘）。
            _showTokens = Check("set.showTokens");
            Full(Side(_showBar, _showModel, _showTokens));

            // 1 段／2 段。トークン数とモデルとエフォートの両方に効くので、どちらかの下に字下げせず並べる
            // （2026-09-29。以前はモデルとエフォートだけの「表示位置」で、その下に字下げしていた）。
            _rowLayout = Combo(Strings.Get("set.layoutOneLine"), Strings.Get("set.layoutTwoLine"));
            _showTokens.CheckedChanged += (s, e) => UpdateRowLayoutEnabled();
            _showModel.CheckedChanged += (s, e) => UpdateRowLayoutEnabled();
            Row("set.rowLayout", _rowLayout);

            // 状態の丸は常に出るので、ここで選ぶのは待っている行の強調だけ（2026-10-03、利用者の決定）。
            _highlightWaiting = Check("set.highlightWaiting");
            Full(_highlightWaiting);
            // 下限の値はパネルで測ったもの（倍率と書体で変わる）。測れなければ補足は出さない。
            var badgeMin = MeasuredMinimum(_badgeMinNameWidth);
            if (badgeMin > HudLayout.MinNameWidth)
                Hint(null).Text = Strings.Format("set.highlightWaitingHint", badgeMin);

            _showSubagents = Check("set.showSubagents");
            Full(_showSubagents);
            // 下限の補足は強調と同じ書き方。測れなければ 1 行目だけ。
            var subagentMin = MeasuredMinimum(_subagentMinNameWidth);
            Hint(null).Text = subagentMin > HudLayout.MinNameWidth
                ? Strings.Format("set.showSubagentsHint", subagentMin)
                : Strings.Get("set.showSubagentsHintShort");

            Section("set.secHudSessions");
            _hideIdle = new CheckBox { AutoSize = true, Margin = InlineCheckMargin };
            _idleHours = Number(1, 8760);
            _hideIdle.CheckedChanged += (s, e) => _idleHours.Enabled = _hideIdle.Checked;
            // 英語は文字が四角の後に来る。ほかのチェックボックスの文字と同じ位置にそろえる（日本語は空）。
            var idlePre = Text_("set.hideIdlePre");
            if (idlePre != null)
            {
                idlePre.Padding = P(0, 6, 4, 0);
                idlePre.Margin = new Padding(0, idlePre.Margin.Top, idlePre.Margin.Right, idlePre.Margin.Bottom);
            }
            Full(Flow(_hideIdle, Toggles(idlePre, _hideIdle), _idleHours,
                      Toggles(Text_("set.hideIdlePost"), _hideIdle)));

            _hideStopped = Check("set.hideStopped");
            Full(_hideStopped);

            _external = Check("set.external");
            _externalMax = Number(1, 99);
            _external.CheckedChanged += (s, e) => _externalMax.Enabled = _external.Checked;
            Full(Flow(_external, Text_("set.externalMaxPre"), _externalMax, Text_("set.externalMaxPost")));

            Section("set.secHudLook");
            _textSize = Combo(120, Strings.Get("set.sizeXSmall"), Strings.Get("set.sizeSmall"), Strings.Get("set.sizeNormal"),
                              Strings.Get("set.sizeLarge"), Strings.Get("set.sizeXLarge"));
            _opacity = new TrackBar
            {
                Minimum = 20, Maximum = 100, TickFrequency = 10,
                SmallChange = 5, LargeChange = 10, Width = S(200), AutoSize = false, Height = S(34),
            };
            _opacityValue = new Label { AutoSize = true, Padding = P(4, 8, 0, 0) };
            _opacity.ValueChanged += (s, e) => _opacityValue.Text = _opacity.Value + "%";
            var opacityLabel = Text_("set.opacity");
            opacityLabel.Margin = new Padding(S(24), 0, 0, 0);
            Row("set.textSize", Flow(_textSize, opacityLabel, _opacity, _opacityValue));

            _nameWidth = Number(HudLayout.MinNameWidth, HudLayout.MaxNameWidth);
            Row("set.nameWidth", Flow(_nameWidth, Unit(Strings.Format("set.nameWidthUnit", HudLayout.DefaultNameWidth))));
            Hint("set.nameWidthHint");
            _highlightWaiting.CheckedChanged += (s, e) => UpdateNameWidthMinimum();
            _showSubagents.CheckedChanged += (s, e) => UpdateNameWidthMinimum();
        }

        /// <summary>
        /// 起動（サインイン時に ctxtray を起動するか）。全般タブの先頭。
        ///
        /// 自動起動は以前からトレイのメニュー（ログオン時に起動）にあったが、設定画面には無く、
        /// 選べないように見えた（2026-09-26、利用者の指摘）。
        /// 中身はメニューと同じ AutoStart（スタートアップフォルダのショートカット）で、設定ファイルには入らない。
        /// 「起動したときに HUD を表示する」は HUD のことなので、パネルのタブの「パネルの操作」に置く。
        /// </summary>
        private void BuildStartup()
        {
            Section("set.secStartup");
            _autoStart = Check("set.autoStart");
            // 利用者が押したときだけ覚える。押していなければ「適用」で何もしない
            // （開いている間にメニューで切り替えた状態を、古いチェックで上書きしないため）。
            _autoStart.Click += (s, e) => _autoStartWanted = _autoStart.Checked;
            Full(_autoStart);
            Hint("set.autoStartHint");
        }

        /// <summary>
        /// HUD の操作（表示・起動時の表示・全画面・クリック透過・位置）。パネルのタブの中身。
        ///
        /// 経緯：2026-09-26 午後、HUD タブがごちゃごちゃしている（利用者の指摘）のを受けて、
        /// 「見た目ではなく振る舞い」として全般タブの先頭へ移した。同じ日の夜に「HUD を表示する」・
        /// 切り替えのキー・「起動」の節が増えて全般タブがいちばん長くなり、HUD の項目が HUD 以外のタブにある
        /// ちぐはぐさも目立ったので、HUD タブへ戻した（利用者の決定）。その後も HUD タブが長すぎたので、
        /// 2026-10-03 に操作（このタブ）と内容・見た目（「パネルの内容」タブ）に分けた。
        ///
        /// キーは、それが切り替えるもののチェックボックスの直下に字下げして置く（2026-09-26、利用者の決定）。
        /// 2 つの欄の操作（押し方・Delete で「なし」）は同じ（欄ごとに変えると、片方にしか効かない操作に見えた）。
        /// 押し方は説明文ではなく欄の中の案内で伝える（KeyBox、2026-09-27）。
        /// </summary>
        private void BuildHudControls()
        {
            // 見出し「パネルの操作」はタブの名前と同じになったので置かない（2026-10-03）。

            // 「いま HUD を表示する」とその切り替えのキー。下のクリック透過と同じ並びにする。
            // 「起動時にパネルを表示する」との違いは、名前（「起動時に」の有無）で伝える（2026-09-27、利用者の指摘で補足文を外した）。
            _showHud = Check("set.showHud");
            _showHud.Click += (s, e) => _hudWanted = _showHud.Checked;
            Full(_showHud);
            _hotkey = KeyBox(() => _hotkeyValue);
            _hotkey.KeyDown += (s, e) => OnKeyBoxKeyDown(e, SetHotkey);
            Full(Flow(Indent(), Text_("set.toggleKey"), _hotkey));
            // ほかのアプリが使っているキーを選んだときだけ出す。
            _hotkeyWarning = Hint("set.hotkeyTaken");
            _hotkeyWarning.Visible = false;

            // いまの表示（上）と取り違えないよう、補足で違いを書いてすぐ下に置く。
            _showAtStartup = Check("set.showAtStartup");
            Full(_showAtStartup);

            _hideFullscreen = Check("set.hideFullscreen");
            Full(_hideFullscreen);
            Hint("set.hideFullscreenHint");

            // 「非表示」を自分の画面から消えることと取り違えないよう、補足で自分の画面には出ると書く。
            _hideFromCapture = Check("set.hideFromCapture");
            Full(_hideFromCapture);
            Hint("set.hideFromCaptureHint");

            // チェックボックスの文は折り返せないので、長い注意書きは補足の行に分ける。
            _clickThrough = Check("set.clickThrough");
            Full(_clickThrough);
            Hint("set.clickThroughHint");

            // クリックを後ろに通すかどうかのキー。既定は無し（AppConfig.ClickThroughHotkey の説明を参照）。
            _clickThroughKey = KeyBox(() => _clickThroughKeyValue);
            _clickThroughKey.KeyDown += (s, e) => OnKeyBoxKeyDown(e, SetClickThroughKey);
            Full(Flow(Indent(), Text_("set.toggleKey"), _clickThroughKey));
            // 表示／非表示と同じキー、またはほかのアプリが使っているキーのときだけ出す（文言は UpdateHotkeyWarning が選ぶ）。
            _clickThroughKeyWarning = Hint(null);
            _clickThroughKeyWarning.Visible = false;

            Row("set.position", Button("set.resetPosition", (s, e) =>
            {
                var handler = ResetHudPositionRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            }));
        }

        /// <summary>
        /// トレイアイコンのタブ。値の選び方は両モード共通にした（2026-09-16）。
        /// 以前は 1 個にまとめるモードだけ「形・外側の輪・内側の輪」を別に選ばせていた。
        /// </summary>
        private void BuildTrayPage()
        {
            BeginPage("set.tabTray");

            Section("set.secTrayCount");
            _modeMulti = Radio("set.modeMulti");
            _modeSingle = Radio("set.modeSingle");
            _modeMulti.CheckedChanged += (s, e) => UpdateTrayEnabled();
            // 同じ親に入れたラジオボタンだけが排他になる（タブ列や目印の選択とは別の親）。
            // 既定値（1 個にまとめる）を上に置く（2026-10-03、利用者の指摘）。
            Full(Stack(_modeSingle, _modeMulti));

            Section("set.secTrayValues");
            _showContext = IdentityCheck("set.valContext", "context");
            _showFiveHour = IdentityCheck("set.valFiveHour", "fiveHour");
            _showWeekly = IdentityCheck("set.valWeekly", "weekly");

            _labelHeading = Section("set.secTrayLabel");
            _labelLetters = Radio("set.labelLetters");
            _labelGlyphs = Radio("set.labelGlyphs");
            _labelPercent = Radio("set.labelPercent");
            // 2 択のときは英字の側だけで足りたが、3 択では絵記号⇔数字の切り替えで英字の側が動かない。
            // 全部に付ける（切り替えのたびに 2 回呼ばれるが、描き直しの予約なので害はない）。
            _labelLetters.CheckedChanged += (s, e) => InvalidatePreview();
            _labelGlyphs.CheckedChanged += (s, e) => InvalidatePreview();
            _labelPercent.CheckedChanged += (s, e) => InvalidatePreview();
            Full(Stack(_labelLetters, _labelGlyphs, _labelPercent));
            Hint("set.trayOverflowHint");

            Section("set.secTrayPreview");
            _preview = new PictureBox { Width = S(360), Height = S(56), Margin = P(0, 2, 0, 2) };
            _preview.Paint += PaintPreview;
            Full(_preview);
            Hint("set.previewHint");
        }

        /// <summary>注意・危険の色見本。Paint_ が地の色を塗り直すので ApplyTheme で塗り直す。</summary>
        private readonly List<KeyValuePair<Label, Level>> _levelSwatches = new List<KeyValuePair<Label, Level>>();

        /// <summary>
        /// 色見本の小さな塗りの四角（地の色で塗る）。しきい値と通知のタブ、トレイアイコンのタブで同じ形。
        /// ★ 文字の ■ は幅を取り、150% で危険の「%」が右端からはみ出した（2026-10-01）。
        ///   トレイアイコンのタブも同じ四角にそろえた（利用者の決定）。
        /// </summary>
        private Label Swatch()
        {
            return new Label { AutoSize = false, Size = new Size(S(9), S(9)), Margin = P(6, 14, 0, 0) };
        }

        private Label LevelSwatch(Level level)
        {
            var swatch = Swatch();
            _levelSwatches.Add(new KeyValuePair<Label, Level>(swatch, level));
            return swatch;
        }

        /// <summary>
        /// 通知の 1 つ: 文字を持たないチェックボックス、色の四角、文字（四角と文字を押しても切り替わる）。
        /// トレイアイコンのタブの「表示する値」（IdentityCheck）と同じ並びにして、上のしきい値の色と対だと分かるようにする
        /// （2026-10-01、実寸の見本で 3 案を見比べて利用者が決めた）。
        /// </summary>
        private Control LevelCheck(Level level, bool first, out CheckBox box)
        {
            box = new CheckBox { AutoSize = true };
            box.Margin = first ? BareCheckMargin : P(18, 11, 0, 0);
            var swatch = Toggles(LevelSwatch(level), box);
            var text = Toggles(Unit(Strings.Get(level == Level.Danger ? "set.danger" : "set.warn")), box);
            return Flow(box, swatch, text);
        }

        /// <summary>値 1 つ分の通知の行（注意・危険）。</summary>
        private void NotifyRow(string labelKey, out CheckBox warn, out CheckBox danger)
        {
            Row(labelKey, Flow(LevelCheck(Level.Warn, true, out warn), LevelCheck(Level.Danger, false, out danger)));
        }

        private void BuildThresholdPage()
        {
            BeginPage("set.tabThresholds");

            Section("set.secThreshold");
            _ctxWarn = Percent();
            _ctxDanger = Percent();
            Row("set.ctxThreshold", WarnDanger(_ctxWarn, _ctxDanger));
            // 補足文は置かない。% はパネルと同じ基準なので説明が要らない
            // （基準が違った 0.3.0 までは、換算した % とトークン数を添えていた）。
            // 自動圧縮の位置以上の値は、その色になる前に圧縮されるので起きない。
            // 位置は全般タブの「自動圧縮」で変わるので、ここで知らせる。
            _ctxOverCompactWarning = Hint(null);

            _fhWarn = Percent();
            _fhDanger = Percent();
            Row("set.fhThreshold", WarnDanger(_fhWarn, _fhDanger));

            _wkWarn = Percent();
            _wkDanger = Percent();
            Row("set.wkThreshold", WarnDanger(_wkWarn, _wkDanger));

            // 注意が危険より大きいと、判定が危険を先に見るので注意が一度も起きない。
            // ホットキーの赤字と同じ作りで、その場で知らせる（値は勝手に直さない）。
            _thresholdOrderWarning = Hint("set.thresholdOrder");

            // 色だけだと、赤と緑の区別が付きにくい人には通常と危険が見分けられない。
            _levelMarks = Check("set.levelMarks");
            Full(_levelMarks);
            Hint("set.levelMarksHint");
            foreach (var box in new[] { _ctxWarn, _ctxDanger, _fhWarn, _fhDanger, _wkWarn, _wkDanger })
                box.ValueChanged += (s, e) => UpdateThresholdOrderWarning();

            // 値ごとに注意と危険を分けて選ぶ（2026-10-01）。しきい値は上の 1 組だけなので、補足でそれを言う。
            Section("set.secNotify");
            Hint("set.notifySameHint");
            NotifyRow("set.notifyContext", out _notifyCtxWarn, out _notifyCtxDanger);
            NotifyRow("set.notifyFh", out _notifyFhWarn, out _notifyFhDanger);
            NotifyRow("set.notifyWk", out _notifyWkWarn, out _notifyWkDanger);

            _hysteresis = Number(0, 50);
            Row("set.hysteresis", Flow(Text_("set.hysteresisPre"), _hysteresis, Text_("set.hysteresisUnit")));
            // 例の数字は欄の値に合わせる（固定の例だと、値を変えたときに説明と食い違う）。
            // 例はこの値が効くコンテキスト（既定の注意）で書く。5時間枠・週間枠はリセットで必ず 0% に戻るので効かない。
            var hysteresisHint = Hint(null);
            EventHandler showExample = (s, e) =>
                hysteresisHint.Text = Strings.Format("set.hysteresisHint",
                    Math.Max(0, ExampleWarn - (int)_hysteresis.Value), ExampleWarn);
            _hysteresis.ValueChanged += showExample;
            showExample(null, EventArgs.Empty);
            _minRepeat = Number(0, 1440);
            Row("set.minRepeat", Flow(_minRepeat, Text_("set.minutes")));
        }

        private void BuildModelsPage()
        {
            _modelsTab = _pages.Count;
            BeginPage("set.tabModels");

            Section("set.secModelFetch");
            _fetchDocs = Check("set.fetchDocs");
            _fetchDocs.CheckedChanged += (s, e) => UpdateCheckNow();
            Full(_fetchDocs);
            Hint("set.fetchDocsHint");
            // 押した時点で確認を始める（OK を待たない）。チェックを入れて押すこと自体が、
            // 通信してよいという利用者の意思表示になる。結果は HUD と、次に開いたこの一覧に出る。
            _checkNow = Button("set.checkNow", (s, e) =>
            {
                if (_checkNowAction != null) _checkNowAction();
                _checkNowStatus.Text = Strings.Get("set.checkNowStarted");
            });
            _checkNowStatus = new Label { AutoSize = true, Padding = P(8, 7, 0, 0), Tag = HintTag };
            Full(Flow(_checkNow, _checkNowStatus));

            Section("set.secModelList");
            var all = _models == null ? new List<Collect.ModelEntry>() : _models();
            var builtIn = new List<Collect.ModelEntry>();
            var others = new List<Collect.ModelEntry>();
            foreach (var m in all)
                (m.Source == Collect.LimitSource.BuiltIn ? builtIn : others).Add(m);

            if (others.Count > 0) Full(ModelTable(others, true));

            // 組み込みは手を打つ必要がないので畳んでおく。並べると 14 行になり、
            // 手を打つべき行（不明・手動）が埋もれる（2026-09-25、利用者の決定）。
            if (builtIn.Count > 0)
            {
                var table = ModelTable(builtIn, others.Count == 0);
                table.Visible = false;
                var toggle = new Label
                {
                    AutoSize = true,
                    Cursor = Cursors.Hand,
                    Padding = P(0, 4, 0, 4),
                    Text = Strings.Format("set.builtInShow", builtIn.Count),
                };
                toggle.Click += (s, e) =>
                {
                    table.Visible = !table.Visible;
                    toggle.Text = Strings.Format(table.Visible ? "set.builtInHide" : "set.builtInShow", builtIn.Count);
                    LayoutPages();
                };
                Full(toggle);
                Full(table);
            }

            Hint("set.modelListHint");
        }

        /// <summary>
        /// モデルの一覧。ListView はダーク配色で見出しが白く残るので、ラベルを格子に並べる
        /// （タブ見出しを標準の TabControl で作らないのと同じ理由）。
        /// 並びは「不明（手を打つ必要がある）→ 手動 → 公式ドキュメント → 組み込み」。
        /// </summary>
        private Control ModelTable(IList<Collect.ModelEntry> entries, bool withHeader)
        {
            var table = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                Margin = P(0, 2, 0, 4),
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(220)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(140)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            if (withHeader)
                AddCells(table, true, Cell("set.colModel", true), Cell("set.colLimit", true), Cell("set.colSource", true));

            var sorted = new List<Collect.ModelEntry>(entries);
            sorted.Sort((a, b) =>
            {
                var byRank = SourceRank(a.Source).CompareTo(SourceRank(b.Source));
                return byRank != 0 ? byRank : string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
            });

            foreach (var m in sorted)
            {
                Control limit;
                if (m.Source == Collect.LimitSource.Unknown || m.Source == Collect.LimitSource.Config)
                {
                    var picker = LimitPicker(m.Limit);
                    _limitPickers[m.Id] = picker;
                    limit = Place(picker);
                }
                else
                {
                    limit = PlainCell(LimitText(m.Limit));
                }

                AddCells(table, false, PlainCell(m.Id), limit, PlainCell(SourceText(m)));
            }

            return table;
        }

        /// <summary>
        /// 「今すぐ確認」は取得がオンのときだけ押せる。
        /// 平らなボタンは押せなくしても文字の色が変わらず、ライト配色では押せるように見えたので、
        /// 地と文字を淡くして示す（見本の確認で分かった、2026-09-25）。
        /// </summary>
        private void UpdateCheckNow()
        {
            if (_checkNow == null) return;
            var on = _fetchDocs.Checked;
            StyleEnabled(_checkNow, on);
            if (!on && _checkNowStatus != null) _checkNowStatus.Text = string.Empty;
        }

        /// <summary>平らなボタンを押せる・押せないに。押せないときは地と文字を淡くする（UpdateCheckNow の説明）。</summary>
        private void StyleEnabled(Button button, bool on)
        {
            button.Enabled = on;
            button.ForeColor = on ? _theme.TextPrimary : _theme.TextSecondary;
            button.BackColor = on
                ? (_theme.IsDark ? ControlPaint.Light(_theme.Background, 0.25f) : Color.White)
                : _theme.Background;
        }

        /// <summary>「モデル」タブを前に出す（上限が分からないモデルの通知をクリックしたとき）。</summary>
        public void ShowModelsTab()
        {
            if (_modelsTab >= 0) SelectTab(_modelsTab);
        }

        private static int SourceRank(Collect.LimitSource s)
        {
            switch (s)
            {
                case Collect.LimitSource.Unknown: return 0;
                case Collect.LimitSource.Config: return 1;
                case Collect.LimitSource.Docs: return 2;
                default: return 3;
            }
        }

        private static string SourceText(Collect.ModelEntry m)
        {
            switch (m.Source)
            {
                case Collect.LimitSource.Unknown: return Strings.Get("set.srcUnknown");
                case Collect.LimitSource.Config: return Strings.Get("set.srcConfig");
                case Collect.LimitSource.Docs:
                    return Strings.Format("set.srcDocs", m.FetchedUtc.HasValue
                        ? m.FetchedUtc.Value.ToLocalTime().ToString("M/d", System.Globalization.CultureInfo.InvariantCulture)
                        : "?");
                default: return Strings.Get("set.srcBuiltIn");
            }
        }

        private static string LimitText(int? limit)
        {
            if (!limit.HasValue) return "?";
            if (limit.Value >= 1000000 && limit.Value % 1000000 == 0) return (limit.Value / 1000000) + "M";
            if (limit.Value % 1000 == 0) return (limit.Value / 1000) + "K";
            return limit.Value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        }

        private ComboBox LimitPicker(int? current)
        {
            var c = new ThemedCombo(_s) { Width = S(130) };
            c.Items.Add(Strings.Get("set.limitUnset"));
            foreach (var v in LimitChoices) c.Items.Add(LimitText(v));
            var index = 0;
            if (current.HasValue)
                for (var i = 0; i < LimitChoices.Length; i++)
                    if (LimitChoices[i] == current.Value) index = i + 1;
            c.SelectedIndex = index;
            return Framed(c);
        }

        private Label Cell(string key, bool header)
        {
            var label = PlainCell(Strings.Get(key));
            if (header) label.Tag = HintTag;
            return label;
        }

        private Label PlainCell(string text)
        {
            // 組み込みだけで 9 行あるので、ほかのタブより詰める（窓の高さはいちばん長いタブで決まる）。
            return new Label { Text = text, AutoSize = true, Padding = P(0, 3, 8, 3), Margin = new Padding(0) };
        }

        private static void AddCells(TableLayoutPanel table, bool header, params Control[] cells)
        {
            var row = table.RowCount;
            for (var i = 0; i < cells.Length; i++) table.Controls.Add(cells[i], i, row);
            table.RowCount++;
        }

        private void BuildGeneralPage()
        {
            BeginPage("set.tabGeneral");

            BuildStartup();

            Section("set.secGeneral");
            _themeCombo = Combo(Strings.Get("set.auto"), Strings.Get("set.light"), Strings.Get("set.dark"));
            // 見本はタスクバーの配色で描くので、配色を変えたら描き直す。
            _themeCombo.SelectedIndexChanged += (s, e) => { UpdateSwatches(); InvalidatePreview(); };
            Row("set.theme", _themeCombo);

            _language = Combo(Strings.Get("set.langAuto"), "日本語", "English");
            Row("set.language", _language);

            _poll = Number(1, 600);
            Row("set.poll", Flow(_poll, Text_("set.seconds")));

            BuildCompact();

            Row("set.configFile", Button("set.open", (s, e) => OpenFile()));

            BuildUpdates();
        }

        /// <summary>
        /// 自動圧縮のウィンドウ（2026-10-01、利用者と決めた形）。
        ///
        /// /autocompact で変えた人が、打ったものをそのまま写せるよう、同じ書き方（500k、1M、500000、500）を受ける。
        /// 既定の状態が「空の欄」ではなく「自動」に見えるよう、ドロップダウンで自動／指定を分ける。
        /// 入力中に正しく読めた値は下の行にすぐ出し、読めないまま欄を離れたら最後に正しかった値に戻して赤字で知らせる
        /// （「5」「50」と打つ途中で毎回赤字が出ないよう、赤字は離れたときだけ）。
        /// </summary>
        private void BuildCompact()
        {
            _compactMode = Combo(120, Strings.Get("set.compactAuto"), Strings.Get("set.compactSet"));
            _compactMode.Name = "compactMode";
            _compactMode.SelectedIndexChanged += (s, e) => OnCompactModeChanged();

            _compactBox = Framed(new TextBox { Width = S(90), BorderStyle = BorderStyle.None, Name = "compactBox" });
            _compactBox.TextChanged += (s, e) => { if (!_compactPrompting) UpdateCompactInfo(); };
            _compactBox.Enter += (s, e) =>
            {
                if (!_compactPrompting) return;
                _compactPrompting = false;
                _compactBox.Text = string.Empty;
                _compactBox.ForeColor = _theme.TextPrimary;
            };
            _compactBox.Leave += (s, e) => CommitCompact();

            Row("set.compactPoint", Flow(_compactMode, _compactBox));
            _compactInfo = Hint(null);
            _compactError = Hint(null);
            _compactError.Name = "compactError";
            _compactError.Visible = false;
            Hint("set.compactHint");
        }

        private bool CompactIsCustom { get { return _compactMode != null && _compactMode.SelectedIndex == 1; } }

        private void OnCompactModeChanged()
        {
            Place(_compactBox).Visible = CompactIsCustom;
            _compactError.Visible = false;
            if (CompactIsCustom) ShowCompactValue(_compactCustom);
            UpdateCompactInfo();
        }

        /// <summary>欄に値を出す。Auto（まだ指定が無い）なら案内の淡い文字。</summary>
        private void ShowCompactValue(long tokens)
        {
            if (tokens == Core.CompactWindow.Auto)
            {
                _compactPrompting = true;
                _compactBox.Text = Strings.Get("set.compactPrompt");
                _compactBox.ForeColor = _theme.TextSecondary;
            }
            else
            {
                _compactPrompting = false;
                _compactBox.Text = Core.CompactWindow.Format(tokens);
                _compactBox.ForeColor = _theme.TextPrimary;
            }
        }

        /// <summary>欄を離れた（または OK・適用）。読めれば形をそろえ、読めなければ戻して赤字。auto なら「自動」へ。</summary>
        private void CommitCompact()
        {
            if (_compactPrompting || !CompactIsCustom) return;
            var text = _compactBox.Text.Trim();
            if (text.Length == 0) { ShowCompactValue(_compactCustom); return; }

            long tokens;
            if (Core.CompactWindow.TryParse(text, out tokens))
            {
                _compactError.Visible = false;
                if (tokens == Core.CompactWindow.Auto) { _compactMode.SelectedIndex = 0; return; }
                _compactCustom = tokens;
                ShowCompactValue(tokens);
            }
            else
            {
                _compactError.Text = Strings.Format("set.compactInvalid", text);
                _compactError.ForeColor = _theme.Danger;
                _compactError.Visible = true;
                ShowCompactValue(_compactCustom);
            }
            UpdateCompactInfo();
        }

        /// <summary>画面のいまの値（入力中で読めるものはそれ、読めなければ最後に正しかった値）。</summary>
        private long CompactFromScreen()
        {
            if (!CompactIsCustom) return Core.CompactWindow.Auto;
            long tokens;
            if (!_compactPrompting && Core.CompactWindow.TryParse(_compactBox.Text, out tokens)) return tokens;
            return _compactCustom;
        }

        /// <summary>再通知の補足の例に使う、コンテキストの既定の注意（%）。</summary>
        private static readonly int ExampleWarn = (int)Math.Round(new AppConfig().ContextWarn * 100);

        /// <summary>いまの 1M のモデル（auto が 400K になるもの）でのウィンドウ。設定の説明と赤字の判定に使う。</summary>
        private static long WindowOn1M(long setting)
        {
            return CompactWindow.WindowFor(setting, CompactWindow.Max, "claude-opus-5-5", 0);
        }

        /// <summary>1M のモデルで自動圧縮が起きる位置を、ウィンドウに対する %（パネルと同じ基準）で。</summary>
        private static double CompactPctOn1M(long setting)
        {
            var window = WindowOn1M(setting);
            return 100.0 * CompactWindow.PointFor(window) / window;
        }

        private void UpdateCompactInfo()
        {
            if (_compactInfo == null) return;
            var setting = CompactFromScreen();
            _compactInfo.Text = Strings.Format("set.compact1M", Core.CompactWindow.Format(WindowOn1M(setting)),
                                               Core.PercentText.Format(CompactPctOn1M(setting)));
            // しきい値と通知のタブの「自動圧縮以上」の赤字も、この値で決まる。
            UpdateThresholdOrderWarning();
        }

        /// <summary>
        /// 更新の確認（2026-09-29、利用者の依頼）。通信するので既定はオフで、全般タブで切り替える。
        /// 知らせるだけで、入れ替えは利用者が手で行う。
        /// 「今すぐ確認」はモデルタブと同じく、チェックが入っているときだけ押せる
        /// （押すこと自体が通信してよいという意思表示。OK を待たずに確認する）。
        /// </summary>
        private void BuildUpdates()
        {
            Section("set.secUpdates");
            _checkUpdates = Check("set.checkUpdates");
            _checkUpdates.CheckedChanged += (s, e) => UpdateUpdates();
            Full(_checkUpdates);
            Hint("set.checkUpdatesHint");

            _updCheckNow = Button("set.checkNow", (s, e) =>
            {
                if (_checkUpdatesNow != null) _checkUpdatesNow();
                UpdateUpdates();
            });
            _updStatus = new Label { AutoSize = true, Padding = P(8, 7, 0, 0), Tag = HintTag };
            _updOpen = Button("set.updOpen", (s, e) => { if (_openRelease != null) _openRelease(); });
            _updOpen.Margin = new Padding(S(8), _updOpen.Margin.Top, _updOpen.Margin.Right, _updOpen.Margin.Bottom);
            Full(Flow(_updCheckNow, _updStatus, _updOpen));
        }

        /// <summary>確認の結果が変わったとき（TrayApp から）。開いている間に確認が終わったら表示を合わせる。</summary>
        public void RefreshUpdateStatus()
        {
            UpdateUpdates();
        }

        /// <summary>「今すぐ確認」の押せる・押せない、状態の文、ダウンロードページのボタンを合わせる。</summary>
        private void UpdateUpdates()
        {
            if (_updCheckNow == null) return;
            var on = _checkUpdates.Checked;
            var status = on && _updateStatus != null ? _updateStatus() : null;
            var state = status == null ? Collect.UpdateState.None : status.State;

            StyleEnabled(_updCheckNow, on && state != Collect.UpdateState.Checking);

            string text;
            switch (state)
            {
                case Collect.UpdateState.Checking: text = Strings.Get("set.updChecking"); break;
                case Collect.UpdateState.Failed: text = Strings.Get("set.updFailed"); break;
                case Collect.UpdateState.UpToDate:
                    text = Strings.Format("set.updUpToDate", status.Current == null ? "?" : status.Current.ToString(3));
                    break;
                case Collect.UpdateState.Available:
                    text = Strings.Format("set.updAvailable", status.Latest.ToString(3));
                    break;
                default: text = string.Empty; break;
            }
            _updStatus.Text = text;
            _updOpen.Visible = state == Collect.UpdateState.Available;
        }

        private Control BuildButtons()
        {
            // 保存できなかったのに閉じると、変更が消えたことに気づけない。
            var ok = Button("set.ok", (s, e) => { if (ApplyOrReport(false)) Close(); });
            var cancel = Button("set.cancel", (s, e) => Close());
            // 幅・文字の大きさ・不透明度は、出して見ながら決めるもの。
            // 「適用」が無いと、OK → 閉じる → 見る → 開き直す、の往復が要った（2026-09-20）。
            // Windows の慣例どおり、適用した分は「キャンセル」では戻らない。
            var apply = Button("set.apply", (s, e) => ApplyOrReport(true));
            var reset = Button("set.reset", (s, e) => ResetToDefaults());

            // WrapContents を切らないと、高さを測るときにボタンを縦に積んだ前提で計算され、
            // ボタン列の下に大きな空きができる（実画面で確認）。
            var right = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
                Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0),
            };
            // 右寄せの流し込みなので、先に足したものほど右端に来る。
            // 左から読んで OK・キャンセル・適用（Windows の並び）になるよう、適用から足す。
            right.Controls.Add(apply);
            right.Controls.Add(cancel);
            right.Controls.Add(ok);

            var left = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight, WrapContents = false,
                Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0),
            };
            left.Controls.Add(reset);

            var bar = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
                Padding = P(16, 8, 16, 12),
            };
            // 左は「既定に戻す」の幅だけ、右が残りを取って右端に寄せる。
            // 半分ずつに分けると、右の 3 つが半分に収まらない言語（英語）で右端がはみ出した。
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.Controls.Add(left, 0, 0);
            bar.Controls.Add(right, 1, 0);

            AcceptButton = ok;
            CancelButton = cancel;
            return bar;
        }

        // --- タブ ---------------------------------------------------------------

        /// <summary>
        /// タブを 1 枚足す。
        ///
        /// WinForms 標準の TabControl はダーク配色でもタブ見出しの地が白く残るので使わない。
        /// ボタン風の RadioButton を横に並べ、下の Panel を切り替える。
        /// </summary>
        private void BeginPage(string titleKey)
        {
            var index = _pages.Count;

            var tab = new RadioButton
            {
                Text = Strings.Get(titleKey),
                Appearance = Appearance.Button,
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                Padding = P(10, 4, 10, 4),
                Margin = P(0, 0, 4, 0),
                TextAlign = ContentAlignment.MiddleCenter,
            };
            tab.FlatAppearance.BorderSize = 0;
            tab.CheckedChanged += (s, e) => { if (tab.Checked) SelectTab(index); };
            _tabStrip.Controls.Add(tab);
            _tabs.Add(tab);

            // Dock = Fill にせず、_pageHost.Resize で大きさを合わせる（LayoutPages）。
            // 標準のスクロールバーを _pageHost のクリップ範囲の外へ押し出すために、
            // このパネルだけ横幅を広く取るため。
            // 上下の余白はページではなく中の表に持たせる。WinForms の AutoScroll はページの Padding を
            // スクロールの範囲に数えないので、ページに持たせるといちばん下までスクロールしても
            // 最後の行が下端に張り付いた（当時の詳細設定の「最大 [20] 件」、2026-09-27、利用者の指摘）。
            var page = new ScrollPage
            {
                Padding = P(16, 0, 16, 0),
                Visible = false,
            };

            _grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                Padding = P(0, 4, 0, 12),
            };
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(LabelColumn)));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Hold(_grid);

            // 自前の細いスクロールバー。Windows 標準のものは配色に追従せず古く見える
            // （利用者の指摘、2026-09-20）。タブ見出しを標準の TabControl で作らないのと同じ理由。
            var bar = new ThinScrollBar(_s) { Visible = false };
            bar.Attach(page);

            page.Controls.Add(_grid);
            _pageHost.Controls.Add(page);
            _pageHost.Controls.Add(bar);
            bar.BringToFront();

            _pages.Add(page);
            _bars.Add(bar);
            _grids.Add(_grid);
        }

        /// <summary>
        /// ページと自前のスクロールバーの位置・大きさを合わせる。
        ///
        /// ページは _pageHost より標準スクロールバーの幅だけ横に広くする。こうすると
        /// 標準のスクロールバーは _pageHost のクリップ範囲の外に出て見えなくなり、
        /// ホイール・キー操作・Tab での自動スクロールだけが残る。
        ///
        /// 広げるのはスクロールが要るタブだけ。いつも広げると、スクロールの要らないタブで
        /// 中身がその幅ぶん広がって右端が切れる。スクロールの要否で場合分けすると、
        /// どちらでも中身の幅は _pageHost の幅ちょうどで揃う。
        /// </summary>
        private void LayoutPages()
        {
            if (_pageHost == null || _pages.Count == 0) return;

            var host = _pageHost.ClientSize;
            if (host.Width <= 0 || host.Height <= 0) return;

            var slot = SystemInformation.VerticalScrollBarWidth;

            for (var i = 0; i < _pages.Count; i++)
            {
                var page = _pages[i];
                var inner = Math.Max(1, host.Width - page.Padding.Horizontal);
                var wanted = _grids[i].GetPreferredSize(new Size(inner, 0)).Height
                             + page.Padding.Vertical;

                var scrolls = wanted > host.Height;
                page.Bounds = new Rectangle(0, 0, host.Width + (scrolls ? slot : 0), host.Height);

                var bar = _bars[i];
                bar.Bounds = new Rectangle(host.Width - bar.Width - S(2), S(2),
                                           bar.Width, Math.Max(1, host.Height - S(4)));
                bar.BringToFront();
                bar.Sync();
            }
        }

        private void SelectTab(int index)
        {
            for (var i = 0; i < _pages.Count; i++)
            {
                _pages[i].Visible = i == index;
                // バーはページの兄弟なので、選ばれているタブのものだけ出す。
                _bars[i].Active = i == index;
                _tabs[i].ForeColor = i == index ? _theme.TextPrimary : _theme.TextSecondary;
            }
            if (!_tabs[index].Checked) _tabs[index].Checked = true;
        }

        // --- 組み立ての小道具 ---------------------------------------------------

        private Label Section(string key)
        {
            var label = new Label
            {
                Text = Strings.Get(key),
                AutoSize = true,
                Font = new Font(Font, FontStyle.Bold),
                // 節の間隔は詰めめにする。HUD タブ（2 枚に分ける前）が 150% 表示の画面の高さに収まらなかったため。
                Padding = P(0, _grid.RowCount == 0 ? 6 : 10, 0, 2),
            };
            AddFull(label);
            return label;
        }

        /// <summary>ラベル付きの行。ラベルを返す（淡色にするときに使う）。</summary>
        private Label Row(string labelKey, Control control)
        {
            var row = _grid.RowCount;
            var label = new Label
            {
                Text = Strings.Get(labelKey),
                AutoSize = true,
                // 列の幅は組み立ての最後に FitLabelColumn が決め直す。ここでは仮の幅で止めておく。
                MaximumSize = new Size(Math.Max(S(40), (int)_grid.ColumnStyles[0].Width - S(8)), 0),
                Padding = P(0, 7, 8, 0),
            };
            _grid.Controls.Add(label, 0, row);
            _grid.Controls.Add(Place(control), 1, row);
            _grid.RowCount++;
            _rowLabels.Add(label);
            return label;
        }

        /// <summary>
        /// 項目名の列の幅を、いちばん長い項目名が 1 行に収まる幅にそろえる（全タブで同じ位置）。
        ///
        /// ★ 決め打ちの幅（LabelColumn）だと、英語や大きい文字サイズで項目名が 2〜3 行に折り返した
        ///   （「Session name width」「When auto-compaction happens」など、2026-09-27、利用者の指摘）。
        ///   決め打ちの幅は下限として残す。日本語の今の項目名はすべて収まるので、日本語では列の位置が変わらない。
        /// </summary>
        private void FitLabelColumn()
        {
            var column = S(LabelColumn);
            foreach (var label in _rowLabels)
            {
                var text = TextRenderer.MeasureText(label.Text, Font, new Size(int.MaxValue, 0), TextFormatFlags.NoPrefix).Width;
                // Row の MaximumSize（列の幅 − S(8)）の分を足し戻す。
                // ちょうどの幅だと丸めの差で折り返しうるので、少しだけ余らせる。
                column = Math.Max(column, text + label.Padding.Horizontal + S(8) + S(4));
            }

            foreach (var grid in _grids) grid.ColumnStyles[0].Width = column;
            foreach (var label in _rowLabels)
                label.MaximumSize = new Size(Math.Max(S(40), column - S(8)), 0);
        }

        /// <summary>ラベルの列を使わず、行いっぱいに置く。</summary>
        private void Full(Control control)
        {
            AddFull(control);
        }

        private void AddFull(Control control)
        {
            var placed = Place(control);
            _grid.Controls.Add(placed, 0, _grid.RowCount);
            _grid.SetColumnSpan(placed, 2);
            _grid.RowCount++;
        }

        private Label Hint(string key)
        {
            var label = new Label
            {
                Text = key == null ? string.Empty : Strings.Get(key),
                AutoSize = true,
                // 仮の幅。窓の幅が決まったら FitToContent が広げ直す。
                MaximumSize = new Size(S(540), 0),
                Padding = P(0, 0, 0, 4),
                Tag = HintTag,
            };
            AddFull(label);
            _hints.Add(label);
            return label;
        }

        private ComboBox Combo(params string[] items)
        {
            return Combo(300, items);
        }

        /// <summary>
        /// ドロップダウン。幅は minWidth を下限に、いちばん長い項目が収まるまで広げる。
        ///
        /// ★ 固定の幅だと、文字が大きい画面（テキストのサイズ 150%）で
        ///   「自動（Windows の設定に合わせる）」「Extra small」などが途中で切れた（2026-09-27、利用者の指摘）。
        /// </summary>
        private ComboBox Combo(int minWidth, params string[] items)
        {
            var c = new ThemedCombo(_s);
            var widest = 0;
            foreach (var item in items)
            {
                c.Items.Add(item);
                widest = Math.Max(widest, TextRenderer.MeasureText(item, Font, Size.Empty, TextFormatFlags.NoPrefix).Width);
            }
            // 閉じた欄は左に 7、右に山形の 22 を取る（ThemedCombo.Decorate）。少し余らせる。
            c.Width = Math.Max(S(minWidth), widest + S(7 + 22 + 6));
            return c;
        }

        /// <summary>
        /// 入力欄を角丸の枠に入れる。枠は画面に置くときだけ使い、
        /// 値の出し入れは今までどおり部品に対して行う。
        /// </summary>
        private T Framed<T>(T inner) where T : Control
        {
            _frames[inner] = new FieldFrame(inner, _s);
            return inner;
        }

        /// <summary>画面に置く実体。枠を持つ部品なら枠を返す。</summary>
        private Control Place(Control control)
        {
            FieldFrame frame;
            if (control != null && _frames.TryGetValue(control, out frame)) return frame;
            return control;
        }

        private CheckBox Check(string key)
        {
            return new CheckBox { Text = Strings.Get(key), AutoSize = true, Padding = P(0, 1, 0, 1) };
        }

        private RadioButton Radio(string key)
        {
            return new RadioButton { Text = Strings.Get(key), AutoSize = true, Margin = P(0, 2, 0, 2) };
        }

        /// <summary>縦に積む入れ物。ラジオボタンの組を作るのに使う。</summary>
        private static Control Stack(params Control[] controls)
        {
            var p = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                AutoSize = true,
                WrapContents = false,
                Margin = new Padding(0),
            };
            foreach (var c in controls) p.Controls.Add(c);
            return p;
        }

        /// <summary>
        /// 文字を持たないチェックボックスを、横に並べたラベルの文字と同じ高さに揃える外側の余白。
        /// ラベルは上に 6 の余白を持つので、それより少し下げないと四角が文字より上に浮く（実画面で確認）。
        /// </summary>
        private Padding BareCheckMargin { get { return P(0, 11, 0, 0); } }

        /// <summary>
        /// 普通のチェックボックス（Check）の間に置く、文字を持たないチェックボックスの余白。
        /// Check は WinForms の既定の外側の余白（左 3px、倍率を掛けない）を持つので、左だけそれに合わせる。
        /// BareCheckMargin のままだと 3px 左にずれた（「x 時間以上使用していない…」、2026-09-27、利用者の指摘）。
        /// トレイアイコンのタブの色見本付きのものは、上下のラジオボタン（左 0）に揃えているので BareCheckMargin のまま。
        /// </summary>
        private Padding InlineCheckMargin
        {
            get
            {
                var m = BareCheckMargin;
                m.Left = 3;   // Control.DefaultMargin の左
                return m;
            }
        }

        /// <summary>
        /// 識別色の見本付きのチェックボックス。トレイで目印とバーに付く色と同じ色を並べ、
        /// どの色がどの値かを設定画面で覚えられるようにする。
        /// </summary>
        private CheckBox IdentityCheck(string key, string value)
        {
            // 四角と文字の置き方は、しきい値と通知のタブの通知の行（LevelCheck）と同じ（2026-10-01 にそろえた）。
            var box = new CheckBox { AutoSize = true, Margin = BareCheckMargin };
            var swatch = Swatch();
            var text = Unit(Strings.Get(key));

            Toggles(swatch, box);
            Toggles(text, box);
            _swatches[value] = swatch;

            box.CheckedChanged += (s, e) => InvalidatePreview();
            Full(Flow(box, swatch, text));
            return box;
        }

        // 数値欄は 4 桁（8760 時間）まで入れば足りる。70 だと「注意／危険」の行が右端からはみ出した。
        private ThemedNumeric Number(int min, int max)
        {
            return Framed(new ThemedNumeric(_s) { Minimum = min, Maximum = max, Width = S(60) });
        }

        private ThemedNumeric Percent()
        {
            return Framed(new ThemedNumeric(_s) { Minimum = 0, Maximum = 100, Width = S(56) });
        }

        /// <summary>数値の前後に置く短い文字。空文字なら何も置かない（語順が日英で違うため）。</summary>
        private Label Unit(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            return new Label { Text = text, AutoSize = true, Padding = P(4, 6, 4, 0) };
        }

        private Label Text_(string key)
        {
            return Unit(Strings.Get(key));
        }

        /// <summary>チェックボックスの横の文字を押しても切り替わるようにする。</summary>
        private static Label Toggles(Label label, CheckBox box)
        {
            if (label != null) label.Click += (s, e) => { if (box.Enabled) box.Checked = !box.Checked; };
            return label;
        }

        private Control Indent()
        {
            return new Label { AutoSize = false, Width = S(18), Height = 1, Margin = new Padding(0) };
        }

        /// <summary>
        /// 注意と危険の欄。名前の前に、パネルで実際に変わる色の四角を置く（2026-10-01、利用者の依頼）。
        /// 色を文字（黄・赤）で書かないのは、配色で変わるため（ライトは黄土色、コントラストテーマは Windows の色）。
        /// </summary>
        private Control WarnDanger(ThemedNumeric warn, ThemedNumeric danger)
        {
            return Flow(LevelSwatch(Level.Warn), Unit(Strings.Get("set.warn")), warn, Unit("%"),
                        LevelSwatch(Level.Danger), Unit(Strings.Get("set.danger")), danger, Unit("%"));
        }

        private Control Flow(params Control[] controls)
        {
            var p = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0),
            };
            foreach (var c in controls)
                if (c != null) p.Controls.Add(Place(c));
            return p;
        }

        /// <summary>チェックボックスなどを横に並べる。間をあけて、1 つずつの区切りが分かるようにする。</summary>
        private Control Side(params Control[] controls)
        {
            for (var i = 0; i < controls.Length - 1; i++)
            {
                var m = controls[i].Margin;
                controls[i].Margin = new Padding(m.Left, m.Top, S(24), m.Bottom);
            }
            return Flow(controls);
        }

        private Button Button(string key, EventHandler onClick)
        {
            var b = new Button { Text = Strings.Get(key), AutoSize = true, Padding = P(10, 3, 10, 3) };
            b.Click += onClick;
            return b;
        }

        // --- 値の出し入れ -------------------------------------------------------

        /// <summary>設定を画面に入れる。「既定に戻す」では新しい AppConfig を渡す。</summary>
        private void Load_(AppConfig c)
        {
            // 「最後の 1 つは外させない」処理が途中で働かないよう、セッションを先に入れる。
            _hudSessions.Checked = c.HudShowSessions || !c.HudShowRateLimits;
            _hudRate.Checked = c.HudShowRateLimits;

            _hideIdle.Checked = c.HideIdleSessions;
            _idleHours.Value = Clamp(c.IdleHours, 1, 8760);
            _idleHours.Enabled = c.HideIdleSessions;
            _hideStopped.Checked = c.HideStoppedSessions;
            _external.Checked = c.ExternalSessionsEnabled;
            _externalMax.Value = Clamp(c.ExternalSessionsMax, 1, 99);
            _externalMax.Enabled = c.ExternalSessionsEnabled;

            _showBar.Checked = c.HudShowBar;
            _showTokens.Checked = c.HudShowTokens;
            _showModel.Checked = c.HudShowModel || c.HudShowEffort;
            _rowLayout.SelectedIndex = IndexOf(c.HudRowLayout, AppConfig.RowLayouts);
            UpdateRowLayoutEnabled();
            _highlightWaiting.Checked = c.HudHighlightWaiting;
            _showSubagents.Checked = c.HudShowSubagents;
            _showResets.SelectedIndex = IndexOf(ResetDisplay.Normalize(c.ShowResets), ResetDisplay.Modes);

            _textSize.SelectedIndex = TextSizeIndex(c.HudTextSize);
            // 下限は強調のオンオフで変わる（UpdateNameWidthMinimum）。下限より小さい値を入れると例外になるので合わせる。
            UpdateNameWidthMinimum();
            _nameWidth.Value = Clamp(c.HudNameWidth, (int)_nameWidth.Minimum, HudLayout.MaxNameWidth);
            _showResets.Enabled = c.HudShowRateLimits;
            _opacity.Value = Clamp((int)Math.Round(c.Opacity * 100), 20, 100);
            _opacityValue.Text = _opacity.Value + "%";
            _clickThrough.Checked = c.ClickThrough;

            SetHotkey(c.Hotkey);
            SetClickThroughKey(c.ClickThroughHotkey);
            // 表示状態は設定ファイルに無いので、押した値が無ければいまの状態を出す。
            _showHud.Checked = _hudWanted ?? (_hudVisible == null || _hudVisible());
            _showAtStartup.Checked = c.HudShowAtStartup;
            // 自動起動は設定ファイルに無いので、押した値が無ければショートカットの実際の状態を出す。
            _autoStart.Checked = _autoStartWanted ?? AutoStart.IsEnabled;
            _hideFullscreen.Checked = c.HideWhenFullscreen;
            _hideFromCapture.Checked = c.HideFromCapture;

            if (c.TrayMultiMode) _modeMulti.Checked = true;
            else _modeSingle.Checked = true;
            if (string.Equals(c.TrayLabel, TrayIconRenderer.GlyphsStyle, StringComparison.OrdinalIgnoreCase))
                _labelGlyphs.Checked = true;
            else if (string.Equals(c.TrayLabel, TrayIconRenderer.PercentStyle, StringComparison.OrdinalIgnoreCase))
                _labelPercent.Checked = true;
            else
                _labelLetters.Checked = true;
            _showContext.Checked = HasValue(c, "context");
            _showFiveHour.Checked = HasValue(c, "fiveHour");
            _showWeekly.Checked = HasValue(c, "weekly");
            UpdateTrayEnabled();

            _ctxWarn.Value = Clamp((int)Math.Round(c.ContextWarn * 100), 0, 100);
            _ctxDanger.Value = Clamp((int)Math.Round(c.ContextDanger * 100), 0, 100);
            _fhWarn.Value = Clamp(c.FiveHourWarn, 0, 100);
            _fhDanger.Value = Clamp(c.FiveHourDanger, 0, 100);
            _wkWarn.Value = Clamp(c.WeeklyWarn, 0, 100);
            _wkDanger.Value = Clamp(c.WeeklyDanger, 0, 100);
            UpdateThresholdOrderWarning();
            _levelMarks.Checked = c.LevelMarks;

            _notifyCtxWarn.Checked = c.NotifyContext.Warn;
            _notifyCtxDanger.Checked = c.NotifyContext.Danger;
            _notifyFhWarn.Checked = c.NotifyFiveHour.Warn;
            _notifyFhDanger.Checked = c.NotifyFiveHour.Danger;
            _notifyWkWarn.Checked = c.NotifyWeekly.Warn;
            _notifyWkDanger.Checked = c.NotifyWeekly.Danger;
            _hysteresis.Value = Clamp(c.NotifyHysteresisPts, 0, 50);
            _minRepeat.Value = Clamp(c.NotifyMinRepeatMinutes, 0, 1440);

            _themeCombo.SelectedIndex = IndexOf(c.Theme, "auto", "light", "dark");
            _language.SelectedIndex = IndexOf(c.Language, "auto", "ja", "en");
            _poll.Value = Clamp(c.PollSeconds, 1, 600);
            _compactCustom = c.AutoCompactWindow;
            _compactMode.SelectedIndex = c.AutoCompactWindow == Core.CompactWindow.Auto ? 0 : 1;
            OnCompactModeChanged();

            _fetchDocs.Checked = c.FetchModelLimits;
            UpdateCheckNow();

            _checkUpdates.Checked = c.CheckUpdates;
            UpdateUpdates();
        }

        /// <summary>
        /// 画面の値を載せた設定を組む。保存はしない。
        ///
        /// 呼ばれた時点の最新の設定を複製し、この画面が受け持つ値だけを載せる。
        /// 実行中の設定は書き換えないので、保存に失敗しても半端に反映されない。
        /// パネルの位置など、この画面が受け持たない値は最新のものがそのまま残る。
        /// </summary>
        private AppConfig FromScreen()
        {
            var c = _current().Clone();

            c.HudShowRateLimits = _hudRate.Checked;
            c.HudShowSessions = _hudSessions.Checked;
            c.HideIdleSessions = _hideIdle.Checked;
            c.IdleHours = (int)_idleHours.Value;
            c.HideStoppedSessions = _hideStopped.Checked;
            c.ExternalSessionsEnabled = _external.Checked;
            c.ExternalSessionsMax = (int)_externalMax.Value;

            c.HudShowBar = _showBar.Checked;
            c.HudShowTokens = _showTokens.Checked;
            c.HudHighlightWaiting = _highlightWaiting.Checked;
            c.HudShowSubagents = _showSubagents.Checked;
            // オンのままなら設定ファイルの組み合わせ（片方だけ、など）を崩さない。
            // オフからオンにしたときだけ両方を出す。
            if (!_showModel.Checked) c.HudShowModel = c.HudShowEffort = false;
            else if (!c.HudShowModel && !c.HudShowEffort) c.HudShowModel = c.HudShowEffort = true;
            c.HudRowLayout = Pick(_rowLayout.SelectedIndex, AppConfig.RowLayouts);
            c.ShowResets = Pick(_showResets.SelectedIndex, ResetDisplay.Modes);

            c.HudTextSize = Pick(_textSize.SelectedIndex, AppConfig.TextSizes);
            c.HudNameWidth = (int)_nameWidth.Value;
            c.Opacity = _opacity.Value / 100.0;
            c.ClickThrough = _clickThrough.Checked;

            // どちらのキーも「なし」（空）はそのまま保存する。読めない文字列（手で書いた設定ファイル由来）は元の値を残す。
            // 同じキー・ほかのアプリが使っているキーでも保存し、赤字と通知で知らせる。
            uint mods, vk;
            if (_hotkeyValue.Length == 0 || HotkeyParser.TryParse(_hotkeyValue, out mods, out vk))
                c.Hotkey = _hotkeyValue;
            c.ClickThroughHotkey = _clickThroughKeyValue;
            c.HudShowAtStartup = _showAtStartup.Checked;
            c.HideWhenFullscreen = _hideFullscreen.Checked;
            c.HideFromCapture = _hideFromCapture.Checked;

            c.TrayMode = _modeMulti.Checked ? "multi" : "single";
            c.TrayLabel = SelectedLabelStyle();
            c.TrayValues = BuildTrayValues();

            c.ContextWarn = (double)_ctxWarn.Value / 100.0;
            c.ContextDanger = (double)_ctxDanger.Value / 100.0;
            c.FiveHourWarn = (int)_fhWarn.Value;
            c.FiveHourDanger = (int)_fhDanger.Value;
            c.WeeklyWarn = (int)_wkWarn.Value;
            c.WeeklyDanger = (int)_wkDanger.Value;
            c.LevelMarks = _levelMarks.Checked;

            c.NotifyContext = new NotifyLevels(_notifyCtxWarn.Checked, _notifyCtxDanger.Checked);
            c.NotifyFiveHour = new NotifyLevels(_notifyFhWarn.Checked, _notifyFhDanger.Checked);
            c.NotifyWeekly = new NotifyLevels(_notifyWkWarn.Checked, _notifyWkDanger.Checked);
            c.NotifyHysteresisPts = (int)_hysteresis.Value;
            c.NotifyMinRepeatMinutes = (int)_minRepeat.Value;

            c.Theme = Pick(_themeCombo.SelectedIndex, "auto", "light", "dark");
            c.Language = Pick(_language.SelectedIndex, "auto", "ja", "en");
            c.PollSeconds = (int)_poll.Value;
            c.AutoCompactWindow = CompactFromScreen();
            c.CheckUpdates = _checkUpdates.Checked;

            c.FetchModelLimits = _fetchDocs.Checked;
            // 「選んでください」に戻した行は設定から外す（組み込み・取得済みの値に戻る）。
            foreach (var kv in _limitPickers)
            {
                var index = kv.Value.SelectedIndex;
                if (index >= 1 && index <= LimitChoices.Length) c.ModelLimits[kv.Key] = LimitChoices[index - 1];
                else c.ModelLimits.Remove(kv.Key);
            }

            return c;
        }

        /// <summary>
        /// 画面の値を保存し、この画面自身にも反映する。書けなかったら false。
        ///
        /// 保存するだけなら反映は設定ファイルの監視に任せられるが、
        /// 「適用」で閉じずに続けるときは、この画面だけが古い言語・配色のまま残る。
        /// そこで保存できたときだけ、ここで配色を読み直し、言語が変わっていれば組み直す（2026-09-20）。
        /// </summary>
        /// <param name="refreshUi">
        /// この画面を作り直す・塗り直す。OK はこの直後に閉じるので false
        /// （閉じる直前に組み直すと、一瞬ちらつくだけで意味がない）。
        /// </param>
        private bool Apply(bool refreshUi)
        {
            var next = FromScreen();
            if (!next.Save()) return false;

            // HUD の表示もその場の状態なので別に反映する。押していなければ触らない。
            if (_hudWanted.HasValue)
            {
                var wanted = _hudWanted.Value;
                _hudWanted = null;
                if (_setHudVisible != null && (_hudVisible == null || _hudVisible() != wanted)) _setHudVisible(wanted);
            }

            // 自動起動はショートカットなので設定ファイルとは別に反映する。押していなければ触らない。
            if (_autoStartWanted.HasValue)
            {
                if (_autoStartWanted.Value != AutoStart.IsEnabled) AutoStart.SetEnabled(_autoStartWanted.Value);
                _autoStartWanted = null;
                _autoStart.Checked = AutoStart.IsEnabled;
            }

            var languageChanged = refreshUi && !string.Equals(_config.Language, next.Language,
                                                              StringComparison.OrdinalIgnoreCase);
            var themeChanged = refreshUi && !string.Equals(_config.Theme, next.Theme,
                                                           StringComparison.OrdinalIgnoreCase);

            // 以後の「変わったか」の比較と、表示だけの値（圧縮点）は、いま保存したものを基準にする。
            _config = next;

            if (languageChanged)
            {
                // Strings は全体で 1 つ。常駐側も次の再読込で同じ値にする。
                Strings.Apply(next.Language);
                Rebuild();
            }
            else if (themeChanged)
            {
                ReloadTheme();
            }

            return true;
        }

        /// <summary>
        /// 保存し、書けなかったらその場で知らせる。OK と「適用」で同じ扱いにする。
        /// 保存できなかったのに閉じると、変更が消えたことに気づけない。
        /// </summary>
        private bool ApplyOrReport(bool refreshUi)
        {
            if (Apply(refreshUi)) return true;

            MessageBox.Show(this, Strings.Format("set.saveFailed", AppConfig.FilePath), Text,
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        /// <summary>
        /// 言語や文字の大きさが変わったときに画面を組み直す。
        ///
        /// 文言は部品を作るときに埋め込まれるので、1 つずつ入れ替えるより作り直す方が
        /// 取りこぼしが無い（ドロップダウンの項目や、数値の前後に置く短い文字まで含むため）。
        /// 大きさも部品を作るときに掛けているので同じ。
        /// </summary>
        /// <param name="values">
        /// 組み直した画面に入れる値。言語の切り替えは保存の直後なので保存済みの設定（null）。
        /// 文字の大きさの変更はいつでも起きるので、保存していない入力を消さないよう画面の値を渡す。
        /// </param>
        private void Rebuild(AppConfig values = null)
        {
            var tab = SelectedTab();

            SuspendLayout();
            try
            {
                Controls.Remove(_root);
                _root.Dispose();

                _tabs.Clear();
                _pages.Clear();
                _bars.Clear();
                _grids.Clear();
                _rowLabels.Clear();
                _hints.Clear();
                _frames.Clear();
                _swatches.Clear();
                _levelSwatches.Clear();
                _limitPickers.Clear();

                Text = Strings.Get("set.title") + " — " + AppVersion.Display;
                Build();
                Load_(values ?? _config);
                // 言語と配色を一度に変えた場合もあるので、配色と窓枠はここで付け直す。
                ReloadTheme();
                SelectTab(tab);
            }
            finally
            {
                ResumeLayout(true);
            }

            FitToContent(false);
        }

        /// <summary>いま選ばれているタブ。組み直したあとも同じタブを開いたままにする。</summary>
        private int SelectedTab()
        {
            for (var i = 0; i < _tabs.Count; i++)
                if (_tabs[i].Checked) return i;
            return 0;
        }

        /// <summary>
        /// トレイのメニューやキーでクリック透過を切り替えたときに呼ばれる。
        /// 画面のチェックを合わせておかないと、OK で切り替える前の値に戻してしまう。
        /// </summary>
        public void SyncClickThrough(bool on)
        {
            if (_clickThrough != null) _clickThrough.Checked = on;
        }

        /// <summary>
        /// キー・トレイで HUD を出し入れしたとき（「適用」で出し入れしたときも）に呼ばれる。
        /// 押しかけの値は捨てて、いまの状態に合わせる（あとから操作した方を優先する。クリック透過と同じ）。
        /// </summary>
        public void SyncHudVisible(bool visible)
        {
            _hudWanted = null;
            if (_showHud != null) _showHud.Checked = visible;
        }

        private string SelectedLabelStyle()
        {
            if (_labelGlyphs.Checked) return TrayIconRenderer.GlyphsStyle;
            if (_labelPercent.Checked) return TrayIconRenderer.PercentStyle;
            return TrayIconRenderer.LettersStyle;
        }

        /// <summary>
        /// 表示する値の並び。両モードとも、チェックされた値を正式な並び順で。
        /// 全部外されたらアイコンに何も描かれなくなるので、最低 1 つは残す。
        /// </summary>
        private List<string> BuildTrayValues()
        {
            var picked = new List<string>();
            if (_showContext.Checked) picked.Add("context");
            if (_showFiveHour.Checked) picked.Add("fiveHour");
            if (_showWeekly.Checked) picked.Add("weekly");

            if (picked.Count == 0) picked.Add("context");
            return picked;
        }

        private static bool HasValue(AppConfig c, string value)
        {
            if (c.TrayValues == null) return true;
            foreach (var v in c.TrayValues)
                if (string.Equals(v, value, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static int TextSizeIndex(string value)
        {
            for (var i = 0; i < AppConfig.TextSizes.Length; i++)
                if (string.Equals(AppConfig.TextSizes[i], value, StringComparison.OrdinalIgnoreCase)) return i;
            return Array.IndexOf(AppConfig.TextSizes, "normal");   // 知らない値なら「標準」
        }

        /// <summary>
        /// 目印は値ごとに分けるときだけ意味を持つので、1 個にまとめるときは淡色にする。
        /// 隠さず淡くするのは、何が選べるのかを見せておくため。
        ///
        /// Enabled は切らない。暗い配色で無効にしたラジオボタンは、Windows が文字を
        /// 暗い灰色で描くのでほとんど読めなかった（実画面で確認）。押せても害はなく、
        /// 選んだ目印は値ごとに分けたときに使われる。
        /// </summary>
        private void UpdateTrayEnabled()
        {
            if (_modeMulti == null || _labelLetters == null) return;

            var dim = !_modeMulti.Checked;
            Dim(_labelHeading, dim);
            Dim(_labelLetters, dim);
            Dim(_labelGlyphs, dim);
            Dim(_labelPercent, dim);

            InvalidatePreview();
        }

        private void Dim(Control control, bool dim)
        {
            if (control != null) control.ForeColor = dim ? _theme.TextSecondary : _theme.TextPrimary;
        }

        /// <summary>
        /// 「注意」が「危険」より大きい組があれば赤字で知らせる。
        /// Levels.ForPct は危険から先に判定するので、その状態では注意が一度も起きない。
        /// コンテキストの値が自動圧縮の点以上のときも赤字で知らせる（その色になる前に圧縮される）。
        /// Paint_ がラベルの色を塗り直すので、配色を適用した後にも呼ぶ。
        /// </summary>
        private void UpdateThresholdOrderWarning()
        {
            if (_thresholdOrderWarning == null || _ctxWarn == null) return;

            var inverted = _ctxWarn.Value > _ctxDanger.Value
                        || _fhWarn.Value > _fhDanger.Value
                        || _wkWarn.Value > _wkDanger.Value;

            _thresholdOrderWarning.Visible = inverted;
            if (inverted) _thresholdOrderWarning.ForeColor = _theme.Danger;

            // 自動圧縮の位置は全般タブの欄（保存前の値）から。割合がいちばん小さくなる 1M のモデルで比べる
            // （200K のモデルは上限で圧縮するので、99% でも色は変わる）。
            if (_ctxOverCompactWarning == null) return;
            var compactPct = CompactPctOn1M(CompactFromScreen());
            var over = (double)_ctxWarn.Value >= compactPct || (double)_ctxDanger.Value >= compactPct;
            _ctxOverCompactWarning.Visible = over;
            if (over)
            {
                _ctxOverCompactWarning.Text = Strings.Format("set.ctxOverCompact", PercentText.Format(compactPct));
                _ctxOverCompactWarning.ForeColor = _theme.Danger;
            }
        }

        /// <summary>
        /// 画面の値だけを既定に戻す。OK を押すまで保存しない。
        /// HUD の位置はこの画面では戻さない（設定を戻したら HUD が飛んでいく、という驚きを避ける）。
        /// </summary>
        private void ResetToDefaults()
        {
            Load_(new AppConfig());
        }

        private void OpenFile()
        {
            try
            {
                if (!System.IO.File.Exists(AppConfig.FilePath)) _config.Save();
                Process.Start(new ProcessStartInfo(AppConfig.FilePath) { UseShellExecute = true });
            }
            catch { }
        }

        /// <summary>
        /// キーの欄（押したキーを受け取るだけの、書き込めない欄）。枠は FieldFrame が描く。
        ///
        /// ★ 押し方は説明文に書かず、欄をクリックしたときに欄の中へ淡く出す（「Ctrl/Alt/Shift + キー」）。
        ///   キーを押せばそのキーに変わり、何も押さずに離れれば元の値に戻る。
        ///   以前は節の先頭に 3 文の説明を置いていたが、冗長で読みにくかった（2026-09-27、利用者の指摘）。
        ///   Delete で「なし」は書かない（直感どおり）。「押しても欄が変わらないキーはほかのアプリが使っている」は README に書いた。
        /// </summary>
        /// <param name="current">いまの値（欄を離れたときに出し直す）。</param>
        /// <summary>
        /// 名前の幅の下限。待っている行の強調がオンなら強調の文字が入る幅、サブエージェントの札がオンなら札が入る幅
        /// （どちらもパネルで測った値）まで上げる。
        /// 入っている値が下限より小さければ、NumericUpDown が下限まで上げる（画面に見えるので黙って変わることはない）。
        /// 強調をオフに戻しても、上げた値はそのまま（利用者が自分で戻せる）。
        /// 2026-10-03、名前の幅を狭くすると強調の文字が「App…」と切れる、という利用者の指摘で、下限を設ける形を利用者が選んだ。
        /// </summary>
        private void UpdateNameWidthMinimum()
        {
            if (_nameWidth == null || _highlightWaiting == null || _showSubagents == null) return;
            var min = HudLayout.MinNameWidth;
            if (_highlightWaiting.Checked) min = Math.Max(min, MeasuredMinimum(_badgeMinNameWidth));
            if (_showSubagents.Checked) min = Math.Max(min, MeasuredMinimum(_subagentMinNameWidth));
            _nameWidth.Minimum = min;
        }

        /// <summary>パネルで測った名前の幅の下限。測れなければ通常の下限。</summary>
        private static int MeasuredMinimum(Func<int> measure)
        {
            if (measure == null) return HudLayout.MinNameWidth;
            try { return Math.Max(HudLayout.MinNameWidth, Math.Min(HudLayout.MaxNameWidth, measure())); }
            catch { return HudLayout.MinNameWidth; }
        }

        private TextBox KeyBox(Func<string> current)
        {
            var prompt = Strings.Get("set.keyPrompt");
            var box = new TextBox
            {
                // 案内の文字が収まる幅にする（言語・文字の大きさで変わる）。
                Width = Math.Max(S(160), TextRenderer.MeasureText(prompt, Font).Width + S(12)),
                ReadOnly = true,
                Cursor = Cursors.Hand,
                BorderStyle = BorderStyle.None,
            };
            box.Enter += (s, e) =>
            {
                box.Text = prompt;
                box.ForeColor = _theme.TextSecondary;
                box.Select(0, 0);
            };
            box.Leave += (s, e) => ShowKey(box, current());
            return Framed(box);
        }

        /// <summary>
        /// 押したキーを "Ctrl+Alt+C" の形にする。修飾キーだけ・修飾キー無しなら null（他アプリと衝突しやすいので受けない）。
        /// 欄に文字が入らないよう、押したキーはここで止める。
        /// </summary>
        private static string ComboFrom(KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            var key = e.KeyCode;
            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin)
                return null;

            var parts = new List<string>();
            if (e.Control) parts.Add("Ctrl");
            if (e.Alt) parts.Add("Alt");
            if (e.Shift) parts.Add("Shift");
            if (parts.Count == 0) return null;

            parts.Add(key.ToString());
            return string.Join("+", parts.ToArray());
        }

        /// <summary>
        /// キーの欄でキーが押された。どちらの欄も同じ扱い（修飾キー無しの Delete・BackSpace で「なし」、
        /// Ctrl/Alt/Shift と一緒に押したキーはそのキー）。欄によって操作を変えない。
        /// </summary>
        private static void OnKeyBoxKeyDown(KeyEventArgs e, Action<string> set)
        {
            if (e.Modifiers == Keys.None && (e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back))
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                set(string.Empty);
                return;
            }

            var combo = ComboFrom(e);
            if (combo != null) set(combo);
        }

        private void SetHotkey(string combo)
        {
            _hotkeyValue = ShowKey(_hotkey, combo);
            UpdateHotkeyWarning();
        }

        private void SetClickThroughKey(string combo)
        {
            _clickThroughKeyValue = ShowKey(_clickThroughKey, combo);
            UpdateHotkeyWarning();
        }

        /// <summary>欄に出す（空なら「なし」）。押し方の案内（淡い文字）はここで消える。値そのものを返す。</summary>
        private string ShowKey(TextBox box, string combo)
        {
            var value = string.IsNullOrWhiteSpace(combo) ? string.Empty : combo.Trim();
            box.Text = value.Length == 0 ? Strings.Get("set.keyNone") : value;
            box.ForeColor = _theme.TextPrimary;
            return value;
        }

        /// <summary>
        /// 選んだキーがほかのアプリに取られていないかを確かめ、駄目なら赤字で知らせる。
        ///
        /// 主に効くのは画面を開いたとき（いま設定されているキーが、後から起動したアプリに
        /// 取られていた場合など）。ほかのアプリが先に取っているキーは、押してもこの欄に届かないので、
        /// キーを押した時点での確認はまず働かない（RegisterHotKey で予約されたキーは、前面の窓に届かない）。
        /// その場合の案内は README に書いた。
        /// なお、キーフックで先取りするアプリは RegisterHotKey を妨げないので、ここでも通知でも検出できない。
        /// Paint_ がラベルの色を塗り直すので、配色を適用した後にも呼ぶ。
        /// </summary>
        private void UpdateHotkeyWarning()
        {
            if (_hotkeyWarning == null || _hotkey == null) return;

            // 「なし」はほかのアプリと重ならない。
            var taken = _hotkeyValue.Length > 0 && _hotkeyAvailable != null && !_hotkeyAvailable(_hotkeyValue);
            _hotkeyWarning.Visible = taken;
            if (taken) _hotkeyWarning.ForeColor = _theme.Danger;

            // クリックを後ろに通すキー。無しなら何も言わない。表示／非表示と同じなら、そちらを先に言う
            // （同じキーは 2 つに登録できないので、「ほかのアプリが使っている」と見せると誤りになる）。
            if (_clickThroughKeyWarning == null) return;
            string message = null;
            if (_clickThroughKeyValue.Length > 0)
            {
                if (HotkeyParser.Same(_clickThroughKeyValue, _hotkeyValue))
                    message = Strings.Get("set.clickThroughKeySame");
                else if (_hotkeyAvailable != null && !_hotkeyAvailable(_clickThroughKeyValue))
                    message = Strings.Get("set.hotkeyTaken");
            }
            _clickThroughKeyWarning.Visible = message != null;
            if (message != null)
            {
                _clickThroughKeyWarning.Text = message;
                _clickThroughKeyWarning.ForeColor = _theme.Danger;
            }
        }

        // --- トレイアイコンの見本 -----------------------------------------------

        private string ThemeKey()
        {
            return Pick(_themeCombo == null ? 0 : _themeCombo.SelectedIndex, "auto", "light", "dark");
        }

        private void InvalidatePreview()
        {
            if (_preview != null) _preview.Invalidate();
        }

        /// <summary>
        /// 実物と同じ描画関数を、今の値と画面で選んでいる設定（OK 前）で呼ぶ。
        /// 保存する前に見た目を確かめられるようにするため。左が実寸、右が 2 倍。
        /// </summary>
        private void PaintPreview(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            var theme = Theme.ResolveForTray(ThemeKey());

            // タスクバーの地色に近い色を敷く（--icon-preview と同じ値）。
            g.Clear(theme.IsDark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243));
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            var side = TrayIconRenderer.CanvasSide();
            var icons = PreviewIcons(theme, side);
            try
            {
                var x = S(10);
                foreach (var icon in icons)
                {
                    using (var bmp = icon.ToBitmap())
                        g.DrawImage(bmp, x, (_preview.Height - side) / 2, side, side);
                    x += side + S(6);
                }

                x += S(18);
                foreach (var icon in icons)
                {
                    using (var bmp = icon.ToBitmap())
                        g.DrawImage(bmp, x, (_preview.Height - side * 2) / 2, side * 2, side * 2);
                    x += side * 2 + S(8);
                }
            }
            finally
            {
                foreach (var icon in icons) icon.Dispose();
            }
        }

        private List<Icon> PreviewIcons(Theme theme, int side)
        {
            var icons = new List<Icon>();
            if (_gaugeFor == null || _modeMulti == null) return icons;

            var values = BuildTrayValues();

            if (_modeMulti.Checked)
            {
                var style = SelectedLabelStyle();
                foreach (var value in values)
                    icons.Add(TrayIconRenderer.Render(new List<TrayGauge> { PreviewGauge(value) },
                                                      style, theme, side));
            }
            else
            {
                var gauges = new List<TrayGauge>();
                foreach (var value in values) gauges.Add(PreviewGauge(value));
                icons.Add(TrayIconRenderer.Render(gauges, TrayIconRenderer.BarsStyle, theme, side));
            }

            return icons;
        }

        private TrayGauge PreviewGauge(string value)
        {
            var gauge = _gaugeFor(value) ?? new TrayGauge();
            gauge.Value = value;
            return gauge;
        }

        // --- 配色 ---------------------------------------------------------------

        private void ApplyTheme()
        {
            BackColor = _theme.Background;
            ForeColor = _theme.TextPrimary;
            Paint_(this);

            var raised = _theme.IsDark ? ControlPaint.Light(_theme.Background, 0.25f)
                                       : Color.FromArgb(228, 232, 238);
            foreach (var tab in _tabs)
            {
                tab.BackColor = _theme.Background;
                tab.FlatAppearance.CheckedBackColor = raised;
                tab.FlatAppearance.MouseOverBackColor = raised;
            }

            // Paint_ は配色を持たない部品しか塗らないので、自前のバーには直接渡す。
            foreach (var bar in _bars) bar.Theme = _theme;

            UpdateSwatches();
            // Paint_ が全ラベルの色を塗り直すので、淡色と赤字の指定をやり直す。
            UpdateTrayEnabled();
            UpdateHotkeyWarning();
            UpdateThresholdOrderWarning();
            UpdateCheckNow();
            UpdateUpdates();
            foreach (var pair in _levelSwatches) pair.Key.BackColor = _theme.For(pair.Value);
            if (_compactBox != null)
            {
                _compactBox.ForeColor = _compactPrompting ? _theme.TextSecondary : _theme.TextPrimary;
                _compactError.ForeColor = _theme.Danger;
            }
        }

        private void UpdateSwatches()
        {
            var tray = Theme.ResolveForTray(ThemeKey());
            // 四角は地の色で塗る（Swatch）。
            foreach (var kv in _swatches)
                kv.Value.BackColor = tray.IdentityFor(kv.Key);
        }

        /// <summary>
        /// WinForms はダークモードに標準対応しないので、色を手で流し込む。
        /// 入力欄まで塗らないと、暗い背景に白い箱が並んで余計に不格好になる。
        /// </summary>
        private void Paint_(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                c.ForeColor = _theme.TextPrimary;

                // 入力欄は自前で描く部品に置き換えてある（Ui/ThemedFields.cs）。配色はそちらに渡す。
                if (c is ThemedCombo) { ((ThemedCombo)c).Theme = _theme; }
                else if (c is ThemedNumeric) { ((ThemedNumeric)c).Theme = _theme; }
                else if (c is FieldFrame)
                {
                    // 角丸の外側（四隅）に出る地。ページと同じ色にしておくと角が溶ける。
                    c.BackColor = _theme.Background;
                    ((FieldFrame)c).Theme = _theme;
                }
                else if (c is TextBox)
                {
                    c.BackColor = _theme.Field;
                }
                else if (c is Button)
                {
                    var b = (Button)c;
                    b.FlatStyle = FlatStyle.Flat;
                    b.FlatAppearance.BorderColor = _theme.Border;
                    b.BackColor = _theme.IsDark ? ControlPaint.Light(_theme.Background, 0.25f)
                                                : Color.White;
                }
                else
                {
                    c.BackColor = _theme.Background;
                }

                // 補助テキストは控えめに。
                if (c is Label && HintTag.Equals(c.Tag))
                    c.ForeColor = _theme.TextSecondary;

                if (c.Controls.Count > 0) Paint_(c);
            }
        }

        private static int Clamp(int v, int lo, int hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        private static int IndexOf(string value, params string[] options)
        {
            for (var i = 0; i < options.Length; i++)
                if (string.Equals(value, options[i], StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }

        private static string Pick(int index, params string[] options)
        {
            if (index < 0 || index >= options.Length) return options[0];
            return options[index];
        }
    }
}
