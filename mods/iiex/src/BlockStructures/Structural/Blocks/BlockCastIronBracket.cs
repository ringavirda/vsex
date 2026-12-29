using ExpandedLib.Assembling;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Structural.Blocks;

/// <summary>
/// A wall bracket whose back plate lands on a wall that accepts an attachment on its face toward the bracket, the
/// block clicked offered first; it breaks with its wall.
/// </summary>
[BlockRegister]
public class BlockCastIronBracket : Block, IHandAssemblyPart {
  /// <summary>The refusal code for a placement with no solid wall face behind it, resolved through <c>placefailure-</c>.</summary>
  public const string NeedWallCode = "iiex-bracket-needwall";

  /// <summary>Whether a wall behind <paramref name="candidate"/> at <paramref name="pos"/> takes the back plate.</summary>
  /// <param name="world">The world the bracket is placed in.</param>
  /// <param name="pos">The cell the bracket would fill.</param>
  /// <param name="candidate">The facing variant offered; its side token names the back plate's wall.</param>
  /// <param name="failureCode"><see cref="NeedWallCode"/> on a refusal; null on acceptance.</param>
  /// <returns>False when no block behind the back plate accepts an attachment on its face toward the bracket.</returns>
  public bool Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) {
    BlockFacing? back = ExOrientation.FacingFromSide(candidate.Variant["side"]);
    if (back != null && WallAccepts(world.BlockAccessor, pos, back, candidate)) {
      failureCode = null;
      return true;
    }
    failureCode = NeedWallCode;
    return false;
  }

  /// <summary>Ranks the candidate whose back plate sits against the clicked block ahead of the others.</summary>
  /// <param name="world">The world the bracket is placed in.</param>
  /// <param name="selection">The block the player aims at; a side click names the wall by its position.</param>
  /// <param name="candidate">The facing variant offered.</param>
  /// <returns>0 when the candidate's back plate is on the clicked block; 1 otherwise, including a top or bottom click.</returns>
  public int CandidateRank(
    IWorldAccessor world,
    BlockSelection selection,
    Block candidate
  ) {
    BlockFacing? back = ExOrientation.FacingFromSide(candidate.Variant["side"]);
    if (back == null)
      return 1;
    BlockPos cell = HandAssemblyTarget
      .Resolve(world.BlockAccessor, selection, candidate)
      .Cell;
    return cell.AddCopy(back).Equals(selection.Position) ? 0 : 1;
  }

  private static bool WallAccepts(
    IBlockAccessor access,
    BlockPos pos,
    BlockFacing back,
    Block bracket
  ) {
    BlockPos wallPos = pos.AddCopy(back);
    return access
      .GetBlock(wallPos)
      .CanAttachBlockAt(access, bracket, wallPos, back.Opposite);
  }

  /// <summary>Breaks the bracket, dropping itself, when the block on its back face no longer accepts an attachment on the face toward it. A beam or shaft standing on its top is left to the game's own support rules.</summary>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    BlockFacing? back = ExOrientation.FacingFromSide(Variant["side"]);
    if (back == null)
      return;
    if (!WallAccepts(world.BlockAccessor, pos, back, this))
      world.BlockAccessor.BreakBlock(pos, null);
  }
}
