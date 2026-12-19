using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Assistail
{
    /// <summary>
    /// C10: the showcase: a board of everything he can do (tabs of buttons, each plays at once) and a guided tour
    /// through the highlights with a one-line caption per step. Closing it puts everything back (<see cref="Showcase.End"/>).
    /// </summary>
    public partial class ShowcaseWindow : Window
    {
        private readonly Showcase _showcase;
        private List<DemoItem> _board = new();
        private string _group = ShowcaseCatalog.Groups[0];
        private Button? _playing;

        private List<DemoItem> _tour = new();
        private int _step = -1;
        private bool _paused;
        private readonly DispatcherTimer _advance = new();

        public ShowcaseWindow(Showcase showcase)
        {
            InitializeComponent();
            _showcase = showcase;
            _advance.Tick += (_, _) => { _advance.Stop(); if (!_paused) Go(_step + 1); };
            TitleBar.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            PreviewKeyDown += OnKey;
            Closed += (_, _) => { _advance.Stop(); _showcase.End(); };
            Rebuild();
        }

        /// <summary>Re-reads what he can do (after a buddy switch the tricks and Play items change).</summary>
        private void Rebuild()
        {
            _board = _showcase.Board();
            TabsPanel.Children.Clear();
            foreach (var g in ShowcaseCatalog.Groups.Where(g => _board.Any(i => i.Group == g)))
            {
                var rb = new RadioButton { Content = g, GroupName = "tabs", IsChecked = g == _group, Style = (Style)FindResource("Seg"), Margin = new Thickness(0, 0, 0, 5) };
                string group = g;
                rb.Checked += (_, _) => { _group = group; ShowTiles(); };
                TabsPanel.Children.Add(rb);
            }
            if (!_board.Any(i => i.Group == _group)) _group = ShowcaseCatalog.Groups[0];
            ShowTiles();
            double secs = _showcase.TourSteps().Sum(s => s.Seconds);
            TourLength.Text = $"about {Math.Max(1, Math.Round(secs / 60)):0} min";
        }

        private void ShowTiles()
        {
            TilesPanel.Children.Clear();
            _playing = null;
            foreach (var item in _board.Where(i => i.Group == _group))
            {
                var content = new StackPanel();
                content.Children.Add(new TextBlock { Text = item.Emoji, FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center });
                content.Children.Add(new TextBlock
                {
                    Text = item.Label, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                    Foreground = (Brush)FindResource("Fg"), Margin = new Thickness(0, 2, 0, 0),
                });
                var b = new Button { Content = content, Style = (Style)FindResource("Tile"), ToolTip = _showcase.Fill(item.Caption) };
                b.Click += (_, _) => PlayFromBoard(item, b);
                TilesPanel.Children.Add(b);
            }
        }

        private void PlayFromBoard(DemoItem item, Button tile)
        {
            if (_playing != null) _playing.Tag = null;
            tile.Tag = "on";
            _playing = tile;
            CaptionText.Text = _showcase.Fill(item.Caption);
            _showcase.Play(item);
            if (item.Id.StartsWith("buddy:")) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Rebuild));
        }

        // ------------------------------------------------------------------ tour

        /// <summary>Starts the tour (also the testing aid ASSISTAIL_TRICK=showcase-tour).</summary>
        public void StartTour() => Tour_Click(this, new RoutedEventArgs());

        private void Tour_Click(object sender, RoutedEventArgs e)
        {
            _tour = _showcase.TourSteps();
            if (_tour.Count == 0) return;
            BoardPanel.Visibility = Visibility.Collapsed;
            TourPanel.Visibility = Visibility.Visible;
            _paused = false;
            PauseButton.Content = "⏸ Pause";
            Go(0);
        }

        private void Go(int step)
        {
            _advance.Stop();
            if (step >= _tour.Count) { EndTour(done: true); return; }
            _step = Math.Max(0, step);
            var item = _tour[_step];
            StepText.Text = $"Step {_step + 1} of {_tour.Count} · {item.Group}";
            ProgressFill.Width = Math.Max(4, (ProgressFill.Parent as FrameworkElement)!.ActualWidth * (_step + 1) / _tour.Count);
            TourTitle.Text = $"{item.Emoji}  {item.Label}";
            TourCaption.Text = _showcase.Fill(item.Caption);
            BackButton.IsEnabled = _step > 0;
            NextButton.Content = _step == _tour.Count - 1 ? "Finish ✓" : "Next ▶";
            _showcase.Play(item);
            _advance.Interval = TimeSpan.FromSeconds(item.Seconds);
            if (!_paused) _advance.Start();
        }

        private void EndTour(bool done)
        {
            _advance.Stop();
            TourPanel.Visibility = Visibility.Collapsed;
            BoardPanel.Visibility = Visibility.Visible;
            Rebuild();
            CaptionText.Text = done
                ? "That's the tour! Pick anything above to see it again. Closing the showcase puts everything back as it was."
                : "Tour stopped. Pick anything above, or play the tour again.";
        }

        private void Back_Click(object sender, RoutedEventArgs e) { if (_step > 0) Go(_step - 1); }
        private void Next_Click(object sender, RoutedEventArgs e) => Go(_step + 1);
        private void StopTour_Click(object sender, RoutedEventArgs e) => EndTour(done: false);

        private void Pause_Click(object sender, RoutedEventArgs e)
        {
            _paused = !_paused;
            PauseButton.Content = _paused ? "▶ Resume" : "⏸ Pause";
            if (_paused) _advance.Stop();
            else Go(_step + 1);
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            bool touring = TourPanel.Visibility == Visibility.Visible;
            switch (e.Key)
            {
                case Key.Escape: Close(); e.Handled = true; break;
                case Key.Right when touring: Go(_step + 1); e.Handled = true; break;
                case Key.Left when touring: if (_step > 0) Go(_step - 1); e.Handled = true; break;
                case Key.Space when touring: Pause_Click(this, new RoutedEventArgs()); e.Handled = true; break;
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        // ------------------------------------------------------------------ placement

        /// <summary>
        /// Shows it beside the buddy, on the side away from where the chat opens (the roomier side) when it fits there,
        /// so the chat demo doesn't cover it; otherwise right next to him on the roomier side, at the top of the screen
        /// (above where the chat opens).
        /// </summary>
        public void ShowBeside(System.Drawing.Rectangle? lion, System.Drawing.Rectangle? work)
        {
            Show();
            if (lion is not { } l || work is not { } w) { WindowStartupLocation = WindowStartupLocation.CenterScreen; Activate(); return; }
            var hwnd = new WindowInteropHelper(this).Handle;
            var dpi = VisualTreeHelper.GetDpi(this);
            int ww = (int)(ActualWidth * dpi.DpiScaleX), hh = (int)(ActualHeight * dpi.DpiScaleY);
            int cx = l.Left + l.Width / 2;
            bool roomRight = w.Right - cx > cx - w.Left;            // the chat opens on this side
            int x, y;
            int left = l.Left - ww - 4, right = l.Right + 4;
            if (roomRight && left >= w.Left) { x = left; y = w.Bottom - hh; }
            else if (!roomRight && right + ww <= w.Right) { x = right; y = w.Bottom - hh; }
            else { x = roomRight ? right : left; y = w.Top + 8; }
            x = Math.Clamp(x, w.Left, Math.Max(w.Left, w.Right - ww));
            y = Math.Clamp(y, w.Top, Math.Max(w.Top, w.Bottom - hh));
            Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, Native.SWP_NOZORDER | Native.SWP_NOSIZE);
            Activate();
        }
    }
}
