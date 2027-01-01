using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Flue;

/// <summary>What stands behind an opening a brick flue joins.</summary>
public enum FlueOpeningKind {
  /// <summary>A boiler's flue opening.</summary>
  Boiler,

  /// <summary>The outlet of a hood over a hearth.</summary>
  Hood,

  /// <summary>The neck of a furnace that burns by itself.</summary>
  Fire,

  /// <summary>A chimney's opening, which the others draw to.</summary>
  Chimney,
}

/// <summary>An opening a brick flue joins face to face.</summary>
/// <param name="Kind">What stands behind it.</param>
/// <param name="Cell">The cell the opening is in; its y is the level a run to it lies at.</param>
/// <param name="Face">The side of <paramref name="Cell"/> the opening is on, one of the four horizontal ones.</param>
/// <param name="Lit">Whether the fire behind it burns; of a chimney, whether it is finished and draws.</param>
/// <param name="GasHeat">The heat of the gas that leaves by it, in C; the outside air's when nothing burns. Not read of a chimney.</param>
/// <param name="RefractoryOnly">Whether it takes a flue of refractory brick only.</param>
/// <param name="HeatKw">Heat in kW the fire gives the room's air it draws in; 0 where <paramref name="GasHeat"/> states the gas. Read of a hood.</param>
/// <param name="PassesAir">Whether air comes in through the fire; a shut one still counts among the lit. Read of a furnace that burns by itself.</param>
public sealed record FlueOpening(
  FlueOpeningKind Kind,
  BlockPos Cell,
  BlockFacing Face,
  bool Lit,
  float GasHeat,
  bool RefractoryOnly = false,
  float HeatKw = 0,
  bool PassesAir = true
);

/// <summary>A structure a brick flue joins; implemented by the block of its principal cell.</summary>
public interface IFlueAnswer {
  /// <summary>The opening on one side of one cell of this structure.</summary>
  /// <param name="blocks">The accessor of the world.</param>
  /// <param name="principal">The structure's principal cell.</param>
  /// <param name="cell">The cell asked about: the principal, a filler cell of the structure, or an open cell up to
  /// <see cref="FlueOpenings.ColumnReach"/> over one beside the principal, which may be no cell of this structure.</param>
  /// <param name="face">The horizontal side of <paramref name="cell"/> asked about.</param>
  /// <returns>The opening, its cell and face those asked about; null when there is none.</returns>
  FlueOpening? FlueOpeningAt(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell,
    BlockFacing face
  );
}
