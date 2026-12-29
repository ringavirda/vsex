using System;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The end of a red-brick canal facing a sand casting bed: open into the bed's principal
/// block, capped against anything else.</summary>
public class MoltenCanalBedEndTests(MoltenCanalBedEndWorld shared)
  : IClassFixture<MoltenCanalBedEndWorld> {
  // Fails when the canal drops its IsValidNonNetworkConnection override: the east end is capped
  // against the bed.
  [Fact]
  public void A_canal_facing_the_bed_principal_leaves_that_end_open() {
    BlockFacing[] open = OpenFacesWithEastNeighbour(
      new BlockSandCastingBed { Attributes = ShippedAttributes.SandBed },
      64
    );

    Assert.Equal([BlockFacing.WEST], open);
  }

  // Fails when the override accepts any block: the east end beside a filler loses its cap.
  [Fact]
  public void A_canal_beside_a_bed_filler_keeps_its_cap() {
    BlockFacing[] open = OpenFacesWithEastNeighbour(
      new BlockStructureFiller(),
      68
    );

    Assert.Equal(
      [BlockFacing.EAST, BlockFacing.WEST],
      open.OrderBy(f => f.Index).ToArray()
    );
  }

  // Fails when the long flask's class is dropped from the predicate.
  [Fact]
  public void A_canal_facing_the_long_flasks_launder_face_leaves_that_end_open() {
    Assert.Equal(
      [BlockFacing.WEST],
      OpenFacesWithEastNeighbour(
        Station(
          new BlockSandCastingLongFlask {
            Attributes = new JsonObject(
              new JObject {
                ["structureTurn"] = ShippedAttributes.LongFlaskTurn,
              }
            ),
          },
          "e"
        ),
        72
      )
    );
  }

  // Fails when the small flask's class is dropped from the predicate.
  [Fact]
  public void A_canal_facing_the_small_flasks_launder_face_leaves_that_end_open() {
    Assert.Equal(
      [BlockFacing.WEST],
      OpenFacesWithEastNeighbour(
        Station(new BlockSandCastingSmallFlask(), "e"),
        76
      )
    );
  }

  // Fails when the floor flask's class is dropped from the predicate.
  [Fact]
  public void A_canal_facing_the_floor_flasks_launder_face_leaves_that_end_open() {
    Assert.Equal(
      [BlockFacing.WEST],
      OpenFacesWithEastNeighbour(
        Station(
          new BlockSandCastingFloorFlask {
            Attributes = new JsonObject(
              new JObject {
                ["structureTurn"] = ShippedAttributes.FloorFlaskTurn,
              }
            ),
          },
          "e"
        ),
        80
      )
    );
  }

  // Fails when the face check is dropped: the canal against the principal's side face loses its cap.
  [Fact]
  public void A_canal_against_the_principals_side_face_keeps_its_cap() {
    BlockFacing[] open = OpenFacesWithEastNeighbour(
      Station(
        new BlockSandCastingLongFlask {
          Attributes = new JsonObject(
            new JObject { ["structureTurn"] = ShippedAttributes.LongFlaskTurn }
          ),
        },
        "n"
      ),
      84
    );

    Assert.Equal(
      [BlockFacing.EAST, BlockFacing.WEST],
      open.OrderBy(f => f.Index).ToArray()
    );
  }

  // Fails when the north face is dropped from the long flask's declaration or the canal reads only the principal:
  // the east end beside the far-end filler is capped.
  [Fact]
  public void A_canal_facing_the_long_flasks_far_end_launder_face_leaves_that_end_open() {
    Assert.Equal(
      [BlockFacing.WEST],
      OpenFacesBesideLongFlaskFiller("w", 4, 100)
    );
  }

  // Fails when the far end is read for any cell of the footprint: a filler one cell short of it keeps its cap.
  [Fact]
  public void A_canal_beside_a_long_flask_filler_short_of_the_far_end_keeps_its_cap() {
    BlockFacing[] open = OpenFacesBesideLongFlaskFiller("w", 3, 112);

    Assert.Equal(
      [BlockFacing.EAST, BlockFacing.WEST],
      open.OrderBy(f => f.Index).ToArray()
    );
  }

  // Fails when the face's facing is not compared: a canal on the far end cell's other side loses its cap.
  [Fact]
  public void A_canal_on_the_far_end_cells_side_the_launder_does_not_face_keeps_its_cap() {
    BlockFacing[] open = OpenFacesBesideLongFlaskFiller("e", -4, 124);

    Assert.Equal(
      [BlockFacing.EAST, BlockFacing.WEST],
      open.OrderBy(f => f.Index).ToArray()
    );
  }

  private BlockFacing[] OpenFacesBesideLongFlaskFiller(
    string side,
    int fillerToPrincipal,
    int x
  ) {
    TestWorld world = shared.World;
    var at = new BlockPos(x, 15, 64, 0);
    BlockPos principalAt = at.AddCopy(1 + fillerToPrincipal, 1, 0);
    var principal = TestBlocks.Configure(
      new BlockSandCastingLongFlask(),
      $"iiex:station-{side}",
      902 + x,
      ("side", side)
    );
    principal.Attributes = new JsonObject(
      JObject.FromObject(
        new {
          sandStation = BlockSandCastingLongFlask.SandStationAttribute,
          structureTurn = ShippedAttributes.LongFlaskTurn,
        }
      )
    );
    world.Place(principalAt, principal);
    var filler = new BlockEntityStructureFiller { Principal = principalAt };
    world
      .Place(
        at.EastCopy(),
        TestBlocks.Configure(
          new BlockStructureFiller(),
          "iiex:filler",
          903 + x
        ),
        filler
      )
      .Attach(filler);
    var canal = (BlockMoltenCanal)
      world.World.GetBlock(
        new AssetLocation("iiex:molten-canal-straight-red-we")
      );
    var be = new BlockEntityMoltenCanal();
    world.Place(at, canal, be).Attach(be);

    canal.OnLoaded(world.World.Api);
    canal.OnBlockPlaced(world.World, at, null);

    var placed = (BlockEntityMoltenCanal)
      world.World.BlockAccessor.GetBlockEntity(at)!;
    return placed.OpenConnectorFaces ?? [];
  }

  private static Block Station(Block block, string side) =>
    TestBlocks.Configure(block, $"iiex:station-{side}", 901, ("side", side));

  private BlockFacing[] OpenFacesWithEastNeighbour(Block neighbour, int x) {
    TestWorld world = shared.World;
    var at = new BlockPos(x, 16, 64, 0);
    var canal = (BlockMoltenCanal)
      world.World.GetBlock(
        new AssetLocation("iiex:molten-canal-straight-red-we")
      );
    var be = new BlockEntityMoltenCanal();
    world.Place(
      at.EastCopy(),
      TestBlocks.Configure(neighbour, "iiex:neighbour", 900)
    );
    world.Place(at, canal, be).Attach(be);

    canal.OnLoaded(world.World.Api);
    canal.OnBlockPlaced(world.World, at, null);

    var placed = (BlockEntityMoltenCanal)
      world.World.BlockAccessor.GetBlockEntity(at)!;
    return placed.OpenConnectorFaces ?? [];
  }
}

/// <summary>The red-brick canal definitions stood up in a bare world, shared by every test of the class.</summary>
public sealed class MoltenCanalBedEndWorld : IDisposable {
  public TestWorld World { get; }

  public MoltenCanalBedEndWorld() {
    World = new TestWorld();
    World.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    World.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    IndustryModule.RegisterNetworkTypes(World.Networks);
    foreach (ExBlockDef def in BlockMoltenCanal.Definitions("iiex"))
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (variant.Code.Contains("-red-", StringComparison.Ordinal))
          World.DefineBlock(def, variant);
  }

  public void Dispose() => World.Dispose();
}
