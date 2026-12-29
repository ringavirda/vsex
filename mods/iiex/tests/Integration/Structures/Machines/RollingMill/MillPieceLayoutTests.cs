using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where the piece is drawn as it goes through the rolling mill's rolls.</summary>
public class MillPieceLayoutTests {
  private const float Length = 100f;
  private const float LengthIn = 60f;

  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    BlockPos Pos
  ) Mill() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("n");
    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    return (world, mill, pos);
  }

  private static ItemStack Piece(TestWorld world) {
    var stack = new ItemStack(world.RegisterItem("iiex:stock-bloom"));
    WorkPiece.Fresh(Stock.Bloom).ToStack(stack);
    return stack;
  }

  // Fails when the entry segment is taken from the pass length instead of the incoming length.
  [Fact]
  public void At_the_bite_the_whole_piece_lies_on_the_input_side() {
    PassSegments s = MillPieceLayout.Segments(Length, Length, LengthIn);

    Assert.Equal(LengthIn, s.Entry, 3);
    Assert.Equal(0f, s.Exit, 3);
  }

  // Fails when the exit segment is read as the incoming length times progress.
  [Fact]
  public void Mid_pass_the_exit_is_the_distance_travelled() {
    PassSegments s = MillPieceLayout.Segments(Length / 2f, Length, LengthIn);

    Assert.Equal(LengthIn / 2f, s.Entry, 3);
    Assert.Equal(Length / 2f, s.Exit, 3);
    Assert.Equal(0.5f, MillPieceLayout.Progress(Length / 2f, Length), 3);
  }

  // Fails when the entry keeps a floor above zero.
  [Fact]
  public void At_completion_nothing_is_left_on_the_input_side() {
    PassSegments s = MillPieceLayout.Segments(0f, Length, LengthIn);

    Assert.Equal(0f, s.Entry, 3);
    Assert.Equal(Length, s.Exit, 3);
  }

  // Fails when the segments are not clamped to the pass: a remaining past the length would draw a negative exit.
  [Fact]
  public void A_remaining_past_the_pass_length_draws_the_bite() {
    PassSegments s = MillPieceLayout.Segments(Length * 2f, Length, LengthIn);

    Assert.Equal(LengthIn, s.Entry, 3);
    Assert.Equal(0f, s.Exit, 3);
  }

  // Fails when the segments mirror to the wrong side of the roll line.
  [Theory]
  [InlineData(false, -1f)]
  [InlineData(true, 1f)]
  public void The_entry_lies_on_the_side_the_piece_was_fed_from(
    bool feedFar,
    float side
  ) {
    var (entry, exit) = MillPieceLayout.Spans(
      new PassSegments(40f, 20f),
      feedFar
    );

    Assert.Equal(MillPieceLayout.RollLineZ + side * 20f, entry.Centre, 3);
    Assert.Equal(MillPieceLayout.RollLineZ - side * 10f, exit.Centre, 3);
    Assert.Equal(40f, entry.Length, 3);
    Assert.Equal(20f, exit.Length, 3);
  }

  // Fails when the resting place keeps to the deck cell's middle, mirrors with the feed side, or leaves the table.
  [Theory]
  [InlineData(false, 20f, 8f, 0.0, 0.625)]
  [InlineData(true, 20f, 8f, 0.0, -0.625)]
  [InlineData(false, 8f, 0f, -0.5, 0.5625)]
  [InlineData(true, 100f, 12f, 0.25, -0.75)]
  public void A_rolled_piece_rests_along_the_output_deck(
    bool feedFar,
    float length,
    float grooveX,
    double x,
    double z
  ) {
    var (rx, rz) = MillPieceLayout.RestingOffset(grooveX, length, feedFar);

    Assert.Equal(x, rx, 3);
    Assert.Equal(z, rz, 3);
  }

  // Fails when a step of any size lowers the remaining with the run at a stand.
  [Fact]
  public void The_drawn_piece_holds_while_the_run_stands() {
    Assert.Equal(40f, MillPieceLayout.Advance(40f, 0f, 3.7f), 3);
  }

  // Fails when the step's sign is kept: a reversed run would push the piece back.
  [Fact]
  public void A_reversed_run_still_draws_forward() {
    Assert.Equal(40f - 3.7f, MillPieceLayout.Advance(40f, -1f, 3.7f), 3);
    Assert.Equal(40f - 3.7f, MillPieceLayout.Advance(40f, 1f, 3.7f), 3);
  }

  // Fails when the remaining is allowed below zero.
  [Fact]
  public void The_drawn_piece_never_passes_the_end() {
    Assert.Equal(0f, MillPieceLayout.Advance(1f, 10f, 3.7f), 3);
  }

  // Fails when the pass length, the groove or the side fed from is left out of the tree.
  [Fact]
  public void The_pass_length_survives_a_sync() {
    var (world, mill, pos) = Mill();
    MpRunSeed.Turn(world, pos, -2f);
    Assert.True(
      mill.BeginPass(0.25f, 3f, 80f, 1100f, 3.7f, Piece(world), grooveX: 1.8f)
    );
    mill.AdvancePass(0.25f, 2f);
    Assert.True(mill.Remaining < 80f);
    var tree = new TreeAttribute();
    mill.ToTreeAttributes(tree);

    var (_, loaded, _) = Mill();
    loaded.FromTreeAttributes(tree, world.World);

    Assert.Equal(80f, loaded.PassLength, 3);
    Assert.Equal(1.8f, loaded.GrooveX, 3);
    Assert.True(loaded.FedFar);
  }

  // Fails when the side is taken from the run's sign the wrong way round.
  [Fact]
  public void A_forward_run_is_fed_from_the_near_deck() {
    var (world, mill, pos) = Mill();
    MpRunSeed.Turn(world, pos, 2f);
    mill.BeginPass(0.25f, 3f, 80f, 1100f, 3.7f, Piece(world));

    Assert.False(mill.FedFar);
  }

  // Fails when the draw is offered with no pass, or the drawn remaining is not the synced one at a sync.
  [Fact]
  public void The_piece_is_drawn_only_while_a_pass_runs_and_from_the_synced_remaining() {
    var (world, mill, _) = Mill();
    Assert.Null(mill.PieceDraw);

    mill.BeginPass(0.25f, 3f, 80f, 1100f, 3.7f, Piece(world));
    var tree = new TreeAttribute();
    mill.ToTreeAttributes(tree);
    var (clientWorld, client, _) = Mill();
    client.FromTreeAttributes(tree, clientWorld.World);

    MillPieceDraw? draw = client.PieceDraw;
    Assert.NotNull(draw);
    Assert.Equal(80f, draw!.Remaining, 3);
    Assert.Equal(1100f, draw.TempC, 3);
  }

  // A completed mill and its twin with a piece of the form in the rolls, the twin synced and drawn.
  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    ClientTwin Twin
  ) Rolled(
    StockForm form,
    string? family,
    float tempC = 1100f,
    string? orientation = null
  ) {
    var (world, mill, twin) = MotionMills.MotionTwin(orientation);
    var item = new ItemStockPiece {
      Code = new AssetLocation("iiex:stock-" + form.Name),
      ItemId = 9000,
    };
    world.Register(item);
    // The base shape's box: the form's width, thickness and length about (8, 0, 8).
    var raw = new MeshData(8, 8);
    for (int corner = 0; corner < 8; corner++)
      raw.AddVertex(
        0.5f + ((corner & 1) == 0 ? -1 : 1) * form.BaseWidth / 32f,
        (corner & 2) == 0 ? 0f : form.BaseThickness / 16f,
        0.5f + ((corner & 4) == 0 ? -1 : 1) * form.BaseLength / 32f,
        0,
        0
      );
    // In place of the drawing tesselator, which has no mesh for a bare item.
    var tesselator = Substitute.For<ITesselatorAPI>();
    world.ClientApi.Tesselator.Returns(tesselator);
    tesselator
      .When(t => t.TesselateItem(Arg.Any<Item>(), out Arg.Any<MeshData>()))
      .Do(call => call[1] = raw);
    var stack = new ItemStack(item);
    (WorkPiece.Fresh(form) with { Family = family }).ToStack(stack);
    Assert.True(mill.BeginPass(0.25f, 3f, 80f, tempC, 3.7f, stack, 5f));
    Assert.True(twin.Sync());
    twin.DrawMotion();
    return (world, mill, twin);
  }

  // Fails when a segment is drawn elsewhere than the roll line, its groove, bed, span or the block's turn put it,
  // is not turned broadside, leaves its box, or its pose allocates.
  [Theory]
  [InlineData("bloom", null, "n")]
  [InlineData("bloom", null, "w")]
  [InlineData("pile4", "flatwide", "s")]
  [InlineData("pile4", "flatwide", "e")]
  public void The_pieces_ride_the_rolls(
    string name,
    string? family,
    string orientation
  ) {
    StockForm form = StockFormRegistry.Shared.All[name];
    var (world, _, twin) = Rolled(form, family, 1100f, orientation);
    using var scope = world;
    var mill = (BlockEntityRollingMill)twin.Twin;
    IReadOnlyList<MotionPart> parts = Pieces(twin);
    Assert.Equal(2, parts.Count);
    float turn = mill.Block.Shape.rotateY * GameMath.DEG2RAD;
    MillPieceDraw first = mill.PieceDraw!;
    Assert.Equal(family != null, form.IsBroadsideOn(first.Entry.Family));

    float step = first.Remaining / 190f / 3.7f;
    for (int frame = 0; frame < 200; frame++) {
      MillPieceDraw draw = mill.PieceDraw!;
      var spans = MillPieceLayout.Spans(
        MillPieceLayout.Segments(
          draw.Remaining,
          draw.Length,
          draw.Entry.Length
        ),
        draw.FeedFar
      );
      foreach (
        var (part, span, piece) in new[]
        {
          (parts[0], spans.Entry, draw.Entry),
          (parts[1], spans.Exit, draw.Exit),
        }
      ) {
        Matrix4x4 ours = part.InCell();
        MeshData mesh = part.Mesh;
        PiecePlacement? at = MillPieceLayout.Place(
          span,
          piece.Length,
          draw.GrooveX,
          draw.BedY
        );
        var drawn = new Vector3[mesh.VerticesCount];
        for (int v = 0; v < mesh.VerticesCount; v++)
          drawn[v] = Vector3.Transform(
            new Vector3(
              mesh.xyz[v * 3],
              mesh.xyz[v * 3 + 1],
              mesh.xyz[v * 3 + 2]
            ),
            ours
          );
        if (at is not { } seat) {
          Assert.All(drawn, point => Assert.Equal(drawn[0], point));
          continue;
        }
        bool across = piece.Form.IsBroadsideOn(piece.Family);
        float[] chain = new Matrixf()
          .Translate(0.5f, 0f, 0.5f)
          .RotateY(turn)
          .Translate(-0.5f, 0f, -0.5f)
          .Translate(seat.X / 16f, seat.Y / 16f, seat.Z / 16f)
          .RotateY(across ? MathF.PI / 2f : 0f)
          .Scale(across ? seat.StretchZ : 1f, 1f, across ? 1f : seat.StretchZ)
          .Translate(-0.5f, 0f, -0.5f)
          .Values;
        for (int v = 0; v < mesh.VerticesCount; v++) {
          float[] expected = Mat4f.MulWithVec4(
            chain,
            [mesh.xyz[v * 3], mesh.xyz[v * 3 + 1], mesh.xyz[v * 3 + 2], 1f]
          );
          var want = new Vector3(expected[0], expected[1], expected[2]);
          Assert.True(
            Vector3.Distance(want, drawn[v]) < 0.01f / 16f,
            $"frame {frame}: {want} drawn at {drawn[v]}"
          );
          var inWorld = new Vec3d(
            mill.Pos.X + drawn[v].X,
            mill.Pos.InternalY + drawn[v].Y,
            mill.Pos.Z + drawn[v].Z
          );
          Assert.True(
            part.Reach.Clone()
              .GrowBy(0.001, 0.001, 0.001)
              .Contains(inWorld.X, inWorld.Y, inWorld.Z),
            $"frame {frame}: {inWorld} outside {part.Reach}"
          );
        }
      }
      mill.StepDrawn(step, 1f / 60f);
    }
    Assert.Equal(0f, mill.DrawnRemaining);

    long before = GC.GetAllocatedBytesForCurrentThread();
    // By index: enumerating the list would itself allocate.
    for (int i = 0; i < 200; i++) {
      parts[i % 2].InCell();
      parts[i % 2].AskGlow();
    }
    Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
  }

  private static IReadOnlyList<MotionPart> Pieces(ClientTwin twin) =>
    [.. twin.DrawMotion().Parts.Where(part => part.WorkItem)];

  // Fails when a sync that changes nothing uploads the pieces again, or a finished pass leaves them standing.
  [Fact]
  public void The_pieces_are_drawn_anew_only_when_the_pass_changes() {
    var (world, mill, twin) = Rolled(
      StockFormRegistry.Shared.All["bloom"],
      null
    );
    using var scope = world;
    IReadOnlyList<MotionPart> drawn = Pieces(twin);

    mill.MarkDirty(true);
    Assert.True(twin.Sync());
    Assert.Equal(drawn, Pieces(twin));

    ReflectionHelpers.SetField(mill, "_remaining", 0f);
    mill.MarkDirty(true);
    Assert.True(twin.Sync());
    Assert.Empty(Pieces(twin));
  }

  // Fails when a pass that differs only in this number keeps the last drawing.
  [Theory]
  [InlineData("groove")]
  [InlineData("length")]
  [InlineData("side")]
  [InlineData("gap")]
  [InlineData("gauge")]
  public void A_pass_that_differs_is_drawn_anew(string differs) {
    var (world, mill, twin) = Rolled(
      StockFormRegistry.Shared.All["bloom"],
      null
    );
    using var scope = world;
    // A piece already half-stepped to the pending gap leaves the rolls at that gap whatever its own gauge.
    if (differs == "gauge") {
      MillPieceDraw fed = mill.PieceDraw!;
      (fed.Entry with { Gap = 0.5f }).ToStack(fed.Stack);
      ReflectionHelpers.SetField(mill, "_pendingGap", 0.5f);
      mill.MarkDirty(true);
      Assert.True(twin.Sync());
    }
    MotionPart drawn = Pieces(twin)[0];
    MillPieceDraw before = mill.PieceDraw!;

    switch (differs) {
      case "groove":
        ReflectionHelpers.SetField(mill, "_grooveX", 11f);
        break;
      case "length":
        ReflectionHelpers.SetField(mill, "_length", before.Length + 8f);
        break;
      case "side":
        ReflectionHelpers.SetField(mill, "_feedFar", !before.FeedFar);
        break;
      case "gap":
        ReflectionHelpers.SetField(mill, "_pendingGap", 0.5f);
        break;
      default:
        (before.Entry with { Thickness = before.Entry.Thickness + 1f }).ToStack(
          before.Stack
        );
        break;
    }
    mill.MarkDirty(true);
    Assert.True(twin.Sync());
    if (differs == "gauge")
      Assert.Equal(before.Exit, mill.PieceDraw!.Exit);
    Assert.NotSame(drawn, Pieces(twin)[0]);
  }

  // Fails when a piece the tesselator has no mesh for is drawn, or keeps the last drawing.
  [Fact]
  public void A_piece_with_no_mesh_draws_nothing() {
    var (world, mill, twin) = Rolled(
      StockFormRegistry.Shared.All["bloom"],
      null
    );
    using var scope = world;
    world
      .ClientApi.Tesselator.When(t =>
        t.TesselateItem(Arg.Any<Item>(), out Arg.Any<MeshData>())
      )
      .Do(call => call[1] = null);

    ReflectionHelpers.SetField(mill, "_grooveX", 11f);
    mill.MarkDirty(true);
    Assert.True(twin.Sync());
    Assert.Empty(Pieces(twin));
  }

  // Fails when the drawn pieces take the held colour of a surface, or no heat at all.
  [Theory]
  [MemberData(
    nameof(HeatShaderDrawTests.Heats),
    MemberType = typeof(HeatShaderDrawTests)
  )]
  public void The_mill_s_piece_goes_white(float tempC, int glow) {
    var (world, _, twin) = Rolled(
      StockFormRegistry.Shared.All["bloom"],
      null,
      tempC
    );
    using var scope = world;
    Assert.Equal(2, Pieces(twin).Count);
    Assert.All(
      Pieces(twin),
      part => HeatShaderDrawTests.AssertWorkDrawn(part, tempC, glow)
    );
  }

  private static float[] Seated(bool across, float stretch, float x, float z) {
    // A span as long as the mesh times the stretch, at the origin of the authored frame.
    Vector3 at = Vector3.Transform(
      new Vector3(8f / 16f + x, 0f, 8f / 16f + z),
      InBlocks(
        MillPieceLayout.Pose(
          new SegmentSpan(0f, 16f * stretch),
          16f,
          0f,
          0f,
          across
        )
      )
    );
    return [at.X, at.Y, at.Z];
  }

  private static Matrix4x4 InBlocks(Matrix4x4 pose) {
    pose.Translation /= 16f;
    return pose;
  }

  // Fails when a piece lying across the barrel is not turned a quarter at its seat (mutant: AcrossTurnRad 0, or Pose ignoring
  // across): the mesh's z, the plate's width, must run along the barrel (world x), its x along the pass (world z), stretched to the segment.
  [Fact]
  public void A_piece_across_the_barrel_is_turned_so_its_x_runs_along_the_pass() {
    float[] length = Seated(true, 3f, 1f, 0f);
    float[] width = Seated(true, 3f, 0f, 1f);

    Assert.Equal(0f, length[0], 3);
    Assert.Equal(3f, Math.Abs(length[2]), 3);
    Assert.Equal(1f, Math.Abs(width[0]), 3);
    Assert.Equal(0f, width[2], 3);
  }

  // Fails when a mesh drawn along z is turned or stretched across (mutant: across always true).
  [Fact]
  public void A_piece_drawn_along_z_is_stretched_along_the_pass_unturned() {
    float[] length = Seated(false, 3f, 0f, 1f);
    float[] width = Seated(false, 3f, 1f, 0f);

    Assert.Equal(3f, length[2], 3);
    Assert.Equal(0f, length[0], 3);
    Assert.Equal(1f, width[0], 3);
    Assert.Equal(0f, width[2], 3);
  }
}
