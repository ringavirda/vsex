using System.Collections.Generic;
using ExpandedLib.Assembling;
using ExpandedLib.Definitions;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkPipe.Blocks;

[BlockRegister]
public partial class BlockFluidIntake
  : BlockNetworkNode,
    IExBlockDefProvider,
    IHandAssemblyPart {
  public override string NetworkType => "pipe";

  /// <summary>The fluid-intake blocktype, authored in C#.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [FluidIntake(domain)];

  private static ExBlockDef FluidIntake(string domain) =>
    ExBlockDef
      .Create(domain, "pipe", "pipe/fluidintake")
      .Class<BlockFluidIntake>()
      .EntityClass<BlockEntityFluidIntake>()
      .HandAssembly("game:wrench-*", "iiex:bolt", 2)
      .Material(EnumBlockMaterial.Metal)
      .VariantGroup("type", "fluidintake")
      .VariantGroup("orientation", "n", "s", "w", "e")
      .NetworkOriented()
      .CreativeTab("general", "*-fluidintake-s")
      .CreativeTab("iiex", "*-fluidintake-s")
      .ShapeByType("*-n", "iiex:pipe/fluidintake", rotateY: 180)
      .ShapeByType("*-e", "iiex:pipe/fluidintake", rotateY: 90)
      .ShapeByType("*-s", "iiex:pipe/fluidintake", rotateY: 0)
      .ShapeByType("*-w", "iiex:pipe/fluidintake", rotateY: 270)
      .SideSolid(false)
      .LightAbsorption(0)
      .SideOpaque(false);

  // AllowedOrientations comes from BlockNetworkNode; the fallback is "s", not the first-listed orientation.
  protected override string GetFallbackOrientation(string? type) => "s";

  /// <summary>Opts into <c>GetWrenchOrientations</c> cycling all four facings, since the intake rests on water in any of them.</summary>
  protected override bool IsFullCube => true;

  /// <summary>The intake may only be placed on top of a water block; the full functional check lives on its block entity.</summary>
  protected override string? CellRefusal(
    IWorldAccessor world,
    BlockSelection selection
  ) {
    OnWater(world, selection.Position, out string? refusal);
    return refusal;
  }

  /// <summary>Refuses a placement of the intake whose cell has no water under it; hand assembly places through <c>DoPlaceBlock</c> and reaches this, not <see cref="CellRefusal"/>.</summary>
  public bool Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) => OnWater(world, pos, out failureCode);

  private static bool OnWater(
    IWorldAccessor world,
    BlockPos pos,
    out string? failureCode
  ) {
    Block below = world.BlockAccessor.GetBlock(
      pos.DownCopy(),
      BlockLayersAccess.Fluid
    );
    // A plain code resolved through Lang.Get("placefailure-" + code), not literal text.
    failureCode =
      below.LiquidCode == "water" ? null : "iiex-fluidintake-nowater";
    return failureCode == null;
  }

  /// <summary>Keeps the orientation in sync and never self-breaks; water is not an attachable surface, and losing it only disables the intake.</summary>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neighbour
  ) {
    if (Orientation == null)
      return;

    RecalculateAndSyncOrientations(world, pos);
  }
}
