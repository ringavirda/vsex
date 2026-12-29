using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The calcining kiln's core: a shaft of eight columns round a central pillar, roasting
/// ironstone in its own walls. One def stands for each brick, its layout pinned to that brick.</summary>
[BlockRegister]
public partial class BlockKilnCore : BlockFurnaceCoreBase, IExBlockDefProvider {
  #region Code-first definition

  /// <summary>The bricks a kiln is built of: those the top hopper is made in.</summary>
  public static readonly string[] Bricks =
  [
    IiexBlocks.HopperTop.Brick.Fire,
    IiexBlocks.HopperTop.Brick.Black,
    IiexBlocks.HopperTop.Brick.Brown,
    IiexBlocks.HopperTop.Brick.Cream,
    IiexBlocks.HopperTop.Brick.Gray,
    IiexBlocks.HopperTop.Brick.Orange,
    IiexBlocks.HopperTop.Brick.Red,
    IiexBlocks.HopperTop.Brick.Tan,
  ];

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    Bricks.Select(brick => KilnOf(domain, brick));

  private static ExBlockDef KilnOf(string domain, string brick) {
    (string baseTexture, string[] overlays) =
      BandedBrickDefinitions.FaceTexture(brick);
    return BrickCore(
        domain,
        FurnaceCode,
        "kilncore",
        $"furnace/kilncore-{brick}",
        brick
      )
      .Class<BlockKilnCore>()
      .EntityClass<BlockEntityCalciningKiln>()
      .Texture("all", baseTexture, overlays)
      .Texture("north", baseTexture, [.. overlays, "iiex:block/furnace/n"])
      .Texture("south", baseTexture, [.. overlays, "iiex:block/furnace/ck"])
      .MultiblockLayout(s =>
        s.Origin(-2, -2)
          .Core('C')
          .Legend('b', IiexCodes.KilnBanded(brick))
          .Legend('B', IiexCodes.KilnBanded(brick))
          .Legend('o', IiexCodes.KilnHooped(brick))
          .Legend('p', IiexCodes.KilnPlain(brick))
          .Legend('c', IiexCodes.ChargeShaft)
          .Legend('C', $"iiex:furnace-kilncore-{brick}-*")
          .Legend('K', "iiex:furnace-kilncone")
          .Legend('H', "iiex:furnace-kilnhead")
          .Legend('T', IiexBlocks.HopperTop.WithBrick(brick))
          .Legend('E', "iiex:furnace-kilneye-*-s")
          .Legend('e', "iiex:furnace-kilneye-*-n")
          .Legend('W', "iiex:furnace-kilneye-*-w")
          .Legend('V', "iiex:furnace-kilneye-*-e")
          .Role('c', FurnaceCellRoles.Chargeable)
          .Role('c', CellRoles.NoSnow)
          .Role('B', CellRoles.NoSnow)
          .Layer(
            0,
            """
            b . . . b
            b B B B b
            . B C B .
            b B B B b
            b . . . b
            """
          )
          .Layer(
            1,
            """
            b e e e b
            b c c c b
            W c K c V
            b c c c b
            b E E E b
            """
          )
          .Layer(
            2,
            """
            b b b b b
            b c c c b
            b c p c b
            b c c c b
            b b b b b
            """
          )
          .Layer(
            3,
            """
            b b b b b
            b c c c b
            b c p c b
            b c c c b
            b b b b b
            """
          )
          .Layer(
            4,
            """
            o o o o o
            o c c c o
            o c p c o
            o c c c o
            o o o o o
            """
          )
          .Layer(
            5,
            """
            o o o o o
            o c c c o
            o c H c o
            o c c c o
            o o o o o
            """
          )
          .Layer(
            6,
            """
            . . . . .
            . . . . .
            . . T . .
            . . . . .
            . . . . .
            """
          )
      );
  }

  #endregion
}
