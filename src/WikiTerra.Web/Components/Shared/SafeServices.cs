namespace WikiTerra.Web.Components.Shared;

/// <summary>
/// Resolución defensiva de servicios de datos. La UI debe poder renderizar estados
/// vacíos aunque el backend todavía no haya registrado los repositorios.
/// </summary>
public static class SafeServices
{
    public static T? TryGet<T>(this IServiceProvider services) where T : class
    {
        try
        {
            return services.GetService<T>();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}

/// <summary>Resultado de una consulta a datos, con los tres estados que la UI necesita.</summary>
public readonly record struct LoadResult<T>(bool Loading, T? Value, string? Error)
{
    public bool HasError => !Loading && Error is not null;
    public bool IsReady => !Loading && Error is null;
    public bool IsEmpty => IsReady && Value is null;

    public static LoadResult<T> LoadingState() => new(true, default, null);
    public static LoadResult<T> Ok(T value) => new(false, value, null);
    public static LoadResult<T> Fail(string error) => new(false, default, error);
    public static LoadResult<T> Empty() => new(false, default, null);
}
