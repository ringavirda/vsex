using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The heating (reheat) furnace's core: the same reverberatory arrangement as the
/// puddling furnace, one row deeper and without a tap.</summary>
[BlockRegister]
public partial class BlockHeatingFurnaceCore
  : BlockFurnaceCoreBase,
    IExBlockDefProvider {
  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      Core(
          domain,
          FurnaceCode,
          "heatingcore",
          "furnace/heatingcore",
          "tier1",
          "tier2",
          "tier3"
        )
        .Class<BlockHeatingFurnaceCore>()
        .EntityClass<BlockEntityHeatingFurnace>()
        .Texture("all", "game:block/clay/refractory/{tier}/front1")
        .Texture(
          "north",
          "game:block/clay/refractory/{tier}/front1",
          "iiex:block/furnace/n"
        )
        .Texture(
          "south",
          "game:block/clay/refractory/{tier}/front1",
          "iiex:block/furnace/hf"
        )
        .MultiblockLayout(s =>
          s.Origin(-6, -2)
            .Core('C')
            .Legend('#', VanillaCodes.Refractory)
            .Legend('F', IiexBlocks.FurnaceFirebox.Any)
            .Legend('-', VanillaCodes.FireSlab(BlockFacing.UP))
            .Legend('i', VanillaCodes.FireSlab(BlockFacing.SOUTH))
            .Legend('K', VanillaCodes.Sealing(BlockFacing.SOUTH))
            .Legend('C', IiexBlocks.FurnaceHeatingcore.Any)
            .Legend(
              'D',
              IiexBlocks.FurnaceChargedoor.WithSide(BlockFacing.NORTH)
            )
            .Legend(
              'H',
              IiexBlocks.FurnaceHeatinghearth.WithSide(BlockFacing.NORTH)
            )
            .Legend('f', ExCodes.Filler)
            .Legend('a', VanillaCodes.Air)
            .Legend('A', VanillaCodes.Air)
            .Role('F', FurnaceCellRoles.Firebox)
            .Role('A', FurnaceCellRoles.Flue)
            .Role('C', CellRoles.NoSnow)
            .Layer(
              0,
              """
              # # # - - - # .
              a a # f f f # #
              a a # f H f C #
              # # # - - - # .
              """
            )
            .Layer(
              1,
              """
              # # # # # # # .
              # F # f f f a #
              # F # f f f a #
              # K # i D i # .
              """
            )
            .Layer(
              2,
              """
              # # # # # # # .
              # a a - # # # #
              # a a - # # a #
              # # # # f # # .
              """
            )
            .Layer(
              3,
              """
              . . . . . . . .
              . # # # # # # .
              . # # # # # A #
              . . . . f f # .
              """
            )
            .Layer(
              4,
              """
              . . . . . . . .
              . . . . . . # .
              . . . . . # A #
              . . . . . . # .
              """
            )
        ),
    ];

  #endregion
}
