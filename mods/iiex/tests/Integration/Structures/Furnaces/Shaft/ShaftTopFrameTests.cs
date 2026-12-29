using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a shaft top's entity saves and does for the part's block: its course irons, its claim of
/// further cells and its own mesh.</summary>
public class ShaftTopFrameTests {
  // Courses 0 to 3, each the principal's column and the cell east of it.
  private sealed class Courseless : BlockCupolaTop {
    protected internal override IReadOnlyList<BlockPos> CourseCells(
      BlockPos principal,
      BlockPos cell
    ) => [];
  }

  private sealed class Framed : BlockCupolaTop {
    public List<FillerCell> Further = [];
    public MeshData? Mesh;
    public int HiddenAsked;

    protected internal override IReadOnlyList<BlockPos> CourseCells(
      BlockPos principal,
      BlockPos cell
    ) =>
      cell.Y - principal.Y is >= 0 and < 4 and var course
        ? [principal.UpCopy(course), principal.UpCopy(course).Add(1, 0, 0)]
        : [];

    protected internal override CourseAnswer Takes(
      BlockEntityTunnelDoor part,
      BlockPos cell,
      CourseIron iron
    ) => new(null, "game:mortar", cell.Y, (int)iron);

    protected internal override IReadOnlyList<FillerCell> FurtherCells(
      BlockEntityTunnelDoor part
    ) => Further;

    protected internal override MeshData? ExtraMesh(
      BlockEntityTunnelDoor part,
      ITesselatorAPI tesselator
    ) => Mesh;

    protected internal override string[] HiddenGroups(
      BlockEntityTunnelDoor part
    ) {
      HiddenAsked++;
      return ["Stage0"];
    }

    protected internal override CourseIron IronReturns(
      int course,
      bool hooped
    ) =>
      hooped
        ? course < 2
          ? CourseIron.Hoop
          : CourseIron.ThinHoop
        : course == 0
          ? CourseIron.Band
          : CourseIron.SmallBand;
  }

  private static readonly BlockPos At = new(8, 16, 8);

  private static (TestWorld World, BlockEntityTunnelDoor Door) Stand(
    BlockShaftTop block
  ) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.Register(world.Filler);
    world.RegisterBlockEntityFactory(
      "test.Filler",
      () => new BlockEntityStructureFiller()
    );
    world.Filler.EntityClass = "test.Filler";
    TestBlocks.Configure(block, "iiex:furnace-cupolatop-n", 80, ("side", "n"));
    var door = new BlockEntityTunnelDoor { Pos = At.Copy(), Block = block };
    world.Place(At, block, door);
    world.Attach(door);
    return (world, door);
  }

  private sealed class Plain : BlockShaftTop {
    protected override string DoorHandbookKey => "stub:door";
    protected override string HearthPath => "furnace-cupolahearth";
    protected override Vec3i HearthToTop => new(1, 5, 0);
    protected override BlockFacing DrawnDoorFace => BlockFacing.EAST;
  }

  private static CourseIron[] Irons(BlockEntityTunnelDoor door) =>
    [.. Enumerable.Range(0, 4).Select(i => door.IronAt(At.UpCopy(i)))];

  // Fails when a top that overrides nothing answers more than none (mutant: BlockShaftTop.IronReturns answers Band).
  [Fact]
  public void A_top_answers_none_until_it_says_otherwise() {
    var block = new Plain();
    var (_, door) = Stand(block);

    Assert.Empty(block.CourseCells(At, At));
    Assert.Equal(
      ItemBand.NothingToBandCode,
      door.Asks(At, CourseIron.Band).Refusal
    );
    Assert.Empty(block.FurtherCells(door));
    Assert.Null(block.ExtraMesh(door, null!));
    Assert.Empty(block.HiddenGroups(door));
    Assert.Null(block.OldBrick);
    Assert.Null(block.CapCode);
    Assert.Equal(CourseIron.None, block.IronReturns(0, false));
    Assert.Equal(CourseIron.None, block.IronReturns(0, true));
  }

  // Fails when a top with no course is found as a part with course iron, which would stop a brick course at its
  // cells (mutant: CourseIrons.At answers the entity whatever Carries says).
  [Fact]
  public void A_top_with_no_course_is_no_course_part() {
    var (world, door) = Stand(new Courseless());
    StructureFillers.PlaceFillers(
      world.World,
      At,
      [new FillerCell(At.UpCopy(1), false, null)]
    );

    Assert.Null(CourseIrons.At(world.Accessor, At));
    Assert.Null(CourseIrons.At(world.Accessor, At.UpCopy(1)));
    Assert.Empty(door.Course(At));
  }

  // Fails when a course of the part is not found through its cells (mutant: BlockEntityTunnelDoor.Carries false).
  [Fact]
  public void A_course_is_found_through_its_cells() {
    var (world, door) = Stand(new Framed());
    StructureFillers.PlaceFillers(
      world.World,
      At,
      [new FillerCell(At.UpCopy(1), false, null)]
    );

    Assert.Same(door, CourseIrons.At(world.Accessor, At));
    Assert.Same(door, CourseIrons.At(world.Accessor, At.UpCopy(1)));
    Assert.Equal(2, door.Course(At.UpCopy(1)).Count);
  }

  // Fails when an iron marks the other mask or another course (mutant: Set puts ThinHoop in the band mask).
  [Fact]
  public void An_iron_marks_its_sort_on_its_course() {
    var (_, door) = Stand(new Framed());

    door.Set(At, CourseIron.Hoop);
    door.Set(At.UpCopy(1), CourseIron.Band);
    door.Set(At.UpCopy(2), CourseIron.ThinHoop);
    door.Set(At.UpCopy(3), CourseIron.SmallBand);

    Assert.Equal((0b0101, 0b1010), (door.HoopMask, door.BandMask));
    Assert.Equal(
      [
        CourseIron.Hoop,
        CourseIron.SmallBand,
        CourseIron.ThinHoop,
        CourseIron.SmallBand,
      ],
      Irons(door)
    );
  }

  // Fails when taking the iron off leaves a mask's bit (mutant: Set of None leaves the band mask).
  [Fact]
  public void Taking_iron_off_clears_both_masks_of_the_course() {
    var (_, door) = Stand(new Framed());
    door.Set(At, CourseIron.Hoop);
    door.Set(At.UpCopy(1), CourseIron.Hoop);
    door.Set(At.UpCopy(1), CourseIron.Band);

    door.Set(At.UpCopy(1), CourseIron.None);

    Assert.Equal((0b0001, 0), (door.HoopMask, door.BandMask));
  }

  // Fails when a course marked twice counts as either iron (mutant: IronAt asks for any mark, not exactly one).
  [Fact]
  public void A_course_hooped_and_banded_carries_neither() {
    var (_, door) = Stand(new Framed());

    door.Set(At, CourseIron.Hoop);
    door.Set(At, CourseIron.Band);

    Assert.Equal(CourseIron.None, door.IronAt(At));
  }

  // Fails when a cell of no course takes a mark (mutant: Set without the Carries check).
  [Fact]
  public void A_cell_of_no_course_takes_no_iron() {
    var (_, door) = Stand(new Framed());

    door.Set(At.UpCopy(4), CourseIron.Hoop);

    Assert.Equal(0, door.HoopMask);
  }

  // Fails when the door answers for the block (mutant: Asks refuses without asking Takes).
  [Fact]
  public void The_block_answers_for_an_iron_offered() {
    var (_, door) = Stand(new Framed());

    Assert.Equal(
      new CourseAnswer(null, "game:mortar", 18, (int)CourseIron.Hoop),
      door.Asks(At.UpCopy(2), CourseIron.Hoop)
    );
    Assert.Null(door.KeepsIron(At));
  }

  private static string[] Broken(EnumGameMode mode) {
    var (world, door) = Stand(new Framed());
    for (CourseIron iron = CourseIron.Band; iron <= CourseIron.ThinHoop; iron++)
      world.RegisterItem(CourseIrons.ItemCode(iron)!);
    door.Set(At, CourseIron.Hoop);
    door.Set(At.UpCopy(2), CourseIron.Hoop);
    door.Set(At.UpCopy(3), CourseIron.Band);
    var player = Substitute.For<IPlayer>();
    player.WorldData.CurrentGameMode.Returns(mode);

    door.OnBlockBroken(player);

    return [.. world.Drops.Select(d => d.Collectible.Code.ToString()).Order()];
  }

  // Fails when a broken top keeps its irons (mutant: DropIrons not called), or drops them in creative (mutant:
  // DropIrons called outside the survival check).
  [Fact]
  public void A_broken_top_gives_back_one_iron_a_course_in_survival() {
    Assert.Equal(
      [
        CourseIrons.ItemCode(CourseIron.SmallBand)!,
        CourseIrons.ItemCode(CourseIron.Hoop)!,
        CourseIrons.ItemCode(CourseIron.ThinHoop)!,
      ],
      Broken(EnumGameMode.Survival)
    );
    Assert.Empty(Broken(EnumGameMode.Creative));
  }

  private static List<FillerCell> Two() =>
    [new(At.UpCopy(1), false, null), new(At.UpCopy(2), false, null)];

  private static bool Linked(TestWorld world, BlockPos cell) =>
    world.Accessor.GetBlockEntity(cell) is BlockEntityStructureFiller be
    && At.Equals(be.Principal);

  // Fails when a standing top claims nothing (mutant: Grow never calls Claim).
  [Fact]
  public void A_standing_top_claims_its_further_cells_at_the_first_tick() {
    var (world, door) = Stand(new Framed { Further = Two() });
    door.Initialize(world.Api);
    Assert.False(door.IsGrown);

    world.AdvanceBlockEntityTime(200);

    Assert.True(door.IsGrown);
    Assert.True(Linked(world, At.UpCopy(1)));
    Assert.True(Linked(world, At.UpCopy(2)));
  }

  // Fails when a refused claim is not tried again (mutant: Grow sets IsGrown whatever Claim answers), is tried
  // every tick (mutant: _claimWait not set), or lays part of the cells.
  [Fact]
  public void A_refused_claim_is_tried_again_after_three_seconds() {
    var (world, door) = Stand(new Framed { Further = Two() });
    world.Place(
      At.UpCopy(2),
      TestBlocks.Configure(new Block(), "test:rock", 92)
    );
    door.Initialize(world.Api);

    world.AdvanceBlockEntityTime(200);
    Assert.False(door.IsGrown);
    Assert.False(Linked(world, At.UpCopy(1)));

    world.Place(At.UpCopy(2), world.Air);
    world.AdvanceBlockEntityTime(2400);
    Assert.False(door.IsGrown);
    world.AdvanceBlockEntityTime(800);

    Assert.True(door.IsGrown);
    Assert.True(Linked(world, At.UpCopy(1)));
  }

  // Fails when a top with no further cells counts as grown (mutant: the empty list is claimed), so that a later
  // one would never claim.
  [Fact]
  public void A_top_with_no_further_cells_stays_as_it_is() {
    var (world, door) = Stand(new Framed());
    door.Initialize(world.Api);

    world.AdvanceBlockEntityTime(4000);

    Assert.False(door.IsGrown);
  }

  // Fails when a placed top is not grown (mutant: OnBlockPlaced leaves IsGrown), or a grown one claims (mutant:
  // Grow without the IsGrown check).
  [Fact]
  public void A_placed_top_claims_nothing() {
    var (world, door) = Stand(new Framed { Further = Two() });
    door.Initialize(world.Api);

    door.OnBlockPlaced();
    world.AdvanceBlockEntityTime(4000);

    Assert.True(door.IsGrown);
    Assert.False(Linked(world, At.UpCopy(1)));
  }

  private static int Claimants(TestWorld world) =>
    world.TickCallbacks().Count(t => t.Callback.Method.Name == "Grow");

  // Fails when the claim's listener outlives its work (mutant: Grow never unregisters).
  [Fact]
  public void The_claim_ends_when_the_top_has_grown() {
    var (world, door) = Stand(new Framed { Further = Two() });
    door.Initialize(world.Api);
    Assert.Equal(1, Claimants(world));

    world.AdvanceBlockEntityTime(400);

    Assert.True(door.IsGrown);
    Assert.Equal(0, Claimants(world));
  }

  // Fails when a top with nothing to grow is ticked (mutant: StartGrowing registers whatever OwesGrowth says).
  [Fact]
  public void A_top_with_nothing_to_grow_is_not_ticked() {
    var (world, door) = Stand(new Framed());

    door.Initialize(world.Api);

    Assert.Equal(0, Claimants(world));
  }

  // Fails when a placed top, grown after its first initialisation, keeps its listener (mutant: Grow never
  // unregisters).
  [Fact]
  public void A_placed_top_is_ticked_once() {
    var (world, door) = Stand(new Framed { Further = Two() });
    door.Initialize(world.Api);
    door.OnBlockPlaced();

    world.AdvanceBlockEntityTime(200);

    Assert.Equal(0, Claimants(world));
  }

  // Fails when the listener is registered past the entity, so that it outlives the block or its chunk (mutant:
  // StartGrowing registers through Api.Event).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_claim_ends_with_the_block_and_with_the_chunk(bool removed) {
    var (world, door) = Stand(new Framed { Further = Two() });
    world.Place(
      At.UpCopy(2),
      TestBlocks.Configure(new Block(), "test:rock", 92)
    );
    door.Initialize(world.Api);
    Assert.Equal(1, Claimants(world));

    if (removed)
      door.OnBlockRemoved();
    else
      door.OnBlockUnloaded();

    Assert.Equal(0, Claimants(world));
  }

  // Fails when a cap owed to a live top starts no claim (mutant: FromTreeAttributes starts none), when two run at
  // once (mutant: StartGrowing without its id test), or the claim outlives the standing cap.
  [Fact]
  public void A_cap_read_onto_a_live_top_is_claimed_and_the_claim_ends() {
    var (world, door) = Stand(new Framed());
    door.Initialize(world.Api);
    var tree = new TreeAttribute();
    door.ToTreeAttributes(tree);
    tree.SetBool("cap", true);

    door.FromTreeAttributes(tree, world.World);
    door.FromTreeAttributes(tree, world.World);

    Assert.Equal(1, Claimants(world));
    world.AdvanceBlockEntityTime(400);
    Assert.True(door.CapStands);
    Assert.Equal(0, Claimants(world));
  }

  // Fails when a client claims cells (mutant: StartGrowing ticks on either side).
  [Fact]
  public void A_client_never_ticks_the_claim() {
    var (world, door) = Stand(new Framed { Further = Two() });

    door.Initialize(world.ClientApi);

    Assert.DoesNotContain(
      ((ICoreAPI)world.ClientApi).Event.ReceivedCalls(),
      c => c.GetArguments().Any(a => a is Delegate { Method.Name: "Grow" })
    );
  }

  // Fails when a mask is not saved (mutant: [Persist] dropped from BandMask).
  [Fact]
  public void The_masks_are_saved() {
    var (world, door) = Stand(new Framed());
    door.Set(At, CourseIron.Hoop);
    door.Set(At.UpCopy(1), CourseIron.Band);
    var tree = new TreeAttribute();
    door.ToTreeAttributes(tree);
    var loaded = new BlockEntityTunnelDoor {
      Pos = At.Copy(),
      Block = door.Block,
    };

    loaded.FromTreeAttributes(tree, world.World);

    Assert.Equal((0b0001, 0b0010), (loaded.HoopMask, loaded.BandMask));
  }

  // Fails when the chunk mesh lacks the block's own mesh (mutant: OnTesselation does not add it).
  [Fact]
  public void The_chunk_takes_the_blocks_own_mesh() {
    var mesh = new MeshData();
    var (world, door) = Stand(new Framed { Mesh = mesh });
    var mesher = Substitute.For<ITerrainMeshPool>();

    door.OnTesselation(mesher, world.DrawTesselator);

    mesher.Received(1).AddMeshData(mesh);
  }

  // Fails when the motion is not handed the hidden groups (mutant: FrameSetup without Hidden).
  [Fact]
  public void The_motion_hides_what_the_block_names() {
    var (_, door) = Stand(new Framed());

    Assert.Equal(["Stage0"], door.FrameSetup().Hidden!()!);
  }

  // Fails when the motion is not handed the paid brick on a client (mutant: FrameSetup without Textures).
  [Fact]
  public void The_motion_wears_the_paid_brick() {
    var block = new Framed {
      Textures = new Dictionary<string, CompositeTexture> {
        ["common-burnedbrick-red"] = new(new AssetLocation("game:block/red")),
      },
    };
    var (world, door) = Stand(block);
    door.Initialize(world.ClientApi);
    var properties = new JsonObject(
      new ConstructionStages()
        .PaidTexture("common", "common-{common}")
        .Stage(_ => { })
        .Build()
    );
    var part = new ExRightClickConstructable(door) { properties = properties };
    part.Initialize(world.ClientApi, properties);
    door.Behaviors.Add(part);
    var wildcards = new TreeAttribute();
    wildcards.SetString("common", "game:burnedbrick-red");
    var tree = new TreeAttribute();
    tree["wildcards"] = wildcards;
    part.FromTreeAttributes(tree, world.ClientApi.World);

    Assert.Equal(
      "common=common-burnedbrick-red",
      door.FrameSetup().Textures!()!.Key
    );
  }

  // Fails when a client is not redrawn after an iron (mutant: no Refresh in FromTreeAttributes), or is redrawn by
  // every tree (mutant: Refresh without the mask comparison).
  [Fact]
  public void A_changed_mask_redraws_the_motion_on_a_client() {
    var block = new Framed {
      Shape = new CompositeShape {
        Base = new AssetLocation("iiex", "furnace/cupolatop"),
      },
    };
    var (world, door) = Stand(block);
    var motion = new BEBehaviorMotion(door) {
      properties = new JsonObject(new JObject()),
    };
    door.Behaviors.Add(motion);
    door.Initialize(world.ClientApi);
    var tree = new TreeAttribute();
    door.ToTreeAttributes(tree);
    int asked = block.HiddenAsked;

    door.FromTreeAttributes(tree, world.ClientApi.World);
    Assert.Equal(asked, block.HiddenAsked);
    tree.SetInt("hoops", 1);
    door.FromTreeAttributes(tree, world.ClientApi.World);

    Assert.True(block.HiddenAsked > asked);
  }
}
