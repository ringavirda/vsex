using System;
using System.Collections.Generic;
using System.Reflection;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Text.MetalNaming;

/// <summary>
/// Swaps the entries of the iron and steel names in the game's lang service for a second set and back. The set holds
/// full keys (<c>domain:key</c>); a key ending in one <c>*</c> replaces the wildcard entry of that prefix.
/// </summary>
internal static class MetalNames {
  private static readonly Dictionary<string, string?> _saved = [];
  private static ITranslationService? _service;
  private static object? _entries;
  private static bool _warned;

  /// <summary>True while the second set is in the service.</summary>
  public static bool Swapped => _saved.Count > 0;

  /// <summary>Puts <paramref name="set"/> into <paramref name="service"/>, remembering each entry it replaces.</summary>
  /// <param name="service">The current language's service; its entries are loaded first if it was lazy.</param>
  /// <param name="set">Full lang keys to replacement text.</param>
  /// <param name="warn">Called once for the process when the service has no entry tables to edit.</param>
  /// <returns>False, with nothing changed, when the service is not the game's own or its tables are missing.</returns>
  public static bool Apply(
    ITranslationService service,
    IReadOnlyDictionary<string, string> set,
    Action<string> warn
  ) {
    if (!Tables(service, out var entries, out var wildcards)) {
      Warn(warn);
      return false;
    }

    if (_service != null && !ReferenceEquals(_service, service))
      Restore(_service);
    if (!ReferenceEquals(_entries, entries)) {
      _saved.Clear();
      _entries = entries;
    }
    _service = service;

    foreach ((string key, string text) in set) {
      (Dictionary<string, string> table, string name) = Place(
        key,
        entries,
        wildcards
      );
      if (!_saved.ContainsKey(key))
        _saved[key] = table.TryGetValue(name, out string? was) ? was : null;
      table[name] = text;
    }
    return true;
  }

  /// <summary>Puts back, in <paramref name="service"/>, every entry <see cref="Apply"/> replaced, with the text it read
  /// from the service then; an entry it added is removed. Entries of a service that was reloaded since are left, as the
  /// reload already dropped the second set.</summary>
  public static void Restore(ITranslationService service) {
    if (
      _saved.Count > 0
      && Tables(service, out var entries, out var wildcards)
      && ReferenceEquals(_entries, entries)
    )
      foreach ((string key, string? text) in _saved) {
        (Dictionary<string, string> table, string name) = Place(
          key,
          entries,
          wildcards
        );
        if (text == null)
          table.Remove(name);
        else
          table[name] = text;
      }
    _saved.Clear();
    _service = null;
    _entries = null;
  }

  private static (Dictionary<string, string> Table, string Name) Place(
    string key,
    Dictionary<string, string> entries,
    Dictionary<string, string> wildcards
  ) => key.EndsWith('*') ? (wildcards, key.TrimEnd('*')) : (entries, key);

  private static bool Tables(
    ITranslationService service,
    out Dictionary<string, string> entries,
    out Dictionary<string, string> wildcards
  ) {
    entries = wildcards = null!;
    if (service is not TranslationService)
      return false;
    service.GetAllEntries();
    const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
    var found = typeof(TranslationService)
      .GetField("entryCache", flags)
      ?.GetValue(service);
    var wild = typeof(TranslationService)
      .GetField("wildcardCache", flags)
      ?.GetValue(service);
    if (
      found is not Dictionary<string, string> e
      || wild is not Dictionary<string, string> w
    )
      return false;
    entries = e;
    wildcards = w;
    return true;
  }

  private static void Warn(Action<string> warn) {
    if (_warned)
      return;
    _warned = true;
    warn(
      "The game's lang service has no entry tables to edit; names stay as the game reads them."
    );
  }
}
