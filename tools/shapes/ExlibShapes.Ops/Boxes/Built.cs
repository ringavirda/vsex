using System;
using System.Collections.Generic;
using System.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>A stage of a refit as a layout file holds it.</summary>
/// <param name="Name">The layout's name for it, <c>domain:refit/stage</c>.</param>
/// <param name="Index">Its place in <see cref="BoxDoc.Stages"/>.</param>
/// <param name="Elements">The shape element paths it draws.</param>
/// <param name="Removes">The shape element paths it takes off.</param>
public sealed record RefitStage(
  string Name,
  int Index,
  IReadOnlyList<string> Elements,
  IReadOnlyList<string> Removes
);

/// <summary>A refit the block's construction declares.</summary>
/// <param name="Name">Its full name, <c>domain:refit</c>.</param>
/// <param name="Slot">The slot it takes; a slot holds one refit.</param>
/// <param name="Need">The name of the refit that is complete before it; null for none.</param>
/// <param name="Stages">Its stages in build order.</param>
public sealed record MachineRefit(
  string Name,
  string Slot,
  string? Need,
  IReadOnlyList<RefitStage> Stages
);

/// <summary>The stages built: every stage up to one of the base build, and of each refit begun every stage up to
/// one of its own. A plain stage number converts to it and builds every stage up to that number.</summary>
public sealed class Built {
  private readonly int stage;

  /// <summary>The refit stages built, in the order they were paid; empty for the base build alone.</summary>
  public IReadOnlyList<RefitStage> Refits { get; }

  private Built(int stage, IReadOnlyList<RefitStage> refits) {
    this.stage = stage;
    Refits = refits;
  }

  /// <summary>Every stage up to <paramref name="stage"/>, and no more.</summary>
  public static implicit operator Built(int stage) => new(stage, []);

  /// <summary>Whether the stage at an index of <see cref="BoxDoc.Stages"/> is built.</summary>
  public bool Reached(int index) =>
    index <= stage || Refits.Any(r => r.Index == index);

  /// <summary>A base stage with refits on it, each up to the stage named.</summary>
  /// <param name="refits">The refits of the block.</param>
  /// <param name="finished">The stage that finishes the base build.</param>
  /// <param name="stage">The base stage.</param>
  /// <param name="last">The last built stage of each refit begun, by its layout name.</param>
  /// <exception cref="BoxOpException">No refit has the stage, the base is not finished, a slot or a refit is taken
  /// twice, or a refit another needs is not complete.</exception>
  public static Built Of(
    IReadOnlyList<MachineRefit> refits,
    int finished,
    int stage,
    IReadOnlyCollection<string> last
  ) {
    if (last.Count == 0)
      return stage;
    if (stage < finished)
      throw new BoxOpException(
        $"a refit goes on at stage {finished}, not {stage}"
      );
    foreach (string name in last)
      if (!refits.Any(r => r.Stages.Any(s => s.Name == name)))
        throw new BoxOpException($"the block has no refit stage {name}");
    List<(MachineRefit Refit, int Count)> on =
    [
      .. refits.SelectMany(r =>
        last.Select(name =>
            (r, r.Stages.TakeWhile(s => s.Name != name).Count() + 1)
          )
          .Where(p => p.Item2 <= r.Stages.Count)
      ),
    ];
    foreach (var slot in on.GroupBy(p => p.Refit.Slot))
      if (slot.Count() > 1)
        throw new BoxOpException($"slot {slot.Key} holds one refit");
    foreach (var (refit, _) in on)
      if (
        refit.Need != null
        && !on.Any(p =>
          p.Refit.Name == refit.Need && p.Count == p.Refit.Stages.Count
        )
      )
        throw new BoxOpException($"{refit.Name} needs {refit.Need} complete");
    return new Built(
      finished,
      [.. on.SelectMany(p => p.Refit.Stages.Take(p.Count))]
    );
  }

  /// <summary>The element patterns the refits add to a finished machine's, and the paths they leave out of it.</summary>
  public (string[] Add, string[] Drop) Drawn() {
    var add = new List<string>();
    var drop = new List<string>();
    foreach (RefitStage s in Refits) {
      add.RemoveAll(p => RefitSlot.Under(p, s.Removes));
      drop.AddRange(s.Removes);
      drop.RemoveAll(p => s.Elements.Contains(p));
      add.AddRange(s.Elements);
    }
    return (
      [
        .. add.Select(p =>
          p.EndsWith("/*", StringComparison.Ordinal) ? p : p + "/*"
        ),
      ],
      [.. drop]
    );
  }
}
