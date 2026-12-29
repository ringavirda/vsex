using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>The puddling furnace's layout with the hearth part as its core: the hearth, firebox and roof parts,
/// the laid brick of the walls, the stack foot and the lowest ring course of the chimney. The courses over it and
/// the chimney top are read by <see cref="PuddlingChimney"/>.</summary>
public static class PuddlingFurnaceLayout {
  /// <summary>The code of each part of the furnace without its side segment.</summary>
  internal static readonly string[] Parts =
  [
    "iiex:furnace-puddlinghearth",
    "iiex:furnace-puddlingfirebox",
    "iiex:furnace-puddlingroof",
  ];

  /// <summary>Draws the furnace on <paramref name="s"/>: the hearth principal as the core.</summary>
  /// <param name="s">The layout builder of the hearth's block definition.</param>
  public static void Draw(MultiblockLayoutBuilder s) => Draw(s, false);

  /// <summary>Draws the furnace of the mirrored hand on <paramref name="s"/>: the cells of <see cref="Draw(MultiblockLayoutBuilder)"/>
  /// reflected across x, its three parts of the mirrored hand.</summary>
  /// <param name="s">The layout builder of the mirrored hearth's block definition.</param>
  public static void DrawMirrored(MultiblockLayoutBuilder s) =>
    Draw(s, true).MirrorX();

  private static MultiblockLayoutBuilder Draw(
    MultiblockLayoutBuilder s,
    bool mirrored
  ) =>
    s.Origin(-3, -2)
      .Core('H')
      .Legend(
        'H',
        mirrored
          ? IiexBlocks.FurnacePuddlinghearthmirror.Any
          : IiexBlocks.FurnacePuddlinghearth.Any
      )
      .Legend(
        'F',
        mirrored
          ? IiexBlocks.FurnacePuddlingfireboxmirror.WithSide(BlockFacing.NORTH)
          : IiexBlocks.FurnacePuddlingfirebox.WithSide(BlockFacing.NORTH)
      )
      .Legend(
        'R',
        mirrored
          ? IiexBlocks.FurnacePuddlingroofmirror.WithSide(BlockFacing.NORTH)
          : IiexBlocks.FurnacePuddlingroof.WithSide(BlockFacing.NORTH)
      )
      .Legend('f', ExCodes.Filler)
      .Legend('g', ExCodes.Filler)
      .Legend('h', ExCodes.Filler)
      .Legend('r', ExCodes.Filler)
      .Legend('p', IiexCodes.PuddlingPull)
      .Legend('u', IiexCodes.PuddlingFootBore)
      .Legend('b', IiexCodes.StackFootBrick)
      .Legend('l', IiexCodes.StackFootWall)
      .Legend('t', IiexCodes.StackFootFloor)
      .Legend('n', IiexCodes.PuddlingRing)
      .Legend('A', VanillaCodes.Air)
      .Role('g', FurnaceCellRoles.Firebox)
      .Role('A', FurnaceCellRoles.Flue)
      .Role('A', CellRoles.NoSnow)
      .Role('t', CellRoles.NoSnow)
      .Role('u', FurnaceCellRoles.Flue)
      .Role('H', FurnaceCellRoles.SlagTap)
      .Layer(
        0,
        """
        f f f h h b b b
        f f f h h t t b
        f F f H h b b b
        """
      )
      .Layer(
        1,
        """
        f f f h h l l b
        f g f h h r A l
        f g f h h l l b
        . . . . . . p .
        """
      )
      .Layer(
        2,
        """
        f f f h h b l b
        f r R r r r A l
        f f f h h b l b
        """
      )
      .Layer(
        3,
        """
        . . . . . n n n
        . . . . . n u n
        . . . h h n n n
        """
      );
}
