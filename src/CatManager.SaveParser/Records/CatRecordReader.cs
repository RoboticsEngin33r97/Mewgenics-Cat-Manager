using CatManager.Core.Models;
using CatManager.SaveParser.Binary;

namespace CatManager.SaveParser.Records;

/// <summary>
/// Reads a decompressed cat record field by field, in the order of the game's serializer
/// (glaiel::SerializeCatData), as documented by p0lymeric/mewgenics_analysis (cat.hexpat, MIT)
/// and cross-checked with MewTree (MIT). No string searching or guessing: the whole record must
/// be consumed exactly, otherwise it is rejected.
/// </summary>
public static class CatRecordReader
{
    /// <summary>Record format versions this reader has been verified against.</summary>
    public static readonly IReadOnlySet<uint> SupportedVersions = new HashSet<uint> { 19 };

    public const uint SupportedEquipmentVersion = 5;
    private const int MaxStatModifiers = 256;
    private const int MaxBossKills = 1024;
    private const int InjurySlots = 16;

    /// <summary>Decodes one decompressed cat record of a supported version. Every field is bounds-checked; a mismatch throws <see cref="SaveFormatException"/> naming the field.</summary>
    public static CatRecord Read(CatId id, byte[] data, string framing)
    {
        var r = new SaveByteReader(data);
        var version = r.ReadUInt32("version");
        if (!SupportedVersions.Contains(version))
        {
            throw new UnsupportedCatVersionException(version);
        }

        var entropy = r.ReadUInt64("entropy");
        var name = r.ReadWideString("name");
        var nameplate = r.ReadString("nameplate_symbol");
        var sexRaw = r.ReadUInt32("sex");
        var sexDup = r.ReadUInt32("sex_dup");
        var flags = (CatStatusBits)r.ReadUInt64("status_flags");
        var unknown2 = r.ReadString("unknown_2");
        var unknown3 = r.ReadUInt32("unknown_3");

        var personality = new CatPersonality(
            Libido: r.ReadDouble("libido"),
            Sexuality: r.ReadDouble("sexuality"),
            Lover: CatId.FromRaw(r.ReadInt64("lover_sql_key")),
            LoverAffinity: r.ReadDouble("lover_affinity"),
            Aggression: r.ReadDouble("aggression"),
            Rival: CatId.FromRaw(r.ReadInt64("hater_sql_key")),
            RivalAffinity: r.ReadDouble("hater_affinity"),
            Fertility: r.ReadDouble("fertility"));

        var appearance = ReadAppearance(r);

        Span<int> s = stackalloc int[StatBlock.Count];
        r.ReadInt32s("stats_heritable", s);
        var heritable = StatBlock.FromSpan(s);
        r.ReadInt32s("stats_delta_levelling", s);
        var levelling = StatBlock.FromSpan(s);
        r.ReadInt32s("stats_delta_injuries", s);
        var injuries = StatBlock.FromSpan(s);

        var lastInjuryStat = r.ReadString("last_injury_debuffed_stat");
        var campaign = ReadCampaign(r);
        var abilities = ReadAbilities(r);

        var equipment = new List<EquipmentSlotState>(5);
        foreach (var slot in Enum.GetValues<EquipmentSlot>())
        {
            equipment.Add(ReadEquipment(r, slot));
        }

        var collar = r.ReadString("collar");
        var level = r.ReadInt32("level");
        var coi = r.ReadDouble("coi");
        var birthday = r.ReadInt64("birthday");
        var deathday = r.ReadInt64("deathday_house");

        var bossCount = r.ReadCount64("house_boss_kills.size", 1, MaxBossKills);
        var bosses = new byte[bossCount];
        for (var i = 0; i < bossCount; i++)
        {
            bosses[i] = r.ReadByte("house_boss_kills");
        }

        var lifestageRaw = r.ReadUInt32("lifestage");
        var zones = r.ReadUInt64("cleared_zones");
        var act = r.ReadByte("completed_act");
        var chapter = r.ReadByte("completed_chapter");
        var difficulty = r.ReadByte("completed_difficulty");

        var injuryCounts = new int[InjurySlots];
        r.ReadInt32s("injuries", injuryCounts);
        r.ExpectEnd("cat record");

        return new CatRecord
        {
            Id = id,
            FormatVersion = version,
            BlobFraming = framing,
            Entropy = entropy,
            Name = name,
            NameplateSymbol = nameplate,
            Sex = (Sex)sexRaw,
            RawSex = sexRaw,
            RawSexDuplicate = sexDup,
            Flags = flags,
            Personality = personality,
            Appearance = appearance,
            Stats = new CatStats(heritable, levelling, injuries),
            LastInjuryDebuffedStat = lastInjuryStat,
            Campaign = campaign,
            Abilities = abilities,
            Equipment = equipment,
            Collar = collar,
            Level = level,
            CoefficientOfInbreeding = coi,
            Birthday = birthday,
            DeathdayHouse = deathday == -1 ? null : deathday,
            Lifestage = (Lifestage)lifestageRaw,
            RawLifestage = lifestageRaw,
            Progress = new CatProgress(bosses, zones, act, chapter, difficulty),
            Injuries = new CatInjuries(injuryCounts),
            Unknown = new CatUnknownFields(unknown2, unknown3),
        };
    }

    private static CatAppearance ReadAppearance(SaveByteReader r)
    {
        var texture = r.ReadInt32("body_parts.texture");
        var palette = r.ReadInt32("body_parts.palette");
        var collarPalette = r.ReadInt32("body_parts.collar_palette");
        var parts = new List<BodyPart>(14);
        foreach (var slot in Enum.GetValues<BodyPartSlot>())
        {
            var f = $"body_parts.{slot}";
            parts.Add(new BodyPart(slot, r.ReadInt32(f), r.ReadInt32(f), r.ReadInt32(f), r.ReadInt32(f), r.ReadInt32(f)));
        }

        var u0 = r.ReadInt32("body_parts.unknown_0");
        var u1 = r.ReadInt32("body_parts.unknown_1");
        var voice = r.ReadString("body_parts.voice");
        var pitch = r.ReadDouble("body_parts.pitch");
        return new CatAppearance(texture, palette, collarPalette, parts, u0, u1, voice, pitch);
    }

    private static CampaignState ReadCampaign(SaveByteReader r)
    {
        var hp = r.ReadInt32("campaign.hp");
        var dead = r.ReadBool("campaign.dead");
        var u0 = r.ReadBool("campaign.unknown_0");
        var u1 = r.ReadInt32("campaign.unknown_1");
        var at = r.Position;
        var n = r.ReadUInt32("campaign.event_stat_modifiers.size");
        if (n > MaxStatModifiers)
        {
            throw new SaveFormatException("campaign.event_stat_modifiers.size", at, $"implausible count {n}");
        }

        var mods = new List<StatModifier>((int)n);
        for (var i = 0; i < n; i++)
        {
            mods.Add(new StatModifier(r.ReadString("stat_modifier.expression"), r.ReadUInt32("stat_modifier.battles_remaining")));
        }

        return new CampaignState(hp, dead, u0, u1, mods);
    }

    private static CatAbilities ReadAbilities(SaveByteReader r)
    {
        static string[] Strings(SaveByteReader r, int n, string field)
        {
            var a = new string[n];
            for (var i = 0; i < n; i++)
            {
                a[i] = r.ReadString(field);
            }

            return a;
        }

        static PassiveSlot[] Passives(SaveByteReader r, string field)
        {
            var a = new PassiveSlot[2];
            for (var i = 0; i < 2; i++)
            {
                a[i] = new PassiveSlot(r.ReadString(field), r.ReadInt32(field + ".level"));
            }

            return a;
        }

        var basic = Strings(r, 2, "actives_basic");
        var accessible = Strings(r, 4, "actives_accessible");
        var inherited = Strings(r, 4, "actives_inherited");
        var passives = Passives(r, "passives");
        var disorders = Passives(r, "disorder_slots");
        return new CatAbilities(basic, accessible, inherited, passives, disorders);
    }

    private static EquipmentSlotState ReadEquipment(SaveByteReader r, EquipmentSlot slot)
    {
        var f = $"equipment.{slot}";
        var version = r.ReadUInt32(f + ".version");
        if (version != SupportedEquipmentVersion)
        {
            throw new SaveFormatException(f + ".version", r.Position - 4, $"unsupported equipment version {version}");
        }

        if (!r.ReadBool(f + ".has_equipment"))
        {
            return new EquipmentSlotState(slot, version, null);
        }

        var item = new EquipmentItem(
            Id: r.ReadString(f + ".name"),
            AuxString: r.ReadString(f + ".aux"),
            UsesLeft: r.ReadInt32(f + ".uses_left"),
            Unknown2: r.ReadInt32(f + ".unknown_2"),
            Unknown3: r.ReadInt32(f + ".unknown_3"),
            Unknown4: r.ReadInt32(f + ".unknown_4"),
            Unknown5: r.ReadByte(f + ".unknown_5"),
            TimesTakenOnAdventure: r.ReadByte(f + ".times_taken_on_adventure"));
        return new EquipmentSlotState(slot, version, item);
    }
}

/// <summary>The cat record has a format version this parser has not been verified against.</summary>
public sealed class UnsupportedCatVersionException : Exception
{
    public UnsupportedCatVersionException()
    {
    }

    public UnsupportedCatVersionException(string message)
        : base(message)
    {
    }

    public UnsupportedCatVersionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public UnsupportedCatVersionException(uint version)
        : base($"Cat record format version {version} is not supported (supported: 19).")
    {
        Version = version;
    }

    public uint Version { get; }
}
