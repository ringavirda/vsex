using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.WorkbenchDrawingTests;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins where the bench draws its bill and its product on the top.</summary>
public class WorkbenchDrawingTests {
  private static ItemStack Stack(
    string code = "game:test",
    int size = 1,
    int fullStack = 64
  ) =>
    new(
      new Item { Code = new AssetLocation(code), MaxStackSize = fullStack },
      size
    );

  private static List<ItemStack?> Grid(params int[] filled) {
    var grid = new List<ItemStack?>(new ItemStack?[25]);
    foreach (int slot in filled)
      grid[slot] = Stack($"game:test-{slot}");
    return grid;
  }

  internal static (float X, float Y, float Z) Apply(
    float[] m,
    float x,
    float y,
    float z
  ) =>
    (
      (m[0] * x) + (m[4] * y) + (m[8] * z) + m[12],
      (m[1] * x) + (m[5] * y) + (m[9] * z) + m[13],
      (m[2] * x) + (m[6] * y) + (m[10] * z) + m[14]
    );

  internal static IEnumerable<(float X, float Y, float Z)> Corners(
    float[] m,
    Vec3f min,
    Vec3f max
  ) {
    foreach (float x in new[] { min.X, max.X })
      foreach (float y in new[] { min.Y, max.Y })
        foreach (float z in new[] { min.Z, max.Z })
          yield return Apply(m, x, y, z);
  }

  internal static (float X, float Z) Unturn(float x, float z, float angle) {
    float[] back = new Matrixf()
      .Translate(0.5f, 0f, 0.5f)
      .RotateYDeg(-angle)
      .Translate(-0.5f, 0f, -0.5f)
      .Values;
    (float ux, _, float uz) = Apply(back, x, 0f, z);
    return (ux, uz);
  }

  // The straight's bill, FK_KF on the grid's row 2: its slots 10, 11, 13 and 14.
  private static readonly int[] Bill = [10, 11, 13, 14];

  // Fails when a pile is drawn wider than its place: it then runs into the pile beside it. The pile shape
  // spans 0.5 to 15.5 voxels of its block.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void Each_pile_stays_on_its_place_on_the_top_in_every_facing(int angle) {
    List<BenchDrawing.Laying> laid = BenchDrawing.Laid(Grid(Bill), null);
    var min = new Vec3f(0.5f / 16f, 0f, 0.5f / 16f);
    var max = new Vec3f(15.5f / 16f, 1f, 15.5f / 16f);

    Assert.Equal(Bill.Length, laid.Count);
    for (int i = 0; i < laid.Count; i++) {
      BenchDrawing.Cell place = BenchDrawing.Places[
        Math.Min(i, BenchDrawing.Places.Count - 1)
      ];
      Assert.Equal(place, laid[i].Cell);
      float[] m = BenchDrawing.Stand(
        min,
        max,
        place.X,
        place.Z,
        0f,
        BenchDrawing.PileScale,
        angle
      );
      foreach ((float x, float y, float z) in Corners(m, min, max)) {
        (float ux, float uz) = Unturn(x, z, angle);
        Assert.InRange(
          ux,
          place.X - (place.Size / 2f) - 1e-4f,
          place.X + (place.Size / 2f) + 1e-4f
        );
        Assert.InRange(
          uz,
          place.Z - (place.Size / 2f) - 1e-4f,
          place.Z + (place.Size / 2f) + 1e-4f
        );
        Assert.InRange(
          y,
          BenchDrawing.TopHeight - 1e-4f,
          BenchDrawing.TopHeight + BenchDrawing.PileScale + 1e-4f
        );
      }
    }
  }

  // Fails when Stand turns the mesh the other way from the shape: the far half of the top lands in the
  // cell the footprint does not declare.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void The_end_of_the_top_lands_in_the_footprints_far_cell_in_every_facing(
    int angle
  ) {
    BenchDrawing.Cell end = BenchDrawing.Places[^1];
    float[] m = BenchDrawing.Stand(
      new Vec3f(0f, 0f, 0f),
      new Vec3f(1f, 1f, 1f),
      end.X,
      end.Z,
      0f,
      end.Size,
      angle
    );
    (float x, _, float z) = Apply(m, 0.5f, 0f, 0.5f);
    Vec3i far = ExOrientation.RotateOffset(new Vec3i(1, 0, 0), angle);

    Assert.Equal(
      (far.X, far.Z),
      ((int)System.MathF.Floor(x), (int)System.MathF.Floor(z))
    );
  }

  private static (float[] Min, float[] Max) Drawn(
    float[] m,
    Vec3f min,
    Vec3f max
  ) {
    var corners = Corners(m, min, max).ToList();
    return (
      [corners.Min(c => c.X), corners.Min(c => c.Y), corners.Min(c => c.Z)],
      [corners.Max(c => c.X), corners.Max(c => c.Y), corners.Max(c => c.Z)]
    );
  }

  // Fails when Lay scales the piece (the helve then draws shorter than its 53.08 voxels), centres it off the
  // slab (x 1..32, z 2..14 voxels) or lays a side but the thinnest up; the bounds are the helve casting's.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void Lay_draws_the_helve_at_true_size_centred_on_the_slab(int angle) {
    var min = new Vec3f(0f, 0f, -10f / 16f);
    var max = new Vec3f(16f / 16f, 7.08f / 16f, 43.08f / 16f);

    float[] m = BenchDrawing.Lay(min, max, angle);
    var unturned = Corners(m, min, max)
      .Select(c => (Unturn(c.X, c.Z, angle), c.Y))
      .ToList();

    float x0 = unturned.Min(c => c.Item1.X);
    float x1 = unturned.Max(c => c.Item1.X);
    float z0 = unturned.Min(c => c.Item1.Z);
    float z1 = unturned.Max(c => c.Item1.Z);
    Assert.Equal(53.08f / 16f, x1 - x0, 3);
    Assert.Equal(16.5f / 16f, (x0 + x1) / 2f, 3);
    Assert.Equal(16f / 16f, z1 - z0, 3);
    Assert.Equal(8f / 16f, (z0 + z1) / 2f, 3);
    Assert.Equal(BenchDrawing.TopHeight, unturned.Min(c => c.Y), 3);
    Assert.Equal(
      BenchDrawing.TopHeight + (7.08f / 16f),
      unturned.Max(c => c.Y),
      3
    );
  }

  // Fails when LayProduct scales a piece the slab holds (the nail machine then draws shorter than its 27
  // voxels), or centres it off the slab.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void LayProduct_draws_a_piece_the_slab_holds_at_true_size(int angle) {
    var min = new Vec3f(0f, 0f, 0f);
    var max = new Vec3f(27f / 16f, 6f / 16f, 9f / 16f);

    float[] m = BenchDrawing.LayProduct(min, max, angle);
    var unturned = Corners(m, min, max)
      .Select(c => (Unturn(c.X, c.Z, angle), c.Y))
      .ToList();

    Assert.Equal(
      27f / 16f,
      unturned.Max(c => c.Item1.X) - unturned.Min(c => c.Item1.X),
      3
    );
    Assert.Equal(
      16.5f / 16f,
      (unturned.Max(c => c.Item1.X) + unturned.Min(c => c.Item1.X)) / 2f,
      3
    );
    Assert.Equal(BenchDrawing.TopHeight, unturned.Min(c => c.Y), 3);
    Assert.Equal(
      BenchDrawing.TopHeight + (6f / 16f),
      unturned.Max(c => c.Y),
      3
    );
  }

  // Fails when LayProduct leaves a piece longer than the slab at true size (it then overhangs the top
  // at each end) or scales it about a point other than the slab's centre (it floats or slides).
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void LayProduct_scales_a_piece_longer_than_the_slab_to_its_length(
    int angle
  ) {
    var min = new Vec3f(0f, 0f, 0f);
    var max = new Vec3f(43.6f / 16f, 8f / 16f, 8f / 16f);

    float[] m = BenchDrawing.LayProduct(min, max, angle);
    var unturned = Corners(m, min, max)
      .Select(c => (Unturn(c.X, c.Z, angle), c.Y))
      .ToList();
    float x0 = unturned.Min(c => c.Item1.X);
    float x1 = unturned.Max(c => c.Item1.X);

    Assert.Equal(BenchDrawing.TopCell.Size, x1 - x0, 3);
    Assert.Equal(16.5f / 16f, (x0 + x1) / 2f, 3);
    Assert.Equal(BenchDrawing.TopHeight, unturned.Min(c => c.Y), 3);
    Assert.Equal(
      BenchDrawing.TopHeight + (8f / 16f * 31f / 43.6f),
      unturned.Max(c => c.Y),
      3
    );
    Assert.Equal(
      8f / 16f,
      (unturned.Max(c => c.Item1.Z) + unturned.Min(c => c.Item1.Z)) / 2f,
      3
    );
  }

  // Fails when Lay ignores the turned-over flag: the helve casting's bottom (source -y) then lies down, on its
  // flanges and lifter boss, with the worked side under it.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void Lay_turns_a_piece_over_about_its_long_axis_when_asked(int angle) {
    var min = new Vec3f(0f, 0f, -10f / 16f);
    var max = new Vec3f(16f / 16f, 7.08f / 16f, 43.08f / 16f);

    float[] turned = BenchDrawing.Lay(min, max, angle, true);
    float[] plain = BenchDrawing.Lay(min, max, angle);

    Assert.Equal(-1f, turned[5], 3);
    Assert.Equal(1f, plain[5], 3);
    (float[] plainMin, float[] plainMax) = Drawn(plain, min, max);
    (float[] turnedMin, float[] turnedMax) = Drawn(turned, min, max);
    for (int i = 0; i < 3; i++) {
      Assert.Equal(plainMin[i], turnedMin[i], 1e-3f);
      Assert.Equal(plainMax[i], turnedMax[i], 1e-3f);
    }
    Assert.Equal(plain[8], turned[8], 1e-3f);
    Assert.Equal(plain[9], turned[9], 1e-3f);
    Assert.Equal(plain[10], turned[10], 1e-3f);
  }

  // Fails when turning over is left on by default: a piece whose route declares nothing then lies on its other
  // side.
  [Fact]
  public void Lay_leaves_a_piece_as_it_is_without_the_flag() {
    var min = new Vec3f(0f, 0f, 0f);
    var max = new Vec3f(2f, 1f, 3f);

    Assert.Equal(
      BenchDrawing.Lay(min, max, 90f),
      BenchDrawing.Lay(min, max, 90f, false)
    );
    Assert.Equal(1f, BenchDrawing.Lay(min, max, 90f)[5], 3);
  }

  // Fails when Clamp scales the blank (the gear blank then draws under its 16 x 4.01 x 16 voxels), grips it off the
  // jaw faces' middle (x 2.75) or the fixed face (z 15.5), or hangs it below the jaws' foot (y 16.5).
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void Clamp_holds_a_gear_blank_at_true_size_between_the_jaw_faces(
    int angle
  ) {
    var min = new Vec3f(0f, 0f, 0f);
    var max = new Vec3f(16f / 16f, 4.01f / 16f, 16f / 16f);

    float[] m = BenchDrawing.Clamp(min, max, angle);
    var unturned = Corners(m, min, max)
      .Select(c => (Unturn(c.X, c.Z, angle), c.Y))
      .ToList();

    float x0 = unturned.Min(c => c.Item1.X);
    float x1 = unturned.Max(c => c.Item1.X);
    float z0 = unturned.Min(c => c.Item1.Z);
    float z1 = unturned.Max(c => c.Item1.Z);
    float y0 = unturned.Min(c => c.Y);
    float y1 = unturned.Max(c => c.Y);
    Assert.Equal(16f / 16f, x1 - x0, 3);
    Assert.Equal(2.75f / 16f, (x0 + x1) / 2f, 3);
    Assert.Equal(4.01f / 16f, z1 - z0, 3);
    Assert.Equal(15.5f / 16f, z0, 3);
    Assert.Equal(16.5f / 16f, y0, 3);
    Assert.Equal(16f / 16f, y1 - y0, 3);
    Assert.True(y1 > 18.95f / 16f);
    Assert.True(z0 >= 14f / 16f);
  }

  // Fails when Clamp centres a narrow blank off the jaw faces (JawsCentreX at the fit volume's middle, 6.25: the
  // blank then stands 3.5 voxels right of x 2.75).
  [Fact]
  public void Clamp_centres_a_narrow_blank_on_the_jaw_faces() {
    var min = new Vec3f(0f, 0f, 0f);
    var max = new Vec3f(4f / 16f, 3f / 16f, 2f / 16f);

    float[] m = BenchDrawing.Clamp(min, max, 0f);
    List<float> xs = [.. Corners(m, min, max).Select(c => 16f * c.X)];

    Assert.Equal(4f, xs.Max() - xs.Min(), 0.01f);
    Assert.Equal(2.75f, (xs.Min() + xs.Max()) / 2f, 0.25f);
  }

  // Fails when Piles keys on the item's first code part, as an ingredient does: black and red bricks lie as
  // one pile.
  [Fact]
  public void Black_and_red_bricks_draw_two_piles_side_by_side() {
    var grid = new List<ItemStack?>(new ItemStack?[25]);
    grid[0] = Stack("game:burnedbrick-black", 3);
    grid[1] = Stack("game:burnedbrick-red", 3);
    grid[2] = Stack("game:burnedbrick-black", 3);

    List<BenchDrawing.Laying> piles = BenchDrawing.Piles(grid);

    Assert.Equal(2, piles.Count);
    Assert.Equal(
      ["game:burnedbrick-black", "game:burnedbrick-red"],
      piles.Select(p => p.Stack.Collectible.Code.ToString()).ToArray()
    );
    Assert.Equal(
      [BenchDrawing.Places[0], BenchDrawing.Places[1]],
      piles.Select(p => p.Cell).ToArray()
    );
  }

  // Fails when a heap draws more copies than items laid: one hammer, whose full stack is one, then draws
  // the full pile of four.
  [Fact]
  public void One_item_laid_draws_one_copy() {
    var grid = new List<ItemStack?>(new ItemStack?[25]);
    grid[3] = Stack("game:hammer-copper", 1, 1);

    List<BenchDrawing.Laying> piles = BenchDrawing.Piles(grid);

    Assert.Equal(1, Assert.Single(piles).Step);
    Assert.Equal(2, BenchDrawing.PileStep(2, 1));
  }

  // Fails when PileScale leaves a dropped brick's ground size (0.2 x its groundTransform scale of 3), or a
  // place is narrower than the 15-voxel pile shape at that scale: the pile then overruns its place.
  [Fact]
  public void A_pile_draws_at_a_dropped_bricks_ground_size() {
    var brick = new Item {
      Code = new AssetLocation("game:burnedbrick-red"),
      GroundTransform = new ModelTransform { ScaleXYZ = new Vec3f(3f, 3f, 3f) },
    };

    Assert.Equal(
      BenchItemMesher.GroundScaleOf(new ItemStack(brick)),
      BenchDrawing.PileScale,
      4
    );
    Assert.All(
      BenchDrawing.Places,
      p => Assert.True(p.Size + 1e-4f >= 15f / 16f * BenchDrawing.PileScale)
    );
  }

  // Fails when a short piece leaves its pile's place, a narrow row is not laid across the bench, a wider one not
  // end to end and then in layers, a layer adds no height, or a single wide piece leaves its place.
  [Fact]
  public void A_row_of_laid_pieces_never_runs_into_itself() {
    var low = new Vec3f(0f, 0f, 0f);
    static Vec3f Size(float x, float y, float z) =>
      new(x / 16f, y / 16f, z / 16f);
    List<(float X, float Y, float Z)> Lain(params Vec3f[] sizes) =>
      [
        .. BenchDrawing
          .LayBeside(
            [
              .. sizes.Select(
                (max, i) => (low, max, BenchDrawing.Places[i % 2])
              ),
            ],
            0f
          )
          .Select((m, i) => BenchDrawing.PosedBox(low, sizes[i], m))
          .Select(b =>
            (
              MathF.Round(b.MidX * 16f, 2),
              MathF.Round(b.Y1 * 16f, 2),
              MathF.Round(b.MidZ * 16f, 2)
            )
          ),
      ];

    Vec3f post = Size(6, 14, 6);
    Assert.Equal([(8f, 16f, 5f), (19f, 16f, 11f)], Lain(post, post));
    Vec3f half = Size(8, 14, 8);
    Assert.Equal([(8f, 16f, 4f), (19f, 16f, 12f)], Lain(half, half));
    Vec3f broad = Size(12, 14, 12);
    Assert.Equal([(9.5f, 16f, 8f), (23.5f, 16f, 8f)], Lain(broad, broad));
    Vec3f full = Size(12, 16, 12);
    Assert.Equal([(8.5f, 16f, 8f), (24.5f, 16f, 8f)], Lain(full, full));
    Vec3f wide = Size(10, 20, 10);
    Assert.Equal(
      [(16.5f, 16f, 8f), (16.5f, 26f, 8f), (16.5f, 36f, 8f), (16.5f, 46f, 8f)],
      Lain(wide, wide, wide, wide)
    );
    // The bearings of the disengaging coupling under its boxes, whatever the order given.
    Vec3f box = Size(9.6f, 9.6f, 4);
    Vec3f bearing = Size(12, 12, 6);
    Assert.Equal(
      [(11.7f, 22f, 8f), (21.3f, 22f, 8f), (10.5f, 16f, 8f), (22.5f, 16f, 8f)],
      Lain(box, box, bearing, bearing)
    );
    // A layer is no longer than the one under it, nor than the bench.
    Vec3f short9 = Size(9, 9, 4);
    Assert.Equal(
      [
        (10.5f, 16f, 8f),
        (22.5f, 16f, 8f),
        (12f, 22f, 8f),
        (21f, 22f, 8f),
        (16.5f, 26f, 8f),
      ],
      Lain(bearing, bearing, short9, short9, short9)
    );
    Vec3f beam = Size(40, 12, 4);
    Vec3f link = Size(20, 12, 4);
    Assert.Equal(
      [(16.5f, 16f, 8f), (16.5f, 20f, 8f), (16.5f, 24f, 8f)],
      Lain(beam, link, link)
    );
    Assert.Equal([(12f, 16f, 8f)], Lain(Size(18, 22, 18)));
    Assert.Empty(BenchDrawing.LayBeside([], 0f));
  }

  // Fails when OnEdge takes a piece whose thinnest side is up, one about as thick as it is wide, or one wider
  // than the top's depth of 12 voxels, or leaves a disc or a plate on its edge.
  [Theory]
  [InlineData(12f, 12f, 6f, true)]
  [InlineData(9.6f, 9.6f, 4f, true)]
  [InlineData(14.8f, 8.13f, 3.6f, true)]
  [InlineData(12f, 6f, 12f, false)]
  [InlineData(10f, 12f, 16f, false)]
  [InlineData(8f, 8f, 16f, false)]
  [InlineData(10f, 16f, 16f, false)]
  [InlineData(30f, 26.13f, 3.4f, false)]
  public void Only_a_piece_on_its_edge_within_the_depth_is_laid_flat(
    float x,
    float y,
    float z,
    bool onEdge
  ) =>
    Assert.Equal(
      onEdge,
      BenchDrawing.OnEdge(
        new Vec3f(0f, 0f, 0f),
        new Vec3f(x / 16f, y / 16f, z / 16f)
      )
    );

  // Fails when Stands takes a piece that already lies, or a disc on its edge, as standing.
  [Theory]
  [InlineData(6f, 14f, 6f, true)]
  [InlineData(8f, 8f, 16f, false)]
  [InlineData(12f, 12f, 6f, false)]
  [InlineData(10f, 16f, 16f, false)]
  public void Only_a_piece_taller_than_long_or_wide_stands(
    float x,
    float y,
    float z,
    bool stands
  ) =>
    Assert.Equal(
      stands,
      BenchDrawing.Stands(
        new Vec3f(0f, 0f, 0f),
        new Vec3f(x / 16f, y / 16f, z / 16f)
      )
    );

  // Fails when a place leaves the raised platform (x 1..24, z 3..12 voxels) or two places overlap: piles then
  // hang over the groove or the rail, or run into each other.
  [Fact]
  public void The_places_lie_on_the_platform_without_overlap() {
    Assert.All(
      BenchDrawing.Places,
      p => {
        Assert.InRange(p.X - (p.Size / 2f), 1f / 16f - 1e-4f, 24f / 16f);
        Assert.InRange(p.X + (p.Size / 2f), 1f / 16f, 24f / 16f + 1e-4f);
        Assert.InRange(p.Z - (p.Size / 2f), 3f / 16f - 1e-4f, 12f / 16f);
        Assert.InRange(p.Z + (p.Size / 2f), 3f / 16f, 12f / 16f + 1e-4f);
      }
    );
    for (int i = 1; i < BenchDrawing.Places.Count; i++)
      Assert.True(
        BenchDrawing.Places[i].X - BenchDrawing.Places[i - 1].X
          >= (BenchDrawing.Places[i].Size + BenchDrawing.Places[i - 1].Size)
            / 2f
            - 1e-4f
      );
  }

  // Fails when the piles beyond the places stop heaping at the last place: they run off the platform or the
  // build throws.
  [Fact]
  public void Piles_beyond_the_places_heap_at_the_last_place() {
    var grid = new List<ItemStack?>(new ItemStack?[25]);
    for (int i = 0; i < 6; i++)
      grid[i] = Stack($"game:test-{i}");

    List<BenchDrawing.Laying> piles = BenchDrawing.Piles(grid);

    Assert.Equal(6, piles.Count);
    Assert.All(
      piles.Skip(BenchDrawing.Places.Count - 1),
      p => Assert.Equal(BenchDrawing.Places[^1], p.Cell)
    );
  }

  // Fails when the step follows one slot's count: 10 + 7 laid in two slots is 17 of 64, over a quarter, and
  // the pile stays at its first size.
  [Fact]
  public void A_pile_sizes_from_the_items_total_across_slots() {
    var grid = new List<ItemStack?>(new ItemStack?[25]);
    grid[3] = Stack("game:burnedbrick-red", 10);
    grid[9] = Stack("game:burnedbrick-red", 7);

    Assert.Equal(2, BenchDrawing.Piles(grid).Single().Step);
  }

  // Fails when PileStep moves a step off the quarters of a full stack.
  [Theory]
  [InlineData(1, 1)]
  [InlineData(16, 1)]
  [InlineData(17, 2)]
  [InlineData(32, 2)]
  [InlineData(33, 3)]
  [InlineData(48, 3)]
  [InlineData(49, 4)]
  [InlineData(64, 4)]
  public void The_pile_steps_at_the_quarters_of_a_full_stack(
    int total,
    int step
  ) => Assert.Equal(step, BenchDrawing.PileStep(total, 64));

  // Fails when Laid keeps the grid beside the product: the product is then drawn with the grid's pile.
  [Fact]
  public void The_product_replaces_the_grid_when_there_is_one() {
    ItemStack product = Stack();

    List<BenchDrawing.Laying> laid = BenchDrawing.Laid(Grid(Bill), product);

    Assert.Single(laid);
    Assert.Same(product, laid[0].Stack);
    Assert.Equal(BenchDrawing.ProductCell, laid[0].Cell);
  }

  // Fails when Laid draws a pile for an empty grid.
  [Fact]
  public void An_empty_grid_with_no_product_adds_nothing() {
    Assert.Empty(BenchDrawing.Laid(Grid(), null));
  }

  // Fails when the mesher lets the shape's texture override the item's own: an item with both draws the
  // shape's on the top.
  [Theory]
  [InlineData(true, "iiex:textures/item/own")]
  [InlineData(false, "iiex:textures/item/shape")]
  public void The_mesher_takes_the_items_own_texture_before_its_shapes(
    bool ownTexture,
    string expected
  ) {
    ICoreClientAPI capi = Substitute.For<ICoreClientAPI>();
    TextureSourceProbe.Arm(capi);
    var item = new Item();
    TextureSourceProbe.Dress(item, ownTexture);

    new BenchItemMesher(capi).Mesh(new ItemStack(item));

    Assert.Equal(
      new AssetLocation(expected),
      TextureSourceProbe.Resolved(capi)
    );
  }

  // Fails when the mesher tesselates an item again on every call: each click on the bench would rebuild the
  // held piece's mesh on the client tick.
  [Fact]
  public void An_item_is_tesselated_once_for_every_draw_of_it() {
    ICoreClientAPI capi = Substitute.For<ICoreClientAPI>();
    TextureSourceProbe.Arm(capi);
    var item = new Item { Code = new AssetLocation("iiex:probe") };
    TextureSourceProbe.Dress(item, true);
    var mesher = new BenchItemMesher(capi);

    MeshData? first = mesher.Mesh(new ItemStack(item));
    MeshData? second = mesher.Mesh(new ItemStack(item));

    Assert.NotSame(first, second);
    Assert.Single(
      capi.Tesselator.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "TesselateItem")
    );
  }

  // Fails when Forget leaves the kept meshes: a test that stubs the tessellator would draw an earlier test's mesh.
  [Fact]
  public void Forgetting_a_client_tesselates_its_items_afresh() {
    ICoreClientAPI capi = Substitute.For<ICoreClientAPI>();
    TextureSourceProbe.Arm(capi);
    var item = new Item { Code = new AssetLocation("iiex:probe-forgotten") };
    TextureSourceProbe.Dress(item, true);
    var mesher = new BenchItemMesher(capi);

    mesher.Mesh(new ItemStack(item));
    BenchItemMesher.Forget(capi);
    mesher.Mesh(new ItemStack(item));

    Assert.Equal(
      2,
      capi.Tesselator.ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "TesselateItem")
    );
  }

  // Fails when a stage shape is tesselated again on every call: each click on the bench would rebuild the
  // seated blank's mesh on the client tick.
  [Fact]
  public void A_stage_shape_is_tesselated_once_for_every_draw_of_it() {
    ICoreClientAPI capi = Substitute.For<ICoreClientAPI>();
    TextureSourceProbe.Arm(capi);
    IAsset asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<Newtonsoft.Json.JsonSerializerSettings>())
      .Returns(new Shape { Elements = [new ShapeElement { Name = "a" }] });
    capi.Assets.TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(asset);
    var item = new Item { Code = new AssetLocation("iiex:probe-stage") };
    TextureSourceProbe.Dress(item, true);
    var mesher = new BenchItemMesher(capi);

    mesher.Mesh(new ItemStack(item), "iiex:item/worked/probe-1");
    mesher.Mesh(new ItemStack(item), "iiex:item/worked/probe-1");

    Assert.Single(
      capi.Tesselator.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "TesselateShape")
    );
  }

  // Fails when the piece measure parses a shape again on every call: each click on the bench would read the
  // blank's shape file twice on the server and once more on the client.
  [Fact]
  public void A_shape_is_read_once_for_every_measure_of_it() {
    int reads = 0;
    var read = BenchPiece.Load;
    BenchPiece.Load = (_, _) => {
      reads++;
      return new Shape {
        Elements =
        [
          new ShapeElement
          {
            Name = "a",
            From = [0, 0, 0],
            To = [4, 4, 4],
          },
        ],
      };
    };
    try {
      ICoreAPI api = Substitute.For<ICoreAPI>();
      var item = new Item {
        Code = new AssetLocation("iiex:probe-measured"),
        Shape = new CompositeShape {
          Base = new AssetLocation("iiex:item/probe"),
        },
      };
      var stack = new ItemStack(item);

      BenchPiece.Bounds(api, stack);
      BenchPiece.Mesh(api, stack);
      BenchPiece.Mesh(api, stack);

      Assert.Equal(1, reads);
    } finally {
      BenchPiece.Load = read;
    }
  }
}

/// <summary>The mesher's vanilla ground piles: an item with a stacking model draws that shape at the matching
/// count.</summary>
public class WorkbenchPileMeshTests {
  // Fails when a pile is meshed cold (mutant: Pile returns its mesh unheated or reads no band), or its texture is not
  // asked at the band (mutant: no heat in the texture source).
  [Theory]
  [InlineData(20f)]
  [InlineData(900f)]
  public void A_pile_takes_its_stack_s_heat(float tempC) {
    ICoreClientAPI capi = Arm(out _);
    var stack = new ItemStack(Brick(piled: true));
    stack.Collectible.SetTemperature(capi.World, stack, tempC);

    var mesher = new BenchItemMesher(capi);
    MeshData pile = mesher.Pile(stack, 1)!;
    _ = mesher["brick"];

    int band = HeatGlow.Band(tempC);
    Assert.Equal(
      HeatGlow.Vertex(HeatGlow.BandTemp(band)),
      pile.Flags[0] & VertexFlags.GlowLevelBitMask
    );
    Assert.Equal(
      band > 0,
      capi.BlockTextureAtlas.ReceivedCalls()
        .Select(c => c.GetArguments().FirstOrDefault())
        .OfType<AssetLocation>()
        .Any(a => a.Domain == "exlib" && a.Path.EndsWith($"-{band}"))
    );
  }

  private static ICoreClientAPI Arm(out List<int?> quantities) =>
    Arm(out quantities, out _);

  private static ICoreClientAPI Arm(
    out List<int?> quantities,
    out List<string[]?> selected
  ) {
    ICoreClientAPI capi = Substitute.For<ICoreClientAPI>();
    IAsset asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<Newtonsoft.Json.JsonSerializerSettings>())
      .Returns(
        new Shape {
          Elements =
          [
            new ShapeElement { Name = "a" },
            new ShapeElement { Name = "b" },
            new ShapeElement { Name = "c" },
          ],
          Textures = [],
        }
      );
    capi.Assets.TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(asset);
    var seen = new List<int?>();
    var picked = new List<string[]?>();
    capi.Tesselator.When(x =>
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
        seen.Add(ci.Arg<int?>());
        picked.Add(ci.Arg<string[]?>());
        ci[2] = new MeshData(2, 2) { VerticesCount = 1 };
      });
    quantities = seen;
    selected = picked;
    return capi;
  }

  private static Item Brick(bool piled, int cuboidsPerModel = 1) {
    var item = new Item {
      Code = new AssetLocation("game:burnedbrick-red"),
      MaxStackSize = 64,
    };
    if (piled) {
      var behavior = new CollectibleBehaviorGroundStorable(item);
      behavior.Initialize(
        new JsonObject(
          JToken.Parse(
            "{ layout: 'Stacking', stackingModel: 'block/clay/brickpile', stackingCapacity: 24, transferQuantity: 1, cuboidsPerModel: "
              + cuboidsPerModel
              + " }"
          )
        )
      );
      item.CollectibleBehaviors = [behavior];
    }
    return item;
  }

  // Fails when Pile stops drawing the item's own pile shape, or counts its cuboids off the quarters of the
  // pile's capacity: every item then draws as copies, or the pile is the wrong size.
  [Theory]
  [InlineData(1, 6)]
  [InlineData(2, 12)]
  [InlineData(3, 18)]
  [InlineData(4, 24)]
  public void A_pile_shaped_item_draws_its_pile_shape_at_the_matching_count(
    int step,
    int cuboids
  ) {
    ICoreClientAPI capi = Arm(out List<int?> quantities);

    MeshData? pile = new BenchItemMesher(capi).Pile(
      new ItemStack(Brick(true)),
      step
    );

    Assert.NotNull(pile);
    Assert.Equal([cuboids], quantities);
  }

  // Fails when Pile asks the tesselator for a negative element count of an item whose cuboidsPerModel is below
  // zero, instead of the root elements of its shape, as vanilla 1.23 draws it: the pile would be empty.
  [Fact]
  public void A_negative_cuboid_count_draws_the_shapes_root_elements() {
    ICoreClientAPI capi = Arm(out List<int?> quantities, out var selected);

    MeshData? pile = new BenchItemMesher(capi).Pile(
      new ItemStack(Brick(true, -1)),
      2
    );

    Assert.NotNull(pile);
    Assert.Equal([(int?)null], quantities);
    Assert.Equal(["a/*", "b/*", "c/*"], selected[0]);
  }

  // Fails when Pile draws a shape for an item that declares no ground pile: it would never be heaped as copies.
  [Fact]
  public void An_item_with_no_ground_pile_has_none() {
    ICoreClientAPI capi = Arm(out List<int?> quantities);

    Assert.Null(new BenchItemMesher(capi).Pile(new ItemStack(Brick(false)), 3));
    Assert.Empty(quantities);
  }
}

/// <summary>The bench block entity's client side: the top redraws and tesselates when the bill, the product
/// changes.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkbenchTopTests(WorkbenchTopTests.BenchWorld shared)
  : IClassFixture<WorkbenchTopTests.BenchWorld> {
  /// <summary>The loaded game and its recipes, shared by every case.</summary>
  public sealed class BenchWorld : IDisposable {
    public TestWorld World { get; } = CraftWalkGuards.LoadWithRecipes();

    public BenchWorld() => CraftSequenceGate.Register(World.Api.Event);

    public void Dispose() => World.Dispose();
  }

  private const string Straight = "iiex:molten canal (straight, fire brick)";

  // One hammer step, and a product of more than one.
  private const string Piping = "iiex:piping (straight)";

  private const string Frame = "iiex:lathe (from diagram)";

  private static readonly string[] FrameUsed =
  [
    "iiex:bolt",
    "iiex:lathe-headstock",
    "iiex:castsoleplate-half",
  ];

  private static bool IsUsed(ItemStack stack) =>
    FrameUsed.Any(p =>
      WildcardUtil.Match(p, stack.Collectible.Code.ToString())
    );

  private BlockEntityWorkbench PlaceBench(string side) {
    TestWorld world = shared.World;
    world
      .ClientApi.Tesselator.When(x =>
        x.TesselateItem(
          Arg.Any<Item>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(ci => {
        var mesh = new MeshData(2, 2) { VerticesCount = 2 };
        mesh.xyz = [0f, 0f, 0f, 1f, 1f, 1f];
        ci[1] = mesh;
      });
    var pos = new BlockPos(6, 1, 6);
    Block block = world.World.GetBlock(
      new AssetLocation($"iiex:crafting-workbench-{side}")
    );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    world.Place(pos, block, bench);
    world.Initialize(bench);
    RccFake.Complete(bench);
    return bench;
  }

  private (BlockEntityWorkbench Server, ClientTwin Twin, int Bill) StandLaid(
    string side = "n",
    GridRecipe? recipe = null,
    string layout = Straight
  ) {
    TestWorld world = shared.World;
    BlockEntityWorkbench bench = PlaceBench(side);
    GridRecipe straight =
      recipe
      ?? world.World.GridRecipes.Single(r => r.Name.ToString() == Straight);
    int bill = Lay(bench, straight);
    bench.SetLayout(LayoutOf(bench, layout));
    return (bench, ClientTwin.Stand(world, bench)[0], bill);
  }

  private string LayoutOf(BlockEntityWorkbench bench, string recipe) =>
    WorkbenchPatterns
      .Groups(shared.World.World, bench.DiagramCode)
      .Single(g => g.Any(r => r.Name.ToString() == recipe))[0]
      .Name.ToString();

  private int Lay(BlockEntityWorkbench bench, GridRecipe recipe) {
    int bill = 0;
    foreach (
      CraftInput input in bench
        .Orders(shared.World.World)
        .Single(o => ReferenceEquals(o.Grid, recipe))
        .Inputs
    ) {
      ItemStack laid = input.Ingredient.ResolvedItemStack.Clone();
      laid.StackSize = input.Ingredient.Quantity;
      bench.Inventory[input.Slot].Itemstack = laid;
      if (
        input.Slot < BlockEntityWorkbench.GridSlots
        && laid.Class == EnumItemClass.Item
      )
        bill++;
    }
    return bill;
  }

  private static ItemStack Hammer(TestWorld world) =>
    new(world.World.GetItem(new AssetLocation("game:hammer-copper")));

  private static List<float[]> Matrices(ClientTwin twin) {
    var pool = Substitute.For<ITerrainMeshPool>();
    twin.Twin.OnTesselation(pool, Substitute.For<ITesselatorAPI>());
    return
    [
      .. pool.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == nameof(pool.AddMeshData))
        .Select(c => c.GetArguments().OfType<float[]>().Single()),
    ];
  }

  private static int Drawn(ClientTwin twin) => Matrices(twin).Count;

  private static IEnumerable<IGrouping<string, ItemStack>> Kinds(
    BlockEntityWorkbench bench
  ) =>
    Enumerable
      .Range(0, BlockEntityWorkbench.GridSlots)
      .Select(i => bench.Inventory[i].Itemstack)
      .OfType<ItemStack>()
      .GroupBy(s => $"{s.Class}:{s.Collectible.Code}");

  private static int Heap(IGrouping<string, ItemStack> kind) =>
    BenchDrawing.PileStep(
      kind.Sum(s => s.StackSize),
      kind.First().Collectible.MaxStackSize
    );

  private static int Draws(BlockEntityWorkbench bench, bool blocks) =>
    Kinds(bench)
      .Where(k => blocks || k.First().Class == EnumItemClass.Item)
      .Sum(Heap);

  private int BlockDirtied(BlockPos pos) =>
    shared
      .World.ClientApi.World.BlockAccessor.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "MarkBlockDirty"
        && c.GetArguments()[0] is BlockPos p
        && p.Equals(pos)
      );

  // Fails when Redraw stops meshing the laid grid, or OnTesselation stops adding what it meshed.
  [Fact]
  public void The_laid_bill_is_tesselated_onto_the_top() {
    var (server, twin, bill) = StandLaid();

    Assert.True(bill > 1);
    Assert.Equal(Draws(server, false), Drawn(twin));
  }

  private static int[] Glows(ClientTwin twin) {
    var pool = Substitute.For<ITerrainMeshPool>();
    twin.Twin.OnTesselation(pool, Substitute.For<ITesselatorAPI>());
    return
    [
      .. pool.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == nameof(pool.AddMeshData))
        .Select(c => c.GetArguments().OfType<MeshData>().Single())
        .SelectMany(m => m.Flags.Take(m.VerticesCount))
        .Select(f => f & VertexFlags.GlowLevelBitMask)
        .Distinct()
        .Order(),
    ];
  }

  private static int Glow(float tempC) =>
    HeatGlow.Vertex(HeatGlow.BandTemp(HeatGlow.Band(tempC)));

  // Fails when the band is out of the draw key (nothing redraws), out of the mesh key (the cold mesh is served
  // again), or the client registers no tick.
  [Fact]
  public void A_laid_stack_is_drawn_again_as_it_heats_and_cools() {
    var (_, twin, _) = StandLaid();
    var bench = (BlockEntityWorkbench)twin.Twin;
    Assert.Equal([0], Glows(twin));
    void SetAll(float tempC) {
      foreach (ItemSlot slot in bench.Inventory)
        slot.Itemstack?.Collectible.SetTemperature(
          bench.Api.World,
          slot.Itemstack,
          tempC
        );
    }

    // Flushes the ticks that earlier tests' twins left on the shared world.
    twin.Frames(1.1f, 1);
    SetAll(900f);
    int before = BlockDirtied(bench.Pos);
    twin.Frames(1.1f, 1);

    Assert.Equal([Glow(900f)], Glows(twin));
    Assert.Equal(before + 1, BlockDirtied(bench.Pos));
    twin.Frames(1.1f, 1);
    Assert.Equal(before + 1, BlockDirtied(bench.Pos));

    SetAll(20f);
    twin.Frames(1.1f, 1);
    Assert.Equal([0], Glows(twin));
  }

  private static int FreeCell(BlockEntityWorkbench bench) =>
    Enumerable
      .Range(0, BlockEntityWorkbench.GridSlots)
      .First(i => bench.Inventory[i].Empty);

  private static (Vec3f Size, Cuboidf Box) Posed(MeshData mesh, float[] matrix) {
    (Vec3f min, Vec3f max) = BenchItemMesher.Bounds(mesh);
    return (
      new Vec3f(max.X - min.X, max.Y - min.Y, max.Z - min.Z),
      BenchDrawing.PosedBox(min, max, matrix)
    );
  }

  // Each item draws the box its own shape fills, while the call's result is not disposed.
  private Action ShapedItems() {
    bool shaped = true;
    ICoreClientAPI capi = shared.World.ClientApi;
    capi.Tesselator.When(x =>
        x.TesselateItem(
          Arg.Any<Item>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(ci => {
        if (!shaped)
          return;
        (Vec3f min, Vec3f max) = BenchPiece
          .Bounds(capi, new ItemStack(ci.Arg<Item>()))!
          .Value;
        ci[1] = new MeshData(2, 2) {
          VerticesCount = 2,
          xyz = [min.X, min.Y, min.Z, max.X, max.Y, max.Z],
        };
      });
    BenchItemMesher.Forget(capi);
    return () => {
      shaped = false;
      BenchItemMesher.Forget(capi);
    };
  }

  // Fails when a standing stack is drawn by Stand as the rest of a heap is (mutant: Stands returns false), when
  // the pieces of a row run into each other, or a long one is not centred on the slab.
  [Theory]
  [InlineData("iiex:roll set, flat", 2)]
  [InlineData("iiex:roll set, grooved", 2)]
  [InlineData("iiex:roll set, wide flat", 2)]
  [InlineData("iiex:cast-iron round column shaft", 1)]
  [InlineData("iiex:flywheel, large (from diagram)", 4)]
  public void A_standing_stack_of_a_bill_lies_on_the_top(
    string name,
    int standing
  ) {
    BenchShapes.Install();
    SeeAs(TestPlayer.Create(shared.World));
    BlockEntityWorkbench bench = PlaceBench("n");
    Action done = ShapedItems();
    try {
      GridRecipe recipe = shared.World.World.GridRecipes.First(r =>
        r.Name.ToString() == name
      );
      Lay(bench, recipe);
      if (RecipeDiagram.Of(recipe) != null)
        bench.SetLayout(LayoutOf(bench, name));
      ClientTwin twin = ClientTwin.Stand(shared.World, bench)[0];

      List<(Vec3f Size, Cuboidf Box)> lying =
      [
        .. Lying(twin)
          // A stack that stood lies with its longest side along the bench.
          .Where(p => p.Size.Y > Math.Max(p.Size.X, p.Size.Z) + 0.01f),
      ];

      Assert.Equal(standing, lying.Count);
      Assert.All(
        lying,
        p => {
          Assert.Equal(Math.Min(p.Size.X, p.Size.Z), p.Box.YSize, 3);
          Assert.Equal(p.Size.Y, p.Box.XSize, 3);
          if (p.Box.XSize >= BenchDrawing.TopCell.Size)
            Assert.Equal(BenchDrawing.TopCell.X, p.Box.MidX, 3);
        }
      );
      AssertApart([.. lying.Select(p => p.Box)]);
      Assert.Equal(BenchDrawing.TopHeight, lying.Min(p => p.Box.Y1), 3);
      if (!name.StartsWith("iiex:flywheel"))
        Assert.All(
          lying,
          p => Assert.Equal(BenchDrawing.TopHeight, p.Box.Y1, 3)
        );
      if (name.StartsWith("iiex:roll set")) {
        List<Cuboidf> row = [.. lying.Select(p => p.Box).OrderBy(b => b.Z1)];
        Assert.Equal(row[0].Z2, row[1].Z1, 3);
        Assert.Equal(BenchDrawing.TopCell.Z, (row[0].Z1 + row[1].Z2) / 2f, 3);
      }
    } finally {
      done();
      Unsee();
    }
  }

  // Fails when the bench leaves an on-edge piece in its own pose (it then draws at its ground scale, thinnest
  // side not up), or lays two so that they overlap or leave the top slab's depth (z 2..14 voxels).
  [Theory]
  [InlineData(
    "iiex:disengaging coupling",
    new[] { 12f, 6f, 12f, 12f, 6f, 12f, 9.6f, 4f, 9.6f, 9.6f, 4f, 9.6f },
    10f
  )]
  [InlineData(
    "iiex:bolt cutter (from diagram)",
    new[] { 14.8f, 3.6f, 8.13f },
    3.6f
  )]
  public void A_piece_of_a_bill_on_its_edge_lies_flat(
    string name,
    float[] sizes,
    float high
  ) {
    BenchShapes.Install();
    SeeAs(TestPlayer.Create(shared.World));
    BlockEntityWorkbench bench = PlaceBench("n");
    Action done = ShapedItems();
    try {
      GridRecipe recipe = shared.World.World.GridRecipes.First(r =>
        r.Name.ToString() == name
      );
      Lay(bench, recipe);
      if (RecipeDiagram.Of(recipe) != null)
        bench.SetLayout(LayoutOf(bench, name));
      ClientTwin twin = ClientTwin.Stand(shared.World, bench)[0];
      List<Cuboidf> drawn = [.. Lying(twin).Select(p => p.Box)];

      float[][] wanted = [.. sizes.Chunk(3)];
      List<Cuboidf> flat =
      [
        .. drawn.Where(b => wanted.Any(want => IsSized(b, want))),
      ];
      Assert.Equal(wanted.Length, flat.Count);
      Assert.All(
        wanted,
        want =>
          Assert.Equal(
            wanted.Count(w => w.SequenceEqual(want)),
            flat.Count(b => IsSized(b, want))
          )
      );
      Assert.All(
        flat,
        b => {
          Assert.InRange(b.Z1, (2f / 16f) - 1e-4f, b.Z2);
          Assert.InRange(b.Z2, b.Z1, (14f / 16f) + 1e-4f);
        }
      );
      Assert.Equal(BenchDrawing.TopHeight, flat.Min(b => b.Y1), 3);
      Assert.Equal(
        high,
        (flat.Max(b => b.Y2) - BenchDrawing.TopHeight) * 16f,
        2
      );
      AssertApart(flat);
    } finally {
      done();
      Unsee();
    }
  }

  private static readonly string[] LargeJobs =
  [
    "iiex:bolt cutter (from diagram)",
    "iiex:cast-iron round column shaft",
    "iiex:cast-iron square column shaft",
    "iiex:disengaging coupling",
    "iiex:ladle",
    "iiex:ladle support",
    "iiex:ratchet brace (iron)",
    "iiex:ratchet brace (steel)",
    "iiex:roll set, flat",
    "iiex:roll set, grooved",
    "iiex:roll set, wide flat",
    "iiex:shaper (from diagram)",
  ];

  private const string RodPile = "game:item/rod-pile";

  private static bool IsGroundPile(ItemStack stack) =>
    stack
      .Collectible.GetCollectibleBehavior<CollectibleBehaviorGroundStorable>(
        true
      )
      ?.StorageProps
      is { Layout: EnumGroundStorageLayout.Stacking, StackingModel: not null };

  private bool IsLarge(ItemStack stack) =>
    !IsGroundPile(stack)
    && BenchPiece.Bounds(shared.World.Api, stack) is { } b
    && (BenchDrawing.Stands(b.Min, b.Max) || BenchDrawing.OnEdge(b.Min, b.Max));

  // Draws the rod pile, the only ground pile of these jobs, at its whole shape's size.
  private Action ShapedPiles() {
    ICoreClientAPI capi = shared.World.ClientApi;
    var item = new Item {
      Code = new AssetLocation("game:rodpile"),
      Shape = new CompositeShape { Base = new AssetLocation(RodPile) },
    };
    (Vec3f min, Vec3f max) = BenchPiece
      .Bounds(capi, new ItemStack(item))!
      .Value;
    IAsset asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<Newtonsoft.Json.JsonSerializerSettings>())
      .Returns(new Shape { Elements = [], Textures = [] });
    capi.Assets.TryGet(
        Arg.Is<AssetLocation>(a => a.Path.EndsWith("rod-pile.json")),
        Arg.Any<bool>()
      )
      .Returns(asset);
    bool piled = true;
    capi.Tesselator.When(x =>
        x.TesselateShape(
          "storagePile",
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
        if (piled)
          ci[2] = new MeshData(2, 2) {
            VerticesCount = 2,
            xyz = [min.X, min.Y, min.Z, max.X, max.Y, max.Z],
          };
      });
    return () => {
      piled = false;
      capi.Assets.TryGet(
          Arg.Is<AssetLocation>(a => a.Path.EndsWith("rod-pile.json")),
          Arg.Any<bool>()
        )
        .Returns((IAsset)null!);
    };
  }

  // The boxes a job draws, a pile's copies as one, each with its pile's place.
  private (
    List<(string Code, BenchDrawing.Cell Place, Cuboidf Box)> Piles,
    List<Cuboidf> Lying
  ) DrawnJob(string name, string side) {
    SeeAs(TestPlayer.Create(shared.World));
    BlockEntityWorkbench bench = PlaceBench(side);
    Action items = ShapedItems();
    Action piles = ShapedPiles();
    try {
      GridRecipe recipe = shared.World.World.GridRecipes.First(r =>
        r.Name.ToString() == name
      );
      Lay(bench, recipe);
      if (RecipeDiagram.Of(recipe) != null)
        bench.SetLayout(LayoutOf(bench, name));
      ClientTwin twin = ClientTwin.Stand(shared.World, bench)[0];
      List<Cuboidf> drawn = [.. Lying(twin).Select(p => p.Box)];

      var heaps =
        new List<(string Code, BenchDrawing.Cell Place, Cuboidf Box)>();
      int next = 0;
      foreach (
        BenchDrawing.Laying laying in BenchDrawing.Piles([
          .. Enumerable
            .Range(0, BlockEntityWorkbench.GridSlots)
            .Select(i => bench.Inventory[i].Itemstack),
        ])
      ) {
        if (IsLarge(laying.Stack))
          continue;
        int copies = IsGroundPile(laying.Stack) ? 1 : laying.Step;
        List<Cuboidf> own = drawn.GetRange(next, copies);
        next += copies;
        heaps.Add(
          (
            laying.Stack.Collectible.Code.Path,
            laying.Cell,
            new Cuboidf(
              own.Min(b => b.X1),
              own.Min(b => b.Y1),
              own.Min(b => b.Z1),
              own.Max(b => b.X2),
              own.Max(b => b.Y2),
              own.Max(b => b.Z2)
            )
          )
        );
      }
      return (heaps, drawn[next..]);
    } finally {
      piles();
      items();
      Unsee();
    }
  }

  // Fails when a released job that lays large pieces is added or dropped.
  [Fact]
  public void The_released_jobs_that_lay_large_pieces_are_these() {
    BenchShapes.Install();
    List<string> jobs =
    [
      .. shared
        .World.World.GridRecipes.Where(r =>
          r.Name.Domain == "iiex"
          && (
            RecipeDiagram.Of(r) != null
            || CraftSequenceRegistry.Shared.Sequence(
              BlockEntityWorkbench.Machine,
              r.Name.ToString()
            )
              is { Steps.Length: > 1 }
            || r.Output.ResolvedItemStack.Collectible.Code.Path.StartsWith(
              "rollset-"
            )
          )
          && !IiexReleases.LaterCodes.Any(m =>
            WildcardUtil.Match(
              m,
              r.Output.ResolvedItemStack.Collectible.Code.Path
            )
          )
          && (r.ResolvedIngredients ?? []).Any(i =>
            i is { IsTool: false, ResolvedItemStack: { } stack }
            && IsLarge(stack)
          )
        )
        .Select(r => r.Name.ToString())
        .Distinct()
        .OrderBy(n => n, StringComparer.Ordinal),
    ];

    Assert.Equal(LargeJobs, jobs);
  }

  // Fails when a pile is left inside a lying piece or another pile (mutant: every move zero), or hangs over what
  // is under it.
  [Theory]
  [MemberData(nameof(EveryLargeJob))]
  public void A_job_s_piles_stand_clear_and_rest_on_something(string name) {
    BenchShapes.Install();
    var (piles, lying) = DrawnJob(name, "n");

    Assert.NotEmpty(lying);
    List<Cuboidf> all = [.. piles.Select(p => p.Box), .. lying];
    AssertApart(all);
    Assert.All(
      piles,
      p => {
        List<float> under =
        [
          p.Box.X1 >= (24f / 16f) - 1e-4f ? 15f / 16f : BenchDrawing.TopHeight,
          .. all.Where(b =>
              !ReferenceEquals(b, p.Box)
              && Math.Min(b.X2, p.Box.X2) - Math.Max(b.X1, p.Box.X1) > 1e-4f
              && Math.Min(b.Z2, p.Box.Z2) - Math.Max(b.Z1, p.Box.Z1) > 1e-4f
              && b.Y2 <= p.Box.Y1 + 1e-4f
            )
            .Select(b => b.Y2),
        ];
        Assert.Equal(under.Max(), p.Box.Y1, 3);
      }
    );
    Assert.All(
      lying,
      b => Assert.InRange(b.Y2, BenchDrawing.TopHeight, 2f + 1e-4f)
    );
  }

  public static TheoryData<string> EveryLargeJob => [.. LargeJobs];

  // Fails when the piles stay inside the bearings, the rods share the bolts' place, or a move is
  // made in the world's frame instead of the bench's.
  [Theory]
  [InlineData("n", 0)]
  [InlineData("e", 270)]
  [InlineData("s", 180)]
  [InlineData("w", 90)]
  public void The_coupling_s_bolts_and_rods_rest_on_its_bearings_and_boxes(
    string side,
    int angle
  ) {
    BenchShapes.Install();
    var (piles, _) = DrawnJob("iiex:disengaging coupling", side);

    Cuboidf Own(string code) => piles.Single(p => p.Code == code).Box;
    (float X, float Z) At(Cuboidf box) => Unturn(box.MidX, box.MidZ, angle);
    // The bolts, first in the bill, keep their place; the rods stand beside them.
    Assert.Equal(17.1f, At(Own("bolt")).X * 16f, 1);
    Assert.Equal(26f, Own("bolt").Y1 * 16f, 2);
    Assert.Equal(24.9f, At(Own("rod-iron")).X * 16f, 1);
    Assert.Equal(7.4f, At(Own("rod-iron")).Z * 16f, 1);
    Assert.Equal(26f, Own("rod-iron").Y1 * 16f, 2);
  }

  private static Cuboidf At(float x, float z, float wide, float high = 4f) =>
    new(
      x / 16f,
      1f,
      z / 16f,
      (x + wide) / 16f,
      1f + (high / 16f),
      (z + wide) / 16f
    );

  private static (float X, float Y, float Z)[] Moves(
    Cuboidf[] piles,
    params Cuboidf[] lying
  ) =>
    [
      .. BenchDrawing
        .Settle(piles, lying)
        .Select(m => (m.X * 16f, m.Y * 16f, m.Z * 16f)),
    ];

  // Fails when Settle moves a pile nothing lies on, takes a farther free spot, or lets two piles share a place.
  [Fact]
  public void A_covered_pile_takes_the_nearest_free_spot() {
    Assert.Equal([(0f, 0f, 0f)], Moves([At(2, 4, 6)], At(10, 2, 12)));
    Assert.Equal([(-3f, 0f, 0f)], Moves([At(8, 4, 6)], At(11, 2, 12)));
    Assert.Equal(
      [(0f, 0f, 0f), (6f, 0f, 0f)],
      Moves([At(2, 4, 6), At(2, 4, 6)])
    );
    // The pile nothing covers keeps its place though it is given after one that must move.
    Assert.Equal(
      [(12f, 0f, 0f), (0f, 0f, 0f)],
      Moves([At(2, 4, 6), At(8, 4, 6)], At(1, 2, 7, 12))
    );
  }

  // Fails when a pile with no free spot is moved, rests on a lower box than the highest under its foot, or
  // shares the spot of another.
  [Fact]
  public void With_no_free_spot_a_pile_rests_on_the_lying_pieces() {
    Cuboidf[] cover =
    [
      new(0f, 1f, 0f, 12f / 16f, 1f + (5f / 16f), 1f),
      new(12f / 16f, 1f, 0f, 2f, 1f + (8f / 16f), 1f),
    ];
    Assert.Equal(
      [(0f, 8f, 0f), (-6f, 5f, 0f)],
      Moves([At(8, 4, 6), At(8, 4, 6)], cover)
    );
  }

  // Fails when the top's right end past x 24 is taken as high as the platform.
  [Fact]
  public void A_pile_past_the_platform_rests_a_voxel_lower() =>
    Assert.Equal([(15f, -1f, 0f)], Moves([At(9, 4, 6)], At(1, 2, 23)));

  // Fails when a pile with no spot clear of the others is not raised over them.
  [Fact]
  public void With_the_top_full_of_piles_one_more_stands_on_them() =>
    Assert.Equal(
      [(0f, 0f, 0f), (0f, 4f, 0f)],
      Moves([At(1, 2, 31), At(8, 4, 6)])
    );

  private static bool IsSized(Cuboidf box, float[] voxels) =>
    Math.Abs((box.XSize * 16f) - voxels[0]) < 0.01f
    && Math.Abs((box.YSize * 16f) - voxels[1]) < 0.01f
    && Math.Abs((box.ZSize * 16f) - voxels[2]) < 0.01f;

  private static void AssertApart(List<Cuboidf> boxes) {
    for (int i = 0; i < boxes.Count; i++)
      for (int j = i + 1; j < boxes.Count; j++) {
        Cuboidf a = boxes[i];
        Cuboidf b = boxes[j];
        Assert.False(
          Math.Min(a.X2, b.X2) - Math.Max(a.X1, b.X1) > 1e-4f
            && Math.Min(a.Y2, b.Y2) - Math.Max(a.Y1, b.Y1) > 1e-4f
            && Math.Min(a.Z2, b.Z2) - Math.Max(a.Z1, b.Z1) > 1e-4f,
          $"pieces {i} and {j} overlap"
        );
      }
  }

  // Each mesh the bench adds, with its own size and the box it is drawn in.
  private static IEnumerable<(Vec3f Size, Cuboidf Box)> Lying(ClientTwin twin) {
    var pool = Substitute.For<ITerrainMeshPool>();
    twin.Twin.OnTesselation(pool, Substitute.For<ITesselatorAPI>());
    return pool.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == nameof(pool.AddMeshData))
      .Select(c =>
        Posed(
          c.GetArguments().OfType<MeshData>().Single(),
          c.GetArguments().OfType<float[]>().Single()
        )
      );
  }

  // Fails when Shown stops filtering by the layout: a hammer laid in a cell the bill leaves free is then
  // drawn on the top.
  [Fact]
  public void A_tool_in_a_free_cell_is_not_drawn() {
    var (server, twin, _) = StandLaid();
    int before = Drawn(twin);

    server.Inventory[FreeCell(server)].Itemstack = Hammer(shared.World);
    server.MarkDirty();
    Assert.True(twin.Sync());

    Assert.True(before > 0);
    Assert.Equal(before, Drawn(twin));
  }

  // Fails when a block the layout does not take is let through the filter: the top then draws it.
  [Fact]
  public void A_block_the_layout_does_not_take_is_not_drawn() {
    var (server, twin, _) = StandLaid();
    shared
      .World.ClientApi.TesselatorManager.GetDefaultBlockMesh(Arg.Any<Block>())
      .Returns(ci => {
        var mesh = new MeshData(2, 2) { VerticesCount = 2 };
        mesh.xyz = [0f, 0f, 0f, 1f, 1f, 1f];
        return mesh;
      });
    int before = Drawn(twin);

    server.Inventory[FreeCell(server)].Itemstack = new ItemStack(
      shared.World.World.GetBlock(new AssetLocation("game:soil-medium-none"))
    );
    server.MarkDirty();
    Assert.True(twin.Sync());

    Assert.Equal(before, Drawn(twin));
  }

  // Fails when the client drops the route's turned-over flag (the helve then lies on its flanges) or reads it from
  // the wrong route (the cast anvil body, which does not declare it, is turned over).
  [Theory]
  [InlineData("iiex:cast-bellyhelve-helve", true)]
  [InlineData("iiex:castanvil-rough", false)]
  public void A_laid_piece_is_drawn_turned_over_as_its_route_says(
    string code,
    bool turnedOver
  ) {
    var (server, twin, _) = StandLaid();
    for (int i = 0; i < BlockEntityWorkbench.GridSlots; i++)
      server.Inventory[i].Itemstack = null;
    server.Inventory[BlockEntityWorkbench.ViceSlot].Itemstack = new ItemStack(
      shared.World.World.GetItem(new AssetLocation(code))
    );
    server.TopLaid = true;
    server.MarkDirty();
    Assert.True(twin.Sync());

    float angle = server.Block.Shape.rotateY;
    float[] drawn = Assert.Single(Matrices(twin));
    Assert.Equal(
      BenchDrawing.Lay(
        new Vec3f(0f, 0f, 0f),
        new Vec3f(1f, 1f, 1f),
        angle,
        turnedOver
      ),
      drawn
    );
    Assert.NotEqual(
      BenchDrawing.Lay(
        new Vec3f(0f, 0f, 0f),
        new Vec3f(1f, 1f, 1f),
        angle,
        !turnedOver
      ),
      drawn
    );
  }

  // Fails when the top draws with no layout chosen: the grid is then drawn whole.
  [Fact]
  public void With_no_layout_chosen_the_top_is_bare() {
    var (server, twin, _) = StandLaid();
    Assert.True(Drawn(twin) > 0);

    server.SetLayout("");
    Assert.True(twin.Sync());

    Assert.Equal(0, Drawn(twin));
  }

  // Fails when SetLayout accepts a name that is no layout of the diagram: the bench then holds a choice
  // that draws nothing and never clears.
  [Fact]
  public void A_name_that_is_no_layout_clears_the_choice() {
    var (server, _, _) = StandLaid();
    Assert.NotEmpty(server.Layout);

    server.SetLayout("iiex:no such layout");

    Assert.Equal("", server.Layout);
  }

  // Fails when the layout packet is not routed to SetLayout: the window's choice then never reaches the
  // bench.
  [Fact]
  public void The_layout_packet_sets_the_layout() {
    var (server, _, _) = StandLaid();
    string layout = server.Layout;
    server.SetLayout("");
    server.DisablePickRangeCheck();
    TestPlayer holder = TestPlayer.Create(shared.World);

    server.OnReceivedClientPacket(
      holder.Player,
      BlockEntityWorkbench.PacketIdLayout,
      System.Text.Encoding.UTF8.GetBytes(layout)
    );

    Assert.Equal(layout, server.Layout);
  }

  // Fails when a diagram taken from the slot leaves the layout set: the top would keep drawing a bill of a
  // diagram that is gone.
  [Fact]
  public void Taking_the_diagram_clears_the_layout() {
    var (server, _, _) = StandLaid();
    Assert.NotEmpty(server.Layout);

    server.Inventory[BlockEntityWorkbench.DiagramSlot].Itemstack = null;
    server.Inventory[BlockEntityWorkbench.DiagramSlot].MarkDirty();

    Assert.Equal("", server.Layout);
  }

  // Fails when the client stops redrawing and dirtying the chunk on a slot change: a bill laid or taken
  // through the window then leaves the top as it was.
  [Fact]
  public void A_slot_change_redraws_the_top_and_dirties_the_block() {
    var (_, twin, _) = StandLaid();
    var bench = (BlockEntityWorkbench)twin.Twin;
    int before = BlockDirtied(bench.Pos);
    int drawn = Drawn(twin);

    for (int i = 0; i < BlockEntityWorkbench.GridSlots; i++)
      bench.Inventory[i].Itemstack = null;
    bench.Inventory[0].MarkDirty();

    Assert.True(drawn > 0);
    Assert.Equal(0, Drawn(twin));
    Assert.True(BlockDirtied(bench.Pos) > before);
  }

  // Fails when a sync that changes only a stack's heat or a step's progress dirties the chunk (mutant: the DrawKey check dropped
  // from FromTreeAttributes), or a sync that takes a stack away does not (mutant: the grid's stacks left out of DrawKey).
  [Fact]
  public void A_sync_of_heat_or_time_alone_does_not_redraw_the_top() {
    var (server, twin, _) = StandLaid();
    int drawn = Drawn(twin);
    int before = BlockDirtied(server.Pos);
    ItemStack stack = Enumerable
      .Range(0, BlockEntityWorkbench.GridSlots)
      .Select(i => server.Inventory[i].Itemstack)
      .OfType<ItemStack>()
      .First();

    for (int second = 1; second <= 10; second++) {
      stack.Attributes.SetFloat("temperature", 100f * second);
      ReflectionHelpers.SetField(server, "_within", 0.1f * second);
      server.MarkDirty();
      Assert.True(twin.Sync());
    }

    Assert.True(drawn > 0);
    Assert.Equal(drawn, Drawn(twin));
    Assert.Equal(before, BlockDirtied(server.Pos));

    for (int i = 0; i < BlockEntityWorkbench.GridSlots; i++)
      server.Inventory[i].Itemstack = null;
    server.MarkDirty();
    Assert.True(twin.Sync());

    Assert.Equal(0, Drawn(twin));
    Assert.Equal(before + 1, BlockDirtied(server.Pos));
  }

  // Fails when the client takes a synced tree and does not dirty the chunk: a craft finishing on the server
  // then shows on the top only after the chunk reloads.
  [Fact]
  public void A_synced_tree_dirties_the_block_and_empties_a_taken_grid() {
    var (server, twin, _) = StandLaid();
    int before = BlockDirtied(server.Pos);
    for (int i = 0; i < BlockEntityWorkbench.GridSlots; i++)
      server.Inventory[i].Itemstack = null;
    server.MarkDirty();

    Assert.True(twin.Sync());

    Assert.Equal(0, Drawn(twin));
    Assert.True(BlockDirtied(server.Pos) > before);
  }

  // Fails when the bench draws with a fixed facing (angle 0): in e, s and w the piles leave the places the
  // facing turns to.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_piles_stay_on_their_places_in_every_facing_of_the_bench(
    string side
  ) {
    var (server, twin, _) = StandLaid(side);
    float angle = twin.Twin.Block.Shape.rotateY;
    List<float[]> matrices = Matrices(twin);

    Assert.Equal(Draws(server, false), matrices.Count);
    int drawn = 0;
    int kind = 0;
    foreach (IGrouping<string, ItemStack> pile in Kinds(server)) {
      BenchDrawing.Cell place = BenchDrawing.Places[
        Math.Min(kind++, BenchDrawing.Places.Count - 1)
      ];
      if (pile.First().Class != EnumItemClass.Item)
        continue;
      for (int copy = 0; copy < Heap(pile); copy++) {
        (float cx, _, float cz) = Apply(matrices[drawn++], 0.5f, 0.5f, 0.5f);
        (float ux, float uz) = Unturn(cx, cz, angle);
        Assert.InRange(
          ux,
          place.X - (place.Size / 2f),
          place.X + (place.Size / 2f)
        );
        Assert.InRange(
          uz,
          place.Z - (place.Size / 2f),
          place.Z + (place.Size / 2f)
        );
      }
    }
    Assert.Equal(matrices.Count, drawn);
  }

  // Fails when the heap's copies are drawn without HandLaid's turn: every copy is then square to the bench.
  [Fact]
  public void The_copies_of_a_heap_lie_off_parallel_and_the_same_on_every_draw() {
    GridRecipe frame = shared.World.World.GridRecipes.First(r =>
      r.Name.ToString() == Frame
    );
    var (server, twin, _) = StandLaid(recipe: frame, layout: Frame);
    List<float[]> first = Matrices(twin);
    List<float[]> second = Matrices(twin);

    int copies = Draws(server, false);
    Assert.True(Kinds(server).Any(k => Heap(k) >= 2));
    Assert.Equal(copies, first.Count);
    for (int i = 0; i < first.Count; i++)
      Assert.Equal(first[i], second[i]);
    Assert.All(first, m => Assert.True(Math.Abs(m[2]) > 1e-4f));
    Assert.True(first.Select(m => m[2]).Distinct().Count() > 1);
  }

  private GridRecipe TwoStepStraight() {
    GridRecipe two = shared
      .World.World.GridRecipes.Single(r => r.Name.ToString() == Straight)
      .Clone();
    two.Name = new AssetLocation("iiex:test two-step straight");
    CraftSequenceRegistry.Shared.Contribute(
      new CraftSequenceSet(
        CraftSequenceSet.CurrentSchema,
        BlockEntityWorkbench.Machine,
        [
          new CraftSequence(
            "iiex:test two-step straight",
            [
              new CraftStep("game:hammer-*", null, 1f, null, null, null),
              new CraftStep("game:hammer-*", null, 1f, null, null, null),
            ],
            []
          ),
        ]
      )
    );
    return two;
  }

  private void SeeAs(TestPlayer holder) {
    TestWorld world = shared.World;
    var viewer = Substitute.For<IClientPlayer>();
    viewer.Entity.Returns(holder.Entity);
    viewer.InventoryManager.Returns(holder.Player.InventoryManager);
    viewer.PlayerUID.Returns(holder.Player.PlayerUID);
    world.ClientApi.World.Player.Returns(viewer);
    world
      .ClientApi.TesselatorManager.GetDefaultBlockMesh(Arg.Any<Block>())
      .Returns(
        new MeshData(2, 2) { VerticesCount = 2, xyz = [0f, 0f, 0f, 1f, 1f, 1f] }
      );
  }

  private void Unsee() {
    TestWorld world = shared.World;
    world.ClientApi.World.Player.Returns((IClientPlayer)null!);
    world
      .ClientApi.TesselatorManager.GetDefaultBlockMesh(Arg.Any<Block>())
      .Returns((MeshData)null!);
  }

  private static string[] Held(
    BlockEntityWorkbench bench,
    int from,
    int count
  ) =>
    [
      .. Enumerable
        .Range(from, count)
        .Select(i =>
          bench.Inventory[i].Itemstack is { } s
            ? $"{s.Collectible.Code}x{s.StackSize}"
            : ""
        ),
    ];

  // Fails when the top keeps drawing the bill beside the product of a finished two-step craft, or stops
  // drawing the product the output slot holds.
  [Fact]
  public void The_product_of_a_two_step_craft_stands_alone_in_place_of_the_bill() {
    TestWorld world = shared.World;
    GridRecipe two = TwoStepStraight();
    IList<GridRecipe> recipes = world.World.GridRecipes;
    recipes.Insert(0, two);
    try {
      TestPlayer holder = TestPlayer.Create(world);
      SeeAs(holder);
      var (server, twin, _) = StandLaid(recipe: two);
      Assert.True(Kinds(server).Count() > 1);
      Assert.Equal(Draws(server, true), Drawn(twin));

      holder.Interact(server.Pos, Hammer(world), seconds: 1.2f);
      holder.Interact(server.Pos, Hammer(world), seconds: 1.2f);

      Assert.True(server.OutputShown);
      Assert.False(server.Inventory[BlockEntityWorkbench.OutputSlot].Empty);
      Assert.True(twin.Sync());
      List<float[]> matrices = Matrices(twin);
      Assert.Single(matrices);
      (float cx, _, float cz) = Apply(matrices[0], 0.5f, 0.5f, 0.5f);
      BenchDrawing.Cell top = BenchDrawing.TopCell;
      Assert.Equal(top.X, cx, 3);
      Assert.Equal(top.Z, cz, 3);
    } finally {
      recipes.Remove(two);
      Unsee();
    }
  }

  private (BlockEntityWorkbench Server, ClientTwin Twin) StandJoin(
    GridRecipe recipe,
    TestPlayer holder
  ) {
    SeeAs(holder);
    BlockEntityWorkbench bench = PlaceBench("n");
    Lay(bench, recipe);
    return (bench, ClientTwin.Stand(shared.World, bench)[0]);
  }

  // Fails when the top stops drawing the cells of a diagram-less multi-step recipe the grid satisfies: the
  // pieces of the cog bundle then lie in the grid with the top bare.
  [Fact]
  public void A_diagramless_multi_step_recipe_draws_its_pieces_on_the_top() {
    TestWorld world = shared.World;
    GridRecipe bundle = world.World.GridRecipes.First(r =>
      r.Name?.ToString() == "iiex:wooden cog bundle"
    );
    TestPlayer holder = TestPlayer.Create(world);
    try {
      var (server, twin) = StandJoin(bundle, holder);

      Assert.Null(RecipeDiagram.Of(bundle));
      Assert.True(Draws(server, true) > 0);
      Assert.Equal(Draws(server, true), Drawn(twin));
    } finally {
      Unsee();
    }
  }

  // Fails when a roll set laid in the grid leaves the top bare: the two rolls then lie in the grid undrawn.
  [Fact]
  public void A_roll_set_join_draws_its_two_rolls_on_the_top() {
    TestWorld world = shared.World;
    GridRecipe set = world.World.GridRecipes.First(r =>
      r.Output?.ResolvedItemStack?.Collectible.Code.Path == "rollset-flat"
    );
    TestPlayer holder = TestPlayer.Create(world);
    try {
      var (server, twin) = StandJoin(set, holder);

      Assert.Null(
        CraftSequenceRegistry.Shared.Sequence(
          BlockEntityWorkbench.Machine,
          set.Name?.ToString()
        )
      );
      Assert.True(Draws(server, true) > 0);
      Assert.Equal(Draws(server, true), Drawn(twin));
    } finally {
      Unsee();
    }
  }

  // Fails when the bare top draws a stepless recipe that is not a roll set: a hand recipe laid in the grid then
  // draws on the top.
  [Fact]
  public void A_stepless_hand_recipe_leaves_the_top_bare() {
    TestWorld world = shared.World;
    GridRecipe hand = world.World.GridRecipes.First(r =>
      RecipeDiagram.Of(r) == null
      && r.Output?.ResolvedItemStack?.Collectible.Code.Path.StartsWith(
        "rollset-"
      ) != true
      && CraftSequenceRegistry.Shared.Sequence(
        BlockEntityWorkbench.Machine,
        r.Name?.ToString()
      ) == null
    );
    TestPlayer holder = TestPlayer.Create(world);
    try {
      var (server, twin) = StandJoin(hand, holder);

      Assert.Null(
        CraftSequenceRegistry.Shared.Sequence(
          BlockEntityWorkbench.Machine,
          hand.Name?.ToString()
        )
      );
      Assert.True(Draws(server, true) > 0);
      Assert.Equal(0, Drawn(twin));
    } finally {
      Unsee();
    }
  }

  // Fails when the bare top draws a multi-step recipe keyed to a diagram with no layout chosen.
  [Fact]
  public void A_diagram_keyed_multi_step_recipe_with_no_layout_leaves_the_top_bare() {
    TestWorld world = shared.World;
    GridRecipe two = TwoStepStraight();
    world.World.GridRecipes.Insert(0, two);
    TestPlayer holder = TestPlayer.Create(world);
    try {
      SeeAs(holder);
      var (server, twin, _) = StandLaid(recipe: two);
      server.SetLayout("");
      Assert.True(twin.Sync());

      Assert.NotNull(RecipeDiagram.Of(two));
      Assert.Equal(0, Drawn(twin));
    } finally {
      world.World.GridRecipes.Remove(two);
      Unsee();
    }
  }

  // Fails when a step that finishes with another to follow is not synced: the client keeps the step it had and
  // the product stays undrawn until the window is opened.
  [Fact]
  public void A_finished_step_reaches_a_client_bench_with_no_window_open() {
    TestWorld world = shared.World;
    GridRecipe two = TwoStepStraight();
    IList<GridRecipe> recipes = world.World.GridRecipes;
    recipes.Insert(0, two);
    try {
      TestPlayer holder = TestPlayer.Create(world);
      SeeAs(holder);
      var (server, twin, _) = StandLaid(recipe: two);
      var client = (BlockEntityWorkbench)twin.Twin;
      twin.Sync();

      holder.Interact(server.Pos, Hammer(world), seconds: 1.2f);

      Assert.Equal(1, server.SequenceStep);
      Assert.True(twin.Sync());
      Assert.Equal(1, client.SequenceStep);
      Assert.Equal(
        Held(
          server,
          0,
          BlockEntityWorkbench.GridSlots + BlockEntityWorkbench.OutputSlots
        ),
        Held(
          client,
          0,
          BlockEntityWorkbench.GridSlots + BlockEntityWorkbench.OutputSlots
        )
      );
      Assert.Equal(Draws(server, true), Drawn(twin));
    } finally {
      recipes.Remove(two);
      Unsee();
    }
  }

  // Fails when the client stops drawing a pile once the server finishes a step: the lathe's parts, the main casting
  // among them, then leave the top while the next step works them.
  [Fact]
  public void The_client_keeps_every_pile_after_the_servers_finished_step() {
    TestWorld world = shared.World;
    TestPlayer holder = TestPlayer.Create(world);
    SeeAs(holder);
    try {
      GridRecipe frame = world.World.GridRecipes.First(r =>
        r.Name.ToString() == Frame
      );
      var (server, twin, _) = StandLaid(recipe: frame, layout: Frame);
      List<float[]> before = Matrices(twin);
      WorkStep(server, holder, world);
      int used = Kinds(server).Where(k => IsUsed(k.First())).Sum(Heap);

      Assert.True(twin.Sync());

      List<float[]> after = Matrices(twin);
      Assert.True(used > 0);
      Assert.Equal(before.Count, after.Count);
      Assert.All(after, m => Assert.Contains(before, b => b.SequenceEqual(m)));
    } finally {
      Unsee();
    }
  }

  // Fails when a rewound run leaves the client drawing other than the whole grid once the grid no longer matches.
  [Fact]
  public void A_rewound_run_shows_every_pile() {
    TestWorld world = shared.World;
    TestPlayer holder = TestPlayer.Create(world);
    SeeAs(holder);
    try {
      GridRecipe frame = world.World.GridRecipes.First(r =>
        r.Name.ToString() == Frame
      );
      var (server, twin, _) = StandLaid(recipe: frame, layout: Frame);
      WorkStep(server, holder, world);
      int spare = Enumerable
        .Range(0, BlockEntityWorkbench.GridSlots)
        .First(i => server.Inventory[i].Itemstack is { } s && !IsUsed(s));
      server.Inventory[spare].Itemstack = null;

      Assert.False(server.BeginWork(holder.Player));

      Assert.Equal(0, server.SequenceStep);
      Assert.True(twin.Sync());
      Assert.Equal(Draws(server, true), Drawn(twin));
    } finally {
      Unsee();
    }
  }

  private static void WorkStep(
    BlockEntityWorkbench server,
    TestPlayer holder,
    TestWorld world
  ) {
    holder.Interact(
      server.Pos,
      new ItemStack(world.World.GetItem(new AssetLocation("game:wrench-iron"))),
      seconds: 3f
    );
    Assert.Equal(1, server.SequenceStep);
  }

  private const string BevelBlank = "iiex:castgearblankbevel";

  private const string BevelBored = "iiex:gearblankbevel-bored";

  private const string Chips = "iiex:metalbit-castiron";

  private (
    BlockEntityWorkbench Server,
    ClientTwin Twin,
    TestPlayer Holder
  ) StandVice() {
    TestWorld world = shared.World;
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
    BlockEntityWorkbench bench = PlaceBench("n");
    TestPlayer holder = TestPlayer.Create(world);
    SeeAs(holder);
    ClientTwin twin = ClientTwin.Stand(world, bench)[0];
    RccFake.Complete(twin.Twin);
    return (bench, twin, holder);
  }

  private ItemStack Item(string code, int size = 1) =>
    new(shared.World.World.GetItem(new AssetLocation(code)), size);

  private void SeatBlank(BlockEntityWorkbench bench, TestPlayer holder) {
    holder.Hold(Item(BevelBlank));
    Assert.True(bench.Seat(holder.Player));
    holder.Hold(null);
  }

  private void Work(
    BlockEntityWorkbench bench,
    TestPlayer holder,
    string tool,
    string? offhand,
    float seconds
  ) {
    holder.HoldOffHand(offhand == null ? null : Item(offhand, 2));
    holder.Interact(bench.Pos, Item(tool), seconds: seconds);
    holder.Hold(null);
  }

  private void BevelStep(
    BlockEntityWorkbench bench,
    TestPlayer holder,
    int step
  ) {
    (string tool, string? offhand, float seconds)[] steps =
    [
      ("iiex:handdrill-iron", null, 30f),
      ("iiex:file-iron", null, 30f),
    ];
    Work(
      bench,
      holder,
      steps[step].tool,
      steps[step].offhand,
      steps[step].seconds
    );
    Assert.Equal(step == steps.Length - 1 ? 0 : step + 1, bench.SequenceStep);
  }

  // Fails when the vice keeps drawing the seated blank after the boring route ends: the finished bored blank
  // is drawn on the server and on the client the sync feeds, and the blank stays drawn before then.
  [Fact]
  public void After_the_bevels_boring_route_the_vice_draws_the_bored_blank() {
    var (server, twin, holder) = StandVice();
    try {
      SeatBlank(server, holder);
      Assert.Equal(BevelBlank, server.WorkStack()!.Collectible.Code.ToString());
      BevelStep(server, holder, 0);
      BevelStep(server, holder, 1);

      Assert.True(twin.Sync());

      Assert.False(server.PieceInVice);
      Assert.Equal(BevelBored, server.WorkStack()!.Collectible.Code.ToString());
      Assert.Equal(
        BevelBored,
        ((BlockEntityWorkbench)twin.Twin)
          .WorkStack()!
          .Collectible.Code.ToString()
      );
    } finally {
      Unsee();
    }
  }

  // Fails when the drawn work, which is in no slot, takes its own heat in place of the seated blank's (mutant: heatOf
  // not passed from DrawHeld). No shipped vice route names a drawn item, so the first step is given one.
  [Fact]
  public void The_drawn_work_in_the_vice_takes_the_seated_blank_s_heat() {
    var (server, twin, holder) = StandVice();
    CraftStep[] steps = ViceRoutes
      .Sequence(ViceRoutes.Making(shared.World.World, Item(BevelBored)))!
      .Steps;
    CraftStep shipped = steps[0];
    steps[0] = shipped with { Draws = BevelBored };
    try {
      SeatBlank(server, holder);
      BevelStep(server, holder, 0);
      ItemStack blank = server
        .Inventory[BlockEntityWorkbench.ViceSlot]
        .Itemstack!;
      blank.Collectible.SetTemperature(server.Api.World, blank, 900f);
      server.MarkDirty();

      Assert.True(twin.Sync());

      Assert.Equal(BevelBored, server.WorkStack()!.Collectible.Code.ToString());
      Assert.Contains(Glow(900f), Glows(twin));
    } finally {
      steps[0] = shipped;
      Unsee();
    }
  }

  // Fails when the jaws are sized on the seated blank and not on the work the vice draws.
  [Fact]
  public void The_jaws_close_on_the_drawn_work() {
    var (server, _, holder) = StandVice();
    try {
      SeatBlank(server, holder);
      for (int step = 0; step < 2; step++)
        BevelStep(server, holder, step);
      float closed = server.ViceJaw;

      ItemStack bored = Item(BevelBored);
      float[] pose = ViceRoutes.Hold(
        ViceRoutes.Making(shared.World.World, bored),
        true,
        0f
      )!;

      Assert.Equal(
        BenchDrawing.JawAngle(BenchPiece.Mesh(shared.World.Api, bored)!, pose),
        closed,
        0.01f
      );
    } finally {
      Unsee();
    }
  }

  // Fails when the heap does not grow with each cut: one heap after the drill, and none once the finished bored blank is
  // seated for the turning route.
  [Fact]
  public void The_bevels_chips_count_its_cut_steps() {
    var (server, twin, holder) = StandVice();
    try {
      SeatBlank(server, holder);
      twin.Sync();
      Assert.Equal(1, Drawn(twin));
      BevelStep(server, holder, 0);
      twin.Sync();
      Assert.Equal(1 + 1, Drawn(twin));
      BevelStep(server, holder, 1);
      twin.Sync();
      Assert.Equal(1, Drawn(twin));

      Assert.False(server.PieceInVice);
    } finally {
      Unsee();
    }
  }

  // Fails when the chips stay drawn after the blank is taken out cut, or when a blank with no cut yet draws a
  // heap.
  [Fact]
  public void The_chips_clear_when_the_part_and_bits_are_taken() {
    var (server, twin, holder) = StandVice();
    try {
      SeatBlank(server, holder);
      twin.Sync();
      int blank = Drawn(twin);
      Assert.Equal(1, blank);
      BevelStep(server, holder, 0);
      twin.Sync();
      Assert.True(Drawn(twin) > blank);

      Assert.True(server.Pull(holder.Player));
      twin.Sync();

      Assert.False(server.ViceLoaded);
      Assert.Equal(0, Drawn(twin));
    } finally {
      Unsee();
    }
  }

  // Fails when a blank taken out half worked and seated again loses its step: the step and the heap are not
  // drawn again.
  [Fact]
  public void A_reseated_half_worked_blank_brings_its_drawing_and_chips_back() {
    var (server, twin, holder) = StandVice();
    try {
      SeatBlank(server, holder);
      BevelStep(server, holder, 0);
      Assert.True(server.Pull(holder.Player));
      twin.Sync();
      Assert.Equal(0, Drawn(twin));
      ItemSlot back = holder.Hotbar.First(sl =>
        !sl.Empty && sl.Itemstack.Collectible.Code.ToString() == BevelBlank
      );

      holder.Hold(back.TakeOut(1));
      Assert.True(server.Seat(holder.Player));
      twin.Sync();

      Assert.Equal(1, server.SequenceStep);
      Assert.Equal(1 + 1, Drawn(twin));
    } finally {
      Unsee();
    }
  }

  // Fails when the chips or the bored blank enter a slot: the blank in the jaws stays the cast one, nothing in the
  // bench holds a bit mid-route, and the part's pull gives the route's one byproduct and nothing more.
  [Fact]
  public void The_chips_drop_nothing() {
    var (server, _, holder) = StandVice();
    try {
      SeatBlank(server, holder);
      BevelStep(server, holder, 0);

      Assert.Equal(
        BevelBlank,
        server
          .Inventory[BlockEntityWorkbench.ViceSlot]
          .Itemstack.Collectible.Code.ToString()
      );
      Assert.DoesNotContain(
        Enumerable
          .Range(0, server.Inventory.Count)
          .Select(i =>
            server.Inventory[i].Itemstack?.Collectible.Code.ToString()
          ),
        code => code == Chips || code == BevelBored
      );

      BevelStep(server, holder, 1);
      foreach (ItemSlot slot in holder.Hotbar)
        slot.Itemstack = null;
      Assert.True(server.Pull(holder.Player));

      Assert.Equal(
        1,
        holder
          .Hotbar.Where(sl =>
            !sl.Empty && sl.Itemstack.Collectible.Code.ToString() == Chips
          )
          .Sum(sl => sl.Itemstack.StackSize)
      );
    } finally {
      Unsee();
    }
  }

  // Fails when the craft that ends a sequence is not synced: the client keeps the spent bill drawn until the
  // window is opened. The server's SlotModified hook carries the sync of the craft's slot writes.
  [Fact]
  public void A_finished_craft_reaches_a_client_bench_with_no_window_open() {
    TestWorld world = shared.World;
    TestPlayer holder = TestPlayer.Create(world);
    SeeAs(holder);
    try {
      var (server, twin, _) = StandLaid(recipe: Recipe(Piping), layout: Piping);
      var client = (BlockEntityWorkbench)twin.Twin;
      twin.Sync();
      Assert.True(Drawn(twin) > 0);

      holder.Interact(server.Pos, Hammer(world), seconds: 2.2f);

      Assert.Equal(0, server.GridCount);
      Assert.True(twin.Sync());
      Assert.Equal(0, client.GridCount);
      Assert.Equal(0, Drawn(twin));
    } finally {
      Unsee();
    }
  }

  private static ItemStack[] Received(TestPlayer holder) =>
    [
      .. holder
        .Hotbar.Where(s =>
          !s.Empty && !s.Itemstack.Collectible.Code.Path.StartsWith("hammer-")
        )
        .Select(s => s.Itemstack),
    ];

  private GridRecipe Recipe(string recipe) =>
    shared.World.World.GridRecipes.First(r => r.Name.ToString() == recipe);

  private ItemStack Product(string recipe) =>
    Recipe(recipe).Output.ResolvedItemStack;

  // Fails when a finished one-step craft leaves its products in the output slot: the player gets nothing.
  [Fact]
  public void A_one_step_craft_puts_its_products_in_the_players_inventory() {
    TestWorld world = shared.World;
    TestPlayer holder = TestPlayer.Create(world);
    SeeAs(holder);
    try {
      var (server, _, _) = StandLaid(recipe: Recipe(Piping), layout: Piping);
      ItemStack made = Product(Piping);

      holder.Interact(server.Pos, Hammer(world), seconds: 2.2f);

      ItemStack got = Assert.Single(Received(holder));
      Assert.Equal(made.Collectible, got.Collectible);
      Assert.Equal(made.StackSize, got.StackSize);
      Assert.True(made.StackSize > 1);
      Assert.True(server.Inventory[BlockEntityWorkbench.OutputSlot].Empty);
    } finally {
      Unsee();
    }
  }

  // Fails when the top draws what the player could not receive: the output slot's stack then stands on the
  // table, or the products are lost.
  [Fact]
  public void A_full_inventory_leaves_the_products_in_the_slot_and_the_top_bare() {
    TestWorld world = shared.World;
    TestPlayer holder = TestPlayer.Create(world);
    SeeAs(holder);
    try {
      var (server, twin, _) = StandLaid(recipe: Recipe(Piping), layout: Piping);
      twin.Sync();
      Item stick = world.World.GetItem(new AssetLocation("game:stick"));
      Item rod = world.World.GetItem(new AssetLocation("game:rod-iron"));
      for (int i = 0; i < holder.Hotbar.Count; i++)
        holder.Hotbar[i].Itemstack = new ItemStack(i % 2 == 0 ? stick : rod, 1);
      ItemStack made = Product(Piping);

      holder.Interact(server.Pos, Hammer(world), seconds: 2.2f);

      ItemStack kept = server
        .Inventory[BlockEntityWorkbench.OutputSlot]
        .Itemstack;
      Assert.Equal(made.Collectible, kept.Collectible);
      Assert.Equal(made.StackSize, kept.StackSize);
      Assert.False(server.OutputShown);
      Assert.True(twin.Sync());
      Assert.Equal(0, Drawn(twin));
    } finally {
      Unsee();
    }
  }

  // Fails when a craft starts over a product that waits in the output slot: the step counts and the slot's
  // product is then buried under the next craft.
  [Fact]
  public void A_two_step_product_in_the_slot_holds_the_next_craft_until_it_is_taken() {
    TestWorld world = shared.World;
    GridRecipe two = TwoStepStraight();
    IList<GridRecipe> recipes = world.World.GridRecipes;
    recipes.Insert(0, two);
    try {
      TestPlayer holder = TestPlayer.Create(world);
      SeeAs(holder);
      var (server, _, _) = StandLaid(recipe: two);
      holder.Interact(server.Pos, Hammer(world), seconds: 1.2f);
      holder.Interact(server.Pos, Hammer(world), seconds: 1.2f);
      ItemSlot slot = server.Inventory[BlockEntityWorkbench.OutputSlot];
      Assert.False(slot.Empty);
      int made = slot.StackSize;
      Lay(server, two);
      int laid = server.GridCount;

      holder.Interact(server.Pos, Hammer(world), seconds: 1.2f);

      Assert.Equal(0, server.SequenceStep);
      Assert.Equal(laid, server.GridCount);
      Assert.Equal(made, slot.StackSize);

      slot.Itemstack = null;
      holder.Interact(server.Pos, Hammer(world), seconds: 1.2f);

      Assert.Equal(1, server.SequenceStep);
    } finally {
      recipes.Remove(two);
      Unsee();
    }
  }

  // Fails when the Craft button over a shown product drops its guard: the product is handed over unasked,
  // or the player is told nothing.
  [Fact]
  public void The_craft_button_over_a_shown_product_refuses_and_says_so() {
    TestWorld world = shared.World;
    GridRecipe plain = shared
      .World.World.GridRecipes.Single(r => r.Name.ToString() == Straight)
      .Clone();
    plain.Name = new AssetLocation("iiex:test plain straight");
    IList<GridRecipe> recipes = world.World.GridRecipes;
    recipes.Insert(0, plain);
    try {
      TestPlayer holder = TestPlayer.Create(world);
      SeeAs(holder);
      var (server, _, _) = StandLaid(recipe: plain);
      ItemSlot slot = server.Inventory[BlockEntityWorkbench.OutputSlot];
      slot.Itemstack = Product(Straight).Clone();
      server.OutputShown = true;
      int made = slot.StackSize;
      string[] grid = Held(server, 0, BlockEntityWorkbench.GridSlots);

      Assert.False(server.TryCraft(holder.Player));

      Assert.Equal(made, slot.StackSize);
      Assert.Empty(Received(holder));
      Assert.Equal(grid, Held(server, 0, BlockEntityWorkbench.GridSlots));
      Assert.Contains(
        holder.ServerPlayer!.ReceivedCalls(),
        c =>
          c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
          && (string)c.GetArguments()[0]! == BlockEntityWorkbench.StepLineCode
          && ((string)c.GetArguments()[1]!).Contains("outputfull")
      );
    } finally {
      recipes.Remove(plain);
      Unsee();
    }
  }

  // Fails when the server bench is not marked dirty by a slot change: a second player's client keeps the
  // old top until the next step or craft.
  [Fact]
  public void A_bill_laid_through_a_slot_reaches_a_client_bench_with_no_window_open() {
    TestWorld world = shared.World;
    TestPlayer holder = TestPlayer.Create(world);
    SeeAs(holder);
    try {
      var (server, twin, _) = StandLaid();
      var client = (BlockEntityWorkbench)twin.Twin;
      twin.Sync();
      ItemSlot slot = server.Inventory[0];
      slot.Itemstack = null;
      slot.MarkDirty();

      Assert.True(twin.Sync());
      Assert.True(client.Inventory[0].Empty);
    } finally {
      Unsee();
    }
  }
}
