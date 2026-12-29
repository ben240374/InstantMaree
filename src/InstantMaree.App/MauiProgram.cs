using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.App.Views;
using InstantMaree.Core;

namespace InstantMaree.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("Montserrat-Medium.ttf", "Medium");
                fonts.AddFont("Montserrat-SemiBold.ttf", "SemiBold");
                fonts.AddFont("Montserrat-Bold.ttf", "Bold");
            });

        var services = builder.Services;
        services.AddSingleton(_ => new HttpClient { Timeout = Timeout.InfiniteTimeSpan });
        services.AddSingleton<FrenchTideClient>();
        services.AddSingleton<AppSettings>();
        services.AddSingleton(provider => new TideRepository(
            provider.GetRequiredService<FrenchTideClient>(),
            AppSettings.ReadApiKeyAsync,
            Path.Combine(FileSystem.AppDataDirectory, "marees"),
            TimeProvider.System));

        services.AddSingleton<AppReleaseClient>();
        services.AddSingleton<UpdateChecker>();
        services.AddSingleton<WeatherClient>();
        services.AddSingleton(provider => new WeatherRepository(
            provider.GetRequiredService<WeatherClient>(),
            Path.Combine(FileSystem.AppDataDirectory, "meteo"),
            TimeProvider.System));

        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainPage>();
        services.AddTransient<PortsPage>();
        services.AddTransient<SettingsPage>();

        return builder.Build();
    }
}
