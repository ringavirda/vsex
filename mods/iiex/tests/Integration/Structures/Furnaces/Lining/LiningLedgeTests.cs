using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Client.Tesselation;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using Cell = (int X, int Y, int Z);

namespace IronIndustryExpanded.Tests;

/// <summary>The undersides and tops of the lined bricks that look into the shaft are drawn in refractory.</summary>
[Collection(ItemViewsCollection.Name)]
public partial class LiningLedgeTests : IClassFixture<LinedBrickTests.Loaded> {
  private const string Brick = "iiex:bandedbrick-plain-red";
  private const string Pile = "iiex:furnace-chargepile";

  // Sets the tesselator's cell steps.
  public LiningLedgeTests() => _ = new LiningCornerTests();

  private static Block Get(string code) =>
    LinedBrickTests.Loaded.Current.World.GetBlock(new AssetLocation(code))
    ?? throw new InvalidOperationException(code);

  // The layout's cells with the code each asks, and those that are open on a formed furnace.
  private static (Dictionary<Cell, string> Codes, HashSet<Cell> Open) Drawing(
    Action<MultiblockLayoutBuilder> draw
  ) {
    var attributes = (JObject)
      ExBlockDef.Create("iiex", "ledgeprobe").MultiblockLayout(draw).ToJson()[
        "attributes"
      ]!;
    JToken structure = attributes["multiblockStructure"]!;
    Dictionary<int, string> named = ((JObject)structure["blockNumbers"]!)
      .Properties()
      .GroupBy(p => (int)p.Value)
      .ToDictionary(g => g.Key, g => g.First().Name);
    Dictionary<Cell, string> codes = structure["offsets"]!.ToDictionary(
      o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!),
      o => named[(int)o["w"]!]
    );
    IReadOnlySet<Cell> charged = MultiblockCellRoles
      .FromAttributes(new JsonObject(attributes))
      .CellsOf(FurnaceCellRoles.Chargeable);
    return (
      codes,
      [
        .. codes
          .Where(c => charged.Contains(c.Key) || c.Value.EndsWith(":air"))
          .Select(c => c.Key),
      ]
    );
  }

  private static bool Laid(string code) =>
    !code.Contains("filler") && !code.Contains("furnace-");

  // The parts of the brick's top or underside, a voxel a point, by the texture drawn there.
  private static HashSet<int> Textures(MeshData mesh, BlockFacing face) {
    float plane = face == BlockFacing.UP ? 1 : 0;
    var level = LiningCornerTests
      .Quads(mesh)
      .Where(q =>
        Math.Abs(q.Low(1) - plane) < 1e-4f
        && Math.Abs(q.High(1) - plane) < 1e-4f
      )
      .ToList();
    HashSet<int> seen = [];
    for (float x = 0.5f / 16; x < 1; x += 1f / 16)
      for (float z = 0.5f / 16; z < 1; z += 1f / 16)
        seen.Add(
          Assert
            .Single(
              level,
              q => x > q.Low(0) && x < q.High(0) && z > q.Low(2) && z < q.High(2)
            )
            .Texture
        );
    return seen;
  }

  private static readonly int[] Refractory = [LiningCornerTests.LiningTexture];

  private static Cell Turned(Cell at, int angle) {
    BlockPos turned = ExOrientation.GlobalPos(
      new BlockPos(0, 0, 0),
      at.X,
      at.Y,
      at.Z,
      angle
    );
    return (turned.X, turned.Y, turned.Z);
  }

  // Fails when a laid brick's face that looks into the shaft of a formed, lined furnace shows common brick.
  [Theory]
  [InlineData("blast", "game:air", 0)]
  [InlineData("blast", Pile, 0)]
  [InlineData("blast", "game:air", 90)]
  [InlineData("blast", "game:air", 180)]
  [InlineData("blast", "game:air", 270)]
  [InlineData("cupola", Pile, 0)]
  public void Every_laid_ledge_of_a_lined_furnace_is_refractory(
    string which,
    string held,
    int angle
  ) {
    bool blast = which == "blast";
    LiningFurnace furnace = blast ? LiningFurnace.Blast : LiningFurnace.Cupola;
    var (codes, open) = Drawing(
      blast ? ColdBlastFurnaceLayout.Draw : CupolaFurnaceLayout.Draw
    );
    codes = codes.ToDictionary(c => Turned(c.Key, angle), c => c.Value);
    open = [.. open.Select(c => Turned(c, angle))];
    Dictionary<Cell, string> lined = furnace
      .Levels.SelectMany(furnace.CellsOf)
      .ToDictionary(
        c => (c.Pos.X, c.Pos.Y, c.Pos.Z),
        c => BandedBrick.Code(c.Kind, "red", c.Side)
      );
    string Standing(Cell at) =>
      open.Contains(at) ? held
      : lined.TryGetValue(at, out string? brick) ? brick
      : codes.ContainsKey(at) ? Brick
      : "game:air";
    BlockPos hearth = LiningCornerTests.Claimed(furnace);
    List<string> ledges = [];

    foreach (Cell cell in open)
      foreach (BlockFacing face in BlockFacing.VERTICALS) {
        Cell at = (cell.X, cell.Y - face.Normali.Y, cell.Z);
        if (open.Contains(at) || !codes.TryGetValue(at, out string? code))
          continue;
        if (!Laid(code))
          continue;
        var (drawn, _) = LiningCornerTests.DrawAmong(
          Standing(at),
          hearth.AddCopy(at.X, at.Y, at.Z),
          from x in Enumerable.Range(-1, 3)
          from y in Enumerable.Range(-1, 3)
          from z in Enumerable.Range(-1, 3)
          select (new Vec3i(x, y, z), Standing((at.X + x, at.Y + y, at.Z + z)))
        );
        Assert.Equal(Refractory, Textures(drawn, face));
        ledges.Add($"{at.X},{at.Y},{at.Z} {face.Code}");
      }

    Assert.Equal(
      blast
        ?
        [
          "-1,6,-1 down",
          "-1,6,1 down",
          "-1,8,0 down",
          "0,8,-1 down",
          "0,8,1 down",
          "1,6,-1 down",
          "1,6,1 down",
          "1,8,0 down",
        ]
        : [],
      ledges.Order(StringComparer.Ordinal)
    );
  }

  // Fails when the flue of the puddling furnace gains a laid ledge other than the floor its lining covers.
  [Fact]
  public void The_puddling_flue_stands_on_its_floor_and_has_no_ledge() {
    var (codes, open) = Drawing(PuddlingFurnaceLayout.Draw);

    string ledge = Assert.Single(
      from cell in open
      from face in BlockFacing.VERTICALS
      let at = (cell.X, cell.Y - face.Normali.Y, cell.Z)
      where !open.Contains(at) && codes.ContainsKey(at)
      where !codes[at].Contains("filler")
      where codes[at] != IiexCodes.PuddlingFootBore
      select codes[at]
    );

    Assert.Equal(IiexCodes.StackFootFloor, ledge);
  }

  // Fails when the finished, lined hearth part shows common brick up into the shaft.
  [Theory]
  [InlineData("coldblasthearth", 9)]
  [InlineData("cupolahearth", 1)]
  public void The_lined_hearth_shows_no_common_brick_up_into_the_shaft(
    string part,
    int cells
  ) {
    var (codes, open) = Drawing(
      cells == 9 ? ColdBlastFurnaceLayout.Draw : CupolaFurnaceLayout.Draw
    );
    List<Box> tops = [.. Boxes(part, 0, (0, 0, 0)).Where(b => b.Up != "none")];
    int walked = 0;

    foreach (Cell cell in open.Where(c => c.Y <= 3)) {
      Cell under = (cell.X, cell.Y - 1, cell.Z);
      if (open.Contains(under) || !codes.ContainsKey(under))
        continue;
      walked++;
      for (float x = 0.5f; x < 16; x++)
        for (float z = 0.5f; z < 16; z++) {
          float px = (cell.X * 16) + x;
          float pz = (cell.Z * 16) + z;
          Box? top = tops.Where(t =>
              t.To[1] < (cell.Y + 1) * 16
              && px > t.From[0]
              && px < t.To[0]
              && pz > t.From[2]
              && pz < t.To[2]
            )
            .MaxBy(t => t.To[1]);
          Assert.True(
            top?.Up is "#buff1" or "#sand",
            $"{cell} {x},{z}: {top?.Up} at {top?.To[1]}"
          );
        }
    }

    Assert.Equal(cells, walked);
  }

  // Fails when a level face of a finished, lined furnace part shows common brick into the bore at one of its turns.
  [Theory]
  [MemberData(nameof(PartsTurned))]
  public void No_level_face_of_a_lined_part_is_common_brick_in_the_bore(
    string which,
    int turn,
    int cells,
    string shown
  ) {
    var (codes, _) = Drawing(
      which switch {
        "blast" => ColdBlastFurnaceLayout.Draw,
        "cupola" => CupolaFurnaceLayout.Draw,
        _ => PuddlingFurnaceLayout.Draw,
      }
    );
    List<Box> boxes = [];
    foreach ((Cell at, string code) in codes) {
      Cell cell = Turned(at, turn * 90);
      if (Part().Match(code) is { Success: true } part)
        boxes.AddRange(Boxes(part.Groups[1].Value, turn, cell));
      else if (Laid(code) && !code.EndsWith(":air") && !code.Contains("air|"))
        boxes.Add(
          new Box(
            [cell.X * 16, cell.Y * 16, cell.Z * 16],
            [(cell.X + 1) * 16, (cell.Y + 1) * 16, (cell.Z + 1) * 16],
            "laid",
            "laid"
          )
        );
    }
    HashSet<Cell> bore = Bore(which, turn);
    HashSet<string> seen = [];

    foreach (Cell cell in bore)
      for (float x = (cell.X * 16) + 0.5f; x < (cell.X + 1) * 16; x++)
        for (float z = (cell.Z * 16) + 0.5f; z < (cell.Z + 1) * 16; z++) {
          var over = boxes
            .Where(b =>
              x > b.From[0] && x < b.To[0] && z > b.From[2] && z < b.To[2]
            )
            .ToList();
          bool Clear(float y) => !over.Any(b => y > b.From[1] && y < b.To[1]);
          (float low, float high) = (cell.Y * 16, (cell.Y + 1) * 16);
          foreach (Box b in over) {
            if (b.To[1] >= low && b.To[1] < high && Clear(b.To[1] + 0.01f))
              seen.Add($"up {b.Up}");
            if (b.From[1] > low && b.From[1] <= high && Clear(b.From[1] - 0.01f))
              seen.Add($"down {b.Down}");
          }
        }

    Assert.Equal(
      $"{cells}: {shown}",
      $"{bore.Count}: {string.Join(", ", seen.Order(StringComparer.Ordinal))}"
    );
  }

  public static TheoryData<string, int, int, string> PartsTurned() {
    TheoryData<string, int, int, string> data = [];
    for (int turn = 0; turn < 4; turn++) {
      data.Add("blast", turn, 39, "down laid, up #buff1");
      data.Add(
        "cupola",
        turn,
        5,
        "down #buff1, down #iron5, up #buff1, up #iron5, up #sand"
      );
      data.Add(
        "puddling",
        turn,
        7,
        "down #buff1, down #cast-iron1, up #buff1, up #cast-iron1"
      );
    }
    return data;
  }

  private sealed record Box(float[] From, float[] To, string Up, string Down);

  [GeneratedRegex(@"furnace-((?:coldblast|cupola|puddling)[a-z]+)")]
  private static partial Regex Part();

  // The cells the lined sides of the furnace's parts and laid courses look into.
  private static HashSet<Cell> Bore(string which, int turn) {
    IEnumerable<LiningCell> Of(LiningFurnace furnace) =>
      furnace.Levels.SelectMany(furnace.CellsOf);
    IEnumerable<LiningCell> At(LiningFurnace part, string named) {
      Cell at = Turned(
        Drawing(
          which == "cupola"
            ? CupolaFurnaceLayout.Draw
            : PuddlingFurnaceLayout.Draw
        )
          .Codes.Single(c => c.Value.Contains(named))
          .Key,
        turn * 90
      );
      return Of(part)
        .Select(c => c with { Pos = c.Pos.AddCopy(at.X, at.Y, at.Z) });
    }
    List<LiningCell> lined = which switch {
      "blast" =>
      [
        .. Of(LiningFurnace.BlastHearths[turn]),
        .. Of(LiningFurnace.Blast),
      ],
      "cupola" =>
      [
        .. Of(LiningFurnace.CupolaHearths[turn]),
        .. Of(LiningFurnace.Cupola),
        .. At(LiningFurnace.CupolaTops[turn], "cupolatop"),
      ],
      _ =>
      [
        .. Of(LiningFurnace.PuddlingHearths[turn]),
        .. At(LiningFurnace.PuddlingFireboxes[turn], "puddlingfirebox"),
      ],
    };
    HashSet<Cell> walls = [.. lined.Select(c => (c.Pos.X, c.Pos.Y, c.Pos.Z))];
    return
    [
      .. lined
        .Where(c => c.Pos.Y > 0)
        .Select(c =>
        {
          Vec3i back = BlockFacing.FromFirstLetter(c.Side[0]).Opposite.Normali;
          return (c.Pos.X + back.X, c.Pos.Y, c.Pos.Z + back.Z);
        })
        .Where(c => !walls.Contains(c)),
    ];
  }

  // The boxes of a finished, lined part in the furnace's voxels, its principal in the given cell. A box's own tilt
  // is left out.
  private static List<Box> Boxes(string part, int turn, Cell cell) {
    double angle =
      -Get($"iiex:furnace-{part}-{BandedBrick.Sides[turn]}").Shape.rotateY
      * Math.PI
      / 180;
    List<Box> boxes = [];
    (float X, float Z) At(float x, float z) {
      (double dx, double dz) = (x - 8, z - 8);
      return (
        (float)(8 + (dx * Math.Cos(angle)) - (dz * Math.Sin(angle))),
        (float)(8 + (dx * Math.Sin(angle)) + (dz * Math.Cos(angle)))
      );
    }
    void Add(JToken element, float[] origin) {
      float[] from = Sum(element["from"]!, origin);
      float[] to = Sum(element["to"]!, origin);
      if (element["faces"] is { } faces && from[1] < to[1]) {
        (float ax, float az) = At(from[0], from[2]);
        (float bx, float bz) = At(to[0], to[2]);
        (float x, float y, float z) = (cell.X * 16, cell.Y * 16, cell.Z * 16);
        boxes.Add(
          new Box(
            [Math.Min(ax, bx) + x, from[1] + y, Math.Min(az, bz) + z],
            [Math.Max(ax, bx) + x, to[1] + y, Math.Max(az, bz) + z],
            Shown(faces["up"]),
            Shown(faces["down"])
          )
        );
      }
      foreach (JToken child in element["children"] ?? new JArray())
        Add(child, from);
    }
    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          part + ".json"
        )
      )
    );
    foreach (JToken group in shape["elements"]!)
      if (Built().IsMatch((string)group["name"]!))
        Add(group, [0, 0, 0]);
    return boxes;
  }

  [GeneratedRegex("^(Stage|Lined|Square)")]
  private static partial Regex Built();

  private static float[] Sum(JToken at, float[] origin) =>
    [.. at.Values<float>().Zip(origin, (a, b) => a + b)];

  private static string Shown(JToken? face) =>
    face == null || face["enabled"]?.Value<bool>() == false
      ? "none"
      : (string)face["texture"]!;

  // The brick is lined on the south: S is the shaft's side, N what stands behind.
  private static MeshData Drawn(
    string code,
    BlockPos at,
    int level,
    string over,
    string shaft,
    string behind,
    params (Vec3i, string)[] more
  ) =>
    LiningCornerTests
      .DrawAmong(
        code,
        at,
        [
          (new Vec3i(0, level, 0), over),
          (new Vec3i(0, level, 1), shaft),
          (new Vec3i(0, level, -1), behind),
          .. more,
        ]
      )
      .Drawn;

  // Fails when a face is changed though it is covered, faces a wall, or has nothing behind it.
  [Theory]
  [InlineData("game:air", "game:air", "game:air")]
  [InlineData("game:air", Brick, Brick)]
  [InlineData(Brick, "game:air", Brick)]
  [InlineData("game:air", Brick, "game:air")]
  public void Another_face_stays_as_it_is(
    string over,
    string shaft,
    string behind
  ) {
    foreach (int level in new[] { 1, -1 })
      Assert.Equal(
        [1, LiningCornerTests.LiningTexture],
        Textures(
            Drawn(
              "iiex:bandedbrick-lined-red-n",
              LiningCornerTests.Site(),
              level,
              over,
              shaft,
              behind
            ),
            level > 0 ? BlockFacing.UP : BlockFacing.DOWN
          )
          .Order()
      );
  }

  // Fails when a lined kind of either family draws no ledge, takes the wrong side for its lining, or changes the
  // other face too.
  [Theory]
  [InlineData("iiex:bandedbrick-lined-red-n", 1)]
  [InlineData("iiex:bandedbrick-lined-red-n", -1)]
  [InlineData("iiex:bandedbrick-linedcorner-red-n", 1)]
  [InlineData("iiex:bandedbrick-linedcorner-red-w", -1)]
  [InlineData("iiex:bandedbrick-linedface-red-n", -1)]
  [InlineData("iiex:hoopedbrick-linedface-red-n", 1)]
  public void Only_the_ledge_of_a_lined_brick_is_refractory(
    string code,
    int level
  ) {
    MeshData drawn = Drawn(
      code,
      LiningCornerTests.Site(),
      level,
      "game:air",
      Pile,
      Brick
    );
    BlockFacing face = level > 0 ? BlockFacing.UP : BlockFacing.DOWN;

    Assert.Equal(Refractory, Textures(drawn, face));
    Assert.Contains(1, Textures(drawn, face.Opposite));
  }

  // Fails when a lined face brick drawn upright, before a solid block, keeps the common brick on its ledge.
  [Fact]
  public void An_upright_lined_face_has_its_ledge() {
    MeshData drawn = Drawn(
      "iiex:bandedbrick-linedface-red-n",
      LiningCornerTests.Site(),
      -1,
      "game:air",
      "game:air",
      Brick,
      (new Vec3i(0, 0, -1), Brick)
    );

    Assert.Equal(Refractory, Textures(drawn, BlockFacing.DOWN));
    Assert.All(
      LiningCornerTests.Quads(drawn),
      q => Assert.True(q.Low(2) > -1e-4f)
    );
  }

  // Fails when the corner brick of a course, lined by its neighbours alone, keeps the common brick on its ledge.
  [Fact]
  public void A_corner_closed_by_its_neighbours_has_its_ledge() {
    BlockPos hearth = LiningCornerTests.Claimed(LiningFurnace.Cupola);

    MeshData drawn = Drawn(
      "iiex:bandedbrick-corner-red-w",
      hearth.AddCopy(1, 3, -1),
      1,
      "game:air",
      "game:air",
      Brick,
      (new Vec3i(-1, 0, 0), "iiex:bandedbrick-lined-red-n"),
      (new Vec3i(0, 0, 1), "iiex:bandedbrick-lined-red-n")
    );

    Assert.Equal(Refractory, Textures(drawn, BlockFacing.UP));
  }

  // Fails when a brick diagonal to the change over a chunk's edge is not redrawn, one the game redraws is, or the
  // mark answers itself.
  [Theory]
  [InlineData(64, 32, 40, "63,31,40")]
  [InlineData(40, 31, 63, "40,32,64")]
  [InlineData(64, 40, 40, "")]
  [InlineData(40, 32, 40, "")]
  public void A_change_across_two_chunk_edges_redraws_the_bricks(
    int x,
    int y,
    int z,
    string expected
  ) {
    var capi = Substitute.For<ICoreClientAPI>();
    IBlockAccessor blocks = capi.World.BlockAccessor;
    Block lined = Get("iiex:bandedbrick-lined-red-n");
    blocks.GetBlock(Arg.Any<BlockPos>()).Returns(lined);
    var redraw = new LiningLedgeRedraw();
    List<string> marked = [];
    blocks
      .When(b => b.MarkBlockDirty(Arg.Any<BlockPos>(), Arg.Any<IPlayer>()))
      .Do(call => {
        BlockPos at = call.Arg<BlockPos>();
        marked.Add($"{at.X},{at.Y},{at.Z}");
        redraw.OnBlockChanged(capi, at);
      });

    redraw.OnBlockChanged(capi, new BlockPos(x, y, z));

    Assert.Equal(expected, string.Join(" ", marked));
  }
}
