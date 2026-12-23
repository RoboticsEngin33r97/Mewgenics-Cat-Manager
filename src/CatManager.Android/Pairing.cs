using CatManager.Sync;

namespace CatManager.Phone;

/// <summary>The questions around pairing.</summary>
internal static class Pairing
{
    public static async Task OfferAsync(Page page, PhoneSession session, PairingLink link)
    {
        if (await page.DisplayAlertAsync("Pair with this computer?",
            $"The code points to {string.Join(", ", link.Hosts)}. Only pair with your own computer, from a code you just made there.", "Pair", "Cancel"))
        {
            await PairAsync(page, session, link);
        }
    }

    public static async Task PasteAsync(Page page, PhoneSession session)
    {
        var text = await page.DisplayPromptAsync("Pair with computer",
            "On the computer: Settings, Phone sync, Pair a phone. Scan the code with the phone's camera, or paste the link here.", "Pair", placeholder: "mewcats://pair?…");
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (PairingLink.Parse(text) is { } link)
        {
            await PairAsync(page, session, link);
        }
        else
        {
            await page.DisplayAlertAsync("Pair with computer", "That is not a pairing link.", "OK");
        }
    }

    private static async Task PairAsync(Page page, PhoneSession session, PairingLink link)
    {
        if (!await session.PairAsync(link))
        {
            await page.DisplayAlertAsync("Not paired", session.Status, "OK");
            return;
        }

        if (session.Cats is { Library.KeepGameData: false } && await page.DisplayAlertAsync("Moving, sounding cats?",
            "The phone needs the game's art and sounds for that: about 100 MB, copied from your computer, encrypted, readable only by this app. You can delete them at any time in Settings.",
            "Keep them here", "Only cat data"))
        {
            await session.KeepGameDataAsync(true);
            return;
        }

        await session.SyncAsync();
    }
}
