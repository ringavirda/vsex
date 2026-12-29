using System.Collections.Generic;
using System.Reflection;

namespace ExpandedLib.Registries;

/// <summary>Who registered each key of a table, and the warning for a second registrant that changes
/// what a key holds. A registrant is warned about once per key until <see cref="Clear"/>, however often
/// it takes the key again.</summary>
/// <param name="table">Names the table in the warning.</param>
/// <param name="comparer">Compares keys as the table does; ordinal when null.</param>
internal sealed class RegistryOwners(
  string table,
  IEqualityComparer<string>? comparer = null
) {
  private readonly string _table = table;
  private readonly Dictionary<
    string,
    (string Holder, HashSet<string> Seen)
  > _keys = new(comparer);

  /// <summary>The registrant's name: the assembly's asset domain where it declares one or was
  /// registered under one, else its own name.</summary>
  internal static string NameOf(Assembly? assembly) =>
    assembly == null
      ? "an unknown assembly"
      : EntityRegistry.KnownDomainOf(assembly)
        ?? assembly.GetName().Name
        ?? "an unknown assembly";

  /// <summary>Records <paramref name="owner"/> as the registrant of <paramref name="key"/> in a table
  /// where the latest value stands; call it before the table takes the value.</summary>
  /// <param name="same">Whether the key already holds a value equal to the incoming one, which keeps
  /// its registrant and logs nothing.</param>
  /// <param name="quiet">Records the registrant and logs nothing.</param>
  internal void Take(string key, string owner, bool same, bool quiet = false) {
    if (!_keys.TryGetValue(key, out var held)) {
      _keys[key] = (owner, [owner]);
      return;
    }
    if (same)
      return;
    if (held.Seen.Add(owner) && !quiet && !OneMod(held.Holder, owner))
      RegistryLog.Replaced(_table, key, held.Holder, owner);
    _keys[key] = (owner, held.Seen);
  }

  /// <summary>As <see cref="Take"/> for a table where the first value stands: the holder stays.</summary>
  internal void Keep(string key, string owner, bool same) {
    if (!_keys.TryGetValue(key, out var held)) {
      _keys[key] = (owner, [owner]);
      return;
    }
    if (!same && held.Seen.Add(owner) && !OneMod(held.Holder, owner))
      RegistryLog.Ignored(_table, key, held.Holder, owner);
  }

  // A mod goes by its assembly's name until its domain is recorded, and by the domain after.
  private static bool OneMod(string holder, string owner) =>
    EntityRegistry.RecordedDomainOf(holder)
    == EntityRegistry.RecordedDomainOf(owner);

  /// <summary>Makes <paramref name="owner"/> the registrant of <paramref name="key"/> and logs
  /// nothing.</summary>
  internal void Replace(string key, string owner) {
    if (!_keys.TryGetValue(key, out var held))
      held = (owner, []);
    held.Seen.Add(owner);
    _keys[key] = (owner, held.Seen);
  }

  internal void Remove(string key) => _keys.Remove(key);

  internal void Clear() => _keys.Clear();
}
