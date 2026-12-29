using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The crucible furnace's core (Huntsman, 1740): a deep hole with four sealed pots in a
/// coke fire, drawn by natural draught up a chimney.</summary>
[BlockRegister]
public partial class BlockCrucibleFurnaceCore
  : BlockFurnaceCoreBase,
    IExBlockDefProvider {
  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      Core(
          domain,
          FurnaceCode,
          "cruciblecore",
          "furnace/cruciblecore",
          "tier1",
          "tier2",
          "tier3"
        )
        .Class<BlockCrucibleFurnaceCore>()
        .EntityClass<BlockEntityCrucibleFurnace>()
        .Texture("all", "game:block/clay/refractory/{tier}/front1")
        .Texture(
          "north",
          "game:block/clay/refractory/{tier}/front1",
          "iiex:block/furnace/n"
        )
        .Texture(
          "south",
          "game:block/clay/refractory/{tier}/front1",
          "iiex:block/furnace/cs"
        )
        .MultiblockLayout(s =>
          s.Origin(-1, -3)
            .Core('C')
            .Legend('#', VanillaCodes.Refractory)
            .Legend('b', VanillaCodes.AnyBricks)
            .Legend('K', VanillaCodes.Sealing(BlockFacing.SOUTH))
            .Legend('C', IiexBlocks.FurnaceCruciblecore.Any)
            .Legend('H', IiexBlocks.FurnaceCruciblehearth.Any)
            .Legend(
              'L',
              IiexBlocks.FurnaceChargelid.WithSide(BlockFacing.NORTH)
            )
            .Legend('a', VanillaCodes.Air)
            .Legend('A', VanillaCodes.Air)
            .Role('H', FurnaceCellRoles.Firebox)
            .Role('A', FurnaceCellRoles.Flue)
            .Role('K', FurnaceCellRoles.Damper)
            .Role('C', CellRoles.NoSnow)
            .Layer(
              0,
              """
              b b b
              b b b
              b b b
              b C b
              b b b
              """
            )
            .Layer(
              1,
              """
              b a b 
              b a b 
              b K b 
              b a b 
              b b b 
              """
            )
            .Layer(
              2,
              """
              b a b 
              b a b 
              # # # 
              b a b 
              b b b 
              """
            )
            .Layer(
              3,
              """
              # # # 
              # H # 
              # a # 
              # a # 
              # # #
              """
            )
            .Layer(
              4,
              """
              . . . 
              . L .
              # # # 
              # a # 
              # # #
              """
            )
            .Layer(
              5,
              """
              . . . 
              . . .
              . b . 
              b A b 
              . b .
              """
            )
        ),
    ];

  #endregion
}
