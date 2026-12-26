using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.GameData;
using CatManager.Tests.Support;

namespace CatManager.Tests;

/// <summary>Damage per turn (BREEDING_FORMULAS.md §27).</summary>
public class DamageEstimateTests
{
    private static Dictionary<StatKind, int> Stats(int str = 5, int dex = 5, int intel = 5, int cha = 5) =>
        Enum.GetValues<StatKind>().ToDictionary(k => k, k => k switch { StatKind.Strength => str, StatKind.Dexterity => dex, StatKind.Intelligence => intel, StatKind.Charisma => cha, _ => 5 });

    private static AbilityInfo Hit(AttackDamage a) => new("x", "X", null, null, null) { Attack = a };

    private static readonly AttackDamage Basic = new(5, DamageScale.Melee, TakesAction: true, OncePerTurn: true);

    [Theory]
    [InlineData(DamageScale.Melee, 9, 5, 4)]
    [InlineData(DamageScale.Melee, 3, 5, -2)]
    [InlineData(DamageScale.MeleeAbility, 8, 5, 1)]
    [InlineData(DamageScale.MeleeAbility, 4, 5, -1)]
    [InlineData(DamageScale.Ranged, 5, 6, 0)] // seen in the game: Dexterity 6, Leech Shot still does 3
    [InlineData(DamageScale.Ranged, 5, 9, 2)]
    [InlineData(DamageScale.None, 9, 9, 0)]
    public void A_stat_adds_to_a_hit(DamageScale scale, int str, int dex, int bonus) =>
        Assert.Equal(bonus, DamageEstimate.Bonus(scale, Stats(str, dex)));

    [Fact]
    public void Brace_takes_from_every_hit_but_leaves_one()
    {
        Assert.Equal(9, DamageEstimate.PerUse(Basic, Stats(str: 9)));
        Assert.Equal(1, DamageEstimate.PerUse(Basic, Stats(str: 9), brace: 10));
        Assert.Equal(3, DamageEstimate.PerUse(new(2, DamageScale.None, Hits: 3), Stats(), brace: 10)); // many small hits
        Assert.Equal(15, DamageEstimate.PerUse(new(25, DamageScale.None), Stats(), brace: 10));        // one big one
        Assert.Equal(0, DamageEstimate.PerUse(new(1, DamageScale.Melee), Stats(str: 3)));
        Assert.Equal(4, DamageEstimate.PerUse(new(5, DamageScale.Melee, Halved: true), Stats(str: 7))); // (5 + 2 + 1) / 2
    }

    [Fact]
    public void A_turn_is_the_best_action_plus_what_the_mana_buys()
    {
        // Mana over 10 turns: 5 + 9 × 5 = 50.
        Assert.Equal(5, DamageEstimate.PerTurn([Hit(Basic)], Stats()));
        Assert.Equal(5, DamageEstimate.PerTurn([Hit(Basic), Hit(Basic with { Base = 3 })], Stats()));                 // one action a turn
        Assert.Equal(5 + (10 * 4 / 10.0), DamageEstimate.PerTurn([Hit(Basic), Hit(new(4, DamageScale.None, Mana: 5))], Stats()));
        Assert.Equal(5 + (5 * 8 / 10.0), DamageEstimate.PerTurn([Hit(Basic), Hit(new(8, DamageScale.None, Mana: 10))], Stats()));
        Assert.Equal(5 + 2, DamageEstimate.PerTurn([Hit(Basic), Hit(new(20, DamageScale.None, OncePerFight: true))], Stats()));
        Assert.Equal(5, DamageEstimate.PerTurn([Hit(Basic), Hit(new(4, DamageScale.None, Mana: 5))], Stats(intel: 0, cha: 0)));
        Assert.Equal(0, DamageEstimate.PerTurn([], Stats()));
    }

    [Fact]
    public void Health_is_the_main_enemies_only()
    {
        EnemyInfo E(int? health) => new("e", "E", health, null, false, [], []);
        Assert.Equal(400, DamageEstimate.Health([E(400), E(100), E(100)])); // the Man in the Moon and his hands
        Assert.Equal(500, DamageEstimate.Health([E(250), E(250)]));
        Assert.Equal(0, DamageEstimate.Health([]));
        Assert.Equal(0.5, DamageEstimate.Share(20, 400));
        Assert.Equal(1, DamageEstimate.Share(80, 400));
        Assert.Equal((400, 500, 600, 1000), (HouseBosses.Any.TotalHealth, HouseBosses.Find("guillotina_2")!.TotalHealth, HouseBosses.Find("guillotina_3")!.TotalHealth, HouseBosses.Find("pyrophina_vs_zaratana")!.TotalHealth));
    }

    [Theory]
    [InlineData("template melee_attack\n cost {\n infcantrip true\n mana 6\n }\n damage_instance {\n damage 3+bonus_melee_ability_damage\n }", "3 MeleeAbility 1 6")]
    [InlineData("template melee_attack\n target {\n multihit 2\n }", "5 Melee 2 0")]                      // the template's damage
    [InlineData("template melee_attack\n target {\n multihit_min 2\n multihit_max 6\n }\n damage_instance {\n heal 2\n }", null)] // Baptism heals
    [InlineData("template spawn\n cost {\n mana 4\n }", null)]                                            // Robo-Vac places something
    [InlineData("template melee_attack\n damage_instance {\n raw_damage X\n }", null)]                    // not a sum this reads
    [InlineData("variant_of Base\n target {\n multihit 3\n }", "7 None 3 5")]
    public void Damage_is_read_from_the_ability_its_base_or_its_template(string body, string? expected)
    {
        var catalog = GameCatalog.FromParts(GameTextTable.Parse("KEY,en\n"),
        [
            ("data/ability_templates/ability_templates.gon", GonParser.Parse("template_melee_attack {\n damage_instance {\n damage 5+bonus_melee_damage\n }\n}\ntemplate_spawn {\n damage_instance {\n damage 5\n }\n}\n")),
            ("data/abilities/a.gon", GonParser.Parse("Base {\n cost {\n infcantrip true\n mana 5\n }\n damage_instance {\n damage 7\n }\n}\nHit {\n " + body + "\n}\n")),
        ]);
        var a = catalog.Ability("Hit")!.Attack;
        Assert.Equal(expected, a is null ? null : FormattableString.Invariant($"{a.Base} {a.Scale} {a.Hits} {a.Mana}"));
    }

    [GameInstalledFact]
    public async Task Every_class_attack_and_every_cat_of_a_real_save_gives_a_sane_number()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        var read = catalog.AllAbilities.Where(a => a.Class is not null && a.Functions.HasFlag(AbilityFunction.Damage)).ToList();
        Assert.True(read.Count(a => a.Attack is not null) > 0.75 * read.Count);
        foreach (var c in catalog.Classes.Where(c => c.Id is "Fighter" or "Hunter" or "Mage" or "Medic" or "Tank" or "Thief" or "Necromancer" or "Butcher" or "Monk" or "Psychic"))
        {
            Assert.All(c.AttackPool, a => Assert.NotNull(catalog.Ability(a)!.Attack));
        }

        var colony = ColonyModel.Build(await new CatManager.SaveParser.SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!), catalog);
        Assert.All(colony.Cats.Values, c => Assert.InRange(DamageEstimate.PerTurn(c, catalog.Classes.FirstOrDefault(k => k.Id == c.Record.Collar), catalog), 0, 80));
    }
}
