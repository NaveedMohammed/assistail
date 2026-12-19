using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Assistail.Usage;

namespace Assistail.Weather
{
    /// <summary>
    /// B7: the card shown while the pointer rests on the weather icon: now (with feels-like), the next five hours, the place,
    /// and the data credit Open-Meteo's licence asks for. Like the usage card it never takes focus or clicks.
    /// </summary>
    public sealed class WeatherCard : Window
    {
        private readonly StackPanel _body = new();

        public WeatherCard()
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
                Width = 262,
            };
            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
                Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
            };
        }

        public void ShowFor(WeatherReport w, string place, bool fahrenheit, bool demo, System.Drawing.Rectangle icon, System.Drawing.Rectangle work)
        {
            Fill(w, place, fahrenheit, demo);
            if (!IsVisible) Show();
            UpdateLayout();
            var hwnd = new WindowInteropHelper(this).Handle;
            var dpi = VisualTreeHelper.GetDpi(this);
            int cw = (int)(ActualWidth * dpi.DpiScaleX), ch = (int)(ActualHeight * dpi.DpiScaleY);
            int x = Math.Clamp(icon.Left + icon.Width / 2 - cw / 2, work.Left, Math.Max(work.Left, work.Right - cw));
            int y = Math.Max(work.Top, icon.Top - ch + (int)(6 * dpi.DpiScaleY));
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        private void Fill(WeatherReport w, string place, bool f, bool demo)
        {
            _body.Children.Clear();
            string T(double c) => WeatherRules.Temp(c, f);
            var big = Ui.Text($"{WeatherRules.Emoji(w.Sky, w.IsDay)}  {T(w.TempC)}", bold: true, size: 20);
            _body.Children.Add(Ui.Row(big, Ui.Text($"feels {T(w.FeelsC)}", muted: true)));
            _body.Children.Add(Ui.Text(WeatherRules.Describe(w.Code) + (place.Length > 0 ? " · " + place : ""), wrap: true));

            var hours = w.Next(DateTime.Now, 5).ToList();
            if (hours.Count > 0)
            {
                var grid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
                for (int i = 0; i < hours.Count; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
                for (int i = 0; i < hours.Count; i++)
                {
                    var h = hours[i];
                    bool day = h.Time.Hour is >= 7 and < 19;
                    var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                    col.Children.Add(Center(Ui.Text(h.Time.ToString("HH:mm"), muted: true, size: 11)));
                    col.Children.Add(Center(Ui.Text(WeatherRules.Emoji(h.Sky, day), size: 15)));
                    col.Children.Add(Center(Ui.Text(T(h.TempC), bold: true)));
                    col.Children.Add(Center(Ui.Text(h.RainPct >= 10 ? $"{h.RainPct}%" : " ", muted: true, size: 10.5)));
                    Grid.SetColumn(col, i);
                    grid.Children.Add(col);
                }
                _body.Children.Add(grid);
            }

            string foot = demo ? "Showcase: made-up weather"
                : $"Weather data by Open-Meteo.com · updated {Ui.Ago(w.Fetched)}";
            var footer = Ui.Text(foot, muted: true, wrap: true, size: 11);
            footer.Margin = new Thickness(0, 6, 0, 0);
            _body.Children.Add(new Border { BorderBrush = Ui.Brush("#45443F"), BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 6, 0, 0), Child = footer });
        }

        private static UIElement Center(TextBlock t) { t.HorizontalAlignment = HorizontalAlignment.Center; return t; }
    }
}
