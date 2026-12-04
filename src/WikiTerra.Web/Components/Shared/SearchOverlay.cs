namespace WikiTerra.Web.Components.Shared;

/// <summary>
/// Puente entre las páginas y el overlay del buscador global que vive en el layout.
/// Una instancia por circuito, expuesta como <c>CascadingValue</c>.
/// </summary>
public sealed class SearchOverlay
{
    /// <summary>Lo asigna <c>MainLayout</c>; abre el overlay del buscador.</summary>
    public Func<Task>? Open { get; set; }

    public bool CanOpen => Open is not null;

    public Task OpenAsync() => Open?.Invoke() ?? Task.CompletedTask;
}
