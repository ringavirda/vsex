using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shaper;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A block a tool stage takes, held against any cell of a staged machine, reaches the machine's
/// construction.</summary>
public class StageHeldCellTests {
  [Theory]
  [InlineData(typeof(BlockShaper))]
  [InlineData(typeof(BlockFastenerBench))]
  [InlineData(typeof(BlockShear))]
  [InlineData(typeof(BlockLathe))]
  [InlineData(typeof(BlockRollingMill))]
  [InlineData(typeof(BlockTwinTubMPBlower))]
  [InlineData(typeof(BlockBreastWheel))]
  [InlineData(typeof(BlockFlywheel))]
  [InlineData(typeof(BlockTakeoff))]
  public void Every_cell_hands_a_tool_stages_block_to_the_construction(
    Type machine
  ) {
    ExBlockDef[] defs =
      machine == typeof(BlockShaper)
        ?
        [
          IiexFileDefs.Block("forming/shaper"),
          IiexFileDefs.Block("forming/shapermirror"),
        ]
        :
        [
          .. (IEnumerable<ExBlockDef>)
            machine.GetMethod("Definitions")!.Invoke(null, ["iiex"])!,
        ];
    var missed = new List<string>();
    int clicks = 0;
    foreach (ExBlockDef def in defs) {
      JObject json = def.ToJson();
      var stages = (JArray?)
        json["entityBehaviors"]
          ?.FirstOrDefault(b =>
            (string?)b["name"] == "ExRightClickConstructable"
          )
          ?["properties"]?["stages"];
      if (stages == null)
        continue;
      for (int i = 1; i < stages.Count; i++) {
        JToken? block = stages[i]
          ["requireStacks"]
          ?.FirstOrDefault(s => (string?)s["type"] == "block");
        if (stages[i]["tool"] != null && block != null)
          clicks += ClickEveryCell(def, defs, stages, i, block, missed);
      }
    }

    Assert.True(clicks > 0, "no tool stage takes a block");
    Assert.True(missed.Count == 0, string.Join("\n", missed));
  }

  private static int ClickEveryCell(
    ExBlockDef def,
    ExBlockDef[] hands,
    JArray stages,
    int stage,
    JToken need,
    List<string> missed
  ) {
    string code = DefinitionCodes.Expand(def).First().Code.ToString();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      def,
      code,
      stage - 1,
      register: w => {
        foreach (ExBlockDef other in hands.Where(d => d != def))
          foreach (var variant in DefinitionCodes.Expand(other))
            w.DefineBlock(other, variant);
        TwinTubPayment.Register(w, stages);
      },
      // A placement nobody asks a stand of puts down the drawn hand.
      aim: (w, p, at, placed) => {
        p.Hold(placed);
        MegablockStands.Ask(
          w.World,
          p.Player,
          new MegablockStandAsk {
            X = at.X,
            Y = at.Y,
            Z = at.Z,
            Held = code,
            Stand = code,
          }
        );
      }
    );
    using TestWorld _ = world;
    Assert.Equal(code, world.World.BlockAccessor.GetBlock(pos).Code.ToString());
    var held = world.World.GetBlock(
      new AssetLocation(TwinTubPayment.Concrete(need))
    );
    player.Hold(new ItemStack(held, 4));
    var construction = world
      .GetBlockEntity(pos)!
      .GetBehavior<ExRightClickConstructable>()!;
    int asked = 0;
    construction.OnAttemptConstruct = (_, _) => {
      asked++;
      return false;
    };

    int cells = 0;
    for (int x = -8; x <= 8; x++)
      for (int y = -8; y <= 8; y++)
        for (int z = -8; z <= 8; z++) {
          BlockPos cell = pos.AddCopy(x, y, z);
          Block at = world.World.BlockAccessor.GetBlock(cell);
          bool own =
            cell.Equals(pos)
            || world.World.BlockAccessor.GetBlockEntity(cell)
              is BlockEntityStructureFiller filler
              && pos.Equals(filler.Principal);
          if (!own)
            continue;
          cells++;
          if (!BlockStructureFiller.TakesHeld(world.World, player.Player, cell))
            missed.Add($"{code} stage {stage}: hand assembly {x},{y},{z}");
          int before = asked;
          at.OnBlockInteractStart(
            world.World,
            player.Player,
            new BlockSelection {
              Position = cell,
              Face = BlockFacing.UP,
              HitPosition = new Vec3d(0.5, 0.5, 0.5),
            }
          );
          if (asked == before)
            missed.Add($"{code} stage {stage}: cell {x},{y},{z}");
        }
    return cells;
  }
}
