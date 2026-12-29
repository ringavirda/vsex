using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Catalogues;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace ExpandedLib.Bills;

/// <summary>The readers of the bill's edges and the melts of its molten codes. Emptied when a world
/// starts loading (<see cref="Registries.ExWorldState"/>).</summary>
public static class BillSources {
  private static readonly object Gate = new();
  private static readonly List<(string Key, IBillSource Source)> Sources = [];
  private static readonly Dictionary<string, IBillMelt> Melts = new();
  private static readonly Dictionary<string, string> Stations = new();
  private static readonly Dictionary<string, string> Names = new();
  private static readonly HashSet<string> Worked = new();
  private static readonly HashSet<(string Code, string LaidOn)> Finished =
    new();
  private static readonly Dictionary<
    string,
    IReadOnlyList<BillInput>
  > Fittings = new();
  private static readonly Dictionary<string, string> Frames = new();
  private static readonly RegistryOwners ReaderOwners = new(
    "BillSources readers"
  );
  private static readonly RegistryOwners MeltOwners = new("BillSources melts");
  private static readonly RegistryOwners StationOwners = new(
    "BillSources stations"
  );
  private static readonly RegistryOwners NameOwners = new("BillSources names");
  private static readonly RegistryOwners FittingOwners = new(
    "BillSources fittings"
  );
  private static readonly RegistryOwners FrameOwners = new(
    "BillSources frames"
  );

  /// <summary>Registers a reader under <paramref name="key"/>; one already under the key is
  /// replaced in place. Readers are asked in registration order, which breaks a tie between two
  /// edges of one department. Another instance from another mod logs a Warning.</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static void Register(string key, IBillSource source) {
    string owner = RegistryOwners.NameOf(Assembly.GetCallingAssembly());
    lock (Gate) {
      int at = Sources.FindIndex(s => s.Key == key);
      ReaderOwners.Take(
        key,
        owner,
        at >= 0 && ReferenceEquals(Sources[at].Source, source)
      );
      if (at < 0)
        Sources.Add((key, source));
      else
        Sources[at] = (key, source);
    }
    Bill.Invalidate();
  }

  /// <summary>Registers the melt that answers <paramref name="moltenCode"/>; one already
  /// registered for it is replaced, and a different melt from another mod logs a Warning.</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static void RegisterMelt(string moltenCode, IBillMelt melt) {
    string owner = RegistryOwners.NameOf(Assembly.GetCallingAssembly());
    lock (Gate) {
      MeltOwners.Take(
        moltenCode,
        owner,
        Melts.TryGetValue(moltenCode, out IBillMelt? held) && held.Equals(melt)
      );
      Melts[moltenCode] = melt;
    }
    Bill.Invalidate();
  }

  /// <summary>Registers the block a station key stands for: a reader names the station of an edge by
  /// a machine key that is no block code, the handbook prints the block's name, and a way to make a code
  /// is ranked by what the block is made of. One already registered for the key is replaced, and a
  /// different block from another mod logs a Warning.</summary>
  /// <param name="station">The station an edge carries.</param>
  /// <param name="blockCode">A block code or a wildcard of codes; the first match is named.</param>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static void RegisterStation(string station, string blockCode) {
    string owner = RegistryOwners.NameOf(Assembly.GetCallingAssembly());
    lock (Gate) {
      StationOwners.Take(
        station,
        owner,
        Stations.GetValueOrDefault(station) == blockCode
      );
      Stations[station] = blockCode;
    }
    Bill.Invalidate();
  }

  /// <summary>Registers the name a bill prints for <paramref name="code"/> in place of the name of its
  /// collectible: a molten metal's code is the block it sets to, and the matches of a pattern may share no
  /// word. One already registered for the code is replaced, and a different name from another mod logs
  /// a Warning.</summary>
  /// <param name="code">The full code, or the pattern, exactly as a bill line carries it.</param>
  /// <param name="langKey">The lang key of the name.</param>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static void RegisterName(string code, string langKey) {
    string owner = RegistryOwners.NameOf(Assembly.GetCallingAssembly());
    lock (Gate) {
      NameOwners.Take(code, owner, Names.GetValueOrDefault(code) == langKey);
      Names[code] = langKey;
    }
  }

  /// <summary>Registers a block a declared product is worked on rather than made at: a product declared
  /// at <paramref name="blockCode"/> is made of one of the block and one of each item it was declared
  /// from, and in a structure one of its first item finishes a whole joined course.</summary>
  /// <param name="blockCode">The block code exactly as the declaration gives it.</param>
  public static void RegisterWorkedBlock(string blockCode) {
    lock (Gate)
      Worked.Add(blockCode);
  }

  /// <summary>Registers a block that is another one finished where it lies: a structure cell that takes it
  /// may be laid with <paramref name="laidOn"/>, and is priced as that block alone. What the finish takes is
  /// registered with <see cref="RegisterFittings"/>. The finished block gets no bill of its own.</summary>
  /// <param name="code">A block code or a wildcard of codes.</param>
  /// <param name="laidOn">The full code of the block laid in the cell, one a grid recipe makes of items
  /// alone; with no such recipe the registration does nothing.</param>
  public static void RegisterFinishedBlock(string code, string laidOn) {
    lock (Gate)
      Finished.Add((code, laidOn));
    Bill.Invalidate();
  }

  /// <summary>Registers what a structure takes on its laid cells after they stand, which neither a stage
  /// nor a cell of the drawing names; the bill of the block that owns the structure adds it to the cells.
  /// Fittings already registered under the same code are replaced, and different ones from another mod
  /// log a Warning.</summary>
  /// <param name="blockCode">A block code or a wildcard of codes. Every registered code a block matches is
  /// added to its bill.</param>
  /// <param name="inputs">What one structure takes, each code in all.</param>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static void RegisterFittings(
    string blockCode,
    IReadOnlyList<BillInput> inputs
  ) {
    string owner = RegistryOwners.NameOf(Assembly.GetCallingAssembly());
    lock (Gate) {
      FittingOwners.Take(
        blockCode,
        owner,
        Fittings.TryGetValue(blockCode, out IReadOnlyList<BillInput>? held)
          && held.SequenceEqual(inputs)
      );
      Fittings[blockCode] = inputs;
    }
    Bill.Invalidate();
  }

  /// <summary>Registers the frame of a block that no grid recipe makes because it is a change of
  /// another: its bill takes one <paramref name="frameCode"/> in place of its first stage, and the block
  /// handbook lists it as built of that one. A block a grid recipe crafts ignores it. A frame already
  /// registered under <paramref name="blockCode"/> is replaced, with a Warning when another mod registered
  /// it.</summary>
  /// <param name="blockCode">A block code or a wildcard of codes.</param>
  /// <param name="frameCode">The full code of the one block the frame is.</param>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static void RegisterFrame(string blockCode, string frameCode) {
    string owner = RegistryOwners.NameOf(Assembly.GetCallingAssembly());
    lock (Gate) {
      FrameOwners.Take(
        blockCode,
        owner,
        Frames.TryGetValue(blockCode, out string? held) && held == frameCode
      );
      Frames[blockCode] = frameCode;
    }
    Bill.Invalidate();
  }

  /// <summary>Registers exlib's own readers: the grid, job, construction and process sources.</summary>
  internal static void RegisterCore() {
    Register("exlib:grid", new GridBillSource());
    Register("exlib:jobs", new JobBillSource());
    Register("exlib:construction", new ConstructionBillSource());
    Register("exlib:process", new ProcessBillSource());
  }

  /// <summary>Every registered edge, readers in registration order.</summary>
  internal static List<BillEdge> All(IWorldAccessor world) {
    (string Key, IBillSource Source)[] sources;
    lock (Gate)
      sources = [.. Sources];
    return [.. sources.SelectMany(s => s.Source.Edges(world))];
  }

  internal static string BlockOf(string station) {
    lock (Gate)
      if (Stations.TryGetValue(station, out string? block))
        return block;
    return JobRegistry.Shared.Machine(station)?.Blocks[0] ?? station;
  }

  internal static string? NameOf(string code) {
    lock (Gate)
      return Names.GetValueOrDefault(code);
  }

  internal static bool IsWorkedBlock(string blockCode) {
    lock (Gate)
      return Worked.Contains(blockCode);
  }

  internal static List<(string Code, string LaidOn)> FinishedBlocks() {
    lock (Gate)
      return [.. Finished];
  }

  internal static List<BillInput> FittingsOf(AssetLocation block) {
    lock (Gate)
      return
      [
        .. Fittings
          .Where(f => WildcardUtil.Match(new AssetLocation(f.Key), block))
          .SelectMany(f => f.Value),
      ];
  }

  internal static string? FrameOf(AssetLocation block) {
    lock (Gate)
      return Frames
        .FirstOrDefault(f =>
          WildcardUtil.Match(new AssetLocation(f.Key), block)
        )
        .Value;
  }

  internal static IBillMelt? MeltOf(string moltenCode) {
    lock (Gate)
      return Melts.GetValueOrDefault(moltenCode);
  }

  internal static void ResetForWorld() {
    lock (Gate) {
      Sources.Clear();
      Melts.Clear();
      Stations.Clear();
      Names.Clear();
      Worked.Clear();
      Finished.Clear();
      Fittings.Clear();
      Frames.Clear();
      ReaderOwners.Clear();
      MeltOwners.Clear();
      StationOwners.Clear();
      NameOwners.Clear();
      FittingOwners.Clear();
      FrameOwners.Clear();
    }
    Bill.Invalidate();
  }
}
