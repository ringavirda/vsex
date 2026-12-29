using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire's stock by seat, through the clicks at its mouth with the fire saved and loaded between:
/// a piece keeps its seat, the top piece comes out first, pieces lie apart and rest on one another, and an old save
/// loads into valid seats.</summary>
public class HollowFireSeatTests {
  private static readonly (float X, float Y, float Z) WestFront =
      (0f, 22f, 25f),
    EastBack = (20f, 22f, 10f),
    LongBack = (4f, 22f, 10f),
    LongFront = (4f, 22f, 25f),
    Middle = (8f, 22f, 19f);

  private static HollowFireBlockTests.Rig Open() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    return rig;
  }

  private static ItemStack Hot(
    HollowFireBlockTests.Rig rig,
    WorkPiece piece,
    float tempC,
    string code = "iiex:stock-a"
  ) => HollowFireFireTests.Stock(rig, code, piece, tempC);

  private static void Reload(HollowFireBlockTests.Rig rig) {
    var tree = new TreeAttribute();
    rig.Fire.ToTreeAttributes(tree);
    rig.Fire.FromTreeAttributes(tree, rig.World.World);
  }

  private static List<HollowFireMesh.Laid> Drawn(
    HollowFireBlockTests.Rig rig
  ) => (List<HollowFireMesh.Laid>)ReflectionHelpers.Invoke(rig.Fire, "Laid")!;

  private static object?[][] ErrorCalls(HollowFireBlockTests.Rig rig) =>
    [
      .. rig
        .Player.ServerPlayer!.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => c.GetArguments()),
    ];

  private static int Count(HollowFireBlockTests.Rig rig, Place place) =>
    rig.Fire.LayersIn(place).Count;

  // Lays pieces at the mouth until the place under the cursor and every place beside it refuse; the fire is saved and
  // loaded every third piece.
  private static void Fill(
    HollowFireBlockTests.Rig rig,
    Func<ItemStack> piece,
    (float X, float Y, float Z) at
  ) {
    for (int laid = 0; laid < 400; laid++) {
      int before = Places();
      HollowFireFireTests.Mouth(rig, piece(), at);
      if (Places() == before)
        return;
      if (laid % 3 == 2)
        Reload(rig);
    }
    Assert.Fail("the fire never refused");

    int Places() =>
      Enum.GetValues<Place>().Sum(p => rig.Fire.LayersIn(p).Count);
  }

  private record Box(
    Place Place,
    int Layer,
    float X0,
    float X1,
    float Y0,
    float Y1,
    float Z0,
    float Z1,
    float Width
  );

  private static List<Box> Boxes(HollowFireBlockTests.Rig rig) =>
    [
      .. Drawn(rig)
        .Select(p =>
        {
          WorkPiece piece = p.Piece!;
          Seat seat = p.Seat!.Value;
          float along = seat.Turned ? piece.Width : piece.Length;
          float across = seat.Turned ? piece.Length : piece.Width;
          float yaw = MathF.Abs(seat.Yaw) * MathF.PI / 180f;
          float ex = along * MathF.Cos(yaw) + across * MathF.Sin(yaw);
          float ez = across * MathF.Cos(yaw) + along * MathF.Sin(yaw);
          var at = HollowFireMesh.PlaceAnchors[(int)p.Place];
          float y0 = RestY + seat.Rise;
          return new Box(
            p.Place,
            seat.Layer,
            at.X + seat.X - ex / 2f,
            at.X + seat.X + ex / 2f,
            y0,
            y0 + piece.Thickness,
            at.Z + seat.Z - ez / 2f,
            at.Z + seat.Z + ez / 2f,
            piece.Width
          );
        }),
    ];

  private static bool Over(Box a, Box b) =>
    a.X0 < b.X1 - 1e-3f
    && b.X0 < a.X1 - 1e-3f
    && a.Z0 < b.Z1 - 1e-3f
    && b.Z0 < a.Z1 - 1e-3f;

  private static float Apart(Box a, Box b) {
    float dx = MathF.Max(0f, MathF.Max(a.X0 - b.X1, b.X0 - a.X1));
    float dz = MathF.Max(0f, MathF.Max(a.Z0 - b.Z1, b.Z0 - a.Z1));
    return MathF.Sqrt(dx * dx + dz * dz);
  }

  private static void AssertLiesApartAndOnOneAnother(
    HollowFireBlockTests.Rig rig
  ) {
    List<Box> boxes = Boxes(rig);
    for (int i = 0; i < boxes.Count; i++) {
      Box a = boxes[i];
      Assert.True(
        a.X0 >= HollowMinX - 1e-3f
          && a.X1 <= HollowMaxX + 1e-3f
          && a.Z0 >= HollowMinZ - 1e-3f
          && a.Z1 <= HollowMaxZ + 1e-3f
          && a.Y1 <= RestY + HandlingLimits.HollowMouthThickness + 1e-3f,
        $"piece {i} in {a.Place} leaves the hollow"
      );
      for (int j = i + 1; j < boxes.Count; j++) {
        Box b = boxes[j];
        if (a.Layer == b.Layer && a.Place == b.Place)
          Assert.True(
            Apart(a, b) >= MathF.Min(a.Width, b.Width) / 4f - 1e-3f,
            $"pieces {i} and {j} in {a.Place} lie closer than a quarter width"
          );
        if (Over(a, b))
          Assert.True(
            MathF.Abs(a.Y0 - b.Y0) > 1e-3f
              && (a.Y0 < b.Y0 ? a.Y1 <= b.Y0 + 1e-3f : b.Y1 <= a.Y0 + 1e-3f),
            $"pieces {i} and {j} pass through one another"
          );
      }
      if (a.Layer == 0)
        Assert.Equal(RestY, a.Y0, 3);
      else
        Assert.True(
          boxes.Any(b =>
            b.Place == a.Place
            && b.Layer == a.Layer - 1
            && Over(a, b)
            && MathF.Abs(b.Y1 - a.Y0) < 1e-3f
          ),
          $"piece {i} in {a.Place} floats"
        );
    }
  }

  // Fails when a seat's position is read from how many lie in the place: the bloom laid past the bar is drawn on the
  // bar's seat, or the seat of the first piece moves when the second is laid.
  [Fact]
  public void A_piece_keeps_its_seat_while_others_are_laid_taken_and_saved() {
    var rig = Open();
    HollowFireFireTests.Mouth(
      rig,
      Hot(rig, HollowFireFireTests.Bar, 500f),
      LongBack
    );
    Reload(rig);
    var seats = new Dictionary<float, Seat>();
    foreach (float heat in new[] { 100f, 200f, 300f, 400f }) {
      HollowFireFireTests.Mouth(
        rig,
        Hot(rig, HollowFireFireTests.Bloom, heat),
        WestFront
      );
      Reload(rig);
      foreach (var p in Drawn(rig).Where(p => p.Place == Place.WestFront))
        if (!seats.TryAdd(p.TempC, p.Seat!.Value))
          Assert.Equal(seats[p.TempC], p.Seat!.Value);
    }
    Assert.Equal(4, Count(rig, Place.WestFront));

    HollowFireFireTests.Mouth(rig, null, WestFront);
    Reload(rig);
    HollowFireFireTests.Mouth(rig, null, WestFront);
    Reload(rig);
    foreach (var p in Drawn(rig).Where(p => p.Place == Place.WestFront))
      Assert.Equal(seats[p.TempC], p.Seat!.Value);

    Assert.Equal(2, Count(rig, Place.WestFront));
    Assert.Equal(
      SeatOf(Kind.Short, new Heated(5f, 2f, 2f), 1).Z,
      seats[200f].Z,
      0
    );
    Assert.Empty(HollowFireFireTests.Errors(rig));
  }

  // Fails when the piece below goes first (TryTake removing index 0): the bloom laid first comes out of a place of four
  // at the click.
  [Fact]
  public void The_top_piece_of_the_place_aimed_at_comes_out_first() {
    var rig = Open();
    foreach (float heat in new[] { 100f, 200f, 300f, 400f })
      HollowFireFireTests.Mouth(
        rig,
        Hot(rig, HollowFireFireTests.Bloom, heat),
        HollowFireFireTests.WestBack
      );

    foreach (float left in new[] { 3f, 2f, 1f, 0f }) {
      Reload(rig);
      Assert.True(
        HollowFireFireTests.Mouth(rig, null, HollowFireFireTests.WestBack)
      );
      Assert.Equal(
        new[] { 100f, 200f, 300f, 400f }.Take((int)left),
        Soaked(rig, Place.WestBack)
      );
    }
    Assert.Equal(0, Count(rig, Place.WestBack));
  }

  // Fails when the second pile is dropped (a place holds four blooms), stands without its gap, or the fire does not hold 32 blooms: each
  // stove place filled by clicks with a save and load on the way lies in two piles inside its 14 by 8, the first pile's seats west of the second's.
  [Fact]
  public void Four_stove_places_hold_two_clear_piles_each() {
    var rig = Open();
    foreach (
      var aim in new[]
      {
        HollowFireFireTests.WestBack,
        WestFront,
        EastBack,
        HollowFireFireTests.EastFront,
      }
    )
      Fill(rig, () => Hot(rig, HollowFireFireTests.Bloom, 700f), aim);
    Assert.Equal(32, Enum.GetValues<Place>().Sum(p => Count(rig, p)));
    AssertLiesApartAndOnOneAnother(rig);

    List<Box> boxes = Boxes(rig);
    foreach (
      Place place in new[]
      {
        Place.WestBack,
        Place.WestFront,
        Place.EastBack,
        Place.EastFront,
      }
    ) {
      float centre = HollowFireMesh.PlaceAnchors[(int)place].X;
      List<Box> here = [.. boxes.Where(b => b.Place == place)];
      Assert.Equal(8, here.Count);
      Assert.All(
        here,
        b =>
          Assert.True(
            b.X0 >= centre - ShortLength / 2f - 1e-3f
              && b.X1 <= centre + ShortLength / 2f + 1e-3f,
            $"a bloom in {place} leaves its place"
          )
      );
      List<Box> first = [.. here.Where(b => (b.X0 + b.X1) / 2f < centre)];
      List<Box> second = [.. here.Where(b => (b.X0 + b.X1) / 2f > centre)];
      Assert.Equal(4, first.Count);
      Assert.Equal(4, second.Count);
      Assert.True(
        first.Max(b => b.X1) < second.Min(b => b.X0) - 1f,
        $"the piles of {place} stand closer than a bloom's width less a hand's play"
      );
    }
  }

  // Fails when the pile aimed at is not the one taken from (TryTake removing the last piece of the place): the click
  // west of the middle takes the east pile's top bloom; or when an emptied pile is not answered by the last pile.
  [Fact]
  public void The_top_bloom_of_the_pile_aimed_at_comes_out_else_that_of_the_last_pile() {
    var rig = Open();
    foreach (
      float heat in new[] { 100f, 200f, 300f, 400f, 500f, 600f, 700f, 800f }
    )
      HollowFireFireTests.Mouth(
        rig,
        Hot(rig, HollowFireFireTests.Bloom, heat),
        HollowFireFireTests.WestBack
      );
    var west = (-8.5f, 22f, 10f);
    var east = (-0.5f, 22f, 10f);

    Reload(rig);
    Assert.True(HollowFireFireTests.Mouth(rig, null, west));
    Assert.Equal(
      new[] { 100f, 200f, 300f, 500f, 600f, 700f, 800f },
      Soaked(rig, Place.WestBack)
    );
    Reload(rig);
    Assert.True(HollowFireFireTests.Mouth(rig, null, east));
    Assert.Equal(
      new[] { 100f, 200f, 300f, 500f, 600f, 700f },
      Soaked(rig, Place.WestBack)
    );
    for (int i = 0; i < 3; i++)
      Assert.True(HollowFireFireTests.Mouth(rig, null, west));
    Reload(rig);
    Assert.Equal(new[] { 500f, 600f, 700f }, Soaked(rig, Place.WestBack));
    Assert.True(HollowFireFireTests.Mouth(rig, null, west));
    Assert.Equal(new[] { 500f, 600f }, Soaked(rig, Place.WestBack));
  }

  // Fails when a gap or a rest is lost on the way in: every place of every kind filled by clicks, saved and loaded on
  // the way, holds its count with its pieces apart, none through another or floating.
  [Fact]
  public void Filled_places_hold_their_count_apart_and_resting() {
    var rig = Open();
    foreach (
      var aim in new[]
      {
        HollowFireFireTests.WestBack,
        WestFront,
        EastBack,
        HollowFireFireTests.EastFront,
      }
    )
      Fill(rig, () => Hot(rig, HollowFireFireTests.Bloom, 700f), aim);
    foreach (
      Place place in new[]
      {
        Place.WestBack,
        Place.WestFront,
        Place.EastBack,
        Place.EastFront,
      }
    )
      Assert.Equal(8, Count(rig, place));
    AssertLiesApartAndOnOneAnother(rig);

    var bars = Open();
    foreach (var aim in new[] { LongBack, LongFront })
      Fill(bars, () => Hot(bars, HollowFireFireTests.Bar, 700f), aim);
    Assert.Equal(24, Count(bars, Place.LongBack));
    Assert.Equal(24, Count(bars, Place.LongFront));
    AssertLiesApartAndOnOneAnother(bars);

    var plates = Open();
    Fill(plates, () => Hot(plates, HollowFireFireTests.Plate, 700f), Middle);
    AssertLiesApartAndOnOneAnother(plates);
    Assert.True(Count(plates, Place.Plate) > 1);
  }

  // Fails when the refusal does not name what lies there, or says no place is free while one is.
  [Fact]
  public void A_place_of_another_kind_is_named_and_full_is_said_only_when_none_is_free() {
    var rig = Open();
    ItemStack bloom = Hot(rig, HollowFireFireTests.Bloom, 700f);
    HollowFireFireTests.Mouth(rig, bloom, HollowFireFireTests.WestBack);

    ItemStack other = Hot(
      rig,
      new WorkPiece(Stock.Bloom, 2f, 0f),
      20f,
      "iiex:stock-c"
    );
    HollowFireFireTests.Mouth(rig, other, HollowFireFireTests.WestBack);
    Assert.Equal(
      ["iiex-hollowfire-mixedpile"],
      HollowFireFireTests.Errors(rig)
    );
    Assert.Equal(
      rig.Fire.LayersIn(Place.WestBack)[0].GetName(),
      ((object[])ErrorCalls(rig)[0][2]!)[0]
    );

    foreach (
      var aim in new[] { WestFront, EastBack, HollowFireFireTests.EastFront }
    )
      for (int i = 0; i < 8; i++)
        HollowFireFireTests.Mouth(
          rig,
          Hot(rig, HollowFireFireTests.Bloom, 700f),
          aim
        );
    for (int i = 0; i < 7; i++)
      HollowFireFireTests.Mouth(
        rig,
        Hot(rig, HollowFireFireTests.Bloom, 700f),
        HollowFireFireTests.WestBack
      );
    Assert.Equal(
      ["iiex-hollowfire-mixedpile"],
      HollowFireFireTests.Errors(rig)
    );

    HollowFireFireTests.Mouth(
      rig,
      Hot(rig, HollowFireFireTests.Bloom, 700f),
      HollowFireFireTests.WestBack
    );
    Assert.Equal(
      ["iiex-hollowfire-mixedpile", "iiex-hollowfire-full"],
      HollowFireFireTests.Errors(rig)
    );
  }

  // Fails when a slot is lost or doubled on load: an old save's pieces come back fewer, or two to a seat.
  [Fact]
  public void An_old_save_loads_every_piece_into_its_own_seat() {
    var rig = Open();
    foreach (float heat in new[] { 100f, 200f, 300f, 400f })
      HollowFireFireTests.Mouth(
        rig,
        Hot(rig, HollowFireFireTests.Bloom, heat),
        HollowFireFireTests.WestBack
      );
    HollowFireFireTests.Mouth(
      rig,
      Hot(rig, HollowFireFireTests.Bar, 500f),
      LongFront
    );
    var tree = new TreeAttribute();
    rig.Fire.ToTreeAttributes(tree);
    var stock = (ITreeAttribute)tree["stock"];
    stock.RemoveAttribute("v");
    var west = (ITreeAttribute)stock["p" + (int)Place.WestBack];
    int[] old = [9, 0, 5, 2];
    for (int k = 0; k < 4; k++)
      west.SetInt("c" + k, old[k]);

    rig.Fire.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(4, Count(rig, Place.WestBack));
    Assert.Equal(1, Count(rig, Place.LongFront));
    var drawn = Drawn(rig).Where(p => p.Place == Place.WestBack).ToList();
    Assert.Equal(
      [100f, 200f, 300f, 400f],
      drawn.Select(p => p.TempC).OrderBy(t => t)
    );
    Assert.Equal(4, drawn.Select(p => p.Seat!.Value).Distinct().Count());
    AssertLiesApartAndOnOneAnother(rig);
  }

  private static readonly string[] SheetGroups =
  [
    "Door",
    "Flame",
    "Leak",
    "Bed",
    "Bellows",
    "Low",
    "Empty",
    "Lit",
  ];

  private static void WriteShape(
    HollowFireBlockTests.Rig rig,
    string baseShape,
    string path
  ) {
    JObject shape = JObject.Parse(File.ReadAllText(baseShape));
    shape.Remove("animations");
    void Strip(JArray elements) {
      foreach (JObject e in elements.OfType<JObject>().ToList()) {
        if (SheetGroups.Contains((string?)e["name"]))
          e.Remove();
        else if (e["children"] is JArray c)
          Strip(c);
      }
    }
    Strip((JArray)shape["elements"]!);
    var added = new JArray();
    foreach (Box b in Boxes(rig)) {
      var faces = new JObject();
      foreach (
        string f in new[] { "north", "east", "south", "west", "up", "down" }
      )
        faces[f] = new JObject {
          ["texture"] = "#iron5",
          ["uv"] = new JArray(0, 0, 16, 16),
        };
      added.Add(
        new JObject {
          ["name"] = "Piece",
          ["from"] = new JArray(b.X0, b.Y0, b.Z0),
          ["to"] = new JArray(b.X1, b.Y1, b.Z1),
          ["faces"] = faces,
        }
      );
    }
    ((JArray)shape["elements"]!).Add(
      new JObject {
        ["name"] = "Pieces",
        ["from"] = new JArray(0, 0, 0),
        ["to"] = new JArray(0, 0, 0),
        ["children"] = added,
      }
    );
    File.WriteAllText(path, shape.ToString());
  }

  // Writes the fire's open shape with the pieces its seats give, a panel to a file, when EXMOD_FIRE_SHEET names the
  // folder and EXMOD_FIRE_BASE the fire's shape.
  [Fact]
  public void The_sheet_shapes_are_written_on_request() {
    string? dir = Environment.GetEnvironmentVariable("EXMOD_FIRE_SHEET");
    string? baseShape = Environment.GetEnvironmentVariable("EXMOD_FIRE_BASE");
    if (dir == null || baseShape == null)
      return;
    Directory.CreateDirectory(dir);
    WorkPiece Of(string form) =>
      WorkPiece.Fresh(StockFormRegistry.Shared.All[form]);
    foreach (int n in new[] { 1, 2, 3, 4, 5, 8 }) {
      var rig = Open();
      for (int i = 0; i < n; i++)
        HollowFireFireTests.Mouth(
          rig,
          Hot(rig, HollowFireFireTests.Bloom, 700f),
          HollowFireFireTests.WestBack
        );
      WriteShape(rig, baseShape, Path.Combine(dir, $"blooms{n}.json"));
    }
    var full = Open();
    foreach (
      var aim in new[]
      {
        HollowFireFireTests.WestBack,
        WestFront,
        EastBack,
        HollowFireFireTests.EastFront,
      }
    )
      Fill(full, () => Hot(full, HollowFireFireTests.Bloom, 700f), aim);
    WriteShape(full, baseShape, Path.Combine(dir, "full.json"));
    var square = Open();
    for (int i = 0; i < 4; i++)
      HollowFireFireTests.Mouth(
        square,
        Hot(square, Of("squarebar"), 700f),
        LongBack
      );
    WriteShape(square, baseShape, Path.Combine(dir, "squarebars.json"));
    var rods = Open();
    foreach (var aim in new[] { WestFront, HollowFireFireTests.EastFront })
      for (int i = 0; i < 4; i++)
        HollowFireFireTests.Mouth(
          rods,
          Hot(rods, HollowFireFireTests.Bloom, 700f),
          aim
        );
    for (int i = 0; i < 48; i++)
      HollowFireFireTests.Mouth(
        rods,
        Hot(rods, Of("smallsquare"), 700f),
        LongBack
      );
    WriteShape(rods, baseShape, Path.Combine(dir, "rods.json"));
  }

  private static float[] Soaked(HollowFireBlockTests.Rig rig, Place place) =>
    [
      .. rig
        .Fire.LayersIn(place)
        .Select(s => s.Collectible.GetTemperature(rig.World.World, s))
        .OrderBy(t => t),
    ];

  private static void Light(HollowFireBlockTests.Rig rig) {
    var heap = new DummySlot(HollowFireFireTests.Coke(rig, 8));
    for (int i = 0; i < 8; i++)
      Assert.Equal(Refusal.None, rig.Fire.TryAddFuel(heap));
    Assert.Equal(Refusal.None, rig.Fire.TryLight());
    rig.Fire.MainBlast = MaxBlast;
  }

  // Fails when the soak reads the order or the saves: the same four blooms laid another way, taken from and saved
  // between, soak to other heats.
  [Fact]
  public void Equal_contents_soak_equally_however_they_were_laid() {
    var plain = Open();
    for (int i = 0; i < 4; i++)
      HollowFireFireTests.Mouth(
        plain,
        Hot(plain, HollowFireFireTests.Bloom, 20f),
        HollowFireFireTests.WestBack
      );
    var shuffled = Open();
    for (int i = 0; i < 6; i++) {
      HollowFireFireTests.Mouth(
        shuffled,
        Hot(shuffled, HollowFireFireTests.Bloom, 20f),
        HollowFireFireTests.WestBack
      );
      if (i % 2 == 1 && i < 4)
        HollowFireFireTests.Mouth(shuffled, null, HollowFireFireTests.WestBack);
      Reload(shuffled);
    }
    Assert.Equal(4, Count(shuffled, Place.WestBack));
    foreach (var rig in new[] { plain, shuffled }) {
      Light(rig);
      rig.Fire.ToggleWest();
      HollowFireFireTests.Pass(rig, 0.5);
    }

    Assert.Equal(
      Soaked(plain, Place.WestBack),
      Soaked(shuffled, Place.WestBack)
    );
    Assert.Equal(plain.Fire.Coke, shuffled.Fire.Coke, 4);
  }

  // Fails when the soak follows the place and not the piece's floor: a 20 long bar behind the west leaf soaks
  // slower under the east leaf's lift, as the bar over the joint does under either.
  [Fact]
  public void The_slower_soak_follows_the_leaves_a_piece_lies_behind() {
    float Run(bool west, bool east) {
      var rig = Open();
      HollowFireFireTests.Mouth(
        rig,
        Hot(rig, HollowFireFireTests.Bar, 20f),
        LongBack
      );
      Light(rig);
      if (!west)
        rig.Fire.ToggleWest();
      if (!east)
        rig.Fire.ToggleEast();
      HollowFireFireTests.Pass(rig, 0.3);
      return Soaked(rig, Place.LongBack)[0];
    }

    float eastOnly = Run(false, true);
    float westOnly = Run(true, false);

    Assert.True(eastOnly > westOnly + 1f, $"east {eastOnly} west {westOnly}");
  }
}
