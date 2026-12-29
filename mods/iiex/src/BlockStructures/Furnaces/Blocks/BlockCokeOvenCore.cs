using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The beehive coke oven's core: one sealed chamber in its own walls, turning
/// bituminous coal into vanilla <c>game:coke</c> in bulk.</summary>
[BlockRegister]
public partial class BlockCokeOvenCore
  : BlockFurnaceCoreBase,
    IExBlockDefProvider {
  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      Core(domain, FurnaceCode, "cokeovencore", "furnace/cokeovencore")
        .Class<BlockCokeOvenCore>()
        .EntityClass<BlockEntityCokeOven>()
        .Texture("all", "game:block/clay/brick/four/running/fire1")
        .Texture(
          "north",
          "game:block/clay/brick/four/running/fire1",
          "iiex:block/furnace/n"
        )
        .Texture(
          "south",
          "game:block/clay/brick/four/running/fire1",
          "iiex:block/furnace/co"
        )
        .MultiblockLayout(s =>
          s.Origin(-2, -2)
            .Core('C')
            .Legend('#', VanillaCodes.FireBricks)
            .Legend('c', IiexCodes.ChargeShaft)
            .Legend('-', VanillaCodes.FireSlab(BlockFacing.UP))
            .Legend('i', VanillaCodes.FireSlab(BlockFacing.SOUTH))
            .Legend('C', IiexBlocks.FurnaceCokeovencore.Any)
            .Legend(
              'D',
              IiexBlocks.FurnaceCokechargedoor.WithSide(BlockFacing.NORTH)
            )
            .Legend(
              'L',
              IiexBlocks.FurnaceChargelid.WithSide(BlockFacing.NORTH)
            )
            .Legend(
              'H',
              IiexBlocks.HopperTop.WithBrick(IiexBlocks.HopperTop.Brick.Fire)
            )
            .Legend('f', ExCodes.Filler)
            .Legend('a', VanillaCodes.Air)
            .Role('c', FurnaceCellRoles.Chargeable)
            .Layer(
              0,
              """
              # # # # #
              # # # # #
              # # C # #
              # # # # #
              # # # # #
              """
            )
            .Layer(
              1,
              """
              # # # # #
              # c c c #
              # c c c #
              # c c c #
              # i D f #
              """
            )
            .Layer(
              2,
              """
              # # # # #
              # - - - #
              # - a - #
              # - - - #
              # # f f #
              """
            )
            .Layer(
              3,
              """
              . . . . .
              . # # # .
              . # H # .
              . # # # .
              . . . . .
              """
            )
            .Layer(
              4,
              """
              . . . . .
              . . . . .
              . . L . .
              . . . . .
              . . . . .
              """
            )
        ),
    ];

  #endregion
}
