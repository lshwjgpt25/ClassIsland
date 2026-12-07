using System.Threading.Tasks;
using Avalonia.Controls;

namespace ClassIsland.Views;

internal partial class StartupIntroWindow : Window
{
    public StartupIntroWindow()
    {
        InitializeComponent();
    }

    internal Task<bool> PlayAsync()
    {
        var playback = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Closed += (_, _) => playback.TrySetResult(false);
        Intro.PlaybackCompleted += (_, _) =>
        {
            if (playback.TrySetResult(true))
            {
                Close();
            }
        };
        Show();
        return playback.Task;
    }
}
