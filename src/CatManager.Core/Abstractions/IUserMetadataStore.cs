using CatManager.Core.Models;

namespace CatManager.Core.Abstractions;

/// <summary>The user's own data about a cat. Stored apart from the game save, never written into it.</summary>
public sealed record CatUserMetadata(CatId Cat, string Note, IReadOnlyList<string> Tags, bool IsFavorite, DateTimeOffset UpdatedUtc)
{
    public static CatUserMetadata Empty(CatId cat) => new(cat, "", [], false, DateTimeOffset.MinValue);
}

/// <summary>
/// Notes, tags and favourites per cat. A <c>saveKey</c> identifies the campaign (Steam account + save slot) so metadata
/// survives reloads and different campaigns do not mix.
/// </summary>
public interface IUserMetadataStore
{
    Task<IReadOnlyDictionary<CatId, CatUserMetadata>> LoadAsync(string saveKey, CancellationToken ct = default);
    Task SaveAsync(string saveKey, CatUserMetadata metadata, CancellationToken ct = default);
}
