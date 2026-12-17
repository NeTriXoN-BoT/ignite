using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Ignite
{
    /// <summary>
    /// Borderless, topmost, never steals focus. Slides in at the chosen corner.
    /// If nobody is at the PC when it appears, it stays (with a breathing glow) until mouse or keyboard is used,
    /// and only then counts down. It gets out of the way as soon as a full-screen app or game is in front.
    /// </summary>
    public sealed class NotifierWindow : Window
    {
        const int PresentMs = 10000; // input this recent means someone is at the PC
        static readonly TimeSpan FastTick = TimeSpan.FromMilliseconds(33), SlowTick = TimeSpan.FromMilliseconds(250);
        static readonly TimeSpan MaxShown = TimeSpan.FromHours(12); // nobody came back for half a day: give up
        readonly Stopwatch clock = Stopwatch.StartNew();
        long lastTickMs, nextSlowMs, menuClosedMs = -10000, menuMouseMs;

        readonly BootRecord rec;
        readonly IList<BootRecord> before;
        readonly Config cfg;
        readonly Func<string> title, when; // functions, so a language switch re-translates them
        readonly DateTime? readyAt;
        readonly bool forceAway;
        readonly Grid host = new Grid();
        readonly TranslateTransform slide = new TranslateTransform();

        CardView card;
        Popup menu;
        DispatcherTimer timer;
        uint shownTick;
        double remaining;
        bool hover, pinned, closing, waiting;

        double Lifetime => cfg.Seconds * 1000.0;

        /// <param name="readyAt">The moment the PC became ready (boot mode); null when showing an older boot.</param>
        /// <param name="forceAway">Test only: act as if nobody is at the PC, and treat the file
        /// %TEMP%\ignite-test-back.flag appearing as "back at the PC".</param>
        public NotifierWindow(BootRecord rec, IList<BootRecord> before, Config cfg, Func<string> title, Func<string> when,
                              DateTime? readyAt = null, bool forceAway = false)
        {
            this.rec = rec; this.before = before; this.cfg = cfg; this.title = title; this.when = when;
            this.readyAt = readyAt; this.forceAway = forceAway;

            Title = "Ignite";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            host.RenderTransform = slide;
            host.Opacity = 0;
            Content = host;
            remaining = Lifetime;
            BuildCard(true);

            SourceInitialized += (s, e) => Native.MakeToolWindow(new WindowInteropHelper(this).Handle);
            Loaded += OnLoaded;
            SizeChanged += (s, e) => { if (IsLoaded) Place(); }; // keep the corner when a row or language changes the height
        }

        /// <summary>A click on the card closes it, unless that click is (or just was) closing the settings panel.</summary>
        void OnCardClicked()
        {
            if (menu != null && menu.IsOpen) { menu.IsOpen = false; return; }
            if (clock.ElapsedMilliseconds - menuClosedMs < 350) return;
            Dismiss();
        }

        void BuildCard(bool animate)
        {
            host.Children.Clear();
            var stats = Stats.From(before, rec, cfg.Firmware);
            card = new CardView(rec, stats, Theme.Get(cfg.Theme), cfg, title(), WhenText(), animate);
            card.CloseClicked += Dismiss;
            card.Clicked += OnCardClicked;
            card.MenuClicked += ToggleMenu;
            card.StartupClicked += () =>
            {
                try { Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true }); } catch { }
                Dismiss();
            };
            card.CardBorder.MouseEnter += (s, e) => hover = true;
            card.CardBorder.MouseLeave += (s, e) => hover = false;
            card.SetPinned(pinned);
            card.SetWaiting(waiting);
            card.ProgressScale.ScaleX = Math.Max(0, remaining / Lifetime);
            host.Children.Add(card);
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            Place();
            slide.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(cfg.AtRight ? 44 : -44, 0, Fmt.D(560)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Fmt.D(380)));
            card.StartIntro();
            if (cfg.Sound && !rec.Busy) Chime.Play(); // the chime means "go": not when Ignite gave up waiting

            shownTick = Native.GetTickCount();
            SetWaiting(cfg.WaitForMe && (forceAway || !Native.UserActiveWithin(PresentMs)));

            lastTickMs = 0;
            nextSlowMs = 1000;
            timer = new DispatcherTimer { Interval = FastTick };
            timer.Tick += Tick;
            timer.Start();
        }

        void SetWaiting(bool on)
        {
            waiting = on;
            card.SetWaiting(on);
        }

        void Tick(object sender, EventArgs e)
        {
            long now = clock.ElapsedMilliseconds; // monotonic: a clock change cannot cut the countdown short
            double dt = now - lastTickMs;
            lastTickMs = now;
            if (closing) return;

            bool slow = now >= nextSlowMs;
            if (slow)
            {
                nextSlowMs = now + 1000;
                // A game or full-screen video took over, or nobody came back for half a day.
                if (Native.FullscreenBusy() || now > MaxShown.TotalMilliseconds) { Dismiss(); return; }
                card.SetWhen(WhenText());
            }
            if (waiting && UserBack(slow)) SetWaiting(false); // you are back: start the countdown

            // The settings panel cannot rely on "click outside closes it" (this window never takes focus):
            // it closes once the mouse has been away from both the panel and the card for 4 seconds.
            if (menu != null && menu.IsOpen)
            {
                if (card.IsMouseOver || (menu.Child != null && menu.Child.IsMouseOver)) menuMouseMs = now;
                else if (now - menuMouseMs > 4000) menu.IsOpen = false;
            }

            bool counting = !waiting && !hover && !pinned && !(menu != null && menu.IsOpen);
            if (counting) remaining -= dt;
            card.ProgressScale.ScaleX = Math.Max(0, remaining / Lifetime);
            if (remaining <= 0) { Dismiss(); return; }

            // Smooth progress line while counting down, otherwise a lazy 4 checks per second.
            var want = counting ? FastTick : SlowTick;
            if (timer.Interval != want) timer.Interval = want;
        }

        bool UserBack(bool slowTick)
        {
            if (!forceAway) return Native.InputSince(shownTick);
            if (!slowTick) return false;
            var flag = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ignite-test-back.flag");
            if (!System.IO.File.Exists(flag)) return false;
            try { System.IO.File.Delete(flag); } catch { }
            return true;
        }

        /// <summary>"15:07", or "15:07 · 4 min ago" once the ready moment is a minute old.</summary>
        string WhenText()
        {
            if (readyAt == null) return when();
            var age = DateTime.Now - readyAt.Value;
            string clock = readyAt.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (age.TotalMinutes < 1) return clock;
            int m = (int)age.TotalMinutes, h = (int)age.TotalHours;
            if (h < 1) return clock + " · " + L.T(m + " min ago", "vor " + m + " Min.");
            return clock + " · " + L.T(h + " h " + age.Minutes + " min ago", "vor " + h + " Std. " + age.Minutes + " Min.");
        }

        void Place()
        {
            var wa = SystemParameters.WorkArea;
            Left = cfg.AtRight ? wa.Right - ActualWidth : wa.Left;
            Top = cfg.AtBottom ? wa.Bottom - ActualHeight : wa.Top;
        }

        void Dismiss()
        {
            if (closing) return;
            closing = true;
            timer?.Stop();
            if (menu != null) menu.IsOpen = false;
            var fade = new DoubleAnimation(0, Fmt.D(260));
            fade.Completed += (s, e) =>
            {
                Close();
                Application.Current.Shutdown();
            };
            slide.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(cfg.AtRight ? 32 : -32, Fmt.D(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
            host.BeginAnimation(OpacityProperty, fade);
        }

        // ---------- settings panel ----------

        void ToggleMenu()
        {
            if (closing) return;
            if (menu != null && menu.IsOpen) { menu.IsOpen = false; return; }
            if (clock.ElapsedMilliseconds - menuClosedMs < 250) return; // this click is the one that just closed it
            OpenMenu();
        }

        void OpenMenu()
        {
            if (menu == null)
            {
                menu = new Popup { AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade };
                menu.Closed += (s, e) => menuClosedMs = clock.ElapsedMilliseconds;
            }
            menuMouseMs = clock.ElapsedMilliseconds;
            menu.Child = new SettingsPanel(cfg, pinned, new SettingsActions
            {
                Theme = OnTheme, Position = OnPosition, Language = OnLanguage,
                Sound = OnSound, Firmware = OnFirmware, WaitForMe = OnWaitForMe, Pin = OnPin,
            });
            menu.PlacementTarget = card.CardBorder;
            menu.Placement = cfg.AtBottom ? PlacementMode.Top : PlacementMode.Bottom;
            menu.HorizontalOffset = cfg.AtRight ? CardView.CardWidth - SettingsPanel.TotalWidth + SettingsPanel.Shadow : -SettingsPanel.Shadow;
            menu.VerticalOffset = cfg.AtBottom ? SettingsPanel.Shadow - 6 : -SettingsPanel.Shadow + 6;
            menu.IsOpen = true;
        }

        void Refresh(bool rebuildCard)
        {
            bool open = menu != null && menu.IsOpen;
            if (rebuildCard) BuildCard(false);
            if (open)
            {
                menu.IsOpen = false;
                OpenMenu();
            }
        }

        void OnTheme(string id)
        {
            cfg.Theme = id;
            cfg.Save();
            Refresh(true);
        }

        void OnLanguage(string code)
        {
            cfg.Language = code;
            cfg.Save();
            L.Use(code);
            Refresh(true);
        }

        void OnPosition(string pos)
        {
            cfg.Position = pos;
            cfg.Save();
            Place();
            Refresh(false);
        }

        void OnSound(bool on)
        {
            cfg.Sound = on;
            cfg.Save();
            if (on) Chime.Play();
        }

        void OnFirmware(bool on)
        {
            cfg.Firmware = on;
            cfg.Save();
            Refresh(true);
        }

        void OnWaitForMe(bool on)
        {
            cfg.WaitForMe = on;
            cfg.Save();
            if (!on && waiting) SetWaiting(false);
        }

        void OnPin(bool on)
        {
            pinned = on;
            card.SetPinned(on);
        }
    }
}
