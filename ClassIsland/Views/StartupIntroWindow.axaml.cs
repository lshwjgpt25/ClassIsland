using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Services;

namespace ClassIsland.Views;

internal partial class StartupIntroWindow : Window, IDisposable
{
    private readonly ISplashService _splashService;
    private readonly TaskCompletionSource<bool> _playback = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _closing = new();
    private MainWindow? _mainWindow;
    private double _mainWindowOpacity;

    internal StartupIntroWindow(ISplashService splashService, int screenIndex)
    {
        InitializeComponent();
        _splashService = splashService;
        var screen = screenIndex >= 0 && screenIndex < Screens.All.Count ? Screens.All[screenIndex] : Screens.Primary;
        if (screen != null)
        {
            Position = new PixelPoint(screen.Bounds.X, screen.Bounds.Y);
        }
        UpdateStep();
        _splashService.PropertyChanged += SplashServiceOnPropertyChanged;
        Intro.PlaybackCompleted += (_, _) => _playback.TrySetResult(true);
        Closed += (_, _) =>
        {
            _playback.TrySetResult(false);
            _closing.Cancel();
            if (_mainWindow != null)
            {
                _mainWindow.Opacity = _mainWindowOpacity;
            }
        };
    }

    internal void PrepareHandoff(MainWindow mainWindow)
    {
        if (IsVisible)
        {
            _mainWindow = mainWindow;
            _mainWindowOpacity = mainWindow.Opacity;
            mainWindow.Opacity = 0;
        }
    }

    internal async Task<bool> FinishAsync()
    {
        var played = await _playback.Task;
        if (!IsVisible)
        {
            return played;
        }

        var token = _closing.Token;
        try
        {
            var mainWindow = _mainWindow;
            if (mainWindow?.GetVisibleIslandBounds() is { } islandBounds)
            {
                var from = new Rect(StartupRoot.Bounds.Size);
                var topLeft = VisualExtensions.PointToClient(this, mainWindow.PointToScreen(islandBounds.TopLeft));
                var bottomRight = VisualExtensions.PointToClient(this, mainWindow.PointToScreen(islandBounds.BottomRight));
                var to = new Rect(topLeft, bottomRight);
                if (to.Width > 0 && to.Height > 0 && from.Intersects(to))
                {
                    var settings = mainWindow.ViewModel.Settings;
                    var radius = Math.Clamp(settings.RadiusX * settings.Scale, 0, to.Height / 2);
                    var detailsOffset = (to.Center - StartupDetails.Bounds.Center) * 0.4;
                    await Task.WhenAll(
                        CreateSurfaceAnimation(from, to, radius).RunAsync(StartupSurface, cancellationToken: token),
                        CreateDetailsAnimation(detailsOffset).RunAsync(StartupDetails, cancellationToken: token));
                }
            }

            var fade = CreateFade(1, 0).RunAsync(StartupRoot, cancellationToken: token);
            if (mainWindow == null)
            {
                await fade;
            }
            else
            {
                await Task.WhenAll(fade, CreateFade(0, _mainWindowOpacity).RunAsync(mainWindow, cancellationToken: token));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        finally
        {
            if (IsVisible)
            {
                Close();
            }
        }
        return played;
    }

    private void SplashServiceOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SplashService.DetailedStatus) or nameof(ISplashService.SplashStatus))
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                UpdateStep();
            }
            else
            {
                Dispatcher.UIThread.Post(UpdateStep);
            }
        }
    }

    private void UpdateStep() => StartupStep.Text = (_splashService as SplashService)?.DetailedStatus ?? _splashService.SplashStatus;

    private static Animation CreateSurfaceAnimation(Rect from, Rect to, double radius) => new()
    {
        Duration = TimeSpan.FromMilliseconds(540),
        Easing = Easing.Parse("0.4, 0, 0.18, 1"),
        FillMode = FillMode.Forward,
        Children = { SurfaceFrame(0, from, 0), SurfaceFrame(1, to, radius) }
    };

    private static KeyFrame SurfaceFrame(double cue, Rect bounds, double radius) => new()
    {
        Cue = new Cue(cue),
        Setters =
        {
            new Setter(Canvas.LeftProperty, bounds.X),
            new Setter(Canvas.TopProperty, bounds.Y),
            new Setter(WidthProperty, bounds.Width),
            new Setter(HeightProperty, bounds.Height),
            new Setter(Border.CornerRadiusProperty, new CornerRadius(radius))
        }
    };

    private static Animation CreateDetailsAnimation(Vector offset) => new()
    {
        Duration = TimeSpan.FromMilliseconds(250),
        Easing = new CubicEaseOut(),
        FillMode = FillMode.Forward,
        Children = { DetailsFrame(0, 1, 1, default), DetailsFrame(1, 0, 0.88, offset) }
    };

    private static KeyFrame DetailsFrame(double cue, double opacity, double scale, Vector offset) => new()
    {
        Cue = new Cue(cue),
        Setters =
        {
            new Setter(OpacityProperty, opacity),
            new Setter(ScaleTransform.ScaleXProperty, scale),
            new Setter(ScaleTransform.ScaleYProperty, scale),
            new Setter(TranslateTransform.XProperty, offset.X),
            new Setter(TranslateTransform.YProperty, offset.Y)
        }
    };

    private static Animation CreateFade(double from, double to) => new()
    {
        Duration = TimeSpan.FromMilliseconds(180),
        FillMode = FillMode.Forward,
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, from) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, to) } }
        }
    };

    public void Dispose()
    {
        if (IsVisible)
        {
            Close();
        }
        _splashService.PropertyChanged -= SplashServiceOnPropertyChanged;
        _closing.Dispose();
    }
}
