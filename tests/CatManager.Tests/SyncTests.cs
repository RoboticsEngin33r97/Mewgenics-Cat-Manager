using System.Net;
using System.Security.Cryptography;
using System.Text;
using CatManager.GameData;
using CatManager.GameData.Audio;
using CatManager.GameData.CatArt;
using CatManager.SaveParser;
using CatManager.Sync;
using CatManager.Tests.Support;

namespace CatManager.Tests;

public sealed class SyncTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "catmanager-sync-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static KeyValuePair<string, Func<byte[]>> Entry(string name, byte[] data) => KeyValuePair.Create<string, Func<byte[]>>(name, () => data);

    [Fact]
    public void Pack_gives_back_its_entries_and_shows_nothing_without_the_key()
    {
        var path = Path.Combine(_dir, "g.bin");
        var key = SecurePack.NewKey();
        var art = Encoding.ASCII.GetBytes("FWS-this-is-the-art-of-a-cat");
        SecurePack.Write(path, key, [Entry("swfs/catparts.swf", art), Entry("empty", [])]);

        var pack = SecurePack.Open(path, key);
        Assert.Equal(art, pack.Read("swfs/catparts.swf"));
        Assert.Empty(pack.Read("empty"));
        Assert.Equal(art.Length, pack.Size("swfs/catparts.swf"));

        var raw = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        Assert.DoesNotContain("catparts", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("this-is-the-art", raw, StringComparison.Ordinal);
        Assert.ThrowsAny<CryptographicException>(() => SecurePack.Open(path, SecurePack.NewKey()));
    }

    [Fact]
    public void A_changed_pack_is_refused_and_a_failed_write_keeps_the_old_one()
    {
        var path = Path.Combine(_dir, "g.bin");
        var key = SecurePack.NewKey();
        SecurePack.Write(path, key, [Entry("a", [1, 2, 3])]);
        Assert.Throws<IOException>(() => SecurePack.Write(path, key, [Entry("a", [9]), KeyValuePair.Create<string, Func<byte[]>>("b", () => throw new IOException("network lost"))]));
        Assert.Equal([1, 2, 3], SecurePack.Open(path, key).Read("a"));
        Assert.Single(Directory.GetFiles(_dir));

        var bytes = File.ReadAllBytes(path);
        bytes[48 + 12] ^= 1; // first byte of the first entry
        File.WriteAllBytes(path, bytes);
        Assert.ThrowsAny<CryptographicException>(() => SecurePack.Open(path, key).Read("a"));
        File.WriteAllBytes(path, [1, 2, 3]);
        Assert.Throws<InvalidDataException>(() => SecurePack.Open(path, key));
    }

    private static CatNotes N(string note, bool favorite = false, params string[] tags) => new(note, tags, favorite);

    [Fact]
    public void Edits_of_both_devices_are_joined()
    {
        var common = N("old", false, "tank", "sell");
        var merged = NotesMerge.Merge(common, N("old", false, "tank", "sell", "pc"), N("new", true, "Tank", "phone"));
        Assert.Equal("new", merged.Note);
        Assert.True(merged.Favorite);
        Assert.Equal(["tank", "pc", "phone"], merged.Tags);

        Assert.Equal("pc", NotesMerge.Merge(common, N("pc"), common).Note);
        Assert.False(NotesMerge.Merge(N("", true), N("", false), N("", true)).Favorite); // only the computer changed it
        Assert.Equal("pc", NotesMerge.Merge(common, N("pc"), N("")).Note); // text wins over a deletion
        Assert.Equal("", NotesMerge.Merge(common, common, N("")).Note);
    }

    [Fact]
    public void A_note_changed_on_both_devices_keeps_both_texts_once()
    {
        var common = N("old");
        var merged = NotesMerge.Merge(common, N("pc"), N("phone"));
        Assert.StartsWith("pc", merged.Note, StringComparison.Ordinal);
        Assert.EndsWith("phone", merged.Note, StringComparison.Ordinal);

        // The answer was lost and the phone sends the same edit again.
        Assert.Equal(merged.Note, NotesMerge.Merge(common, merged, N("phone")).Note);
    }

    [Fact]
    public void Line_ends_of_the_two_systems_are_not_an_edit()
    {
        var windows = new CatNotes("one\r\ntwo", [], false);
        var android = new CatNotes("one\ntwo", [], false);
        Assert.True(windows.SameAs(android));
        Assert.Equal("one\ntwo\nthree", NotesMerge.Merge(android, windows, android with { Note = "one\ntwo\nthree" }).Note);
        Assert.Equal(windows.Note, NotesMerge.Merge(windows, windows, android).Note);
    }

    [Fact]
    public void Pairing_link_survives_the_qr_code_and_rejects_others()
    {
        var link = new PairingLink(["192.168.1.5", "10.0.0.2"], 47821, new string('a', 64), "c0de");
        var read = PairingLink.Parse(link.ToString())!;
        Assert.Equal(link.Hosts, read.Hosts);
        Assert.Equal((link.Port, link.Fingerprint, link.Code), (read.Port, read.Fingerprint, read.Code));
        Assert.Null(PairingLink.Parse("https://example.com/pair?h=1.2.3.4&p=1&f=a&c=b"));
        Assert.Null(PairingLink.Parse("mewcats://pair?h=192.168.1.5&p=99999&f=" + new string('a', 64) + "&c=x"));
        Assert.Null(PairingLink.Parse(null));
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("192.168.0.7", true)]
    [InlineData("172.31.1.1", true)]
    [InlineData("::ffff:10.1.2.3", true)]
    [InlineData("fe80::1", true)]
    [InlineData("172.32.1.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2001:4860:4860::8888", false)]
    public void Only_the_home_network_is_served(string address, bool local) =>
        Assert.Equal(local, SyncIdentity.IsLocalNetwork(IPAddress.Parse(address)));

    private sealed class Computer : ISyncSource
    {
        public SharedSave? Save { get; set; } = new("steam/a.sav", "v1", [1, 2, 3], ["tom"]);
        public Dictionary<string, Dictionary<long, CatNotes>> Notes { get; } = [];
        public Action<string>? OnRead { get; set; }
        public (GpakArchive, string)? Game { get; set; }

        public Computer() => Game = (Package(), "g1");

        public string Language => "en";
        public Func<Task>? BeforeMerge { get; set; }

        private GpakArchive Package()
        {
            var files = new Dictionary<string, byte[]>
            {
                ["data/catgen.gon"] = "faces { }"u8.ToArray(),
                ["swfs/catparts.swf"] = [5, 5],
                ["swfs/enemies.swf"] = [6],
                ["audio/voices/tom.gon"] = "Folder voices/tom SoundEffectGroups { Normal { files [a.wav] } }"u8.ToArray(),
                ["audio/voices/tom/a.wav"] = [7],
                ["audio/voices/other/a.wav"] = [8],
            };
            return GpakArchive.Over("test", files.Select(f => KeyValuePair.Create(f.Key, f.Value.LongLength)), n =>
            {
                OnRead?.Invoke(n);
                return files[n];
            });
        }

        public Task<SharedSave?> SaveAsync(CancellationToken ct) => Task.FromResult(Save);

        public async Task<Dictionary<long, CatNotes>> MergeNotesAsync(string saveKey, IReadOnlyList<NotesEdit> edits, CancellationToken ct)
        {
            if (BeforeMerge is { } hook)
            {
                await hook();
            }

            var notes = Notes.TryGetValue(saveKey, out var n) ? n : Notes[saveKey] = [];
            foreach (var e in edits)
            {
                notes[e.Cat] = NotesMerge.Merge(e.Common, notes.GetValueOrDefault(e.Cat) ?? CatNotes.Empty, e.Phone);
            }

            return new(notes);
        }
    }

    [Fact]
    public async Task Phone_pairs_syncs_and_works_without_the_computer()
    {
        byte[]? stored = null;
        using var identity = new SyncIdentity(null, b => stored = b);
        var pc = new Computer();
        pc.Notes["steam/a.sav"] = new() { [1] = N("from pc") };
        using var server = new SyncServer(identity, pc);
        server.Start(0, IPAddress.Loopback);
        var link = server.NewPairingLink() with { Hosts = ["127.0.0.1"] };

        var key = SecurePack.NewKey();
        using var phone = new PhoneLibrary(_dir, key) { KeepGameData = true };
        Assert.Equal(SyncOutcome.NotPaired, await phone.SyncAsync());
        Assert.True(await phone.PairAsync(link, "My\nphone"));
        Assert.Equal("Myphone", Assert.Single(identity.Phones).Name);
        await Assert.ThrowsAsync<SyncRefusedException>(() => phone.PairAsync(link, "thief")); // the code works once

        Assert.Equal(SyncOutcome.Synced, await phone.SyncAsync());
        Assert.Equal([1, 2, 3], phone.Save("steam/a.sav")!.Data);
        Assert.Equal("from pc", phone.Notes("steam/a.sav", 1).Note);
        Assert.Equal(["audio/voices/tom.gon", "audio/voices/tom/a.wav", "data/catgen.gon", "swfs/catparts.swf"], phone.Game!.EntryNames.Order(StringComparer.Ordinal));
        var oldView = phone.Game;

        // Away from home: the phone restarts, shows everything and takes edits.
        var port = server.Port;
        server.Stop();
        using var away = new PhoneLibrary(_dir, key) { KeepGameData = true };
        Assert.Equal([5, 5], away.Game!.Read("swfs/catparts.swf"));
        away.Edit("steam/a.sav", 1, N("from phone", true, "friend"));
        away.Edit("steam/a.sav", 2, N("second"));
        Assert.Equal(2, away.PendingEdits);
        Assert.Equal(SyncOutcome.Offline, await away.SyncAsync());
        pc.Notes["steam/a.sav"][1] = N("from pc", false, "home");
        pc.Save = pc.Save! with { Version = "v2", Data = [4], Voices = ["tom", "missing"] };

        // Home again: the computer restarts too and still knows the phone.
        using var again = new SyncIdentity(stored, _ => { });
        Assert.Equal(identity.Fingerprint, again.Fingerprint);
        using var server2 = new SyncServer(again, pc);
        server2.Start(port, IPAddress.Loopback);
        Assert.Equal(SyncOutcome.Synced, await away.SyncAsync());
        Assert.Equal(0, away.PendingEdits);
        Assert.Equal([4], away.Save("steam/a.sav")!.Data);
        Assert.Equal("from phone", pc.Notes["steam/a.sav"][1].Note);
        Assert.Equal(["home", "friend"], away.Notes("steam/a.sav", 1).Tags);
        Assert.Equal("second", pc.Notes["steam/a.sav"][2].Note);
        Assert.Equal([5, 5], oldView.Read("swfs/catparts.swf"));

        // Forgotten by the computer: no more data.
        again.Remove(again.Phones[0].Id);
        Assert.Equal(SyncOutcome.NotPaired, await away.SyncAsync());
        away.DeleteGameData();
        Assert.Null(away.Game);
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task A_lost_connection_keeps_what_came_and_the_next_sync_fetches_the_rest()
    {
        using var identity = new SyncIdentity(null, _ => { });
        var pc = new Computer();
        using var server = new SyncServer(identity, pc);
        server.Start(0, IPAddress.Loopback);
        var port = server.Port;
        pc.OnRead = n =>
        {
            if (n.EndsWith(".wav", StringComparison.Ordinal))
            {
                server.Stop();
            }
        };
        using var phone = new PhoneLibrary(_dir, SecurePack.NewKey()) { KeepGameData = true };
        Assert.True(await phone.PairAsync(server.NewPairingLink() with { Hosts = ["127.0.0.1"] }, "p"));
        Assert.Equal(SyncOutcome.Offline, await phone.SyncAsync());
        Assert.Equal([5, 5], phone.Game!.Read("swfs/catparts.swf"));
        Assert.False(phone.Game.Contains("audio/voices/tom/a.wav"));

        var asked = new List<string>();
        pc.OnRead = asked.Add;
        server.Start(port, IPAddress.Loopback);
        Assert.Equal(SyncOutcome.Synced, await phone.SyncAsync());
        Assert.Equal([7], phone.Game.Read("audio/voices/tom/a.wav"));
        Assert.DoesNotContain("swfs/catparts.swf", asked);
    }

    [Fact]
    public async Task Game_files_are_kept_only_when_the_user_says_so()
    {
        using var identity = new SyncIdentity(null, _ => { });
        using var server = new SyncServer(identity, new Computer());
        server.Start(0, IPAddress.Loopback);
        using var phone = new PhoneLibrary(_dir, SecurePack.NewKey());
        Assert.True(await phone.PairAsync(server.NewPairingLink() with { Hosts = ["127.0.0.1"] }, "p"));
        Assert.Equal(SyncOutcome.Synced, await phone.SyncAsync());
        Assert.NotNull(phone.OpenSave);
        Assert.False(File.Exists(Path.Combine(_dir, "g.bin")));

        phone.KeepGameData = true;
        Assert.Equal(SyncOutcome.Synced, await phone.SyncAsync());
        Assert.NotNull(phone.Game);

        phone.KeepGameData = false;
        Assert.Null(phone.Game);
        Assert.False(File.Exists(Path.Combine(_dir, "g.bin")));
    }

    [Fact]
    public async Task A_busy_computer_is_not_taken_for_an_absent_one()
    {
        using var identity = new SyncIdentity(null, _ => { });
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var serve = Task.Run(async () =>
        {
            using var tcp = await listener.AcceptTcpClientAsync();
            await Task.Delay(TimeSpan.FromSeconds(4)); // longer than an address that does not answer gets
            await using var tls = new System.Net.Security.SslStream(tcp.GetStream());
            await tls.AuthenticateAsServerAsync(identity.Certificate);
        });
        await using (var client = await SyncClient.ConnectAsync(["127.0.0.1"], ((IPEndPoint)listener.LocalEndpoint).Port, identity.Fingerprint))
        {
            Assert.NotNull(client);
        }

        await serve;
    }

    [Fact]
    public async Task An_edit_made_while_syncing_is_not_lost()
    {
        using var identity = new SyncIdentity(null, _ => { });
        var pc = new Computer();
        using var server = new SyncServer(identity, pc);
        server.Start(0, IPAddress.Loopback);
        using var phone = new PhoneLibrary(_dir, SecurePack.NewKey()) { KeepGameData = true };
        Assert.True(await phone.PairAsync(server.NewPairingLink() with { Hosts = ["127.0.0.1"] }, "p"));
        Assert.Equal(SyncOutcome.Synced, await phone.SyncAsync());
        phone.Edit("steam/a.sav", 1, N("one"));
        pc.BeforeMerge = () =>
        {
            pc.BeforeMerge = null;
            phone.Edit("steam/a.sav", 1, N("one two"));
            return Task.CompletedTask;
        };
        Assert.Equal(SyncOutcome.Synced, await phone.SyncAsync());
        Assert.Equal("one two", phone.Notes("steam/a.sav", 1).Note);
        Assert.Equal(SyncOutcome.Synced, await phone.SyncAsync());
        Assert.Equal("one two", pc.Notes["steam/a.sav"][1].Note);
        Assert.Equal(0, phone.PendingEdits);
    }

    [Fact]
    public async Task What_is_typed_survives_a_sync_that_changed_the_same_cat()
    {
        using var identity = new SyncIdentity(null, _ => { });
        var pc = new Computer();
        using var server = new SyncServer(identity, pc);
        server.Start(0, IPAddress.Loopback);
        using var phone = new PhoneLibrary(_dir, SecurePack.NewKey());
        Assert.True(await phone.PairAsync(server.NewPairingLink() with { Hosts = ["127.0.0.1"] }, "p"));
        Assert.Equal(SyncOutcome.Synced, await phone.SyncAsync());
        var key = phone.OpenSave!;
        var shown = phone.Notes(key, 1);

        // The page is open on the phone; meanwhile the computer writes on the same cat and a sync runs.
        pc.Notes[key] = new() { [1] = new("from the pc", ["pc"], true), [2] = new("", ["PC", "tank"], false) };
        Assert.Equal(SyncOutcome.Synced, await phone.SyncAsync());
        var saved = phone.Edit(key, 1, shown, new CatNotes("typed", CatNotes.ParseTags("tank; Tank ,  best breeder,"), false));
        Assert.Contains("from the pc", saved.Note, StringComparison.Ordinal);
        Assert.Contains("typed", saved.Note, StringComparison.Ordinal);
        Assert.Equal(["pc", "tank", "best breeder"], saved.Tags);
        Assert.True(saved.Favorite);
        Assert.Equal(1, phone.PendingEdits);
        Assert.Equal(["pc", "tank", "best breeder"], phone.Tags(key));

        Assert.Equal(SyncOutcome.Synced, await phone.SyncAsync());
        Assert.Equal(0, phone.PendingEdits);
        Assert.True(pc.Notes[key][1].SameAs(saved));

        // Saving the same again changes nothing.
        Assert.True(phone.Edit(key, 1, saved, saved).SameAs(saved));
        Assert.Equal(0, phone.PendingEdits);
    }

    [Fact]
    public async Task Strangers_and_impostors_get_nothing()
    {
        using var identity = new SyncIdentity(null, _ => { });
        using var server = new SyncServer(identity, new Computer());
        server.Start(0, IPAddress.Loopback);
        Assert.Null(await SyncClient.ConnectAsync(["127.0.0.1"], server.Port, new string('0', 64))); // another machine's certificate
        await using (var client = await SyncClient.ConnectAsync(["127.0.0.1"], server.Port, identity.Fingerprint))
        {
            var refused = await Assert.ThrowsAsync<SyncRefusedException>(() => client!.AskAsync(new SyncRequest(SyncOp.Save) { Token = "guess" }));
            Assert.True(refused.NotPaired);
        }

        var token = identity.Pair(identity.StartPairing(DateTimeOffset.UtcNow), "p", DateTimeOffset.UtcNow);
        await using var known = await SyncClient.ConnectAsync(["127.0.0.1"], server.Port, identity.Fingerprint);
        await Assert.ThrowsAsync<SyncRefusedException>(() => known!.AskAsync(new SyncRequest(SyncOp.GameFile) { Token = token, Name = "swfs/enemies.swf" })); // not on the phone's list
        Assert.Equal([5, 5], (await known!.AskAsync(new SyncRequest(SyncOp.GameFile) { Token = token, Name = "swfs/catparts.swf" })).Body);

        var late = identity.StartPairing(DateTimeOffset.UtcNow);
        Assert.Null(identity.Pair(late, "p", DateTimeOffset.UtcNow + SyncIdentity.PairingTime + TimeSpan.FromSeconds(1)));
        Assert.Equal("127.0.0.1", await SyncClient.FindAsync(server.Port, identity.Fingerprint, IPAddress.Loopback));
    }

    /// <summary>The real thing without a phone: the save and game files go through the server into the encrypted files, and cats are drawn and voiced from those alone.</summary>
    [GameInstalledFact]
    public async Task Real_cats_live_on_from_the_phones_encrypted_copy()
    {
        using var copy = await SaveWorkingCopy.CreateAsync(GameInstall.Save("steamcampaign01.sav")!);
        var original = await new SaveFileReader().ReadAsync(copy.DatabasePath);
        var pc = new Computer
        {
            Save = new("steam/a.sav", "v1", await copy.ToSingleFileAsync(), [.. original.Cats.Values.Select(c => c.Appearance.Voice).Distinct()]),
            Game = (GpakArchive.Open(GameInstall.Package!), "real"),
        };
        using var identity = new SyncIdentity(null, _ => { });
        using var server = new SyncServer(identity, pc);
        server.Start(0, IPAddress.Loopback);
        var key = SecurePack.NewKey();
        using (var first = new PhoneLibrary(_dir, key) { KeepGameData = true })
        {
            await first.PairAsync(server.NewPairingLink() with { Hosts = ["127.0.0.1"] }, "p");
            Assert.Equal(SyncOutcome.Synced, await first.SyncAsync());
        }

        server.Stop();
        using var phone = new PhoneLibrary(_dir, key) { KeepGameData = true };
        var file = Path.Combine(_dir, "opened.sqlite");
        await File.WriteAllBytesAsync(file, phone.Save("steam/a.sav")!.Data);
        var snapshot = await new SaveFileReader().ReadAsync(file);
        Assert.Equal(original.Cats.Count, snapshot.Cats.Count);
        var composer = CatArtComposer.Load(phone.Game!);
        var voices = new CatVoiceLibrary(phone.Game!);
        var catalog = GameCatalog.Load(phone.Game!, "en");
        Assert.Empty(catalog.LoadIssues);
        Assert.NotEmpty(catalog.Classes);
        foreach (var cat in snapshot.Cats.Values)
        {
            Assert.NotNull(composer.Pose(CatLook.From(cat.Appearance), "idleF", 0));
            var voice = voices.Voice(cat.Appearance.Voice)!;
            Assert.NotNull(voices.Clip(voice, voice.Group("Normal")!.Files[0]));
        }

        Assert.InRange(new FileInfo(Path.Combine(_dir, "g.bin")).Length, 5L << 20, 150L << 20);
        var bank = voices.Effects!;
        Assert.All(bank.Cues("Cat", "scratchearF").SelectMany(c => bank.Resolve(c.Group)).SelectMany(g => g.Files), f => Assert.NotNull(voices.Clip(bank.Folder, f)));
    }
}
