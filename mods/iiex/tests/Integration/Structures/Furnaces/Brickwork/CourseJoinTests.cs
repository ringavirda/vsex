using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>How the courses of a chimney join: the kinds a ring's bricks take from its irons.</summary>
[Collection(ItemViewsCollection.Name)]
public class CourseJoinTests : IClassFixture<CourseJoinTests.Loaded> {
  public sealed class Loaded : IDisposable {
    public static TestWorld Current { get; private set; } = null!;

    public Loaded() => Current = Wire(ItemViewsCollection.LoadIiex());

    public void Dispose() {
      Current.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private static TestWorld Wire(TestWorld world) {
    foreach (
      Block block in world.World.Blocks.Where(b =>
        b?.Code?.Path is { } path
        && (path.StartsWith("bandedbrick") || path.StartsWith("hoopedbrick"))
      )
    )
      block.OnLoadedNative(world.Api);
    return world;
  }

  private const string Red = "game:brickcourse-four-running-red";
  private const string Rock = "game:rock-granite";
  private const string Flue = "iiex:flue-straight-red-ud";

  private static readonly Dictionary<char, string> Irons = new() {
    ['B'] = "iiex:band",
    ['b'] = "iiex:band-thin",
    ['H'] = "iiex:hoop",
    ['h'] = "iiex:hoop-thin",
  };

  /// <summary>The eight cells of a ring: offset from the bore, corner, side.</summary>
  private static readonly (int X, int Z, bool Corner, string Side)[] Places =
  [
    (-1, -1, true, "w"),
    (0, -1, false, "n"),
    (1, -1, true, "n"),
    (-1, 0, false, "w"),
    (1, 0, false, "e"),
    (-1, 1, true, "s"),
    (0, 1, false, "s"),
    (1, 1, true, "e"),
  ];

  private static int _row;
  private TestWorld _world = Loaded.Current;

  private void Set(string code, BlockPos at) =>
    _world.Accessor.SetBlock(
      _world.World.GetBlock(new AssetLocation(code)).BlockId,
      at
    );

  // The block with the filler cells of its footprint.
  private void SetWhole(string code, BlockPos at) {
    Block block = _world.World.GetBlock(new AssetLocation(code));
    _world.Accessor.SetBlock(block.BlockId, at, new ItemStack(block));
  }

  private static BlockPos Origin() =>
    new(
      5000 + System.Threading.Interlocked.Increment(ref _row) * 20,
      100,
      5000
    );

  /// <summary>The open cell of the lowest course: over a smoke stack's intake, or over nothing.</summary>
  private BlockPos Foot(bool stack) {
    BlockPos at = Origin();
    if (stack) {
      Set("iiex:smokestack-intake-red-n", at.AddCopy(0, -3, -1));
      Set(Red, at.AddCopy(0, -4, 0));
    }
    return at;
  }

  private static IEnumerable<BlockPos> Ring(BlockPos bore) =>
    Places.Select(p => bore.AddCopy(p.X, 0, p.Z));

  private void Lay(BlockPos foot, int courses) {
    for (int y = 0; y < courses; y++)
      foreach (BlockPos at in Ring(foot.UpCopy(y)))
        Set(Red, at);
  }

  private bool Iron(char iron, BlockPos at) {
    DummySlot slot = new(
      new ItemStack(_world.World.GetItem(new AssetLocation(Irons[iron])), 1) {
        StackSize = 2,
      }
    );
    BlockSelection sel = new() { Position = at };
    return iron is 'H' or 'h'
      ? ItemHoop.TryHoop(
        _world.World,
        slot,
        sel,
        iron == 'h',
        false,
        true,
        out _
      )
      : ItemBand.TryBand(_world.World, slot, sel, false, true, out _);
  }

  private string Refused(char iron, BlockPos at) {
    DummySlot slot = new(
      new ItemStack(_world.World.GetItem(new AssetLocation(Irons[iron])), 1)
    );
    BlockSelection sel = new() { Position = at };
    bool done = iron is 'H' or 'h'
      ? ItemHoop.TryHoop(
        _world.World,
        slot,
        sel,
        iron == 'h',
        false,
        true,
        out string code
      )
      : ItemBand.TryBand(_world.World, slot, sel, false, true, out code);
    Assert.Equal(done, code == "");
    return code;
  }

  // One letter a course from the foot up, as in Irons; a dot stays bare.
  private BlockPos Build(bool stack, string irons, bool fromTop = false) {
    BlockPos foot = Foot(stack);
    Lay(foot, irons.Length);
    IEnumerable<int> order = Enumerable.Range(0, irons.Length);
    foreach (int y in fromTop ? order.Reverse() : order)
      if (irons[y] != '.')
        Assert.True(Iron(irons[y], foot.AddCopy(0, y, -1)), $"course {y}");
    return foot;
  }

  /// <summary>Family and kind of a course's faces; fails unless its eight bricks are that kind, each on its side.</summary>
  private string Kind(BlockPos bore) {
    string north = _world.GetBlock(bore.NorthCopy()).Code.ToString();
    if (north == Red) {
      Assert.All(
        Ring(bore),
        at => Assert.Equal(Red, _world.GetBlock(at).Code.ToString())
      );
      return "bare";
    }
    string[] parts = north.Split('-');
    string corner = parts[1] switch {
      "face" => "corner",
      _ => parts[1] + "corner",
    };
    foreach ((int x, int z, bool isCorner, string side) in Places)
      Assert.Equal(
        $"{parts[0]}-{(isCorner ? corner : parts[1])}-red-{side}",
        _world.GetBlock(bore.AddCopy(x, 0, z)).Code.ToString()
      );
    return $"{parts[0]["iiex:".Length..^"edbrick".Length]} {parts[1]}";
  }

  private string Kinds(BlockPos foot, int courses) =>
    string.Join(
      ", ",
      Enumerable.Range(0, courses).Select(y => Kind(foot.UpCopy(y)))
    );

  [Theory]
  [InlineData("bbb", "band step, band thin, band head")]
  [InlineData("hhh", "hoop thin, hoop thin, hoop thin")]
  [InlineData("Bbbb", "band face, band step, band thin, band head")]
  [InlineData("Bhhh", "band face, hoop step, hoop thin, hoop thin")]
  [InlineData("Hbbb", "hoop face, band thin, band thin, band head")]
  [InlineData("Hhhh", "hoop face, hoop taper1, hoop taper2, hoop thin")]
  [InlineData("Hh", "hoop face, hoop taper1")]
  [InlineData("Bb", "band face, band step")]
  [InlineData("Hb", "hoop face, band head")]
  [InlineData("BBB", "band face, band face, band face")]
  [InlineData("HHH", "hoop face, hoop face, hoop face")]
  // Fails when a course joins the one below in another way than the page's table says (mutant: the taper's second
  // course is not drawn).
  public void A_course_joins_the_one_below_by_the_table(
    string irons,
    string kinds
  ) {
    foreach (bool stack in new[] { true, false })
      Assert.Equal(kinds, Kinds(Build(stack, irons), irons.Length));
  }

  [Theory]
  [InlineData('b', 'h')]
  [InlineData('h', 'b')]
  // Fails when a smoke stack takes thin hoops over small bands or the reverse.
  public void A_stack_takes_no_narrow_iron_over_the_other(char below, char iron) {
    BlockPos foot = Foot(true);
    Lay(foot, 2);
    Assert.True(Iron(below, foot.NorthCopy()));

    Assert.False(Iron(iron, foot.AddCopy(0, 1, -1)));
  }

  private const string TakesHoop = "iiex-stack-round";
  private const string TakesBand = "iiex-stack-square";
  private const string OnBand = "iiex-stack-wideonband";
  private const string OnHoop = "iiex-stack-wideonhoop";
  private const string UnderWide = "iiex-stack-wideabove";
  private const string WideHooped = "iiex-stack-widehooped";
  private const string WideBanded = "iiex-stack-widebanded";

  /// <summary>Every pair of irons, the lower first, and why the second of them is refused, laid foot first and top first.</summary>
  public static readonly TheoryData<string, string, string> Pairs = new()
  {
    { "bb", "", "" },
    { "hh", "", "" },
    { "BB", "", "" },
    { "HH", "", "" },
    { "Bb", "", "" },
    { "Bh", "", "" },
    { "Hb", "", "" },
    { "Hh", "", "" },
    { "bh", TakesBand, TakesHoop },
    { "hb", TakesHoop, TakesBand },
    { "bB", OnBand, UnderWide },
    { "bH", OnBand, UnderWide },
    { "hB", OnHoop, UnderWide },
    { "hH", OnHoop, UnderWide },
    { "BH", WideBanded, WideHooped },
    { "HB", WideHooped, WideBanded },
  };

  // The refusal of the second iron of a pair, `apart` courses from the first with bare ones between.
  private string Second(bool stack, string pair, bool topFirst, int apart) {
    BlockPos foot = Foot(stack);
    Lay(foot, apart + 1);
    BlockPos low = foot.NorthCopy();
    BlockPos high = low.UpCopy(apart);
    (char iron, BlockPos at) = topFirst ? (pair[0], low) : (pair[1], high);
    Assert.True(
      topFirst ? Iron(pair[1], high) : Iron(pair[0], low),
      $"first iron of {pair}"
    );
    int marked = (
      iron is 'H' or 'h'
        ? ItemHoop.Preview(_world.World, at, iron == 'h')
        : ItemBand.Preview(_world.World, at, iron == 'b')
    )
      .Refuse
      .Count;
    string before = _world.GetBlock(at).Code.ToString();
    string code = Refused(iron, at);
    Assert.Equal(code == "" ? 0 : 8, marked);
    Assert.Equal(code != "", before == _world.GetBlock(at).Code.ToString());
    return code;
  }

  [Theory]
  [MemberData(nameof(Pairs))]
  // Fails when a ring with no owner takes a pair a smoke stack refuses or refuses one it takes (mutant: a wide iron
  // is not asked for on a free ring).
  public void An_iron_is_refused_by_the_nearest_below_and_above(
    string pair,
    string footFirst,
    string topFirst
  ) {
    foreach (bool stack in new[] { true, false })
      foreach (int apart in new[] { 1, 3 }) {
        Assert.Equal(footFirst, Second(stack, pair, false, apart));
        Assert.Equal(topFirst, Second(stack, pair, true, apart));
      }
  }

  [Theory]
  [InlineData("BBBbbbbb")]
  [InlineData("BBBhhhhh")]
  [InlineData("HHHhhhhh")]
  [InlineData("HHHbbbbb")]
  [InlineData("bbbbbbbb")]
  [InlineData("HHHHHHHH")]
  // Fails when the order of the irons shows in the ring (mutant: the ironed course alone is redrawn).
  public void Irons_from_the_top_down_draw_as_from_the_foot_up(string irons) {
    foreach (bool stack in new[] { true, false })
      Assert.Equal(
        Kinds(Build(stack, irons), irons.Length),
        Kinds(Build(stack, irons, fromTop: true), irons.Length)
      );
  }

  [Theory]
  [InlineData("BBbbb", 2, "band face, band face, bare, band step, band head")]
  [InlineData("BBhhh", 2, "band face, band face, bare, hoop step, hoop thin")]
  [InlineData(
    "Hhhhh",
    2,
    "hoop face, hoop taper1, bare, hoop taper2, hoop thin"
  )]
  [InlineData("Hhhhh", 0, "bare, hoop thin, hoop thin, hoop thin, hoop thin")]
  // Fails when the courses over an iron taken out keep the kinds they had (mutant: the crowbar redraws nothing).
  public void An_iron_out_of_the_middle_is_passed_over(
    string irons,
    int bare,
    string kinds
  ) {
    foreach (bool stack in new[] { true, false }) {
      BlockPos foot = Build(stack, irons);
      string whole = Kinds(foot, irons.Length);

      Assert.True(Unhoop(foot.AddCopy(0, bare, -1), out _));
      Assert.Equal(kinds, Kinds(foot, irons.Length));

      Assert.True(Iron(irons[bare], foot.AddCopy(0, bare, -1)));
      Assert.Equal(whole, Kinds(foot, irons.Length));
    }
  }

  private bool Unhoop(BlockPos at, out string given) {
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Hold(CrowbarTool.In(_world));
    bool done = BrickUnhoop.TryUnhoop(_world.World, player.Player, at);
    given = string.Join(
      ", ",
      player
        .Hotbar.Where(s =>
          Irons.ContainsValue(s.Itemstack?.Collectible.Code.ToString() ?? "")
        )
        .Select(s => $"{s.StackSize} {s.Itemstack.Collectible.Code}")
    );
    return done;
  }

  [Theory]
  [InlineData("Bbb", 1, "band step", "1 iiex:band-thin")]
  [InlineData("Bbb", 2, "band head", "1 iiex:band-thin")]
  [InlineData("Bhh", 1, "hoop step", "1 iiex:hoop-thin")]
  [InlineData("Hhh", 1, "hoop taper1", "1 iiex:hoop-thin")]
  [InlineData("Hhh", 2, "hoop taper2", "1 iiex:hoop-thin")]
  // Fails when the crowbar gives another iron for a kind than the one that made it.
  public void The_crowbar_gives_back_the_iron_that_made_the_course(
    string irons,
    int course,
    string kind,
    string given
  ) {
    BlockPos foot = Build(true, irons);
    Assert.Equal(kind, Kind(foot.UpCopy(course)));

    Assert.True(Unhoop(foot.AddCopy(1, course, 1), out string back));

    Assert.Equal(given, back);
    Assert.Equal("bare", Kind(foot.UpCopy(course)));
  }

  [Theory]
  [InlineData("BBbbb")]
  [InlineData("BBhhh")]
  [InlineData("HHhhh")]
  // Fails when a block set against a course changes its kinds or sides.
  public void A_solid_block_beside_a_course_changes_nothing(string irons) {
    foreach (bool stack in new[] { true, false }) {
      BlockPos foot = Build(stack, irons);
      string before = Kinds(foot, irons.Length);
      for (int y = 0; y < irons.Length; y++)
        foreach (BlockFacing side in BlockFacing.HORIZONTALS) {
          BlockPos against = foot.UpCopy(y).AddCopy(side, 2);
          Set(Rock, against);
          _world.NotifyNeighbours(against);
        }

      // A free ring's wide band shows on open faces only.
      if (stack || irons[0] != 'B')
        Assert.Equal(before, Kinds(foot, irons.Length));
      else
        Assert.Equal(
          before.Split(", ")[2..],
          Enumerable
            .Range(2, irons.Length - 2)
            .Select(y => Kind(foot.UpCopy(y)))
        );
    }
  }

  [Theory]
  [InlineData(true, "band thin")]
  [InlineData(false, "band head")]
  // Fails when a bare course laid on the head leaves it on a smoke stack, or redraws a ring with no owner before
  // its next iron (mutant: a neighbour's change redraws a free ring).
  public void A_course_laid_on_the_head_redraws_an_owned_ring_alone(
    bool stack,
    string laid
  ) {
    BlockPos foot = Build(stack, "Bbb");
    foreach (BlockPos at in Ring(foot.UpCopy(3))) {
      Set(Red, at);
      _world.NotifyNeighbours(at);
    }

    Assert.Equal(laid, Kind(foot.UpCopy(2)));

    Assert.True(Iron('b', foot.AddCopy(0, 3, -1)));
    Assert.Equal(
      "band thin, band head",
      string.Join(", ", Kind(foot.UpCopy(2)), Kind(foot.UpCopy(3)))
    );
  }

  [Fact]
  // Fails when a flue ending in the highest course's cell does not leave it plain (mutant: the bore is not read).
  public void An_upright_flue_in_its_cell_leaves_the_highest_course_plain() {
    BlockPos foot = Foot(false);
    Lay(foot, 3);
    Set(Flue, foot.UpCopy(2));
    for (int y = 0; y < 3; y++)
      Assert.True(Iron(y == 0 ? 'B' : 'b', foot.AddCopy(0, y, -1)));

    Assert.Equal("band face, band step, band thin", Kinds(foot, 3));
  }

  [Theory]
  [InlineData("bandedbrick-step", "bandedbrick{0}step")]
  [InlineData("hoopedbrick-step", "hoopedbrick{0}step")]
  [InlineData("bandedbrick-head", "bandedbrick{0}head")]
  [InlineData("hoopedbrick-taper1", "hoopedbrick{0}taper1")]
  [InlineData("hoopedbrick-taper2", "hoopedbrick{0}taper2")]
  // Fails when a kind's boxes stand off its shape file (mutant: a layer's set-back is one voxel more).
  public void A_kind_has_the_boxes_of_its_shape(string kind, string shape) {
    foreach (bool corner in new[] { false, true }) {
      Block block = _world.World.GetBlock(
        new AssetLocation($"iiex:{kind}{(corner ? "corner" : "")}-red-n")
      );
      float[][] drawn = Layers(
        string.Format(
          CultureInfo.InvariantCulture,
          shape,
          corner ? "corner" : ""
        ),
        corner
      );
      foreach (
        Cuboidf[] boxes in new[] { block.CollisionBoxes, block.SelectionBoxes }
      ) {
        Assert.Equal(drawn.Length, boxes.Length);
        foreach ((float[] layer, Cuboidf box) in drawn.Zip(boxes))
          Assert.All(
            layer.Zip([box.X1, box.Y1, box.Z1, box.X2, box.Y2, box.Z2]),
            v => Assert.Equal(v.First, v.Second * 16f, 0.01f)
          );
      }
    }
  }

  // The brick layers of a shape in voxels, as a box each: a leaning face stands where it meets the layer's foot.
  private static float[][] Layers(string shape, bool corner) {
    JObject file = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          shape + ".json"
        )
      )
    );
    JObject? lean = file.Descendants()
      .OfType<JObject>()
      .FirstOrDefault(e => e["rotationX"] != null);
    List<float[]> layers = [];
    foreach (
      JToken brick in file["elements"]!.Where(e =>
        Regex.IsMatch((string)e["name"]!, @"^(Brick|Core)\d$")
      )
    ) {
      float[] from = [.. brick["from"]!.Select(v => (float)v)];
      float[] to = [.. brick["to"]!.Select(v => (float)v)];
      if (lean == null) {
        layers.Add([.. from, .. to]);
        continue;
      }
      float back =
        (float)lean["from"]![2]!
        + from[1] * MathF.Tan((float)lean["rotationX"]! * GameMath.DEG2RAD);
      layers.Add([0f, from[1], back, corner ? 16f - back : 16f, to[1], 16f]);
    }
    return [.. layers];
  }

  // The puddling hearth's lowest course, and the cupola's two laid ones.
  private BlockPos Puddling() {
    BlockPos hearth = Origin();
    SetWhole("iiex:furnace-puddlinghearth-n", hearth);
    return hearth.AddCopy(3, 3, -1);
  }

  private BlockPos Cupola() {
    BlockPos hearth = Origin();
    Set("iiex:furnace-cupolahearth-n", hearth);
    return hearth.UpCopy(3);
  }

  private string Ironed(BlockPos foot, string irons) {
    Lay(foot, irons.Length);
    for (int y = 0; y < irons.Length; y++)
      Assert.True(Iron(irons[y], foot.AddCopy(0, y, -1)), $"course {y}");
    return Kinds(foot, irons.Length);
  }

  private void AssertFurnacesStayStraight() {
    Assert.Equal(
      "band thin, band thin, band thin, band thin",
      Ironed(Puddling(), "bbbb")
    );
    Assert.Equal(
      "hoop thin, hoop thin, hoop thin, hoop thin",
      Ironed(Puddling(), "hhhh")
    );
    Assert.Equal("band face, band face", Ironed(Cupola(), "BB"));
    Assert.Equal("hoop face, hoop face", Ironed(Cupola(), "HH"));
  }

  [Fact]
  // Fails when a puddling chimney or a cupola takes the joins of a smoke stack (mutant: any owner's ring joins).
  public void A_puddling_chimney_and_a_cupola_take_no_joins() =>
    AssertFurnacesStayStraight();

  [Theory]
  [InlineData("bbbbbbbbbbbbbb", 'b', "band thin", "band step")]
  [InlineData("hhhhhhhhhhhhhh", 'h', "hoop thin", "hoop thin")]
  // Fails when an iron on a free course over a puddling chimney redraws the chimney (mutant: the walk from a free
  // course passes an owner's).
  public void A_free_course_over_a_puddling_chimney_leaves_it(
    string irons,
    char over,
    string chimney,
    string free
  ) {
    BlockPos foot = Puddling();
    Ironed(foot, irons);
    BlockPos top = foot.UpCopy(irons.Length);
    Lay(top, 1);
    Assert.True(Iron(over, top.NorthCopy()));

    Assert.Equal(
      string.Join(", ", Enumerable.Repeat(chimney, irons.Length).Append(free)),
      Kinds(foot, irons.Length + 1)
    );
  }

  [Fact]
  // Fails when an iron on a free course under a puddling chimney redraws the chimney (mutant: the walk up from a free
  // course passes an owner's), or a corner against the hearth shows its strap on the side the hearth covers.
  public void A_free_course_under_a_puddling_chimney_leaves_it() {
    BlockPos foot = Puddling();
    BlockPos under = foot.DownCopy();
    Ironed(foot, "bbb");
    Lay(under, 1);
    Assert.True(Iron('B', under.NorthCopy()));

    Assert.Equal("band thin, band thin, band thin", Kinds(foot, 3));
    Assert.Equal(
      [
        "face-red-n",
        "face-red-n",
        "corner-red-n",
        "face-red-w",
        "face-red-e",
        "face-red-s",
        "face-red-s",
        "corner-red-e",
      ],
      Ring(under)
        .Select(at => _world.GetBlock(at).Code.Path["bandedbrick-".Length..])
    );

    Assert.True(Unhoop(under.NorthCopy(), out string given));
    Assert.Equal("1 iiex:band", given);
    Assert.Equal("bare", Kind(under));
  }

  [Fact]
  // Fails when a puddling chimney reads the steps of a course laid before its hearth as no iron (mutant: only the
  // straight kinds count).
  public void Steps_from_before_the_hearth_are_small_bands_to_it() {
    BlockPos hearth = Origin();
    BlockPos foot = hearth.AddCopy(3, 3, -1);
    Assert.Equal("band step", Ironed(foot, "b"));
    SetWhole("iiex:furnace-puddlinghearth-n", hearth);
    Lay(foot.UpCopy(), 1);

    Assert.Equal(
      PuddlingCourse.BandedCode,
      Refused('h', foot.AddCopy(0, 1, -1))
    );
  }

  [Theory]
  [InlineData("step", -20)]
  [InlineData("head", -20)]
  [InlineData("thincorner", -40)]
  [InlineData("stepcorner", -40)]
  [InlineData("headcorner", -40)]
  // Fails when a narrow corner lies in the slot at the pitch of a face.
  public void A_narrow_corner_is_pitched_further_in_the_slot(
    string kind,
    float pitch
  ) =>
    Assert.Equal(
      pitch,
      _world
        .World.GetBlock(new AssetLocation($"iiex:bandedbrick-{kind}-red-n"))
        .Attributes["itemViews"]["guiRotation"]
        .AsArray()[0]
        .AsFloat()
    );

  [Theory]
  [InlineData('h', "hoop thin")]
  [InlineData('b', "band step")]
  [InlineData('B', "band face")]
  // Fails when a free course over a cupola's laid ones joins them or is refused by them (mutant: the walk from a free
  // course passes an owner's).
  public void A_free_course_over_a_cupola_stands_on_no_iron(
    char over,
    string free
  ) {
    BlockPos foot = Cupola();
    Ironed(foot, "HH");
    Lay(foot.UpCopy(2), 1);
    Assert.True(Iron(over, foot.AddCopy(0, 2, -1)));

    Assert.Equal($"hoop face, hoop face, {free}", Kinds(foot, 3));
  }

  // The highest three cells of the cold blast furnace's layout, 3 x 3 round the throat.
  private static readonly int[] Throat = [10, 11, 12];

  [Fact]
  // Fails when a course in a blast furnace's layout, or a free one over it, joins as a chimney's (mutant: the walk
  // from a free course passes the layout's cells).
  public void A_blast_furnace_joins_no_free_course() {
    BlockPos hearth = Origin();
    Set("iiex:furnace-coldblasthearth-n", hearth);
    BlockPos foot = hearth.UpCopy(Throat[0]);
    Lay(foot, Throat.Length);
    Assert.True(Iron('H', foot.NorthCopy()));
    Assert.True(Iron('h', foot.AddCopy(0, 1, -1)));
    Assert.Equal("hoop face, hoop thin, bare", Kinds(foot, 3));

    Assert.True(Iron('h', foot.AddCopy(0, 2, -1)));
    Lay(foot.UpCopy(3), 1);
    Assert.True(Iron('H', foot.AddCopy(0, 3, -1)));
    Assert.Equal("hoop face, hoop thin, hoop thin, hoop face", Kinds(foot, 4));
  }

  [Fact]
  // Fails when the shipped release withholds a joining kind (mutant: "bandedbrick-step*" in LaterCodes) or takes a pair
  // the whole mod refuses.
  public void In_the_shipped_release_the_courses_join() {
    using var shipped = new TestWorld();
    shipped.LoadAsShipped([RepoPaths.Mod("iiex")]);
    _world = Wire(shipped);

    AssertFurnacesStayStraight();
    Assert.Equal(
      "band face, band step, band thin, band head",
      Kinds(Build(false, "Bbbb"), 4)
    );
    Assert.Equal(
      "band face, hoop step, hoop thin, hoop thin",
      Kinds(Build(false, "Bhhh"), 4)
    );
    Assert.Equal(
      "hoop face, hoop taper1, hoop taper2, hoop thin",
      Kinds(Build(false, "Hhhh"), 4)
    );
    foreach (object[] row in Pairs)
      foreach (bool topFirst in new[] { false, true })
        Assert.Equal(
          (string)row[topFirst ? 2 : 1],
          Second(false, (string)row[0], topFirst, 1)
        );
  }
}
