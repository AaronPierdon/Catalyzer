using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Atlas.Sdk;

namespace Atlas
{
    /// <summary>
    /// The logo's power orb (Aaron's note, 2026-12-12: "right clicking atlas makes the atlas logo text do cool animation
    /// and show a cool custom little orb pop up.. oval.. a nice glowing power off button"). Right-click the reactor or the
    /// ATLAS title: the title glitches and flares, the reactor spins up with a shock ring, and an oval orb unfolds under
    /// it: POWER OFF in the middle (a second click when helpers are running, since they stop too), TRAY and RESTART on
    /// its sides. Esc, a click outside, or right-clicking the logo again closes it.
    /// </summary>
    public sealed partial class HubWindow
    {
        private Popup _orbPop;

        private bool OrbOpen => _orbPop?.IsOpen == true;
        private void CloseOrb() { if (_orbPop != null) _orbPop.IsOpen = false; }

        private void HookBrand(Panel brand, TextBlock title, Reactor reactor)
        {
            brand.Background = Brushes.Transparent;   // the gaps between reactor and title take the click too
            brand.ToolTip = "RIGHT-CLICK: POWER  ·  TRAY  ·  RESTART";
            brand.MouseRightButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (OrbOpen) { CloseOrb(); return; }
                LogoFx(title);
                reactor.Burst();
                ShowOrb(brand);
            };
        }

        /// <summary>The title glitches (skew + jitter), swells, flares its glow and decodes back in.</summary>
        private static void LogoFx(TextBlock title)
        {
            if (Cz.Still) return;
            if (title.RenderTransform is not TransformGroup tg)
            {
                tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform()); tg.Children.Add(new SkewTransform()); tg.Children.Add(new TranslateTransform());
                title.RenderTransform = tg; title.RenderTransformOrigin = new Point(0, 0.5);
            }
            var sc = (ScaleTransform)tg.Children[0]; var sk = (SkewTransform)tg.Children[1]; var tr = (TranslateTransform)tg.Children[2];
            DoubleAnimationUsingKeyFrames K(params (double t, double v)[] keys)
            {
                var a = new DoubleAnimationUsingKeyFrames();
                foreach (var (t, v) in keys) a.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t)), new CubicEase { EasingMode = EasingMode.EaseOut }));
                return a;
            }
            DoubleAnimationUsingKeyFrames D(params (double t, double v)[] keys)
            {
                var a = new DoubleAnimationUsingKeyFrames();
                foreach (var (t, v) in keys) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t))));
                return a;
            }
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, K((0, 1), (0.12, 1.16), (0.34, 0.97), (0.6, 1)));
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, K((0, 1), (0.12, 0.9), (0.34, 1.04), (0.6, 1)));
            sk.BeginAnimation(SkewTransform.AngleXProperty, D((0, 0), (0.04, -14), (0.09, 9), (0.14, -5), (0.19, 3), (0.24, 0)));
            tr.BeginAnimation(TranslateTransform.XProperty, D((0, 0), (0.05, 4), (0.1, -3), (0.15, 2), (0.2, -1), (0.25, 0)));
            if (title.Effect is DropShadowEffect fx && !fx.IsFrozen)
            {
                var rest = fx.BlurRadius;
                fx.BeginAnimation(DropShadowEffect.BlurRadiusProperty, K((0, rest), (0.15, rest * 3.2 + 10), (0.9, rest)));
                fx.BeginAnimation(DropShadowEffect.OpacityProperty, K((0, fx.Opacity), (0.15, 1), (0.9, fx.Opacity)));
            }
            Decode.Play(title, "ATLAS", 0.06, 0.5);
        }

        private void ShowOrb(FrameworkElement anchor)
        {
            CzMenu.CloseOpen();
            var orb = new PowerOrb(Running, WorkText(), PluginHost.I?.AppVersion);
            _orbPop = new Popup { Child = orb, AllowsTransparency = true, StaysOpen = false, PlacementTarget = anchor, Placement = PlacementMode.Bottom, HorizontalOffset = -24, VerticalOffset = -14, PopupAnimation = PopupAnimation.None };
            orb.Power = () => { CloseOrb(); Log.Write("power off from the orb"); Exit(); };
            orb.Tray = () => { CloseOrb(); ToTray(); };
            orb.Restart = () => { CloseOrb(); Restart(); };
            _orbPop.IsOpen = true;
        }

        /// <summary>For the snapshots: the orb on its own (a popup isn't part of the window's picture).</summary>
        internal static FrameworkElement OrbForSnapshot() => new PowerOrb(2, "2 helpers", "2.22.0", still: true);
    }

    /// <summary>The oval: a drawn face (rings, ticks, a sweep), the power key in the middle, TRAY and RESTART on the sides.</summary>
    public sealed class PowerOrb : Grid
    {
        public const double W = 400, H = 220;
        public Action Power, Tray, Restart;
        private readonly OrbFace _face = new OrbFace();
        private readonly PowerKey _key = new PowerKey();
        private readonly ScaleTransform _unfold = new ScaleTransform(0.02, 0.04);
        private readonly Grid _content = new Grid();
        private readonly TextBlock _label, _sub;
        private double _open, _t; private bool _armed, _closing; private Action _then;

        public PowerOrb(int running, string what, string version, bool still = false)
        {
            Width = W + 48; Height = H + 48;
            var stage = new Grid { Width = W, Height = H, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _unfold };
            _face.Version = version;
            stage.Children.Add(_face);
            stage.Children.Add(_content);
            _key.Width = _key.Height = 84; _key.HorizontalAlignment = HorizontalAlignment.Center; _key.VerticalAlignment = VerticalAlignment.Top; _key.Margin = new Thickness(0, 40, 0, 0);
            _key.Click = () =>
            {
                if (running > 0 && !_armed)
                {
                    _armed = true; _key.Armed = true;
                    _label.Text = "CLICK AGAIN TO POWER OFF";
                    _sub.Text = (what + " stop too").ToUpperInvariant();
                    _sub.SetResourceReference(TextBlock.ForegroundProperty, "CzWarnBrush");
                    return;
                }
                _key.Fire(); Collapse(() => Power?.Invoke());
            };
            _content.Children.Add(_key);
            _label = Cz.Text("POWER OFF", 13, "CzTextBrush", "CzFontHead", FontWeights.SemiBold);
            _label.HorizontalAlignment = HorizontalAlignment.Center; _label.VerticalAlignment = VerticalAlignment.Top; _label.Margin = new Thickness(0, 132, 0, 0);
            _content.Children.Add(_label);
            _sub = Cz.Mono(running > 0 ? (running + " running  //  " + what).ToUpperInvariant() : "CLOSES ATLAS AND ITS TRAY ICON", 9.5, "CzTextFaintBrush");
            _sub.HorizontalAlignment = HorizontalAlignment.Center; _sub.VerticalAlignment = VerticalAlignment.Top; _sub.Margin = new Thickness(0, 152, 0, 0);
            _content.Children.Add(_sub);
            _content.Children.Add(Side("", "TRAY", HorizontalAlignment.Left, () => Collapse(() => Tray?.Invoke()), "HIDE TO THE TRAY  //  KEEPS RUNNING"));
            _content.Children.Add(Side("", "RESTART", HorizontalAlignment.Right, () => Collapse(() => Restart?.Invoke()), "CLOSE AND START AGAIN"));
            Children.Add(stage);
            if (still || Cz.Still) { _open = 1; Apply(); _face.T = 1.3; return; }
            Apply();
            Cz.Tick(this, dt =>
            {
                _t += dt;
                if (_closing) { _open = Math.Max(0, _open - dt / 0.22); if (_open <= 0) { var a = _then; _then = null; a?.Invoke(); return false; } }
                else _open = Math.Min(1, _open + dt / 0.5);
                _face.T = _t; Apply();
                return true;
            }, 60, Pace.Feedback);
        }

        private static double Ease(double x) { x = Math.Clamp(x, 0, 1); return 1 - Math.Pow(1 - x, 3); }

        private void Apply()
        {
            // unfold like a CRT waking: a bright line opens sideways, then the oval opens up from it
            _unfold.ScaleX = 0.02 + 0.98 * Ease(_open * 1.9);
            _unfold.ScaleY = 0.035 + 0.965 * Ease((_open - 0.38) / 0.62);
            _face.Open = _open;
            _content.Opacity = Ease((_open - 0.55) / 0.45);
            _face.InvalidateVisual();
        }

        private void Collapse(Action then)
        {
            if (_closing) return;
            if (Cz.Still) { then?.Invoke(); return; }
            _closing = true; _then = then;
        }

        private static FrameworkElement Side(string glyph, string label, HorizontalAlignment side, Action click, string tip)
        {
            var g = new Grid { Width = 58, Height = 62, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center, Margin = side == HorizontalAlignment.Left ? new Thickness(40, 0, 0, 0) : new Thickness(0, 0, 40, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip };
            var ring = new System.Windows.Shapes.Ellipse { Width = 38, Height = 38, VerticalAlignment = VerticalAlignment.Top, StrokeThickness = 1 };
            var ic = Cz.Icon(glyph, 14, "CzAccentBrush"); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 12, 0, 0);
            var tx = Cz.Mono(label, 9, "CzTextDimBrush"); tx.HorizontalAlignment = HorizontalAlignment.Center; tx.VerticalAlignment = VerticalAlignment.Bottom;
            g.Children.Add(ring); g.Children.Add(ic); g.Children.Add(tx);
            void Look(bool hot)
            {
                var T = Cz.T;
                ring.Stroke = T.Accent.A(hot ? 0.95 : 0.45).Brush(); ring.Fill = T.Accent.A(hot ? 0.18 : 0.05).Brush();
                tx.SetResourceReference(TextBlock.ForegroundProperty, hot ? "CzAccentBrush" : "CzTextDimBrush");
                if (hot) Cz.Glow(ring, T.Accent, 12, 0.8); else ring.Effect = null;
            }
            Look(false);
            g.MouseEnter += (s, e) => Look(true); g.MouseLeave += (s, e) => Look(false);
            g.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return g;
        }
    }

    /// <summary>The orb's drawn face: glass oval, a ring of ticks with a light sweeping round, a dashed orbit, brackets.</summary>
    public sealed class OrbFace : FrameworkElement
    {
        public double Open, T;
        public string Version;
        public OrbFace() { IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            var th = Cz.T; double w = ActualWidth, h = ActualHeight; if (w < 10) return;
            var c = new Point(w / 2, h / 2); double rx = w / 2 - 4, ry = h / 2 - 4;
            double open = Math.Clamp(Open, 0, 1);
            var acc = th.Accent; var sel = th.Select;
            // the glass
            var fill = new RadialGradientBrush { GradientOrigin = new Point(0.5, 0.35), Center = new Point(0.5, 0.45), RadiusX = 0.62, RadiusY = 0.7 };
            fill.GradientStops.Add(new GradientStop(th.Bg1.Mix(acc, 0.08).A(0.97), 0));
            fill.GradientStops.Add(new GradientStop(th.Bg0.Mix(acc, 0.03).A(0.96), 0.75));
            fill.GradientStops.Add(new GradientStop(th.Bg0.Mix(sel, 0.12).A(0.96), 1));
            fill.Freeze();
            var oval = new EllipseGeometry(c, rx, ry); oval.Freeze();
            if (!th.Light) { var halo = new Pen(acc.A(0.16 * open).Brush(), 9); halo.Freeze(); dc.DrawGeometry(null, halo, oval); }
            dc.DrawGeometry(fill, null, oval);
            dc.PushClip(oval);
            if (!th.Light && th.Scan > 0)
            {
                var lines = new DrawingBrush(new GeometryDrawing(acc.A(0.05).Brush(), null, new RectangleGeometry(new Rect(0, 0, 4, 1)))) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 4, 3), ViewportUnits = BrushMappingMode.Absolute }; lines.Freeze();
                dc.DrawRectangle(lines, null, new Rect(0, 0, w, h));
            }
            // a soft light drifting across the glass
            double lx = c.X + Math.Sin(T * 0.7) * rx * 0.55;
            var spot = new RadialGradientBrush(acc.A(0.1), acc.A(0)) { Center = new Point(lx / w, 0.2), GradientOrigin = new Point(lx / w, 0.2), RadiusX = 0.45, RadiusY = 0.7 }; spot.Freeze();
            dc.DrawRectangle(spot, null, new Rect(0, 0, w, h));
            // circuit lines from the sides to the key
            var cp = new Pen(acc.A(0.28 * open).Brush(), 1); cp.Freeze();
            dc.DrawLine(cp, new Point(c.X - rx + 98, c.Y), new Point(c.X - 54, c.Y)); dc.DrawLine(cp, new Point(c.X + 54, c.Y), new Point(c.X + rx - 98, c.Y));
            dc.DrawLine(cp, new Point(c.X - 54, c.Y), new Point(c.X - 54, c.Y - 30)); dc.DrawLine(cp, new Point(c.X + 54, c.Y), new Point(c.X + 54, c.Y - 30));
            dc.Pop();
            // the rim
            var rimB = new LinearGradientBrush(acc.A(0.95), sel.A(0.8), 0); rimB.Freeze();
            var rim = new Pen(rimB, 1.4); rim.Freeze();
            dc.DrawGeometry(null, rim, oval);
            // ticks, drawn in as it opens, lit where the sweep passes
            double trx = rx - 11, tryy = ry - 11, sweep = T * 1.35;
            int n = 96; int shown = (int)(n * Math.Clamp((open - 0.3) / 0.7, 0, 1));
            for (int i = 0; i < shown; i++)
            {
                double a = -Math.PI / 2 + i * 2 * Math.PI / n;
                double d = Math.Abs(Math.IEEERemainder(a - sweep, 2 * Math.PI));
                double lit = Math.Exp(-d * d * 6);
                var p = new Point(c.X + trx * Math.Cos(a), c.Y + tryy * Math.Sin(a));
                var v = new Vector(c.X - p.X, (c.Y - p.Y) * (rx / ry)); v.Normalize();
                double len = i % 8 == 0 ? 7 : 3.2;
                var col = acc.Mix(sel, lit * 0.6).A(0.22 + 0.7 * lit);
                var pen = new Pen(col.Brush(), i % 8 == 0 ? 1.4 : 1); pen.Freeze();
                dc.DrawLine(pen, p, p + v * len);
            }
            // the dashed orbit, turning
            if (open > 0.5)
            {
                var dash = new Pen(sel.A(0.45 * (open - 0.5) * 2).Brush(), 1) { DashStyle = new DashStyle(new[] { 7.0, 5.0 }, T * 6) }; dash.Freeze();
                dc.DrawEllipse(null, dash, c, rx - 26, ry - 22);
            }
            // brackets on the far ends
            var bp = new Pen(acc.A(0.85 * open).Brush(), 2) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat }; bp.Freeze();
            foreach (var side in new[] { -1, 1 })
            {
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    double a0 = side < 0 ? Math.PI - 0.32 : -0.32, a1 = a0 + 0.64;
                    ctx.BeginFigure(new Point(c.X + (rx + 6) * Math.Cos(a0), c.Y + (ry + 6) * Math.Sin(a0)), false, false);
                    ctx.ArcTo(new Point(c.X + (rx + 6) * Math.Cos(a1), c.Y + (ry + 6) * Math.Sin(a1)), new Size(rx + 6, ry + 6), 0, false, SweepDirection.Clockwise, true, false);
                }
                g.Freeze(); dc.DrawGeometry(null, bp, g);
            }
            // labels on the rim
            var mono = (Application.Current?.TryFindResource("CzFontMono") as FontFamily) ?? new FontFamily("Consolas");
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            void Label(string s, double y, Color col)
            {
                var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(mono, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 9.5, col.Brush(), dpi);
                dc.DrawText(ft, new Point(c.X - ft.Width / 2, y));
            }
            Label("ATLAS  //  CORE", 14, acc.A(0.8 * open));
            if (Version != null) Label("V" + Version + "  ·  " + DateTime.Now.ToString("HH:mm"), h - 27, th.TextFaint.A(0.9 * open));
        }
    }

    /// <summary>The round power key: a turning segmented ring, a solid ring, the power glyph, a breathing halo. Hot = it
    /// warms toward danger; armed (helpers running, waiting for the second click) = it pulses warn.</summary>
    public sealed class PowerKey : FrameworkElement
    {
        public Action Click;
        private bool _armed, _hot, _down; private double _t, _hover, _flash;
        public bool Armed { get => _armed; set { _armed = value; InvalidateVisual(); } }
        public PowerKey()
        {
            Cursor = Cursors.Hand; ToolTip = "POWER OFF ATLAS";
            MouseEnter += (s, e) => _hot = true; MouseLeave += (s, e) => { _hot = false; _down = false; };
            MouseLeftButtonDown += (s, e) => { _down = true; CaptureMouse(); e.Handled = true; };
            MouseLeftButtonUp += (s, e) => { bool was = _down; _down = false; ReleaseMouseCapture(); e.Handled = true; if (was && IsMouseOver) Click?.Invoke(); };
            Cz.Tick(this, dt => { _t += dt; _hover += ((_hot ? 1 : 0) - _hover) * Math.Min(1, dt * 10); _flash = Math.Max(0, _flash - dt * 2.5); InvalidateVisual(); return true; }, 60, Pace.Feedback);
        }
        public void Fire() { _flash = 1; }
        protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);   // the whole square takes the click

        protected override void OnRender(DrawingContext dc)
        {
            var T = Cz.T; double w = ActualWidth, h = ActualHeight; var c = new Point(w / 2, h / 2); double R = Math.Min(w, h) / 2 - 3;
            double breathe = 0.5 + 0.5 * Math.Sin(_t * (_armed ? 7 : 2.4));
            var col = _armed ? T.Warn : T.Accent.Mix(T.Select, 0.25).Mix(T.Danger, 0.75 * _hover);
            col = col.Mix(Colors.White, 0.5 * _flash);
            if (!T.Light && T.Glow > 0 && Visuals.Glow)
            {
                var halo = new RadialGradientBrush(col.A(0.3 + 0.25 * breathe * (0.5 + _hover) + 0.4 * _flash), col.A(0)); halo.Freeze();
                dc.DrawEllipse(halo, null, c, R * 1.9, R * 1.9);
            }
            var disc = new RadialGradientBrush(col.A(0.22 + 0.15 * _hover + (_down ? 0.2 : 0)), T.Bg0.A(0.9)) { GradientOrigin = new Point(0.5, 0.4) }; disc.Freeze();
            dc.DrawEllipse(disc, null, c, R - 7, R - 7);
            var ring = new Pen(col.A(0.9).Brush(), 2); ring.Freeze();
            dc.DrawEllipse(null, ring, c, R - 7, R - 7);
            // the turning segments
            var seg = new Pen(col.A(0.75).Brush(), 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; seg.Freeze();
            double rot = _t * (0.8 + 2.6 * _hover) + (_armed ? _t * 2 : 0);
            for (int i = 0; i < 3; i++) Arc(dc, seg, c, R, rot + i * 2 * Math.PI / 3, 1.25);
            var seg2 = new Pen(col.A(0.4).Brush(), 1.2); seg2.Freeze();
            for (int i = 0; i < 6; i++) Arc(dc, seg2, c, R - 12, -rot * 1.3 + i * Math.PI / 3, 0.55);
            // the power glyph
            double g = R * 0.36;
            var gp = new Pen(col.Mix(Colors.White, 0.35 + 0.3 * _hover).Brush(), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; gp.Freeze();
            Arc(dc, gp, c, g, -Math.PI / 2 + 0.62, 2 * Math.PI - 1.24);
            dc.DrawLine(gp, new Point(c.X, c.Y - g * 1.25), new Point(c.X, c.Y - g * 0.15));
        }

        private static void Arc(DrawingContext dc, Pen pen, Point c, double r, double a0, double span)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0)), false, false);
                ctx.ArcTo(new Point(c.X + r * Math.Cos(a0 + span), c.Y + r * Math.Sin(a0 + span)), new Size(r, r), 0, span > Math.PI, SweepDirection.Clockwise, true, false);
            }
            g.Freeze(); dc.DrawGeometry(null, pen, g);
        }
    }

    /// <summary>
    /// No native menus anywhere (Aaron's note, 2026-12-12): a right-click in any text box opens a Atlas menu (cut, copy,
    /// paste, select all) instead of Windows' own. Hooked once for every window, plugins' included.
    /// </summary>
    public static class TextMenus
    {
        private static bool _hooked;
        public static void Hook()
        {
            if (_hooked) return; _hooked = true;
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseRightButtonUpEvent, new MouseButtonEventHandler(OnRight));
        }

        private static DependencyObject Up(DependencyObject d) => d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

        private static void OnRight(object sender, MouseButtonEventArgs e)
        {
            if (e.Handled) return;
            Control box = null;
            for (var d = e.OriginalSource as DependencyObject; d != null && d is not Window; d = Up(d))
                if (d is TextBoxBase or PasswordBox) { box = (Control)d; break; }
            if (box == null || box.ContextMenu != null) return;   // an app's own menu (set on purpose) stays
            var items = new List<CzMenu.Item>();
            if (box is TextBox t)
            {
                bool sel = t.SelectionLength > 0, ro = t.IsReadOnly;
                if (sel && !ro) items.Add(new CzMenu.Item { Text = "Cut", Glyph = "", Hint = "ctrl+x", Click = t.Cut });
                if (sel) items.Add(new CzMenu.Item { Text = "Copy", Glyph = "", Hint = "ctrl+c", Click = t.Copy });
                if (!ro && Clipboard.ContainsText()) items.Add(new CzMenu.Item { Text = "Paste", Glyph = "", Hint = "ctrl+v", Click = t.Paste });
                if (items.Count > 0) items.Add(new CzMenu.Item { Separator = true });
                items.Add(new CzMenu.Item { Text = "Select all", Glyph = "", Hint = "ctrl+a", Click = () => { t.Focus(); t.SelectAll(); } });
            }
            else if (box is RichTextBox r)
            {
                bool sel = !r.Selection.IsEmpty, ro = r.IsReadOnly;
                if (sel && !ro) items.Add(new CzMenu.Item { Text = "Cut", Glyph = "", Hint = "ctrl+x", Click = r.Cut });
                if (sel) items.Add(new CzMenu.Item { Text = "Copy", Glyph = "", Hint = "ctrl+c", Click = r.Copy });
                if (!ro && Clipboard.ContainsText()) items.Add(new CzMenu.Item { Text = "Paste", Glyph = "", Hint = "ctrl+v", Click = r.Paste });
                if (items.Count > 0) items.Add(new CzMenu.Item { Separator = true });
                items.Add(new CzMenu.Item { Text = "Select all", Glyph = "", Hint = "ctrl+a", Click = () => { r.Focus(); r.SelectAll(); } });
            }
            else if (box is PasswordBox pb)
            {
                if (Clipboard.ContainsText()) items.Add(new CzMenu.Item { Text = "Paste", Glyph = "", Hint = "ctrl+v", Click = pb.Paste });
                items.Add(new CzMenu.Item { Text = "Select all", Glyph = "", Hint = "ctrl+a", Click = () => { pb.Focus(); pb.SelectAll(); } });
            }
            e.Handled = true;   // Windows' own menu never opens
            box.Focus();
            new CzMenu().Show(box, null, items);
        }
    }
}
