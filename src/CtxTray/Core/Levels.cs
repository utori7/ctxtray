using System;
using CtxTray.Collect;
using CtxTray.Config;

namespace CtxTray.Core
{
    internal enum Level
    {
        Normal = 0,
        Warn = 1,
        Danger = 2,
    }

    /// <summary>
    /// 値ごとに、注意と危険のどちらで通知するか（2026-10-01、利用者の決定）。
    ///
    /// しきい値は 1 組のまま（色と通知で別の数字は持たない）。「色は 75% で変えたいが、通知は危険だけでよい」を
    /// しきい値を動かさずに選べるようにする。コンテキストの通知はセッションごとに出るので、並行して作業すると多くなる。
    /// 0.9.0 までは値ごとに true / false の 1 つだけで、true は両方、false はどちらも通知しない。
    /// </summary>
    internal struct NotifyLevels
    {
        public bool Warn;
        public bool Danger;

        public NotifyLevels(bool warn, bool danger)
        {
            Warn = warn;
            Danger = danger;
        }

        public static NotifyLevels Both { get { return new NotifyLevels(true, true); } }

        public bool Any { get { return Warn || Danger; } }

        public bool For(Level level)
        {
            return level == Level.Danger ? Danger : level == Level.Warn && Warn;
        }
    }

    /// <summary>
    /// 閾値の判定を 1 か所に集める。
    ///
    /// HUD の行の色、トレイアイコンの色、通知の発火は、すべてこの結果を使う。
    /// 「色は 60%、通知は 70%」のように別々の数字を持つと、片方だけ直したときに
    /// 食い違う。設定 (AppConfig) にも閾値は 1 組しか無い。
    /// </summary>
    internal static class Levels
    {
        /// <summary>
        /// コンテキストの「自動圧縮のウィンドウに対する割合」（1.0 = ウィンドウ）。分母不明なら null。
        ///
        /// トレイ・HUD・通知に出す % と同じ基準で、Desktop のインジケーターとも同じ。閾値もこれと比べる。
        /// 以前は「圧縮点までの到達率」で比べていたが、設定の 75 がパネルでは 73 で色が変わり、
        /// 分かりにくかった（2026-09-26 利用者の提案で変更）。
        /// 分母は 0.14.0 まではモデルの上限だった。Claude Code が auto を 400K にして（2.1.334）、Desktop も
        /// 400K に対する % を出すようになったので、自動圧縮のウィンドウに変えた（2026-12-06）。
        /// </summary>
        public static double? ContextRatio(SessionRow s)
        {
            var window = ContextWindowOf(s);
            if (s == null || !s.ContextTokens.HasValue || !window.HasValue) return null;
            if (window.Value <= 0) return null;

            return (double)s.ContextTokens.Value / window.Value;
        }

        /// <summary>% の分母。行が組まれたときの自動圧縮のウィンドウ、無ければモデルの上限。</summary>
        public static int? ContextWindowOf(SessionRow s)
        {
            if (s == null) return null;
            return s.ContextWindow ?? s.ContextLimit;
        }

        // slackPts は通知の「下がった」判定（ヒステリシス）でだけ使う。
        // 閾値をこのポイント数だけ下げて判定し、それでも下のレベルなら「下がった」とみなす。
        // 表示の色は常に slackPts = 0 で判定する。

        public static Level ForContext(SessionRow s, AppConfig cfg, double slackPts = 0)
        {
            var ratio = ContextRatio(s);
            if (!ratio.HasValue) return Level.Normal;

            // 割合は 1.0 = 100% で持つので、ポイントは 1/100 にして下げる。
            var slack = slackPts / 100.0;
            return ForPct(ratio.Value, cfg.ContextWarn - slack, cfg.ContextDanger - slack);
        }

        public static Level ForPct(double pct, double warn, double danger)
        {
            if (pct >= danger) return Level.Danger;
            if (pct >= warn) return Level.Warn;
            return Level.Normal;
        }

        public static Level ForFiveHour(RateLimitStatus r, AppConfig cfg, double slackPts = 0)
        {
            if (r == null) return Level.Normal;
            return ForPct(r.FiveHourPct, cfg.FiveHourWarn - slackPts, cfg.FiveHourDanger - slackPts);
        }

        public static Level ForWeekly(RateLimitStatus r, AppConfig cfg, double slackPts = 0)
        {
            if (r == null) return Level.Normal;
            return ForPct(r.WeeklyPct, cfg.WeeklyWarn - slackPts, cfg.WeeklyDanger - slackPts);
        }

        public static Level Max(Level a, Level b)
        {
            return (Level)Math.Max((int)a, (int)b);
        }
    }
}
