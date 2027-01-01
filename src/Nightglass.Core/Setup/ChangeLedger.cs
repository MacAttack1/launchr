using System.Text.Json.Serialization;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Setup;

public enum ValueKind { Text, Number }
public sealed record RegistryData(ValueKind Kind, string Value);

public interface IRegistryStore
{
    RegistryData? Read(string key, string name);
    void Write(string key, string name, RegistryData data);
    void Delete(string key, string name);
}

/// <param name="Reason">Shown to the user before anything changes, and kept in the ledger.</param>
public sealed record RegistryChange(string Key, string Name, RegistryData? Value, string Reason);
public sealed record AppliedChange(string Key, string Name, RegistryData? Before, RegistryData? After, string Reason);

/// <summary>
/// Applies registry changes and remembers what was there before, so uninstalling restores the machine.
/// The old value is on disk before the new one is written, so an interrupted install can still be undone.
/// </summary>
public sealed class ChangeLedger(string path, IRegistryStore registry)
{
    readonly List<AppliedChange> _applied = JsonStore.Load(path, () => new List<AppliedChange>());
    [JsonIgnore] public IReadOnlyList<AppliedChange> Applied => _applied;

    /// <param name="ours">The value may already be there from LAUNCHR's own answer file. Undoing then removes it.</param>
    public void Apply(RegistryChange change, bool ours = false)
    {
        var index = _applied.FindIndex(a => Same(a, change.Key, change.Name));
        if (index >= 0) _applied[index] = _applied[index] with { After = change.Value, Reason = change.Reason }; // reinstall: keep the true original
        else _applied.Add(new(change.Key, change.Name, registry.Read(change.Key, change.Name) is var before && ours && before == change.Value ? null : before, change.Value, change.Reason));
        JsonStore.Save(path, _applied);
        if (change.Value is { } v) registry.Write(change.Key, change.Name, v); else registry.Delete(change.Key, change.Name);
    }

    /// <summary>Undoes everything, newest first. A value someone else changed since is left alone and reported.</summary>
    public IReadOnlyList<string> RevertAll() => Revert(_applied);
    public IReadOnlyList<string> Revert(IEnumerable<RegistryChange> changes) => Revert(_applied.Where(a => changes.Any(c => Same(a, c.Key, c.Name))));
    IReadOnlyList<string> Revert(IEnumerable<AppliedChange> these)
    {
        var notes = new List<string>();
        foreach (var a in these.Reverse().ToList())
        {
            var now = registry.Read(a.Key, a.Name);
            if (now == a.After)
            {
                if (a.Before is { } b) registry.Write(a.Key, a.Name, b); else if (now is not null) registry.Delete(a.Key, a.Name);
            }
            else if (now != a.Before) notes.Add($@"Left {a.Key}\{a.Name} as it is, because it was changed after LAUNCHR set it.");
            _applied.Remove(a);
            JsonStore.Save(path, _applied);
        }
        return notes;
    }

    static bool Same(AppliedChange a, string key, string name) => a.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && a.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
}
