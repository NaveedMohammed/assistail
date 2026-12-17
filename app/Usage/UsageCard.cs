using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Assistail.Usage
{
    /// <summary>
    /// B6: the card shown while the pointer rests on the bowl: both limits with their reset times, the current session's
    /// context with a "start fresh" hint, and how old the numbers are. It never takes focus or clicks.
    /// </summary>
    public sealed class UsageCard : Window
    {
        private readonly StackPanel _body = new();

        public UsageCard()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Focusable = false;
            IsHitTestVisible = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 12.5;
            Content = new Border
            {
                Margin = new Thickness(8),
                Padding = new Thickness(12, 10, 12, 9),
                CornerRadius = new CornerRadius(10),
                Background = Ui.Brush("#F7262624"),
                BorderBrush = Ui.Brush("#55534D"),
                BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.5 },
                Child = _body,
                Width = 276,
            };
            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
                // Click-through and never activated: it's only a label.
                Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
            };
        }

        /// <summary>Fills the card and shows it centred above <paramref name="bowl"/> (physical px).</summary>
        public void ShowFor(UsageSnapshot s, System.Drawing.Rectangle bowl, System.Drawing.Rectangle work, bool buddyOnRight)
        {
            Fill(s);
            if (!IsVisible) Show();
            UpdateLayout();
            var hwnd = new WindowInteropHelper(this).Handle;
            var dpi = VisualTreeHelper.GetDpi(this);
            int w = (int)(ActualWidth * dpi.DpiScaleX), h = (int)(ActualHeight * dpi.DpiScaleY);
            // Grows away from the buddy, so it never covers him (he stays on top of everything).
            int x = Math.Clamp(buddyOnRight ? bowl.Right - w : bowl.Left, work.Left, Math.Max(work.Left, work.Right - w));
            int y = Math.Max(work.Top, bowl.Top - h + (int)(10 * dpi.DpiScaleY));
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        private void Fill(UsageSnapshot s)
        {
            _body.Children.Clear();
            var step = s.Step;
            var color = Ui.Color(step);

            _body.Children.Add(Ui.Row(Ui.Text("5-hour limit", bold: true), Ui.Text($"{BowlArt.IconOf(step)} {BowlArt.LabelOf(step)}", bold: true, color: color)));
            _body.Children.Add(Ui.Meter(s.HasData ? s.FivePct : 0, color));
            if (s.FiveHour is { } f)
                _body.Children.Add(Ui.Row(Ui.Text($"{f.Pct:0}% used"), Ui.Text(f.Pct >= 100 ? $"back at {Ui.Time(f.ResetsAt)}" : $"resets {Ui.Time(f.ResetsAt)} · in {Ui.Span(f.ResetsAt - DateTime.Now)}")));
            else if (s.FreshWindow)
                _body.Children.Add(Ui.Row(Ui.Text("0% used"), Ui.Text("fresh window")));
            else
                _body.Children.Add(Ui.Text("No numbers yet. Use Claude Code once and they'll appear.", muted: true, wrap: true));

            if (s.SevenDay is { } w)
            {
                var wc = Ui.Color(UsageSnapshot.StepOf(w.Pct));
                _body.Children.Add(Ui.Gap(4));
                _body.Children.Add(Ui.Row(Ui.Text("7-day limit", bold: true), Ui.Text($"{w.Pct:0}% · resets {Ui.Day(w.ResetsAt)}")));
                _body.Children.Add(Ui.Meter(w.Pct, wc));
            }

            if (s.Current is { ContextPct: double ctx } cur)
            {
                _body.Children.Add(Ui.Row(Ui.Text("This session", bold: true), Ui.Text($"context {ctx:0}%" + (cur.ContextTokens is double t ? $" ({Ui.Tokens(t)})" : ""))));
                var verdict = Advice.NewSession(cur);
                if (verdict.Level > 0)
                    _body.Children.Add(Ui.Text((verdict.Level >= 2 ? "! " : "▲ ") + verdict.Short, color: verdict.Level >= 2 ? BowlArt.Crit : BowlArt.Warn));
            }

            string foot = !s.HasData ? "Click for details"
                : s.FreshWindow ? $"Reset at {Ui.Time(s.LastReset ?? DateTime.Now)} · click for details"
                : s.Stale ? $"🕓 Updated {Ui.Ago(s.FiveHour!.UpdatedAt)}: numbers may be old · click for details"
                : $"Updated {Ui.Ago(s.FiveHour!.UpdatedAt)} · click for details";
            var footer = Ui.Text(foot, muted: true, wrap: true, size: 11);
            footer.Margin = new Thickness(0, 6, 0, 0);
            _body.Children.Add(new Border { BorderBrush = Ui.Brush("#45443F"), BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 6, 0, 0), Child = footer });
        }
    }
}
