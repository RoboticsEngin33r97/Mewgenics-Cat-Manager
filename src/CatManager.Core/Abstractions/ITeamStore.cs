using CatManager.Core.Colony;

namespace CatManager.Core.Abstractions;

/// <summary>
/// The adventure teams seen so far, kept by the app because the game forgets them. A <c>saveKey</c> identifies the
/// campaign as in <see cref="IUserMetadataStore"/>.
/// </summary>
public interface ITeamStore
{
    /// <summary>The kept teams, earliest first.</summary>
    Task<IReadOnlyList<TeamSighting>> LoadAsync(string saveKey, CancellationToken ct = default);

    /// <summary>Keeps these teams. One that is already kept stays once, with the earliest day.</summary>
    Task AddAsync(string saveKey, IEnumerable<TeamSighting> teams, CancellationToken ct = default);
}
