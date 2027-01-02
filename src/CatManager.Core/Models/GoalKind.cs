namespace CatManager.Core.Models;

/// <summary>What the player breeds for. The advice weighs cats and pairs by it.</summary>
public enum GoalKind
{
    /// <summary>Strong all-round cats: every stat counts the same.</summary>
    Strong,

    /// <summary>Cats for the classes the player chose: the stats those classes use count more.</summary>
    Classes,

    /// <summary>A cat with 7 in every stat: a 7 counts far more than a 6.</summary>
    Perfect,
}
