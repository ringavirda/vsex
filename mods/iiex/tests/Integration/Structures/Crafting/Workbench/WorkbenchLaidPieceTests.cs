using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A blank too large for the vice is laid on the bench top by a right-click, worked there and taken
/// back; the grid and the vice take nothing while it lies, and the bench claims the cells above its top for the
/// piece's selection box. A second locale echoes its arguments, so the lines the player reads can be checked.</summary>
[Collection(LangCollection.Name)]
public class WorkbenchLaidPieceTests
  : IClassFixture<WorkbenchSequenceTests.BenchWorld>,
    IDisposable {
  private const string Locale = "xx";
  private const string Helve = "iiex:cast-bellyhelve-helve";
  private const string Standard = "iiex:cast-bellyhelve-standard";
  private const string TakeoffStandard = "iiex:cast-takeoff-standard";
  private const string PitWheel = "iiex:cast-takeoff-pitwheel";
  private const string RoughBody = "iiex:castanvil-rough";
  private const string BareAnvil = "iiex:castanvil-bare";

  private readonly WorkbenchSequenceTests.BenchWorld _shared;

  public WorkbenchLaidPieceTests(WorkbenchSequenceTests.BenchWorld shared) {
    _shared = shared;
    BenchShapes.Install();
    TestLang.Init();
    var svc = Substitute.For<ITranslationService>();
    svc.LanguageCode.Returns(Locale);
    svc.Get(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci =>
        string.Join("|", ci.Arg<object[]>().Prepend(ci.Arg<string>()))
      );
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>()).Returns(true);
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>())
      .Returns(true);
    Lang.AvailableLanguages[Locale] = svc;
  }

  public void Dispose() => Lang.AvailableLanguages.Remove(Locale);

  private sealed record Placed(
    BlockEntityWorkbench Bench,
    BlockWorkbench Block,
    TestPlayer Player
  );

  private ItemStack Stack(string code, int count = 1) =>
    new(_shared.World.World.GetItem(new AssetLocation(code)), count);

  private Placed Bench(string side = "n", bool vice = true) {
    TestWorld world = _shared.World;
    var pos = new BlockPos(2, 1, 2);
    for (int x = -4; x <= 4; x++)
      for (int y = 0; y <= 3; y++)
        for (int z = -4; z <= 4; z++) {
          var cell = pos.AddCopy(x, y, z);
          world.World.BlockAccessor.RemoveBlockEntity(cell);
          world.World.BlockAccessor.SetBlock(0, cell);
        }
    var block = (BlockWorkbench)
      world.World.GetBlock(
        new AssetLocation($"iiex:crafting-workbench-{side}")
      );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    world.Place(pos, block, bench);
    world.Initialize(bench);
    foreach (
      string tool in new[]
      {
        "game:hammer-copper",
        "game:chisel-iron",
        "iiex:file-iron",
        "iiex:calipers-iron",
        "iiex:handdrill-iron",
      }
    )
      world.World.GetItem(new AssetLocation(tool)).Durability = 100;
    RccFake.Complete(bench);
    if (!vice)
      TopPaidOnly(bench);
    TestPlayer player = TestPlayer.Create(world);
    player.ServerPlayer!.LanguageCode.Returns(Locale);
    return new Placed(bench, block, player);
  }

  // The top paid and the vice not: three stages, the second completed.
  private static void TopPaidOnly(BlockEntityWorkbench bench) =>
    RccFake.Plant(bench, 1, 3);

  private static string[] Lines(Placed p) =>
    [
      .. p
        .Player.ServerPlayer!.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
          && (string)c.GetArguments()[0]! == BlockEntityWorkbench.StepLineCode
        )
        .Select(c => (string)c.GetArguments()[1]!),
    ];

  // A right-click on the bench body, with the given selection box id (null for the top).
  private bool Click(Placed p, string? box = null) {
    var sel = new BlockSelection {
      Position = p.Bench.Pos.Copy(),
      SelectionBoxId = box,
    };
    return p.Block.OnBlockInteractStart(
      _shared.World.World,
      p.Player.Player,
      sel
    );
  }

  private bool Lay(Placed p, string blank) {
    p.Player.Hold(Stack(blank));
    return Click(p);
  }

  private void Work(Placed p, string tool, string? offhand, float seconds) {
    ItemStack? held = offhand == null ? null : Stack(offhand);
    if (held != null)
      held.StackSize = held.Collectible.Durability > 0 ? 1 : 2;
    p.Player.HoldOffHand(held);
    p.Player.Interact(p.Bench.Pos, Stack(tool), seconds: seconds);
    p.Player.Hold(null);
  }

  private void Hits(Placed p, string tool, string? offhand, int hits) =>
    Work(p, tool, offhand, WorkbenchViceTests.Hits(tool, hits));

  private string? Made(Placed p) =>
    p
      .Bench.Inventory[BlockEntityWorkbench.OutputSlot]
      .Itemstack?.Collectible.Code.ToString();

  private void WorkHelve(Placed p) {
    Hits(p, "iiex:file-iron", null, 5);
    Work(p, "iiex:calipers-iron", null, 1.2f);
    Hits(p, "game:chisel-iron", "game:hammer-copper", 9);
    Hits(p, "iiex:file-iron", null, 3);
  }

  private BlockPos Cell(Placed p, int x, int y, int z) {
    Vec3i at = ExOrientation.RotateOffset(
      new Vec3i(x, y, z),
      p.Block.StructureAngle
    );
    return p.Bench.Pos.AddCopy(at.X, at.Y, at.Z);
  }

  private bool Claimed(Placed p, BlockPos cell) =>
    _shared.World.World.BlockAccessor.GetBlock(cell).Id
    == _shared.World.World.GetBlock(StructureFillers.FillerCode).Id;

  private void Block(BlockPos cell) =>
    _shared.World.Place(
      cell,
      TestBlocks.Configure(new Block(), "game:rock-granite", 200)
    );

  private static string Boxes(Cuboidf[]? boxes) =>
    string.Join(
      ";",
      (boxes ?? []).Select(b =>
        string.Join(
          ",",
          new[] { b.X1, b.Y1, b.Z1, b.X2, b.Y2, b.Z2 }.Select(v =>
            MathF.Round(v, 2)
          )
        )
      )
    );

  // Fails when the helve is laid with the grid holding an item (the grid refusal off): it is taken from the hand,
  // or the player is told nothing.
  [Fact]
  public void The_helve_is_refused_with_a_grid_item() {
    Placed p = Bench();
    p.Bench.GridSlotArray[3].Itemstack = Stack("game:rod-iron");

    Assert.True(Lay(p, Helve));

    Assert.False(p.Bench.TopLaid);
    Assert.False(p.Player.ActiveSlot.Empty);
    Assert.StartsWith("iiex:workbench-top-grid", Assert.Single(Lines(p)));
  }

  // Fails when a diagram in its slot no longer keeps a top piece off (the diagram refusal off).
  [Fact]
  public void The_helve_is_refused_with_a_diagram_laid() {
    Placed p = Bench();
    p.Bench.Inventory[BlockEntityWorkbench.DiagramSlot].Itemstack = Stack(
      "iiex:diagram-molten-canal"
    );

    Lay(p, Helve);

    Assert.False(p.Bench.TopLaid);
    Assert.StartsWith("iiex:workbench-top-diagram", Assert.Single(Lines(p)));
  }

  // Fails when a blank in the jaws no longer keeps a top piece off (the vice-loaded refusal off).
  [Fact]
  public void The_helve_is_refused_with_a_blank_in_the_vice() {
    Placed p = Bench();
    p.Bench.SetViceOpen(true);
    p.Player.Hold(Stack("game:rod-iron"));
    Assert.True(Click(p, BlockWorkbench.ViceControl));
    Assert.True(p.Bench.ViceLoaded);

    Lay(p, Helve);

    Assert.False(p.Bench.TopLaid);
    Assert.StartsWith("iiex:workbench-top-loaded", Assert.Single(Lines(p)));
  }

  // Fails when the room check passes a blocked cell past either end of the bench: the helve overhangs a
  // granite block, one test per end.
  [Theory]
  [InlineData(-1)]
  [InlineData(2)]
  public void The_helve_is_refused_with_an_end_cell_blocked(int end) {
    Placed p = Bench();
    BlockPos cell = Cell(p, end, 1, 0);
    Block(cell);

    Lay(p, Helve);

    Assert.False(p.Bench.TopLaid);
    Assert.StartsWith("iiex:workbench-top-room", Assert.Single(Lines(p)));
    Assert.False(Claimed(p, Cell(p, 1, 1, 0)));
  }

  // Fails when a piece is laid into a cell of another player's claim.
  [Fact]
  public void The_helve_is_refused_with_an_end_cell_in_a_claim() {
    Placed p = Bench();
    BlockPos cell = Cell(p, 2, 1, 0);
    EnumWorldAccessResponse access = EnumWorldAccessResponse.LandClaimed;
    _shared
      .World.World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Is<BlockPos>(at => at.Equals(cell)),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(_ => access);

    Lay(p, Helve);
    // The world is shared with the other tests of the class.
    access = EnumWorldAccessResponse.Granted;

    Assert.False(p.Bench.TopLaid);
    Assert.StartsWith("iiex:workbench-top-room", Assert.Single(Lines(p)));
  }

  // Fails when a cell above the far half that holds a block still lets the piece lie: its box would rise into
  // a cell the bench cannot claim.
  [Fact]
  public void The_helve_is_refused_with_the_cell_above_the_far_half_blocked() {
    Placed p = Bench();
    Block(Cell(p, 1, 1, 0));

    Lay(p, Helve);

    Assert.False(p.Bench.TopLaid);
    Assert.StartsWith("iiex:workbench-top-room", Assert.Single(Lines(p)));
  }

  // Fails when the standard, which stays inside the slab, is refused for a blocked cell past the ends: only the
  // cells its box enters count.
  [Fact]
  public void A_piece_inside_the_slab_does_not_need_the_end_cells() {
    Placed p = Bench();
    Block(Cell(p, -1, 1, 0));
    Block(Cell(p, 2, 1, 0));

    Lay(p, Standard);

    Assert.True(p.Bench.TopLaid);
  }

  // Fails when a long piece claims the cells above the top over an entity standing in one.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_helve_is_not_laid_over_an_entity(bool animal) {
    Placed p = Bench();
    BlockPos above = Cell(p, 1, 1, 0);
    Action leave = StandingEntity.In(_shared.World, above, animal);

    Lay(p, Helve);

    Assert.False(p.Bench.TopLaid);
    Assert.False(Claimed(p, above));
    Assert.Equal(1, p.Player.ActiveSlot.StackSize);
    Assert.Contains(
      "game:placefailure-entityintersecting",
      Assert.Single(Lines(p))
    );

    leave();
    Click(p);

    Assert.True(p.Bench.TopLaid);
    Assert.True(Claimed(p, above));
    Assert.True(p.Player.ActiveSlot.Empty);
  }

  // Fails when the laid blank is not held by the bench: left in hand, not in the vice slot, or the bench
  // claims no cell above its top.
  [Fact]
  public void The_helve_is_laid_and_the_bench_claims_the_cells_above_its_top() {
    Placed p = Bench();

    Assert.True(Lay(p, Helve));

    Assert.True(p.Bench.TopLaid);
    Assert.True(p.Player.ActiveSlot.Empty);
    Assert.Equal(
      "iiex:cast-bellyhelve-helve",
      p.Bench.Inventory[BlockEntityWorkbench.ViceSlot]
        .Itemstack.Collectible.Code.ToString()
    );
    Assert.Empty(Lines(p));
    Assert.True(Claimed(p, Cell(p, 1, 1, 0)));
  }

  // Fails when the bench does not index the cells its piece reaches over as it lays it and takes it back, so
  // the part of the piece over a claimed or free cell is hit only where the ray crosses the jaw cell.
  [Fact]
  public void The_piece_is_indexed_over_the_cells_above_the_top_while_it_lies() {
    Placed p = Bench();
    BlockPos above = Cell(p, 1, 1, 0);

    Lay(p, Helve);
    bool laid = FreeCellReach.OwnersOf(above).Any(o => o.Equals(p.Bench.Pos));
    p.Player.Hold(null);
    Click(p);
    bool taken = FreeCellReach.OwnersOf(above).Any(o => o.Equals(p.Bench.Pos));

    Assert.True(laid);
    Assert.False(p.Bench.TopLaid);
    Assert.False(taken);
  }

  // Fails when ClaimPiece places a filler over a cell that holds a solid block: the granite above the far half
  // is replaced, and the free cell beside it is the only one that may be claimed.
  [Fact]
  public void A_claim_leaves_a_solid_block_above_the_top_alone() {
    Placed p = Bench(vice: false);
    BlockPos solid = Cell(p, 1, 1, 0);
    Block(solid);
    Block granite = _shared.World.World.BlockAccessor.GetBlock(solid);

    p.Block.ClaimPiece(
      _shared.World.World,
      p.Bench.Pos,
      new Cuboidf(0f, 1f, 0f, 2f, 1.44f, 1f)
    );

    Assert.Same(granite, _shared.World.World.BlockAccessor.GetBlock(solid));
    Assert.True(Claimed(p, Cell(p, 0, 1, 0)));
  }

  // Fails when the vice's jaw follows a piece that lies on the top: the helve is 7.08 thick, so the leg would stand
  // open to it.
  [Fact]
  public void The_vice_stays_shut_while_a_top_piece_lies() {
    Placed p = Bench();

    Assert.True(Lay(p, Helve));

    Assert.True(p.Bench.TopLaid);
    Assert.Equal(0f, p.Bench.ViceJaw);
  }

  // Fails when the cast anvil's body is not laid by a right-click as the helve is (its route declaring the vice as
  // its place, which puts it in the jaws or leaves it in the hand), or the piece lying there is not the rough casting.
  [Fact]
  public void The_cast_anvil_body_is_laid_on_the_top() {
    Placed p = Bench();

    Assert.True(Lay(p, RoughBody));

    Assert.True(p.Bench.TopLaid);
    Assert.True(p.Player.ActiveSlot.Empty);
    Assert.Equal(
      RoughBody,
      p.Bench.Inventory[BlockEntityWorkbench.ViceSlot]
        .Itemstack.Collectible.Code.ToString()
    );
  }

  // Fails when the rough body's route loses its file (the body is then planed after the chisel's hits) or its
  // chisel (the file alone planes it), or the unfaced block is not left in the output slot on the top.
  [Fact]
  public void The_rough_body_is_planed_on_the_top_with_chisel_then_file() {
    Placed p = Bench();
    Lay(p, RoughBody);

    Hits(p, "game:chisel-iron", "game:hammer-copper", 12);
    Assert.False(p.Bench.PieceInVice);
    Hits(p, "iiex:file-iron", null, 8);

    Assert.True(p.Bench.PieceInVice);
    Assert.True(p.Bench.TopLaid);
    Assert.Equal(BareAnvil, Made(p));
  }

  // Fails when a grid recipe still makes the unfaced block, so the grid crafts what the top
  // now works.
  [Theory]
  [InlineData(RoughBody)]
  public void The_grid_cannot_craft_the_cast_anvil_body(string body) {
    Placed p = Bench();
    p.Bench.GridSlotArray[0].Itemstack = Stack(body);

    Assert.Null(p.Bench.LaidRecipe(p.Player.Player));
    Assert.All(
      _shared.World.World.GridRecipes.Where(r =>
        r.Output.Code.Path is "castanvil-bare"
      ),
      r => Assert.NotNull(ViceRoutes.Sequence(r.Name?.ToString()))
    );
  }

  // Fails when the grid still takes an item while the piece lies (the slot predicate off), or takes it again
  // after the piece is taken.
  [Fact]
  public void The_grid_takes_nothing_while_a_top_piece_lies() {
    Placed p = Bench();
    ItemSlot slot = p.Bench.Inventory[0];
    ItemStack rod = Stack("game:rod-iron");
    Assert.True(slot.CanHold(new DummySlot(rod)));

    Lay(p, Helve);
    Assert.False(slot.CanHold(new DummySlot(rod)));

    p.Player.Hold(null);
    Click(p);
    Assert.True(slot.CanHold(new DummySlot(rod)));
  }

  // Fails when the diagram slot still takes a diagram while the piece lies (its slot left out of the lock), or
  // takes none after the piece is taken.
  [Fact]
  public void The_diagram_slot_takes_nothing_while_a_top_piece_lies() {
    Placed p = Bench();
    ItemSlot slot = p.Bench.Inventory[BlockEntityWorkbench.DiagramSlot];
    ItemStack diagram = Stack("iiex:diagram-molten-canal");
    Assert.True(slot.CanHold(new DummySlot(diagram)));

    Lay(p, Helve);
    Assert.False(slot.CanHold(new DummySlot(diagram)));

    p.Player.Hold(null);
    Click(p);
    Assert.True(slot.CanHold(new DummySlot(diagram)));
  }

  // Fails when the vice slot still takes an item while the piece lies (its slot left out of the lock), or takes
  // none after the piece is taken.
  [Fact]
  public void The_vice_slot_takes_nothing_while_a_top_piece_lies() {
    Placed p = Bench();
    ItemSlot slot = p.Bench.Inventory[BlockEntityWorkbench.ViceSlot];
    ItemStack rod = Stack("game:rod-iron");
    Assert.True(slot.CanHold(new DummySlot(rod)));

    Lay(p, Helve);
    Assert.False(
      p.Bench.Inventory[BlockEntityWorkbench.ViceSlot]
        .CanHold(new DummySlot(rod))
    );

    p.Player.Hold(null);
    Click(p);
    Assert.True(slot.CanHold(new DummySlot(rod)));
  }

  // Fails when the part taken from the output slot leaves the top laid (the clearing on a modified slot off).
  [Fact]
  public void The_part_taken_through_the_window_frees_the_top() {
    Placed p = Bench();
    Lay(p, Helve);
    WorkHelve(p);
    Assert.True(p.Bench.PieceInVice);

    foreach (
      int index in new[]
      {
        BlockEntityWorkbench.OutputSlot,
        BlockEntityWorkbench.BitsSlot,
        BlockEntityWorkbench.ScaleSlot,
      }
    ) {
      ItemSlot slot = p.Bench.Inventory[index];
      slot.Itemstack = null;
      slot.MarkDirty();
    }

    Assert.False(p.Bench.PieceInVice);
    Assert.False(p.Bench.TopLaid);
    Assert.False(Claimed(p, Cell(p, 0, 1, 0)));
    Assert.False(Claimed(p, Cell(p, 1, 1, 0)));
  }

  // Fails when a cut on a piece laid on a top with no vice sheds no heap, or the heap lies at the vice's cell.
  [Fact]
  public void A_cut_on_a_laid_piece_heaps_chips_at_the_tops_cell_without_a_vice() {
    Placed p = Bench(vice: false);
    Lay(p, Helve);
    Assert.False(p.Bench.ViceFitted);
    Assert.Null(p.Bench.ChipPile());

    Hits(p, "iiex:file-iron", null, 5);

    BenchDrawing.Laying heap = Assert.NotNull(p.Bench.ChipPile());
    Assert.Equal(
      "iiex:metalbit-castiron",
      heap.Stack.Collectible.Code.ToString()
    );
    Assert.Equal(BenchDrawing.TopChipCell, heap.Cell);
    Assert.Equal(1, heap.Step);
  }

  // Fails when the vice is fitted under a laid piece (the refusal off): it is taken from the hand and the cell
  // keeps the piece's box.
  [Fact]
  public void The_vice_is_not_fitted_under_a_laid_piece() {
    Placed p = Bench(vice: false);
    Lay(p, Helve);

    p.Player.Hold(Stack($"iiex:{ViceItemDefinitions.LegViceCode}"));
    Assert.True(Click(p, BlockWorkbench.ViceControl));

    Assert.False(p.Bench.ViceFitted);
    Assert.StartsWith("iiex:workbench-top-vicefit", Assert.Single(Lines(p)));
    Assert.Equal(
      ViceItemDefinitions.LegViceCode,
      p.Player.ActiveSlot.Itemstack.Collectible.Code.Path
    );
  }

  // Fails when the help offers the plain click to open the window or no take-back line while a finished part lies.
  [Fact]
  public void The_help_of_a_laid_piece_takes_the_shift_key_and_offers_the_take_back() {
    Placed p = Bench();
    Lay(p, Helve);
    WorkHelve(p);
    Assert.True(p.Bench.TopLaid);
    Assert.Null(p.Bench.StepHelp(p.Player.Player));
    ReflectionHelpers.SetField(p.Block, "api", _shared.World.Api);
    var sel = new BlockSelection { Position = p.Bench.Pos.Copy() };
    IPlayer viewer = p.Player.Player;
    viewer.CurrentBlockSelection.Returns(sel);

    WorldInteraction[] help = p.Block.GetPlacedBlockInteractionHelp(
      _shared.World.World,
      sel,
      viewer
    );

    WorldInteraction open = Assert.Single(
      help,
      wi => wi.ActionLangCode == "iiex:blockhelp-workbench-open"
    );
    Assert.Equal("shift", open.HotKeyCode);
    WorldInteraction back = Assert.Single(
      help,
      wi => wi.ActionLangCode == "iiex:blockhelp-workbench-takeback"
    );
    Assert.Null(back.HotKeyCode);
  }

  // Fails when the vice seats a blank beside a top piece (AtVice's TopLaid guard removed), or its click on the vice
  // takes the piece instead of leaving it.
  [Fact]
  public void The_vice_takes_no_blank_while_a_top_piece_lies() {
    Placed p = Bench();
    Lay(p, Helve);

    p.Bench.SetViceOpen(true);
    p.Player.Hold(Stack("game:rod-iron"));
    Click(p, BlockWorkbench.ViceControl);

    Assert.Equal(
      "iiex:cast-bellyhelve-helve",
      p.Bench.Inventory[BlockEntityWorkbench.ViceSlot]
        .Itemstack.Collectible.Code.ToString()
    );
    Assert.Equal(
      "game:rod-iron",
      p.Player.ActiveSlot.Itemstack.Collectible.Code.ToString()
    );

    p.Player.Hold(null);
    Click(p, BlockWorkbench.ViceControl);
    Assert.True(p.Bench.TopLaid);
  }

  // Fails when Seat takes a top blank itself, which the vice then holds.
  [Fact]
  public void Seat_refuses_a_top_blank() {
    Placed p = Bench();
    p.Player.Hold(Stack(Helve));

    Assert.False(p.Bench.Seat(p.Player.Player));
    Assert.True(p.Bench.Inventory[BlockEntityWorkbench.ViceSlot].Empty);
  }

  // Fails when a click on the vice with a top blank in hand does not say where it goes, or seats it.
  [Fact]
  public void A_click_on_the_vice_with_a_top_blank_says_where_it_goes() {
    Placed p = Bench();
    p.Player.Hold(Stack(Helve));

    Assert.True(Click(p, BlockWorkbench.ViceControl));

    Assert.False(p.Bench.TopLaid);
    Assert.True(p.Bench.Inventory[BlockEntityWorkbench.ViceSlot].Empty);
    Assert.StartsWith("iiex:workbench-top-notvice", Assert.Single(Lines(p)));
  }

  // Fails when a roll in hand on the vice toggles the jaws instead of saying it lies on the bench top.
  [Fact]
  public void A_click_on_the_vice_with_a_roll_says_it_lies_on_the_top() {
    Placed p = Bench();
    p.Player.Hold(Stack("iiex:roll-flat-top"));
    bool open = p.Bench.ViceOpen;

    Assert.True(Click(p, BlockWorkbench.ViceControl));

    Assert.Equal(open, p.Bench.ViceOpen);
    Assert.StartsWith("iiex:workbench-top-roll", Assert.Single(Lines(p)));
  }

  // Fails when a bench with no vice cannot take a top piece: the top alone is enough.
  [Fact]
  public void A_bench_without_the_vice_takes_a_top_piece() {
    Placed p = Bench(vice: false);
    Assert.False(p.Bench.ViceFitted);

    Assert.True(Lay(p, Helve));

    Assert.True(p.Bench.TopLaid);
    Assert.True(Claimed(p, Cell(p, 0, 1, 0)));
    Assert.True(Claimed(p, Cell(p, 1, 1, 0)));
  }

  // Fails when the claimed cells' boxes are not cut from the piece: the helve fills both cells across, the
  // standard (21 long, 3 thick, 3 tall) starts 6 voxels in on the near cell and ends 11 in on the far one.
  [Fact]
  public void The_boxes_follow_each_piece() {
    Placed helve = Bench(vice: false);
    Lay(helve, Helve);
    Cuboidf[]? helveNear = Boxes(helve, 0);
    Cuboidf[]? helveFar = Boxes(helve, 1);
    Placed standard = Bench(vice: false);
    Lay(standard, Standard);

    Assert.Equal("0,0,0,1,0.44,1", Boxes(helveNear));
    Assert.Equal("0,0,0,1,0.44,1", Boxes(helveFar));
    Assert.Equal("0.38,0,0,1,0.19,1", Boxes(Boxes(standard, 0)));
    Assert.Equal("0,0,0,0.69,0.19,1", Boxes(Boxes(standard, 1)));
  }

  // Fails when the take-off's standard or pit wheel is no top piece (its route's place back at the vice), or its
  // boxes are not cut from the piece: the standard and the wheel fill different cells to different heights.
  [Fact]
  public void The_take_off_standard_and_pit_wheel_are_laid_on_the_top() {
    Placed standard = Bench(vice: false);
    Assert.True(Lay(standard, TakeoffStandard));
    Assert.True(standard.Bench.TopLaid);
    Assert.True(standard.Player.ActiveSlot.Empty);
    string standardNear = Boxes(Boxes(standard, 0));
    string standardFar = Boxes(Boxes(standard, 1));

    Placed wheel = Bench(vice: false);
    Assert.True(Lay(wheel, PitWheel));
    Assert.True(wheel.Bench.TopLaid);

    Assert.Equal("0.03,0,0,1,0.19,1", standardNear);
    Assert.Equal("0,0,0,1,0.19,1", standardFar);
    Assert.Equal("0.35,0,0,1,0.22,1", Boxes(Boxes(wheel, 0)));
    Assert.Equal("0,0,0,0.71,0.22,1", Boxes(Boxes(wheel, 1)));
  }

  // Fails when the standard's route asks for more than its file (a chisel or a drill step restored), so the file alone
  // no longer finishes it on the top, or the route's part is another casting's.
  [Fact]
  public void Takeoff_standard_files_its_bearing_faces_only() {
    Placed p = Bench();
    Lay(p, TakeoffStandard);

    Work(p, "iiex:file-iron", null, 2.2f);

    Assert.Equal("iiex:takeoff-standard", Made(p));
  }

  // Fails when the pit wheel's route loses its keyway (the file) or its bore (the drill), or is not drill then file on
  // the top, or ends as the standard.
  [Fact]
  public void Pit_wheel_bores_and_keys_its_eye() {
    Placed bored = Bench();
    Lay(bored, PitWheel);
    Work(bored, "iiex:handdrill-iron", null, 6.2f);

    Placed keyed = Bench();
    Lay(keyed, PitWheel);
    Work(keyed, "iiex:handdrill-iron", null, 6.2f);
    Work(keyed, "iiex:file-iron", null, 2.2f);

    Assert.Null(Made(bored));
    Assert.Equal("iiex:takeoff-pitwheel", Made(keyed));
  }

  private Cuboidf[]? Boxes(Placed p, int x) =>
    (
      _shared.World.World.BlockAccessor.GetBlockEntity(Cell(p, x, 1, 0))
      as BlockEntityStructureFiller
    )?.CollisionBoxes;

  // Fails when the boxes are not turned with the bench: the east-facing helve's far cell is one cell east.
  [Fact]
  public void The_cells_turn_with_the_bench() {
    Placed p = Bench("e");

    Assert.True(Lay(p, Helve));

    BlockPos north = p.Bench.Pos.AddCopy(1, 1, 0);
    Assert.NotEqual(Cell(p, 1, 1, 0), north);
    Assert.True(Claimed(p, Cell(p, 1, 1, 0)));
    Assert.False(Claimed(p, north));
  }

  // Fails when the steps are not the route's own, or the finished part's box is not cut again: the helve's
  // blank is 53 long, its worked part is another size.
  [Fact]
  public void The_helve_is_worked_on_the_top_and_its_part_is_boxed_afresh() {
    Placed p = Bench();
    Lay(p, Helve);
    string blank = Boxes(Boxes(p, 1));

    WorkHelve(p);

    Assert.True(p.Bench.PieceInVice);
    Assert.True(p.Bench.TopLaid);
    Assert.Equal(
      "iiex:bellyhelve-helve",
      p.Bench.Inventory[BlockEntityWorkbench.OutputSlot]
        .Itemstack.Collectible.Code.ToString()
    );
    Assert.NotEqual(blank, Boxes(Boxes(p, 1)));
  }

  // Fails when the empty hand does not take the worked part from the top, or the cells stay claimed after.
  [Fact]
  public void The_part_is_taken_and_the_cells_are_given_back() {
    Placed p = Bench();
    Lay(p, Helve);
    WorkHelve(p);

    p.Player.Hold(null);
    Assert.True(Click(p));

    Assert.False(p.Bench.TopLaid);
    Assert.False(p.Bench.PieceInVice);
    Assert.False(Claimed(p, Cell(p, 1, 1, 0)));
    Assert.False(Claimed(p, Cell(p, 0, 1, 0)));
    Assert.Contains(
      p.Player.Hotbar.Append(p.Player.ActiveSlot),
      s => s.Itemstack?.Collectible.Code.ToString() == "iiex:bellyhelve-helve"
    );
  }

  // Fails when the blank taken back is not returned, or goes back to its first step when laid again.
  [Fact]
  public void The_blank_taken_back_keeps_its_step() {
    Placed p = Bench();
    Lay(p, Helve);
    Hits(p, "iiex:file-iron", null, 5);
    Assert.Equal(1, p.Bench.SequenceStep);

    p.Player.Hold(null);
    Click(p);
    Assert.False(p.Bench.TopLaid);
    Assert.Equal(0, p.Bench.SequenceStep);
    Assert.False(Claimed(p, Cell(p, 1, 1, 0)));
    ItemStack back = p
      .Player.Hotbar.Append(p.Player.ActiveSlot)
      .First(s => s.Itemstack?.Collectible.Code.Path == "cast-bellyhelve-helve")
      .Itemstack;
    p.Player.Hold(back);
    Click(p);

    Assert.True(p.Bench.TopLaid);
    Assert.Equal(1, p.Bench.SequenceStep);
  }

  // Fails when breaking the bench keeps the piece, or leaves the claimed cells standing.
  [Fact]
  public void Breaking_the_bench_drops_the_piece_and_clears_the_cells() {
    Placed p = Bench();
    Lay(p, Helve);
    _shared.World.Drops.Clear();

    p.Bench.OnBlockBroken();
    p.Block.OnBlockRemoved(_shared.World.World, p.Bench.Pos);

    Assert.Contains(
      _shared.World.Drops,
      d => d.Collectible.Code.ToString() == "iiex:cast-bellyhelve-helve"
    );
    Assert.False(Claimed(p, Cell(p, 1, 1, 0)));
    Assert.False(Claimed(p, Cell(p, 0, 1, 0)));
  }

  // The helve on the top with its first step done and part of the second held.
  private (Placed Bench, int Step, float Within, string Route) HalfWorked() {
    Placed p = Bench();
    Lay(p, Helve);
    Hits(p, "iiex:file-iron", null, 5);
    Work(p, "iiex:calipers-iron", null, 0.6f);
    Assert.Equal(1, p.Bench.SequenceStep);
    Assert.True(p.Bench.StepWithin > 0f);
    string route = ViceRoutes.Key(p.Bench.SeatedRoute())!;
    _shared.World.Drops.Clear();
    return (p, p.Bench.SequenceStep, p.Bench.StepWithin, route);
  }

  private void DropsTheWork((Placed, int Step, float Within, string Route) w) {
    ItemStack piece = Assert.Single(
      _shared.World.Drops,
      d => d.Collectible.Code.ToString() == Helve
    );
    Assert.Equal(w.Step, piece.Attributes.GetInt(WorkProgress.StepKey));
    Assert.Equal(w.Within, piece.Attributes.GetFloat(WorkProgress.WithinKey));
    Assert.Equal(w.Route, piece.Attributes.GetString(WorkProgress.RouteKey));
  }

  // Each way of breaking fails when the entity's break leaves the run off the piece (mutant:
  // OnBlockBroken does not call KeepWork).
  [Fact]
  public void A_bench_a_player_breaks_drops_the_piece_as_worked() {
    var w = HalfWorked();

    w.Bench.Block.OnBlockBroken(
      _shared.World.World,
      w.Bench.Bench.Pos,
      w.Bench.Player.Player
    );

    DropsTheWork(w);
  }

  [Fact]
  public void A_bench_broken_by_no_player_drops_the_piece_as_worked() {
    var w = HalfWorked();

    _shared.World.World.BlockAccessor.BreakBlock(w.Bench.Bench.Pos, null);

    DropsTheWork(w);
  }

  [Fact]
  public void A_bench_blown_up_drops_the_piece_as_worked() {
    var w = HalfWorked();

    w.Bench.Block.OnBlockExploded(
      _shared.World.World,
      w.Bench.Bench.Pos,
      w.Bench.Bench.Pos,
      EnumBlastType.RockBlast,
      null
    );

    DropsTheWork(w);
  }

  [Fact]
  public void A_bench_broken_at_a_claimed_cell_drops_the_piece_as_worked() {
    var w = HalfWorked();
    BlockPos cell = Cell(w.Bench, 1, 1, 0);
    Assert.True(Claimed(w.Bench, cell));

    _shared
      .World.World.BlockAccessor.GetBlock(cell)
      .OnBlockBroken(_shared.World.World, cell, w.Bench.Player.Player);

    DropsTheWork(w);
  }

  // Fails when the laid piece is not saved: a loaded bench forgets it lies on the top.
  [Fact]
  public void A_laid_piece_survives_save_and_load() {
    Placed p = Bench();
    Lay(p, Helve);
    var tree = new TreeAttribute();
    p.Bench.ToTreeAttributes(tree);

    var loaded = new BlockEntityWorkbench {
      Pos = p.Bench.Pos,
      Block = p.Bench.Block,
    };
    loaded.FromTreeAttributes(tree, _shared.World.World);

    Assert.True(loaded.TopLaid);
    Assert.Equal(
      "iiex:cast-bellyhelve-helve",
      loaded
        .Inventory[BlockEntityWorkbench.ViceSlot]
        .Itemstack.Collectible.Code.ToString()
    );
  }

  // Fails when the help of the route's step is not offered for a top piece, as it is for the vice's.
  [Fact]
  public void The_laid_piece_offers_its_steps_help() {
    Placed p = Bench();
    Lay(p, Helve);

    Assert.NotNull(p.Bench.StepHelp(p.Player.Player));
  }

  // Fails when a sneaking click lays the blank: it opens the window instead, as it does for the vice.
  [Fact]
  public void A_sneaking_click_does_not_lay_the_blank() {
    Placed p = Bench();
    p.Player.Hold(Stack(Helve));
    p.Player.Entity.Controls.ShiftKey = true;
    try {
      Click(p);
    } finally {
      p.Player.Entity.Controls.ShiftKey = false;
    }

    Assert.False(p.Bench.TopLaid);
  }

  // Fails when LaidBox draws the piece on other axes than Lay does: the 1 x 3 x 2 input is 3 along the bench, 2
  // across and 1 up.
  [Fact]
  public void The_laid_box_is_the_pieces_sides_sorted_along_across_and_up() {
    Cuboidf box = BenchDrawing.LaidBox(
      new Vec3f(0f, 0f, 0f),
      new Vec3f(1f, 3f, 2f)
    );

    Assert.Equal("-0.47,1,-0.5,2.53,2,1.5", Boxes([box]));
  }

  private List<(BlockPos Cell, BlockFacing Face)> PieceFaces(Placed p) {
    var faces = new List<(BlockPos, BlockFacing)>();
    IBlockAccessor blocks = _shared.World.World.BlockAccessor;
    blocks.WalkBlocks(
      p.Bench.Pos.AddCopy(-2, -1, -2),
      p.Bench.Pos.AddCopy(2, 2, 2),
      (block, x, y, z) => {
        var cell = new BlockPos(x, y, z);
        if (
          block.Id != 0
          && (block.GetSelectionBoxes(blocks, cell) ?? [])
            .OfType<CuboidfWithId>()
            .Any(b => b.Id == BlockEntityWorkbench.PieceControl)
        )
          faces.AddRange(BlockFacing.ALLFACES.Select(f => (cell, f)));
      }
    );
    return faces;
  }

  // Fails when a part the bench keeps as the blank of its next route has no box, or a side of its box an empty hand
  // does not take it by.
  [Theory]
  [InlineData("game:rod-iron", "iiex:turnedrod-iron")]
  [InlineData(
    "iiex:cast-rollingmill-standard",
    "iiex:shaped-rollingmill-standard"
  )]
  public void A_kept_part_is_taken_by_any_side_of_its_box(
    string blank,
    string part
  ) {
    Placed Kept() {
      Placed p = Bench();
      p.Player.Hold(Stack(blank));
      Assert.True(
        Click(
          p,
          p.Bench.LaysOnTop(Stack(blank)) ? null : BlockWorkbench.ViceControl
        )
      );
      foreach (
        CraftStep step in ViceRoutes.Sequence(p.Bench.SeatedRoute())!.Steps
      )
        Work(
          p,
          step.Tool!.Replace("hammer-*", "hammer-copper").Replace("*", "iron"),
          step.Offhand?.Replace("hammer-*", "hammer-copper"),
          step.Hits > 0
            ? WorkbenchViceTests.Hits(step.Tool!, step.Hits)
            : step.Seconds + 0.2f
        );
      Assert.False(p.Bench.PieceInVice);
      Assert.Equal(
        part,
        p.Bench.Inventory[BlockEntityWorkbench.ViceSlot]
          .Itemstack.Collectible.Code.ToString()
      );
      return p;
    }

    List<(BlockPos Cell, BlockFacing Face)> faces = PieceFaces(Kept());
    var left = new List<string>();
    foreach ((BlockPos cell, BlockFacing face) in faces) {
      Placed p = Kept();
      p.Player.UseControl(cell, BlockEntityWorkbench.PieceControl, face: face);
      if (
        p.Bench.ViceLoaded
        || !p.Player.Hotbar.Any(s =>
          s.Itemstack?.Collectible.Code.ToString() == part
        )
      )
        left.Add($"{cell.SubCopy(p.Bench.Pos)} {face.Code}");
    }

    Assert.NotEmpty(faces);
    Assert.True(left.Count == 0, string.Join("; ", left));
  }
}
