using WikiTerra.Core.Domain;
using WikiTerra.Core.Primitives;

namespace WikiTerra.Web.Components.Shared;

/// <summary>
/// Selector de dificultad (Classic/Expert/Master) reutilizable. Usa la dificultad global
/// del layout cuando está disponible y, si no, cae al valor propio del parámetro.
/// </summary>
public sealed class DifficultyState
{
    public const string StorageKey = "wikiterra_difficulty";

    /// <summary>Se dispara al cambiar la selección para que las páginas refresquen sus datos.</summary>
    public event Action? Changed;

    public GameDifficulty Value { get; private set; } = GameDifficulty.Classic;

    public bool IsLoaded { get; private set; }

    public string Label => DisplayText.DifficultyLabel(Value);

    public double DamageFactor => DefenseCalculator.FactorFor(Value);

    public void Set(GameDifficulty value)
    {
        IsLoaded = true;
        if (Value == value) return;
        Value = value;
        Changed?.Invoke();
    }

    /// <summary>Aplica el valor guardado en localStorage sin recalcular la UI dos veces.</summary>
    public void SetInitial(GameDifficulty value)
    {
        Value = value;
        IsLoaded = true;
        Changed?.Invoke();
    }

    public static GameDifficulty Parse(string? raw) => raw switch
    {
        nameof(GameDifficulty.Journey) => GameDifficulty.Journey,
        nameof(GameDifficulty.Expert) => GameDifficulty.Expert,
        nameof(GameDifficulty.Master) => GameDifficulty.Master,
        _ => GameDifficulty.Classic
    };
}
