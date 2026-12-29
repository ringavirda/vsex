using System;
using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The surface form each group of stock is drawn in: granular, fuel lumps, chunks, bits and bars.</summary>
public class BeddingBedFormTests {
  private const string Chunk = "game:ore-poor-nativecopper-andesite";
  private const string Nugget = "game:nugget-nativecopper";
  private const string PigChunk = "iiex:metalchunk-pigiron";
  private const string Pig = "iiex:pig";

  private static BeddingBed Full(string code, BedRole role, int items = 1125) {
    var bed = new BeddingBed();
    bed.Lay(code, role, items);
    return bed;
  }

  private static BeddingBed Stock(string code) =>
    code == "coke" ? Full("game:coke", BedRole.KilnFuel)
    : code == "crushed" ? Full("iiex:crushed-iron", BedRole.Ore)
    : Full(code, BedRole.Lump);

  private static BeddingBed UnderStock(string code, int under = 300) {
    var bed = new BeddingBed();
    bed.Lay("iiex:crushed-limestone", BedRole.Flux, under);
    bed.Lay(code, BedRole.Lump, 1125 - under);
    return bed;
  }

  private static IEnumerable<BeddingGeometry.BedPiece> TopPieces(
    IEnumerable<BeddingGeometry.BedPiece> pieces
  ) => pieces.Where(p => p.UvOrigin != null && !p.Lodged);

  private static (double Ex, double Ez) Extents(BeddingGeometry.BedPiece p) {
    double a = p.RotateY * Math.PI / 180;
    double w = p.X1 - p.X0;
    double d = p.Z1 - p.Z0;
    return (
      (w * Math.Abs(Math.Cos(a)) + d * Math.Abs(Math.Sin(a))) / 2,
      (w * Math.Abs(Math.Sin(a)) + d * Math.Abs(Math.Cos(a))) / 2
    );
  }

  private static double Faces(IEnumerable<BeddingGeometry.BedPiece> pieces) =>
    pieces.Sum(p => p.FaceCount);

  // Fails when a group is drawn in another group's form: the codes of each stock map to their own form.
  [Theory]
  [InlineData("game:coke", BedRole.KilnFuel, BedForm.Fuel)]
  [InlineData("game:charcoal", BedRole.KilnFuel, BedForm.Fuel)]
  [InlineData("iiex:crushed-iron", BedRole.Ore, BedForm.Granular)]
  [InlineData("iiex:burden", BedRole.Burden, BedForm.Granular)]
  [InlineData(Chunk, BedRole.Lump, BedForm.Lumps)]
  [InlineData("iiex:ore-ironstone", BedRole.Lump, BedForm.Lumps)]
  [InlineData(Nugget, BedRole.Lump, BedForm.Bits)]
  [InlineData("game:metalbit-iron", BedRole.Lump, BedForm.Bits)]
  [InlineData("iiex:metalbit-pigiron", BedRole.Lump, BedForm.Bits)]
  [InlineData("iiex:cuttings-iron", BedRole.Lump, BedForm.Bits)]
  [InlineData(PigChunk, BedRole.Lump, BedForm.Bars)]
  [InlineData(Pig, BedRole.Lump, BedForm.Bars)]
  public void Each_group_of_stock_is_drawn_in_its_form(
    string code,
    BedRole role,
    BedForm form
  ) {
    Assert.Equal(form, BeddingGeometry.FormOf(new BedLayer(code, 10, role)));
  }

  // Fails when a granular bed's pieces change from the bed as built: 425 faces and this checksum at seed 7.
  [Fact]
  public void Granular_pieces_are_unchanged_for_a_fixed_bed_and_seed() {
    var pieces = BeddingGeometry.Pieces(Stock("crushed"), 7);

    Assert.Equal(425, Faces(pieces));
    Assert.All(pieces, p => Assert.Equal(0, p.RotateY));
    Assert.All(pieces, p => Assert.Null(p.UvOrigin));
    Assert.Equal(
      GranularChecksum,
      pieces.Sum(p =>
        (p.X0 + 2 * p.X1 + 3 * p.Y1 + 5 * p.Z0 + 7 * p.Z1) * (p.Top ? 1 : 2)
      ),
      4
    );
  }

  private const double GranularChecksum = 6888.666667;

  // Fails when the form budget is broken: a full 10 vx bed of each form stays under 900 faces, as the page's vertex table.
  [Theory]
  [InlineData("crushed", 425)]
  [InlineData("coke", 806)]
  [InlineData(Chunk, 480)]
  [InlineData(Nugget, 780)]
  [InlineData(PigChunk, 475)]
  [InlineData(Pig, 475)]
  public void A_full_bed_of_each_form_draws_at_most_900_faces(
    string code,
    int expected
  ) {
    double faces = Faces(BeddingGeometry.Pieces(Stock(code), 7));

    Assert.InRange(faces, 1, 900);
    if (expected > 0)
      Assert.Equal(expected, faces);
  }

  // Fails when a fuel lump leaves its 5 vx grid cell, is not 3 or 4 vx on a side, or its top leaves
  // height -0.5..+1.5 or is under 1 vx above the base line.
  [Fact]
  public void Fuel_top_lumps_stand_in_their_cell_with_their_top_near_the_line() {
    var pieces = BeddingGeometry.Pieces(Stock("coke"), 7);
    double height = 10;
    double baseLine = 2 + height - 1;

    var lumps = pieces.Where(p => p.Flank).ToArray();

    Assert.True(lumps.Length > 60);
    foreach (var p in lumps) {
      int i = (int)Math.Floor((p.X0 + 12) / 5);
      int k = (int)Math.Floor((p.Z0 + 28) / 5);
      Assert.InRange(p.X1, -12 + 5 * i + 3, -12 + 5 * (i + 1));
      Assert.InRange(p.X1 - p.X0, 3, 4);
      Assert.InRange(p.Z1 - p.Z0, 1, 4);
      Assert.InRange(p.Z1, -28 + 5 * k + 1, -28 + 5 * (k + 1));
      Assert.Equal(baseLine, p.Y0, 6);
      Assert.InRange(p.Y1, 2 + height - 0.5 - 1e-6, 2 + height + 1.5 + 1e-6);
      Assert.True(p.Y1 >= p.Y0 + 1 - 1e-6);
    }
    Assert.True(lumps.Select(p => p.Y1).Distinct().Count() > 2);
  }

  // Fails when the fuel course's face segments all sit on the row's face: removing the setback leaves one value.
  [Fact]
  public void Fuel_face_segments_are_set_back_by_two_or_more_of_the_three_depths() {
    var pieces = BeddingGeometry.Pieces(Stock("coke"), 7);

    var segments = pieces.Where(p => p.Ends).ToArray();

    Assert.NotEmpty(segments);
    foreach (var row in segments.GroupBy(p => p.Y0)) {
      double face = 31 - (row.Key - 2 + 0.5) * BeddingGeometry.SlopeRun;
      double[] setbacks =
      [
        .. row.Select(p => Math.Round(face - p.Z1, 6)).Distinct().Order(),
      ];
      Assert.All(setbacks, s => Assert.Contains(s, new[] { 0.0, 0.5, 1.0 }));
      Assert.True(setbacks.Length >= 2, "row " + row.Key);
    }
  }

  // Fails when a top piece of any form leaves its tile or the 0.25 vx margin, or stands within 0.25 vx of the
  // crest: the tile clamp removed puts a long piece across its tile's edge.
  [Theory]
  [InlineData(Chunk, 8)]
  [InlineData(Nugget, 4)]
  [InlineData(PigChunk, 8)]
  [InlineData(Pig, 8)]
  public void Top_pieces_stay_inside_their_tile_and_behind_the_crest(
    string code,
    int tile
  ) {
    var bed = Stock(code);
    double crest = BeddingGeometry.CrestZ(bed);
    int seen = 0;
    foreach (int seed in new[] { 1, 7, 99 })
      foreach (var p in TopPieces(BeddingGeometry.Pieces(bed, seed))) {
        var (ex, ez) = Extents(p);
        double cx = (p.X0 + p.X1) / 2;
        double cz = (p.Z0 + p.Z1) / 2;
        double tx = Math.Floor(cx / tile) * tile;
        double tz = Math.Floor(cz / tile) * tile;
        Assert.True(cx - ex >= tx + 0.25 - 1e-6, $"{code} {cx - ex} {tx}");
        Assert.True(cx + ex <= tx + tile - 0.25 + 1e-6, $"{code} {cx + ex} {tx}");
        Assert.True(cz - ez >= tz + 0.25 - 1e-6, $"{code} {cz - ez} {tz}");
        Assert.True(cz + ez <= tz + tile - 0.25 + 1e-6, $"{code} {cz + ez} {tz}");
        Assert.True(cz + ez <= crest - 0.25 + 1e-6);
        seen++;
      }
    Assert.True(seen > 40);
  }

  // Fails when two pieces whose rotated boxes overlap in plan share a top height, so their tops z-fight: the second
  // tier's 2.5 vx height changed to 2 makes the two pieces of a tile alike.
  [Theory]
  [InlineData(Chunk)]
  [InlineData(Nugget)]
  [InlineData(PigChunk)]
  public void Overlapping_pieces_never_share_a_top_height(string code) {
    var bed = Stock(code);
    int overlaps = 0;
    foreach (int seed in new[] { 1, 2, 3, 4, 5, 6, 7, 8 }) {
      var pieces = TopPieces(BeddingGeometry.Pieces(bed, seed)).ToArray();
      for (int a = 0; a < pieces.Length; a++)
        for (int b = a + 1; b < pieces.Length; b++) {
          var (ax, az) = Extents(pieces[a]);
          var (bx, bz) = Extents(pieces[b]);
          bool overlap =
            Math.Abs(
              (pieces[a].X0 + pieces[a].X1 - pieces[b].X0 - pieces[b].X1) / 2
            )
              < ax + bx
            && Math.Abs(
              (pieces[a].Z0 + pieces[a].Z1 - pieces[b].Z0 - pieces[b].Z1) / 2
            )
              < az + bz;
          if (!overlap)
            continue;
          overlaps++;
          Assert.NotEqual(
            Math.Round(pieces[a].Y1, 6),
            Math.Round(pieces[b].Y1, 6)
          );
        }
    }
    Assert.True(overlaps > 0);
  }

  // Fails when a piece lodged in a riser does not stand 0.5 vx in front of its row's face, or its back is
  // behind the back wall: the face offset removed, or the guard on the back.
  [Fact]
  public void Lodged_pieces_front_the_face_by_half_a_vx() {
    var bed = Stock(Chunk);

    var lodged = BeddingGeometry.Pieces(bed, 7).Where(p => p.Lodged).ToArray();

    Assert.True(lodged.Length > 10);
    foreach (var p in lodged) {
      int row = (int)Math.Floor(p.Y0 - 2 + 1e-6);
      double face = 31 - (row + 0.5) * BeddingGeometry.SlopeRun;
      var (_, ez) = Extents(p);
      Assert.Equal(face + 0.5, (p.Z0 + p.Z1) / 2 + ez, 6);
    }
  }

  // Fails when a lodged piece of a dug bed reaches behind the back wall at z -28.
  [Theory]
  [InlineData(Chunk)]
  [InlineData(PigChunk)]
  public void Lodged_pieces_of_a_dug_bed_stay_in_front_of_the_back_wall(
    string code
  ) {
    int total = 0;
    foreach (int seed in new[] { 1, 7, 99 }) {
      var bed = new BeddingBed();
      bed.Lay("iiex:crushed-limestone", BedRole.Flux, 100);
      bed.Lay(code, BedRole.Lump, 400);
      bed.Lay("iiex:crushed-iron", BedRole.Ore, 600);
      bed.Cut();
      while (bed.Left > 3) {
        bed.Dig(1);
        foreach (
          var p in BeddingGeometry.Pieces(bed, seed).Where(p => p.Lodged)
        ) {
          var (_, ez) = Extents(p);
          Assert.True(
            (p.Z0 + p.Z1) / 2 - ez > -28,
            $"{code} {bed.Left} {seed}"
          );
          total++;
        }
      }
    }
    Assert.True(total > 0);
  }

  // Fails when a layer's pieces move as it thickens, or a new layer index leaves their yaws where they were:
  // the layer index taken out of the yaw hash.
  [Fact]
  public void Thickening_keeps_the_pieces_and_a_new_layer_index_moves_them() {
    var thin = BeddingGeometry.Pieces(Full(Chunk, BedRole.Lump, 600), 7);
    var thick = BeddingGeometry.Pieces(Full(Chunk, BedRole.Lump, 700), 7);
    var same = BeddingGeometry.Pieces(Full(Chunk, BedRole.Lump), 7);
    var over = BeddingGeometry.Pieces(UnderStock(Chunk), 7);

    var thinKeys = TopPieces(thin).Select(Key).ToHashSet();
    var thickKeys = TopPieces(thick).Select(Key).ToHashSet();
    Assert.True(thickKeys.Count > 20);
    Assert.Subset(thinKeys, thickKeys);
    var overFirst = FirstPerTile(over);
    var sameFirst = FirstPerTile(same);
    var tiles = overFirst.Keys.Intersect(sameFirst.Keys).ToArray();
    Assert.True(tiles.Length > 20);
    Assert.True(
      tiles.Count(t => overFirst[t] != sameFirst[t]) > tiles.Length / 2
    );
  }

  private static Dictionary<(int, int), float> FirstPerTile(
    IEnumerable<BeddingGeometry.BedPiece> pieces
  ) =>
    TopPieces(pieces)
      .GroupBy(p =>
        (
          (int)Math.Floor((p.X0 + p.X1) / 16),
          (int)Math.Floor((p.Z0 + p.Z1) / 16)
        )
      )
      .ToDictionary(g => g.Key, g => g.First().RotateY);

  private static (double, double, float, (float, float)?) Key(
    BeddingGeometry.BedPiece p
  ) => (p.X0, p.Z0, p.RotateY, p.UvOrigin);

  // Fails when a bar is drawn as a chunk: its long side under three times its short.
  [Theory]
  [InlineData(PigChunk)]
  [InlineData(Pig)]
  public void Every_bar_piece_is_at_least_three_times_as_long_as_it_is_wide(
    string code
  ) {
    var pieces = BeddingGeometry
      .Pieces(Stock(code), 7)
      .Where(p => p.UvOrigin != null)
      .ToArray();

    Assert.True(pieces.Length > 40);
    Assert.All(
      pieces,
      p =>
        Assert.True(
          Math.Max(p.X1 - p.X0, p.Z1 - p.Z0)
            >= 3 * Math.Min(p.X1 - p.X0, p.Z1 - p.Z0),
          $"{p.X1 - p.X0} x {p.Z1 - p.Z0}"
        )
    );
  }

  // Fails when a pig is drawn the length of a pig chunk, or past the tile's span.
  [Fact]
  public void A_pig_bar_is_longer_than_a_pig_chunk_bar_and_fits_its_tile() {
    double ChunkLong = TopPieces(BeddingGeometry.Pieces(Stock(PigChunk), 7))
      .Max(p => p.X1 - p.X0);
    double PigLong = TopPieces(BeddingGeometry.Pieces(Stock(Pig), 7))
      .Max(p => p.X1 - p.X0);

    Assert.InRange(ChunkLong, 4.5, 5.5);
    Assert.True(PigLong > ChunkLong);
    Assert.True(PigLong <= 7.5);
  }
}
