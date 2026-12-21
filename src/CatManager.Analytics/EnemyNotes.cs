namespace CatManager.Analytics;

/// <summary>
/// What the wiki says works against a boss or miniboss and what to watch out for, in this app's own short words.
/// DOCUMENTED: each fight's wiki page (mewgenics.wiki.gg), read on 21 Dec 2026; <see cref="Edited"/> is the page's
/// "last edited" date then. The pages say their strategy sections are advice; the app shows them as such.
/// </summary>
/// <param name="Weak">What works against it.</param>
/// <param name="Danger">What it is immune to, or what to avoid.</param>
/// <param name="Page">The wiki page title (spaces as underscores).</param>
public sealed record EnemyNote(string Weak, string Danger, string Page, string Edited)
{
    public string Url => "https://mewgenics.wiki.gg/wiki/" + Page;

    /// <summary>The page title as the wiki shows it.</summary>
    public string Title => Uri.UnescapeDataString(Page).Replace('_', ' ');
}

/// <summary>The wiki notes per fight, keyed by the map file's encounter id, or "&lt;chapter&gt;/boss" for a chapter's unnamed boss.</summary>
public static class EnemyNotes
{
    /// <summary>The note for a fight, or null when there is none.</summary>
    public static EnemyNote? For(string chapterId, string encounterId) =>
        Notes.GetValueOrDefault(encounterId == "boss" ? chapterId + "/boss" : encounterId);

    /// <summary>Every key, for tests.</summary>
    public static IEnumerable<string> Keys => Notes.Keys;

    private static readonly Dictionary<string, EnemyNote> Notes = new(StringComparer.Ordinal)
    {
        // Act 1
        ["radicalrat"] = new("It has no melee attack, so close in. Fire sets off its bombs; spiderlings can clear bombs.",
            "Fire tiles and fire damage detonate the bombs near your cats. In Turtle form it cannot be hurt on its last turn.", "Radical_Rat", "2 Dec 2026"),
        ["queenhippo"] = new("Strip her Brace (Bloodletting, Reset, Dealer with Enema) and she goes down; ranged cats do well; slow, stun, freeze and pushes stall her.",
            "Brace soaks every hit until it is removed.", "Queen_Hippo", "2 Dec 2026"),
        ["fightercat"] = new("Spread out and let him come; he does not charge cats he cannot see (tall grass).",
            "Chain Dash, and Spin hits every cat next to him.", "Magnus", "2 Dec 2026"),
        ["huntercat"] = new("Burn, blow or freeze away the tall grass; Marked, Flea Shot and trap-revealing passives help; hitting a trap disarms it.",
            "Bear traps and Lobbed Shot.", "Fenrir", "12 Dec 2026"),
        ["magecat"] = new("Hit her up close before she casts; moving her makes spells miss; freeze and stun lock her down.",
            "Freeze, Burn and Stun spells; a cat on its own is most at risk.", "Lucy", "2 Dec 2026"),
        ["tankcat"] = new("Stun, Immobile, Freeze or Charm stop her teleporting to her kittens.",
            "Area attacks hurt the kittens and anger her; Reap kills her outright.", "Maisie", "13 Dec 2026"),
        ["jestercat"] = new("No fixed weakness (Metronome is random); Stun, sleep, Freeze or Petrify waste his turns; end the fight quickly.",
            "Random strong spells, One Punch and Swallow up close.", "Arthur", "2 Dec 2026"),
        ["sewers/boss"] = new("Keep at range; Immobile, Stun or sleep stop his dash; Tanks, Thieves and damage over time do well; knockback stops the trample.",
            "Trample through the line (2×2); Fighters match up poorly.", "Boris", "2 Dec 2026"),
        ["flushmaster"] = new("Ice freezes it (it is always Wet); slow a strong team or use Marked.",
            "Immune to Burn; a 10-tile push into spiked rocks. In snow it is replaced by Frostbiter.", "Flushmaster", "2 Dec 2026"),
        ["ratking"] = new("Stun, Freeze or Petrify buy free turns; Bloodletting; knockback and piercing hits; charm his summons.",
            "Below 70 HP he gains Brace and damage, dashes and spawns rats and poop.", "Rat_King", "2 Dec 2026"),
        ["junkyard/boss"] = new("Knock them into each other; kill Chubs first if you can; Chubs' spin leaves an opening.",
            "Poison and creep shots; after Chubs dies Nubs can Nuke for 50.", "Chubs_%26_Nubs", "2 Dec 2026"),
        ["cancreeper"] = new("In phase 1 only hits from the front land; ranged hits that are not projectiles and Electric work from any side.",
            "Immune to tile effects; blocks physical hits and statuses from the sides and back.", "Can_Creeper", "2 Dec 2026"),
        ["trampy"] = new("Cleanse, Purr and Bloodletting undo his drinks and statuses.",
            "Misses 20 % of the time but drinks buff him; poison, Blind and Slow; his punch can down a frail cat.", "Trampy", "2 Dec 2026"),
        ["caves/boss"] = new("Fire breaks webs and knockback frees webbed cats.",
            "Immune to webs; spawns spiderlings; enrages when hit from behind.", "Spinnerette", "4 Dec 2026"),
        ["slime"] = new("Area attacks and Scatter Shot hit the splits; brambles do more to Wet slimes.",
            "Splits into four, and each of those into four (192 HP in all).", "Big_Slime", "2 Dec 2026"),
        ["boneyard/boss"] = new("Holy damage; damage over time and Thorns; Reap or Black Shard get round its possession.",
            "Backflips when targeted; at 1 HP it possesses a cat.", "Dybbuk", "2 Dec 2026"),
        ["mamamaggot"] = new("Kill the maggots before they grow (grown: 8× health, 2× damage).",
            "Trample, and maggots that swap and stun.", "Mama_Maggot", "2 Dec 2026"),
        ["meatworld/boss"] = new("Damage over time and Poison; a sturdy cat or Holy Shield takes his orders; in phase 2 Immobile, Stun or Slow stop his jump.",
            "Statuses are cleared when the phase changes; heavy hits up close.", "Throbbing_King", "2 Dec 2026"),

        // Act 2
        ["zodiac"] = new("Stun or sleep stop his shots; bait him with objects or familiars; shoot from afar.",
            "A 7-damage shot.", "Zodiac", "11 Dec 2026"),
        ["gambit"] = new("Hit the die when it shows 4 or more; Confusion makes him hit himself; destroying the die works.",
            "Roll 6, Wrath: ten explosions and Burn 3.", "Gambit", "2 Dec 2026"),
        ["thiefcat"] = new("Area hits, familiars and actions that are not attacks use up his backflips.",
            "Dodges by backflipping; poison in melee.", "Dack", "2 Dec 2026"),
        ["clericcat"] = new("Keep out of her reach; Slow, Immobile and Fear; anti-charm items help.",
            "Starts with 2 Holy Shields; her lick charms a cat next to her.", "Marshmallow", "2 Dec 2026"),
        ["butchercat"] = new("Keep your distance: he moves only one tile.",
            "His meat hook pulls cats in a straight line and makes them Bleed; a spinning cleave.", "Gein", "4 Dec 2026"),
        ["necrocat"] = new("Destroy the corpses; area and piercing hits; kill in one blow to stop Rebirth.",
            "Raises downed cats and comes back while other enemies live.", "Morana", "2 Dec 2026"),
        ["crater/boss"] = new("Stay off its sides; Fear moves it before it strikes; Stun resets its cycle; Solar Flare.",
            "Consume kills outright; Rampage makes cats Immobile; Howl stuns; Pukewave poisons.", "Crater_Maker", "2 Dec 2026"),
        ["rockybobo"] = new("Attacks that ignore shields; Poison, Bleed and Burn get through.",
            "Flings rocks in a line; Slam knocks back; trample.", "Rocky_Bobo", "9 Dec 2026"),
        ["infestedduo"] = new("Ranged and burst damage; Fire; Stun stops the sprouts; keep few sprouts alive.",
            "Immune to Poison; each sprout gives it an extra turn and can possess a cat next to it.", "Infested_Pair", "2 Dec 2026"),
        ["bunker/boss"] = new("Block his washers; Cleanse or Hose Off undo Mind Control.",
            "Charms cats (Mind Control); immune to knockback; calls cultists.", "Johnny", "2 Dec 2026"),
        ["lenny"] = new("Stun and Slow; abilities that pull or trap him.",
            "Grabs a cat and can squeeze it to death; cannot be charmed.", "Lenny", "2 Dec 2026"),
        ["bumblefoot"] = new("Cats with more than 5 Speed act before Bone Spurt; Blind; hit its back while it is down.",
            "Immune to knockback; Feast kills; Fart poisons and knocks back.", "Bumblefoot", "2 Dec 2026"),
        ["moon/boss"] = new("Lure the hands to the middle; ram the head to break its Brace; Bruise and Brace removal.",
            "Breath pushes 10 tiles; the hands grab cats; charms below 25 % health.", "The_Man_in_the_Moon", "2 Dec 2026"),
        ["abandonedones"] = new("Kite the slow bodies; holy healing hurts them (Undead).",
            "The bodies hit hard and can cause lasting injuries; the heads Burn and Fear.", "The_Abandoned_Ones", "2 Dec 2026"),
        ["core/boss"] = new("Put out the candles with Water or wind; Stun or Confusion stop the rising.",
            "An instant-kill cone, lava and Burn, and a volley of 20 projectiles.", "The_Coven", "2 Dec 2026"),
        ["cerberubs"] = new("Stun cancels its attacks; Water or Cleanse for the Burn; Fear before you hit its back.",
            "Immune to Fire and Burn; spits lava when hurt; heals by mauling.", "Cerberubs", "2 Dec 2026"),
        ["dimensionx/boss"] = new("Watch its form and avoid what that form punishes; Stun and Freeze lock it; Mountain Form against knockback.",
            "Reflects projectiles, inverted knockback, Thorns; a form change clears your buffs and damage over time.", "Soahc", "2 Dec 2026"),

        // Act 3
        ["stacy"] = new("Build around the form she takes: ranged cats against Ice; Fire is her weakest form.",
            "Ice freezes melee cats; reflects projectiles; Bleeds cats that hit her up close; an extra turn.", "Stacy_Mutant", "6 Dec 2026"),
        ["spewer"] = new("Destroy the pills early; hit it diagonally to avoid its retaliation.",
            "Kinetic Spikes; tar, lava and creep tiles it is immune to.", "Spewer", "2 Dec 2026"),
        ["druidcat"] = new("Kill the crows first; charm or immobilize them; Gravity spells let you hit Draven safely.",
            "Heals and buffs with song; squirrel form hits several times.", "Draven", "2 Dec 2026"),
        ["monkcat"] = new("He moves only when you do: stall, then Stun (it holds when he is hit) and burst him.",
            "Counters every action, with Bruise or a magic blast along your row or column.", "Chan_Hung", "2 Dec 2026"),
        ["psychiccat"] = new("Melee cats; keep spellcasters behind others; Gravity grounds her.",
            "Punishes spellcasting with 10-tile pushes; two turns a round.", "Alice", "2 Dec 2026"),
        ["tinkerercat"] = new("Deal heavy damage early, before the Mech Suit arrives.",
            "The Mech Suit: barrages and trample.", "Franklin", "6 Dec 2026"),
        ["iceage/boss"] = new("Entangle every round, bear traps, knockback of 2 or more, ice tiles; stack Strength before phase 2.",
            "Eats cats next to him; strikes back at hits from the front or side; trample.", "Lord_Bunga", "2 Dec 2026"),
        ["iceelemental"] = new("Fire does double damage, Burn too; long-range attacks; spread out against Frost Breath.",
            "Immune to Ice; freezes cats next to it; slows with Blizzard.", "Frostbiter", "2 Dec 2026"),
        ["cavecatfamily"] = new("Spread damage across the family: the survivors gain Brace.",
            "Knockback and stuns, Slow and heals, bear traps.", "The_Rocksnows", "10 Dec 2026"),
        ["future/boss"] = new("Kill the fetuses early; Stun delays his change; shield-ignoring hits stop the nuke.",
            "Nukes for 50 at 50 HP; clones heal with magic.", "Hitler_II", "5 Dec 2026"),
        ["lightningelemental"] = new("Immobile stops its teleporting; Poison works well (it takes four turns a round).",
            "Immune to Electric; zaps that can stun; teleports far.", "Zapphauser", "2 Dec 2026"),
        ["drmangler"] = new("Focus Dr. Mangler; a cat immune to knockback stops the monster's charge.",
            "Killing the monster first enrages him; the monster tramples in a line.", "Dr._Mangler", "18 Dec 2026"),
        ["jurassic/boss"] = new("Immobile stops the legs moving; Reap or Black Shard remove legs; Entangle holds the head down.",
            "Earth stomps for 7.", "Dreadnoughtus", "20 Dec 2026"),
        ["dinocouple"] = new("Grapple or charm one so they cannot reach each other; Fear; separate them.",
            "Both counterattack hard (knockback, stun); the female enrages.", "Dino_Lovers", "2 Dec 2026"),
        ["theend/boss"] = new("Scatter Shot hits all nine tiles; keep a ranged cat to free captured ones; Thorns destroy tumors.",
            "Captures melee cats; turns spikes into Heralds.", "The_Mother", "2 Dec 2026"),
        ["thebloat"] = new("Stun or sleep stop the side beams; give melee cats extra movement; Mountain Form against knockback.",
            "Blood lasers at cats beside it build up Bleed; shockwaves; trampling peepers.", "The_Bloat", "2 Dec 2026"),
        ["endoftime/boss"] = new("Phase by phase: beat the clones first; Stun stops the Destroyer turning its shield (not the Child).",
            "Clones copy your cats; very strong holy and physical hits.", "The_Creator", "15 Dec 2026"),
    };
}
