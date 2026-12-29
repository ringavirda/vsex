using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A click on a footprint cell reaches the principal with the box id it hit, and the router sends it to
/// the control's handler by held item, to the body for a body hit, and refuses what no handler takes.</summary>
public class ControlRoutingTests {
  private static readonly BlockPos PrincipalPos = new(10, 5, 10);
  private static readonly BlockPos CellPos = new(11, 5, 10);

  private const string Controls = """
    [
      { "id": "anvil", "kind": "work", "alsoIds": ["botdie"] },
      { "id": "botdie", "kind": "tooling" },
      { "id": "frame", "kind": "part" }
    ]
    """;

  #region Forwarding

  // Fails when Repoint sets SelectionBoxId to null.
  [Fact]
  public void The_id_reaches_the_principal_through_a_filler() {
    using var scene = new Scene();

    bool handled = scene.Start("anvil");

    Assert.True(handled);
    Assert.Equal("anvil", scene.Principal.StartSelection?.SelectionBoxId);
    Assert.Equal(PrincipalPos, scene.Principal.StartSelection?.Position);
    Assert.Equal(CellPos, scene.Principal.StartCell);
  }

  // Fails when step forwarding builds a fresh selection.
  [Fact]
  public void Step_and_stop_carry_the_id() {
    using var scene = new Scene();
    BlockSelection sel = scene.Selection("botdie");

    scene.Filler.OnBlockInteractStep(0.1f, scene.World, scene.Who, sel);
    scene.Filler.OnBlockInteractStop(0.2f, scene.World, scene.Who, sel);

    Assert.Equal("botdie", scene.Principal.StepSelection?.SelectionBoxId);
    Assert.Equal("botdie", scene.Principal.StopSelection?.SelectionBoxId);
  }

  // Fails when BlockStructureFiller.OnBlockInteractCancel is not overridden to forward.
  [Fact]
  public void Cancel_on_a_filler_reaches_the_principal() {
    using var scene = new Scene();

    bool result = scene.Filler.OnBlockInteractCancel(
      0.3f,
      scene.World,
      scene.Who,
      scene.Selection("anvil"),
      EnumItemUseCancelReason.MovedAway
    );

    Assert.False(result);
    Assert.Equal(PrincipalPos, scene.Principal.CancelSelection?.Position);
    Assert.Equal("anvil", scene.Principal.CancelSelection?.SelectionBoxId);
    Assert.Equal(
      EnumItemUseCancelReason.MovedAway,
      scene.Principal.CancelReason
    );
  }

  // Fails when the help path clears the id.
  [Fact]
  public void Help_sees_the_id() {
    using var scene = new Scene();

    scene.Filler.GetPlacedBlockInteractionHelp(
      scene.World,
      scene.Selection("anvil"),
      scene.Who
    );

    Assert.Equal("anvil", scene.Principal.HelpSelection?.SelectionBoxId);
  }

  #endregion

  #region Reading the hit

  // Fails when alsoIds are dropped from Ids.
  [Fact]
  public void AlsoIds_follow_the_id() {
    using var scene = new Scene();

    ControlHit hit = ControlHit.Of(
      scene.PrincipalBlock,
      scene.PrincipalEntity,
      scene.Selection("anvil")
    );

    Assert.Equal("anvil", hit.Id);
    Assert.Equal(["anvil", "botdie"], hit.Ids);
  }

  // Fails when ControlHit.Of keeps an alsoId whose state is Hidden.
  [Fact]
  public void A_hidden_alsoId_is_not_tried() {
    using var scene = new Scene();
    scene.Principal.States["botdie"] = ControlState.Hidden;
    scene.Player.Hold(scene.Die);

    ControlHit hit = ControlHit.Of(
      scene.PrincipalBlock,
      scene.PrincipalEntity,
      scene.Selection("anvil")
    );
    bool handled = scene.Start("anvil");

    Assert.Equal(["anvil"], hit.Ids);
    Assert.False(handled);
    Assert.Null(scene.Principal.Ran);
  }

  // Fails when LookedAt does not check that the selection is on the structure.
  [Fact]
  public void LookedAt_is_empty_off_the_structure() {
    using var scene = new Scene();
    var elsewhere = new BlockPos(30, 5, 30);
    scene.TestWorld.Place(elsewhere, scene.PrincipalBlock);

    scene.Player.Player.CurrentBlockSelection.Returns(scene.Selection("anvil"));
    ControlHit on = scene.Looked();
    scene.Player.Player.CurrentBlockSelection.Returns(
      new BlockSelection { Position = elsewhere, SelectionBoxId = "anvil" }
    );
    ControlHit off = scene.Looked();

    Assert.Equal("anvil", on.Id);
    Assert.Null(off.Id);
    Assert.Empty(off.Ids);
  }

  #endregion

  #region Routing

  // Fails when the held predicates are ignored.
  [Fact]
  public void The_held_item_picks_the_verb() {
    using var scene = new Scene();

    scene.Player.Hold(null);
    scene.Start("anvil");
    string? bare = scene.Principal.Ran;
    scene.Player.Hold(scene.Die);
    scene.Start("anvil");

    Assert.Equal("anvil", bare);
    Assert.Equal("botdie", scene.Principal.Ran);
  }

  // Fails when the control takes any held item.
  [Fact]
  public void An_item_the_control_does_not_take_falls_through() {
    using var scene = new Scene();
    scene.Player.Hold(scene.Wrench);

    bool handled = scene.Start("anvil");

    Assert.False(handled);
    Assert.Null(scene.Principal.Ran);
  }

  // Fails when body hits are routed to the first id registered.
  [Fact]
  public void A_body_hit_goes_to_Body() {
    using var scene = new Scene();

    bool handled = scene.Start(null);

    Assert.True(handled);
    Assert.Equal("body", scene.Principal.Ran);
  }

  // Fails when a hit on a box nothing is registered for is dropped (mutant: GoesToBody is ids.Count == 0).
  [Fact]
  public void A_box_with_no_handler_is_a_body_hit() {
    using var scene = new Scene();

    bool handled = scene.Start("nest");

    Assert.True(handled);
    Assert.Equal("body", scene.Principal.Ran);
  }

  // Fails when ControlHit.Of treats a part's id as a control id.
  [Fact]
  public void A_part_hit_is_a_body_hit() {
    using var scene = new Scene();

    bool handled = scene.Start("frame");

    Assert.True(handled);
    Assert.Equal("body", scene.Principal.Ran);
  }

  // Fails when Body falls back to the control handlers.
  [Fact]
  public void A_body_hit_refuses_a_control_verb() {
    using var scene = new Scene(withBody: false);

    bool handled = scene.Start(null);

    Assert.False(handled);
    Assert.Null(scene.Principal.Ran);
  }

  // Fails when the state is not read.
  [Fact]
  public void A_hidden_id_routes_as_a_body_hit() {
    using var scene = new Scene();
    scene.Principal.States["anvil"] = ControlState.Hidden;

    bool handled = scene.Start("anvil");

    Assert.True(handled);
    Assert.Equal("body", scene.Principal.Ran);
  }

  // Fails when a held block no longer skips the forward to the principal.
  [Fact]
  public void A_held_block_on_an_attach_cell_is_left_to_the_engine() {
    using var scene = new Scene();
    scene.FillerEntity.AllowAttach = true;
    scene.Player.Hold(scene.Brick);

    bool handled = scene.Start(null);

    Assert.False(handled);
    Assert.Null(scene.Principal.Ran);
    Assert.Null(scene.Principal.StartSelection);
  }

  // Fails when the attach check reads be.AllowAttach.
  [Fact]
  public void A_held_block_on_an_attach_face_is_left_to_the_engine() {
    using var scene = new Scene();
    scene.FillerEntity.AttachFaces = "e";
    scene.Player.Hold(scene.Brick);

    bool handled = scene.Start(null, BlockFacing.EAST);

    Assert.False(handled);
    Assert.Null(scene.Principal.StartSelection);
  }

  // Fails when the attach check reads be.AllowAttach.
  [Fact]
  public void A_held_block_on_a_refusing_face_is_swallowed() {
    using var scene = new Scene();
    scene.FillerEntity.AttachFaces = "e";
    scene.FillerEntity.AllowAttach = true;
    scene.Player.Hold(scene.Brick);

    bool handled = scene.Start(null, BlockFacing.UP);

    Assert.True(handled);
    Assert.Null(scene.Principal.StartSelection);
  }

  // Fails when the TakesHeldBlock ask is skipped.
  [Fact]
  public void Filler_ForwardsTakenBlock() {
    using var scene = new Scene(takes: true);
    scene.FillerEntity.AllowAttach = true;
    scene.Player.Hold(scene.Brick);

    bool handled = scene.Start(null);

    Assert.True(handled);
    Assert.Equal("body", scene.Principal.Ran);
    Assert.Equal(CellPos, scene.Principal.StartCell);
  }

  // Fails when the default of TakesHeldBlock is true.
  [Fact]
  public void Filler_KeepsPlacingOtherwise() {
    using var scene = new Scene();
    scene.FillerEntity.AllowAttach = true;
    scene.Player.Hold(scene.Brick);

    bool handled = scene.Start(null);

    Assert.False(handled);
    Assert.Null(scene.Principal.StartSelection);
  }

  // Fails when a hand-assembled part is not forwarded, or a held block that is none is.
  [Theory]
  [InlineData(true, true)]
  [InlineData(false, false)]
  public void Filler_ForwardsAHandAssembledPart(bool part, bool forwards) {
    using var scene = new Scene();
    scene.FillerEntity.AllowAttach = true;
    if (part)
      scene.Brick.Block.Attributes = new JsonObject(
        JToken.Parse("""{"handAssembly":{"tool":"game:wrench-*"}}""")
      );
    scene.Player.Hold(scene.Brick);

    Assert.Equal(forwards, scene.Start(null));
  }

  // Fails when the AttachesHeldBlock ask is skipped: a face the cell does not attach swallows the brick.
  [Fact]
  public void Filler_LetsThroughABlockThePrincipalAttaches() {
    using var scene = new Scene(attaches: true);
    scene.FillerEntity.AttachFaces = "";
    scene.Player.Hold(scene.Brick);

    bool handled = scene.Start(null, BlockFacing.UP);

    Assert.False(handled);
    Assert.Null(scene.Principal.StartSelection);
  }

  // Fails when the face is not passed to AttachesHeldBlock: the principal's answer for the up face carries to every face.
  [Fact]
  public void Filler_SwallowsAFaceThePrincipalDoesNotAttach() {
    using var scene = new Scene(attaches: true);
    scene.FillerEntity.AttachFaces = "";
    scene.Player.Hold(scene.Brick);

    Assert.True(scene.Start(null, BlockFacing.NORTH));
  }

  #endregion

  #region Verbs

  // Fails when a verb's click lacks its id, or carries a null cell on a direct click, another stack or other keys.
  [Fact]
  public void A_verb_reads_the_whole_click() {
    using var scene = new Scene();
    var seen = new List<StructureClick>();
    var router = new ControlRouter().Verb("anvil", c => Take(seen, c));
    scene.Player.Entity.Controls.ShiftKey = true;
    scene.Player.Hold(scene.Wrench);

    router.Route(scene.World, scene.Who, scene.Direct("anvil"), null);
    router.Route(scene.World, scene.Who, scene.Direct("anvil"), CellPos);

    Assert.Equal([PrincipalPos, CellPos], seen.Select(c => c.ClickedCell));
    Assert.Equal("anvil", seen[0].Id);
    Assert.Same(scene.Wrench, seen[0].Held);
    Assert.True(seen[0].Shift);
    Assert.False(seen[0].Ctrl);
    Assert.Equal(PrincipalPos, seen[0].PrincipalSelection.Position);
  }

  // Fails when a Pass goes on to the next matching handler or to the body.
  [Fact]
  public void A_passing_verb_ends_the_routing() {
    using var scene = new Scene();
    var asked = new List<string>();
    var router = new ControlRouter()
      .Verb("anvil", _ => Note(asked, "first", ClickAnswer.Pass))
      .Verb("anvil", _ => Note(asked, "second", ClickAnswer.Taken))
      .Verb("botdie", _ => Note(asked, "also", ClickAnswer.Taken))
      .Body(_ => Note(asked, "body", ClickAnswer.Taken));

    Assert.False(
      router.Route(scene.World, scene.Who, scene.Direct("anvil"), null)
    );

    Assert.Equal(["first"], asked);
  }

  // Fails when Verb ignores its held predicate, or the handlers of one id lose their order.
  [Fact]
  public void The_handlers_of_one_id_are_asked_in_order() {
    using var scene = new Scene();
    var asked = new List<string>();
    var router = new ControlRouter()
      .Verb(
        "anvil",
        held => held != null,
        _ => Note(asked, "held", ClickAnswer.Taken)
      )
      .Verb("anvil", _ => Note(asked, "on", ClickAnswer.Taken))
      .Verb("anvil", _ => Note(asked, "late", ClickAnswer.Taken));

    router.Route(scene.World, scene.Who, scene.Direct("anvil"), null);
    scene.Player.Hold(scene.Die);
    router.Route(scene.World, scene.Who, scene.Direct("anvil"), null);

    Assert.Equal(["on", "held"], asked);
  }

  // Fails when Body does not replace an earlier body handler.
  [Fact]
  public void Body_takes_a_body_hit() {
    using var scene = new Scene();
    var asked = new List<string>();
    var seen = new List<StructureClick>();
    var router = new ControlRouter()
      .Body(_ => Note(asked, "old", ClickAnswer.Taken))
      .Body(c => Take(seen, c));

    Assert.True(router.Route(scene.World, scene.Who, scene.Direct(null), null));

    Assert.Empty(asked);
    Assert.Null(Assert.Single(seen).Id);
  }

  // Fails when a refusal answers false, loses its arguments, or is sent from the client.
  [Theory]
  [InlineData("anvil")]
  [InlineData(null)]
  public void A_routed_refusal_sends_its_line_from_the_server(string? id) {
    using var scene = new Scene();
    var router = new ControlRouter()
      .Verb("anvil", _ => ClickAnswer.Refused("test-refused", "ore"))
      .Body(_ => ClickAnswer.Refused("test-refused", "ore"));
    IBlockAccessor blocks = scene.World.BlockAccessor;
    IWorldAccessor client = Substitute.For<IWorldAccessor>();
    client.Side.Returns(EnumAppSide.Client);
    client.BlockAccessor.Returns(blocks);

    Assert.True(router.Route(client, scene.Who, scene.Direct(id), null));
    Assert.True(router.Route(scene.World, scene.Who, scene.Direct(id), null));

    scene
      .Player.ServerPlayer!.Received(1)
      .SendIngameError(
        "test-refused",
        null,
        Arg.Is<object[]>(a => a.Length == 1 && (string)a[0] == "ore")
      );
  }

  private static ClickAnswer Take(
    List<StructureClick> seen,
    StructureClick click
  ) {
    seen.Add(click);
    return ClickAnswer.Taken;
  }

  private static ClickAnswer Note(
    List<string> asked,
    string verb,
    ClickAnswer answer
  ) {
    asked.Add(verb);
    return answer;
  }

  #endregion

  #region Fixture

  private sealed class Scene : System.IDisposable {
    public readonly TestWorld TestWorld = new();
    public readonly TestPlayer Player;
    public readonly RoutedPrincipal Principal;
    public readonly Block PrincipalBlock;
    public readonly BlockEntity PrincipalEntity;
    public readonly BlockEntityStructureFiller FillerEntity;
    public readonly ItemStack Die = new(
      new Item { Code = new AssetLocation("test:die"), ItemId = 901 }
    );
    public readonly ItemStack Wrench = new(
      new Item { Code = new AssetLocation("test:wrench"), ItemId = 902 }
    );

    public readonly ItemStack Brick = new(
      TestBlocks.Configure(new Block(), "test:brick", 51)
    );

    public Scene(
      bool withBody = true,
      bool takes = false,
      bool attaches = false
    ) {
      var router = new ControlRouter()
        .Verb("anvil", held => held == null, c => Ran(c, "anvil"))
        .Verb(
          "botdie",
          held => held?.Collectible.Code.Path == "die",
          c => Ran(c, "botdie")
        );
      if (withBody)
        router.Body(c => Ran(c, "body"));
      PrincipalBlock = TestBlocks.Configure(
        takes ? new TakingBlock(router)
          : attaches ? new AttachingBlock(router)
          : new RoutedBlock(router),
        "test:routed",
        50
      );
      PrincipalBlock.Attributes = new JsonObject(
        new JObject { ["controls"] = JArray.Parse(Controls) }
      );
      var entity = new RoutedPrincipal();
      Principal = entity;
      PrincipalEntity = entity;
      ((RoutedBlock)PrincipalBlock).Target = entity;
      TestWorld.Place(PrincipalPos, PrincipalBlock, entity);
      TestWorld.PlaceFiller(CellPos, null, PrincipalPos);
      FillerEntity = (BlockEntityStructureFiller)
        TestWorld.GetBlockEntity(CellPos)!;
      Player = TestWorld.Player();
    }

    public IWorldAccessor World => TestWorld.World;
    public IPlayer Who => Player.Player;
    public BlockStructureFiller Filler => TestWorld.Filler;

    public BlockSelection Selection(string? id, BlockFacing? face = null) =>
      new() {
        Position = CellPos.Copy(),
        Face = face ?? BlockFacing.UP,
        SelectionBoxId = id,
      };

    public BlockSelection Direct(string? id) {
      BlockSelection selection = Selection(id);
      selection.Position = PrincipalPos.Copy();
      return selection;
    }

    public bool Start(string? id, BlockFacing? face = null) =>
      Filler.OnBlockInteractStart(World, Who, Selection(id, face));

    public ControlHit Looked() =>
      ControlHit.LookedAt(PrincipalBlock, World, PrincipalPos, Who);

    private ClickAnswer Ran(StructureClick click, string verb) {
      Principal.Ran = verb;
      return ClickAnswer.Taken;
    }

    public void Dispose() => TestWorld.Dispose();
  }

  private class RoutedBlock(ControlRouter router)
    : Block,
      IFillerInteractionTarget {
    public RoutedPrincipal? Target;

    public bool OnFillerInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) {
      Target!.StartSelection = principalSel;
      Target.StartCell = clickedCell;
      return router.Route(world, byPlayer, principalSel, clickedCell);
    }

    public bool OnFillerInteractStep(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) {
      Target!.StepSelection = principalSel;
      return true;
    }

    public void OnFillerInteractStop(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection principalSel,
      BlockPos clickedCell
    ) => Target!.StopSelection = principalSel;

    public override bool OnBlockInteractCancel(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      EnumItemUseCancelReason cancelReason
    ) {
      Target!.CancelSelection = blockSel;
      Target.CancelReason = cancelReason;
      return false;
    }

    public WorldInteraction[] GetFillerInteractionHelp(
      IWorldAccessor world,
      BlockSelection principalSel,
      IPlayer forPlayer,
      BlockPos clickedCell
    ) {
      Target!.HelpSelection = principalSel;
      return [];
    }
  }

  private sealed class TakingBlock(ControlRouter router)
    : RoutedBlock(router),
      IFillerInteractionTarget {
    public bool TakesHeldBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockPos clickedCell
    ) => true;
  }

  private sealed class AttachingBlock(ControlRouter router)
    : RoutedBlock(router),
      IFillerInteractionTarget {
    public bool AttachesHeldBlock(
      IWorldAccessor world,
      Block held,
      BlockPos principal,
      BlockPos clickedCell,
      BlockFacing face
    ) => held.Code.Path == "brick" && face == BlockFacing.UP;
  }

  private sealed class RoutedPrincipal : BlockEntity, IControlStates {
    public readonly Dictionary<string, ControlState> States = [];
    public BlockSelection? StartSelection;
    public BlockPos? StartCell;
    public BlockSelection? StepSelection;
    public BlockSelection? StopSelection;
    public BlockSelection? HelpSelection;
    public BlockSelection? CancelSelection;
    public EnumItemUseCancelReason? CancelReason;
    public string? Ran;

    public ControlState? StateOf(string controlId) =>
      States.TryGetValue(controlId, out ControlState state) ? state : null;
  }

  #endregion
}
