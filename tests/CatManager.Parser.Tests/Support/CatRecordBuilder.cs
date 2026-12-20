using K4os.Compression.LZ4;

namespace CatManager.Parser.Tests.Support;

/// <summary>Builds a valid format-19 cat record with settable fields.</summary>
internal sealed class CatRecordBuilder
{
    public uint Version { get; set; } = 19;
    public string Name { get; set; } = "Testy";
    public uint Sex { get; set; } = 1;
    public uint SexDup { get; set; } = 1;
    public ulong Flags { get; set; } = 1 | (1UL << 1);
    public long Lover { get; set; } = -1;
    public long Rival { get; set; } = 7;
    public int[] Heritable { get; set; } = [7, 6, 5, 4, 3, 7, 6];
    public int[] Levelling { get; set; } = [1, 0, 2, 0, 0, 0, 1];
    public int[] InjuryStats { get; set; } = [-1, 0, 0, 0, 0, 0, 0];
    public int[] Injuries { get; set; } = [1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
    public int Hp { get; set; } = 0x3FFFFFFF;
    public bool CampaignDead { get; set; }
    public (string Expr, uint Battles)[] Modifiers { get; set; } = [("str+1", 1)];
    public string[] Accessible { get; set; } = ["Roll", "Fireball", "None", "None"];
    public (string Id, int Level)[] Passives { get; set; } = [("HotBlooded", 1), ("None", 1)];
    public (string Id, int Level)[] Disorders { get; set; } = [("Paranoia", 2), ("None", 1)];
    public string? WeaponItem { get; set; } = "Pipe";
    public uint EquipmentVersion { get; set; } = 5;
    public string Collar { get; set; } = "Mage";
    public int Level { get; set; } = 3;
    public double Coi { get; set; } = 0.125;
    public long Birthday { get; set; } = -2;
    public long Deathday { get; set; } = -1;
    public byte[] BossKills { get; set; } = []; // empty: not Super Retired
    public byte Act { get; set; } = 1;
    public byte Chapter { get; set; } = 3;
    public uint Lifestage { get; set; } = 1;
    public int[] PartIndices { get; set; } = [158, 143, 142, 1, 1, 1, 1, 5, 5, 3, 3, 301, 2, -2];
    public string Unknown2 { get; set; } = "None";
    public uint Unknown3 { get; set; } = 1;
    public byte[] Trailing { get; set; } = [];

    public byte[] Build()
    {
        var w = new LeWriter()
            .U32(Version).U64(0x1122334455667788).WStr(Name).Str("").U32(Sex).U32(SexDup).U64(Flags)
            .Str(Unknown2).U32(Unknown3)
            .F64(0.4).F64(0.05).I64(Lover).F64(0).F64(0.5).I64(Rival).F64(0.3).F64(1.1)
            .I32(186).I32(31).I32(51);
        for (var i = 0; i < 14; i++)
        {
            w.I32(PartIndices[i]).I32(186).I32(0).I32(i is >= 3 and <= 6 ? 1 : 0).I32(0);
        }

        w.I32(0).I32(0).Str("voice_a").F64(1.25);
        foreach (var v in Heritable) w.I32(v);
        foreach (var v in Levelling) w.I32(v);
        foreach (var v in InjuryStats) w.I32(v);
        w.Str("str").I32(Hp).Bool(CampaignDead).Bool(false).I32(0).U32((uint)Modifiers.Length);
        foreach (var (e, b) in Modifiers) w.Str(e).U32(b);
        w.Str("DefaultMove").Str("BasicAttack");
        foreach (var a in Accessible) w.Str(a);
        w.Str(Accessible[0]).Str("None").Str("None").Str("None");
        foreach (var (id, lvl) in Passives) w.Str(id).I32(lvl);
        foreach (var (id, lvl) in Disorders) w.Str(id).I32(lvl);
        for (var slot = 0; slot < 5; slot++)
        {
            w.U32(EquipmentVersion);
            if (slot == 3 && WeaponItem is not null)
            {
                w.Bool(true).Str(WeaponItem).Str("").I32(2).I32(0).I32(0).I32(0).U8(0).U8(4);
            }
            else
            {
                w.Bool(false);
            }
        }

        w.Str(Collar).I32(Level).F64(Coi).I64(Birthday).I64(Deathday).U64((ulong)BossKills.Length).Bytes(BossKills)
            .U32(Lifestage).U64(0b110).U8(Act).U8(Chapter).U8(0);
        foreach (var v in Injuries) w.I32(v);
        w.Bytes(Trailing);
        return w.ToArray();
    }

    /// <summary>Wraps a record the way the save stores it: u32 uncompressed size + LZ4 block.</summary>
    public static byte[] Compress(byte[] record, bool withCompressedLength = false)
    {
        var target = new byte[LZ4Codec.MaximumOutputSize(record.Length)];
        var n = LZ4Codec.Encode(record, 0, record.Length, target, 0, target.Length);
        var w = new LeWriter().I32(record.Length);
        if (withCompressedLength)
        {
            w.I32(n);
        }

        return w.Bytes(target[..n]).ToArray();
    }
}
