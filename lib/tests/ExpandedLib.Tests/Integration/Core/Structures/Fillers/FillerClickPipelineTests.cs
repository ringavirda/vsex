using System;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The start of a click reaches a pipeline host's pipeline, from a filler with the cell clicked and from
/// a megastructure's own cell; any other principal is asked as its interface says.</summary>
public class FillerClickPipelineTests {
  private static readonly BlockPos PrincipalPos = new(10, 5, 10);
  private static readonly BlockPos CellPos = new(11, 5, 10);

  private sealed class HostBlock : Block, IClickPipelineHost {
    public ClickPipeline Clicks { get; set; } = null!;
  }

  private class TargetBlock : Block, IFillerInteractionTarget {
    public BlockPos? FillerCell;

    public bool OnFillerInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) {
      FillerCell = clickedCell.Copy();
      return true;
    }

    public bool OnFillerInteractStep(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) => false;

    public void OnFillerInteractStop(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) { }

    public WorldInteraction[] GetFillerInteractionHelp(
      IWorldAccessor world,
      BlockSelection principalSel,
      IPlayer forPlayer,
      BlockPos clickedCell
    ) => [];
  }

  private sealed class TargetHostBlock : TargetBlock, IClickPipelineHost {
    public ClickPipeline Clicks { get; set; } = null!;
  }

  private sealed class MegaHostBlock
    : BlockFilledMegastructure,
      IClickPipelineHost {
    public ClickPipeline Clicks { get; set; } = null!;
  }

  private sealed class TakingBehavior(Block block) : BlockBehavior(block) {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ref EnumHandling handling
    ) {
      handling = EnumHandling.PreventDefault;
      return true;
    }
  }

  private sealed class Scene : IDisposable {
    public readonly TestWorld World = new();
    public readonly TestPlayer Player;
    public StructureClick? Seen;

    public Scene(Block principal) {
      TestBlocks.Configure(principal, "test:press", 7000);
      World.Place(PrincipalPos, principal);
      World.PlaceFiller(CellPos, null, PrincipalPos);
      Player = World.Player();
    }

    /// <summary>A pipeline of one rule, which spends the press as a held control does.</summary>
    public ClickPipeline Pipeline(bool takes = true) =>
      new ClickPipeline().Rule(
        "rule",
        c => {
          Seen = c;
          if (!takes)
            return ClickAnswer.Pass;
          ControlPress.Take(c.Player, c.PrincipalSelection.Position);
          return ClickAnswer.Taken;
        }
      );

    public bool ClickFiller() =>
      World.Filler.OnBlockInteractStart(
        World.World,
        Player.Player,
        At(CellPos)
      );

    public static BlockSelection At(BlockPos pos) =>
      new() { Position = pos.Copy(), Face = BlockFacing.UP };

    public void Dispose() => World.Dispose();
  }

  // Fails when the filler calls the host's own start and not its pipeline, or gives the pipeline no cell.
  [Fact]
  public void A_host_behind_a_filler_gets_the_clicked_cell() {
    var block = new HostBlock();
    using var scene = new Scene(block);
    block.Clicks = scene.Pipeline();

    Assert.True(scene.ClickFiller());

    Assert.Equal(CellPos, scene.Seen!.ClickedCell);
    Assert.Equal(PrincipalPos, scene.Seen.PrincipalSelection.Position);
  }

  // Fails when the filler interface is asked before the pipeline, or after a click the pipeline passes.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_host_that_is_also_a_filler_target_is_asked_through_its_pipeline(
    bool takes
  ) {
    var block = new TargetHostBlock();
    using var scene = new Scene(block);
    block.Clicks = scene.Pipeline(takes);

    Assert.Equal(takes, scene.ClickFiller());

    Assert.NotNull(scene.Seen);
    Assert.Null(block.FillerCell);
  }

  // Fails when the press a host takes through a filler is not told its cell: the server then reads the cancel on
  // that cell as a crossing and keeps the press.
  [Fact]
  public void A_taken_click_begins_the_press_on_the_clicked_cell() {
    var block = new HostBlock();
    using var scene = new Scene(block);
    block.Clicks = scene.Pipeline();
    scene.ClickFiller();

    scene.World.Filler.OnBlockInteractCancel(
      0.1f,
      scene.World.World,
      scene.Player.Player,
      Scene.At(CellPos),
      EnumItemUseCancelReason.MovedAway
    );

    Assert.False(ControlPress.Holds(scene.Player.Player, PrincipalPos));
  }

  // Fails when a target that is no host is no longer asked with the cell.
  [Fact]
  public void A_filler_target_that_is_no_host_is_still_asked() {
    var block = new TargetBlock();
    using var scene = new Scene(block);

    Assert.True(scene.ClickFiller());

    Assert.Equal(CellPos, block.FillerCell);
  }

  // Fails when the megastructure's own cell goes to the behaviors alone.
  [Fact]
  public void A_direct_click_on_a_megastructure_host_runs_its_pipeline() {
    var block = new MegaHostBlock();
    using var scene = new Scene(block);
    block.Clicks = scene.Pipeline();

    Assert.True(
      block.OnBlockInteractStart(
        scene.World.World,
        scene.Player.Player,
        Scene.At(PrincipalPos)
      )
    );

    Assert.Equal(PrincipalPos, scene.Seen!.ClickedCell);
  }

  // Fails when a megastructure that is no host no longer asks its behaviors.
  [Fact]
  public void A_megastructure_that_is_no_host_asks_its_behaviors() {
    var block = new BlockFilledMegastructure();
    using var scene = new Scene(block);
    block.CollectibleBehaviors = block.BlockBehaviors = [
      new TakingBehavior(block),
    ];

    Assert.True(
      block.OnBlockInteractStart(
        scene.World.World,
        scene.Player.Player,
        Scene.At(PrincipalPos)
      )
    );
  }
}
