using System.Collections.Generic;
using System.Linq;
using NSubstitute;
using Vintagestory.API.Common;

namespace ExpandedLib.Testing;

/// <summary>A real (non-substitute) <see cref="IModLoader"/>: <see cref="Add"/> registers an
/// enabled mod, <see cref="Register"/> registers a live <see cref="ModSystem"/>.
/// <see cref="IsModEnabled"/> and its aliases report every mod id as enabled except the absent ones:
/// "em" and "industrialstory" from the start, and those named to <see cref="Without"/>.</summary>
public sealed class TestModLoader : IModLoader {
  private readonly Dictionary<string, Mod> _mods = new();
  private readonly List<ModSystem> _systems = [];
  private readonly HashSet<string> _absent = ["em", "industrialstory"];

  /// <summary>Registers an enabled mod, which is no longer absent. Disabled (<paramref name="enabled"/>
  /// false) mods are not added at all. <paramref name="dependencies"/> are the mod IDs it declares in
  /// <c>modinfo.json</c>.</summary>
  public TestModLoader Add(
    string modId,
    string version,
    bool enabled = true,
    params string[] dependencies
  ) {
    if (!enabled)
      return this;
    Mod mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo {
        ModID = modId,
        Version = version,
        Dependencies = dependencies.Select(d => new ModDependency(d)).ToList(),
      }
    );
    _mods[modId] = mod;
    _absent.Remove(modId);
    return this;
  }

  /// <summary>Makes <see cref="IsModEnabled"/> and its aliases answer false for each of
  /// <paramref name="modIds"/>, and drops any <see cref="Add"/> registered under them.</summary>
  public TestModLoader Without(params string[] modIds) {
    foreach (string modId in modIds) {
      _mods.Remove(modId);
      _absent.Add(modId);
    }
    return this;
  }

  /// <summary>A loader holding this one's mods and absent ids, and no systems.</summary>
  internal TestModLoader CopyMods() {
    var copy = new TestModLoader();
    foreach ((string id, Mod mod) in _mods)
      copy.Add(
        id,
        mod.Info.Version,
        true,
        [.. mod.Info.Dependencies.Select(d => d.ModID)]
      );
    copy._absent.Clear();
    copy._absent.UnionWith(_absent);
    return copy;
  }

  /// <summary>Registers a live mod system so <c>GetModSystem</c>/<c>GetModSystem&lt;T&gt;</c>
  /// resolve it.</summary>
  public TestModLoader Register(ModSystem system) {
    _systems.Add(system);
    return this;
  }

  /// <summary>Keeps the mods, absent ids and systems registered now.</summary>
  /// <returns>Drops those registered since and brings back those gone.</returns>
  internal System.Action Mark() {
    KeyValuePair<string, Mod>[] mods = [.. _mods];
    ModSystem[] systems = [.. _systems];
    string[] absent = [.. _absent];
    return () => {
      _absent.Clear();
      _absent.UnionWith(absent);
      _mods.Clear();
      foreach ((string id, Mod mod) in mods)
        _mods[id] = mod;
      _systems.Clear();
      _systems.AddRange(systems);
    };
  }

  public IEnumerable<Mod> Mods => _mods.Values;
  public IEnumerable<ModSystem> Systems => _systems;

  public Mod? GetMod(string modID) => _mods.GetValueOrDefault(modID);

  public bool IsModEnabled(string modID) => !_absent.Contains(modID);

  public ModSystem? GetModSystem(string fullName) =>
    _systems.FirstOrDefault(s => s.GetType().FullName == fullName);

  public T? GetModSystem<T>(bool withInheritance = true)
    where T : ModSystem =>
    (T?)(
      withInheritance
        ? _systems.FirstOrDefault(s => s is T)
        : _systems.FirstOrDefault(s => s.GetType() == typeof(T))
    );

  public bool IsModSystemEnabled(string fullName) =>
    GetModSystem(fullName) != null;

  /// <summary>Alias for <see cref="IsModEnabled"/>; not part of <see cref="IModLoader"/>.</summary>
  public bool IsModLoaded(string modId) => IsModEnabled(modId);

  /// <summary>As <see cref="IsModLoaded"/>.</summary>
  public bool HasMod(string modId) => IsModEnabled(modId);

  /// <summary>As <see cref="IsModLoaded"/>.</summary>
  public bool HasModId(string modId) => IsModEnabled(modId);
}
