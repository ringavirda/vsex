using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where the shear draws its held piece and when its drive loop plays.</summary>
public class ShearPieceLayoutTests {
  private static Shape Shear() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "shear.json"
        )
      )
    )!;

  // Fails when the seat lies off the edge of the fixed blade or under the stock rest's top (mutant: BladeBedY 11).
  [Fact]
  public void The_seat_lies_at_the_height_of_the_blade_edge_and_the_stock_rest() {
    Shape shape = Shear();
    float edge = (float)shape.GetElementByName("BladeBottomLand").To[1];
    float rest = (float)shape.GetElementByName("RestBar").To[1];

    Assert.Equal(edge, ShearPieceLayout.Seat.Y, 0.01f);
    Assert.Equal(rest, ShearPieceLayout.Seat.Y, 0.01f);
  }

  // Fails when the seat sits off the fixed blade: across the edge or beyond the nest's blades
  // (mutants: BladeCentreZ 14; NestCentreX -8).
  [Fact]
  public void The_held_piece_lies_across_the_fixed_blade_in_the_nest() {
    ShapeElement edge = Shear().GetElementByName("BladeBottomLand");
    WorkPiece piece = WorkPiece.Fresh(Stock.Bloom);
    ShearPiecePlacement seat = ShearPieceLayout.Seat;

    Assert.InRange(seat.Z, (float)edge.From[2], (float)edge.To[2] + 0.02f);
    Assert.InRange(
      seat.X - piece.Width / 2f,
      (float)edge.From[0],
      (float)edge.To[0]
    );
    Assert.InRange(
      seat.X + piece.Width / 2f,
      (float)edge.From[0],
      (float)edge.To[0]
    );
  }

  // Fails when a frame's angle step does not move the drawn speed toward its rate (mutant: DrawnSpeed returns current).
  [Fact]
  public void The_drawn_speed_follows_the_shaft_s_steps_either_way() {
    Assert.Equal(1f, ShearPieceLayout.DrawnSpeed(0f, 0.2, 0.05f), 0.0001f);
    Assert.Equal(1f, ShearPieceLayout.DrawnSpeed(0f, -0.2, 0.05f), 0.0001f);
    Assert.Equal(2f, ShearPieceLayout.DrawnSpeed(2f, 0.1, 0.05f), 0.0001f);
    Assert.Equal(3f, ShearPieceLayout.DrawnSpeed(3f, 1.0, 0f));
  }

  // Fails when a standing shaft plays the loop or a turning one does not (mutant: LoopOn true).
  [Theory]
  [InlineData(0f, false)]
  [InlineData(0.04f, false)]
  [InlineData(0.5f, true)]
  [InlineData(2.33f, true)]
  public void The_loop_plays_only_while_the_shaft_turns(
    float speed,
    bool plays
  ) => Assert.Equal(plays, ShearPieceLayout.LoopOn(speed));

  // Fails when the running loop plays another clip than the shaft's, or at another level or low-pass than the one
  // set (mutant: ExSounds.GearboxTurn at 0.5f).
  [Fact]
  public void The_running_loop_is_the_shaft_turn_sound_at_the_set_level() {
    var loop = (ExSoundLoop)
      ReflectionHelpers.GetField(new BlockEntityShear(), "_rumble")!;
    Assert.Equal(
      IiexSounds.ShaftTurn,
      (AssetLocation)ReflectionHelpers.GetField(loop, "_sound")!
    );
    Assert.Equal(0.15f, loop.Volume, 3);
    Assert.Equal(ExSoundLoop.LowPassForHz(2500f), loop.LowPass, 3);
  }

  // Fails when a piece with cuts to take does not lie with one product's length past the edge, or one with none left is
  // not centred on it (mutants: the offset 0; lengthVx / cutsLeft replaced by lengthVx).
  [Theory]
  [InlineData(80f, 4, -20f)]
  [InlineData(60f, 3, -10f)]
  [InlineData(20f, 1, 10f)]
  [InlineData(80f, 0, 0f)]
  public void A_piece_lies_with_one_products_length_past_the_edge(
    float length,
    int cutsLeft,
    float centre
  ) =>
    Assert.Equal(centre, ShearPieceLayout.CentreOffsetZ(length, cutsLeft), 3);

  // Fails when the laid mesh is not turned to run across the blades, set on the blade's height or carried the
  // product's length past the edge (mutants: the turn removed; the lift removed; the offset removed).
  [Fact]
  public void A_mesh_is_laid_across_the_blades_on_the_edge() {
    var mesh = new MeshData(4, 0);
    mesh.AddVertex(0.1f, 0.2f, 0.45f, 0f, 0f);
    mesh.AddVertex(0.9f, 0.3f, 0.55f, 0f, 0f);

    MeshData laid = ShearPieceMesh.Lay(mesh, 4);

    float[] lo = [float.MaxValue, float.MaxValue, float.MaxValue];
    float[] hi = [float.MinValue, float.MinValue, float.MinValue];
    for (int i = 0; i < laid.VerticesCount; i++)
      for (int a = 0; a < 3; a++) {
        lo[a] = System.Math.Min(lo[a], laid.xyz[i * 3 + a]);
        hi[a] = System.Math.Max(hi[a], laid.xyz[i * 3 + a]);
      }
    Assert.Equal(0.8f, hi[2] - lo[2], 3);
    Assert.Equal(0.1f, hi[0] - lo[0], 3);
    Assert.Equal(0f, lo[1], 3);
    Assert.Equal(0.5f, (lo[0] + hi[0]) / 2f, 3);
    Assert.Equal(0.5f + (0.8f / 4f - 0.4f), (lo[2] + hi[2]) / 2f, 3);
    Assert.Equal(0.1f, mesh.xyz[0], 3);
  }

  private static readonly string[] ShippedInputs = ShippedJobInputs();

  private static string[] ShippedJobInputs() =>
    [.. ShearStationTests.Cuts().Select(j => j.Input).Distinct()];

  public static IEnumerable<object[]> JobInputs() =>
    ShippedInputs.Select(i => new object[] { i });

  // Fails when a held piece of a job has no mesh to draw, the plain products among them (mutant: SourceOf answers None
  // for an item that is not a stock piece).
  [Theory]
  [MemberData(nameof(JobInputs))]
  public void Every_piece_a_job_takes_has_a_mesh_to_draw(string input) {
    var world = new TestWorld();
    var held = new ItemStack(world.RegisterItem(input));

    Assert.NotEqual(ShearPieceSource.None, ShearPieceMesh.SourceOf(held));
  }

  // Fails when a stock piece is not drawn as its stage (mutant: SourceOf answers Item for it).
  [Fact]
  public void A_stock_piece_is_drawn_as_its_stage() {
    var item = new ItemStockPiece {
      Code = new AssetLocation("iiex:stock-pile2"),
    };
    var held = new ItemStack(item);
    WorkPiece.Fresh(Stock.Pile2).ToStack(held);

    Assert.Equal(ShearPieceSource.Stage, ShearPieceMesh.SourceOf(held));
  }
}
