using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every machine built in stages and drawn by the motion layer stands, after each stage a player pays, on the
/// client that clicked as on one that joins then.</summary>
[Collection(HarmonyCollection.Name)]
public class StagedPoseTests(ITestOutputHelper output) {
  private const float Dt = 1f / 60f;

  // Longer than any throw.
  private const int Settled = 120;

  private const float Near = 1e-3f;

  private static string Kind(Block block) =>
    string.Join('-', block.Code.Path.Split('-').Take(2));

  private static string[] Clips(BEBehaviorMotion motion) =>
    [
      .. (motion.Motion?.Clips ?? [])
        .Where(c => c.Weight > Near)
        .Select(c => $"{c.Clip}@{c.Frame:0.0}".ToLowerInvariant())
        .Order(),
    ];

  private static bool Same(Matrix4x4 a, Matrix4x4 b) {
    for (int row = 0; row < 4; row++)
      for (int column = 0; column < 4; column++)
        if (System.Math.Abs(a[row, column] - b[row, column]) > Near)
          return false;
    return true;
  }

  // Clicks the principal, and the construction itself where the block does not pass the click to it.
  private static void Click(
    IWorldAccessor world,
    TestPlayer payer,
    Block block,
    ExRightClickConstructable building,
    BlockPos at,
    int stage
  ) {
    BlockSelection aim = InteractionLaw.Selection(at);
    block.OnBlockInteractStart(world, payer.Player, aim);
    if (building.CurrentCompletedStage >= stage)
      return;
    EnumHandling handling = EnumHandling.PassThrough;
    building.TakingStage = true;
    building.OnBlockInteractStart(world, payer.Player, aim, ref handling);
    building.TakingStage = false;
  }

  // Fails when a payment sets on the clicking client a state its pose is not taken from (mutant: the long flask's
  // FitCope without PoseCope, its FromTreeAttributes posing only on a change of _copeOpen).
  [Fact]
  public void The_client_that_pays_a_stage_shows_what_a_new_client_shows() {
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare,
      BlockLawGuards.Defs.Value.OfType<ExItemDef>()
    );
    ChargeDoorClipTests.Watch(world);
    Block solid = BlockLaws.Solid(world);
    var sites = new BlockLaws.Sites();
    var twins =
      (IDictionary<BlockPos, BlockEntity>)
        ReflectionHelpers.GetField(world, "_clientTwins")!;
    var wrong = new List<string>();
    var judged = new List<string>();
    int parts = 0;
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
      BlockLaws.EntityCase? step = InteractionLaw.StandUp(
        world,
        block,
        sites.Next(),
        solid,
        null,
        []
      );
      if (
        step?.Entity == null
        && block.BlockEntityBehaviors.Any(b =>
          b.Name == "ExRightClickConstructable"
        )
      )
        wrong.Add($"{block.Code}: not stood");
      if (
        step?.Entity is not { } entity
        || entity.GetBehavior<ExRightClickConstructable>()
          is not { IsComplete: false } building
        || entity.GetBehavior<BEBehaviorMotion>() == null
      )
        continue;
      judged.Add(Kind(block));
      ClientTwin live = ClientTwin.Stand(world, entity)[0];
      live.Frames(Dt, 1);
      var client = live.Twin.GetBehavior<ExRightClickConstructable>()!;

      StructureBreaks.Pay(
        world,
        step.At,
        block,
        building,
        building.Construction.Stages.Length - 1,
        StructureBreaks.Payment.Survival,
        [],
        (stage, payer) => {
          if (payer.ActiveSlot.Empty)
            payer.Hold(
              payer.Hotbar.FirstOrDefault(s => !s.Empty)?.Itemstack.Clone()
            );
          ItemStack?[] held =
          [
            .. payer.Hotbar.Select(s => s.Itemstack?.Clone()),
          ];
          ItemStack? active = payer.ActiveSlot.Itemstack?.Clone();
          Click(world.ClientApi.World, payer, block, client, step.At, stage);
          if (client.CurrentCompletedStage != stage)
            wrong.Add($"{block.Code} stage {stage}: not paid on the client");
          for (int i = 0; i < held.Length; i++)
            payer.Hotbar[i].Itemstack = held[i];
          payer.ActiveSlot.Itemstack = active;
          Click(world.World, payer, block, building, step.At, stage);
          live.Sync();
          live.Frames(Dt, Settled);
          BEBehaviorMotion shown = live.DrawMotion();

          ClientTwin joined = ClientTwin.Stand(world, entity)[0];
          joined.Frames(Dt, Settled);
          var fresh = joined.Twin.GetBehavior<BEBehaviorMotion>()!;
          string[] clips = Clips(shown);
          string[] asJoined = Clips(fresh);
          if (!clips.SequenceEqual(asJoined))
            wrong.Add(
              $"{block.Code} stage {stage}: [{string.Join(", ", clips)}], "
                + $"joined [{string.Join(", ", asJoined)}]"
            );
          foreach ((_, string path, Matrix4x4 pose) in shown.Shown?.Parts ?? []) {
            parts++;
            Matrix4x4 inBlocks = fresh.PoseOf(path);
            inBlocks.Translation /= 16f;
            if (!Same(pose, inBlocks))
              wrong.Add($"{block.Code} stage {stage}: {path} stands elsewhere");
          }
          world.ReleaseClientTwin(joined.Twin);
          twins[live.Twin.Pos] = live.Twin;
        }
      );
      world.ReleaseClientTwin(live.Twin);
    }

    output.WriteLine($"{parts} parts of {string.Join(", ", judged)}");
    Assert.True(judged.Count >= 15, $"{judged.Count} machines judged");
    Assert.True(parts > 0, "no part drawn");
    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }
}
