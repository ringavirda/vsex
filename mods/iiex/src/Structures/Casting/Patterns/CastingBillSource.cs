using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Industry.Casting;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Casting.Patterns;

/// <summary>The loaded patterns as Foundry edges: one for each station with a job of the pattern, in station
/// code order, the first of a code being the one a bill uses.</summary>
internal sealed class CastingBillSource : IBillSource {
  private const string GreenSand = "iiex:greensand";

  public IEnumerable<BillEdge> Edges(IWorldAccessor world) {
    var flasks = new Dictionary<string, string>();
    foreach (CollectibleObject pattern in world.Collectibles) {
      foreach (MoldSpec spec in CastingWork.SpecsOf(pattern)) {
        // A spec is built only for a registered station.
        CastingWork.TryStation(spec.Station, out CastingStationKind? kind);
        if (!flasks.TryGetValue(kind!.Block, out string? flask))
          flasks[kind.Block] = flask = FirstBlock(world, kind.Block);
        yield return Edge(world, pattern, spec, flask);
      }
    }
  }

  private static BillEdge Edge(
    IWorldAccessor world,
    CollectibleObject pattern,
    MoldSpec spec,
    string flask
  ) {
    string output = spec.Output.Code.ToString();
    string molten = MoltenOf(world, output);
    if (molten != CupolaBill.CastIron)
      BillSources.RegisterMelt(molten, CupolaBill.Shared);
    int perPour = spec.Capacity + spec.Share;
    List<BillInput> inputs = [new(molten, perPour)];
    if (spec.Core != null)
      inputs.Add(new BillInput(spec.Core, spec.Pieces));
    if (spec.Mould == MouldKind.Closed)
      inputs.Add(new BillInput(GreenSand, 1));
    inputs.Add(new BillInput(pattern.Code.ToString(), 1, BillUse.Kept));
    inputs.Add(new BillInput(flask, 1, BillUse.Kept));
    return new BillEdge(
      output,
      spec.Pieces,
      BillDepartment.Foundry,
      inputs,
      [],
      flask,
      "iiex:casting",
      Describe: pours =>
        [
          new BillNote("iiex:bill-pours", [pours, spec.Pieces]),
          new BillNote("iiex:bill-units", [perPour]),
        ]
    );
  }

  /// <summary>The molten code a casting asks for: its output's own metal when a vanilla ingot of it
  /// is loaded, else cast iron.</summary>
  internal static string MoltenOf(IWorldAccessor world, string output) {
    var at = new AssetLocation(output);
    CollectibleObject? made =
      (CollectibleObject?)world.GetItem(at) ?? world.GetBlock(at);
    return
      made?.Variant is { } variant
      && variant.TryGetValue("metal", out string? metal)
      && world.GetItem(new AssetLocation("game", $"ingot-{metal}")) != null
      ? CupolaBill.MoltenPrefix + metal
      : CupolaBill.CastIron;
  }

  private static string FirstBlock(IWorldAccessor world, string wildcard) {
    var pattern = new AssetLocation(wildcard);
    return world
        .Blocks.FirstOrDefault(b =>
          b?.Code != null && WildcardUtil.Match(pattern, b.Code)
        )
        ?.Code.ToString()
      ?? wildcard;
  }
}
