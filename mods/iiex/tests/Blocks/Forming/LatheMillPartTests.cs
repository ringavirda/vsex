using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's jobs on the rolling mill's parts as shipped: the chock's bore, the screw's thread and the screw
/// box's thread, and the chock's mount on its bore axis.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheMillPartTests : IClassFixture<IiexWorld> {
  private readonly IiexWorld _shared;
  private readonly LatheStationTests _lathe;

  public LatheMillPartTests(IiexWorld shared) {
    _shared = shared;
    _lathe = new LatheStationTests(shared);
  }

  private const string ShapedChock = "iiex:shaped-rollingmill-chock";
  private const string Chock = "iiex:rollingmill-chock";
  private const string ScrewBlank = "iiex:rollingmill-screwblank";
  private const string Screw = "iiex:rollingmill-screw";
  private const string BoxBlank = "iiex:rollingmill-screwboxblank";
  private const string BoxThreaded = "iiex:rollingmill-screwboxblank-threaded";

  private static int UnitsOf(string code) {
    IEnumerable<ExItemDef> defs = RollingMillBenchItemDefinitions
      .Definitions("iiex")
      .Concat(RollingMillPartItemDefinitions.Definitions("iiex"));
    return (int)
      ((JObject)defs.Single(d => "iiex:" + d.Code == code).ToJson())[
        "attributes"
      ]!["materialUnits"]!;
  }

  private static int Shed(MachiningJob job, string code) =>
    job.Byproducts.Where(b => b.Code == code).Sum(b => b.Count);

  private static MachiningJob JobOf(string step, string input) =>
    TestCuts.Shipped.All.Single(j => j.Matches(step, input));

  private void Cut(LatheStationTests.Stand s, string input) {
    _lathe.Mount(s, input);
    _lathe.Turn(s);
    _lathe.WindIn(s);
    TestPlayer player = _lathe.Player();
    _lathe.Start(s, player, BlockLathe.TurretControl);
    for (int i = 0; i < 30 && LatheStationTests.Piece(s) == input; i++) {
      _lathe.Step(s, player, BlockLathe.TurretControl);
      _lathe.Second();
    }
  }

  // Fails when the scraped chock has no bore job, or it yields another item: the heavy craft walk would then name the chock unreached.
  [Fact]
  public void Chock_is_bored_at_the_lathe() {
    LatheStationTests.Stand s = _lathe.Stood(true, JobOf("bore", ShapedChock));

    Cut(s, ShapedChock);

    Assert.Equal(Chock, LatheStationTests.Piece(s));
  }

  // Fails when the screw is cut from another blank than the smithed screw blank.
  [Fact]
  public void Screw_is_cut_from_its_blank() {
    MachiningJob job = JobOf("turn", ScrewBlank);
    Assert.Equal(Screw, job.Output);
    Assert.DoesNotContain(
      TestCuts.Shipped.All,
      j => j.Output == Screw && j.Input != ScrewBlank
    );
    LatheStationTests.Stand s = _lathe.Stood(true, job);

    Cut(s, ScrewBlank);

    Assert.Equal(Screw, LatheStationTests.Piece(s));
  }

  // Fails when the screw box's thread, the chock's bore or the screw's turning gets a bench job (mutant: a vice job
  // that makes the threaded screw box).
  [Fact]
  public void Screw_box_thread_has_no_hand_route() {
    MachiningJob job = JobOf("bore", BoxBlank);

    Assert.Equal(BoxThreaded, job.Output);
    foreach (
      MachiningJob cut in new[]
      {
        job,
        JobOf("bore", ShapedChock),
        JobOf("turn", ScrewBlank),
      }
    )
      Assert.All(
        JobRegistry.Shared.Jobs.Where(j => j.Product.Code == cut.Output),
        j =>
          Assert.Equal(
            MachiningWork.SchemaId,
            JobRegistry.Shared.Machine(j.Machine)!.Work
          )
      );
  }

  // Fails when the scraped or the bored chock is mounted at another anchor than the chock's: its bore then lies off the spindle.
  [Fact]
  public void The_chock_turns_on_its_bore_axis() {
    LatheStationTests.Stand s = _lathe.Stood(true, JobOf("bore", ShapedChock));
    var shape = JObject.Parse(
      _shared
        .World.Api.Assets.Get(
          new AssetLocation("iiex:shapes/item/rollingmill-chock.json")
        )
        .ToText()
    );
    JToken bore = shape["elements"]!.Single(e => (string?)e["name"] == "Bore");
    float boreY = (float)bore["from"]![1]!;
    float boreZ = (float)bore["from"]![2]!;

    foreach (string code in new[] { ShapedChock, Chock }) {
      _lathe.Mount(s, code);
      var draw = s.Lathe.MountedDraw()!.Value;
      Assert.Equal("chock", draw.Anchor.Name);
      Assert.Equal(Vector3.Zero, draw.Anchor.Rotation);
      Assert.Equal(
        draw.Spindle.Through.Y,
        draw.Anchor.Origin.Y + boreY - 8f,
        0.05f
      );
      Assert.Equal(
        draw.Spindle.Through.Z,
        draw.Anchor.Origin.Z + boreZ - 8f,
        0.05f
      );
    }
  }

  // Fails when the bore's cuttings are dropped or the bored chock keeps its casting's units: the cut metal would vanish.
  [Fact]
  public void The_bore_sheds_its_cuttings_from_the_chocks_units() {
    MachiningJob job = JobOf("bore", ShapedChock);

    Assert.Equal(330, UnitsOf(ShapedChock));
    Assert.Equal(305, UnitsOf(Chock));
    Assert.Equal(305, UnitsOf("iiex:rollingmill-safetycap"));
    Assert.Equal(1, Shed(job, "iiex:cuttings-castiron"));
    Assert.Equal(0, Shed(job, "iiex:millscale"));
  }

  // Fails when the screw's thread leaves its blank's units, or its sub-cuttings remainder is not shed as millscale.
  [Fact]
  public void The_screw_thread_sheds_millscale_from_the_blanks_units() {
    MachiningJob job = JobOf("turn", ScrewBlank);

    Assert.Equal(100, UnitsOf(ScrewBlank));
    Assert.Equal(89, UnitsOf(Screw));
    Assert.Equal(0, Shed(job, "iiex:cuttings-iron"));
    Assert.Equal(1, Shed(job, "iiex:millscale"));
  }

  // Fails when the screw box's thread leaves its blank's units, the screw box does not follow the threaded blank, or the brass job sheds anything.
  [Fact]
  public void The_screw_box_thread_takes_4_units_off_the_blank_and_sheds_nothing() {
    MachiningJob job = JobOf("bore", BoxBlank);

    Assert.Equal(100, UnitsOf(BoxBlank));
    Assert.Equal(96, UnitsOf(BoxThreaded));
    Assert.Equal(96, UnitsOf("iiex:rollingmill-screwbox"));
    Assert.Equal(0, Shed(job, "iiex:cuttings-brass"));
    Assert.Empty(job.Byproducts);
  }
}
