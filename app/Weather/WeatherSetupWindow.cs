using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Assistail.Usage;

namespace Assistail.Weather
{
    /// <summary>
    /// B7: the consent screen and place picker. Says what is sent, to whom and how often, then (L1) offers the town guessed
    /// from the Windows time zone ("Is it London?") or (L2) a search by name. The search sends only the typed name.
    /// <see cref="Chosen"/> is set when the user picks a place; closing without one means "not now".
    /// </summary>
    public sealed class WeatherSetupWindow : Window
    {
        private readonly TextBox _box;
        private readonly ListBox _results = new() { MaxHeight = 170, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        private readonly TextBlock _status;
        private readonly Button _use;
        private readonly string? _country;

        public WeatherRules.Place? Chosen { get; private set; }

        public WeatherSetupWindow(bool consentGiven, string? currentPlace)
        {
            Title = "Weather";
            Width = 460;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 14;
            Foreground = Ui.Fg;
            try { Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/assistail.ico")); } catch { }
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Assistail;component/Theme.xaml", UriKind.Relative) });

            var guess = WeatherRules.GuessHere();
            _country = guess?.CountryCode is { Length: 2 } cc ? cc : null;

            var body = new StackPanel { Margin = new Thickness(24, 18, 24, 18) };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var close = new Button { Content = "✕", Style = (Style)Resources["Flat"], Padding = new Thickness(0), ToolTip = "Not now (Esc)" };
            close.Click += (_, _) => Close();
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close);
            head.Children.Add(new TextBlock { Text = consentGiven ? "🌦 Weather: change place" : "🌦 Weather", FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            head.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            body.Children.Add(head);

            if (!consentGiven)
            {
                body.Children.Add(Para("Your buddy can show the weather outside: a blanket when it's cold, an umbrella in the rain, basking in the sun."));
                body.Children.Add(Para("To do that, Assistail asks Open-Meteo.com (a free weather service, no account) for the forecast near you, " +
                                       "every 30 minutes while you're at your PC. It sends only your town's position, rounded to about 10 km. " +
                                       "No name, no account, nothing else. Turning the weather pack off stops it; removing the pack deletes the saved place and forecast.",
                                       muted: true));
            }
            else if (!string.IsNullOrEmpty(currentPlace)) body.Children.Add(Para($"Now: {currentPlace}", muted: true));

            body.Children.Add(new TextBlock { Text = "Where are you?", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) });
            if (guess is { } gu && !consentGiven)
            {
                var yes = new Button { Content = $"Yes, I'm near {gu.City}", Style = (Style)Resources["Primary"], HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
                yes.Click += async (_, _) => await Find(gu.City, pickFirst: true);
                body.Children.Add(new TextBlock { Text = $"Your clock says {gu.City}. Is that right?", Margin = new Thickness(0, 0, 0, 6) });
                body.Children.Add(yes);
                body.Children.Add(new TextBlock { Text = "Or type your town:", Foreground = Ui.Muted, Margin = new Thickness(0, 4, 0, 4) });
            }

            _box = new TextBox { Style = (Style)Resources["Box"], Text = consentGiven ? "" : guess?.City ?? "", MinWidth = 260 };
            _box.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await Find(_box.Text, pickFirst: false); };
            var search = new Button { Content = "Search", Style = (Style)Resources["Flat"], Margin = new Thickness(8, 0, 0, 0) };
            search.Click += async (_, _) => await Find(_box.Text, pickFirst: false);
            var row = new DockPanel();
            DockPanel.SetDock(search, Dock.Right);
            row.Children.Add(search);
            row.Children.Add(_box);
            body.Children.Add(row);

            _results.Background = Ui.Panel2; _results.Foreground = Ui.Fg; _results.BorderThickness = new Thickness(0);
            _results.MouseDoubleClick += (_, _) => UseSelected();
            _results.SelectionChanged += (_, _) => _use!.IsEnabled = _results.SelectedItem != null;
            body.Children.Add(_results);

            _status = new TextBlock { Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 12.5 };
            body.Children.Add(_status);

            var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            _use = new Button { Content = consentGiven ? "Use this place" : "Turn on the weather", Style = (Style)Resources["Primary"], IsEnabled = false };
            _use.Click += (_, _) => UseSelected();
            DockPanel.SetDock(_use, Dock.Right);
            foot.Children.Add(_use);
            var credit = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            var link = new Hyperlink(new Run("Weather data by Open-Meteo.com")) { NavigateUri = new Uri("https://open-meteo.com/"), Foreground = Ui.Muted };
            link.RequestNavigate += (_, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { } };
            credit.Inlines.Add(link);
            foot.Children.Add(credit);
            body.Children.Add(foot);

            Content = new Border
            {
                Margin = new Thickness(12), CornerRadius = new CornerRadius(14), Background = Ui.Brush("#262624"),
                BorderBrush = Ui.Brush("#3D3C38"), BorderThickness = new Thickness(1), Child = body,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45 },
            };
            KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
            Loaded += (_, _) => { if (consentGiven) _box.Focus(); };
        }

        private static TextBlock Para(string text, bool muted = false) => new()
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
            Foreground = muted ? Ui.Muted : Ui.Fg, FontSize = muted ? 13 : 14,
        };

        private async System.Threading.Tasks.Task Find(string name, bool pickFirst)
        {
            name = name.Trim();
            if (name.Length < 2) { _status.Text = "Type at least two letters of your town."; return; }
            _status.Text = "Looking it up…";
            IsEnabled = false;
            var found = await WeatherService.Search(name, _country);
            // Nothing in this country (travelling, or a VPN'd region)? Try worldwide.
            if (found is { Count: 0 } && _country != null) found = await WeatherService.Search(name, null);
            IsEnabled = true;
            if (found == null) { _status.Text = "Couldn't reach Open-Meteo. Check your connection and try again."; return; }
            if (found.Count == 0) { _status.Text = $"No town called \"{name}\" found. Try a nearby bigger town."; return; }
            if (pickFirst) { Chosen = found[0]; DialogResult = true; return; }
            _results.ItemsSource = found.Select(p => new ListBoxItem { Content = p.Display, Tag = p, Padding = new Thickness(8, 4, 8, 4) }).ToList();
            _results.Visibility = Visibility.Visible;
            _results.SelectedIndex = 0;
            _status.Text = found.Count == 1 ? "Found it. Click the button to use it." : "Pick yours from the list.";
        }

        private void UseSelected()
        {
            if (_results.SelectedItem is ListBoxItem { Tag: WeatherRules.Place p }) { Chosen = p; DialogResult = true; }
        }
    }
}
