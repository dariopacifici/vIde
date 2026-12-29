using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace VDev.Views;

public partial class SplashWindow : Window
{
    private const double TrackWidth = 320;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public SplashWindow()
    {
        InitializeComponent();
        VersionText.Text = $"v{AppInfo.Version}";
        Opened += (_, _) => _ = PlayEntranceAsync();
    }

    public TimeSpan Elapsed => _clock.Elapsed;

    /// <summary>Aggiorna messaggio e barra di avanzamento (0-100).</summary>
    public void SetStage(string message, double percent)
    {
        StageText.Text = message;
        ProgressFill.Width = TrackWidth * Math.Clamp(percent, 0, 100) / 100.0;
    }

    private async Task PlayEntranceAsync()
    {
        try
        {
            var fade = new Animation
            {
                Duration = TimeSpan.FromMilliseconds(520),
                Easing = new CubicEaseOut(),
                FillMode = FillMode.Forward,
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 0d) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 1d) } },
                },
            };
            var rise = new Animation
            {
                Duration = TimeSpan.FromMilliseconds(560),
                Easing = new CubicEaseOut(),
                FillMode = FillMode.Forward,
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(TranslateTransform.YProperty, 16d) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(TranslateTransform.YProperty, 0d) } },
                },
            };
            if (Hero.RenderTransform is TranslateTransform heroTransform)
            {
                await Task.WhenAll(fade.RunAsync(Hero), rise.RunAsync(heroTransform));
            }
            else
            {
                await fade.RunAsync(Hero);
            }
        }
        catch
        {
            // L'animazione non deve mai impedire l'avvio.
            Hero.Opacity = 1;
            if (Hero.RenderTransform is TranslateTransform heroTransform)
            {
                heroTransform.Y = 0;
            }
        }
    }

    public async Task PlayExitAsync()
    {
        try
        {
            var fade = new Animation
            {
                Duration = TimeSpan.FromMilliseconds(170),
                Easing = new CubicEaseIn(),
                FillMode = FillMode.Forward,
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 1d) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 0d) } },
                },
            };
            await fade.RunAsync(this);
        }
        catch
        {
            // ignorato
        }
    }
}
