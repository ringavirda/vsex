using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace ExpandedLib.Industry.Casting;

/// <summary>One kind of casting station a casting job can press at: the moulds it takes, the
/// sand meshes its cells show, what it is called and how its metal is drawn.</summary>
/// <param name="Code">The key of the station's casting machine, domain included.</param>
/// <param name="Moulds">The moulds a pattern may declare for this station; never empty.</param>
/// <param name="SandBase">Shape asset of the flat rammed sand, shown once the station is rammed and not yet impressed.</param>
/// <param name="SandHalf">Shape asset of the half-height sand.</param>
/// <param name="SandItem">Item code of the moulding sand a player rams the station with; a wildcard such as <c>game:sand-*</c> matches a family.</param>
/// <param name="Name">Lang key of the station as a sentence names it, in the grammatical form that follows "in the".</param>
/// <param name="Block">Code wildcard of the blocks that stand as this station, domain included; bills and checks show them.</param>
/// <param name="Surface">The surfaces file the metal of every filling pressed in this station is drawn by, domain
/// included: <c>exlib:casting/filling</c> is <c>surfaces/casting/filling.json</c> of <c>exlib</c>.</param>
public sealed record CastingStationKind(
  string Code,
  IReadOnlyList<MouldKind> Moulds,
  string SandBase,
  string SandHalf,
  string SandItem,
  string Name,
  string Block,
  string Surface
) {
  /// <summary>Whether a pattern may declare <paramref name="mould"/> at this station.</summary>
  public bool Takes(MouldKind mould) => Moulds.Contains(mould);

  /// <summary>Whether <paramref name="itemCode"/> is the moulding sand this station is rammed with.</summary>
  /// <param name="itemCode">Full item code, domain included; null or empty never matches.</param>
  public bool Matches(string? itemCode) =>
    !string.IsNullOrEmpty(itemCode)
    && WildcardUtil.Match(
      new AssetLocation(SandItem),
      new AssetLocation(itemCode)
    );
}
