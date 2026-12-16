using CatManager.Core.Save;

namespace CatManager.Core.Abstractions;

/// <summary>Reads a save file without ever modifying it.</summary>
public interface ISaveReader
{
    Task<SaveSnapshot> ReadAsync(string savePath, CancellationToken cancellationToken = default);
}
