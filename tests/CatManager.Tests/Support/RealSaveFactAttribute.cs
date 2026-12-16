namespace CatManager.Tests.Support;

/// <summary>Test on the developer's own save copy under &lt;repo&gt;/saves (never committed); skipped without it.</summary>
public sealed class RealSaveFactAttribute : FactAttribute
{
    public RealSaveFactAttribute(string name)
    {
        if (GameInstall.Save(name) is null)
        {
            Skip = $"Real save '{name}' not found under <repo>/saves";
        }
    }
}
