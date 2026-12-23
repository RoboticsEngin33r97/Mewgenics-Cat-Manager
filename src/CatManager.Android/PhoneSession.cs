using CatManager.Core.Models;
using CatManager.Skia;
using CatManager.Sync;

namespace CatManager.Phone;

/// <summary>Pairing, syncing and what to tell the user about it; shared by the pages. Use on the UI thread.</summary>
internal sealed class PhoneSession
{
    private string? _message;
    private bool _again;

    /// <summary>Null until <see cref="OpenAsync"/> is done.</summary>
    public PhoneCats? Cats { get; private set; }

    public bool Busy { get; private set; }

    /// <summary>0 to 1 while the game's files are being fetched.</summary>
    public double? Progress { get; private set; }

    public bool IsPaired => Cats?.Library.Computer is not null;

    /// <summary>A message, and when the phone last agreed with the computer.</summary>
    public string Status
    {
        get
        {
            if (Busy)
            {
                return _message ?? "";
            }

            var library = Cats?.Library;
            var synced = library?.OpenSave is { } key ? library.Save(key)?.SyncedUtc.ToLocalTime() : null;
            return string.Join("\n", new[]
            {
                _message ?? Cats?.ArtProblem ?? (IsPaired ? null : "Pair with your computer to see your cats."),
                library?.PendingEdits is > 0 and var n ? (n == 1 ? "1 change is" : $"{n} changes are") + " waiting for the computer" : null,
                synced is { } t ? $"Last synced {t:g}" : null,
            }.OfType<string>());
        }
    }

    /// <summary>The status changed.</summary>
    public event Action? Changed;

    /// <summary>Other cats, or other art, than before.</summary>
    public event Action? CatsChanged;

    /// <summary>Notes, tags or favourites may have changed, here or on the computer.</summary>
    public event Action? NotesChanged;

    private void Say(string? message, bool busy)
    {
        _message = message;
        Busy = busy;
        Progress = null;
        Changed?.Invoke();
    }

    public void Fail(Exception ex)
    {
        global::Android.Util.Log.Error("CatManager", ex.ToString());
        Say("Something went wrong: " + ex.Message, false);
    }

    /// <summary>What is chosen in the Breeding Planner.</summary>
    public PairChoice Pair { get; } = new();

    /// <summary>What pairs are ranked by.</summary>
    public RankChoice Ranking { get; } = new();

    /// <summary>Puts a ranked pair in the planner, with the Stimulation it was ranked with.</summary>
    public void PlanPair(CatId a, CatId b, int stimulation)
    {
        (Pair.A, Pair.B, Pair.Room) = (a, b, null);
        Pair.Stimulation = stimulation.ToString(System.Globalization.CultureInfo.InvariantCulture);
        UseSharedRoom();
    }

    /// <summary>Puts a cat in the planner, and lets the other parent go when the two cannot pair.</summary>
    public void PlanWith(CatId cat)
    {
        if (Cats?.Colony is not { } colony || !colony.Cats.TryGetValue(cat, out var chosen) || Pair.A == cat || Pair.B == cat)
        {
            return;
        }

        var other = Pair.B is { } b ? colony.Cats.GetValueOrDefault(b) : null;
        (Pair.A, Pair.B) = (cat, other is not null && PairPlanner.SexesMatch(chosen, other) ? other.Id : null);
        UseSharedRoom();
    }

    /// <summary>Parents in the same room: that is where the game would breed them.</summary>
    public void UseSharedRoom()
    {
        if (Pair is { A: { } a, B: { } b } && Cats?.Planner?.SharedRoom(a, b) is { } room)
        {
            Pair.Room = room.Room;
        }
    }

    /// <summary>Opens the phone's own copy.</summary>
    public async Task OpenAsync()
    {
        Say("Opening…", true);
        try
        {
            Cats = await Task.Run(async () =>
            {
                var cats = new PhoneCats();
                await cats.LoadAsync();
                return cats;
            });
            Say(null, false);
            CatsChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    /// <returns>True when paired.</returns>
    public async Task<bool> PairAsync(PairingLink link)
    {
        // Coming back from the camera, the app may just have begun a sync with the old computer.
        while (Busy)
        {
            await Task.Delay(100);
        }

        if (Cats is not { } cats)
        {
            return false;
        }

        Say("Pairing…", true);
        try
        {
            var name = $"{DeviceInfo.Manufacturer} {DeviceInfo.Model}";
            var paired = await Task.Run(() => cats.Library.PairAsync(link, name));
            Say(paired ? null : "The computer did not answer. Is the phone on the same network, and does Windows let the app through its firewall?", false);
            return paired;
        }
        catch (SyncRefusedException)
        {
            Say("The code was used or is too old. Make a new one on the computer.", false);
        }
        catch (IOException)
        {
            Say("The connection was lost. Try again.", false);
        }
        catch (Exception ex)
        {
            Fail(ex);
        }

        return false;
    }

    public async Task SyncAsync()
    {
        if (Cats is not { } cats || Busy)
        {
            _again = Busy; // what was edited just now may have missed the sync under way
            return;
        }

        _again = false;
        Say("Syncing…", true);
        try
        {
            var progress = new Progress<SyncProgress>(p =>
            {
                if (Busy)
                {
                    Progress = p.BytesTotal == 0 ? 0 : (double)p.BytesDone / p.BytesTotal;
                    _message = $"Fetching the game's files: {p.BytesDone >> 20} of {p.BytesTotal >> 20} MB";
                    Changed?.Invoke();
                }
            });
            var outcome = await Task.Run(() => cats.Library.SyncAsync(progress));
            var message = outcome switch
            {
                SyncOutcome.NotPaired => "This phone is not paired with a computer.",
                SyncOutcome.Offline => "The computer is not reachable. Showing the phone's own copy.",
                _ => null,
            };
            var other = await Task.Run(cats.LoadAsync);
            Say(message, false);
            (other ? CatsChanged : NotesChanged)?.Invoke();
            if (_again && outcome == SyncOutcome.Synced && cats.Library.PendingEdits > 0)
            {
                await SyncAsync();
            }
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    /// <summary>Saves edited notes on the phone at once, and sends them if the computer is there.</summary>
    /// <returns>The notes as they are now.</returns>
    public CatNotes Save(long cat, CatNotes shown, CatNotes typed)
    {
        if (Cats?.Library is not { OpenSave: { } key } library)
        {
            return shown;
        }

        var before = library.Notes(key, cat);
        var now = library.Edit(key, cat, shown, typed);
        if (!now.SameAs(before))
        {
            NotesChanged?.Invoke();
            Changed?.Invoke();
            _ = SyncAsync();
        }

        return now;
    }

    /// <summary>The user came back to the app: see what the computer has now.</summary>
    public void Resumed()
    {
        if (IsPaired && !Busy)
        {
            _ = SyncAsync();
        }
    }

    /// <summary>Whether the phone may keep the game's files. No deletes them at once.</summary>
    public async Task KeepGameDataAsync(bool keep)
    {
        if (Cats is not { } cats || cats.Library.KeepGameData == keep)
        {
            return;
        }

        cats.Library.KeepGameData = keep;
        if (keep)
        {
            await SyncAsync();
            return;
        }

        try
        {
            await Task.Run(cats.LoadAsync);
            Say("The game's files were deleted from the phone.", false);
            CatsChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }
}
