using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Assistail.Usage
{
    /// <summary>B6: small builders and formats shared by the usage card and the Usage window (dark theme).</summary>
    internal static class Ui
    {
        public static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(hex.StartsWith("#") ? hex : "#" + hex));
            b.Freeze();
            return b;
        }

        public static SolidColorBrush Brush(System.Drawing.Color c)
        {
            var b = new SolidColorBrush(System.Windows.Media.Color.FromArgb(c.A, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        public static System.Drawing.Color Color(BowlStep s) => BowlArt.ColorOf(s);

        public static readonly SolidColorBrush Fg = Brush("#EDEBE6"), Muted = Brush("#9B978F"), Faint = Brush("#77736C"),
                                               Track = Brush("#45443F"), Panel = Brush("#2F2E2B"), Panel2 = Brush("#33322F"),
                                               Accent = Brush("#D97757"), Series = Brush("#338CED");

        public static TextBlock Text(string text, bool bold = false, System.Drawing.Color? color = null, bool muted = false,
                                     bool wrap = false, double size = 0)
        {
            var t = new TextBlock
            {
                Text = text,
                Foreground = color is { } c ? Brush(c) : muted ? Muted : Fg,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (size > 0) t.FontSize = size;
            return t;
        }

        public static Grid Row(UIElement left, UIElement right)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(right, 1);
            if (right is FrameworkElement fe) fe.Margin = new Thickness(10, 0, 0, 0);
            g.Children.Add(left);
            g.Children.Add(right);
            return g;
        }

        public static FrameworkElement Meter(double pct, System.Drawing.Color color, double height = 7)
        {
            var g = new Grid { Height = height, Margin = new Thickness(0, 3, 0, 5) };
            g.Children.Add(new Border { Background = Track, CornerRadius = new CornerRadius(height / 2) });
            var fill = new Border { Background = Brush(color), CornerRadius = new CornerRadius(height / 2), HorizontalAlignment = HorizontalAlignment.Left };
            g.SizeChanged += (_, _) => fill.Width = Math.Max(0, g.ActualWidth * Math.Clamp(pct, 0, 100) / 100);
            g.Children.Add(fill);
            return g;
        }

        public static FrameworkElement Gap(double h) => new Border { Height = h };

        public static string Time(DateTime t) => t.ToString("h:mm tt", CultureInfo.CurrentCulture).ToLowerInvariant();

        public static string Day(DateTime t) =>
            t.Date == DateTime.Today ? Time(t) : t.Date == DateTime.Today.AddDays(1) ? "tomorrow " + Time(t) : t.ToString("ddd ", CultureInfo.CurrentCulture) + Time(t);

        public static string Span(TimeSpan s)
        {
            if (s < TimeSpan.Zero) s = TimeSpan.Zero;
            if (s.TotalDays >= 1) return $"{(int)s.TotalDays}d {s.Hours}h";
            if (s.TotalHours >= 1) return $"{(int)s.TotalHours}h {s.Minutes:00}m";
            return $"{Math.Max(1, (int)Math.Ceiling(s.TotalMinutes))} min";
        }

        public static string Ago(DateTime t)
        {
            var s = DateTime.Now - t;
            if (s.TotalMinutes < 1) return "just now";
            if (s.TotalHours < 1) return $"{(int)s.TotalMinutes} min ago";
            if (s.TotalDays < 1) return $"{(int)s.TotalHours} h ago";
            return $"{(int)s.TotalDays} d ago";
        }

        public static string Tokens(double t) =>
            t >= 1_000_000 ? (t / 1_000_000).ToString(t >= 10_000_000 ? "0" : "0.0", CultureInfo.InvariantCulture) + "M"
            : t >= 1000 ? (t / 1000).ToString("0", CultureInfo.InvariantCulture) + "k"
            : t.ToString("0", CultureInfo.InvariantCulture);
    }

    /// <summary>B6: the "start a new session?" verdict and the personal suggestions.</summary>
    internal static class Advice
    {
        public readonly record struct Verdict(int Level, string Title, string Short, string Why);

        /// <summary>
        /// From the status line's context %: Claude Code measures it against the auto-compact point, so 100% means it is
        /// about to compact. 0 = fine, 1 = soon, 2 = now.
        /// </summary>
        public static Verdict NewSession(LiveSession s)
        {
            double pct = s.ContextPct ?? 0;
            string tokens = s.ContextTokens is double t ? Ui.Tokens(t) : "";
            string size = s.ContextSize is double z ? Ui.Tokens(z) : "";
            string where = Name(s);
            string reread = tokens.Length > 0 ? $" Every reply re-reads its {tokens} tokens of context." : "";
            if (pct >= 85)
                return new Verdict(2, "Yes, now", "Start a fresh session now",
                    $"{where} is {pct:0}% full{(size.Length > 0 ? $" ({tokens} of {size})" : "")} and will auto-compact very soon.{reread} " +
                    "Start fresh and paste a 3-line summary of where you are.");
            if (pct >= 60)
                return new Verdict(1, "Yes, soon", "Start a fresh session soon",
                    $"{where} is {pct:0}% full{(size.Length > 0 ? $" ({tokens} of {size})" : "")}.{reread} " +
                    "When you finish the current step, start a new session with a short summary.");
            return new Verdict(0, "No need", "Plenty of room",
                $"{where} is {pct:0}% full{(size.Length > 0 ? $" ({tokens} of {size})" : "")}: plenty of room left.");
        }

        public static string Name(LiveSession s)
        {
            string? folder = s.Folder == null ? null : System.IO.Path.GetFileName(s.Folder.TrimEnd('\\', '/'));
            return !string.IsNullOrEmpty(folder) ? $"The {folder} session" : "This session";
        }
    }
}
