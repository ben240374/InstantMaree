using InstantMaree.App.Services;
using InstantMaree.App.Views;

namespace InstantMaree.App;

public partial class App : Application
{
    private readonly MainPage _mainPage;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        UserAppTheme = AppTheme.Dark;
        Localizer.Publish();
        _mainPage = services.GetRequiredService<MainPage>();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var navigation = new NavigationPage(_mainPage)
        {
            BarBackgroundColor = Color.FromArgb("#13233C"),
            BarTextColor = Colors.White,
        };

        var window = new Window(navigation);

        // Hors de l'écran, l'horloge s'arrête ; au retour, l'heure et les marées sont relues.
        window.Stopped += (_, _) => _mainPage.Pause();
        window.Resumed += (_, _) => _mainPage.Resume();
        return window;
    }
}
