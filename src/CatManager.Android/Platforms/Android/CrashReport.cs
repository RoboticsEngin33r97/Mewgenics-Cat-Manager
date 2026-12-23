using Android.App;
using Android.Content;

namespace CatManager.Phone;

/// <summary>Remembers why the app stopped, to show it at the next start. Stays in the app's private folder.</summary>
internal static class CrashReport
{
    private const string SeenKey = "crash-seen";

    private static string File => Path.Combine(global::Android.App.Application.Context.NoBackupFilesDir!.AbsolutePath, "crash.txt");

    public static void Watch() => AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    {
        try
        {
            System.IO.File.WriteAllText(File, e.ExceptionObject.ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The app is going down anyway.
        }
    };

    /// <summary>What ended the app last time, once; null when nothing went wrong.</summary>
    public static string? Take()
    {
        string? text = null;
        if (System.IO.File.Exists(File))
        {
            text = System.IO.File.ReadAllText(File);
            System.IO.File.Delete(File);
        }

        // Crashes outside C# (drawing, sound, out of memory) are known only to Android itself, from Android 11.
        if (OperatingSystem.IsAndroidVersionAtLeast(30)
            && global::Android.App.Application.Context.GetSystemService(Context.ActivityService) is ActivityManager manager
            && manager.GetHistoricalProcessExitReasons(null, 0, 1) is [{ } last, ..]
            && last.Timestamp > Preferences.Get(SeenKey, 0L))
        {
            Preferences.Set(SeenKey, last.Timestamp);
            if (text is not null || (ApplicationExitInfoReason)last.Reason is ApplicationExitInfoReason.Crash or ApplicationExitInfoReason.CrashNative
                or ApplicationExitInfoReason.Anr or ApplicationExitInfoReason.LowMemory)
            {
                text = $"{(ApplicationExitInfoReason)last.Reason}: {last.Description} ({last.Pss / 1024} MB)\n{text}";
            }
        }

        return text is { Length: > 1200 } ? text[..1200] + "…" : text;
    }
}
