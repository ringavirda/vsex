using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Casting.BlockEntities;

/// <summary>
/// The floor flask at its floor and pit depths. Differs from <see cref="BlockEntitySandCastingCell"/> in
/// the cup of a carried pour and the feed it draws;
/// the pit depth has a second tap, on the principal's west side.
/// </summary>
[BlockEntityRegister]
public class BlockEntitySandCastingFloorFlask : BlockEntitySandCastingCell {
  private bool IsPit => Block.Variant["depth"] == "pit";

  /// <summary>The tap every filling of the floor and the pit flask cuts at its south face, from its floor to the sand's top, in voxels of the principal cell's frame.</summary>
  internal static readonly Cuboidf TapCut = new(7f, 12f, 12f, 9f, 14f, 14f);

  /// <summary>Height in voxels of the flask's rim, in the principal cell's frame.</summary>
  internal const float Rim = 16f;

  /// <inheritdoc/>
  protected override Cuboidf? CupBox => base.CupBox ?? TapCup(TapCut, Rim);

  /// <inheritdoc/>
  protected override Vec3f? SecondCanalFace(Cuboidf cup) =>
    IsPit ? new Vec3f(0f, cup.Y2, (cup.Z1 + cup.Z2) / 2f) : null;
}
