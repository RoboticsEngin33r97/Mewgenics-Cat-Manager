using System.Buffers.Binary;
using System.Text;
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

    /// <summary>Reads which room each cat in the house is in.</summary>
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
/// Then statuses, weather and the party's classes, which are not interpreted, and to the end of the record: the team name
/// (wide string, empty until the party sets out), u64 line-up count and line-up count × u64 cat key (fallen cats included).
/// Worked out for this project on save 1.1 and checked against the cats' OnAdventure flag.
/// </summary>
public static class AdventureStateReader
{
    public const uint SupportedVersion = 5;
    private const int MaxMembers = 16;
    private const int MaxNameLength = 128;

    /// <summary>Reads the cats of the current adventure party.</summary>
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

        var rest = r.Position;
        return Tail(data, rest, members) is { } tail
            ? new AdventureParty(version, members, tail.Start - rest, tail.Name.Length == 0 ? null : tail.Name, tail.Lineup)
            : new AdventureParty(version, members, r.Remaining);
    }

    /// <summary>
    /// The team name and line-up, found from the end of the record because the part before them varies. Null when the end
    /// does not have that form.
    /// </summary>
    private static (string Name, List<CatId> Lineup, int Start)? Tail(byte[] data, int from, List<CatId> members)
    {
        for (var n = MaxMembers; n > 0; n--)
        {
            var count = data.Length - (8 * (n + 1));
            if (count < from + 8 || BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(count)) != (ulong)n)
            {
                continue;
            }

            var lineup = Enumerable.Range(1, n).Select(i => new CatId(BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(count + (8 * i))))).ToList();
            if (lineup.Any(c => c.Value <= 0) || lineup.Distinct().Count() != n || !members.All(lineup.Contains))
            {
                continue;
            }

            for (var length = 0; length <= MaxNameLength && count - 8 - (2 * length) >= from; length++)
            {
                var start = count - 8 - (2 * length);
                if (BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(start)) != (ulong)length)
                {
                    continue;
                }

                var name = Encoding.Unicode.GetString(data, start + 8, 2 * length);
                if (!name.Any(char.IsControl))
                {
                    return (name.Trim(), lineup, start);
                }
            }
        }

        return null;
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

    /// <summary>Reads one furniture row: which piece and which room it stands in (empty room = in storage).</summary>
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

/// <summary>
/// <c>files/npc_progress</c>: u32 header (38 on save 1.1), then one block per NPC:
/// { u64 reached count, reached count × { string step id, u32 (1) }, string next step id,
/// u32 (0), u32 cats counted toward the next step, u32, u8, u32, bool accepting cats, bool unlocked, 36 bytes not understood }.
/// Other data follows the NPC blocks; reading stops at the first block that does not fit.
/// Worked out for this project on save 1.1 (game 1.1): the counts match the cats each NPC was sent (cat status bits).
/// </summary>
public static class NpcProgressReader
{
    private const int MaxSteps = 512;
    private const int MaxNpcs = 32;
    private const int TrailerBytes = 36;

    /// <summary>Reads each character's favor progress; stops at the first block that does not fit.</summary>
    public static IReadOnlyList<NpcProgress> Read(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var r = new SaveByteReader(data);
        r.ReadUInt32("npc_progress.header");
        var list = new List<NpcProgress>();
        while (list.Count < MaxNpcs && r.Remaining > 0)
        {
            var start = r.Position;
            if (TryBlock(data, start) is not { } block)
            {
                break;
            }

            list.Add(block.Progress);
            r = new SaveByteReader(data, block.End);
        }

        return list;
    }

    private static (NpcProgress Progress, int End)? TryBlock(byte[] data, int start)
    {
        try
        {
            var r = new SaveByteReader(data, start);
            var reached = r.ReadUInt64("npc_progress.reached");
            if (reached > MaxSteps)
            {
                return null;
            }

            var steps = new List<string>();
            for (var i = 0UL; i < reached; i++)
            {
                var id = r.ReadString("npc_progress.step");
                if (!IsId(id))
                {
                    return null;
                }

                steps.Add(id);
                r.ReadUInt32("npc_progress.step_count");
            }

            var next = r.ReadString("npc_progress.next");
            if (!IsId(next))
            {
                return null;
            }

            r.ReadUInt32("npc_progress.b");
            var progress = r.ReadInt32("npc_progress.progress");
            r.ReadUInt32("npc_progress.c");
            r.ReadByte("npc_progress.d");
            r.ReadUInt32("npc_progress.e");
            var accepting = r.ReadBool("npc_progress.accepting");
            var unlocked = r.ReadBool("npc_progress.unlocked");
            r.Skip(TrailerBytes, "npc_progress.trailer");
            return progress < 0 ? null : (new NpcProgress(steps, next, progress, accepting, unlocked), r.Position);
        }
        catch (SaveFormatException)
        {
            return null;
        }
    }

    private static bool IsId(string s) =>
        s.Length is > 0 and <= 64 && s.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');
}

/// <summary>
/// <c>files/unlocks</c>: u32 version (3 on save 1.1), then lists to the end of the record, each u64 count and count ×
/// string (u64 length + ASCII). Save 1.1 has seven. Worked out for this project; see <see cref="SaveUnlocks"/>.
/// </summary>
public static class UnlocksReader
{
    public const uint SupportedVersion = 3;
    private const int MaxLists = 64;
    private const int MaxItems = 4096;

    public static SaveUnlocks Read(byte[] data)
    {
        var r = new SaveByteReader(data);
        var version = r.ReadUInt32("unlocks.version");
        if (version != SupportedVersion)
        {
            throw new SaveFormatException("unlocks.version", 0, $"unsupported version {version}");
        }

        var lists = new List<IReadOnlyList<string>>();
        while (!r.AtEnd)
        {
            if (lists.Count >= MaxLists)
            {
                throw new SaveFormatException("unlocks", r.Position, "too many lists");
            }

            var count = r.ReadUInt64("unlocks.count");
            if (count > MaxItems)
            {
                throw new SaveFormatException("unlocks.count", r.Position - 8, $"implausible count {count}");
            }

            var items = new List<string>((int)count);
            for (var i = 0UL; i < count; i++)
            {
                items.Add(r.ReadString("unlocks.id"));
            }

            lists.Add(items);
        }

        return new SaveUnlocks(version, lists);
    }
}
