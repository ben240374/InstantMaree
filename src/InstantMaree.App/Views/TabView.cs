using InstantMaree.App.ViewModels;

namespace InstantMaree.App.Views;

/// <summary>Un des écrans atteints par la barre du bas ou par balayage.</summary>
public abstract class TabView(MainViewModel main) : ContentView
{
    protected MainViewModel Main { get; } = main;

    /// <summary>Le port, ses marées, la langue ou le jour ont changé.</summary>
    public abstract void Reload();

    /// <summary>Une minute a passé, l'écran étant visible.</summary>
    public virtual void MinutePassed()
    {
    }
}
