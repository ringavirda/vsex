using System.Linq;
using System.Text;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A filler cell moved with its structure by a world edit keeps its principal, and one whose principal is
/// another filler ends there.</summary>
public class FillerMoveTests {
  private static readonly BlockPos Cell = new(11, 5, 10);
  private static readonly BlockPos Principal = new(10, 5, 10);

  private static BlockEntityStructureFiller Reloaded(
    TestWorld world,
    BlockPos at
  ) {
    var tree = new TreeAttribute();
    world.GetBlockEntity(Cell)!.ToTreeAttributes(tree);
    tree.SetInt("posx", at.X);
    tree.SetInt("posy", at.Y);
    tree.SetInt("posz", at.Z);
    var moved = new BlockEntityStructureFiller { Block = world.Filler };
    moved.FromTreeAttributes(tree, world.World);
    return moved;
  }

  // The link of the cell to the principal, as Link spells it.
  private static readonly string[] Offset = ["ox=-1", "oy=0", "oz=0"];

  private static TreeAttribute Saved() {
    var tree = new TreeAttribute();
    tree.SetInt("posx", Cell.X);
    tree.SetInt("posy", Cell.Y);
    tree.SetInt("posz", Cell.Z);
    return tree;
  }

  // A cell's tree as a save without the offset holds it.
  private static TreeAttribute Old(BlockPos principal) {
    TreeAttribute tree = Saved();
    tree.SetInt("cx", principal.X);
    tree.SetInt("cy", principal.Y);
    tree.SetInt("cz", principal.Z);
    return tree;
  }

  private static BlockEntityStructureFiller Loaded(
    TestWorld world,
    TreeAttribute tree
  ) {
    var be = new BlockEntityStructureFiller { Block = world.Filler };
    be.FromTreeAttributes(tree, world.World);
    // Saving asks the principal's cell through the Api.
    be.Api = world.Api;
    return be;
  }

  private static string[] Link(TreeAttribute tree) =>
    [
      .. new[] { "cx", "cy", "cz", "ox", "oy", "oz" }
        .Where(tree.HasAttribute)
        .Select(key => $"{key}={tree.GetInt(key)}"),
    ];

  private static TestWorld WithPrincipal() {
    var world = new TestWorld();
    world.Place(
      Principal,
      TestBlocks.Configure(new Block(), "test:principal", 50)
    );
    return world;
  }

  // Fails when a moved cell keeps the absolute position it was saved with (mutant: the offset is not read).
  [Fact]
  public void A_cell_moved_with_its_structure_points_to_the_moved_principal() {
    TestWorld world = WithPrincipal().PlaceFiller(Cell, null, Principal);

    Assert.Equal(Principal, Reloaded(world, Cell).Principal);
    Assert.Equal(
      Principal.DownCopy(),
      Reloaded(world, Cell.DownCopy()).Principal
    );
  }

  // Fails when a cell saved before the offset was kept loses its principal, or keeps saving the absolute
  // position (mutants: cx, cy and cz are not read; they are written for every link).
  [Fact]
  public void A_cell_saved_without_an_offset_keeps_its_principal() {
    TestWorld world = WithPrincipal();

    BlockEntityStructureFiller loaded = Loaded(world, Old(Principal));
    var written = new TreeAttribute();
    loaded.ToTreeAttributes(written);

    Assert.Equal(Principal, loaded.Principal);
    Assert.Equal(Offset, Link(written));
  }

  // Fails when a link PlaceFillers made is saved only where the principal's cell reads as a block, as an
  // unloaded one does not (mutant: PlaceFillers leaves LinkIsRelative unset).
  [Fact]
  public void A_placed_link_is_saved_as_an_offset_while_the_principal_reads_as_air() {
    var world = new TestWorld();
    world.Register(world.Filler);
    var be = new BlockEntityStructureFiller();
    world.Place(Cell, world.Filler, be);

    StructureFillers.PlaceFillers(
      world.World,
      Principal,
      [new FillerCell(Cell, true, null)]
    );
    // Saving asks the principal's cell through the Api.
    world.Initialize(be);
    var written = new TreeAttribute();
    be.ToTreeAttributes(written);

    Assert.Equal(Offset, Link(written));
  }

  // Fails when a loaded offset is saved only where the principal's cell reads as a block, or is read only
  // beside cx, cy and cz (mutants: LinkIsRelative is not set on load; the offset is read after cx).
  [Fact]
  public void A_loaded_offset_is_saved_again_while_the_principal_reads_as_air() {
    var tree = Saved();
    tree.SetInt("ox", -1);
    tree.SetInt("oy", 0);
    tree.SetInt("oz", 0);

    BlockEntityStructureFiller loaded = Loaded(new TestWorld(), tree);
    var written = new TreeAttribute();
    loaded.ToTreeAttributes(written);

    Assert.Equal(Principal, loaded.Principal);
    Assert.Equal(Offset, Link(written));
  }

  // Fails when no principal is saved as (-1, -1, -1), or an older save's (-1, -1, -1) is read as a cell
  // (mutants: the sentinel is written; it is not recognised).
  [Fact]
  public void No_principal_saves_no_link() {
    BlockEntityStructureFiller loaded = Loaded(
      new TestWorld(),
      Old(new BlockPos(-1, -1, -1))
    );
    var written = new TreeAttribute();
    loaded.ToTreeAttributes(written);

    Assert.Null(loaded.Principal);
    Assert.Empty(Link(written));
  }

  // Fails when a cell whose old link names another filler saves that as its offset, so moving the structure back
  // no longer mends it (mutant: the offset is written for every link).
  [Fact]
  public void A_broken_old_link_keeps_only_its_absolute_position() {
    BlockPos other = Cell.DownCopy();
    TestWorld world = new TestWorld()
      .PlaceFiller(other, null, Principal)
      .PlaceFiller(Cell, null, other);

    var tree = new TreeAttribute();
    world.GetBlockEntity(Cell)!.ToTreeAttributes(tree);

    Assert.False(tree.HasAttribute("ox"));
    Assert.Equal(other.Y, tree.GetInt("cy"));
  }

  // Fails when a filler is followed to a filler: one that names itself, or two that name each other, never end, and the
  // host dies of a stack overflow (mutants: TryGetPrincipal answers for any block; GetBlockInfo asks any entity).
  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  public void A_cell_whose_principal_is_a_filler_answers_for_itself(int dy) {
    BlockPos other = Cell.AddCopy(0, dy, 0);
    TestWorld world = new TestWorld()
      .PlaceFiller(other, null, Cell)
      .PlaceFiller(Cell, null, other);
    var selection = new BlockSelection {
      Position = Cell.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    var info = new StringBuilder();

    world.Filler.GetPlacedBlockInteractionHelp(
      world.World,
      selection,
      world.Player().Player
    );
    world.Filler.GetSounds(world.World.BlockAccessor, selection);
    world.Filler.GetResistance(world.World.BlockAccessor, Cell);
    world.Filler.GetPlacedBlockName(world.World, Cell);
    world.GetBlockEntity(Cell)!.GetBlockInfo(world.Player().Player, info);

    Assert.Equal("", info.ToString());
  }
}
