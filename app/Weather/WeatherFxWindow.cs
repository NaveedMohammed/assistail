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
    /// B7: what falls around the buddy: rain, snow, a thunder flash, or a low mist, in a soft patch about 3× his width
    /// centred on him (approved 2026-12-18, <c>design/weather-desk.html</c>). The rain fades in from above and thins toward
    /// the sides; drops stop on the umbrella's canopy (its outline comes from the animation's manifest), drips swell on the
    /// canopy's edges and fall, everything splashes on the taskbar edge, and snow leaves a thin drift that melts afterwards.
    /// A click-through layered window just below him; it runs only while there's something to draw (rain and snow during
    /// weather moments; the fog's mist slowly).
    /// </summary>
    public sealed class WeatherFxWindow : IDisposable
    {
        private readonly LionWindow _lion;
        private readonly LayeredSurface _win;
        private readonly DispatcherTimer _timer;
        private readonly Random _rng = new();
        private readonly List<Drop> _drops = new();
        private readonly Drip[] _drips = { new(0), new(1), new(2) };
        private WeatherFx _fx = WeatherFx.None;
        private DateTime _until = DateTime.MinValue, _last = DateTime.Now, _nextFlash = DateTime.MaxValue;
        private double _on;          // 0..1: how much weather (fades in and out)
        private double _drift;       // 0..1: the snow drift on the taskbar edge
        private double _flash;       // 0..1: the thunder flash
        private double _t;
        private Bitmap? _bmp;
        private double _leaving = 1;   // < 1: fading out what's in the air after the weather changed
        private (int, int) _mistSig;
        private int _mistSlide;
        private (int, int) _mistPos;

        private sealed class Drop { public double X, Y, Vy, Phase, R, Splash; public bool Snow; }
        private sealed class Drip { public readonly int Spot; public double T = -0.5, Grow = 0.7; public double? Y; public double Vy, X; public Drip(int s) => Spot = s; }

        public WeatherFxWindow(LionWindow lion)
        {
            _lion = lion;
            _win = new LayeredSurface("AssistailWeatherFx");
            long ex = Native.GetWindowLongPtr(_win.Hwnd, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(_win.Hwnd, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE));
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000.0 / 20) };
            _timer.Tick += (_, _) => Step();
        }

        /// <summary>Rain, thunder or snow for <paramref name="seconds"/> (a weather moment).</summary>
        public void Play(WeatherFx fx, double seconds)
        {
            if (fx is WeatherFx.None or WeatherFx.Mist) return;
            _fx = fx;
            _leaving = 1;
            _until = DateTime.Now.AddSeconds(seconds);
            _nextFlash = fx == WeatherFx.Thunder ? DateTime.Now.AddSeconds(1.5) : DateTime.MaxValue;
            Start();
        }

        /// <summary>The fog's mist on (stays; it takes over from anything still falling) or off.</summary>
        public void SetMist(bool on)
        {
            if (on) { if (_fx != WeatherFx.Mist) { _fx = WeatherFx.Mist; _until = DateTime.MaxValue; _on = 0; Start(); } }
            else if (_fx == WeatherFx.Mist) _until = DateTime.Now;
        }

        /// <summary>The weather changed: whatever is falling stops, and what's still in the air fades out in a second
        /// (slow snowflakes would otherwise keep falling for another ten).</summary>
        public void EndSoon()
        {
            if (_fx is WeatherFx.Rain or WeatherFx.Thunder or WeatherFx.Snow && _until > DateTime.Now) _until = DateTime.Now;
            if (_drops.Count > 0) _leaving = Math.Min(_leaving, 0.999);
        }

        /// <summary>Stops at once (the showcase moved on, the pack went off).</summary>
        public void StopNow()
        {
            _fx = WeatherFx.None; _until = DateTime.MinValue; _on = 0; _drift = 0; _flash = 0; _drops.Clear();
            _timer.Stop();
            _win.Hide();
        }

        private bool _paused;
        public void SetPaused(bool paused) { _paused = paused; if (paused) _timer.Stop(); else if (_fx != WeatherFx.None || _drift > 0) Start(); }

        private void Start()
        {
            _last = DateTime.Now;
            // The mist drifts slowly: a low frame rate is plenty (battery).
            _timer.Interval = TimeSpan.FromMilliseconds(_fx == WeatherFx.Mist ? 250 : 1000.0 / 20);
            if (!_paused) _timer.Start();
        }

        private void Step()
        {
            var now = DateTime.Now;
            double dt = Math.Min(0.1, (now - _last).TotalSeconds);
            _last = now;
            _t += dt;
            bool active = now < _until && _fx != WeatherFx.None;
            _on = Math.Clamp(_on + (active ? dt / 0.8 : -dt / 0.8), 0, 1);
            if (!active && _on <= 0 && _drops.Count == 0) _drift = Math.Max(0, _drift - dt / 3);   // the drift melts afterwards
            if (!active && _on <= 0 && _drops.Count == 0 && _drift <= 0)
            {
                _fx = WeatherFx.None;
                _timer.Stop();
                _win.Hide();
                return;
            }

            var spot = _lion.Spot;
            var frame = _lion.CurrentFrame;
            if (!spot.Visible || !frame.Visible) { _win.Hide(); return; }

            // The patch: about 2 frames wide (3× his body), from ~1.4 frames above the ground down to the taskbar edge.
            double px = spot.Px;
            // Only the mist (nothing falling): a low strip by the ground is enough, and much cheaper to draw.
            double tall = _fx == WeatherFx.Mist && _drops.Count == 0 && _drift <= 0 && _flash <= 0 ? 0.42 : 1.42;
            int w = (int)Math.Round(2.1 * px), h = (int)Math.Round(tall * px + 8 * spot.Scale);
            int left = (int)Math.Round(spot.CenterPx - w / 2.0), top = (int)Math.Round(spot.GroundY - tall * px);
            double ground = spot.GroundY - top - 1;
            double cx = w / 2.0, half = w / 2.0 * 0.98, fadeTop = 0.47 * px;
            if (_win.Width != w || _win.Height != h || _bmp == null) { _win.EnsureSize(w, h); _bmp?.Dispose(); _bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb); _mistSig = default; }

            // Steady fog: the mist is painted once and only slides slowly (battery).
            if (tall < 1 && active && _on >= 1)
            {
                int slide = (int)Math.Round(Math.Sin(_t / 3.2) * 0.07 * px);
                bool repaint = _mistSig != (w, h);
                if (repaint)
                {
                    _mistSig = (w, h);
                    using (var g = Graphics.FromImage(_bmp)) { g.Clear(Color.Transparent); g.SmoothingMode = SmoothingMode.AntiAlias; DrawMist(g, w / 2.0, h - 8 * spot.Scale - 1, px, still: true); }
                    var md = _bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                    try { for (int y = 0; y < h; y++) Marshal.Copy(md.Scan0 + y * md.Stride, (int[])(object)_win.Buffer, y * w, w); }
                    finally { _bmp.UnlockBits(md); }
                }
                if (repaint || slide != _mistSlide || !_win.Visible || (left + slide, top) != _mistPos)
                {
                    _mistSlide = slide;
                    _mistPos = (left + slide, top);
                    _win.Push(left + slide, top);
                    if (!_win.Visible) _win.Show();
                    Native.SetWindowPos(_win.Hwnd, spot.Hwnd, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                }
                return;
            }
            _mistSig = default;

            // The umbrella's canopy in patch coordinates (null if he isn't holding it open).
            PointF[]? canopy = null;
            var anim = _lion.AnimOf(frame.State);
            if (anim?.Canopy is { } cp && frame.Frame < cp.Length && cp[frame.Frame].Length > 1)
            {
                var pts = cp[frame.Frame];
                canopy = new PointF[pts.Length];
                for (int i = 0; i < pts.Length; i++)
                {
                    double fx = frame.Flip ? 1 - pts[i][0] : pts[i][0];
                    canopy[i] = new PointF((float)(frame.X + fx * frame.Size - left), (float)(frame.Y + pts[i][1] * frame.Size - top));
                }
                if (frame.Flip) Array.Reverse(canopy);
            }

            Simulate(dt, active, px, cx, half, ground, canopy);

            using (var g = Graphics.FromImage(_bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                double Soft(double x, double y)
                {
                    double v = Math.Clamp((y - 0.03 * px) / fadeTop, 0, 1);
                    double hz = 1 - Math.Pow(Math.Min(1, Math.Abs(x - cx) / half), 2);
                    return v * hz;
                }
                float k = (float)(px / 235.0);    // the mockup was tuned at a 235 px frame
                if (_fx == WeatherFx.Mist || (_fx == WeatherFx.None && _on > 0 && _drops.Count == 0 && _drift <= 0))
                    DrawMist(g, cx, ground, px);
                foreach (var d in _drops)
                {
                    double a = Soft(d.X, d.Y) * _leaving;
                    if (a <= 0.01) continue;
                    if (d.Snow)
                    {
                        double fade = d.Splash > 0 ? 1 - d.Splash / 0.6 : 0.95;
                        using var b = new SolidBrush(Color.FromArgb((int)(255 * Math.Clamp(fade * a, 0, 1)), 255, 255, 255));
                        g.FillEllipse(b, (float)(d.X - d.R), (float)(d.Y - d.R), (float)(2 * d.R), (float)(2 * d.R));
                    }
                    else if (d.Splash <= 0)
                    {
                        using var p = new Pen(Color.FromArgb((int)(190 * a), 0xcf, 0xe0, 0xf2), 1.6f * k);
                        g.DrawLine(p, (float)d.X, (float)(d.Y - 9 * k), (float)(d.X - 1 * k), (float)d.Y);
                    }
                    else
                    {
                        double s = d.Splash / 0.22;
                        using var p = new Pen(Color.FromArgb((int)(200 * (1 - s) * a), 0xdf, 0xea, 0xf6), 1.3f * k);
                        float rx = (float)((2 + 5 * s) * k), ry = (float)((1 + 2 * s) * k);
                        if (rx > 0.5f && ry > 0.3f) g.DrawArc(p, (float)d.X - rx, (float)d.Y - ry, 2 * rx, 2 * ry, 180, 180);
                    }
                }
                foreach (var dr in _drips)
                {
                    if (canopy == null || _fx is not (WeatherFx.Rain or WeatherFx.Thunder)) break;
                    using var b = new SolidBrush(Color.FromArgb((int)(230 * _on), 0xd6, 0xe8, 0xfa));
                    if (dr.Y == null && dr.T > 0)
                    {
                        double s = Math.Min(1, dr.T / dr.Grow);
                        var e = DripSpot(canopy, dr.Spot);
                        float rx = (float)((1.2 + s * 1.6) * k), ry = (float)((1.4 + s * 2.4) * k);
                        g.FillEllipse(b, e.X - rx, e.Y + (float)((1.5 + s * 2) * k) - ry, 2 * rx, 2 * ry);
                    }
                    else if (dr.Y is double y) g.FillEllipse(b, (float)(dr.X - 2 * k), (float)(y - 3.4 * k), 4 * k, 6.8f * k);
                }
                if (_drift > 0)
                {
                    using var b = new SolidBrush(Color.FromArgb((int)(240 * Math.Min(1, _drift * 3)), 0xf7, 0xfb, 0xff));
                    float x0 = (float)(cx - half * 0.7), x1 = (float)(cx + half * 0.7), hh = (float)((1 + 4 * _drift) * k);
                    using var path = new GraphicsPath();
                    path.AddBezier(x0, (float)ground + 1, (float)(cx - half * 0.3), (float)ground - 2 * hh, (float)(cx + half * 0.3), (float)ground - 2 * hh, x1, (float)ground + 1);
                    path.CloseFigure();
                    g.FillPath(b, path);
                }
                if (_flash > 0)
                {
                    using var path = new GraphicsPath();
                    path.AddEllipse((float)(cx - half), (float)(ground - 1.3 * px), (float)(2 * half), (float)(1.4 * px));
                    using var pb = new PathGradientBrush(path)
                    {
                        CenterColor = Color.FromArgb((int)(150 * _flash), 255, 255, 240),
                        SurroundColors = new[] { Color.FromArgb(0, 255, 255, 240) },
                    };
                    g.FillPath(pb, path);
                }
            }
            var data = _bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try { for (int y = 0; y < h; y++) Marshal.Copy(data.Scan0 + y * data.Stride, (int[])(object)_win.Buffer, y * w, w); }
            finally { _bmp.UnlockBits(data); }
            _win.Push(left, top);
            if (!_win.Visible) _win.Show();
            // Just below him: he stays in front of the rain.
            Native.SetWindowPos(_win.Hwnd, spot.Hwnd, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        private void Simulate(double dt, bool active, double px, double cx, double half, double ground, PointF[]? canopy)
        {
            bool snow = _fx == WeatherFx.Snow, rain = _fx is WeatherFx.Rain or WeatherFx.Thunder;
            double k = px / 235.0;
            if (_leaving < 1)
            {
                _leaving -= dt;
                if (_leaving <= 0) { _drops.Clear(); _leaving = 1; }
            }
            if (active && _on > 0.6 && (snow || rain))
            {
                double rate = (snow ? 16 : 250) * k * dt;      // drops per frame (per second × dt), scaled with his size
                int n = (int)rate + (_rng.NextDouble() < rate - (int)rate ? 1 : 0);
                for (int i = 0; i < n; i++)
                {
                    double spread = (_rng.NextDouble() + _rng.NextDouble() - 1) * half;   // more in the middle
                    _drops.Add(new Drop
                    {
                        X = cx + spread, Y = -10 * k + _rng.NextDouble() * 40 * k, Snow = snow, Phase = _rng.NextDouble() * 6,
                        Vy = (snow ? 26 + _rng.NextDouble() * 10 : 330 + _rng.NextDouble() * 60) * k,
                        R = snow ? (1.6 + _rng.NextDouble() * 1.6) * k : 0,
                    });
                }
            }
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                var d = _drops[i];
                if (d.Splash > 0)
                {
                    d.Splash += dt;
                    if (d.Splash > (d.Snow ? 0.6 : 0.22)) _drops.RemoveAt(i);
                    continue;
                }
                d.Y += d.Vy * dt;
                if (d.Snow) d.X += Math.Sin(_t * 1.7 + d.Phase) * 8 * k * dt;
                double stop = ground;
                if (!d.Snow && canopy != null && CanopyY(canopy, d.X) is double cy) stop = cy;
                if (d.Y >= stop)
                {
                    d.Y = stop;
                    d.Splash = 0.001;
                    if (d.Snow) _drift = Math.Min(1, _drift + 0.006);
                }
            }
            // Drips off the umbrella's edges: a drop swells on the rim, lets go and falls to the taskbar.
            foreach (var dr in _drips)
            {
                if (canopy == null || !rain || !active) { dr.T = -_rng.NextDouble() * 0.8; dr.Y = null; continue; }
                dr.T += dt;
                if (dr.Y == null)
                {
                    if (dr.T >= dr.Grow) { var e = DripSpot(canopy, dr.Spot); dr.X = e.X; dr.Y = e.Y + 4 * k; dr.Vy = 20 * k; }
                }
                else
                {
                    dr.Vy += 900 * k * dt;
                    dr.Y += dr.Vy * dt;
                    if (dr.Y >= ground)
                    {
                        _drops.Add(new Drop { X = dr.X, Y = ground, Splash = 0.001 });
                        dr.Y = null; dr.T = -(0.25 + _rng.NextDouble() * 0.6); dr.Grow = 0.5 + _rng.NextDouble() * 0.5;
                    }
                }
            }
            if (_fx == WeatherFx.Thunder && active && DateTime.Now >= _nextFlash) { _flash = 1; _nextFlash = DateTime.Now.AddSeconds(5 + _rng.NextDouble() * 4); }
            _flash = Math.Max(0, _flash - dt * 3.5);
        }

        /// <summary>Where a drip forms: the canopy's two lower ends, and a rib tip three quarters along.</summary>
        private static PointF DripSpot(PointF[] canopy, int spot) => spot switch
        {
            0 => canopy[0],
            1 => canopy[^1],
            _ => canopy[(int)(canopy.Length * 0.78)],
        };

        private static double? CanopyY(PointF[] c, double x)
        {
            if (x < c[0].X || x > c[^1].X) return null;
            for (int i = 1; i < c.Length; i++)
                if (x <= c[i].X)
                {
                    double t = (x - c[i - 1].X) / Math.Max(0.001, c[i].X - c[i - 1].X);
                    return c[i - 1].Y + (c[i].Y - c[i - 1].Y) * t;
                }
            return null;
        }

        /// <summary>The fog: two soft, low bands of mist drifting around his paws.</summary>
        private void DrawMist(Graphics g, double cx, double ground, double px, bool still = false)
        {
            for (int k = 0; k < 2; k++)
            {
                double x = cx + (still ? (k == 0 ? -0.03 : 0.04) : Math.Sin(_t / (2.6 + k * 0.9) + k) * 0.09) * px;
                double y = ground - 0.06 * px - k * 0.09 * px;
                double rx = (0.47 - k * 0.1) * px, ry = rx * 0.32;
                using var path = new GraphicsPath();
                path.AddEllipse((float)(x - rx), (float)(y - ry), (float)(2 * rx), (float)(2 * ry));
                using var pb = new PathGradientBrush(path)
                {
                    CenterColor = Color.FromArgb((int)(140 * _on), 232, 236, 240),
                    SurroundColors = new[] { Color.FromArgb(0, 232, 236, 240) },
                };
                g.FillPath(pb, path);
            }
        }

        public void Dispose()
        {
            _timer.Stop();
            _bmp?.Dispose();
            _win.Dispose();
        }
    }
}
