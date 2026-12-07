using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Controls;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Controls.LessonsControls;
using ClassIsland.Shared.Enums;

namespace ClassIsland;

public partial class MainWindow
{
    private static readonly TimeSpan FinalBreakTransitionDuration = TimeSpan.FromMilliseconds(240);
    private readonly List<IDisposable?> _finalBreakLayoutLocks = [];
    private IDisposable? _finalBreakLayoutRelease;
    private DateTime? _finalBreakEndTime;
    private bool _finalBreakFramePending;
    private string _finalBreakTimeFormat = @"mm\:ss\.fff";

    private void UpdateFinalBreakCountdown()
    {
        if (!IsLoaded || !GridRoot.IsEffectivelyVisible || ViewModel.IsEditMode)
        {
            HideFinalBreakCountdown(animate: false);
            return;
        }

        var item = LessonsService.CurrentTimeLayoutItem;
        if (NotificationHostService.IsNotificationsPlaying || LessonsService.CurrentState != TimeState.Breaking ||
            !ReferenceEquals(item, LessonsService.CurrentClassPlan?.ValidTimeLayoutItems.LastOrDefault(x => x.TimeType == 1)))
        {
            HideFinalBreakCountdown();
            return;
        }

        var now = ExactTimeService.GetCurrentLocalDateTime();
        var endTime = now.Date + item.EndTime;
        var remaining = endTime - now;
        var settings = RootMainWindowLinesItemsControl.GetVisualDescendants()
            .OfType<LessonControlExpanded>()
            .Where(control => control.IsEffectivelyVisible && control.IsLiveUpdatingEnabled &&
                              ReferenceEquals(control.CurrentTimeLayoutItem, item))
            .Select(control => control.SettingsSource)
            .FirstOrDefault(settings => settings is { IsCountdownEnabled: true, ShowExtraInfoOnTimePoint: true } &&
                                        remaining.TotalSeconds <= settings.CountdownSeconds);
        if (remaining <= TimeSpan.Zero || settings == null)
        {
            HideFinalBreakCountdown();
            return;
        }

        if (_finalBreakEndTime == null && !ShowFinalBreakCountdown())
        {
            return;
        }

        FinalBreakName.Text = item.BreakNameText;
        _finalBreakTimeFormat = Math.Min(settings.CountdownSeconds, item.Last.TotalSeconds) >= 3600
            ? @"hh\:mm\:ss\.fff"
            : @"mm\:ss\.fff";
        _finalBreakEndTime = endTime;
        if (!_finalBreakFramePending)
        {
            RenderFinalBreakRemaining(remaining);
        }
    }

    private bool ShowFinalBreakCountdown()
    {
        ReleaseFinalBreakCountdownLayout();

        // Keep the shell fixed even when the hidden schedule or other components remeasure.
        Rect? bounds = null;
        MainWindowLine? referenceLine = null;
        foreach (var line in RootMainWindowLinesItemsControl.GetVisualDescendants().OfType<MainWindowLine>())
        {
            if (line.LockIslandWidth(FinalBreakCountdownLayer) is not { } layout)
            {
                continue;
            }

            bounds = bounds?.Union(layout.Bounds) ?? layout.Bounds;
            _finalBreakLayoutLocks.Add(layout.WidthLock);
            if (referenceLine == null || line.IsMainLine)
            {
                referenceLine = line;
            }
        }

        if (bounds is not { } area || referenceLine == null)
        {
            return false;
        }

        _finalBreakLayoutLocks.Add(ResourceLoaderBorder.SetValue(HeightProperty, ResourceLoaderBorder.Bounds.Height, BindingPriority.Animation));
        MainWindowCustomizableNodeHelper.ApplyStyles(FinalBreakCountdownSurface, referenceLine.Settings);
        _finalBreakLayoutLocks.Add(FinalBreakCountdownSurface.Bind(OpacityProperty, referenceLine.GetObservable(OpacityProperty)));
        Canvas.SetLeft(FinalBreakCountdownSurface, area.X);
        Canvas.SetTop(FinalBreakCountdownSurface, area.Y);
        FinalBreakCountdownSurface.Width = area.Width;
        FinalBreakCountdownSurface.Height = area.Height;
        ResourceLoaderBorder.Classes.Set("animate-countdown", ViewModel.Settings.AnimationLevel > 0);
        ResourceLoaderBorder.Classes.Add("final-break-countdown");
        return true;
    }

    private void RenderFinalBreakRemaining(TimeSpan remaining)
    {
        var displayTime = remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        FinalBreakRemainingTime.Text = displayTime.ToString(_finalBreakTimeFormat, CultureInfo.InvariantCulture);
        if (remaining <= TimeSpan.Zero)
        {
            return;
        }

        _finalBreakFramePending = true;
        RequestAnimationFrame(OnFinalBreakCountdownFrame);
    }

    private void OnFinalBreakCountdownFrame(TimeSpan _)
    {
        _finalBreakFramePending = false;
        if (_finalBreakEndTime is { } endTime)
        {
            RenderFinalBreakRemaining(endTime - ExactTimeService.GetCurrentLocalDateTime());
        }
    }

    private void HideFinalBreakCountdown(bool animate = true)
    {
        if (_finalBreakEndTime is not { } endTime)
        {
            if (!animate && _finalBreakLayoutRelease != null)
            {
                ResourceLoaderBorder.Classes.Remove("animate-countdown");
                ReleaseFinalBreakCountdownLayout();
            }
            return;
        }

        _finalBreakEndTime = null;
        if (ExactTimeService.GetCurrentLocalDateTime() >= endTime)
        {
            FinalBreakRemainingTime.Text = TimeSpan.Zero.ToString(_finalBreakTimeFormat, CultureInfo.InvariantCulture);
        }
        animate = animate && ViewModel.Settings.AnimationLevel > 0;
        ResourceLoaderBorder.Classes.Set("animate-countdown", animate);
        ResourceLoaderBorder.Classes.Remove("final-break-countdown");
        if (animate)
        {
            _finalBreakLayoutRelease = DispatcherTimer.RunOnce(ReleaseFinalBreakCountdownLayout, FinalBreakTransitionDuration);
        }
        else
        {
            ReleaseFinalBreakCountdownLayout();
        }
    }

    private void ReleaseFinalBreakCountdownLayout()
    {
        _finalBreakLayoutRelease?.Dispose();
        _finalBreakLayoutRelease = null;
        foreach (var layoutLock in _finalBreakLayoutLocks)
        {
            layoutLock?.Dispose();
        }
        _finalBreakLayoutLocks.Clear();
    }
}
