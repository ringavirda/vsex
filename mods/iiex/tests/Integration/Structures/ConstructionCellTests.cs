using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A megablock takes its construction stages on every cell of its footprint a player can aim at, through the
/// cell's own block.</summary>
[Collection(HarmonyCollection.Name)]
public class ConstructionCellTests {
  private const float Hold = 12f;
  private const float Step = 0.1f;

  /// <summary>The stages a held click pays on no cell in this rig, the principal's own included, so no cell of them is
  /// judged.</summary>
  private static readonly string[] Untaken =
  [
    "casting-longflask 7",
    "crafting-designtable 2",
    "crafting-ledger 2",
    "crafting-officetable 2",
    "crafting-workbench 2",
  ];

  private static string Kind(Block block) =>
    string.Join('-', block.Code.Path.Split('-').Take(2));

  private static bool Aimed(TestWorld world, BlockPos cell) =>
    world.GetBlock(cell).GetSelectionBoxes(world.Accessor, cell)
      is { Length: > 0 };

  /// <summary>Clicks <paramref name="cell"/> and holds until the stage is paid or the block lets go.</summary>
  private static bool Paid(
    TestWorld world,
    TestPlayer payer,
    BlockPos cell,
    ExRightClickConstructable building,
    int stage
  ) {
    Block at = world.GetBlock(cell);
    BlockSelection aim = InteractionLaw.Selection(cell);
    bool Built() => building.Construction.CurrentCompletedStage >= stage;
    float held = 0f;
    bool holds = at.OnBlockInteractStart(world.World, payer.Player, aim);
    while (holds && held < Hold && !Built())
      holds = at.OnBlockInteractStep(
        held += Step,
        world.World,
        payer.Player,
        aim
      );
    at.OnBlockInteractStop(held, world.World, payer.Player, aim);
    return Built();
  }

  // Fails when a machine's filler entry stops passing an unbuilt click on to the construction (mutants: the base call
  // dropped from the press's and the lathe's OnFillerInteractStart).
  [Fact]
  public void A_stage_the_principal_takes_is_taken_on_every_cell() {
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare,
      BlockLawGuards.Defs.Value.OfType<ExItemDef>()
    );
    Block solid = BlockLaws.Solid(world);
    var sites = new BlockLaws.Sites();
    var refused = new List<string>();
    var untaken = new HashSet<string>();
    int machines = 0;
    Block[] kinds =
    [
      .. world
        .World.Blocks.Where(b =>
          b?.Code?.Domain == "iiex" && !InteractionLaw.Unplaceable(b)
        )
        .GroupBy(Kind)
        .Select(g => g.First()),
    ];
    foreach (Block block in kinds) {
      var byPrincipal = new HashSet<int>();
      int cells = 1;
      // The first run pays on the principal, each after it on the fillers, shifted by one, so every cell meets every
      // stage.
      for (int run = -1; run < cells; run++) {
        BlockLaws.EntityCase? step = InteractionLaw.StandUp(
          world,
          block,
          sites.Next(),
          solid,
          null,
          []
        );
        if (
          step?.Entity?.GetBehavior<ExRightClickConstructable>()
            is not { IsComplete: false } building
          || BlockLaws.FillersOf(world, step.At) is not { Length: > 0 } fillers
        )
          break;
        if (run < 0)
          machines++;
        cells = fillers.Length;
        StructureBreaks.Pay(
          world,
          step.At,
          block,
          building,
          building.Construction.Stages.Length - 1,
          StructureBreaks.Payment.Survival,
          [],
          (stage, payer) => {
            BlockPos cell = run < 0 ? step.At : fillers[(run + stage) % cells];
            if (Aimed(world, cell) && Paid(world, payer, cell, building, stage)) {
              if (run < 0)
                byPrincipal.Add(stage);
              return;
            }
            if (run >= 0 && Aimed(world, cell))
              if (byPrincipal.Contains(stage))
                refused.Add(
                  $"{block.Code} stage {stage} at {BlockLaws.CellName(
                    new Vec3i(
                      cell.X - step.At.X,
                      cell.Y - step.At.Y,
                      cell.Z - step.At.Z
                    )
                  )}"
                );
              else
                untaken.Add($"{Kind(block)} {stage}");
            EnumHandling handling = EnumHandling.PassThrough;
            // A finished click host takes an optional stage only while this is set.
            building.TakingStage = true;
            building.OnBlockInteractStart(
              world.World,
              payer.Player,
              InteractionLaw.Selection(step.At),
              ref handling
            );
            building.TakingStage = false;
          }
        );
      }
    }

    Assert.True(machines >= 28, $"{machines} machines took a stage");
    Assert.Empty(refused);
    Assert.Equal(Untaken, untaken.Order());
  }
}
