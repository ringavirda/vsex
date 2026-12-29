using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Cupola;

/// <summary>The cupola furnace's 74 cells with the hearth part as its core: the hearth's 25 cells, the two laid
/// courses, the charge column and pool, the door cell and the top part's ring and hat. The hearth's tap and
/// tuyere cells carry the furnace's roles.</summary>
public static class CupolaFurnaceLayout {
  /// <summary>The code of each part in the layout without its side segment.</summary>
  internal static readonly string[] Parts =
  [
    "iiex:furnace-cupolahearth",
    "iiex:furnace-cupolatop",
  ];

  /// <summary>Draws the furnace on <paramref name="s"/>: the hearth principal at the centre of layer 0, the top
  /// part's principal at (1,5,0) when the top stands north-turned. The top turns freely about the shaft, so its
  /// principal stands at any of the four cells round (0,5,0).</summary>
  /// <param name="s">The layout builder of the hearth's block definition.</param>
  public static void Draw(MultiblockLayoutBuilder s) =>
    s.Origin(-1, -1)
      .Core('C')
      .Legend('C', IiexBlocks.FurnaceCupolahearth.WithSide(BlockFacing.NORTH))
      .Legend('#', IiexCodes.CupolaLining)
      .Legend('b', IiexCodes.Hooped)
      .Legend('D', IiexBlocks.FurnaceCupolatop.WithSide(BlockFacing.NORTH))
      .Legend('f', ExCodes.Filler)
      .Legend('I', ExCodes.Filler)
      .Legend('Y', ExCodes.Filler)
      .Legend('T', ExCodes.Filler)
      .Legend('c', IiexCodes.ChargeShaft)
      .Legend('O', IiexCodes.ChargeShaft)
      .Legend('h', IiexCodes.HearthCell)
      .Legend('a', VanillaCodes.Air)
      .Role('c', FurnaceCellRoles.Chargeable)
      .Role('O', FurnaceCellRoles.Chargeable)
      .Role('h', FurnaceCellRoles.Chargeable)
      .Role('h', FurnaceCellRoles.Pool)
      .Role('Y', FurnaceCellRoles.Tuyere)
      .Role('T', FurnaceCellRoles.Tuyere)
      .Role('I', FurnaceCellRoles.MetalTap)
      .Role('D', FurnaceCellRoles.ChargeDoor)
      .FreeTurn('D', 'O')
      .Role('C', CellRoles.NoSnow)
      .Role('h', CellRoles.NoSnow)
      .Layer(
        0,
        """
        f f f
        f C f
        f f f
        """
      )
      .Layer(
        1,
        """
        f f f
        I h f
        f f f
        """
      )
      .Layer(
        2,
        """
        f Y f
        f c f
        f T f
        """
      )
      .Layer(
        3,
        """
        b # b
        # c #
        b # b
        """
      )
      .Layer(
        4,
        """
        b # b
        # c #
        b # b
        """
      )
      .Layer(
        5,
        """
        f f f
        f O D
        f f f
        """
      )
      .Layer(
        6,
        """
        f f f
        f a f
        f f f
        """
      )
      .Layer(
        7,
        """
        f f f
        f a f
        f f f
        """
      )
      .Layer(
        8,
        """
        . . .
        . f .
        . . .
        """
      )
      .Layer(
        9,
        """
        . . .
        . f .
        . . .
        """
      );
}
