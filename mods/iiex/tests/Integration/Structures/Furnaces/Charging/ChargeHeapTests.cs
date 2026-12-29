using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A tank's load drawn as a heap on the tunnel head's charge plate and the top hopper's funnel: its height
/// steps, where its pieces lie, and when the chunk mesh is rebuilt.</summary>
public class ChargeHeapTests {
  private static readonly (string Name, string Code, BedRole Role)[] Stocks =
  [
    ("coke", "game:coke", BedRole.KilnFuel),
    ("burden", "iiex:burden", BedRole.Burden),
    ("scrap", "iiex:castbeam", BedRole.Lump),
    ("pigchunk", "iiex:metalchunk-pigiron", BedRole.Lump),
    ("bits", "iiex:metalbit-castiron", BedRole.Lump),
  ];

  private const int Seed = 4711;

  // Fails when the step rounds down instead of to the nearest (110 of 150 reads step 4), when a tank over capacity
  // draws past the last step, or when an empty tank draws a heap.
  [Theory]
  [InlineData(0, 150, 0)]
  [InlineData(1, 150, 1)]
  [InlineData(75, 150, 3)]
  [InlineData(110, 150, 5)]
  [InlineData(150, 150, 6)]
  [InlineData(200, 150, 6)]
  public void The_step_follows_the_tank_count(int count, int capacity, int step) {
    Assert.Equal(step, ChargeHeap.StepOf(count, capacity));
  }

  // Fails when the height does not rise with the step: the top of the highest piece is taken per step.
  [Fact]
  public void A_fuller_tank_draws_a_taller_heap() {
    double[] tops =
    [
      .. Enumerable
        .Range(1, ChargeHeap.Steps)
        .Select(step =>
          ChargeHeap
            .Pieces("game:coke", BedRole.KilnFuel, step, Seed, ChargeHeap.Plate)
            .Max(p => p.Y1)
        ),
    ];

    Assert.Equal(tops.Order(), tops);
    Assert.True(tops[^1] >= tops[0] + 2, string.Join(",", tops));
  }

  // Fails when a piece overhangs the surface (mutants: the x1 clamp removed; the x shift of a yawed piece
  // removed).
  [Fact]
  public void Every_heap_piece_lies_inside_its_surface() {
    foreach (
      ChargeHeap.Surface surface in new[]
      {
        ChargeHeap.Plate,
        ChargeHeap.Funnel,
      }
    )
      foreach ((string name, string code, BedRole role) in Stocks)
        for (int step = 1; step <= ChargeHeap.Steps; step++)
          foreach (var p in ChargeHeap.Pieces(code, role, step, Seed, surface)) {
            double reach =
              p.RotateY == 0
                ? 0
                : Math.Sqrt(Math.Pow(p.X1 - p.X0, 2) + Math.Pow(p.Z1 - p.Z0, 2))
                  / 2;
            double midX = (p.X0 + p.X1) / 2;
            double midZ = (p.Z0 + p.Z1) / 2;
            string at = $"{name} step {step} width {surface.Width}";
            Assert.True(
              p.RotateY == 0
                ? p.X0 >= -1e-6 && p.X1 <= surface.Width + 1e-6
                : midX - reach >= -1e-6 && midX + reach <= surface.Width + 1e-6,
              at
            );
            Assert.True(
              p.RotateY == 0
                ? p.Z0 >= -1e-6 && p.Z1 <= surface.Length + 1e-6
                : midZ - reach >= -1e-6 && midZ + reach <= surface.Length + 1e-6,
              at
            );
            Assert.True(p.Y0 >= -1e-6, at);
          }
  }

  // Fails when a half tank of loose stock draws under four yawed pieces (mutant: the loose depth taken from the
  // step, as a surface's is).
  [Theory]
  [InlineData("iiex:castbeam")]
  [InlineData("iiex:metalchunk-pigiron")]
  [InlineData("iiex:metalbit-castiron")]
  public void A_half_tank_of_loose_stock_draws_separate_pieces(string code) {
    int half = ChargeHeap.StepOf(75, 150);

    int loose = ChargeHeap
      .Pieces(code, BedRole.Lump, half, Seed, ChargeHeap.Plate)
      .Count(p => p.RotateY != 0);

    Assert.True(ChargeHeap.IsLoose(code, BedRole.Lump));
    Assert.True(loose >= 4, $"{code}: {loose}");
  }

  // Fails when a surface stock is taken for loose, which would scatter coke over the whole plate.
  [Fact]
  public void Fuel_and_burden_draw_a_surface_not_loose_pieces() {
    Assert.False(ChargeHeap.IsLoose("game:coke", BedRole.KilnFuel));
    Assert.False(ChargeHeap.IsLoose("iiex:burden", BedRole.Burden));
  }

  // Fails when the golden differs: the plate's heap of each stock at empty, half and full, and the funnel's, as the
  // pieces' boxes, yaw and faces.
  [Fact]
  public void The_heap_pieces_match_the_golden_at_empty_half_and_full() {
    var text = new StringBuilder();
    foreach (
      (string surfaceName, ChargeHeap.Surface surface) in new[]
      {
        ("plate", ChargeHeap.Plate),
        ("funnel", ChargeHeap.Funnel),
      }
    )
      foreach ((string name, string code, BedRole role) in Stocks)
        foreach (
          (string level, int count) in new[]
          {
        ("empty", 0),
        ("half", 75),
        ("full", 150),
          }
        ) {
          int step = ChargeHeap.StepOf(count, 150);
          var pieces = ChargeHeap.Pieces(code, role, step, Seed, surface);
          text.AppendLine(
            $"[{surfaceName} {name} {level} step {step}] {pieces.Count} pieces"
          );
          foreach (var p in pieces)
            text.AppendLine(
              string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{p.X0:0.##} {p.Y0:0.##} {p.Z0:0.##} {p.X1:0.##} {p.Y1:0.##} {p.Z1:0.##} yaw {p.RotateY} faces {p.FaceCount}"
              )
            );
        }

    string file = DefinitionGoldens.SolutionRelative(
      "mods/iiex/tests/Data/goldens/iiex/chargeheap/heaps.txt"
    );
    if (DefinitionGoldens.WriteRequested) {
      Directory.CreateDirectory(Path.GetDirectoryName(file)!);
      File.WriteAllText(file, text.ToString());
      return;
    }

    Assert.Equal(File.ReadAllText(file), text.ToString());
  }

  // Fails when the top hopper's entity draws no heap (mutant: its surface returns null).
  [Fact]
  public void Both_charge_entities_name_the_surface_their_load_lies_on() {
    Assert.Equal(ChargeHeap.Plate, SurfaceOf(new BlockEntityTunnelDoor()));
    Assert.Equal(ChargeHeap.Funnel, SurfaceOf(new BlockEntityHopperTop()));
  }

  private static ChargeHeap.Surface? SurfaceOf(BlockEntityChargeHopper be) =>
    (ChargeHeap.Surface?)
      typeof(BlockEntityChargeHopper)
        .GetProperty(
          "HeapSurface",
          BindingFlags.Instance | BindingFlags.NonPublic
        )!
        .GetValue(be);

  #region Chunk mesh

  private readonly List<Shape> _shapes = [];
  private readonly List<MeshData> _added = [];
  private readonly ITerrainMeshPool _pool = Substitute.For<ITerrainMeshPool>();

  private (ColdBlastFurnaceRig Rig, ClientTwin Twin) Stand(bool realTesselator) {
    var rig = ColdBlastFurnaceScenes.CompleteUnlit(-1);
    rig.World.ClientTesselates = realTesselator;
    Item coke =
      rig.World.GetItem(new AssetLocation("game:coke"))
      ?? rig.World.RegisterItem("game:coke");
    coke.Textures = new() {
      ["all"] = new CompositeTexture(new AssetLocation("game:item/coke")),
    };
    BeddingFloorRig.Textured(
      rig.World.GetItem(new AssetLocation("iiex:burden")),
      "item/resource/burden"
    );
    rig.World.ClientApi.Assets.Exists(Arg.Any<AssetLocation>())
      .Returns(ci => !ci.Arg<AssetLocation>().Path.Contains("missing"));
    rig.World.ClientApi.BlockTextureAtlas.GetOrInsertTexture(
        Arg.Any<CompositeTexture>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<float>()
      )
      .Returns(ci => {
        ci[2] = new TextureAtlasPosition();
        return true;
      });
    _pool
      .When(p => p.AddMeshData(Arg.Any<MeshData>()))
      .Do(ci => _added.Add(ci.Arg<MeshData>()));
    rig.Hopper.Toggle();
    return (rig, ClientTwin.Stand(rig.World, rig.Hopper)[0]);
  }

  private static void Tip(
    ColdBlastFurnaceRig rig,
    ClientTwin twin,
    string code,
    int count
  ) {
    Item item = rig.World.GetItem(new AssetLocation(code));
    Assert.True(
      rig.Hopper.TryDeposit(
        new DummySlot(new ItemStack(item, count)),
        wholeStack: true
      )
    );
    twin.Sync();
  }

  private ITesselatorAPI CountingTesselator() {
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator
      .When(x =>
        x.TesselateShape(
          Arg.Any<string>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>(),
          Arg.Any<Vec3f>(),
          Arg.Any<int>(),
          Arg.Any<byte>(),
          Arg.Any<byte>(),
          Arg.Any<int?>(),
          Arg.Any<string[]>()
        )
      )
      .Do(ci => {
        _shapes.Add(ci.Arg<Shape>());
        ci[2] = new MeshData();
      });
    return tesselator;
  }

  // Fails when the mesh is rebuilt on every drip (mutant: the tank's count in the mesh key), or not rebuilt when
  // the step changes (mutant: the step left out of the key).
  [Fact]
  public void The_heap_mesh_is_rebuilt_only_when_the_height_step_changes() {
    (ColdBlastFurnaceRig rig, ClientTwin twin) = Stand(false);
    var door = (BlockEntityTunnelDoor)twin.Twin;
    ITesselatorAPI tesselator = CountingTesselator();

    Tip(rig, twin, "game:coke", 12);
    door.OnTesselation(_pool, tesselator);
    door.OnTesselation(_pool, tesselator);
    Tip(rig, twin, "game:coke", 1);
    door.OnTesselation(_pool, tesselator);
    int sameStep = door.HeapBuilds;
    Tip(rig, twin, "game:coke", 60);
    door.OnTesselation(_pool, tesselator);
    door.OnTesselation(_pool, tesselator);

    Assert.Equal(ChargeHeap.StepOf(12, 150), ChargeHeap.StepOf(13, 150));
    Assert.NotEqual(ChargeHeap.StepOf(13, 150), ChargeHeap.StepOf(73, 150));
    Assert.Equal(1, sameStep);
    Assert.Equal(2, door.HeapBuilds);
    Assert.Equal(2, _shapes.Count);
  }

  // Fails when the heap of a stock the client cannot draw gets no position (mutant: the hopper back to TryInsert
  // alone): it is drawn in the unknown texture.
  [Fact]
  public void A_heap_the_client_cannot_draw_is_drawn_in_the_unknown_texture() {
    (ColdBlastFurnaceRig rig, ClientTwin twin) = Stand(false);
    var door = (BlockEntityTunnelDoor)twin.Twin;
    rig.World.GetItem(new AssetLocation("game:coke")).Textures = new() {
      ["all"] = new CompositeTexture(
        new AssetLocation("game:item/missing/coke")
      ),
    };
    var unknown = new TextureAtlasPosition();
    rig.World.ClientApi.BlockTextureAtlas.UnknownTexturePosition.Returns(
      unknown
    );
    ITesselatorAPI tesselator = CountingTesselator();
    Tip(rig, twin, "game:coke", 150);

    door.OnTesselation(_pool, tesselator);

    var source = (ITexPositionSource)
      tesselator
        .ReceivedCalls()
        .Single(c => c.GetMethodInfo().Name == "TesselateShape")
        .GetArguments()[3]!;
    Assert.Same(unknown, source["game:coke"]);
  }

  // Fails when an exchange keeps the heap mesh built for the old facing (mutant: OnExchanged not clearing the key).
  [Fact]
  public void An_exchange_rebuilds_the_heap_mesh() {
    (ColdBlastFurnaceRig rig, ClientTwin twin) = Stand(false);
    var door = (BlockEntityTunnelDoor)twin.Twin;
    ITesselatorAPI tesselator = CountingTesselator();
    Tip(rig, twin, "game:coke", 150);
    door.OnTesselation(_pool, tesselator);

    door.OnExchanged(door.Block);
    door.OnTesselation(_pool, tesselator);

    Assert.Equal(2, door.HeapBuilds);
  }

  private static int Redraws(IBlockAccessor accessor, BlockPos pos) =>
    accessor
      .ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == nameof(IBlockAccessor.MarkBlockDirty)
        && pos.Equals(c.GetArguments()[0])
      );

  // Fails when a deposit, a drip or a withdrawal syncs the tank with a redraw packet (mutant: MarkDirty(true) back
  // at any one of TryDeposit, Add, TryWithdraw and OnServerTick): the client exchanges the cell for itself on each.
  [Fact]
  public void The_tank_syncs_without_a_redraw_packet() {
    (ColdBlastFurnaceRig rig, ClientTwin _) = Stand(false);
    Item coke = rig.World.GetItem(new AssetLocation("game:coke"));
    rig.World.Accessor.ClearReceivedCalls();

    Assert.True(
      rig.Hopper.TryDeposit(
        new DummySlot(new ItemStack(coke, 12)),
        wholeStack: true
      )
    );
    for (int i = 0; i < 3; i++) {
      rig.Hopper.Api.World.Calendar.Add((float)FurnaceClock.Second);
      ReflectionHelpers.Invoke(rig.Hopper, "OnServerTick", 1f);
    }
    int dripped = 12 - rig.Hopper.TankCount;
    Assert.NotEmpty(rig.Hopper.TryWithdraw());

    Assert.True(dripped > 0, "the tank dripped nothing");
    Assert.Equal(0, Redraws(rig.World.Accessor, rig.Hopper.Pos));
  }

  // Deposits into the server's tank and hands the twin the tree as a packet carries it: serialized, so the twin
  // shares no stack with the server.
  private static void TipSent(
    ColdBlastFurnaceRig rig,
    ClientTwin twin,
    string code,
    int count
  ) {
    Item item = rig.World.GetItem(new AssetLocation(code));
    Assert.True(
      rig.Hopper.TryDeposit(
        new DummySlot(new ItemStack(item, count)),
        wholeStack: true
      )
    );
    var tree = new TreeAttribute();
    rig.Hopper.ToTreeAttributes(tree);
    twin.Twin.FromTreeAttributes(
      TreeAttribute.CreateFromBytes(tree.ToBytes()),
      rig.World.ClientApi.World
    );
  }

  // Fails when the client takes a changed heap without redrawing (mutant: the redraw in FromTreeAttributes dropped),
  // or redraws for a deposit that leaves the heap's step (mutant: the tank's count in HeapDrawn).
  [Fact]
  public void The_client_redraws_the_hopper_only_when_its_heap_changes() {
    (ColdBlastFurnaceRig rig, ClientTwin twin) = Stand(false);
    IBlockAccessor client = rig.World.ClientApi.World.BlockAccessor;
    BlockPos pos = rig.Hopper.Pos;
    client.ClearReceivedCalls();

    TipSent(rig, twin, "game:coke", 12);
    int filled = Redraws(client, pos);
    TipSent(rig, twin, "game:coke", 1);
    int sameStep = Redraws(client, pos) - filled;
    TipSent(rig, twin, "game:coke", 60);
    int stepped = Redraws(client, pos) - filled - sameStep;

    Assert.Equal(1, filled);
    Assert.Equal(0, sameStep);
    Assert.Equal(1, stepped);
  }

  // Fails when an empty tank draws a heap (mutant: the tank test dropped), and when the heap's pieces carry no
  // resolved faces textured with the tank's stock.
  [Fact]
  public void The_heap_pieces_carry_faces_textured_with_the_tank_stock() {
    (ColdBlastFurnaceRig rig, ClientTwin twin) = Stand(false);
    var door = (BlockEntityTunnelDoor)twin.Twin;
    ITesselatorAPI tesselator = CountingTesselator();

    door.OnTesselation(_pool, tesselator);
    int emptyDraws = _shapes.Count;
    Tip(rig, twin, "game:coke", 150);
    door.OnTesselation(_pool, tesselator);

    Assert.Equal(0, emptyDraws);
    Shape heap = Assert.Single(_shapes);
    Assert.NotEmpty(heap.Elements);
    Assert.All(heap.Elements, e => Assert.True(e.HasFaces(), e.Name));
    Assert.All(
      heap.Elements.SelectMany(e => e.FacesResolved).Where(f => f != null),
      f => Assert.Equal("game:coke", f.Texture)
    );
  }

  // Fails when the plate surface drifts from the shape's charge plate (mutant: the plate's tilt sign flipped): the
  // tilt and the pivot are the ones the cold blast and cupola tops carry on their ChargePlate elements.
  [Theory]
  [InlineData("coldblasttop")]
  [InlineData("cupolatop")]
  public void The_plate_surface_is_the_charge_plate_of_the_shape(string shape) {
    JObject top = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          shape + ".json"
        )
      )
    );
    JToken[] plate =
    [
      .. top.Descendants()
        .OfType<JObject>()
        .Where(e => ((string?)e["name"] ?? "").StartsWith("ChargePlate")),
    ];

    Assert.NotEmpty(plate);
    Assert.All(
      plate,
      e => {
        Assert.Equal(ChargeHeap.Plate.TiltX, (float)e["rotationX"]!);
        Assert.Equal(ChargeHeap.Plate.X, (double)e["rotationOrigin"]![0]!);
        Assert.Equal(ChargeHeap.Plate.TopY, (double)e["rotationOrigin"]![1]!);
        Assert.Equal(ChargeHeap.Plate.PivotZ, (double)e["rotationOrigin"]![2]!);
      }
    );
  }

  // Fails when the mesh is not tilted with the plate (mutant: rotated the other way): compared vertex by vertex
  // with the same elements tilted by the tesselator.
  [Fact]
  public void The_heap_is_tilted_with_the_plate() {
    (ColdBlastFurnaceRig rig, ClientTwin twin) = Stand(true);
    var door = (BlockEntityTunnelDoor)twin.Twin;
    ITesselatorAPI real = rig.World.ClientApi.Tesselator;
    Tip(rig, twin, "iiex:burden", 150);

    door.OnTesselation(_pool, real);

    MeshData drawn = _added.Last();
    Item burden = rig.World.GetItem(new AssetLocation("iiex:burden"));
    var positions = new Dictionary<string, TextureAtlasPosition> {
      [burden.Code.ToString()] = new TextureAtlasPosition(),
    };
    ShapeElement[] flat = ChargeHeap.Elements(
      ChargeHeap.Pieces(
        burden.Code.ToString(),
        BedRole.Burden,
        ChargeHeap.Steps,
        door.HeapSeed,
        ChargeHeap.Plate
      ),
      burden.Code.ToString(),
      BedRole.Burden,
      positions,
      ChargeHeap.Plate
    );
    foreach (ShapeElement e in flat) {
      e.RotationOrigin =
      [
        ChargeHeap.Plate.X,
        ChargeHeap.Plate.TopY,
        ChargeHeap.Plate.PivotZ,
      ];
      e.RotationX = ChargeHeap.Plate.TiltX;
    }
    real.TesselateShape(
      "reference",
      new Shape { Elements = flat, Textures = [] },
      out MeshData reference,
      new BlockEntityBeddingFloor.LayerTextures(positions)
    );

    Assert.Equal(reference.VerticesCount, drawn.VerticesCount);
    Assert.True(drawn.VerticesCount > 0);
    Assert.Equal(Sorted(reference), Sorted(drawn));
  }

  private static string[] Sorted(MeshData mesh) =>
    [
      .. Enumerable
        .Range(0, mesh.VerticesCount)
        .Select(i =>
          string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{mesh.xyz[i * 3]:0.###} {mesh.xyz[i * 3 + 1]:0.###} {mesh.xyz[i * 3 + 2]:0.###}"
          )
        )
        .Order(),
    ];

  #endregion
}
