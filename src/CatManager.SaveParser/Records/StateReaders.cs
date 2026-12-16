using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.SaveParser.Binary;

namespace CatManager.SaveParser.Records;

/// <summary>
/// <c>files/house_state</c>: u32 version (0), u32 count, then per cat
/// { u64 cat key, string room, 3 × f64 not yet understood }. Source: MewTree mewsave.py (MIT), checked on save 1.1.
/// </summary>
public static class HouseStateReader
{
    public const uint SupportedVersion = 0;
    private const int MaxCats = 4096;

    public static (uint Version, IReadOnlyList<HouseAssignment> Cats) Read(byte[] data)
    {
        var r = new SaveByteReader(data);
        var version = r.ReadUInt32("house_state.version");
        if (version != SupportedVersion)
        {
            throw new SaveFormatException("house_state.version", 0, $"unsupported version {version}");
        }

        var count = r.ReadUInt32("house_state.count");
        if (count > MaxCats)
        {
            throw new SaveFormatException("house_state.count", 4, $"implausible count {count}");
        }

        var list = new List<HouseAssignment>((int)count);
        for (var i = 0; i < count; i++)
        {
            list.Add(new HouseAssignment(
                new CatId(r.ReadInt64("house_state.cat")),
                r.ReadString("house_state.room"),
                r.ReadDouble("house_state.unknown_0"),
                r.ReadDouble("house_state.unknown_1"),
                r.ReadDouble("house_state.unknown_2")));
        }

        r.ExpectEnd("house_state");
        return (version, list);
    }
}

/// <summary>
/// <c>files/adventure_state</c>: u32 version (5 on save 1.1), u64 member count, member count × u64 cat key.
/// The remaining bytes (party classes, team name, map progress) are not interpreted.
/// Worked out for this project on save 1.1 and checked against the cats' OnAdventure flag.
/// </summary>
public static class AdventureStateReader
{
    public const uint SupportedVersion = 5;
    private const int MaxMembers = 16;

    public static AdventureParty Read(byte[] data)
    {
        var r = new SaveByteReader(data);
        var version = r.ReadUInt32("adventure_state.version");
        if (version != SupportedVersion)
        {
            throw new SaveFormatException("adventure_state.version", 0, $"unsupported version {version}");
        }

        var n = r.ReadCount64("adventure_state.members.size", 8, MaxMembers);
        var members = new List<CatId>(n);
        for (var i = 0; i < n; i++)
        {
            members.Add(new CatId(r.ReadInt64("adventure_state.member")));
        }

        return new AdventureParty(version, members, r.Remaining);
    }
}

/// <summary>
/// A row of the <c>furniture</c> table: u32 version (1), string furniture id, string aux, string room,
/// s32 x, s32 y, then trailing s32 values (3 on save 1.1) not yet understood.
/// Worked out for this project on save 1.1.
/// </summary>
public static class FurnitureReader
{
    public const uint SupportedVersion = 1;

    public static FurniturePlacement Read(long key, byte[] data)
    {
        var r = new SaveByteReader(data);
        var version = r.ReadUInt32("furniture.version");
        if (version != SupportedVersion)
        {
            throw new SaveFormatException("furniture.version", 0, $"unsupported version {version}");
        }

        var id = r.ReadString("furniture.id");
        var aux = r.ReadString("furniture.aux");
        var room = r.ReadString("furniture.room");
        var x = r.ReadInt32("furniture.x");
        var y = r.ReadInt32("furniture.y");
        if (r.Remaining % 4 != 0)
        {
            throw new SaveFormatException("furniture.trailing", r.Position, $"{r.Remaining} trailing bytes is not a whole number of s32");
        }

        var trailing = new int[r.Remaining / 4];
        r.ReadInt32s("furniture.trailing", trailing);
        return new FurniturePlacement(key, version, id, aux, room, x, y, trailing);
    }
}
