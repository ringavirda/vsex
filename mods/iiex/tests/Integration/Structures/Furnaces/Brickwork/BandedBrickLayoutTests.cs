using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The banded brick in the cold blast furnace's layout: which glyphs take which banded blocks, and the furnace forming in them.</summary>
public class BandedBrickLayoutTests {
  private static ExBlockDef ColdDef() =>
    BlockColdBlastHearth.Definitions("iiex").Single();

  private static bool Accepts(string wanted, string code) =>
    WildcardUtil.Match(new AssetLocation(wanted), new AssetLocation(code));

  [Theory]
  [InlineData("iiex:bandedbrick-face-tier1-n")]
  [InlineData("iiex:bandedbrick-corner-tier2-w")]
  [InlineData("iiex:bandedbrick-cornerleft-tier3-n")]
  [InlineData("iiex:bandedbrick-cornerright-tier3-e")]
  [InlineData("iiex:bandedbrick-end-tier3-s")]
  [InlineData("iiex:bandedbrick-plain-tier2")]
  // Fails when the lining glyph stops taking a refractory banded brick.
  public void Lining_takes_a_refractory_banded_brick(string code) =>
    Assert.True(Accepts(LiningCell(), code));

  [Theory]
  [InlineData("iiex:bandedbrick-face-black-n")]
  [InlineData("iiex:bandedbrick-corner-fire-w")]
  [InlineData("iiex:bandedbrick-end-clinkerrough-s")]
  [InlineData("iiex:bandedbrick-plain-red")]
  // Fails when the lining glyph takes a banded brick of a common brick.
  public void Lining_refuses_a_common_banded_brick(string code) =>
    Assert.False(Accepts(LiningCell(), code));

  [Theory]
  [InlineData("iiex:bandedbrick-face-black-n")]
  [InlineData("iiex:bandedbrick-corner-tier1-w")]
  [InlineData("iiex:bandedbrick-end-clinkerrough-s")]
  [InlineData("iiex:bandedbrick-plain-red")]
  // Fails when the stack glyph stops taking a banded brick of any brick of the group.
  public void Stack_takes_a_banded_brick_of_any_brick(string code) =>
    Assert.True(Accepts(StackCell(), code));

  [Theory]
  [InlineData("game:refractorybricks-good-tier1")]
  [InlineData("game:claybricks-good-fire")]
  [InlineData("game:claybricks-clinkerrough")]
  [InlineData("game:brickcourse-four-header-red")]
  [InlineData("iiex:hoopedbrick-face-tier1-n")]
  [InlineData("iiex:hoopedbrick-plain-tier2-n")]
  // Fails when the stack glyph takes a plain or hooped brick again.
  public void Stack_refuses_a_brick_that_is_not_banded(string code) =>
    Assert.False(Accepts(StackCell(), code));

  private static StructureRig Raised(
    string? unbandedStackBrick,
    int bandedCourses = (1 << ColdBlastHearthLayout.BandGroups) - 1,
    string fillBrick = "iiex:bandedbrick-end-black-s"
  ) {
    var world = new TestWorld();
    var core = new BlockEntityBlastFurnaceCold {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      ),
    };
    world.Place(core.Pos, core.Block, core);
    world.Attach(core);
    for (int course = 0; course < ColdBlastHearthLayout.BandGroups; course++)
      core.SetBanded(course, (bandedCourses >> course & 1) == 1);
    core.Line(1);
    core.Line(2);
    StructureRig rig = StructureRig.Around(world, core, ColdDef(), angle: 0);

    int id = 200;
    bool left = false;
    foreach ((BlockPos pos, string wanted) in rig.Cells) {
      string? code = wanted switch {
        IiexCodes.Lining => "iiex:bandedbrick-corner-tier2-w",
        IiexCodes.Stack when unbandedStackBrick != null && !left =>
          unbandedStackBrick,
        IiexCodes.Stack => "iiex:bandedbrick-end-black-s",
        IiexCodes.StackFill => fillBrick,
        _ => null,
      };
      if (code == null)
        continue;
      left |= wanted == IiexCodes.Stack;
      rig.Occupy(pos, TestBlocks.Configure(new Block(), code, id++));
    }
    rig.Raise();
    return rig;
  }

  [Fact]
  // Fails when the stack glyph leaves out the banded block: the furnace laid in banded brick then reports its stack cells missing.
  public void The_cold_furnace_forms_in_banded_brick() =>
    Assert.Equal(0, Raised(null).Missing);

  [Theory]
  [InlineData("game:refractorybricks-good-tier1")]
  [InlineData("iiex:hoopedbrick-plain-tier1-n")]
  // Fails when one unbanded brick in the stack still lets the furnace form.
  public void The_cold_furnace_does_not_form_with_an_unbanded_stack_cell(
    string code
  ) => Assert.Equal(1, Raised(code).Missing);

  [Theory]
  [InlineData("game:refractorybricks-good-tier1")]
  [InlineData("game:claybricks-good-fire")]
  [InlineData("iiex:hoopedbrick-plain-tier1-n")]
  // Fails when the fill cells inside the outer surface stop taking a plain or hooped brick.
  public void The_cold_furnace_forms_with_plain_brick_inside_the_outer_surface(
    string code
  ) => Assert.Equal(0, Raised(null, fillBrick: code).Missing);

  [Theory]
  [InlineData(0b000)]
  [InlineData(0b011)]
  [InlineData(0b101)]
  [InlineData(0b110)]
  // Fails when the furnace forms with any one of the hearth part's three courses unbanded.
  public void The_cold_furnace_does_not_form_with_an_unbanded_hearth_course(
    int bandedCourses
  ) {
    Assert.Equal(1, Raised(null, bandedCourses).Missing);
  }

  [Fact]
  // Fails when a stack cell with a face on the outside surface takes the fill code, or a cell inside the outer ring takes the banded-only one.
  public void The_stack_is_banded_on_the_outer_surface_and_fill_inside() {
    Dictionary<Vec3i, string> layout = LayoutOf(ColdDef());
    Vec3i[] sides = [new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1)];
    int outer = 0;
    int inner = 0;
    foreach ((Vec3i cell, string code) in layout) {
      if (code != IiexCodes.Stack && code != IiexCodes.StackFill)
        continue;
      bool outside = sides.Any(d => {
        var next = new Vec3i(cell.X + d.X, cell.Y, cell.Z + d.Z);
        return !layout.ContainsKey(next);
      });
      Assert.True(
        code == (outside ? IiexCodes.Stack : IiexCodes.StackFill),
        $"{cell} is {(outside ? "outside" : "inside")} but takes {code}"
      );
      if (outside)
        outer++;
      else
        inner++;
    }
    Assert.True(outer > 0 && inner > 0);
  }

  private static Dictionary<(int X, int Y, int Z), string> CellsByGlyph() =>
    LayoutOf(ColdDef())
      .ToDictionary(e => (e.Key.X, e.Key.Y, e.Key.Z), e => e.Value);

  private static string LiningCell() => CellsByGlyph()[(-2, 3, 0)];

  private static string StackCell() => CellsByGlyph()[(-3, 0, -3)];

  [Theory]
  [InlineData("en.json")]
  [InlineData("ru.json")]
  [InlineData("uk.json")]
  // Fails when a kind that stays as placed, or a thin hooped kind, shares the name or the description of the kind beside it in the grid and the handbook.
  public void The_kinds_that_differ_in_the_hand_carry_their_own_names(
    string locale
  ) {
    var lang = JObject.Parse(
      File.ReadAllText(Path.Combine(RepoPaths.Assets("iiex"), "lang", locale))
    );
    string[][] groups =
    [
      ["bandedbrick-face", "bandedbrick-cornerleft", "bandedbrick-cornerright"],
      ["hoopedbrick-face", "hoopedbrick-thin"],
    ];
    foreach (string[] group in groups)
      foreach (string prefix in new[] { "block-", "blockdesc-" })
        Assert.Equal(
          group.Length,
          group
            .Select(k =>
              (string?)
                lang[
                  prefix == "block-" && k.StartsWith("hoopedbrick")
                    ? $"{prefix}{k}-fire-*"
                    : $"{prefix}{k}-*"
                ]
            )
            .Distinct()
            .Count()
        );
  }

  private static (float From, float To)[] Straps(string shape, string name) {
    JObject json = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          shape + ".json"
        )
      )
    );
    return
    [
      .. Premise
        .NotEmpty(
          json.SelectTokens($"$..[?(@.name =~ /{name}/)]"),
          shape + " " + name
        )
        .Select(e =>
          (e["from"]![1]!.Value<float>(), e["to"]![1]!.Value<float>())
        ),
    ];
  }

  // Fails when a Band group of the hearth is drawn off the banded brick's strap: the hearth's band then sits a
  // voxel off the band of the bricks of its course.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void StrapHeight_MatchesBandedBrick(int course) {
    (float From, float To)[] brick = Straps(
      "bandedbrick",
      "^Band(North|South)[WE]$"
    );
    float low = brick.Min(s => s.From);
    float high = brick.Max(s => s.To);

    (float From, float To)[] hearth = Straps(
      "coldblasthearth",
      $"^B{course}[NS]-?[0-9]+[WE]$"
    );

    Assert.All(
      hearth,
      s => {
        Assert.InRange(s.From - 16 * course, low - 0.0001f, high);
        Assert.InRange(s.To - 16 * course, low, high + 0.0001f);
      }
    );
    Assert.Equal(low, hearth.Min(s => s.From) - 16 * course, 3);
    Assert.Equal(high, hearth.Max(s => s.To) - 16 * course, 3);
  }
}
