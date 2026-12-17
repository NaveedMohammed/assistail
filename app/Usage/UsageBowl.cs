using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Assistail.Usage
{
    /// <summary>
    /// B6: the food bowl beside the buddy: its own small layered window (like the cat's cloth), drawn only when its step
    /// changes. Sized to the buddy (body width × 1.2), on the ground line, on the side of his spot that faces the middle
    /// of the screen. It follows his saved spot, so it stays put while he strolls, and fades over to his other side when
    /// he's dropped on the other half. Hover shows the usage card, a click opens the Usage window.
    /// </summary>
    public sealed class UsageBowl : IDisposable
    {
        private readonly LionWindow _lion;
        private readonly LayeredSurface _win;
        private readonly DispatcherTimer _fade, _hover, _sparkleOff;
        private readonly IntPtr _hand = Native.LoadCursor(IntPtr.Zero, 32649);

        private UsageSnapshot _snap = new();
        private bool _enabled, _sparkle, _tracking, _hovering;
        private (BowlStep, int, bool, bool, int, int) _drawn;
        private (int X, int Y) _pos;
        private bool _shown;
        private byte _alpha = 255;
        private int _fadeDir;             // -1 fading out, +1 fading in
        private (int X, int Y)? _moveTo;  // where to go once faded out

        public event Action? Clicked;
        public event Action? MenuRequested;
        /// <summary>Hover started (true) or ended (false): the app shows or hides the usage card.</summary>
        public event Action<bool>? Hover;

        public UsageBowl(LionWindow lion)
        {
            _lion = lion;
            _win = new LayeredSurface("AssistailBowl", WndProc);
            _fade = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            _fade.Tick += (_, _) => StepFade();
            _hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _hover.Tick += (_, _) => { _hover.Stop(); if (_tracking) { _hovering = true; Hover?.Invoke(true); } };
            _sparkleOff = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _sparkleOff.Tick += (_, _) => { _sparkleOff.Stop(); _sparkle = false; Update(); };
            _lion.SpotChanged += Update;
        }

        /// <summary>Where the bowl is on screen (physical px), for placing the card above it.</summary>
        public System.Drawing.Rectangle BoundsPx => new(_pos.X, _pos.Y, _win.Width, _win.Height);
        public bool IsShown => _shown;

        public void SetEnabled(bool on)
        {
            _enabled = on;
            if (!on) { _win.Hide(); _shown = false; _fade.Stop(); if (_hovering) { _hovering = false; Hover?.Invoke(false); } }
            Update();
        }

        public void SetData(UsageSnapshot snap) { _snap = snap; Update(); }

        /// <summary>The window reset: sparkles for a few seconds.</summary>
        public void Refill() { _sparkle = true; _sparkleOff.Stop(); _sparkleOff.Start(); Update(); }

        private void Update()
        {
            if (!_enabled) return;
            var spot = _lion.Spot;
            if (!spot.Visible)
            {
                if (_shown) { _win.Hide(); _shown = false; _fade.Stop(); _alpha = 255; }
                return;
            }

            // Size: body width 1.2 × the buddy's body (his ground shadow) → canvas in the design's proportions.
            double bodyPx = 1.2 * spot.ShadowW * spot.Px;
            var (w, h) = BowlArt.Size(bodyPx);
            var step = _snap.Step;
            int pctBucket = step == BowlStep.NoData ? -1 : (int)Math.Round(_snap.FivePct / 5);
            bool stale = _snap.Stale && step != BowlStep.NoData;
            var sig = (step, pctBucket, stale, _sparkle, w, h);
            if (sig != _drawn || _win.Width != w || _win.Height != h)
            {
                _drawn = sig;
                _win.EnsureSize(w, h);
                var buf = BowlArt.Draw(w, h, step, 1 - _snap.FivePct / 100, stale, _sparkle);
                Array.Copy(buf, _win.Buffer, Math.Min(buf.Length, _win.Buffer.Length));
                if (_shown) _win.Push(_pos.X, _pos.Y, _alpha);
            }

            // Place: beside his spot on the side facing the middle, a small gap away from his body.
            double half = 0.75 * spot.ShadowW * spot.Px, gap = 0.03 * spot.Px;
            bool left = spot.CenterPx > (spot.GroundLeft + spot.GroundRight) / 2.0;
            double scale = w / BowlArt.UnitsW;
            double x = left ? spot.CenterPx - half - gap - BowlArt.BodyRight * scale
                            : spot.CenterPx + half + gap - BowlArt.BodyLeft * scale;
            var target = ((int)Math.Round(x), (int)Math.Round(spot.GroundY - 2 * spot.Scale - BowlArt.Foot * scale));

            if (!_shown)
            {
                _pos = target;
                _alpha = 255;
                _win.Push(_pos.X, _pos.Y, _alpha);
                _win.Show();
                _shown = true;
                PlaceBelowLion(spot.Hwnd);
                return;
            }
            if (target != _pos && _moveTo != target)
            {
                // Small shifts (resize, DPI) jump; a new spot fades out here and in there.
                if (Math.Abs(target.Item1 - _pos.X) < 6 * spot.Scale && Math.Abs(target.Item2 - _pos.Y) < 6 * spot.Scale)
                { _pos = target; _win.Push(_pos.X, _pos.Y, _alpha); }
                else { _moveTo = target; _fadeDir = -1; _fade.Start(); }
            }
            PlaceBelowLion(spot.Hwnd);
        }

        /// <summary>Just below him in the z-order (still above other windows), so he walks in front of it.</summary>
        private void PlaceBelowLion(IntPtr lion) =>
            Native.SetWindowPos(_win.Hwnd, lion, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);

        private void StepFade()
        {
            int a = _alpha + _fadeDir * 40;
            if (_fadeDir < 0 && a <= 0)
            {
                _alpha = 0;
                if (_moveTo is { } m) { _pos = m; _moveTo = null; }
                _fadeDir = +1;
            }
            else if (_fadeDir > 0 && a >= 255) { _alpha = 255; _fade.Stop(); }
            else _alpha = (byte)Math.Clamp(a, 0, 255);
            _win.Push(_pos.X, _pos.Y, _alpha);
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
            _lion.SpotChanged -= Update;
            _fade.Stop(); _hover.Stop(); _sparkleOff.Stop();
            _win.Dispose();
        }
    }
}
