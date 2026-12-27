namespace InstantMaree.App.Services;

/// <summary>
/// Balayage horizontal, reconnu par MainActivity qui observe les touchers sans les
/// consommer : le défilement des listes et les boutons gardent leur comportement.
/// </summary>
public static class Swipe
{
    /// <summary>+1 pour un glissement vers la gauche (écran suivant), -1 vers la droite.</summary>
    public static event Action<int>? Detected;

    public static void Raise(int step) => MainThread.BeginInvokeOnMainThread(() => Detected?.Invoke(step));
}
