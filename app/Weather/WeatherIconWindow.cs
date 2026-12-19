using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Assistail.Weather
{
    /// <summary>
    /// B7: the weather icon floating beside the buddy at head height, up and to his right (never
    /// on his head), bobbing gently. Its own small layered window, like the usage bowl; it follows his saved spot. The
    /// cloud cluster (C2) is three clouds, each bobbing on its own. Hover shows the weather card, a click asks him for the
    /// forecast.
    /// </summary>
    public sealed class WeatherIconWindow : IDisposable
    {
        private readonly LionWindow _lion;
        private readonly LayeredSurface _win;
        private readonly DispatcherTimer _tick, _hover;
        private readonly IntPtr _hand = Native.LoadCursor(IntPtr.Zero, 32649);
        private static readonly Dictionary<string, Bitmap> Art = new();

        private WeatherIcon _icon = WeatherIcon.None;
        private bool _shown, _tracking, _hovering, _paused;
        private int _alpha;            // 0..255, fades in and out
        private WeatherIcon _fadeTo = WeatherIcon.None;
        private readonly DateTime _t0 = DateTime.Now;

        public event Action? Clicked;
        public event Action? MenuRequested;
        public event Action<bool>? Hover;

        public WeatherIconWindow(LionWindow lion)
        {
            _lion = lion;
            _win = new LayeredSurface("AssistailWeather", WndProc);
            _tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };   // a slow bob: redrawn only when it moves a whole pixel
            _tick.Tick += (_, _) => Step();
            _hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _hover.Tick += (_, _) => { _hover.Stop(); if (_tracking) { _hovering = true; Hover?.Invoke(true); } };
            _lion.SpotChanged += Step;
        }

        public System.Drawing.Rectangle BoundsPx => new(_pos.X, _pos.Y, _win.Width, _win.Height);
        public bool IsShown => _shown;
        private (int X, int Y) _pos;

        /// <summary>Shows <paramref name="icon"/> (None hides it), fading over from the old one.</summary>
        public void Set(WeatherIcon icon)
        {
            if (icon == _fadeTo) return;
            _fadeTo = icon;
            if (!_tick.IsEnabled && !_paused) _tick.Start();
            Step();
        }

        /// <summary>The PC is locked or the screen is off: stop bobbing (no wake-ups).</summary>
        public void SetPaused(bool paused)
        {
            _paused = paused;
            if (paused) _tick.Stop(); else if (_fadeTo != WeatherIcon.None || _shown) _tick.Start();
        }

        private void Step()
        {
            var spot = _lion.Spot;
            // Fade: out to the old icon's end, swap, back in.
            if (_icon != _fadeTo) { _alpha -= 60; if (_alpha <= 0) { _alpha = 0; _icon = _fadeTo; } }
            else if (_icon != WeatherIcon.None && _alpha < 255) _alpha = Math.Min(255, _alpha + 40);

            if (_icon == WeatherIcon.None || !spot.Visible)
            {
                if (_shown) { _win.Hide(); _shown = false; if (_hovering) { _hovering = false; Hover?.Invoke(false); } }
                if (_icon == _fadeTo && (_icon == WeatherIcon.None || !spot.Visible)) _tick.Stop();
                return;
            }

            // Size: about a third of his frame; the cloud cluster is wider.
            int s = Math.Max(24, (int)Math.Round(0.36 * spot.Px));
            bool cluster = _icon == WeatherIcon.Clouds;
            int w = cluster ? (int)(s * 1.55) : s, h = s + (int)(8 * spot.Scale);
            double t = (DateTime.Now - _t0).TotalSeconds;
            var layers = Layers(s, t, spot.Scale);
            var sig = (_icon, s, w, h, layers.Length > 0 ? layers[0].Y : 0, layers.Length > 1 ? layers[1].Y : 0, layers.Length > 2 ? layers[2].Y : 0);
            bool redraw = sig != _drawn || _win.Width != w || _win.Height != h;
            if (redraw)
            {
                _drawn = sig;
                _win.EnsureSize(w, h);
                Array.Clear(_win.Buffer);
                foreach (var l in layers) Over(_win.Buffer, w, h, Scaled(l.Name, l.Size), l.X, l.Y);
            }

            // Up and to his right, beside his head (as in the approved mockup); on his left only when there's no room on the right.
            double dx = 0.41 * spot.Px + (cluster ? 0.1 * spot.Px : 0);
            bool left = spot.CenterPx + dx + w / 2.0 > spot.GroundRight;
            double cx = spot.CenterPx + (left ? -dx : dx);
            double cy = spot.GroundY - 0.95 * spot.Px;
            var pos = ((int)Math.Round(cx - w / 2.0), (int)Math.Round(cy - h / 2.0));
            if (!redraw && pos == _pos && _alpha == _pushedAlpha && _shown) return;   // nothing moved: no work at all
            _pos = pos;
            _pushedAlpha = _alpha;
            _win.Push(_pos.X, _pos.Y, (byte)_alpha);
            if (!_shown) { _win.Show(); _shown = true; }
            Native.SetWindowPos(_win.Hwnd, spot.Hwnd, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        private (WeatherIcon, int, int, int, int, int, int) _drawn;
        private int _pushedAlpha = -1;
        private static readonly Dictionary<(string, int), (uint[] Px, int W)> ScaledArt = new();

        /// <summary>What to draw where: one icon, or (C2) three clouds each bobbing on its own. Whole pixels only.</summary>
        private (string Name, int Size, int X, int Y)[] Layers(int s, double t, double scale)
        {
            double amp = 3 * scale;
            int Bob(double phase, double period = 3.4) => (int)Math.Round(Math.Sin((t + phase) * Math.Tau / period) * amp + amp);
            if (_icon == WeatherIcon.Clouds)
                return new[]
                {
                    ("cloud_b", (int)(s * 0.82), 0, Bob(0.0) + (int)(s * 0.05)),
                    ("cloud_a", (int)(s * 0.7), (int)(s * 0.62), Bob(1.3, 3.9)),
                    ("cloud_c", (int)(s * 0.78), (int)(s * 0.38), Bob(2.1, 4.4) + (int)(s * 0.3)),
                };
            return new[] { (ArtName(_icon), s, 0, Bob(0)) };
        }

        /// <summary>An icon scaled to <paramref name="size"/> px once (premultiplied BGRA), then reused.</summary>
        private static (uint[] Px, int W) Scaled(string name, int size)
        {
            if (ScaledArt.TryGetValue((name, size), out var c)) return c;
            if (ScaledArt.Count > 24) ScaledArt.Clear();   // sizes change only with DPI or the buddy's size
            using var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(Load(name), new Rectangle(0, 0, size, size));
            }
            var px = new uint[size * size];
            var data = bmp.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try { for (int y = 0; y < size; y++) Marshal.Copy(data.Scan0 + y * data.Stride, (int[])(object)px, y * size, size); }
            finally { bmp.UnlockBits(data); }
            return ScaledArt[(name, size)] = (px, size);
        }

        /// <summary>Premultiplied "over" of <paramref name="src"/> into the buffer at (x, y).</summary>
        private static void Over(uint[] dst, int dw, int dh, (uint[] Px, int W) src, int x0, int y0)
        {
            int sw = src.W;
            for (int y = 0; y < sw; y++)
            {
                int dy = y0 + y;
                if (dy < 0 || dy >= dh) continue;
                for (int x = 0; x < sw; x++)
                {
                    int dx = x0 + x;
                    if (dx < 0 || dx >= dw) continue;
                    uint s = src.Px[y * sw + x];
                    uint a = s >> 24;
                    if (a == 0) continue;
                    ref uint d = ref dst[dy * dw + dx];
                    if (a == 255 || d == 0) { d = s; continue; }
                    uint k = 255 - a;
                    uint c0 = (d & 0xFF) * k / 255, c1 = ((d >> 8) & 0xFF) * k / 255,
                         c2 = ((d >> 16) & 0xFF) * k / 255, c3 = (d >> 24) * k / 255;
                    d = s + (c0 | (c1 << 8) | (c2 << 16) | (c3 << 24));
                }
            }
        }

        private static string ArtName(WeatherIcon i) => i switch
        {
            WeatherIcon.Sun => "sun",
            WeatherIcon.Partly => "partly",
            WeatherIcon.RainCloud => "raincloud",
            WeatherIcon.SnowCloud => "snowcloud",
            WeatherIcon.Moon => "moon",
            WeatherIcon.Rainbow => "rainbow",
            _ => "cloud_a",
        };

        /// <summary>A shared icon from the app's resources (assets\weather).</summary>
        public static Bitmap Load(string name)
        {
            if (Art.TryGetValue(name, out var b)) return b;
            try
            {
                var res = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/weather/{name}.png"));
                using var src = new Bitmap(res!.Stream);
                b = new Bitmap(src);   // a copy, so the stream can close
            }
            catch (Exception ex)
            {
                App.Log($"Weather icon {name} missing: {ex.Message}");
                b = new Bitmap(1, 1);
            }
            return Art[name] = b;
        }

        // ------------------------------------------------------------------ mouse

        private const int WM_SETCURSOR = 0x20, WM_MOUSEMOVE = 0x200, WM_LBUTTONUP = 0x202, WM_RBUTTONUP = 0x205,
                          WM_MOUSELEAVE = 0x2A3, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch (msg)
            {
                case WM_MOUSEACTIVATE: handled = true; return new IntPtr(MA_NOACTIVATE);
                case WM_SETCURSOR: Native.SetCursor(_hand); handled = true; return new IntPtr(1);
                case WM_MOUSEMOVE:
                    if (!_tracking)
                    {
                        var tme = new Native.TRACKMOUSEEVENT { cbSize = Marshal.SizeOf<Native.TRACKMOUSEEVENT>(), dwFlags = Native.TME_LEAVE, hwndTrack = hwnd };
                        _tracking = Native.TrackMouseEvent(ref tme);
                        _hover.Stop(); _hover.Start();
                    }
                    break;
                case WM_MOUSELEAVE:
                    _tracking = false;
                    _hover.Stop();
                    if (_hovering) { _hovering = false; Hover?.Invoke(false); }
                    break;
                case WM_LBUTTONUP:
                    _hover.Stop();
                    if (_hovering) { _hovering = false; Hover?.Invoke(false); }
                    Clicked?.Invoke();
                    handled = true;
                    break;
                case WM_RBUTTONUP:
                    Native.SetForegroundWindow(hwnd);
                    MenuRequested?.Invoke();
                    handled = true;
                    break;
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            _lion.SpotChanged -= Step;
            _tick.Stop(); _hover.Stop();
            _win.Dispose();
        }
    }
}
