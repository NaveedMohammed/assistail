using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Assistail.Usage
{
    /// <summary>
    /// B6: the Usage window: a normal window (not a dialog) that opens beside the buddy. Limits and the "start a new
    /// session?" verdict come from the status line (live); the 30 days, sessions, suggestions and tips from the
    /// transcripts, read when the window opens and every minute while it stays open.
    /// </summary>
    public sealed class UsageWindow : Window
    {
        private readonly UsageStore _store;
        private readonly Settings _settings;
        private readonly Func<bool> _tipsOnline;
        private readonly Action _connect;
        private readonly StackPanel _limits = new(), _stats = new(), _sessions = new(), _bottom = new();
        private readonly TextBlock _subtitle = new() { Foreground = Ui.Faint, FontSize = 12, Margin = new Thickness(10, 3, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(60) };
        private readonly CancellationTokenSource _cts = new();
        private List<SessionStats> _all = new();
        private bool _scanning, _showAll;
        private readonly HashSet<string> _open = new();

        public UsageWindow(UsageStore store, Settings settings, Func<bool> tipsOnline, Action connect)
        {
            _store = store;
            _settings = settings;
            _tipsOnline = tipsOnline;
            _connect = connect;
            Title = "Claude Code usage";
            Width = 880; Height = 760; MinWidth = 660; MinHeight = 420;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            ShowInTaskbar = true;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 14;
            Foreground = Ui.Fg;
            try { Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/assistail.ico")); } catch { }
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Assistail;component/Theme.xaml", UriKind.Relative) });

            var pin = new ToggleButton { Content = "📌", ToolTip = "Keep on top", Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Padding = new Thickness(8, 3, 8, 3),
                                         Background = Ui.Panel2, Foreground = Ui.Fg, BorderThickness = new Thickness(0) };
            pin.Checked += (_, _) => Topmost = true;
            pin.Unchecked += (_, _) => Topmost = false;
            var close = new Button { Content = "✕", Style = (Style)Resources["Flat"], Padding = new Thickness(0), ToolTip = "Close (Esc)" };
            close.Click += (_, _) => Close();
            var title = new DockPanel { Margin = new Thickness(22, 16, 14, 6), Background = Brushes.Transparent };
            DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(pin, Dock.Right);
            title.Children.Add(close);
            title.Children.Add(pin);
            title.Children.Add(new Image { Source = Icon, Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center });
            title.Children.Add(new TextBlock { Text = "Claude Code usage", Foreground = Ui.Fg, FontWeight = FontWeights.SemiBold, FontSize = 17, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            title.Children.Add(_subtitle);
            title.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

            var content = new StackPanel { Margin = new Thickness(22, 4, 18, 18) };
            content.Children.Add(_limits);
            content.Children.Add(_stats);
            content.Children.Add(_sessions);
            content.Children.Add(_bottom);
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content, Margin = new Thickness(0, 0, 6, 8) };
            // The pointer stays put while the content moves under it: close the open tooltip and the bar's highlight.
            scroll.ScrollChanged += (_, e) => { if (e.VerticalChange != 0) CloseTips(); };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(scroll, 1);
            grid.Children.Add(title);
            grid.Children.Add(scroll);
            Content = new Border
            {
                Margin = new Thickness(12), CornerRadius = new CornerRadius(14), Background = Ui.Brush("#262624"),
                BorderBrush = Ui.Brush("#3D3C38"), BorderThickness = new Thickness(1), Child = grid,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45 },
            };

            KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
            _store.Changed += OnStoreChanged;
            _refresh.Tick += (_, _) => _ = ScanAsync();
            Closed += (_, _) => { _store.Changed -= OnStoreChanged; _refresh.Stop(); _cts.Cancel(); SaveBounds(); };
            Loaded += (_, _) => { _refresh.Start(); _ = ScanAsync(); };
            BuildLimits();
            _stats.Children.Add(Ui.Text("Reading your Claude Code sessions…", muted: true));
        }

        private static ToolTip? _openTip;
        private static Rectangle? _hot;

        /// <summary>A tooltip that <see cref="CloseTips"/> can close.</summary>
        private static ToolTip Tip(string text)
        {
            var t = new ToolTip { Content = text };
            t.Opened += (_, _) => _openTip = t;
            return t;
        }

        private static void CloseTips()
        {
            if (_openTip is { IsOpen: true }) _openTip.IsOpen = false;
            _openTip = null;
            if (_hot != null) { _hot.Fill = Brushes.Transparent; _hot = null; }
        }

        private void OnStoreChanged() { BuildLimits(); if (_all.Count > 0) BuildSessions(); }

        // ------------------------------------------------------------------ placement

        /// <summary>Shows the window where it was left, or beside the buddy on the roomier side.</summary>
        public void ShowBeside(System.Drawing.Rectangle? lion, System.Drawing.Rectangle? work)
        {
            Show();
            var hwnd = new WindowInteropHelper(this).Handle;
            var dpi = VisualTreeHelper.GetDpi(this);
            var saved = _settings.UsageWindowBounds.Split(',').Select(x => int.TryParse(x, out int v) ? v : int.MinValue).ToArray();
            if (saved.Length == 4 && saved.All(v => v != int.MinValue) && OnSomeScreen(saved))
            {
                Native.SetWindowPos(hwnd, IntPtr.Zero, saved[0], saved[1], saved[2], saved[3], Native.SWP_NOZORDER);
            }
            else if (lion is { } l && work is { } w)
            {
                int ww = (int)(ActualWidth * dpi.DpiScaleX), hh = (int)(ActualHeight * dpi.DpiScaleY);
                hh = Math.Min(hh, w.Height);
                bool lionLeft = l.Left + l.Width / 2 < w.Left + w.Width / 2;
                int x = lionLeft ? l.Right + 4 : l.Left - ww - 4;
                x = Math.Clamp(x, w.Left, Math.Max(w.Left, w.Right - ww));
                int y = Math.Max(w.Top, w.Bottom - hh);
                Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, ww, hh, Native.SWP_NOZORDER);
            }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Activate();
        }

        private static bool OnSomeScreen(int[] r) =>
            System.Windows.Forms.Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new System.Drawing.Rectangle(r[0], r[1], Math.Max(100, r[2]), 60)));

        private void SaveBounds()
        {
            if (!Native.GetWindowRect(new WindowInteropHelper(this).Handle, out var r)) return;
            _settings.UsageWindowBounds = $"{r.Left},{r.Top},{r.Right - r.Left},{r.Bottom - r.Top}";
            _settings.Save();
        }

        // ------------------------------------------------------------------ limits + "start a new session?"

        private void BuildLimits()
        {
            _limits.Children.Clear();
            var s = _store.Current;
            var tiles = Columns(1, 1, 1.25);
            var step = s.Step;

            var five = Tile("5-HOUR LIMIT");
            five.Add(Big(s.HasData ? $"{s.FivePct:0}%" : "–"));
            five.Add(Ui.Meter(s.FivePct, Ui.Color(step), 9));
            five.Add(Ui.Text($"{BowlArt.IconOf(step)} {BowlArt.LabelOf(step)}", color: Ui.Color(step), size: 12.5));
            if (s.FiveHour is { } f)
                five.Add(Ui.Text(f.Pct >= 100 ? $"Back at {Ui.Time(f.ResetsAt)} · in {Ui.Span(f.ResetsAt - DateTime.Now)}"
                                              : $"Resets {Ui.Time(f.ResetsAt)} · in {Ui.Span(f.ResetsAt - DateTime.Now)}", muted: true, size: 12.5));
            else if (s.FreshWindow) five.Add(Ui.Text("Fresh window", muted: true, size: 12.5));
            Put(tiles, five.Panel, 0);

            var seven = Tile("7-DAY LIMIT");
            if (s.SevenDay is { } w)
            {
                var ws = UsageSnapshot.StepOf(w.Pct);
                seven.Add(Big($"{w.Pct:0}%"));
                seven.Add(Ui.Meter(w.Pct, Ui.Color(ws), 9));
                seven.Add(Ui.Text($"{BowlArt.IconOf(ws)} {BowlArt.LabelOf(ws)}", color: Ui.Color(ws), size: 12.5));
                seven.Add(Ui.Text($"Resets {Ui.Day(w.ResetsAt)} · in {Ui.Span(w.ResetsAt - DateTime.Now)}", muted: true, size: 12.5));
            }
            else { seven.Add(Big("–")); seven.Add(Ui.Text("No numbers yet.", muted: true, size: 12.5)); }
            Put(tiles, seven.Panel, 1);

            var adv = Tile("START A NEW SESSION?");
            if (s.Current is { } cur)
            {
                var v = Advice.NewSession(cur);
                adv.Add(Big(v.Title, 22));
                adv.Add(Ui.Text(v.Why, wrap: true, size: 12.5));
                adv.Border.BorderBrush = Ui.Brush(v.Level >= 2 ? BowlArt.Crit : v.Level == 1 ? BowlArt.Warn : BowlArt.Good);
            }
            else
            {
                adv.Add(Big("–", 22));
                adv.Add(Ui.Text("Shows up once a Claude Code session has answered.", muted: true, wrap: true, size: 12.5));
            }
            adv.Border.BorderThickness = new Thickness(4, 1, 1, 1);
            Put(tiles, adv.Panel.Parent as UIElement ?? adv.Panel, 2);
            _limits.Children.Add(tiles);

            string source = !s.HasData ? "No limit numbers yet: they arrive after your next Claude Code reply."
                : s.FreshWindow ? $"Your 5-hour window reset at {Ui.Time(s.LastReset ?? DateTime.Now)}."
                : (s.Stale ? "🕓 " : "● ") + (s.FiveHour!.FromChat ? "From your chat with the buddy" : "Live from Claude Code") +
                  $" · updated {Ui.Ago(s.FiveHour.UpdatedAt)}" + (s.Stale ? " (numbers may be old)" : "");
            var src = Ui.Text(source, muted: true, wrap: true, size: 12.5);
            src.Margin = new Thickness(2, 8, 0, 4);
            _limits.Children.Add(src);
            _subtitle.Text = s.HasData && s.FiveHour != null ? $"updated {Ui.Ago(s.FiveHour.UpdatedAt)}" : "";

            if (_settings.UsageStatusLine != "yes")
            {
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
                var btn = new Button { Content = "Connect to Claude Code…", Style = (Style)Resources["Primary"] };
                btn.Click += (_, _) => _connect();
                DockPanel.SetDock(btn, Dock.Right);
                row.Children.Add(btn);
                row.Children.Add(Ui.Text("The limits update live once Assistail can read Claude Code's status line. Until then they come only from your chats with the buddy.", muted: true, wrap: true, size: 12.5));
                _limits.Children.Add(row);
            }
        }

        // ------------------------------------------------------------------ transcripts

        private async Task ScanAsync()
        {
            if (_scanning) return;
            _scanning = true;
            try
            {
                var all = await Task.Run(TranscriptReader.Scan);
                if (_cts.IsCancellationRequested) return;
                _all = all;
                BuildStats();
                BuildSessions();
                BuildBottom();
            }
            catch (Exception ex)
            {
                App.Log("Usage: transcript scan failed: " + ex);
                _stats.Children.Clear();
                _stats.Children.Add(Ui.Text("Couldn't read the Claude Code sessions: " + ex.Message, muted: true, wrap: true));
            }
            finally { _scanning = false; }
        }

        private void BuildStats()
        {
            _stats.Children.Clear();
            var t = UsageTotals.From(_all);
            var live = _store.Current.Sessions.Count(x => DateTime.Now - x.UpdatedAt < TimeSpan.FromMinutes(15));
            var k = Columns(1, 1, 1, 1);
            k.Margin = new Thickness(0, 6, 0, 0);
            var busiest = t.PerDay.OrderByDescending(x => x.Value).FirstOrDefault();
            AddKpi(k, 0, "TOKENS, 30 DAYS", Ui.Tokens(t.Tokens), t.Tokens > 0 ? $"{100.0 * t.CacheRead / t.Tokens:0}% read from cache" : "");
            AddKpi(k, 1, "SESSIONS", Groups().Count.ToString(), live > 0 ? $"{live} active now" : "none active now");
            AddKpi(k, 2, "BUSIEST DAY", busiest.Value > 0 ? busiest.Key.ToString("MMM d", CultureInfo.CurrentCulture) : "–", busiest.Value > 0 ? Ui.Tokens(busiest.Value) + " tokens" : "");
            AddKpi(k, 3, "MOST USED MODEL", t.TopModel.Length > 0 ? t.TopModel : "–", "by tokens");
            _stats.Children.Add(k);

            var chart = Tile("TOKENS PER DAY, LAST 30 DAYS");
            chart.Add(Chart(t.PerDay));
            chart.Panel.Margin = new Thickness(0);
            var holder = chart.Border;
            holder.Margin = new Thickness(0, 10, 0, 0);
            _stats.Children.Add(holder);
        }

        private static FrameworkElement Chart(Dictionary<DateTime, long> perDay)
        {
            var canvas = new Canvas { Height = 170, Margin = new Thickness(0, 6, 0, 0), Background = Brushes.Transparent };
            canvas.SizeChanged += (_, _) => DrawChart(canvas, perDay);
            return canvas;
        }

        private static void DrawChart(Canvas c, Dictionary<DateTime, long> perDay)
        {
            c.Children.Clear();
            double W = c.ActualWidth, H = c.ActualHeight, L = 40, B = 20;
            if (W < 100) return;
            var days = Enumerable.Range(0, 30).Select(i => DateTime.Today.AddDays(i - 29)).ToList();
            long max = Math.Max(1, perDay.Values.DefaultIfEmpty(0).Max());
            double nice = NiceMax(max);
            for (int g = 0; g <= 4; g++)
            {
                double y = H - B - (H - B - 6) * g / 4;
                c.Children.Add(new Line { X1 = L, X2 = W, Y1 = y, Y2 = y, Stroke = Ui.Track, StrokeThickness = 1 });
                var lab = new TextBlock { Text = Ui.Tokens(nice * g / 4), Foreground = Ui.Muted, FontSize = 11, Width = L - 6, TextAlignment = TextAlignment.Right };
                Canvas.SetLeft(lab, 0); Canvas.SetTop(lab, y - 8);
                c.Children.Add(lab);
            }
            double bw = (W - L) / days.Count;
            for (int i = 0; i < days.Count; i++)
            {
                long v = perDay.GetValueOrDefault(days[i]);
                double h = (H - B - 6) * v / nice;
                double x = L + i * bw + 1.5;
                var hit = new Rectangle { Width = bw, Height = H - B, Fill = Brushes.Transparent,
                                          ToolTip = Tip($"{days[i]:ddd, MMM d}: {(v > 0 ? Ui.Tokens(v) + " tokens" : "no use")}") };
                Canvas.SetLeft(hit, L + i * bw); Canvas.SetTop(hit, 0);
                if (h > 0.5)
                {
                    var bar = new Rectangle { Width = Math.Max(2, bw - 3), Height = h, Fill = Ui.Series, RadiusX = 3, RadiusY = 3, IsHitTestVisible = false };
                    Canvas.SetLeft(bar, x); Canvas.SetTop(bar, H - B - h);
                    c.Children.Add(bar);
                }
                hit.MouseEnter += (_, _) => { if (_hot != null) _hot.Fill = Brushes.Transparent; hit.Fill = Ui.Brush("#14FFFFFF"); _hot = hit; };
                hit.MouseLeave += (_, _) => { hit.Fill = Brushes.Transparent; if (_hot == hit) _hot = null; };
                c.Children.Add(hit);
                if (i % 5 == 0)
                {
                    var lab = new TextBlock { Text = days[i].ToString("MMM d", CultureInfo.CurrentCulture), Foreground = Ui.Muted, FontSize = 11 };
                    Canvas.SetLeft(lab, x); Canvas.SetTop(lab, H - B + 3);
                    c.Children.Add(lab);
                }
            }
        }

        private static double NiceMax(long max)
        {
            double p = Math.Pow(10, Math.Floor(Math.Log10(max)));
            foreach (var m in new[] { 1, 2, 2.5, 4, 5, 8, 10 }) if (m * p >= max) return m * p;
            return 10 * p;
        }

        // ------------------------------------------------------------------ sessions accordion

        private sealed record Group(string Id, SessionStats Main, List<SessionStats> Parts)
        {
            public DateTime Last => Parts.Max(p => p.Last);
            public long Total => Parts.Sum(p => p.Total);
        }

        /// <summary>Claude Code sessions (a session's subagents folded in), newest first; chats with the buddy left out.</summary>
        private List<Group> Groups() =>
            _all.Where(s => s.SessionId.Length > 0).GroupBy(s => s.SessionId)
                .Select(g => new Group(g.Key, g.FirstOrDefault(x => !x.Subagent) ?? g.First(), g.ToList()))
                .Where(g => !g.Main.Subagent && g.Main.Replies > 0 && !TranscriptReader.IsAssistailChat(g.Main))
                .OrderByDescending(g => g.Last).ToList();

        private void BuildSessions()
        {
            _sessions.Children.Clear();
            var groups = Groups();
            var head = Ui.Text($"ALL SESSIONS ({groups.Count}) · click a row", muted: true, size: 12);
            head.FontWeight = FontWeights.SemiBold;
            head.Margin = new Thickness(2, 16, 0, 6);
            _sessions.Children.Add(head);

            var list = new StackPanel();
            var frame = new Border { BorderBrush = Ui.Track, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = list, ClipToBounds = true };
            list.Children.Add(RowGrid(new UIElement[] { new TextBlock(), Head("Project · session"), Head("Last active"), Head("Model"), Head("Context"), Head("Tokens") }, header: true));
            var live = _store.Current.Sessions.ToDictionary(x => x.Id, x => x);
            foreach (var g in _showAll ? groups : groups.Take(25))
                AddSession(list, g, live.GetValueOrDefault(g.Id));
            _sessions.Children.Add(frame);
            if (!_showAll && groups.Count > 25)
            {
                var more = new Button { Content = $"Show all {groups.Count}", Style = (Style)Resources["Flat"], Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                more.Click += (_, _) => { _showAll = true; BuildSessions(); };
                _sessions.Children.Add(more);
            }
        }

        private static TextBlock Head(string t) => new() { Text = t, Foreground = Ui.Muted, FontSize = 12, FontWeight = FontWeights.SemiBold };

        private static Grid RowGrid(UIElement[] cells, bool header = false)
        {
            var g = new Grid { Margin = new Thickness(12, header ? 8 : 9, 12, header ? 8 : 9) };
            foreach (var w in new[] { 22.0, -1.7, -1.0, -0.8, -1.3, -0.6 })
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w > 0 ? new GridLength(w) : new GridLength(-w, GridUnitType.Star) });
            for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); if (cells[i] is FrameworkElement fe && i > 0) fe.Margin = new Thickness(0, 0, 10, 0); g.Children.Add(cells[i]); }
            return g;
        }

        private void AddSession(StackPanel list, Group g, LiveSession? live)
        {
            var s = g.Main;
            string folder = s.Cwd.Length > 0 ? System.IO.Path.GetFileName(s.Cwd.TrimEnd('\\', '/')) : "?";
            string name = s.Title.Length > 0 ? s.Title : s.FirstPrompt.Length > 0 ? "“" + s.FirstPrompt + "”" : "";
            var title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            title.Inlines.Add(new System.Windows.Documents.Run(folder) { FontWeight = FontWeights.SemiBold, Foreground = Ui.Fg });
            if (name.Length > 0) title.Inlines.Add(new System.Windows.Documents.Run("  " + name) { Foreground = Ui.Muted });
            title.ToolTip = s.Cwd + (name.Length > 0 ? "\n" + name : "");

            bool isLive = live != null && DateTime.Now - live.UpdatedAt < TimeSpan.FromMinutes(15);
            var when = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (isLive) when.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = Ui.Brush(BowlArt.Good), Margin = new Thickness(0, 0, 6, 0) });
            when.Children.Add(Ui.Text(When(g.Last)));

            FrameworkElement ctx;
            if (live?.ContextPct is double pct)
            {
                var step = UsageSnapshot.StepOf(pct);
                var cg = new Grid();
                cg.ColumnDefinitions.Add(new ColumnDefinition());
                cg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var m = Ui.Meter(pct, Ui.Color(step), 8);
                m.VerticalAlignment = VerticalAlignment.Center;
                cg.Children.Add(m);
                var lab = Ui.Text($"{pct:0}%", size: 12.5); lab.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(lab, 1);
                cg.Children.Add(lab);
                cg.ToolTip = "Of the point where Claude Code auto-compacts";
                ctx = cg;
            }
            else ctx = Ui.Text(s.LastContext > 0 ? Ui.Tokens(s.LastContext) + " last" : "–", muted: true, size: 12.5);

            var chev = new TextBlock { Text = "▶", Foreground = Ui.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5) };
            var row = RowGrid(new UIElement[] { chev, title, when, Ui.Text(UsageTotals.Pretty(s.Model), size: 13), ctx, Ui.Text(Ui.Tokens(g.Total), size: 13) });
            var rowBorder = new Border { Child = row, BorderBrush = Ui.Track, BorderThickness = new Thickness(0, 1, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var details = new Border { Background = Ui.Brush("#22211F"), BorderBrush = Ui.Track, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(44, 10, 16, 14) };
            void Toggle(bool open)
            {
                details.Child = open ? Details(g, live) : null;
                details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                chev.RenderTransform = new RotateTransform(open ? 90 : 0);
            }
            Toggle(_open.Contains(g.Id));
            rowBorder.MouseEnter += (_, _) => rowBorder.Background = Ui.Panel;
            rowBorder.MouseLeave += (_, _) => rowBorder.Background = Brushes.Transparent;
            rowBorder.MouseLeftButtonUp += (_, _) => { bool o = !_open.Remove(g.Id); if (o) _open.Add(g.Id); Toggle(o); };
            list.Children.Add(rowBorder);
            list.Children.Add(details);
        }

        private static string When(DateTime t) =>
            DateTime.Now - t < TimeSpan.FromMinutes(2) ? "now"
            : t.Date == DateTime.Today ? Ui.Ago(t)
            : t.Date == DateTime.Today.AddDays(-1) ? "yesterday"
            : t.ToString("MMM d", CultureInfo.CurrentCulture);

        private FrameworkElement Details(Group g, LiveSession? live)
        {
            var s = g.Main;
            var grid = Columns(1.2, 1);
            var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            left.Children.Add(Ui.Text("Context per reply", bold: true, size: 13));
            left.Children.Add(Spark(s.Context, live?.ContextSize));
            var dur = s.Last - s.First;
            string meta = $"{s.Replies} replies · {(dur.TotalHours >= 1 ? $"{(int)dur.TotalHours} h {dur.Minutes} min" : $"{Math.Max(1, (int)dur.TotalMinutes)} min")}";
            if (s.Compactions > 0) meta += $" · compacted {s.Compactions}×";
            long ctxIn = s.Input + s.CacheWrite + s.CacheRead;
            if (ctxIn > 0) meta += $" · {100.0 * s.CacheRead / ctxIn:0}% from cache";
            int subs = g.Parts.Count(p => p.Subagent);
            if (subs > 0) meta += $" · {subs} subagent{(subs == 1 ? "" : "s")}";
            left.Children.Add(Ui.Text(meta, muted: true, wrap: true, size: 12.5));
            Put(grid, left, 0);

            var right = new StackPanel();
            long inp = g.Parts.Sum(p => p.Input), outp = g.Parts.Sum(p => p.Output), cw = g.Parts.Sum(p => p.CacheWrite), cr = g.Parts.Sum(p => p.CacheRead);
            var table = Columns(1, 1, 1, 1);
            void Cell(int col, int row, string text, bool muted)
            {
                while (table.RowDefinitions.Count <= row) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var t = Ui.Text(text, muted: muted, size: 13); t.Margin = new Thickness(0, 2, 8, 2);
                Grid.SetColumn(t, col); Grid.SetRow(t, row); table.Children.Add(t);
            }
            Cell(0, 0, "Input", true); Cell(1, 0, Ui.Tokens(inp), false); Cell(2, 0, "Output", true); Cell(3, 0, Ui.Tokens(outp), false);
            Cell(0, 1, "Cache write", true); Cell(1, 1, Ui.Tokens(cw), false); Cell(2, 1, "Cache read", true); Cell(3, 1, Ui.Tokens(cr), false);
            right.Children.Add(table);
            var tools = g.Parts.SelectMany(p => p.Tools).GroupBy(x => x.Key).Select(x => (x.Key, N: x.Sum(y => y.Value))).OrderByDescending(x => x.N).Take(4).ToList();
            if (tools.Count > 0) right.Children.Add(Ui.Text("Tools: " + string.Join(" · ", tools.Select(x => $"{x.Key} {x.N}")), muted: true, wrap: true, size: 12.5));
            var models = g.Parts.SelectMany(p => p.Models).Distinct().Select(UsageTotals.Pretty).ToList();
            if (models.Count > 1) right.Children.Add(Ui.Text("Models: " + string.Join(", ", models), muted: true, wrap: true, size: 12.5));
            var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var resume = new Button { Content = "Resume in terminal", Style = (Style)Resources["Primary"], Margin = new Thickness(0, 0, 6, 0) };
            resume.Click += (_, _) => Launcher.OpenClaudeCode(s.Cwd, g.Id);
            buttons.Children.Add(resume);
            if (System.IO.Directory.Exists(s.Cwd))
            {
                var open = new Button { Content = "Open folder", Style = (Style)Resources["Flat"] };
                open.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(s.Cwd) { UseShellExecute = true });
                buttons.Children.Add(open);
            }
            right.Children.Add(buttons);
            Put(grid, right, 1);
            return grid;
        }

        /// <summary>Context size per reply; a dashed line at the session's window size when known.</summary>
        private static FrameworkElement Spark(List<long> pts, double? window)
        {
            var c = new Canvas { Height = 64, Margin = new Thickness(0, 6, 0, 6), Background = Brushes.Transparent };
            c.SizeChanged += (_, _) =>
            {
                c.Children.Clear();
                double W = c.ActualWidth, H = c.ActualHeight;
                if (W < 20 || pts.Count == 0) return;
                double max = Math.Max(window ?? 0, pts.Max()) * 1.05;
                if (window is double w && w > 0)
                {
                    double y = H - H * w / max;
                    c.Children.Add(new Line { X1 = 0, X2 = W, Y1 = y, Y2 = y, Stroke = Ui.Faint, StrokeDashArray = new DoubleCollection { 4, 3 } });
                }
                var line = new Polyline { Stroke = Ui.Series, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
                for (int i = 0; i < pts.Count; i++)
                    line.Points.Add(new Point(pts.Count == 1 ? W / 2 : W * i / (pts.Count - 1), H - H * pts[i] / max));
                c.Children.Add(line);
                c.ToolTip = $"Last {Ui.Tokens(pts[^1])} · highest {Ui.Tokens(pts.Max())}" + (window is double ww ? $" · window {Ui.Tokens(ww)}" : "");
            };
            return c;
        }

        // ------------------------------------------------------------------ suggestions + tips

        private bool _tipsAsked;

        private void BuildBottom()
        {
            _bottom.Children.Clear();
            var grid = Columns(1, 1);
            grid.Margin = new Thickness(0, 16, 0, 0);

            var sug = Tile("SUGGESTIONS FOR YOU");
            foreach (var i in Insights.Suggestions(_all)) sug.Add(Item(i, null));
            Put(grid, sug.Border, 0);
            sug.Border.Margin = new Thickness(0, 0, 6, 0);

            var tips = Tile("TIPS: THINGS YOU HAVEN'T TRIED");
            var used = UsageTotals.From(_all).Features;
            var hidden = new HashSet<string>(_settings.UsageHiddenTips);
            var list = Insights.CachedChangelogTips().Where(t => t.Id == null || !hidden.Contains(t.Id)).ToList();
            list.AddRange(Insights.BuiltinTips(used, hidden));
            foreach (var t in list.Take(4)) tips.Add(Item(t, t.Id));
            if (list.Count == 0) tips.Add(Ui.Text("You've tried everything on our list. 🎉", muted: true, wrap: true));
            Put(grid, tips.Border, 1);
            tips.Border.Margin = new Thickness(6, 0, 0, 0);
            _bottom.Children.Add(grid);

            if (!_tipsAsked && _tipsOnline() && Insights.ChangelogTipsDue())
            {
                _tipsAsked = true;
                _ = RefreshTipsAsync(used);
            }
        }

        private async Task RefreshTipsAsync(HashSet<string> used)
        {
            var got = await Insights.RefreshChangelogTipsAsync(used, "haiku", _cts.Token);
            if (got != null && IsLoaded) BuildBottom();
        }

        private FrameworkElement Item(Insight i, string? hideId)
        {
            var p = new StackPanel();
            var title = Ui.Text(i.Title, bold: true, wrap: true, size: 13.5);
            if (hideId != null)
            {
                var hide = new TextBlock { Text = "Hide", FontSize = 12, Foreground = Ui.Faint, Cursor = Cursors.Hand, Margin = new Thickness(10, 1, 0, 0),
                                           VerticalAlignment = VerticalAlignment.Top, ToolTip = "Don't show this tip again" };
                hide.MouseEnter += (_, _) => { hide.Foreground = Ui.Fg; hide.TextDecorations = TextDecorations.Underline; };
                hide.MouseLeave += (_, _) => { hide.Foreground = Ui.Faint; hide.TextDecorations = null; };
                hide.MouseLeftButtonUp += (_, _) => { _settings.UsageHiddenTips.Add(hideId); _settings.Save(); CloseTips(); BuildBottom(); };
                var head = new DockPanel();
                DockPanel.SetDock(hide, Dock.Right);
                head.Children.Add(hide);
                head.Children.Add(title);
                p.Children.Add(head);
            }
            else p.Children.Add(title);
            if (i.How != null) p.Children.Add(Ui.Text(i.How, wrap: true, size: 12.5));
            p.Children.Add(Ui.Text(i.Why, muted: true, wrap: true, size: 12));
            return new Border { Background = Ui.Panel2, CornerRadius = new CornerRadius(8), Padding = new Thickness(11, 8, 11, 8), Margin = new Thickness(0, 8, 0, 0), Child = p };
        }

        // ------------------------------------------------------------------ layout helpers

        private sealed class TileParts
        {
            public Border Border = null!;
            public StackPanel Panel = null!;
            public void Add(UIElement e) => Panel.Children.Add(e);
        }

        private static TileParts Tile(string label)
        {
            var panel = new StackPanel();
            var l = Ui.Text(label, muted: true, size: 12);
            l.FontWeight = FontWeights.SemiBold;
            panel.Children.Add(l);
            var border = new Border { Background = Ui.Brush("#2A2927"), BorderBrush = Ui.Track, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                                      Padding = new Thickness(14, 11, 14, 12), Child = panel };
            return new TileParts { Border = border, Panel = panel };
        }

        private static TextBlock Big(string text, double size = 30) =>
            new() { Text = text, FontSize = size, FontWeight = FontWeights.Bold, Foreground = Ui.Fg, Margin = new Thickness(0, 2, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis };

        private static Grid Columns(params double[] stars)
        {
            var g = new Grid();
            foreach (var s in stars) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(s, GridUnitType.Star) });
            return g;
        }

        private static void Put(Grid g, UIElement e, int col)
        {
            // Tiles are passed as their panel: put the tile's border in the grid.
            if (e is StackPanel sp && sp.Parent is Border b) e = b;
            Grid.SetColumn(e, col);
            if (e is FrameworkElement fe && col > 0 && fe.Margin == default) fe.Margin = new Thickness(10, 0, 0, 0);
            g.Children.Add(e);
        }

        private static void AddKpi(Grid g, int col, string label, string big, string small)
        {
            var t = Tile(label);
            t.Add(Big(big, 22));
            if (small.Length > 0) t.Add(Ui.Text(small, muted: true, size: 12.5));
            Put(g, t.Border, col);
        }
    }
}
