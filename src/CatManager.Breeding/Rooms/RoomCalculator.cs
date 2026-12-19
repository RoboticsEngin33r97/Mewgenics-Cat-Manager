using System.Globalization;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.Breeding.Rooms;

/// <summary>A piece of furniture placed in a room, with the effects the game data gives it.</summary>
/// <param name="Info">Null when the id is not in the game data (then its effects are unknown, never zero).</param>
public sealed record PlacedFurniture(FurniturePlacement Placement, FurnitureInfo? Info)
{
    public string Name => Info?.Name ?? Placement.FurnitureId;
    /// <summary>The piece's value for one room stat; 0 when the piece is unknown (such pieces are listed in <see cref="RoomStats.UnknownFurniture"/>, never silently counted).</summary>
    public int Effect(RoomStat stat) => Info?.Effects.GetValueOrDefault(stat) ?? 0;
}

/// <summary>Stats of one room worked out from the save's furniture and the game's furniture data.</summary>
/// <param name="Room">The save's room id, e.g. Floor1_Large.</param>
/// <param name="Furniture">Pieces placed in the room.</param>
/// <param name="Cats">Cats the house state puts in the room.</param>
/// <param name="FurnitureTotals">Plain sum of each stat over the room's furniture (Appeal is a house total, see <see cref="HouseRooms.HouseAppeal"/>).</param>
/// <param name="CrowdingComfort">−1 per cat above 4 (wiki House/Breeding pages).</param>
/// <param name="UnknownFurniture">Furniture ids the game data does not define: their effects are unknown.</param>
/// <param name="UnrecognisedFlags">Pieces whose trailing save values differ from the (n, 1, 1) seen so far; may be rare pieces.</param>
public sealed record RoomStats(
    string Room,
    string DisplayName,
    IReadOnlyList<PlacedFurniture> Furniture,
    IReadOnlyList<CatId> Cats,
    IReadOnlyDictionary<RoomStat, int> FurnitureTotals,
    int CrowdingComfort,
    IReadOnlyList<string> UnknownFurniture,
    IReadOnlyList<string> UnrecognisedFlags,
    bool BreedingSuppressed)
{
    public int Stimulation => FurnitureTotals.GetValueOrDefault(RoomStat.Stimulation);
    public int Comfort => FurnitureTotals.GetValueOrDefault(RoomStat.Comfort) + CrowdingComfort;
    public int Health => FurnitureTotals.GetValueOrDefault(RoomStat.Health);
    public int Evolution => FurnitureTotals.GetValueOrDefault(RoomStat.Evolution);

    /// <summary>True when every piece is known and no piece has unrecognised flags.</summary>
    public bool IsComplete => UnknownFurniture.Count == 0 && UnrecognisedFlags.Count == 0;
}

/// <summary>All rooms of the house.</summary>
public sealed record HouseRooms(IReadOnlyList<RoomStats> Rooms, int HouseAppeal, int StoredFurniture, bool CatalogAvailable)
{
    /// <summary>The room with this save id, or null.</summary>
    public RoomStats? Find(string? room) => room is null ? null : Rooms.FirstOrDefault(r => r.Room == room);

    /// <summary>The room a cat is in, or null when the house state does not place it.</summary>
    public RoomStats? RoomOf(CatId cat) => Rooms.FirstOrDefault(r => r.Cats.Contains(cat));
}

/// <summary>
/// Works out room stats from the save. The rule is the one the wiki and the game's furniture guide describe: each
/// piece adds its effect values to the room it stands in, Appeal counts for the whole house, and Comfort drops by 1
/// for each cat above 4 in a room. Rare pieces are stronger in the game, but the save field that marks a piece as
/// rare is not known yet; such pieces are reported, not guessed (docs/BREEDING_FORMULAS.md §15).
/// </summary>
public static class RoomCalculator
{
    public const int CrowdingFreeCats = 4;

    /// <summary>Sums the furniture effects per room and for the house, adds the crowding penalty and lists unknown pieces (BREEDING_FORMULAS.md §15, ESTIMATED).</summary>
    public static HouseRooms Compute(SaveSnapshot snapshot, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(catalog);
        var placed = snapshot.Furniture.Where(f => !string.IsNullOrEmpty(f.Room)).ToList();
        var stored = snapshot.Furniture.Count - placed.Count;
        var catsByRoom = snapshot.House.GroupBy(h => h.Room, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(h => h.Cat).ToList(), StringComparer.Ordinal);
        var roomIds = placed.Select(f => f.Room).Concat(catsByRoom.Keys).Distinct(StringComparer.Ordinal)
            .OrderBy(RoomOrder).ThenBy(r => r, StringComparer.Ordinal).ToList();

        var rooms = new List<RoomStats>();
        foreach (var id in roomIds)
        {
            var pieces = placed.Where(f => f.Room == id).Select(f => new PlacedFurniture(f, catalog.Furniture(f.FurnitureId))).ToList();
            var totals = Enum.GetValues<RoomStat>().ToDictionary(s => s, s => pieces.Sum(p => p.Effect(s)));
            var cats = catsByRoom.GetValueOrDefault(id) ?? [];
            var unknown = pieces.Where(p => p.Info is null).Select(p => p.Placement.FurnitureId).ToList();
            var flags = pieces.Where(p => p.Placement.TrailingValues is not [_, 1, 1])
                .Select(p => $"{p.Name} ({string.Join(",", p.Placement.TrailingValues)})").ToList();
            var suppressed = pieces.Any(p => p.Info?.OtherEffects.ContainsKey("BreedSuppression") == true);
            rooms.Add(new RoomStats(id, DisplayName(id), pieces, cats, totals, -Math.Max(0, cats.Count - CrowdingFreeCats),
                unknown, flags, suppressed));
        }

        var appeal = rooms.Sum(r => r.FurnitureTotals[RoomStat.Appeal]);
        return new HouseRooms(rooms, appeal, stored, catalog.IsAvailable);
    }

    /// <summary>"Floor1_Large" → "Floor 1, large room"; "Attic" → "Attic".</summary>
    public static string DisplayName(string room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (room.StartsWith("Floor", StringComparison.Ordinal) && room.Length > 5 && char.IsDigit(room[5]))
        {
            var size = room.EndsWith("_Large", StringComparison.Ordinal) ? "large room" : room.EndsWith("_Small", StringComparison.Ordinal) ? "small room" : room[6..];
            return string.Create(CultureInfo.InvariantCulture, $"Floor {room[5]}, {size}");
        }

        return room.Replace('_', ' ');
    }

    private static int RoomOrder(string room) => room switch
    {
        "Floor1_Large" => 0,
        "Floor1_Small" => 1,
        "Floor2_Large" => 2,
        "Floor2_Small" => 3,
        "Attic" => 4,
        _ => 5,
    };
}
