using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// The mark is decorative. It never reads audio, changes playback, or claims to show levels.
internal sealed class BrandMotion : IDisposable {
    internal static Func<bool> MotionEnabled=()=>SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    internal static Func<Color> TextColor=()=>Colors.White;
    internal static event Action PaletteChanged;
    internal static event Action MotionPreferenceChanged;
    internal static void NotifyPaletteChanged(){if(PaletteChanged!=null)PaletteChanged();}
    internal static void NotifyMotionChanged(){if(MotionPreferenceChanged!=null)MotionPreferenceChanged();}
    const int FrameCount = 144;
    readonly Window window;
    readonly Image signal;
    readonly Image glass;
    readonly DispatcherTimer timer;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly ImageSource[] signals = new ImageSource[FrameCount];
    readonly ImageSource[] layers = new ImageSource[FrameCount];
    readonly BitmapSource[] icons = new BitmapSource[FrameCount];
    int lastFrame = -1;
    long lastIcon;
    bool disposed;

    internal BrandMotion(Window window) {
        this.window = window;
        signal = window.FindName("BrandSignal") as Image;
        glass = window.FindName("BrandGlass") as Image;
        window.SourceInitialized += MatchCaption; window.IsVisibleChanged+=VisibilityChanged;window.StateChanged+=VisibilityChanged;MotionPreferenceChanged+=UpdateMotion;
        window.Closed += Closed; PaletteChanged += ThemeChanged;
        SystemParameters.StaticPropertyChanged += PreferencesChanged;
        timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher) {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        timer.Tick += Tick;
        UpdateMotion();
    }

    void VisibilityChanged(object sender,EventArgs args){UpdateMotion();} void VisibilityChanged(object sender,DependencyPropertyChangedEventArgs args){UpdateMotion();} void PreferencesChanged(object sender, PropertyChangedEventArgs args) {
        if (args.PropertyName == "ClientAreaAnimation" || args.PropertyName == "HighContrast") {
            window.Dispatcher.BeginInvoke(new Action(UpdateMotion));
        }
    }

    void UpdateMotion() {
        if (disposed) return;
        timer.Stop();
        Paint(0, true);
        if (MotionEnabled() && (!window.IsLoaded || window.IsVisible && window.WindowState!=WindowState.Minimized)) timer.Start();
    }

    void Tick(object sender, EventArgs args) {
        int frame = (int)(clock.Elapsed.TotalSeconds / 4.8 * FrameCount) % FrameCount;
        bool updateIcon = false;
        Paint(frame, updateIcon);
        if (updateIcon) lastIcon = clock.ElapsedMilliseconds;
    }

    void Paint(int frame, bool updateIcon) {
        if (disposed) return;
        double phase = frame * Math.PI * 2 / FrameCount;
        if (signals[frame] == null) signals[frame] = BrandVisuals.Signal(phase);
        if (lastFrame < 0 || (window.IsVisible && window.WindowState != WindowState.Minimized && lastFrame != frame)) {
            if (signal != null) signal.Source = signals[frame];
            if (glass != null) {
                if (layers[frame] == null) layers[frame] = BrandVisuals.Glass(phase);
                glass.Source = layers[frame];
            }
        }
        if (updateIcon && window.Icon==null) {
            if (icons[frame] == null) icons[frame] = BrandVisuals.Icon(signals[frame], 32);
            window.Icon = icons[frame];
        }
        lastFrame = frame;
    }

    void MatchCaption(object sender, EventArgs args) {
        StyleCaption(window);
    }

    internal static void StyleCaption(Window target) {
        if (SystemParameters.HighContrast) return;
        int background = 0x181818, foreground = 0xf0f0f0;
        IntPtr handle = new WindowInteropHelper(target).Handle;
        DwmSetWindowAttribute(handle, 35, ref background, sizeof(int));
        DwmSetWindowAttribute(handle, 36, ref foreground, sizeof(int));
    }

    void ThemeChanged(){Array.Clear(signals,0,signals.Length);Array.Clear(icons,0,icons.Length);lastFrame=-1;Paint(0,true);} void Closed(object sender, EventArgs args) { Dispose(); }

    public void Dispose() {
        if (disposed) return;
        disposed = true;
        timer.Stop();
        timer.Tick -= Tick;
        SystemParameters.StaticPropertyChanged -= PreferencesChanged;
        window.SourceInitialized -= MatchCaption;window.IsVisibleChanged-=VisibilityChanged;window.StateChanged-=VisibilityChanged;MotionPreferenceChanged-=UpdateMotion;
        window.Closed -= Closed; PaletteChanged -= ThemeChanged;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);
}

internal static class BrandVisuals {
    internal static DrawingImage Signal(double phase) {
        var drawing = new DrawingGroup();
        using (DrawingContext context = drawing.Open()) {
            var ink = new SolidColorBrush(BrandMotion.TextColor());
            double[] envelope = { .32, .58, .82, 1, .82, .58, .32 };
            for (int bar = 0; bar < envelope.Length; bar++) {
                double height = Math.Max(7, (34 + 10 * Math.Sin(phase + bar * .62)) * envelope[bar]);
                context.DrawRoundedRectangle(ink, null, new Rect(7 + bar * 7.6, 32 - height / 2, 4.5, height), 2.25, 2.25);
            }
            // Keep a fixed viewport while the bars change height.
            context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 64, 64));
        }
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    internal static DrawingImage Glass(double phase) {
        var drawing = new DrawingGroup();
        using (DrawingContext context = drawing.Open()) {
            context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 350, 400));
            for (int layer = 0; layer < 4; layer++) {
                double lift = 3.5 * (1 - Math.Cos(phase - layer * .62));
                context.PushTransform(new MatrixTransform(1, -.45, 0, 1, 38 + 38 * layer, 131 - 13 * layer - lift));
                Color top = layer == 0 ? Color.FromRgb(104, 104, 108) : Color.FromArgb((byte)(120 + layer * 35), 245, 245, 250);
                Color bottom = layer == 0 ? Color.FromRgb(34, 34, 37) : Color.FromArgb((byte)(42 + layer * 8), 185, 185, 195);
                var fill = new LinearGradientBrush(top, bottom, 55);
                var edge = new Pen(new LinearGradientBrush(Color.FromArgb(190, 255, 255, 255), Color.FromArgb(45, 245, 245, 255), 50), 1.5);
                context.DrawRoundedRectangle(fill, edge, new Rect(0, 0, 150, 240), 37, 37);
                context.Pop();
            }
        }
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    internal static BitmapSource Icon(ImageSource signal, int size) {
        var visual = new DrawingVisual();
        using (DrawingContext context = visual.RenderOpen()) {
            context.PushTransform(new ScaleTransform(size / 64.0, size / 64.0));
            context.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(35, 35, 39)), null, new Rect(0, 0, 64, 64), 15, 15);
            context.DrawImage(signal, new Rect(0, 0, 64, 64));
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
