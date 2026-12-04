namespace WikiTerra.Core.Primitives;

/// <summary>World difficulty, in the order the game presents it.</summary>
public enum GameDifficulty
{
    Journey = 0,
    Classic = 1,
    Expert = 2,
    Master = 3
}

/// <summary>Broad classification used for navigation and filtering.</summary>
public enum ContentTier
{
    PreHardmode = 0,
    Hardmode = 1,
    PostMoonLord = 2,
    Event = 3,
    Other = 4
}

public enum SearchEntityKind
{
    Boss = 0,
    Item = 1,
    Enemy = 2,
    Guide = 3
}

public enum DropMode
{
    Normal = 0,
    Expert = 1,
    Master = 2
}
