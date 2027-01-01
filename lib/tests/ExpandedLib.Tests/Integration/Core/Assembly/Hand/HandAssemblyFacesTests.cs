using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A hand-assembled block that joins by faces and is no network node: its arms, its offer, and the tool it asks.</summary>
public class HandAssemblyFacesTests {
  private static readonly BlockPos Cell = new(64, 16, 64, 0);
  private static readonly BlockPos Ground = new(64, 15, 64, 0);

  // Fails when a face that joins nothing is not among the open arms (mutant: every arm of a duct mates).
  [Fact]
  public void On_plain_ground_every_open_face_is_an_open_arm() {
    var site = new Site();

    IReadOnlyList<AssemblyCandidate> offer = site.Offer(Ground, BlockFacing.UP);

    Assert.Equal(
      ["ns", "ud", "we"],
      offer.Select(c => c.Token).OrderBy(t => t)
    );
    Assert.All(offer, c => Assert.Equal(c.Arms, c.OpenArms));
    Assert.All(offer, c => Assert.Equal(0, c.Joints));
  }

  // Fails when the arms of a duct do not have to meet the joint aimed at (mutant: ArmsRefusal returns null for it).
  [Fact]
  public void Aimed_at_a_joint_only_the_duct_that_meets_it_is_offered() {
    var site = new Site();
    BlockPos west = Cell.WestCopy();
    site.World.Place(west, site.Ducts["we"]);

    AssemblyCandidate only = Assert.Single(site.Offer(west, BlockFacing.EAST));

    Assert.Equal("we", only.Token);
    Assert.Equal([BlockFacing.EAST], only.OpenArms);
    Assert.Equal(1, only.Joints);
  }

  // Fails when the tool is not asked (mutant: the HoldsTool check of HandAssemblyServer.Fix dropped).
  [Fact]
  public void Without_the_tool_a_duct_is_not_laid() {
    var site = new Site();

    AssemblyResult? result = site.Fix("ud");

    Assert.Equal(HandAssemblyServer.NeedsTool, result?.Code);
    Assert.Equal(0, site.World.GetBlock(Cell).BlockId);
    Assert.Equal(1, site.Player.ActiveSlot.StackSize);
  }

  private sealed class Site {
    public TestWorld World { get; } = new();
    public TestPlayer Player { get; }
    public Dictionary<string, Block> Ducts { get; } = [];

    public Site() {
      World.Place(Ground, TestBlocks.Configure(new Block(), "game:rock", 5));
      Player = World.Player();
      Player.StandAt(Cell, BlockFacing.SOUTH);
      Player.GameMode = EnumGameMode.Survival;
      int id = 100;
      foreach (string open in new[] { "ns", "we", "ud" }) {
        Block duct = TestBlocks.Configure(
          new Duct(open),
          $"test:duct-{open}",
          id++,
          ("orientation", open)
        );
        duct.Attributes = new JsonObject(
          JToken.Parse(
            """{"handAssembly":{"tool":"test:trowel-*","laid":true}}"""
          )
        );
        World.Register(duct);
        Ducts[open] = duct;
      }
      Player.Hold(new ItemStack(Ducts["ns"]));
    }

    public IReadOnlyList<AssemblyCandidate> Offer(
      BlockPos aimed,
      BlockFacing face
    ) =>
      HandAssemblyCandidates.Of(
        World.World,
        Player.Player,
        Ducts["ns"],
        new BlockSelection {
          Position = aimed,
          Face = face,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        }
      );

    public AssemblyResult? Fix(string open) =>
      HandAssemblyServer.Fix(
        World.World,
        Player.Player,
        new AssemblyFix {
          X = Ground.X,
          Y = Ground.Y,
          Z = Ground.Z,
          Face = BlockFacing.UP.Index,
          HitX = 0.5,
          HitY = 1,
          HitZ = 0.5,
          Slot = 0,
          PartCode = "test:duct-ns",
          CandidateCode = $"test:duct-{open}",
        }
      );
  }

  private sealed class Duct(string open) : Block, IHandAssemblyFaces {
    public IReadOnlyList<BlockFacing> OpenFaces { get; } =
    [.. BlockFacing.ALLFACES.Where(f => open.Contains(f.Code[0]))];

    public IEnumerable<Block> Placements(IWorldAccessor world) =>
      new[] { "ns", "we", "ud" }.Select(o =>
        world.GetBlock(new AssetLocation($"test:duct-{o}"))
      );

    public BlockPos? JoinedAt(
      IBlockAccessor world,
      BlockPos cell,
      BlockFacing face
    ) =>
      world.GetBlock(cell.AddCopy(face)) is Duct next
      && next.OpenFaces.Contains(face.Opposite)
        ? cell.AddCopy(face)
        : null;
  }
}
