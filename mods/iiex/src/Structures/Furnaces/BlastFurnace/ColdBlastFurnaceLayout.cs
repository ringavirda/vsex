using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>The cold blast furnace on its hearth part: the hearth's 7x5 cells as the core, the laid courses
/// at z = +-3 with the two pass-throughs, the stack, and the top part's 3x3 cells on y10-y12. The hearth's tap and
/// nozzle cells carry the furnace's roles.</summary>
public static class ColdBlastFurnaceLayout {
  /// <summary>The code of each part in the layout without its side segment.</summary>
  internal static readonly string[] Parts =
  [
    "iiex:furnace-coldblasthearth",
    "iiex:furnace-coldblasttop",
  ];

  /// <summary>The top part's code, standing on the north-facing furnace; its principal is the cell at (-1,10,0).</summary>
  public const string TopCode = "iiex:furnace-coldblasttop-n";

  /// <summary>Draws the furnace on <paramref name="s"/>: the hearth principal at (0,0,0), the top part's
  /// principal at (-1,10,0) when the top stands north-turned. The top turns freely about the throat, so its
  /// principal stands at any of the four cells round (0,10,0).</summary>
  /// <param name="s">The layout builder of the hearth's block definition.</param>
  public static void Draw(MultiblockLayoutBuilder s) =>
    s.Origin(-3, -3)
      .Core('C')
      .Legend(
        'C',
        IiexBlocks.FurnaceColdblasthearth.WithSide(BlockFacing.NORTH)
      )
      .Legend('#', IiexCodes.Lining)
      .Legend('b', IiexCodes.Stack)
      .Legend('m', IiexCodes.StackFill)
      .Legend('P', IiexCodes.PipePassthroughAny)
      .Legend('D', TopCode)
      .Legend('f', ExCodes.Filler)
      .Legend('I', ExCodes.Filler)
      .Legend('S', ExCodes.Filler)
      .Legend('Y', ExCodes.Filler)
      .Legend('T', ExCodes.Filler)
      .Legend('c', IiexCodes.ChargeShaft)
      .Legend('h', IiexCodes.HearthCell)
      .Legend('a', VanillaCodes.Air)
      .Legend('A', VanillaCodes.Air)
      .Role('c', FurnaceCellRoles.Chargeable)
      .Role('h', FurnaceCellRoles.Chargeable)
      .Role('h', FurnaceCellRoles.Pool)
      .Role('Y', FurnaceCellRoles.Tuyere)
      .Role('T', FurnaceCellRoles.Tuyere)
      .Role('I', FurnaceCellRoles.MetalTap)
      .Role('S', FurnaceCellRoles.SlagTap)
      .Role('D', FurnaceCellRoles.ChargeDoor)
      .FreeTurn('D', 'A')
      .Role('C', CellRoles.NoSnow)
      .Role('h', CellRoles.NoSnow)
      .Layer(
        0,
        """
        b b b b b b b
        f f f f f f f
        . f f f f f .
        . f f C f f .
        . f f f f f .
        f f f f f f f
        b b b b b b b
        """
      )
      .Layer(
        1,
        """
        b b b b b b b
        f f f f f f f
        . f f f f f .
        . S h h h I .
        . f f f f f .
        f f f f f f f
        b b b b b b b
        """
      )
      .Layer(
        2,
        """
        b b b P b b b
        f f f Y f f f
        f f f f f f f
        f f c c c f f
        f f f f f f f
        f f f T f f f
        b b b P b b b
        """
      )
      .Layer(
        3,
        """
        b b b b b b b
        b m # # # m b
        b # c c c # b
        b # c c c # b
        b # c c c # b
        b m # # # m b
        b b b b b b b
        """
      )
      .Layer(
        4,
        """
        b b b b b b b
        b m # # # m b
        b # c c c # b
        b # c c c # b
        b # c c c # b
        b m # # # m b
        b b b b b b b
        """
      )
      .Layer(
        5,
        """
        b b b b b b b
        b m # # # m b
        b # c c c # b
        b # c c c # b
        b # c c c # b
        b m # # # m b
        b b b b b b b
        """
      )
      .Layer(
        6,
        """
        . . . . . . .
        . b b # b b .
        . b # c # b .
        . # c c c # .
        . b # c # b .
        . b b # b b .
        . . . . . . .
        """
      )
      .Layer(
        7,
        """
        . . . . . . .
        . b b # b b .
        . b # c # b .
        . # c c c # .
        . b # c # b .
        . b b # b b .
        . . . . . . .
        """
      )
      .Layer(
        8,
        """
        . . . . . . .
        . b b b b b .
        . b m # m b .
        . b # c # b .
        . b m # m b .
        . b b b b b .
        . . . . . . .
        """
      )
      .Layer(
        9,
        """
        . . . . . . .
        . b b b b b .
        . b m m m b .
        . b m a m b .
        . b m m m b .
        . b b b b b .
        . . . . . . .
        """
      )
      .Layer(
        10,
        """
        . . . . . . .
        . . . . . . .
        . . f f f . .
        . . D A f . .
        . . f f f . .
        . . . . . . .
        . . . . . . .
        """
      )
      .Layer(
        11,
        """
        . . . . . . .
        . . . . . . .
        . . f f f . .
        . . f a f . .
        . . f f f . .
        . . . . . . .
        . . . . . . .
        """
      )
      .Layer(
        12,
        """
        . . . . . . .
        . . . . . . .
        . . f f f . .
        . . f a f . .
        . . f f f . .
        . . . . . . .
        . . . . . . .
        """
      );
}
