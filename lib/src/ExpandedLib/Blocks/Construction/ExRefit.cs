using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>How far a refit of a machine has come.</summary>
public enum ExRefitState {
  /// <summary>Not marked: the machine stands as built.</summary>
  None,

  /// <summary>Marked, and nothing paid: the machine goes on working.</summary>
  Marked,

  /// <summary>At least one stage is paid and one is left: the machine stands still.</summary>
  Begun,

  /// <summary>Every stage is paid.</summary>
  Complete,
}

/// <summary>A further set of parts a finished machine takes, paid stage by stage: one entry of the
/// <c>refits</c> list beside the <c>stages</c> of an <see cref="ExRightClickConstructable"/>.</summary>
public class ExRefit {
  /// <summary>The full name, <c>domain:name</c>, unique on its block; the save keeps the refit under
  /// it and the player reads it as the lang entry <c>domain:refit-name</c>.</summary>
  public string Name = "";

  /// <summary>The slot of the machine it takes. A slot holds one refit.</summary>
  public string Slot = "";

  /// <summary>The <see cref="Name"/> of a refit declared before it that has to be complete first; null
  /// for none. Only the two joined so may add or remove the same element, or one inside the other's, from
  /// different slots.</summary>
  public string? Need;

  /// <summary>The item code of the diagram that marks it.</summary>
  public string Diagram = "";

  /// <summary>Whether it comes off once complete.</summary>
  public bool ComesOff;

  /// <summary>The stages in build order, at least one. The first is paid stage 1; there is no placed
  /// stage. Each wants a tool or a material. None is <see cref="ExConstructionStage.Optional"/>, bills shaft keys
  /// (<see cref="ExConstructionStage.OpensPorts"/>) or gives stacks back.</summary>
  public ExConstructionStage[] Stages = [];

  internal const string OpensKey = "opensPortsAt";
  internal const string ClosesKey = "closesPortsAt";

  /// <summary>Cells the machine holds without the refit whose port stays shut until its last stage is
  /// paid, from the principal, north frame. A port on a cell the refit adds opens then without being
  /// named. A cell's port is its <c>portFace</c> and its hosted behaviours, all together.</summary>
  public Vec3i[] OpensPortsAt = [];

  /// <summary>Cells whose port shuts when the last stage is paid, from the principal, north
  /// frame.</summary>
  public Vec3i[] ClosesPortsAt = [];

  /// <summary>The name shown to the player, in the current language.</summary>
  public string DisplayName => Lang.Get(NameKey);

  internal string NameKey {
    get {
      var name = new AssetLocation(Name);
      return $"{name.Domain}:refit-{name.Path}";
    }
  }

  /// <summary>The machines the refits of a diagram are for.</summary>
  /// <param name="api">The api of the side that asks; its blocks are loaded.</param>
  /// <param name="diagram">The item code of the diagram, <c>domain:path</c>.</param>
  /// <returns>One block a machine, the north variant of one placed by its side, in the order the blocks were
  /// loaded; empty for an item that marks no refit.</returns>
  public static IReadOnlyList<Block> MachinesFor(
    ICoreAPI api,
    string diagram
  ) =>
    RefitCatalogue.Of(api).TryGetValue(diagram, out Block[]? machines)
      ?
      [
        .. machines
          .GroupBy(b => ConstructionSides.North(b) ?? b.Code)
          .Select(g =>
            g.FirstOrDefault(b => b.Code.Equals(g.Key)) ?? g.First()
          ),
      ]
      : [];

  /// <summary><see cref="DisplayName"/>, so a line names the refit it is given as an argument.</summary>
  public override string ToString() => DisplayName;

  private IEnumerable<string> Elements =>
    Stages.SelectMany(s =>
      (s.AddElements ?? []).Concat(s.RemoveElements ?? [])
    );

  // An element is drawn with every element under it.
  private static bool Overlap(string a, string b) =>
    $"{a}/".StartsWith($"{b}/", StringComparison.Ordinal)
    || $"{b}/".StartsWith($"{a}/", StringComparison.Ordinal);

  /// <summary>Checks the refits one block declares, their stages holding the elements they draw.</summary>
  /// <param name="refits">The refits in the order declared.</param>
  /// <param name="owner">Names the block in the message.</param>
  /// <exception cref="InvalidOperationException">A refit has no name, slot, diagram or stage, a name is
  /// taken, a need is not declared before it, a stage is of a kind a refit does not have or wants neither
  /// tool nor material, or two refits of different slots, neither needing the other, share an element or name one
  /// inside the other's. More than 5 refits, or more than 15
  /// stages of one, are refused too.</exception>
  internal static void Check(IReadOnlyList<ExRefit> refits, string owner) {
    if (refits.Count > StagePoint.MaxRefits)
      throw new InvalidOperationException(
        $"{owner}: declares {refits.Count} refits, at most {StagePoint.MaxRefits} are kept apart."
      );
    for (int i = 0; i < refits.Count; i++) {
      ExRefit refit = refits[i];
      Exception Fault(string what) =>
        new InvalidOperationException(
          $"{owner}: refit {i} '{refit.Name}' {what}."
        );
      if (
        refit.Name == ""
        || refit.Slot == ""
        || refit.Diagram == ""
        || refit.Stages.Length == 0
      )
        throw Fault("wants a name, a slot, a diagram and a stage");
      if (refit.Stages.Length > StagePoint.MaxStages)
        throw Fault($"has more than {StagePoint.MaxStages} stages");
      ExRefit[] before = [.. refits.Take(i)];
      if (before.Any(r => r.Name == refit.Name))
        throw Fault("is declared twice");
      if (refit.Need != null && before.All(r => r.Name != refit.Need))
        throw Fault($"needs '{refit.Need}', which is not declared before it");
      if (
        refit.Stages.Any(s =>
          s.Optional || s.OpensPorts || s.ReturnStacks is { Length: > 0 }
        )
      )
        throw Fault(
          "has a stage that is optional, bills shaft keys or gives back"
        );
      if (
        refit.Stages.Any(s =>
          s.Tool == null && s.RequireStacks is not { Length: > 0 }
        )
      )
        throw Fault("has a stage that wants neither tool nor material");
      foreach (ExRefit other in before)
        if (
          other.Slot != refit.Slot
          && other.Name != refit.Need
          && refit.Elements.FirstOrDefault(e =>
            other.Elements.Any(o => Overlap(e, o))
          )
            is { } shared
        )
          throw Fault($"shares the element '{shared}' with '{other.Name}'");
    }
  }
}

/// <summary>A block entity whose machine says when a refit may be worked on.</summary>
public interface IRefitHost {
  /// <summary>What keeps <paramref name="stage"/> from being built or taken back now, asked at every
  /// payment and take-back on either side and never at the mark.</summary>
  /// <param name="refit">The refit worked on.</param>
  /// <param name="stage">The stage the click would pay or take back.</param>
  /// <returns>The translated sentence shown to the player, such as "Stop the engine first"; null when the
  /// work may go on.</returns>
  string? RefitHeldBy(ExRefit refit, ExConstructionStage stage);

  /// <summary>Whether the machine is broken down: no refit is marked, paid or taken back until it is mended. Asked on
  /// either side; false unless the host says otherwise.</summary>
  bool RefitNeedsMending => false;
}
