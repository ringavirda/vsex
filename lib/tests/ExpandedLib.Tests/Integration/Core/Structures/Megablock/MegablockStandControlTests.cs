using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.DevTools;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The right button with a turned machine in hand: what it turns, mirrors, sends and passes on, and what
/// the picture and the help lines show of it.</summary>
[Collection(MegablockStandAskTests.Collection)]
public class MegablockStandControlTests {
  private static readonly BlockPos Cell = ExOrientableRig.Pos;
  private static readonly BlockPos Below = Cell.AddCopy(0, -1, 0);

  private class Megablock : BlockFilledMegastructure { }

  private sealed class Claiming : Megablock {
    public override bool ClaimsAim(
      IWorldAccessor world,
      IPlayer player,
      BlockSelection selection
    ) => world.BlockAccessor.GetBlock(selection.Position).Code.Path == "claim";
  }

  private sealed class NorthOnly : Megablock {
    public override bool StandAllowed(
      IWorldAccessor world,
      Block stand,
      BlockSelection placing
    ) => stand.Variant["side"] == "n";
  }

  private sealed class Seating : Megablock {
    public override BlockPos PlacingCell(
      IWorldAccessor world,
      Block stand,
      BlockSelection placing
    ) => placing.Position.UpCopy(2);
  }

  private sealed class Unnamed : Megablock {
    public override Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => null;
  }

  private sealed class Refusing(string path) : Megablock {
    public override bool StandAllowed(
      IWorldAccessor world,
      Block stand,
      BlockSelection placing
    ) => stand.Code.Path != path;
  }

  private sealed class Only(params string[] paths) : Megablock {
    public override bool StandAllowed(
      IWorldAccessor world,
      Block stand,
      BlockSelection placing
    ) => paths.Contains(stand.Code.Path);
  }

  private sealed class Host : Block, IFillerInteractionTarget {
    public bool TakesHeldBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockPos clickedCell
    ) => true;

    public bool OnFillerInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) => true;

    public bool OnFillerInteractStep(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) => true;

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

  private sealed class PlaceLine(CollectibleObject collectible)
    : CollectibleBehavior(collectible) {
    public override WorldInteraction[] GetHeldInteractionHelp(
      ItemSlot inSlot,
      ref EnumHandling handling
    ) => [new() { ActionLangCode = "heldhelp-place" }];
  }

  private sealed class StationEntity : BlockEntity;

  // A player five cells south of the cell, looking north over a stone below it, with the drawn hand held: the
  // free stand is press-n, facing south.
  private sealed class Scene {
    public readonly ExOrientableRig Rig;
    public readonly TestPlayer Player;
    public readonly HandAssemblyControlTests.SentPackets Channel = new();
    public readonly MegablockStandControl Control;

    public Scene(
      System.Func<BlockFilledMegastructure>? make = null,
      bool mirrored = true,
      string offsets = """[{"x":1,"y":0,"z":0}]""",
      string placed = "{}",
      bool twoWay = false
    ) {
      var attributes = new JsonObject(
        JToken.Parse($$"""{"fillerOffsets":{{offsets}},"placed":{{placed}}}""")
      );
      System.Func<BlockFilledMegastructure> build = () => {
        BlockFilledMegastructure block = make?.Invoke() ?? new Megablock();
        block.Attributes = attributes;
        return block;
      };
      Rig = (
        twoWay
          ? ExOrientableRig.WithVariants(
            "exlib:axis",
            "orientation",
            ["ns", "we"],
            newBlock: build
          )
          : ExOrientableRig.TwoHanded(
            build,
            mirrored: mirrored,
            choice: mirrored
          )
      ).ByBlock();
      if (twoWay)
        Rig.World.Register(
          TestBlocks.Configure(
            new BlockStructureFiller(),
            StructureFillers.FillerCode.ToString(),
            90
          )
        );
      Rig.World.Place(
        Below,
        TestBlocks.Configure(new Block(), "test:stone", 50)
      );
      Player = Rig.World.Player();
      Look(0, 5);
      Player.Entity.LocalEyePos = new Vec3d();
      Player.Hold(new ItemStack(Rig.Held));
      Aim(Below, BlockFacing.UP);
      Control = new MegablockStandControl(Channel);
      Rig.World.ClientApi.ModLoader.GetModSystem<MegablockStandModSystem>()
        .Returns(new MegablockStandModSystem { Control = Control });
      CollectibleBehaviorMegablockPreview.Attach(Rig.Held, Rig.World.ClientApi);
    }

    // Whether the aimed block took the press last made.
    public bool Answered { get; private set; }

    public IWorldAccessor World => Rig.World.World;

    public EntityControls Keys => Player.Entity.Controls;

    public void Look(int fromX, int fromZ) =>
      Player.Entity.Pos.SetPos(
        Cell.X + 0.5 + fromX,
        Cell.Y + 0.5,
        Cell.Z + 0.5 + fromZ
      );

    public void Aim(BlockPos? pos, BlockFacing? face = null) =>
      Player.Player.CurrentBlockSelection.Returns(
        pos == null ? null : Select(pos, face ?? BlockFacing.UP)
      );

    public static BlockSelection Select(BlockPos pos, BlockFacing face) =>
      new() {
        Position = pos.Copy(),
        Face = face,
        HitPosition = new Vec3d(
          0.5 + face.Normali.X / 2.0,
          0.5 + face.Normali.Y / 2.0,
          0.5 + face.Normali.Z / 2.0
        ),
      };

    // One press or repeat, taken by the action, the aimed block and the held item in the game's order; true when
    // the game's own use of it is to be skipped.
    public bool Press() {
      EnumHandling handled = EnumHandling.PassThrough;
      Answered = false;
      Control.OnAction(
        World,
        Player.Player,
        EnumEntityAction.InWorldRightMouseDown,
        true,
        ref handled
      );
      if (handled != EnumHandling.PassThrough)
        return true;
      BlockSelection? at = Player.Player.CurrentBlockSelection;
      if (
        !Keys.ShiftKey
        && at != null
        && World
          .BlockAccessor.GetBlock(at.Position)
          .OnBlockInteractStart(World, Player.Player, at)
      ) {
        Answered = true;
        return false;
      }
      EnumHandHandling hand = EnumHandHandling.NotHandled;
      EnumHandling after = EnumHandling.PassThrough;
      Rig.Held.GetCollectibleBehavior<CollectibleBehaviorMegablockPreview>(
          false
        )
        .OnHeldInteractStart(
          Player.ActiveSlot,
          Player.Entity,
          at!,
          null!,
          true,
          ref hand,
          ref after
        );
      return hand == EnumHandHandling.PreventDefault
        && after == EnumHandling.PreventDefault;
    }

    public void Up() => Control.Frame(World, Player.Player, false);

    public bool Click() {
      Up();
      return Press();
    }

    public string? Chosen =>
      MegablockStands.Chosen(World, Player.Player, Rig.Held)?.Code.ToString();

    public ShapeAim Picture =>
      CollectibleBehaviorMegablockPreview
        .Aim(
          World,
          Rig.Held,
          Player.Player,
          Player.Player.CurrentBlockSelection
        )!
        .Value;

    public string Pictured => Picture.Placed.Code.ToString();

    public MegablockStandAsk[] Sent =>
      [.. Channel.Sent.Cast<MegablockStandAsk>()];
  }

  // Fails when the press is not latched: the repeat turns again.
  [Fact]
  public void A_click_turns_one_step_and_the_button_kept_down_no_more() {
    var scene = new Scene();
    Assert.Equal("exlib:two-press-n", scene.Pictured);

    Assert.True(scene.Press());
    scene.Control.Frame(scene.World, scene.Player.Player, true);
    Assert.True(scene.Press());

    Assert.Equal("exlib:two-press-e", scene.Pictured);
    Assert.True(scene.Click());
    Assert.Equal("exlib:two-press-s", scene.Pictured);
  }

  // Fails when the action for the release does not end the press: the next click is taken as a repeat.
  [Fact]
  public void The_release_action_ends_the_press() {
    var scene = new Scene();
    scene.Press();
    EnumHandling handled = EnumHandling.PassThrough;
    scene.Control.OnAction(
      scene.World,
      scene.Player.Player,
      EnumEntityAction.InWorldRightMouseDown,
      false,
      ref handled
    );
    Assert.Equal(EnumHandling.PassThrough, handled);

    scene.Press();

    Assert.Equal("exlib:two-press-s", scene.Chosen);
  }

  // Fails when another action is read, or a press another handler has taken turns the machine.
  [Theory]
  [InlineData(EnumEntityAction.InWorldLeftMouseDown, EnumHandling.PassThrough)]
  [InlineData(
    EnumEntityAction.InWorldRightMouseDown,
    EnumHandling.PreventDefault
  )]
  public void A_press_that_is_not_the_controls_changes_nothing(
    EnumEntityAction action,
    EnumHandling before
  ) {
    var scene = new Scene();
    EnumHandling handled = before;

    scene.Control.OnAction(
      scene.World,
      scene.Player.Player,
      action,
      true,
      ref handled
    );

    Assert.Equal(before, handled);
    Assert.Null(scene.Chosen);
  }

  // Fails when the free stand reads the aimed face, or the picture ignores the chosen stand once clicked.
  [Fact]
  public void The_cursor_turns_nothing_and_after_a_click_neither_does_the_look() {
    var scene = new Scene();
    BlockPos westOfCell = Cell.AddCopy(BlockFacing.WEST);
    scene.Rig.World.Place(
      westOfCell,
      TestBlocks.Configure(new Block(), "test:wall", 51)
    );
    Assert.Equal("exlib:two-press-n", scene.Pictured);
    scene.Aim(westOfCell, BlockFacing.EAST);
    Assert.Equal("exlib:two-press-n", scene.Pictured);

    scene.Click();
    scene.Look(5, 0);
    Assert.Equal("exlib:two-press-e", scene.Pictured);
    scene.Look(0, -5);
    scene.Aim(Below.AddCopy(0, 0, -2));
    Assert.Equal("exlib:two-press-e", scene.Pictured);
  }

  // Fails when placing drops the choice, or another item or an empty hand keeps it.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_choice_outlasts_a_placement_and_ends_with_the_item(bool empty) {
    var scene = new Scene();
    scene.Click();
    scene.Up();
    scene.Keys.ShiftKey = true;
    scene.Press();
    MegablockStands.Ask(scene.World, scene.Player.Player, scene.Sent[0]);
    string code = "";
    Assert.True(
      scene.Rig.Held.TryPlaceBlock(
        scene.World,
        scene.Player.Player,
        scene.Player.ActiveSlot.Itemstack,
        Scene.Select(Cell, BlockFacing.UP),
        ref code
      )
    );
    Assert.Equal("exlib:two-press-e", scene.Rig.PlacedCode);
    scene.Up();
    Assert.Equal("exlib:two-press-e", scene.Chosen);

    scene.Player.Hold(
      empty
        ? null
        : new ItemStack(scene.World.GetBlock(new AssetLocation("test:stone")))
    );
    scene.Up();

    Assert.Null(scene.Chosen);
  }

  // Fails when a sprint click turns, or changes the direction.
  [Theory]
  [InlineData(0, "exlib:two-pressmirror-n")]
  [InlineData(1, "exlib:two-pressmirror-e")]
  public void A_sprint_click_mirrors_and_keeps_the_direction(
    int turns,
    string mirrored
  ) {
    var scene = new Scene();
    for (int i = 0; i < turns; i++)
      scene.Click();
    scene.Keys.CtrlKey = true;

    Assert.True(scene.Click());

    Assert.Equal(mirrored, scene.Pictured);
  }

  // Fails when a machine with one hand passes the sprint click on, or turns on it.
  [Fact]
  public void A_sprint_click_on_one_hand_is_taken_and_changes_nothing() {
    var scene = new Scene(mirrored: false);
    scene.Keys.CtrlKey = true;

    Assert.True(scene.Click());

    Assert.Equal("exlib:two-press-n", scene.Pictured);
  }

  // Fails when the sprint click does not ask the block which stands it allows.
  [Fact]
  public void A_sprint_click_does_nothing_where_the_site_takes_one_hand() {
    var scene = new Scene(() => new Only("two-pressmirror-e"));
    Assert.Equal("exlib:two-pressmirror-e", scene.Pictured);
    scene.Keys.CtrlKey = true;

    Assert.True(scene.Click());

    Assert.Equal("exlib:two-pressmirror-e", scene.Pictured);
  }

  // Fails when the hand, or the sprint click, stops at the reflected stand the site refuses.
  [Fact]
  public void One_sprint_click_reaches_the_only_mirrored_stand_the_site_takes() {
    var scene = new Scene(() => new Only("two-press-n", "two-pressmirror-e"));

    Assert.Equal((0, true), Clicks(scene, "exlib:two-pressmirror-e"));

    Perform(scene, (0, true));

    Assert.Equal("exlib:two-pressmirror-e", scene.Pictured);
  }

  // Fails when the unturned placement never looks at the mirrored stands the site takes.
  [Fact]
  public void An_unturned_placement_puts_down_the_mirrored_stand_the_site_takes() {
    var scene = new Scene(() => new Only("two-pressmirror-e"));

    Assert.True(
      scene.Rig.Place("north", Scene.Select(Cell, BlockFacing.UP)),
      scene.Rig.FailureCode
    );

    Assert.Equal("exlib:two-pressmirror-e", scene.Rig.PlacedCode);
  }

  // Fails when the control reads Sprint for CtrlKey.
  [Theory]
  [InlineData(true, false, "exlib:two-press-e")]
  [InlineData(false, true, "exlib:two-pressmirror-n")]
  public void The_mirror_key_is_the_ctrl_key(
    bool sprint,
    bool ctrl,
    string chosen
  ) {
    var scene = new Scene();
    scene.Keys.Sprint = sprint;
    scene.Keys.CtrlKey = ctrl;

    scene.Click();

    Assert.Equal(chosen, scene.Chosen);
  }

  // Fails when a sneak click is taken, sends nothing, or names the cell the game does not place in: across the
  // face of a solid block, the aimed cell itself where the block there gives way.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_sneak_click_sends_the_ask_and_is_left_to_the_game(
    bool replaceable
  ) {
    var scene = new Scene();
    scene.Click();
    if (replaceable)
      scene.Aim(Cell);
    scene.Keys.ShiftKey = true;

    Assert.False(scene.Click());
    Assert.False(scene.Press());

    Assert.Equal(2, scene.Sent.Length);
    MegablockStandAsk ask = scene.Sent[1];
    Assert.Equal(
      (Cell.X, Cell.Y, Cell.Z, Cell.dimension),
      (ask.X, ask.Y, ask.Z, ask.Dimension)
    );
    Assert.Equal("exlib:two-press-n", ask.Held);
    Assert.Equal("exlib:two-press-e", ask.Stand);
    Assert.Equal("exlib:two-press-e", scene.Chosen);
  }

  // Fails when CtrlKey is read before ShiftKey.
  [Fact]
  public void Both_keys_place_and_mirror_nothing() {
    var scene = new Scene();
    scene.Keys.ShiftKey = true;
    scene.Keys.CtrlKey = true;

    Assert.False(scene.Click());

    Assert.Equal("exlib:two-press-n", Assert.Single(scene.Sent).Stand);
    Assert.Null(scene.Chosen);
  }

  // Fails when a sneak press does not take the latch: its repeat with sneak let go then turns the machine.
  [Fact]
  public void Letting_sneak_go_with_the_button_down_turns_nothing() {
    var scene = new Scene();
    scene.Keys.ShiftKey = true;
    scene.Press();
    scene.Keys.ShiftKey = false;

    Assert.True(scene.Press());

    Assert.Null(scene.Chosen);
    Assert.Single(scene.Sent);
  }

  private sealed class Chest : Block {
    public bool Opens = true;

    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => Opens;
  }

  // Fails when the press turns or mirrors ahead of the aimed block's own answer (mutant: the choice made in
  // OnAction), or a repeat on a block that has stopped answering turns (mutant: _first left out).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_block_that_answers_the_click_gets_it(bool ctrl) {
    var scene = new Scene();
    BlockPos at = Cell.AddCopy(0, 0, -3);
    var chest = (Chest)TestBlocks.Configure(new Chest(), "test:chest", 55);
    scene.Rig.World.Place(at, chest);
    scene.Aim(at);
    scene.Keys.CtrlKey = ctrl;

    Assert.False(scene.Click());
    Assert.True(scene.Answered);
    Assert.Null(scene.Chosen);

    chest.Opens = false;
    Assert.True(scene.Press());
    Assert.Null(scene.Chosen);

    Assert.True(scene.Click());
    Assert.Equal(
      ctrl ? "exlib:two-pressmirror-n" : "exlib:two-press-e",
      scene.Chosen
    );
  }

  // Fails when a repeat of a turning press opens what the cursor has come to (mutant: Press returns false).
  [Fact]
  public void A_press_that_turned_opens_nothing_it_is_swept_over() {
    var scene = new Scene();
    BlockPos at = Cell.AddCopy(0, 0, -3);
    scene.Rig.World.Place(
      at,
      TestBlocks.Configure(new Chest(), "test:chest", 55)
    );
    scene.Click();
    scene.Aim(at);

    Assert.True(scene.Press());

    Assert.False(scene.Answered);
    Assert.Equal("exlib:two-press-e", scene.Chosen);
  }

  // Fails when the held item turns on a click another behaviour of it has taken, or with sneak, where the game
  // comes to it after a placement that failed.
  [Theory]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public void A_click_with_another_use_of_the_item_turns_nothing(
    bool taken,
    bool sneak
  ) {
    var scene = new Scene();
    scene.Keys.ShiftKey = sneak;
    EnumHandling handled = EnumHandling.PassThrough;
    scene.Control.OnAction(
      scene.World,
      scene.Player.Player,
      EnumEntityAction.InWorldRightMouseDown,
      true,
      ref handled
    );
    EnumHandHandling before = taken
      ? EnumHandHandling.Handled
      : EnumHandHandling.NotHandled;
    EnumHandHandling hand = before;

    scene
      .Rig.Held.GetCollectibleBehavior<CollectibleBehaviorMegablockPreview>(
        false
      )
      .OnHeldInteractStart(
        scene.Player.ActiveSlot,
        scene.Player.Entity,
        scene.Player.Player.CurrentBlockSelection,
        null!,
        true,
        ref hand,
        ref handled
      );

    Assert.Equal(before, hand);
    Assert.Equal(EnumHandling.PassThrough, handled);
    Assert.Null(scene.Chosen);
  }

  // Fails when the turn is made ahead of the test for a use of the aimed block.
  [Theory]
  [InlineData("claim")]
  [InlineData("host")]
  [InlineData("stage")]
  [InlineData("none")]
  public void An_aim_with_a_use_of_its_own_is_passed_on(string aim) {
    var scene = new Scene(() => new Claiming());
    BlockPos at = Cell.AddCopy(0, 0, -3);
    switch (aim) {
      case "claim":
        scene.Rig.World.Place(
          at,
          TestBlocks.Configure(new Block(), "test:claim", 52)
        );
        scene.Aim(at);
        break;
      case "host":
        scene.Rig.World.Place(
          at,
          TestBlocks.Configure(new Host(), "test:host", 53)
        );
        scene.Aim(at);
        break;
      case "stage":
        Station(scene, at);
        scene.Aim(at);
        break;
      default:
        scene.Aim(null);
        break;
    }

    Assert.False(scene.Click());

    Assert.Null(scene.Chosen);
  }

  private static void Station(Scene scene, BlockPos at) {
    Block station = TestBlocks.Configure(new Block(), "test:station", 54);
    scene.Rig.World.Register(station);
    var entity = new StationEntity { Block = station };
    var construction = new ExRightClickConstructable(entity);
    entity.Behaviors.Add(construction);
    scene.Rig.World.Place(at, station, entity);
    construction.Initialize(
      scene.Rig.World.Api,
      new JsonObject(
        new Definitions.ConstructionStages()
          .Stage(_ => { })
          .Stage(t =>
            t.Require(scene.Rig.Held.Code.ToString(), 1, type: "block")
          )
          .Build()
      )
    );
  }

  // Fails when a repeat of a turning press is let through once the aim has a use, or a press begun on such an
  // aim turns after the cursor leaves it.
  [Theory]
  [InlineData(false, true, "exlib:two-press-e")]
  [InlineData(true, true, null)]
  public void A_held_press_keeps_to_what_it_began_as(
    bool begunOnClaim,
    bool taken,
    string? chosen
  ) {
    var scene = new Scene(() => new Claiming());
    BlockPos claim = Cell.AddCopy(0, 0, -3);
    scene.Rig.World.Place(
      claim,
      TestBlocks.Configure(new Block(), "test:claim", 52)
    );
    scene.Aim(begunOnClaim ? claim : Below);
    scene.Press();
    scene.Aim(begunOnClaim ? Below : claim);

    Assert.Equal(taken, scene.Press());

    Assert.Equal(chosen, scene.Chosen);
  }

  // Fails when the picture snaps to an allowed stand by itself, a forbidden one is not refused, or a click does
  // not step to an allowed one.
  [Fact]
  public void A_chosen_stand_the_site_forbids_is_red_until_a_click() {
    var scene = new Scene(() => new NorthOnly());
    MegablockStands.Choose(
      scene.World,
      scene.Player.Player,
      scene.Rig.Held,
      scene.World.GetBlock(new AssetLocation("exlib:two-press-e"))
    );

    Assert.Equal("exlib:two-press-e", scene.Pictured);
    Assert.True(scene.Picture.Refused);
    Assert.Equal(
      ExlibLang.PlacefailureExlibNoorientation,
      scene.Picture.Reason
    );
    var (clear, refuse) = CollectibleBehaviorMegablockPreview.Footprint(
      scene.World,
      scene.Rig.Held,
      scene.Player.Player,
      scene.Player.Player.CurrentBlockSelection
    );
    Assert.Empty(clear);
    Assert.Equal(2, refuse.Count);

    scene.Click();

    Assert.Equal("exlib:two-press-n", scene.Pictured);
    Assert.False(scene.Picture.Refused);
  }

  // Fails when a footprint that names no variant is turned from, or an ask is sent for it.
  [Fact]
  public void A_machine_that_shows_no_stand_is_neither_turned_nor_asked_for() {
    var scene = new Scene(() => new Unnamed());

    Assert.True(scene.Click());
    scene.Keys.ShiftKey = true;
    Assert.False(scene.Click());

    Assert.Null(scene.Chosen);
    Assert.Empty(scene.Sent);
  }

  // Fails when the choices outlast the world they were made in.
  [Fact]
  public void A_world_that_starts_loading_drops_the_choice() {
    var scene = new Scene();
    scene.Click();

    MegablockStands.ResetForWorld();

    Assert.Null(scene.Chosen);
  }

  private static (string, string?)[] Help(Scene scene, bool placeLine = false) {
    Block held = scene.Rig.Held;
    if (placeLine)
      held.CollectibleBehaviors =
      [
        .. held.CollectibleBehaviors,
        new PlaceLine(held),
      ];
    CollectibleBehaviorMegablockPreview.Attach(held, scene.Rig.World.ClientApi);
    EnumHandling handling = EnumHandling.PassThrough;
    return
    [
      .. held.GetCollectibleBehavior<CollectibleBehaviorMegablockPreview>(false)
        .GetHeldInteractionHelp(scene.Player.ActiveSlot, ref handling)
        .Select(line => (line.ActionLangCode, line.HotKeyCode)),
    ];
  }

  private static readonly (string, string?) Turn = (
    "exlib:blockhelp-megablock-turn",
    null
  );
  private static readonly (string, string?) Mirror = (
    "exlib:blockhelp-megablock-mirror",
    "ctrl"
  );
  private static readonly (string, string?) Place = (
    "exlib:blockhelp-megablock-place",
    "shift"
  );

  // Fails when the mirror line is shown for one hand, a line's key changes, or a one-cell block gets lines.
  [Fact]
  public void The_help_names_the_clicks_the_machine_has() {
    Assert.Equal([Turn, Mirror, Place], Help(new Scene()));
    Assert.Equal([Turn, Place], Help(new Scene(mirrored: false)));
    Assert.Empty(Help(new Scene(offsets: "[]")));
  }

  // Fails when our place line stands beside the game's own.
  [Fact]
  public void The_games_place_line_takes_the_place_of_ours() {
    Assert.Equal([Turn, Mirror], Help(new Scene(), placeLine: true));
  }

  // Fails when the help reads a world it has not been given.
  [Fact]
  public void The_help_is_empty_before_the_preview_is_attached() {
    var scene = new Scene();
    EnumHandling handling = EnumHandling.PassThrough;

    Assert.Empty(
      new CollectibleBehaviorMegablockPreview(
        scene.Rig.Held
      ).GetHeldInteractionHelp(scene.Player.ActiveSlot, ref handling)
    );
  }

  // Fails when the client does not hook the control to the in-world action or to a tick that reads the button.
  [Fact]
  public void The_client_hooks_the_action_and_reads_the_button_each_tick() {
    var scene = new Scene();
    // Read ahead: a substitute called inside Returns takes the configuration for itself.
    IPlayerInventoryManager inventory = scene.Player.Player.InventoryManager;
    IBlockAccessor accessor = scene.World.BlockAccessor;
    var player = Substitute.For<IClientPlayer>();
    player.PlayerUID.Returns("client");
    player.Entity.Returns(scene.Player.Entity);
    player.InventoryManager.Returns(inventory);
    player.CurrentBlockSelection.Returns(Scene.Select(Below, BlockFacing.UP));
    var world = Substitute.For<IClientWorldAccessor>();
    world.BlockAccessor.Returns(accessor);
    world.Player.Returns(player);
    var capi = Substitute.For<ICoreClientAPI>();
    capi.World.Returns(world);
    var buttons = new MouseButtonState();
    capi.Input.InWorldMouseButton.Returns(buttons);
    capi.Network.RegisterChannel("exlib:stands").Returns(scene.Channel);
    OnEntityAction? action = null;
    capi.Input.When(i => i.InWorldAction += Arg.Any<OnEntityAction>())
      .Do(call => action = call.Arg<OnEntityAction>());
    Action<float>? tick = null;
    capi.Event.When(e =>
        e.RegisterGameTickListener(
          Arg.Any<Action<float>>(),
          Arg.Any<int>(),
          Arg.Any<int>()
        )
      )
      .Do(call => tick = call.Arg<Action<float>>());

    var system = new MegablockStandModSystem();
    system.StartClientSide(capi);
    void Down(bool first = true) {
      EnumHandling handled = EnumHandling.PassThrough;
      action!(EnumEntityAction.InWorldRightMouseDown, true, ref handled);
      Assert.Equal(
        first ? EnumHandling.PassThrough : EnumHandling.PreventDefault,
        handled
      );
      if (first)
        Assert.True(system.Control!.TakeUnanswered(world, player));
    }
    string? Stand() =>
      MegablockStands.Chosen(world, player, scene.Rig.Held)?.Code.ToString();

    Down();
    Assert.Equal("exlib:two-press-e", Stand());
    buttons.Right = true;
    tick!(0.02f);
    Down(first: false);
    Assert.Equal("exlib:two-press-e", Stand());

    buttons.Right = false;
    tick(0.02f);
    Down();
    Assert.Equal("exlib:two-press-s", Stand());
  }

  private static (int Turns, bool Mirror)? Clicks(Scene scene, string code) =>
    ScenarioHands.ClicksTo(
      scene.World,
      scene.Player.Player,
      scene.Player.Player.CurrentBlockSelection,
      code
    );

  private static string? Would(Scene scene) =>
    ScenarioHands
      .WouldPlace(
        scene.World,
        scene.Player.Player,
        scene.Player.Player.CurrentBlockSelection
      )
      ?.Code;

  private static void Perform(Scene scene, (int Turns, bool Mirror) clicks) {
    if (clicks.Mirror) {
      scene.Keys.CtrlKey = true;
      scene.Click();
      scene.Keys.CtrlKey = false;
    }
    for (int i = 0; i < clicks.Turns; i++)
      scene.Click();
  }

  private static string[] Codes(Scene scene) =>
    [
      .. MegablockStands
        .Of(scene.World, scene.Rig.Held, Cell)
        .Select(stand => stand.Block.Code.ToString()),
    ];

  // Fails when WouldPlace answers the aimed cell (mutant: it drops Seated).
  [Fact]
  public void The_hand_names_the_cell_the_block_seats_in() {
    var scene = new Scene(() => new Seating());

    var would = ScenarioHands.WouldPlace(
      scene.World,
      scene.Player.Player,
      scene.Player.Player.CurrentBlockSelection
    );

    Assert.Equal(Below.UpCopy(3), would?.At);
  }

  // Fails when the count is off by one, the mirror is left out, or WouldPlace ignores the chosen stand.
  [Fact]
  public void The_hand_counts_the_clicks_to_each_stand_of_two_hands() {
    var counted = new List<(int, bool)>();
    foreach (string code in Codes(new Scene())) {
      var scene = new Scene();
      (int Turns, bool Mirror) clicks = Clicks(scene, code)!.Value;
      counted.Add(clicks);

      Perform(scene, clicks);

      Assert.Equal(code, scene.Pictured);
      Assert.Equal(code, Would(scene));
      Assert.Equal((0, false), Clicks(scene, code));
    }

    Assert.Equal(
      [
        (2, false),
        (3, false),
        (0, false),
        (1, false),
        (2, true),
        (3, true),
        (0, true),
        (1, true),
      ],
      counted
    );
  }

  // A mirror that reflects the front keeps the side token and turns the facing round; a worked machine adds the half
  // turn. Row one fails when Flipped looks for the old facing on an unworked machine, row two when it never does.
  [Theory]
  [InlineData(false, new[] { 0, 1, 2, 3 })]
  [InlineData(true, new[] { 2, 3, 0, 1 })]
  public void The_hand_counts_the_clicks_across_a_mirror_that_reflects_the_front(
    bool worked,
    int[] mirroredTurns
  ) {
    string placed =
      $$"""{"front":"north","worked":{{(worked ? "true" : "false")}}}""";
    var counted = new List<(int, bool)>();
    foreach (string code in Codes(new Scene(placed: placed))) {
      var scene = new Scene(placed: placed);
      (int Turns, bool Mirror) clicks = Clicks(scene, code)!.Value;
      counted.Add(clicks);

      Perform(scene, clicks);

      Assert.Equal(code, scene.Pictured);
    }

    Assert.Equal(
      [
        (2, false),
        (3, false),
        (0, false),
        (1, false),
        .. mirroredTurns.Select(turns => (turns, true)),
      ],
      counted
    );
  }

  // Fails when the turns are counted in the hand shown where the site takes other stands of each hand.
  [Fact]
  public void The_hand_reaches_each_stand_of_a_hand_the_site_narrows() {
    Scene Narrowed() => new(() => new Refusing("two-press-e"));

    foreach (
      string code in Codes(Narrowed()).Where(c => c != "exlib:two-press-e")
    ) {
      Scene scene = Narrowed();

      Perform(scene, Clicks(scene, code)!.Value);

      Assert.Equal(code, scene.Pictured);
    }
  }

  // Fails when the turns of a two-way block are off.
  [Fact]
  public void The_hand_counts_the_two_stands_of_a_two_way_block() {
    var counted = new List<(int, bool)>();
    foreach (string code in Codes(new Scene(twoWay: true))) {
      var scene = new Scene(twoWay: true);
      (int Turns, bool Mirror) clicks = Clicks(scene, code)!.Value;
      counted.Add(clicks);

      Perform(scene, clicks);

      Assert.Equal(code, scene.Pictured);
    }

    Assert.Equal([(1, false), (0, false)], counted);
  }

  // Each row fails when ClicksTo drops the refusal it meets; an unknown code, a machine that is not turned and a
  // plain block meet the same one.
  [Theory]
  [InlineData("unknown code")]
  [InlineData("forbidden")]
  [InlineData("claim")]
  [InlineData("host")]
  [InlineData("not turned")]
  [InlineData("no variant")]
  [InlineData("empty hand")]
  [InlineData("plain block")]
  public void The_hand_counts_no_clicks_to_a_stand_it_cannot_reach(string why) {
    var scene = new Scene(
      why switch {
        "forbidden" => () => new Refusing("two-pressmirror-n"),
        "claim" => () => new Claiming(),
        "no variant" => () => new Unnamed(),
        _ => null,
      },
      offsets: why == "not turned" ? "[]" : """[{"x":1,"y":0,"z":0}]"""
    );
    BlockPos at = Cell.AddCopy(0, 0, -3);
    if (why is "claim" or "host") {
      scene.Rig.World.Place(
        at,
        why == "claim"
          ? TestBlocks.Configure(new Block(), "test:claim", 52)
          : TestBlocks.Configure(new Host(), "test:host", 53)
      );
      scene.Aim(at);
    }
    if (why == "empty hand")
      scene.Player.Hold(null);
    if (why == "plain block")
      scene.Player.Hold(
        new ItemStack(TestBlocks.Configure(new Block(), "test:plain", 54))
      );

    Assert.Null(
      Clicks(
        scene,
        why == "unknown code" ? "exlib:nothing" : "exlib:two-pressmirror-n"
      )
    );
  }

  // Fails when the preview asks the block for a variant instead of the stand shown.
  [Theory]
  [InlineData("CollectibleBehaviorMegablockPreview.cs")]
  [InlineData("MegablockShapePreview.cs")]
  public void The_preview_reads_no_PlacedBlock(string file) {
    string source = File.ReadAllText(
      Path.Combine(
        RepoPaths.Root,
        "lib",
        "src",
        "ExpandedLib",
        "Structures",
        "Preview",
        file
      )
    );

    Assert.DoesNotContain(".PlacedBlock(", source);
  }
}
