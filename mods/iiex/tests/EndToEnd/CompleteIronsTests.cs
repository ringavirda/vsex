using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>The irons a setup's <c>complete</c> puts on the standing furnaces.</summary>
[Collection(SetupsCollection.Name)]
public class CompleteIronsTests : IDisposable {
  public void Dispose() => ItemViewsCollection.Reseed();

  private static string Place(string id, string code, int x, int y, int z) =>
    $$$"""{"place": {"id": "{{{id}}}", "code": "iiex:{{{code}}}", "at": [{{{x}}}, {{{y}}}, {{{z}}}]}},""";

  private static string Fill(
    string code,
    int x0,
    int y,
    int z0,
    int x1,
    int z1
  ) =>
    $$$"""{"fill": {"code": "{{{code}}}", "from": [{{{x0}}}, {{{y}}}, {{{z0}}}], "to": [{{{x1}}}, {{{y}}}, {{{z1}}}]}},""";

  internal static SetupScene Build(string steps) =>
    SetupScene.Build(
      SetupFile.Parse(
        $$$"""{"setup": "t", "description": "d", "mods": ["iiex"], "steps": [{{{steps}}}], "seconds": 10, "record": {}}""",
        "t.json"
      ),
      [Path.Combine(RepoPaths.Root, "mods", "iiex")]
    );

  internal static T Entity<T>(SetupScene scene, string id)
    where T : class =>
    (T)(object)scene.World.GetBlockEntity(scene.PositionOf(id))!;

  private static IEnumerable<BlockPos> Courses(BlockPos foot, int count) =>
    Enumerable.Range(0, count).Select(up => foot.UpCopy(up));

  internal static SetupScene Cupola() =>
    Build(
      Place("hearth", "furnace-cupolahearth-n", 8, 1, 4)
        + Place("top", "furnace-cupolatop-n", 9, 6, 4)
        + """{"complete": {"of": "hearth"}}, {"complete": {"of": "top"}}"""
    );

  private static List<(ICourseIron Part, BlockPos Cell)> CupolaCourses(
    SetupScene scene
  ) {
    var hearth = Entity<BlockEntityCupolaFurnace>(scene, "hearth");
    var top = Entity<BlockEntityTunnelDoor>(scene, "top");
    return
    [
      .. Courses(hearth.Pos, CupolaHearthLayout.IronCourses)
        .Select(c => ((ICourseIron)hearth, c)),
      .. Enumerable
        .Range(0, 8)
        .Select(top.Pos.UpCopy)
        .TakeWhile(top.Carries)
        .Select(c => ((ICourseIron)top, c)),
    ];
  }

  // Fails when complete leaves a cupola's courses bare, bands a furnace that wears no band, or keeps no brick
  // for a chimney course it laid.
  [Fact]
  public void A_completed_cupola_is_whole_and_hooped() {
    using SetupScene scene = Cupola();

    Assert.True(
      Entity<BlockEntityCupolaFurnace>(scene, "hearth").StructureComplete
    );
    // Three hearth courses and two of the top's body take hoops, its two chimney courses thin ones.
    Assert.Equal(
      [
        .. Enumerable.Repeat(CourseIron.Hoop, 5),
        CourseIron.ThinHoop,
        CourseIron.ThinHoop,
      ],
      CupolaCourses(scene).Select(c => c.Part.IronAt(c.Cell))
    );
    var top = Entity<BlockEntityTunnelDoor>(scene, "top");
    Assert.All(
      new[] { 2, 3 },
      course => Assert.Equal("game:burnedbrick-fire", top.PaidBrick(course))
    );
  }

  internal static SetupScene Blast() =>
    Build(
      Place("hearth", "furnace-coldblasthearth-n", 20, 1, 20)
        + Place("top", "furnace-coldblasttop-n", 19, 11, 20)
        + """{"complete": {"of": "hearth"}}"""
    );

  // The two laid courses between the hearth and the top; complete raises them in hooped brick.
  private static void BandLaidCourses(SetupScene scene) {
    BlockPos hearth = scene.PositionOf("hearth");
    for (
      int y = CupolaHearthLayout.IronCourses;
      hearth.Y + y < scene.PositionOf("top").Y;
      y++
    )
      foreach (
        BlockPos cell in CupolaCourse.Ring(hearth.UpCopy(y)).Cells(hearth.Y + y)
      )
        scene.World.Place(
          cell,
          scene.World.World.GetBlock(
            new AssetLocation("iiex:bandedbrick-plain-tier1")
          )!
        );
  }

  // Fails when a furnace that wears a band is offered hoops, which leaves its bare courses bare.
  [Fact]
  public void A_cupola_wearing_a_band_is_banded_and_not_hooped_over() {
    using SetupScene scene = Cupola();
    BandLaidCourses(scene);
    var courses = CupolaCourses(scene);
    foreach (var (part, cell) in courses)
      part.Set(cell, CourseIron.None);
    courses[0].Part.Set(courses[0].Cell, CourseIron.Band);

    Entity<IStructureFittings>(scene, "hearth").FitRemaining();

    Assert.Equal(
      [
        .. Enumerable.Repeat(CourseIron.Band, 5),
        CourseIron.SmallBand,
        CourseIron.SmallBand,
      ],
      courses.Select(c => c.Part.IronAt(c.Cell))
    );
  }

  // Fails when complete leaves a course of the hearth or of the top without its band.
  [Fact]
  public void A_completed_blast_furnace_is_whole_and_banded() {
    using SetupScene scene = Blast();

    var hearth = Entity<BlockEntityBlastFurnaceCold>(scene, "hearth");
    var top = Entity<BlockEntityTunnelDoor>(scene, "top");
    Assert.True(hearth.StructureComplete);
    Assert.All(
      Courses(hearth.Pos, ColdBlastHearthLayout.BandGroups),
      c => Assert.Equal(CourseIron.Band, ((ICourseIron)hearth).IronAt(c))
    );
    var irons = Courses(top.Pos, BlockColdBlastTop.CoursesOf(top))
      .Select(((ICourseIron)top).IronAt)
      .ToList();
    Assert.Equal(
      Enumerable
        .Range(0, ColdBlastTopLayout.Courses)
        .Select(c =>
          c < ColdBlastTopLayout.WideCourses
            ? CourseIron.Band
            : CourseIron.SmallBand
        ),
      irons
    );
  }

  // Fails when complete leaves a course of the hearth's bore bare
  // (mutant: BlockEntityBlastFurnaceCold.FitRemaining skips the last lining level).
  [Fact]
  public void A_completed_blast_furnace_hearth_is_lined() {
    using SetupScene scene = Blast();

    var hearth = Entity<BlockEntityBlastFurnaceCold>(scene, "hearth");
    Assert.Equal([true, true], new[] { 1, 2 }.Select(hearth.IsLined));
  }

  // Fails when the lining goes into a hearth still on its first stage
  // (mutant: BlockEntityBlastFurnaceCold.FitRemaining lines without asking IsConstructed).
  [Fact]
  public void An_unfinished_blast_furnace_hearth_is_left_bare() {
    using SetupScene scene = Build(
      Place("hearth", "furnace-coldblasthearth-n", 20, 1, 20)
    );
    var hearth = Entity<BlockEntityBlastFurnaceCold>(scene, "hearth");

    hearth.FitRemaining();

    Assert.Equal(0, hearth.LinedCourses);
  }

  private const int ChimneyFoot = 4;
  private const int ChimneyTop = 10;

  // The hearth at (5, 1, 5) with its bore at x 8, z 4 and seven plain brick courses from y 4.
  internal static string PuddlingSteps(
    string beforeComplete,
    bool chained = true
  ) {
    string steps =
      Place("hearth", "furnace-puddlinghearth-n", 5, 1, 5)
      + Place("fire", "furnace-puddlingfirebox-n", 3, 1, 5)
      + Place("roof", "furnace-puddlingroof-n", 4, 3, 4);
    const string brick = "game:claybricks-good-fire";
    for (int y = ChimneyFoot; y <= ChimneyTop; y++)
      steps +=
        Fill(brick, 7, y, 3, 9, 3)
        + Fill(brick, 7, y, 4, 7, 4)
        + Fill(brick, 9, y, 4, 9, 4)
        + Fill(brick, 7, y, 5, 9, 5)
        + Fill("iiex:flue-straight-tier1-ud", 8, y, 4, 8, 4);
    return steps
      + Place("top", "furnace-puddlingtop-n", 8, ChimneyTop + 1, 4)
      + Place("pull", "furnace-puddlingpull-n", 8, 2, 6)
      + """{"complete": {"of": "top"}}, {"complete": {"of": "pull"}},"""
      + (
        chained
          ? """{"interact": {"at": {"of": "pull"}, "with": {"stack": "iiex:chain-iron", "count": 5}, "offHand": {"stack": "game:hammer-iron"}, "returns": true}},"""
          : ""
      )
      + beforeComplete
      + """{"complete": {"of": "hearth"}}""";
  }

  private static List<string> RingCodes(SetupScene scene) {
    var codes = new List<string>();
    BlockPos hearth = scene.PositionOf("hearth");
    for (int y = ChimneyFoot; y <= ChimneyTop; y++)
      for (int x = 2; x <= 4; x++)
        for (int z = -2; z <= 0; z++)
          if ((x, z) != (3, -1))
            codes.Add(
              scene.World.GetBlock(hearth.AddCopy(x, y - 1, z)).Code.ToString()
            );
    return codes;
  }

  // Fails when complete leaves the chimney ring unironed.
  [Fact]
  public void A_completed_puddling_furnace_is_whole_with_a_thin_hooped_ring() {
    using SetupScene scene = Build(PuddlingSteps(""));

    Assert.True(
      Entity<BlockEntityPuddlingFurnace>(scene, "hearth").StructureComplete
    );
    Assert.All(
      RingCodes(scene),
      c => Assert.StartsWith("iiex:hoopedbrick-thin", c)
    );
  }

  // Fails when complete hangs no chain, or hangs other lengths than a player's click.
  [Fact]
  public void A_completed_puddling_furnace_has_its_chain_hung() {
    using SetupScene scene = Build(PuddlingSteps("", chained: false));
    using SetupScene clicked = Build(PuddlingSteps(""));

    var hung = Entity<BlockEntityPuddlingTop>(scene, "top");
    var paid = Entity<BlockEntityPuddlingTop>(clicked, "top");
    Assert.True(hung.Chain > 0);
    Assert.Equal((paid.Chain, paid.ChainDrop), (hung.Chain, hung.ChainDrop));
    Assert.True(
      Entity<BlockEntityPuddlingFurnace>(scene, "hearth").StructureComplete
    );
  }

  // Fails when a ring in small bands takes no iron on its bare courses, or is hooped over.
  [Fact]
  public void A_puddling_ring_in_small_bands_is_not_hooped_over() {
    using SetupScene scene = Build(
      PuddlingSteps(
        """{"use": {"at": [7, 4, 3], "with": {"stack": "iiex:band-thin"}, "offHand": {"stack": "game:hammer-iron"}, "seconds": 0}},"""
      )
    );

    Assert.All(RingCodes(scene), c => Assert.StartsWith("iiex:bandedbrick", c));
  }
}
