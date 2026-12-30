using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.Client.NoObf;
using Xunit;

namespace ExpandedLib.Tests;

[Collection(ExHarmonyCollection.Name)]
public class BodySectionsPatchTests : IDisposable {
  private const string Id = "exlibtest.sections";

  private readonly Harmony _harmony = new(Id);
  private readonly RecordingLogger _log = new();
  private readonly TestWorld _world = new();

  public void Dispose() {
    _harmony.UnpatchAll(Id);
    _world.Dispose();
  }

  private static int Patches(Type type, string method) {
    MethodInfo target = AccessTools
      .GetDeclaredMethods(type)
      .Where(m => m.Name == method)
      .MaxBy(m => m.GetParameters().Length)!;
    Patches? patches = Harmony.GetPatchInfo(target);
    return patches == null
      ? 0
      : patches.Prefixes.Count(p => p.owner == Id)
        + patches.Finalizers.Count(p => p.owner == Id);
  }

  [Fact]
  public void The_games_tesselators_are_patched_once() {
    Assert.True(BodySectionsPatch.Apply(_harmony, _world.World, _log));
    Assert.True(BodySectionsPatch.Apply(_harmony, _world.World, _log));

    Assert.Equal(2, Patches(typeof(JsonTesselator), "Tesselate"));
    Assert.Equal(2, Patches(typeof(BleedingJsonTesselator), "Tesselate"));
    Assert.Equal(1, Patches(typeof(JsonTesselator), "AddJsonModelDataToMesh"));
  }

  [Theory]
  [InlineData("Gone", "block")]
  [InlineData("Tesselate", "gone")]
  public void A_renamed_member_leaves_the_game_unpatched(
    string tesselate,
    string block
  ) {
    var names = new BodySectionsPatch.Names {
      Tesselate = tesselate,
      Block = block,
    };

    _log.Expect(EnumLogType.Warning, "not cut into sections");

    Assert.False(BodySectionsPatch.Apply(_harmony, _world.World, _log, names));

    Assert.Equal(0, Patches(typeof(JsonTesselator), "AddJsonModelDataToMesh"));
  }

  // Fails when a mesh added during a principal's tesselation is not cut, or one added after it is.
  [Fact]
  public void A_mesh_is_cut_only_while_its_principal_is_tesselated() {
    BodySectionsPatch.Apply(_harmony, _world.World, _log);
    var at = new BlockPos(0, 0, 0);
    var block = TestBlocks.Configure(new Above(), "test:principal", 301);
    block.DrawType = EnumDrawType.JSON;
    _world.Place(at, block);
    var filler = new BlockEntityStructureFiller { Principal = at };
    _world.Place(at.UpCopy(), _world.Filler, filler);
    _world.Initialize(filler);
    var vars = (TCTCache)
      RuntimeHelpers.GetUninitializedObject(typeof(TCTCache));
    AccessTools.Field(typeof(TCTCache), "block").SetValue(vars, block);

    Call("Begin", vars);
    Assert.False(Cuts());
    Call("End", new object?[] { null });

    Assert.True(Cuts());
  }

  // Fails when a footprint that throws comes out of the tesselation, or is asked and logged at each redraw
  // (mutants: no catch in CellsAt; the block not remembered after it).
  [Fact]
  public void A_footprint_that_throws_leaves_the_body_whole() {
    BodySectionsPatch.Apply(_harmony, _world.World, _log);
    var at = new BlockPos(0, 0, 0);
    var block = TestBlocks.Configure(
      new Above { Broken = true },
      "test:broken",
      302
    );
    block.DrawType = EnumDrawType.JSON;
    _world.Place(at, block);
    _world.Log.Expect(EnumLogType.Error, "test:broken");
    var vars = (TCTCache)
      RuntimeHelpers.GetUninitializedObject(typeof(TCTCache));
    AccessTools.Field(typeof(TCTCache), "block").SetValue(vars, block);

    for (int redraw = 0; redraw < 2; redraw++) {
      Call("Begin", vars);
      Assert.True(Cuts());
      Call("End", new object?[] { null });
    }

    Assert.Single(
      _world.Log.Errors,
      e => e.Contains("test:broken") && e.Contains("broken footprint")
    );
  }

  private static object? Call(string name, params object?[] args) =>
    AccessTools.Method(typeof(BodySectionsPatch), name).Invoke(null, args);

  // Hands over a face that lies in the filler's cell; true when the principal keeps it.
  private static bool Cuts() {
    MeshData mesh = new MeshData(4, 6).WithXyzFaces().WithColorMaps();
    int up = VertexFlags.PackNormal(0, 1, 0);
    foreach ((int x, int z) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) })
      mesh.AddVertexWithFlags(x, 1.5f, z, x, z, -1, up);
    mesh.AddQuadIndices(0);
    mesh.AddXyzFace(BlockFacing.UP.MeshDataIndex);
    mesh.AddTextureId(7);
    mesh.AddColorMapIndex(0, 0);
    return (bool)Call("Cut", mesh, null)!;
  }

  private sealed class Above : Block, IMegablockFootprint {
    public bool Broken;

    public Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => this;

    public System.Collections.Generic.List<FillerCell> ReservedCellsAt(
      IWorldAccessor world,
      BlockPos pos
    ) =>
      Broken
        ? throw new InvalidOperationException("broken footprint")
        : [new(pos.UpCopy(), false, null)];

    public bool HasRoomAt(IWorldAccessor world, BlockPos pos) => true;

    public bool PreviewsPlacedShape => false;
  }
}
