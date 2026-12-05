using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CtxTray.Core
{
    /// <summary>
    /// 自動圧縮のウィンドウ（Claude Code の autoCompactWindow と同じ意味のトークン数）。0 は「自動」。
    ///
    /// Claude Code の公式ドキュメント（2026-12-06 に原文で確認）:
    /// - /autocompact と --autocompact は 100K 以上のトークン数を受け付ける。書き方は
    ///   200000（そのまま）、500k / 1M（k・M 付き）、100〜1000 の数字だけ（千の単位、200 = 200,000）、auto（既定に戻す）
    /// - 値はモデルのコンテキストウィンドウで切り詰められる
    /// - 未設定（auto）なら、いまの 1M のモデル（Fable、Sonnet 5 以降、Haiku 5.5、Opus 4.7 以降）は
    ///   ウィンドウが 400K で「約 367K」で圧縮する。/autocompact 1M なら「約 967K」。それ以外のモデルは上限で圧縮する
    /// - 400K を超えた会話の再開、予定タスク、v2.1.334 より前の Claude Code などは、auto でも 1M
    /// https://code.claude.com/docs/en/model-config#default-auto-compact-thresholds
    ///
    /// Desktop のインジケーターはこのウィンドウに対する % を出す（105K / 400K で 26%。2026-12-06 利用者が画面で確認）。
    /// ctxtray のパネル・トレイ・しきい値も同じ分母にする（SessionRow.ContextWindow）。
    ///
    /// ★ 割合（0.967）で持つと、/autocompact 500k を 200K のモデルで 100K と誤って計算し、
    ///   既定でも 200K のモデルを 193K と少なく見積もっていた。トークン数を上限で切り詰めればどちらも合う。
    /// </summary>
    internal static class CompactWindow
    {
        public const long Auto = 0;
        public const long Min = 100000;
        public const long Max = 1000000;

        /// <summary>auto のとき、いまの 1M のモデルが使うウィンドウ（公式ドキュメント）。</summary>
        public const long AutoOn1M = 400000;

        // ドキュメントが書く圧縮の位置。ウィンドウとの差（約 33K）はこの 2 つでしか確かめていないので、
        // ほかの大きさのウィンドウには当てはめない（推測で埋めない）。
        private const long PointOn400K = 367000;
        private const long PointOn1M = 967000;

        // 公式に書かれた書き方だけを受ける。小数・カンマは書かれていないので受けない。大文字小文字は区別しない。
        private static readonly Regex Pattern = new Regex(@"^\s*(\d{1,7})\s*([kKmM]?)\s*$", RegexOptions.CultureInvariant);

        /// <summary>/autocompact と同じ書き方を読む。auto は Auto（0）。読めない・範囲外なら false。</summary>
        public static bool TryParse(string text, out long tokens)
        {
            tokens = Auto;
            if (text == null) return false;
            if (string.Equals(text.Trim(), "auto", StringComparison.OrdinalIgnoreCase)) return true;

            var m = Pattern.Match(text);
            if (!m.Success) return false;

            long n;
            if (!long.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out n)) return false;

            var suffix = m.Groups[2].Value.ToLowerInvariant();
            long value;
            if (suffix == "k") value = n * 1000;
            else if (suffix == "m") value = n * 1000000;
            else if (n >= 100 && n <= 1000) value = n * 1000;   // 数字だけの 100〜1000 は千の単位
            else value = n;

            if (value < Min || value > Max) return false;
            tokens = value;
            return true;
        }

        /// <summary>画面と設定ファイルに出す形（500k、1M）。k で割り切れなければ数字のまま。</summary>
        public static string Format(long tokens)
        {
            if (tokens % 1000000 == 0) return (tokens / 1000000).ToString(CultureInfo.InvariantCulture) + "M";
            if (tokens % 1000 == 0) return (tokens / 1000).ToString(CultureInfo.InvariantCulture) + "k";
            return tokens.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 0.9.0 までの compactThreshold（全モデル共通の割合）を引き継ぐ。
        /// 0.967（既定値）と 0.92（v0.1.1 までの仮の値）は利用者が選んだ値ではないので既定値に戻す。
        /// それ以外は 1M のモデルでの位置とみなしてトークン数にする（0.5 → 500k。/autocompact 500k を割合で書いた形）。
        /// 範囲外は既定値。
        /// </summary>
        public static long FromOldThreshold(double ratio)
        {
            if (Math.Abs(ratio - 0.967) < 1e-9 || Math.Abs(ratio - 0.92) < 1e-9) return Auto;
            var tokens = (long)Math.Round(ratio * 1000000);
            return tokens >= Min && tokens <= Max ? tokens : Auto;
        }

        // auto が 400K になるモデル。ドキュメントが挙げる系統と版だけ（Mythos などは書かれていないので上限のまま）。
        // 末尾の日付（-20251101 など）と [1m] は無視する。
        private static readonly Regex ModelPattern = new Regex(
            @"^claude-(opus|sonnet|haiku|fable)-(\d+)(?:-(\d{1,2}))?(?:-\d{8})?(?:\[1m\])?$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <summary>auto のとき、ウィンドウが 400K になるモデルか（Fable、Sonnet 5 以降、Haiku 5.5 以降、Opus 4.7 以降）。</summary>
        public static bool AutoIs400K(string model)
        {
            if (string.IsNullOrEmpty(model)) return false;
            var m = ModelPattern.Match(model.Trim());
            if (!m.Success) return false;

            var family = m.Groups[1].Value.ToLowerInvariant();
            var major = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            var minor = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
            var version = major * 100 + minor;

            switch (family)
            {
                case "fable": return true;
                case "sonnet": return version >= 500;
                case "haiku": return version >= 505;
                case "opus": return version >= 407;
                default: return false;
            }
        }

        /// <summary>
        /// そのセッションのウィンドウ（% の分母）。設定の値（auto なら上のモデルは 400K、ほかは上限）をモデルの上限で切り詰める。
        /// トークン数がウィンドウを超えていたら、そのセッションは別の大きさで動いている（会話の再開・予定タスク・
        /// 起動時の --autocompact など）ので、上限をウィンドウとみなす。100% を超える % を出さないため。
        /// </summary>
        public static long WindowFor(long setting, long contextLimit, string model, long tokens)
        {
            if (contextLimit <= 0) return contextLimit;

            long window;
            if (setting == Auto)
                window = contextLimit >= Max && AutoIs400K(model) ? AutoOn1M : contextLimit;
            else
                window = Math.Min(setting, contextLimit);

            return tokens > window ? contextLimit : window;
        }

        /// <summary>
        /// ウィンドウに対して自動圧縮が起きるトークン数。400K と 1M はドキュメントの値（約 367K・約 967K）、
        /// ほかはドキュメントに書かれていないのでウィンドウそのもの。
        /// </summary>
        public static long PointFor(long window)
        {
            if (window == AutoOn1M) return PointOn400K;
            if (window == Max) return PointOn1M;
            return window;
        }
    }
}
