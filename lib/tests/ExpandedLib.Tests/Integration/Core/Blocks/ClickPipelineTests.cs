using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A click on a pipeline host asks projection, before rules, construction, controls, rules and, on the
/// principal's own cell, the block's behaviors in that order, and ends at the first that does not pass.</summary>
public class ClickPipelineTests {
  private static readonly BlockPos PrincipalPos = new(10, 5, 10);
  private static readonly BlockPos CellPos = new(11, 5, 10);

  #region Order

  // Fails when a phase is asked out of its place, or when the finished construction takes the direct click.
  [Fact]
  public void A_direct_click_nothing_takes_asks_every_phase_and_passes() {
    using var scene = new Scene();

    Assert.False(scene.Click(null));

    Assert.Equal(
      ["early", "late", "body", "first", "second", "behaviors"],
      scene.Asked
    );
  }

  // Fails when the behaviors are asked for a footprint cell.
  [Fact]
  public void A_footprint_click_leaves_the_behaviors_out() {
    using var scene = new Scene();

    Assert.False(scene.Click(CellPos));

    Assert.Equal(["early", "late", "body", "first", "second"], scene.Asked);
  }

  // Fails when only a null cell reads as direct.
  [Fact]
  public void The_principals_own_cell_is_a_direct_click() {
    using var scene = new Scene();

    scene.Click(PrincipalPos.Copy());

    Assert.Contains("behaviors", scene.Asked);
  }

  // Fails when a finished machine, or one with only an optional stage left, answers a click made with the plumb and
  // square or a padlock (mutant: the pipeline does not ask HoldsProtection).
  [Theory]
  [InlineData(true, false, false)]
  [InlineData(true, true, true)]
  [InlineData(false, false, true)]
  [InlineData(false, true, false)]
  public void A_finished_machine_leaves_protection_to_the_item(
    bool plumb,
    bool direct,
    bool optionalLeft
  ) {
    using var scene = new Scene(optionalLeft ? 1 : null, 3, optionalLeft) {
      Taker = "early",
    };
    scene.Player.Hold(
      new ItemStack(plumb ? new ItemPlumbAndSquare() : new ItemPadlock())
    );

    Assert.False(scene.Click(direct ? null : CellPos));

    Assert.Empty(scene.Asked);
  }

  // Fails when an unfinished machine passes the click on (mutant: the pipeline does not ask IsFinished).
  [Fact]
  public void An_unfinished_machine_takes_the_click_of_a_plumb_and_square() {
    using var scene = new Scene(built: 0);
    scene.Player.Hold(
      new ItemStack(
        new ItemPlumbAndSquare { Code = new("game:plumbandsquare") }
      )
    );

    Assert.True(scene.Click(CellPos));

    Assert.Equal(1, scene.Construction.Construction.CurrentCompletedStage);
  }

  // Fails when a phase's Taken is dropped, or a later phase is still asked.
  [Theory]
  [InlineData("early", 1)]
  [InlineData("late", 2)]
  [InlineData("body", 3)]
  [InlineData("first", 4)]
  [InlineData("second", 5)]
  [InlineData("behaviors", 6)]
  public void The_first_phase_that_takes_the_click_ends_it(
    string taker,
    int asked
  ) {
    using var scene = new Scene();
    scene.Taker = taker;

    Assert.True(scene.Click(null));

    Assert.Equal(asked, scene.Asked.Count);
    Assert.Equal(taker, scene.Asked[^1]);
  }

  // Fails when a rule is asked before the controls.
  [Fact]
  public void The_controls_come_before_the_rules() {
    using var scene = new Scene();
    scene.Taker = "body";

    scene.Click(CellPos);

    Assert.DoesNotContain("first", scene.Asked);
  }

  // Fails when BeforeNames or RuleNames answers the other list or another order.
  [Fact]
  public void The_names_stand_in_registration_order() {
    using var scene = new Scene();

    Assert.Equal(["early", "late"], scene.Block.Clicks.BeforeNames);
    Assert.Equal(["first", "second"], scene.Block.Clicks.RuleNames);
  }

  #endregion

  #region Projection and construction

  // Fails when a before rule or the construction is asked first: the click then pays a stage.
  [Fact]
  public void The_projection_comes_first() {
    using var scene = new Scene(built: 0);
    scene.Player.Entity.Controls.ShiftKey = true;
    scene.Player.CtrlHeld = true;

    Assert.True(scene.Click(null));

    Assert.Empty(scene.Asked);
    Assert.Equal(0, scene.Construction.CurrentCompletedStage);
    Assert.True(ControlPress.Holds(scene.Player.Player, PrincipalPos));
  }

  // Fails when both keys end the click with no outline to toggle.
  [Fact]
  public void The_gesture_on_a_finished_machine_goes_on() {
    using var scene = new Scene();
    scene.Player.Entity.Controls.ShiftKey = true;
    scene.Player.CtrlHeld = true;
    scene.Taker = "body";

    Assert.True(scene.Click(null));

    Assert.Equal(["early", "late", "body"], scene.Asked);
  }

  // Fails when the controls or the rules are asked before the construction, or a footprint click is not paid.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_unfinished_machine_pays_its_stage(bool direct) {
    using var scene = new Scene(built: 0);
    scene.Taker = "body";

    Assert.True(scene.Click(direct ? null : CellPos));

    Assert.Equal(["early", "late", "behaviors"], scene.Asked);
    Assert.Equal(1, scene.Construction.CurrentCompletedStage);
  }

  // Fails when a paid stage spends the press (mutants: ControlPress.Take before the construction's or the refit's
  // payment): the button kept down then pays no other.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_button_kept_down_pays_stage_after_stage(bool refit) {
    using var scene = new Scene(refit ? null : 0, refit: refit);
    if (refit) {
      scene.Construction.MarkRefit("test:hood");
      scene.Player.Hotbar[0].Itemstack = scene.Of("test:stick");
      scene.Player.Hotbar[0].Itemstack!.Collectible.Durability = 10;
      scene.Player.Hotbar[1].Itemstack = scene.Of("test:plate");
      scene.Player.Hotbar[1].Itemstack!.StackSize = 2;
    }

    int starts = scene.Player.HoldButton(
      new BlockSelection { Position = CellPos.Copy(), Face = BlockFacing.UP },
      TestPlayer.RestartSeconds
    );

    Assert.Equal(2, starts);
    Assert.Equal(
      2,
      refit
        ? scene.Construction.RefitStagesBuilt("test:hood")
        : scene.Construction.CurrentCompletedStage
    );
  }

  // Fails when the last phase asks the behaviors again: one click then pays two stages.
  [Fact]
  public void A_click_asks_the_behaviors_once() {
    using var scene = new Scene(built: 0, stages: 4);
    scene.Vetoes = true;

    Assert.False(scene.Click(null));

    Assert.Equal(
      ["early", "late", "behaviors", "body", "first", "second"],
      scene.Asked
    );
    Assert.Equal(1, scene.Construction.CurrentCompletedStage);
  }

  // Fails when the walk does not ask the land claim, as the block's own start does.
  [Fact]
  public void A_claim_keeps_the_construction_unpaid() {
    using var scene = new Scene(built: 0);
    scene
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(false);

    Assert.False(scene.Click(null));

    Assert.DoesNotContain("behaviors", scene.Asked);
    Assert.Equal(0, scene.Construction.CurrentCompletedStage);
  }

  // Fails when the behaviors after one that prevents them are still asked.
  [Fact]
  public void A_behavior_that_prevents_the_rest_ends_the_walk() {
    using var scene = new Scene(built: 0);
    scene.Prevents = true;

    Assert.True(scene.Click(null));

    Assert.Equal(0, scene.Construction.CurrentCompletedStage);
  }

  // Fails when an unpaid optional stage counts as building: the machine then never works.
  [Fact]
  public void An_optional_stage_left_does_not_hold_the_machine() {
    using var scene = new Scene(built: 1, optionalLast: true);

    Assert.False(scene.Click(null));

    Assert.Equal(
      ["early", "late", "body", "first", "second", "behaviors"],
      scene.Asked
    );
    Assert.Equal(1, scene.Construction.CurrentCompletedStage);
  }

  // Fails when Construct does not open the optional stage, or leaves it open for the next click.
  [Fact]
  public void A_verb_fits_the_optional_stage_through_Construct() {
    using var scene = new Scene(built: 1, optionalLast: true);
    scene.Constructs = true;

    Assert.True(scene.Click(CellPos));
    int fitted = scene.Construction.CurrentCompletedStage;
    scene.Constructs = false;

    Assert.Equal(2, fitted);
    Assert.False(scene.Click(null));
  }

  // Fails when Construct takes a click with no stage left to pay.
  [Fact]
  public void Construct_passes_once_the_optional_stage_is_paid() {
    using var scene = new Scene(built: 1, optionalLast: true);
    scene.Constructs = true;
    Assert.True(scene.Click(CellPos));

    Assert.False(scene.Click(CellPos));
    Assert.False(scene.Click(null));
  }

  // Fails when Construct needs a construction: a host without one then throws.
  [Fact]
  public void Construct_on_a_block_without_stages_asks_its_behaviors() {
    using var scene = new Scene();
    scene.Entity.Behaviors.Clear();
    scene.Constructs = true;

    Assert.False(scene.Click(CellPos));
    Assert.Contains("behaviors", scene.Asked);
  }

  // Fails when a stage after the named one still holds the click, or Construct no longer pays it.
  [Fact]
  public void The_stages_after_WorksFrom_are_paid_through_Construct_alone() {
    using var scene = new Scene(built: 1);
    scene.Block.Clicks.WorksFrom("s1");

    Assert.False(scene.Click(null));
    Assert.Equal(1, scene.Construction.CurrentCompletedStage);

    scene.Constructs = true;
    Assert.True(scene.Click(CellPos));
    Assert.Equal(2, scene.Construction.CurrentCompletedStage);
  }

  // Fails when the pipeline never asks the marked refit, or gives it every click of the machine.
  [Fact]
  public void A_marked_refit_takes_the_click_with_its_tool_and_no_other() {
    using var scene = new Scene(refit: true);
    Assert.Null(scene.Construction.MarkRefit("test:hood").Code);

    Assert.False(scene.Click(CellPos));
    Assert.Equal(0, scene.Construction.RefitStagesBuilt("test:hood"));

    scene.Player.Hotbar[0].Itemstack = scene.Stick;
    scene.Player.Hotbar[1].Itemstack = scene.Plate;
    scene.Taker = "body";
    scene.Asked.Clear();
    Assert.True(scene.Click(CellPos));
    Assert.Equal(1, scene.Construction.RefitStagesBuilt("test:hood"));
    Assert.DoesNotContain("body", scene.Asked);

    // Begun and short of the plate: the click is the refit's still.
    scene.Player.Hotbar[0].Itemstack = new ItemStack(
      scene.World.GetItem(new AssetLocation("test:stick"))
    );
    Assert.True(scene.Click(CellPos));
    Assert.Equal(1, scene.Construction.RefitStagesBuilt("test:hood"));
    Assert.DoesNotContain("body", scene.Asked);
  }

  // Fails when a click with the diagram reaches the machine, leaves the press open, or the second one marks again.
  [Fact]
  public void The_diagram_marks_and_unmarks_and_spends_the_press() {
    using var scene = new Scene(refit: true);
    scene.Player.Hotbar[0].Itemstack = scene.Of("test:diagram");
    scene.Taker = "early";

    Assert.True(scene.Click(CellPos));
    Assert.Equal("test:hood", scene.Construction.OpenRefit?.Name);
    Assert.True(ControlPress.Holds(scene.Player.Player, PrincipalPos));
    ControlPress.End(scene.Player.Player);

    Assert.True(scene.Click(PrincipalPos));
    Assert.Null(scene.Construction.OpenRefit);
    Assert.Empty(scene.Asked);
    Assert.Equal(1, scene.Player.Hotbar[0].Itemstack!.StackSize);
    Assert.Equal(0, scene.Lines);
  }

  // Fails when a begun refit's diagram is refused or unmarks it, or a finished one says nothing.
  [Fact]
  public void The_diagram_of_a_begun_refit_leaves_the_click_to_the_machine() {
    using var scene = new Scene(refit: true);
    scene.Construction.MarkRefit("test:hood");
    for (int stage = 1; stage <= 2; stage++) {
      scene.Player.Hotbar[0].Itemstack = scene.Of("test:stick");
      scene.Player.Hotbar[1].Itemstack = scene.Of("test:plate");
      Assert.True(scene.Click(CellPos));
      Assert.Equal(stage, scene.Construction.RefitStagesBuilt("test:hood"));
      scene.Player.Hotbar[0].Itemstack = scene.Of("test:diagram");
      Assert.Equal(stage == 2, scene.Click(CellPos));
      Assert.Equal(stage - 1, scene.Lines);
    }
  }

  // Fails when an unfinished machine takes the diagram as a building click.
  [Fact]
  public void The_diagram_at_an_unfinished_machine_is_refused() {
    using var scene = new Scene(built: 0, refit: true);
    scene.Player.Hotbar[0].Itemstack = scene.Of("test:diagram");
    Assert.True(scene.Click(CellPos));
    Assert.Equal(0, scene.Construction.CurrentCompletedStage);
    Assert.Equal(1, scene.Lines);
    Assert.Null(scene.Construction.OpenRefit);
  }

  // Fails when creative Ctrl with the diagram still in hand takes the mark off instead of paying.
  [Fact]
  public void Creative_ctrl_pays_a_marked_refit_with_the_diagram_in_hand() {
    using var scene = new Scene(refit: true);
    scene.Player.Hotbar[0].Itemstack = scene.Of("test:diagram");
    Assert.True(scene.Click(CellPos));
    scene.Player.GameMode = EnumGameMode.Creative;
    scene.Player.Entity.Controls.CtrlKey = true;
    Assert.True(scene.Click(CellPos));
    Assert.Equal(1, scene.Construction.RefitStagesBuilt("test:hood"));
  }

  // Fails when another machine's diagram is refused before the machine's own click, or passes unanswered, or a
  // diagram of no refit is answered.
  [Theory]
  [InlineData(null)]
  [InlineData(0)]
  public void The_diagram_of_another_machine_names_that_machine(int? built) {
    using var scene = new Scene(built: built, refit: true);
    Block other = TestBlocks.Configure(new Block(), "test:other-n", 7101);
    other.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType
      {
        Name = nameof(ExRightClickConstructable),
        properties = new JsonObject(
          JToken.Parse("""{"refits":[{ "diagram": "test:foreign" }]}""")
        ),
      },
    ];
    scene.TestWorld.Register(other);
    scene.TestWorld.RegisterItem("test:foreign");
    scene.TestWorld.RegisterItem("test:plain");
    scene.Player.Hotbar[0].Itemstack = scene.Of("test:foreign");

    Assert.True(scene.Click(CellPos));
    Assert.Equal(built == null, scene.Asked.Contains("second"));
    object?[] sent = scene
      .Player.ServerPlayer!.ReceivedCalls()
      .Single(c =>
        c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
      )
      .GetArguments();
    Assert.Equal("exlib-refit-wrong", sent[0]);
    Assert.Contains(
      "test:block-other-n",
      Assert.Single((object[])sent[2]!).ToString()
    );

    if (built != null)
      return;
    scene.Taker = "second";
    Assert.True(scene.Click(CellPos));
    Assert.Equal(1, scene.Lines);
    scene.Taker = null;
    scene.Player.Hotbar[0].Itemstack = scene.Of("test:plain");
    Assert.False(scene.Click(CellPos));
  }

  // Fails when the help is shown without the diagram, or says the same before and after the mark.
  [Fact]
  public void The_help_names_the_click_with_the_diagram() {
    using var scene = new Scene(refit: true);
    string? First() {
      var handling = EnumHandling.PassThrough;
      return scene
        .Construction.GetPlacedBlockInteractionHelp(
          scene.World,
          new BlockSelection { Position = PrincipalPos },
          scene.Player.Player,
          ref handling
        )
        ?.FirstOrDefault()
        ?.ActionLangCode;
    }
    Assert.Null(First());
    scene.Player.Hotbar[0].Itemstack = scene.Of("test:diagram");
    Assert.Equal("exlib:blockhelp-refit-mark", First());
    scene.Construction.MarkRefit("test:hood");
    Assert.Equal("exlib:blockhelp-refit-unmark", First());
    scene.Player.Hotbar[0].Itemstack = null;
    Assert.Equal("exlib:rcc-hold-tool", First());
  }

  // Fails when a held or unpayable refit takes the click before a control or a rule, or leaves it to the held
  // item when none takes it.
  [Theory]
  [InlineData(true, "body")]
  [InlineData(true, "second")]
  [InlineData(true, null)]
  [InlineData(false, "body")]
  [InlineData(false, "second")]
  [InlineData(false, null)]
  public void A_refit_held_or_not_to_be_paid_is_asked_last(
    bool held,
    string? taker
  ) {
    using var scene = new Scene(refit: true);
    scene.Construction.MarkRefit("test:hood");
    scene.Player.Hotbar[0].Itemstack = scene.Stick;
    if (held) {
      scene.Entity.Held = "Stop the engine first";
      scene.Player.Hotbar[1].Itemstack = scene.Plate;
    }
    scene.Taker = taker;

    foreach (BlockPos cell in new[] { CellPos, PrincipalPos }) {
      scene.Asked.Clear();
      Assert.True(scene.Click(cell));
      Assert.Contains(taker ?? "second", scene.Asked);
      Assert.Equal(0, scene.Construction.RefitStagesBuilt("test:hood"));
    }
  }

  // Fails when a finished construction passes the click on every block, not on a host alone.
  [Fact]
  public void A_finished_construction_still_takes_the_click_on_any_other_block() {
    using var scene = new Scene();
    var entity = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "test:plain", 7101),
    };
    var construction = new ExRightClickConstructable(entity);
    EnumHandling handling = EnumHandling.PassThrough;

    Assert.True(construction.IsFinished);
    Assert.True(
      construction.OnBlockInteractStart(
        scene.World,
        scene.Player.Player,
        new BlockSelection { Position = CellPos.Copy() },
        ref handling
      )
    );
    Assert.Equal(EnumHandling.PreventDefault, handling);
  }

  #endregion

  #region Refusals

  // Fails when Refused answers false, a later phase is asked, or the line loses its arguments.
  [Fact]
  public void A_refusal_swallows_the_click_and_sends_its_line() {
    using var scene = new Scene();
    scene.Refuser = "first";

    Assert.True(scene.Click(CellPos));

    Assert.Equal("first", scene.Asked[^1]);
    scene
      .Player.ServerPlayer!.Received(1)
      .SendIngameError(
        "test-refused",
        null,
        Arg.Is<object[]>(a =>
          a.Length == 2 && a[0].Equals("ore") && a[1].Equals(3)
        )
      );
  }

  // Fails when the line is sent without asking the side.
  [Fact]
  public void The_client_swallows_a_refusal_and_sends_nothing() {
    using var scene = new Scene();
    scene.Refuser = "early";
    IWorldAccessor client = Substitute.For<IWorldAccessor>();
    client.Side.Returns(EnumAppSide.Client);
    client.BlockAccessor.Returns(scene.TestWorld.Accessor);

    Assert.True(scene.Click(CellPos, client));

    Assert.Equal(0, scene.Lines);
  }

  // Fails when Taken sends a line.
  [Fact]
  public void A_taken_click_sends_nothing() {
    using var scene = new Scene();
    scene.Taker = "first";

    scene.Click(CellPos);

    Assert.Equal(0, scene.Lines);
  }

  // Fails when the default answer takes the click, or Args is null where none were given.
  [Fact]
  public void An_answer_says_what_it_is() {
    ClickAnswer refused = ClickAnswer.Refused("code", 4);

    Assert.False(default(ClickAnswer).Handled);
    Assert.False(ClickAnswer.Pass.Handled);
    Assert.True(ClickAnswer.Taken.Handled);
    Assert.Null(ClickAnswer.Taken.Code);
    Assert.Empty(ClickAnswer.Taken.Args);
    Assert.True(refused.Handled);
    Assert.Equal("code", refused.Code);
    Assert.Equal([4], refused.Args);
  }

  #endregion

  #region Held blocks and the click

  // Fails when shift with a block still operates, or when shift or a block alone skips the controls.
  [Theory]
  [InlineData(true, true, false)]
  [InlineData(true, false, true)]
  [InlineData(false, true, true)]
  public void Shift_with_a_block_in_hand_skips_the_controls(
    bool shift,
    bool block,
    bool operates
  ) {
    using var scene = new Scene();
    scene.Player.Entity.Controls.ShiftKey = shift;
    scene.Player.Hold(block ? scene.Brick : scene.Stick);

    scene.Click(CellPos);

    Assert.Equal(operates, scene.Asked.Contains("body"));
    Assert.Contains("first", scene.Asked);
  }

  // Fails when TakesBlocks is not read.
  [Fact]
  public void TakesBlocks_operates_with_shift_and_a_block() {
    using var scene = new Scene();
    scene.Block.Clicks.TakesBlocks();
    scene.Player.Entity.Controls.ShiftKey = true;
    scene.Player.Hold(scene.Brick);

    scene.Click(CellPos);

    Assert.Contains("body", scene.Asked);
  }

  // Fails when a rule's click carries a null cell, a swapped key, a control id or no held stack.
  [Fact]
  public void A_rule_reads_the_whole_click() {
    using var scene = new Scene();
    scene.Player.CtrlHeld = true;
    scene.Player.Hold(scene.Stick);

    scene.Click(null);
    StructureClick direct = scene.Seen!;
    scene.Click(CellPos);
    StructureClick cell = scene.Seen!;

    Assert.Equal(PrincipalPos, direct.ClickedCell);
    Assert.Equal(CellPos, cell.ClickedCell);
    Assert.Equal(PrincipalPos, cell.PrincipalSelection.Position);
    Assert.Null(cell.Id);
    Assert.Same(scene.Stick, cell.Held);
    Assert.True(cell.Ctrl);
    Assert.False(cell.Shift);
    Assert.Same(scene.World, cell.World);
    Assert.Same(scene.Player.Player, cell.Player);
  }

  // Fails when a click left to placement is asked of a rule or of the unfinished construction, or when a click
  // the predicate answers false is left too.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_click_left_to_placement_asks_nothing(bool leaves) {
    using var scene = new Scene(built: 0);
    scene.Block.Clicks.LeavesToPlacement(c =>
      leaves && !c.ClickedCell.Equals(PrincipalPos)
    );

    Assert.Equal(!leaves, scene.Click(CellPos));
    Assert.Equal(!leaves, scene.Asked.Count > 0);
  }

  // Fails when a direct click reaches a control handler without the principal's cell, or a footprint click
  // without its own.
  [Fact]
  public void The_router_gets_the_principals_cell_for_a_direct_click() {
    using var scene = new Scene();

    scene.Click(PrincipalPos);
    BlockPos? direct = scene.RoutedCell;
    scene.Click(CellPos);

    Assert.Equal(PrincipalPos, direct);
    Assert.Equal(CellPos, scene.RoutedCell);
  }

  // Fails when the router's answer reaches the pipeline as Taken, so the line is lost, or is sent twice.
  [Fact]
  public void A_control_verbs_refusal_sends_one_line() {
    using var scene = new Scene();
    scene.Block.Clicks.Controls(
      new ControlRouter().Body(_ => ClickAnswer.Refused("test-refused", "ore"))
    );

    Assert.True(scene.Click(CellPos));

    Assert.Equal(1, scene.Lines);
    Assert.DoesNotContain("first", scene.Asked);
  }

  #endregion

  #region Fixture

  private sealed class StubBlockEntity : BlockEntity, IRefitHost {
    public string? Held;

    public string? RefitHeldBy(ExRefit refit, ExConstructionStage stage) =>
      Held;
  }

  private sealed class HostBlock(ClickPipeline clicks)
    : BlockFilledMegastructure,
      IClickPipelineHost {
    public ClickPipeline Clicks => clicks;
  }

  private sealed class Recorder(Block block, Scene scene) : BlockBehavior(block) {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ref EnumHandling handling
    ) {
      bool takes = scene.Ask("behaviors").Handled;
      if (takes || scene.Vetoes)
        handling = EnumHandling.PreventDefault;
      if (scene.Prevents)
        handling = EnumHandling.PreventSubsequent;
      return takes || scene.Prevents;
    }
  }

  private sealed class Scene : IDisposable {
    public readonly TestWorld TestWorld = new();
    public readonly TestPlayer Player;
    public readonly HostBlock Block;
    public readonly StubBlockEntity Entity;
    public readonly ExRightClickConstructable Construction;
    public readonly List<string> Asked = [];
    public readonly ItemStack Brick = new(
      TestBlocks.Configure(new Block(), "test:brick", 7102)
    );
    public readonly ItemStack Stick = new(
      new Item { Code = new AssetLocation("test:stick"), ItemId = 7103 }
    );

    public readonly ItemStack? Plate;

    /// <summary>The phase that answers Taken; every other passes.</summary>
    public string? Taker;

    /// <summary>The phase that answers Refused.</summary>
    public string? Refuser;

    /// <summary>Whether the recording behavior answers false and prevents the default.</summary>
    public bool Vetoes;

    /// <summary>Whether the recording behavior takes the click and prevents the behaviors after it.</summary>
    public bool Prevents;

    /// <summary>Whether the first rule hands the click to <see cref="ClickPipeline.Construct"/>.</summary>
    public bool Constructs;

    public StructureClick? Seen;
    public BlockPos? RoutedCell;

    /// <param name="built">The index of the last stage built; null for every one.</param>
    public Scene(
      int? built = null,
      int stages = 3,
      bool optionalLast = false,
      bool refit = false
    ) {
      var clicks = new ClickPipeline();
      clicks
        .Before("early", _ => Ask("early"))
        .Before("late", _ => Ask("late"))
        .Controls(
          new ControlRouter().Body(c => {
            RoutedCell = c.ClickedCell;
            return Ask("body");
          })
        )
        .Rule(
          "first",
          c => {
            Seen = c;
            ClickAnswer answer = Ask("first");
            return Constructs ? clicks.Construct(c) : answer;
          }
        )
        .Rule("second", _ => Ask("second"));
      Block = TestBlocks.Configure(new HostBlock(clicks), "test:host", 7100);
      Block.Attributes = new JsonObject(
        JToken.Parse("""{"fillerOffsets":[{ "x": 1, "y": 0, "z": 0 }]}""")
      );
      Block.CollectibleBehaviors = Block.BlockBehaviors = [
        new Recorder(Block, this),
        new BlockBehaviorBlockEntityInteract(Block),
      ];
      Entity = new StubBlockEntity { Block = Block };
      Construction = new ExRightClickConstructable(Entity);
      Entity.Behaviors.Add(Construction);
      TestWorld.Place(PrincipalPos, Block, Entity);
      var steps = new Definitions.ConstructionStages();
      for (int i = 0; i < stages; i++) {
        bool optional = optionalLast && i == stages - 1;
        steps.Stage(
          $"s{i}",
          s => {
            if (optional)
              s.Optional();
          }
        );
      }
      if (refit) {
        TestWorld.RegisterItem("test:stick");
        TestWorld.RegisterItem("test:diagram");
        Plate = new ItemStack(TestWorld.RegisterItem("test:plate"));
        steps.Refit(
          "test:hood",
          "smoke",
          "test:diagram",
          r =>
            r.Stage(s => s.Tool("test:stick").Require("test:plate", 1))
              .Stage(s => s.Tool("test:stick").Require("test:plate", 1))
        );
      }
      Construction.Initialize(TestWorld.Api, new JsonObject(steps.Build()));
      Construction.Construction.CurrentCompletedStage = built ?? stages - 1;
      TestWorld.PlaceFiller(CellPos, null, PrincipalPos);
      Player = TestWorld.Player();
      Player.GameMode = EnumGameMode.Survival;
    }

    public IWorldAccessor World => TestWorld.World;

    public ItemStack Of(string code) =>
      new(World.GetItem(new AssetLocation(code)));

    public int Lines {
      get {
        int lines = 0;
        foreach (var call in Player.ServerPlayer!.ReceivedCalls())
          if (
            call.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
          )
            lines++;
        return lines;
      }
    }

    public ClickAnswer Ask(string phase) {
      Asked.Add(phase);
      return phase == Refuser ? ClickAnswer.Refused("test-refused", "ore", 3)
        : phase == Taker ? ClickAnswer.Taken
        : ClickAnswer.Pass;
    }

    public bool Click(BlockPos? cell, IWorldAccessor? world = null) =>
      Block.Clicks.Run(
        world ?? World,
        Player.Player,
        new BlockSelection {
          Position = PrincipalPos.Copy(),
          Face = BlockFacing.UP,
        },
        cell
      );

    public void Dispose() => TestWorld.Dispose();
  }

  #endregion
}
