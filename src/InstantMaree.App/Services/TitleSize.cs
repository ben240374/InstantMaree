namespace InstantMaree.App.Services;

/// <summary>Taille d'un nom de port à côté de deux boutons, sur un écran de téléphone étroit.</summary>
public static class TitleSize
{
    private const double Largest = 22;

    /// <summary>En dessous, le nom passe plutôt sur deux lignes.</summary>
    private const double Smallest = 15;

    public static double For(string name) => Math.Clamp(370.0 / (name.Length + 3), Smallest, Largest);
}
