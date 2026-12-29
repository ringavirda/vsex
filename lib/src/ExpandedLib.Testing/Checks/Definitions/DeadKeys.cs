using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Testing;

/// <summary>The keys of a block entity's save that only one side knows: written and never read, or
/// read and never written.</summary>
public static class DeadKeys {
  /// <summary>What <see cref="OfDeclared"/> found, each list sorted, a nested tree's key as
  /// "parent/child".</summary>
  /// Row numbers in a path are written "#", and the chunk loader's "blockCode" is left out.
  /// <param name="Unread">Keys written that no read asks for.</param>
  /// <param name="Unwritten">Keys a read asks for that are never written.</param>
  public sealed record Report(
    IReadOnlyList<string> Unread,
    IReadOnlyList<string> Unwritten
  );

  // Each round can open one more level of guarded reads.
  private const int MaxRounds = 8;

  /// <summary>Loads a block entity of <paramref name="type"/> from a tree that records what is
  /// asked of it, on each entity <see cref="TreeKeys.OfDeclared"/> probes.</summary>
  /// <remarks>The tree starts as a fresh entity writes it, numbers at zero raised to 1 and false to
  /// true, and gains a value for every key asked for and absent (the read's own default where that
  /// is above zero), and every key the loaded entity writes back, until it stops growing. It is
  /// then loaded once more without each of its keys in turn, so a key read only when another is
  /// absent is listed too. A key
  /// written only in a state no such tree brings the entity to is listed as unwritten; a tree that
  /// is enumerated counts as read whole. What <paramref name="declared"/>'s logger is handed during
  /// the call is dropped, warnings the probe values provoke included.</remarks>
  /// <param name="type">As <see cref="TreeKeys.OfDeclared"/> takes it.</param>
  /// <param name="declared">As <see cref="TreeKeys.OfDeclared"/> takes it. A probed item stack is
  /// its first item, or an item this registers in it when it has none.</param>
  /// <returns>The two lists over all probed entities together; a key one of them reads is not
  /// listed as unread.</returns>
  public static Report OfDeclared(Type type, TestWorld declared) {
    var written = new HashSet<string>(StringComparer.Ordinal);
    var trees = new HashSet<string>(StringComparer.Ordinal);
    var log = new ReadLog();
    bool muted = declared.Log.Muted;
    declared.Log.Muted = true;
    try {
      foreach (Func<BlockEntity> make in TreeKeys.Variants(type, declared)) {
        var filled = new TreeAttribute();
        BlockEntity fresh = make();
        var first = new TreeAttribute();
        fresh.ToTreeAttributes(first);
        Merge(first, filled, "", written, trees);
        var untyped = new HashSet<string>(StringComparer.Ordinal);
        for (int round = 0; round < MaxRounds; round++) {
          log.Round.Clear();
          BlockEntity loaded = make();
          loaded.FromTreeAttributes(
            Recorder.Wrap((TreeAttribute)filled.Clone(), "", log, declared),
            declared.World
          );
          var back = new TreeAttribute();
          loaded.ToTreeAttributes(back);
          bool grown = Merge(back, filled, "", written, trees);
          foreach ((string path, IAttribute? value) in log.Round)
            grown |= Fill(filled, path, value, untyped);
          if (!grown)
            break;
        }
        foreach (string[] way in Ways(filled, []).ToArray()) {
          var without = (TreeAttribute)filled.Clone();
          Remove(without, way);
          BlockEntity loaded = make();
          try {
            loaded.FromTreeAttributes(
              Recorder.Wrap(without, "", log, declared, fill: false),
              declared.World
            );
          } catch (Exception) {
            // No save need hold this state; the reads made up to here count.
          }
        }
      }
    } finally {
      declared.Log.Muted = muted;
    }
    // The chunk loader reads it before the entity exists.
    written.Remove("blockCode");
    return new Report(
      [
        .. written
          .Where(k => !log.Asked.Contains(k) && !log.ReadWhole(k))
          .Order(StringComparer.Ordinal),
      ],
      [
        .. log
          .Asked.Where(k => !written.Contains(k) && !trees.Contains(k))
          .Order(StringComparer.Ordinal),
      ]
    );
  }

  // Lists source's keys into written and trees, and copies into target those it lacks.
  private static bool Merge(
    ITreeAttribute source,
    ITreeAttribute target,
    string prefix,
    HashSet<string> written,
    HashSet<string> trees
  ) {
    bool grown = false;
    foreach (KeyValuePair<string, IAttribute> entry in source) {
      string path = prefix + entry.Key;
      if (target[entry.Key] == null) {
        target[entry.Key] = Set(entry.Value);
        grown = true;
      }
      if (entry.Value is not ITreeAttribute sub) {
        written.Add(Rows(path));
        continue;
      }
      trees.Add(Rows(path));
      if (target[entry.Key] is ITreeAttribute into)
        grown |= Merge(sub, into, path + "/", written, trees);
    }
    return grown;
  }

  // The way to every key of tree, a nested one's parents first. A probed string is a key with a
  // "/" in it, so a way is not spelled as one path.
  private static IEnumerable<string[]> Ways(ITreeAttribute tree, string[] above) {
    foreach (KeyValuePair<string, IAttribute> entry in tree) {
      string[] way = [.. above, entry.Key];
      yield return way;
      if (entry.Value is ITreeAttribute sub)
        foreach (string[] below in Ways(sub, way))
          yield return below;
    }
  }

  private static void Remove(ITreeAttribute tree, string[] way) {
    foreach (string part in way[..^1])
      tree = (ITreeAttribute)tree[part];
    tree.RemoveAttribute(way[^1]);
  }

  // Puts a value of the getter's type at path. A value put for a getter that names no type is
  // replaced once a typed one asks.
  private static bool Fill(
    ITreeAttribute tree,
    string path,
    IAttribute? value,
    HashSet<string> untyped
  ) {
    string[] parts = path.Split('/');
    foreach (string part in parts[..^1]) {
      if (tree[part] is not ITreeAttribute sub)
        return false;
      tree = sub;
    }
    string key = parts[^1];
    if (tree[key] != null && (value == null || !untyped.Contains(path)))
      return false;
    if (value == null)
      untyped.Add(path);
    else
      untyped.Remove(path);
    tree[key] = value ?? new IntAttribute(1);
    return true;
  }

  // Null for a read that names no type. args are the read's, the key first; path is the key's full one.
  private static IAttribute? Probe(
    string getter,
    string path,
    object?[] args,
    TestWorld world
  ) {
    object? fallback = args.Length > 1 ? args[1] : null;
    return getter switch {
      "GetBool" or "TryGetBool" or "GetAsBool" => new BoolAttribute(true),
      "GetInt" or "TryGetInt" or "GetAsInt" => new IntAttribute(
        fallback is int i and > 0 ? i : 1
      ),
      "GetLong" or "TryGetLong" => new LongAttribute(1),
      "GetFloat" or "TryGetFloat" or "GetDecimal" => new FloatAttribute(
        fallback is float f and > 0 ? f : 1
      ),
      "GetDouble" or "TryGetDouble" => new DoubleAttribute(1),
      "GetString" or "GetAsString" => new StringAttribute($"exlib:{path}"),
      "GetBytes" => new ByteArrayAttribute([]),
      "GetItemstack" => new ItemstackAttribute(ProbeStack(world)),
      "GetTreeAttribute" or "GetOrAddTreeAttribute" => new TreeAttribute(),
      _ => null,
    };
  }

  private static IAttribute Set(IAttribute value) =>
    value switch {
      ITreeAttribute => new TreeAttribute(),
      BoolAttribute => new BoolAttribute(true),
      IntAttribute { value: 0 } => new IntAttribute(1),
      LongAttribute { value: 0 } => new LongAttribute(1),
      FloatAttribute { value: 0 } => new FloatAttribute(1),
      DoubleAttribute { value: 0 } => new DoubleAttribute(1),
      _ => value.Clone(),
    };

  private static string Rows(string path) =>
    string.Join(
      "/",
      path.Split('/')
        .Select(p => p.Length > 0 && p.All(char.IsAsciiDigit) ? "#" : p)
    );

  private static ItemStack ProbeStack(TestWorld world) =>
    new(
      world.World.Items.FirstOrDefault(i => i?.Code != null)
        ?? world.RegisterItem("exlib:probe-item")
    );

  private sealed class ReadLog {
    public HashSet<string> Asked { get; } = new(StringComparer.Ordinal);

    // One entry per read of the current load; a null value is a read that names no type.
    public HashSet<(string Path, IAttribute? Value)> Round { get; } = [];
    public HashSet<string> Enumerated { get; } = new(StringComparer.Ordinal);

    public bool ReadWhole(string path) =>
      Enumerated.Any(p => path.StartsWith(p, StringComparison.Ordinal));
  }

  private class Recorder : DispatchProxy {
    private ITreeAttribute _inner = null!;
    private string _prefix = "";
    private ReadLog _log = null!;
    private TestWorld _world = null!;
    private bool _fill;

    // With fill, a read of an absent key finds a probe value put there for it.
    public static ITreeAttribute Wrap(
      ITreeAttribute inner,
      string prefix,
      ReadLog log,
      TestWorld world,
      bool fill = true
    ) {
      ITreeAttribute proxy = Create<ITreeAttribute, Recorder>();
      var recorder = (Recorder)(object)proxy;
      recorder._inner = inner;
      recorder._prefix = prefix;
      recorder._log = log;
      recorder._world = world;
      recorder._fill = fill;
      return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args) {
      string name = method!.Name;
      string? key = args is [string k, ..] && IsRead(name) ? k : null;
      if (key != null) {
        _log.Asked.Add(Rows(_prefix + key));
        IAttribute? probe = Probe(name, _prefix + key, args!, _world);
        _log.Round.Add((_prefix + key, probe));
        // A tree is not put at once: a reader of numbered rows would never run out of them.
        if (
          _fill
          && _inner[key] == null
          && probe is not (null or ITreeAttribute)
        )
          _inner[key] = probe;
      }
      if (name is nameof(IEnumerable.GetEnumerator) or "get_Values")
        _log.Enumerated.Add(Rows(_prefix));
      object? result = method.Invoke(_inner, args);
      return key != null && result is ITreeAttribute sub
        ? Wrap(sub, _prefix + key + "/", _log, _world, _fill)
        : result;
    }

    private static bool IsRead(string method) =>
      method == "get_Item"
      || method.StartsWith("Get", StringComparison.Ordinal)
      || method.StartsWith("TryGet", StringComparison.Ordinal)
      || method == nameof(ITreeAttribute.HasAttribute);
  }
}
