using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every shipped pattern of the small, the floor and the pit flask, worked through the flask's own clicks from the empty flask to the shake-out, gives its casting. The long flask's are in <see cref="LongFlaskCopeTests"/>.</summary>
public class PatternCastGuards {
  private static CastingCellScenes Flask(string size) =>
    size switch {
      "pitflask" => CastingCellScenes.RammedFullPitFlask(),
      "floorflask" => CastingCellScenes.RammedFullFloorFlask(),
      _ => CastingCellScenes.RammedFull(),
    };

  private static string? Fault(string size, string type) {
    CastingCellScenes rig = Flask(size);
    ReflectionHelpers.SetField(rig.Cell, "_sand", SandStationLevel.Empty);
    rig.Click(rig.SandStack());
    rig.Click(rig.ShippedPatternStack(type));
    if (rig.Cell.Spec is not { } spec)
      return $"{type}: not pressed, {rig.LastError}";
    if (spec.Output.Type == EnumItemClass.Block)
      rig.World.Register(
        TestBlocks.Configure(new Block(), spec.Output.Code.ToString(), 9300)
      );
    for (int piece = 1; piece < spec.Pieces; piece++)
      rig.Click(rig.ShippedPatternStack(type));
    if (spec.Core is { } core) {
      if (!Cores.Contains(core))
        return $"{type}: its core {core} is no item";
      for (int piece = 0; piece < spec.Pieces; piece++)
        rig.Click(rig.CoreStack(core));
    }
    rig.PourUntilFull(
        1500f,
        spec.Takes(CastingCellScenes.Metal) ? null : spec.Metals[0]
      )
      .CoolToHardened();
    rig.Click(null);

    int cast = rig
      .Harvested.Where(s => s.Collectible.Code == spec.Output.Code)
      .Sum(s => s.StackSize);
    return cast == spec.Pieces
      ? null
      : $"{type}: {cast} of {spec.Pieces} {spec.Output.Code}";
  }

  private static readonly HashSet<string> Cores =
  [
    .. CoreItemDefinitions.Kinds.Select(k =>
      $"iiex:{CoreItemDefinitions.DryPrefix}{k}"
    ),
  ];

  [Theory]
  [InlineData("smallflask")]
  [InlineData("floorflask")]
  [InlineData("pitflask")]
  // Fails when a pattern cannot be worked into its casting by the flask's clicks: without the core verb every cored pit casting comes back as scrap.
  public void Every_pattern_pours_its_casting(string size) {
    string[] types = CastingJobSpecs.PatternTypesAt(size);
    Assert.NotEmpty(types);

    Assert.Empty(types.Select(t => Fault(size, t)).OfType<string>());
  }
}
