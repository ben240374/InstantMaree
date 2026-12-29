using InstantMaree.Core;

namespace InstantMaree.App.Services;

/// <summary>Annonce une version plus récente : au lancement, puis une fois par jour si l'application reste ouverte.</summary>
public sealed class UpdateChecker(AppReleaseClient client)
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private DateTimeOffset _checkedAt = DateTimeOffset.MinValue;
    private Version? _postponed;

    public event EventHandler? Changed;

    public AppRelease? Available { get; private set; }

    /// <summary>« Plus tard » la cache jusqu'au prochain lancement.</summary>
    public bool ShowBanner => Available is not null && Available.Version != _postponed;

    /// <summary>Silencieux : sans réseau, le prochain lancement réessaiera.</summary>
    public async Task CheckQuietlyAsync()
    {
        var now = DateTimeOffset.UtcNow;

        if ((now - _checkedAt).Duration() < Interval)
        {
            return;
        }

        _checkedAt = now;

        try
        {
            await FindAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }

    /// <summary>À la demande : l'échec est à la charge de l'appelant, et la bannière revient.</summary>
    public async Task<AppRelease?> CheckNowAsync()
    {
        _postponed = null;
        await FindAsync();
        return Available;
    }

    public void Postpone()
    {
        _postponed = Available?.Version;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task DownloadAsync()
    {
        if (Available is { } release)
        {
            try
            {
                await Launcher.Default.OpenAsync(release.Download);
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine(exception);
            }
        }
    }

    private async Task FindAsync()
    {
        Available = await client.FindNewerAsync(AppInfo.Current.Version);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
