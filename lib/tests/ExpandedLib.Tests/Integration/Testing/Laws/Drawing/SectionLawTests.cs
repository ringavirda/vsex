using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Structures;

public class SectionLawTests {
  // A face looking up in each of the cells the machine stands in.
  private sealed class Body : BlockEntity {
    public override bool OnTesselation(
      ITerrainMeshPool mesher,
      ITesselatorAPI tessThreadTesselator
    ) {
      mesher.AddMeshData(Tops(((Wide)Block).Length));
      return true;
    }

    private static MeshData Tops(int length) {
      MeshData mesh = new MeshData(12, 18)
        .WithXyzFaces()
        .WithColorMaps()
        .WithRenderpasses();
      for (int x = 0; x < length; x++) {
        int flags = VertexFlags.PackNormal(0, 1, 0);
        int first = mesh.VerticesCount;
        mesh.AddVertexWithFlags(x, 1, 0, 0, 0, -1, flags);
        mesh.AddVertexWithFlags(x + 1, 1, 0, 1, 0, -1, flags);
        mesh.AddVertexWithFlags(x + 1, 1, 1, 1, 1, -1, flags);
        mesh.AddVertexWithFlags(x, 1, 1, 0, 1, -1, flags);
        mesh.AddQuadIndices(first);
        mesh.AddXyzFace(BlockFacing.UP.MeshDataIndex);
        mesh.AddTextureId(DrawTextures.BlockAtlasId);
        mesh.AddColorMapIndex(0, 0);
        mesh.AddRenderPass(-1);
      }
      return mesh;
    }
  }

  // Length cells along x, with a filler in each but the first.
  private class Wide : Block, IFillerHost {
    public Vintagestory.API.Datastructures.JsonObject? FillerOffsets => null;

    public override void OnBlockPlaced(
      IWorldAccessor world,
      BlockPos blockPos,
      ItemStack? byItemStack = null
    ) {
      var stood = (TestWorld)Stood!;
      stood.Place(blockPos, this, new Body());
      stood.Initialize(stood.GetBlockEntity(blockPos)!);
      for (int x = 1; x < Length; x++) {
        var filler = new BlockEntityStructureFiller {
          Principal = blockPos.Copy(),
        };
        stood.Place(blockPos.AddCopy(x, 0, 0), stood.Filler, filler);
        stood.Initialize(filler);
      }
    }

    internal int Length = 3;

    internal object? Stood;
  }

  private sealed class Cut : Wide, IMegablockFootprint {
    public Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => this;

    public List<FillerCell> ReservedCellsAt(
      IWorldAccessor world,
      BlockPos pos
    ) =>
      [
        .. Enumerable
          .Range(1, Length - 1)
          .Select(x => new FillerCell(pos.AddCopy(x, 0, 0), false, null)),
      ];

    public bool HasRoomAt(IWorldAccessor world, BlockPos pos) => true;

    public bool PreviewsPlacedShape => false;
  }

  private static BlockLaws.Law Judged(Wide block) {
    using var w = new TestWorld();
    block.DrawType = EnumDrawType.JSON;
    block.Stood = w;
    w.Register(block);
    w.RegisterClass("Body", typeof(Body));
    return SectionLaw.Run(w, "test");
  }

  private static Wide Machine(bool cut) =>
    TestBlocks.Configure<Wide>(cut ? new Cut() : new Wide(), "test:wide", 301);

  // Fails when the law passes a machine that draws its whole body from one cell.
  [Theory]
  [InlineData(false, 1)]
  [InlineData(true, 0)]
  [PlantedDefect(typeof(SectionLaw), nameof(SectionLaw.Run))]
  public void A_machine_lit_from_one_cell_is_a_finding(bool cut, int findings) {
    BlockLaws.Law law = Judged(Machine(cut));

    Assert.True(law.Cases == 1, law + " " + string.Join(";", law.Findings));
    Assert.True(findings == law.Findings.Count, string.Join(";", law.Findings));
  }

  [Fact]
  public void A_machine_of_two_cells_is_left_out() {
    Wide block = Machine(cut: false);
    block.Length = 2;

    BlockLaws.Law law = Judged(block);

    Assert.Equal(0, law.Blocks);
    Assert.Equal([], law.Findings);
  }
}
