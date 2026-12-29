using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Newtonsoft.Json.Linq;
using NSubstitute;
using NSubstitute.ClearExtensions;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Testing;

public sealed partial class TestWorld {
  // The first thing done to the world since the mark that Sweep cannot undo; null when nothing was.
  private string? _beyondSweep;

  private System.Func<string?>? _drift;
  private Action? _back;

  /// <summary>Keeps the world as it is now for <see cref="Sweep"/>; a later mark replaces it.</summary>
  /// <remarks>The marked world's <c>Rand</c> starts anew on both sides, here and at every sweep.</remarks>
  public void MarkSwept() {
    _beyondSweep = null;
    RestartRandom();
    // Placing air registers it, which gives a block without sounds empty ones.
    Air.Sounds ??= new BlockSounds();
    System.Func<string?> collectibles = WatchCollectibles();
    (System.Func<string?> unkept, Action fields) = MarkFields();
    KeyValuePair<string, System.Func<BlockNetwork>>[] types =
    [
      .. Networks.Factories,
    ];
    _drift = () =>
      Networks.Factories.SequenceEqual(types)
        ? collectibles() ?? unkept()
        : "network types";
    _back = MarkState(fields);
  }

  /// <summary>Puts the world back to <see cref="MarkSwept"/>'s: nothing placed, no network, player, drop, listener,
  /// callback, client twin or renderer more than there was, the collectibles, mod systems, stubs, log, config,
  /// calendar and switches it had. No hook of a dropped block entity runs.</summary>
  /// <remarks>Of a collectible and its behaviours, every field is put back, and the entries of a collection a field
  /// holds; what an entry or any other held object changed inside itself is not.</remarks>
  /// <returns>Null when done; else what the sweep cannot put back, a collectible's code and field or the change to
  /// the world, and the world is left as it was and must not be used again.</returns>
  /// <exception cref="InvalidOperationException">The world was never marked.</exception>
  public string? Sweep() {
    if (_drift == null || _back == null)
      throw new InvalidOperationException("Sweep needs MarkSwept first.");
    if ((_beyondSweep ?? _drift()) is { } dirty)
      return dirty;
    _back();
    ExWorldState.ResetPlaced();
    return null;
  }

  private void RestartRandom() {
    World.Rand.Returns(new Random(1));
    ClientApi.World.Rand.Returns(new Random(1));
  }

  private static readonly (
    string Name,
    System.Func<CollectibleObject, object?> Read
  )[] WatchedFields =
  [
    ("Attributes", c => c.Attributes),
    ("CombustibleProps", c => c.CombustibleProps),
    ("Textures", c => c is Block b ? b.Textures : (c as Item)?.Textures),
    ("Shape", c => c is Block b ? b.Shape : (c as Item)?.Shape),
    ("Sounds", c => (c as Block)?.Sounds),
    ("Durability", c => c.Durability),
    ("StorageFlags", c => c.StorageFlags),
    ("Tool", c => c.Tool),
    ("MaxStackSize", c => c.MaxStackSize),
    ("Id", c => c.Id),
    ("Code", c => c.Code),
    ("Variant", c => c.Variant),
    ("CollectibleBehaviors", c => c.CollectibleBehaviors),
    ("BlockBehaviors", c => (c as Block)?.BlockBehaviors),
    ("BlockEntityBehaviors", c => (c as Block)?.BlockEntityBehaviors),
    ("EntityClass", c => (c as Block)?.EntityClass),
    ("Drops", c => (c as Block)?.Drops),
    ("SelectionBoxes", c => (c as Block)?.SelectionBoxes),
    ("CollisionBoxes", c => (c as Block)?.CollisionBoxes),
    ("CreativeInventoryStacks", c => c.CreativeInventoryStacks),
    ("CreativeInventoryTabs", c => c.CreativeInventoryTabs),
    // A write into the attribute tree leaves its reference as it was.
    (
      "Attributes",
      c =>
        c.Attributes?.Token is { } token
          ? new JTokenEqualityComparer().GetHashCode(token)
          : 0
    ),
  ];

  private System.Func<string?> WatchCollectibles() {
    (CollectibleObject Of, object?[] Held)[] marked =
    [
      .. Collectibles.Select(c =>
        (c, WatchedFields.Select(f => f.Read(c)).ToArray())
      ),
    ];
    return () => {
      foreach ((CollectibleObject of, object?[] held) in marked)
        for (int i = 0; i < held.Length; i++) {
          object? now = WatchedFields[i].Read(of);
          if (
            now is ValueType or string
              ? !now.Equals(held[i])
              : !ReferenceEquals(now, held[i])
          )
            return $"{of.Code} {WatchedFields[i].Name}";
        }
      return null;
    };
  }

  private IEnumerable<CollectibleObject> Collectibles =>
    _blocksById.Values.Cast<CollectibleObject>().Concat(_itemsById.Values);

  private static readonly ConcurrentDictionary<Type, FieldInfo[]> Fields =
    new();

  private static FieldInfo[] FieldsOf(Type held) =>
    Fields.GetOrAdd(
      held,
      static type => {
        var all = new List<FieldInfo>();
        for (Type? at = type; at != null; at = at.BaseType)
          all.AddRange(
            at.GetFields(
              BindingFlags.Instance
                | BindingFlags.Public
                | BindingFlags.NonPublic
                | BindingFlags.DeclaredOnly
            )
          );
        return [.. all];
      }
    );

  // Puts back every field of the collectibles and their behaviours and the entries of the collections they hold.
  // Unkept names the first changed collection that cannot be refilled.
  private (System.Func<string?> Unkept, Action Back) MarkFields() {
    (object Of, AssetLocation Code)[] owners =
    [
      .. Collectibles
        .SelectMany(c =>
          new object[] { c }
            .Concat(c.CollectibleBehaviors)
            .Concat((c as Block)?.BlockBehaviors ?? [])
            .Select(of => (of, c.Code))
        )
        .DistinctBy(o => o.of, ReferenceEqualityComparer.Instance),
    ];
    var fields = new List<(object Of, FieldInfo Field, object? Held)>();
    var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
    var refills = new List<(IEnumerable Now, object?[] Held, Action Refill)>();
    var fixedOnes = new List<(IEnumerable Now, object?[] Held, string Name)>();
    foreach ((object of, AssetLocation code) in owners)
      foreach (FieldInfo field in FieldsOf(of.GetType())) {
        object? held = field.GetValue(of);
        fields.Add((of, field, held));
        if (held is not IEnumerable entries || !seen.Add(held))
          continue;
        Type? writable = InterfaceOf(held, typeof(ICollection<>));
        if (held is not ICollection && writable == null)
          continue;
        object?[] kept = [.. entries.Cast<object?>()];
        if (Refilling(held, writable) is { } refill)
          refills.Add((entries, kept, refill));
        else
          fixedOnes.Add((entries, kept, $"{code} {field.Name}"));
      }
    return (
      () =>
        fixedOnes
          .FirstOrDefault(c => !c.Now.Cast<object?>().SequenceEqual(c.Held))
          .Name,
      () => {
        foreach ((object of, FieldInfo field, object? held) in fields) {
          object? now = field.GetValue(of);
          if (
            now is ValueType ? !now.Equals(held) : !ReferenceEquals(now, held)
          )
            field.SetValue(of, held);
        }
        foreach ((IEnumerable now, object?[] held, Action refill) in refills)
          if (!now.Cast<object?>().SequenceEqual(held))
            refill();
      }
    );
  }

  private static Type? InterfaceOf(object held, Type open) =>
    held.GetType()
      .GetInterfaces()
      .FirstOrDefault(i =>
        i.IsGenericType && i.GetGenericTypeDefinition() == open
      );

  // Null for a collection that takes no new entries or cannot be emptied.
  private static Action? Refilling(object held, Type? writable) {
    if (held is Array array) {
      var kept = (Array)array.Clone();
      return () => Array.Copy(kept, array, array.Length);
    }
    if (
      writable == null
      || (bool)writable.GetProperty("IsReadOnly")!.GetValue(held)!
    )
      return null;
    return (Action)
      typeof(TestWorld)
        .GetMethod(
          nameof(MarkEntries),
          BindingFlags.Static | BindingFlags.NonPublic
        )!
        .MakeGenericMethod(writable.GetGenericArguments())
        .Invoke(null, [held])!;
  }

  private static Action MarkEntries<T>(ICollection<T> now) {
    T[] kept = [.. now];
    return () => {
      now.Clear();
      foreach (T held in kept)
        now.Add(held);
    };
  }

  private static Action Mark<K, V>(IDictionary<K, V> now) {
    KeyValuePair<K, V>[] kept = [.. now];
    return () => {
      now.Clear();
      foreach ((K key, V value) in kept)
        now.Add(key, value);
    };
  }

  private static Action MarkList(IList now) {
    object?[] kept = [.. now.Cast<object?>()];
    return () => {
      now.Clear();
      foreach (object? held in kept)
        now.Add(held);
    };
  }

  private Action MarkState(Action fields) {
    Action[] stores =
    [
      Mark(_blocksById),
      Mark(_blocksByCode),
      Mark(_itemsById),
      Mark(_itemsByCode),
      Mark(_beFactories),
      Mark(_behaviorFactories),
      Mark(_tickListeners),
      Mark(_tickAccumMs),
      Mark(_callbacks),
      Mark(Api.ObjectCache),
      Mark(_clientCache),
      Mark(_channels),
      .. _channels.Values.Select(c => c.Mark()),
      Mark(_playersByUid),
      Mark(_playerMade),
      MarkList(_gridRecipes),
      Mark<IRecipeIngredientBase, List<IRecipeBase>>(_fastSearchRecipes),
      .. _matchHandlers.Select(MarkList),
      Mods.Mark(),
      fields,
    ];
    int substitutes = _substitutes.Count;
    int handlers = _handlers.Count;
    List<SubstituteMark> stubs = SubstituteMark.Of(
      _substitutes.Concat(_playerMade.Values.SelectMany(m => m))
    );
    ITreeAttribute config = Config.Tree.Clone();
    (string File, string Text)[] files =
    [
      .. ConfigFiles.Files.Select(f =>
        (f, File.ReadAllText(Path.Combine(ConfigFiles.Directory, f)))
      ),
    ];
    (EnumLogType, string)[] log = [.. Log.Entries];
    double days = _totalDays;
    (long clock, double clientClock) = (_clockMs, _clientClockMs);
    (long listener, long clientListener) = (
      _nextListenerId,
      _nextClientListenerId
    );
    (int item, int block) = (_nextItemId, _nextDefinedId);
    var finish = FinishStructure;
    var filler = _filler;

    return () => {
      _blocks.Clear();
      _fluids.Clear();
      _blockEntities.Clear();
      _unloadedChunks.Clear();
      _unloadedEntities.Clear();
      Networks.Forget();

      foreach (object made in _playerMade.Values.SelectMany(m => m))
        made.ClearSubstitute(ClearOptions.All);
      foreach (ReleasableCallHandler handler in _handlers.Skip(handlers))
        handler.Release();
      _handlers.RemoveRange(handlers, _handlers.Count - handlers);
      foreach (object made in _substitutes.Skip(substitutes))
        made.ClearSubstitute(ClearOptions.All);
      _substitutes.RemoveRange(substitutes, _substitutes.Count - substitutes);
      foreach (SubstituteMark stub in stubs)
        stub.Restore();
      Api.WorldManager.LandClaims.Clear();

      foreach (Action store in stores)
        store();
      Drops.Clear();
      Spawns.Clear();

      _clientTwins.Clear();
      _clientRenderers.Clear();
      _clientTicks.Clear();
      _mainThreadTasks.Clear();
      _clientModsStarted = false;
      _redrawMarks.Clear();
      _serverDirty.Clear();
      _clientDirty.Clear();
      _draw = null;
      _drawShapes.Clear();

      foreach (string key in Config.Tree.Select(e => e.Key).ToList())
        Config.Tree.RemoveAttribute(key);
      Config.Tree.MergeTree(config.Clone());
      ConfigFiles.Dispose();
      foreach ((string file, string text) in files) {
        Directory.CreateDirectory(ConfigFiles.Directory);
        File.WriteAllText(Path.Combine(ConfigFiles.Directory, file), text);
      }
      Log.Back(log);

      _clockMs = clock;
      _clientClockMs = clientClock;
      MsIntoSecond = 0;
      _msSinceFire = 0;
      _nextListenerId = listener;
      _nextClientListenerId = clientListener;
      _nextItemId = item;
      _nextDefinedId = block;
      _totalDays = days;
      PushCalendar();
      RestartRandom();
      BreakSites = 0;
      FinishStructure = finish;
      _filler = filler;
      BreakRunsBlockHooks = true;
      RunsRemovalHooks = true;
      SpawnInitializesBeforeRegistering = false;
      ClientTesselates = false;
      Networks.FastForward.BudgetMs = 0;
      Networks.FastForward.Replays = true;
      Networks.FastForward.MaxStepsPerCall = int.MaxValue;
    };
  }
}
