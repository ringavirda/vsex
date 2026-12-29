using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaper's shipped jobs on both hands: where each piece lies and what each cut gives.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShaperHandsJobTests : IClassFixture<IiexWorld> {
  // Voxels.
  private const float Meets = 0.05f;

  private readonly IiexWorld _shared;

  public ShaperHandsJobTests(IiexWorld shared) {
    _shared = shared;
  }

  private static string Config(params string[] path) =>
    Path.Combine([RepoPaths.Assets("iiex"), "config", .. path]);

  private static List<JObject> JobFiles() =>
    [
      .. Directory
        .GetFiles(Config("jobs", "shaper"), "*.json")
        .Order(StringComparer.Ordinal)
        .Select(f => JObject.Parse(File.ReadAllText(f))),
    ];

  // The shipped machine and jobs; its gear seat even along gearEven when given.
  private static JobRegistry Shipped(
    IReadOnlyList<JObject> jobs,
    string? gearEven = null
  ) {
    JObject machine = JObject.Parse(
      File.ReadAllText(Config("jobmachines", "shaper.json"))
    );
    if (gearEven != null)
      machine["seats"]!["gearlarge"]!["evenAlong"] = gearEven;
    var registry = new JobRegistry();
    registry.DefineSchema(new MachiningWork());
    Assert.Empty(
      JobLoader.Load(
        [("iiex:config/jobmachines/shaper.json", machine.ToString())],
        [
          .. jobs.Select(j =>
            ($"iiex:config/jobs/{(string)j["id"]!}.json", j.ToString())
          ),
        ],
        out _,
        registry
      )
    );
    return registry;
  }

  private ItemStack Piece(string code) =>
    new(_shared.World.World.GetItem(new AssetLocation(code))!);

  // The progress after each second of each cut, then what the job left: the piece, the chips and the cutter.
  private List<string> Cuts(string hand, IReadOnlyList<JObject> jobs) {
    var stations = new ShaperStationTests(_shared) {
      Hand = hand,
      Registry = Shipped(jobs),
    };
    ShaperStationTests.Stand s = stations.Stood();
    InventoryBase inventory = s.Shaper.Inventory;
    ItemStack cutter = inventory[BlockEntityMachineTool.ToolSlot].Itemstack!;
    cutter.Attributes.SetInt("durability", 1000);
    double angle = 0d;
    var trace = new List<string>();
    foreach (JObject job in jobs) {
      string input = (string)job["inputs"]![0]!["code"]!;
      inventory[BlockEntityMachineTool.ToolSlot].Itemstack = cutter.Clone();
      Assert.True(
        stations.Start(
          s,
          stations.Player(Piece(input)),
          BlockShaper.WindowControl
        )
      );

      string? Held() =>
        inventory[BlockEntityMachineTool.WorkSlot]
          .Itemstack?.Collectible.Code.ToString();
      Assert.Equal(input, Held());
      for (int i = 0; i < 20000 && Held() == input; i++) {
        stations.Spin(s, 5f, angle += 5d);
        stations.Second();
        trace.Add($"{s.Shaper.Progress:0.0000}");
      }

      Assert.Equal((string)job["outputs"]![0]!["code"]!, Held());
      ItemStack? chips = inventory[BlockEntityMachineTool.ChipsSlot].Itemstack;
      Assert.Equal(job["byproducts"] != null, chips != null);
      ItemStack? worn = inventory[BlockEntityMachineTool.ToolSlot].Itemstack;
      trace.Add($"{input} chips {chips?.Collectible.Code} x{chips?.StackSize}");
      trace.Add($"wear {worn?.Collectible.GetRemainingDurability(worn)}");
      inventory[BlockEntityMachineTool.ChipsSlot].Itemstack = null;
      Assert.True(
        stations.Start(s, stations.Player(), BlockShaper.WindowControl)
      );
      Assert.Null(Held());
    }
    return trace;
  }

  // Fails when the machine file does not name the mirrored hand's blocks, which then takes no job, or its layout puts
  // the drive cell elsewhere.
  [Fact]
  public void Every_job_gives_the_same_progress_chips_and_wear_on_both_hands() {
    List<JObject> jobs = JobFiles();
    Assert.Equal(15, jobs.Count);

    Assert.Equal(Cuts("shaper", jobs), Cuts("shapermirror", jobs));
  }

  private string ShapeFile(string code) {
    AssetLocation shape = Piece(code).Item.Shape.Base;
    Assert.Equal("iiex", shape.Domain);
    return Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      shape.Path + ".json"
    );
  }

  // The box of the piece as the machine draws it, voxels.
  private static float[] Lies(
    ShaperStationTests.Stand s,
    (float[] Min, float[] Max) box
  ) {
    var draw = s.Shaper.MountedDraw()!.Value;
    float[] matrix = MachineAnchors.Compose(
      draw.Anchor,
      new Vec3f(),
      draw.Spindle,
      0f,
      null,
      draw.Turn
    );
    var corners = new List<float[]>();
    foreach (float x in new[] { box.Min[0], box.Max[0] })
      foreach (float y in new[] { box.Min[1], box.Max[1] })
        foreach (float z in new[] { box.Min[2], box.Max[2] })
          corners.Add(Mat4f.MulWithVec4(matrix, x / 16f, y / 16f, z / 16f, 1f));
    return
    [
      .. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i]) * 16f),
      .. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i]) * 16f),
    ];
  }

  // Fails when a seat of the mirrored hand is left where the drawn hand's is.
  [Fact]
  public void Every_piece_lies_on_the_mirrored_shaper_as_the_drawn_one_reflected() {
    List<JObject> jobs = JobFiles();
    JobRegistry registry = Shipped(jobs);
    ShaperStationTests.Stand Stood(string hand) =>
      new ShaperStationTests(_shared) {
        Hand = hand,
        Registry = registry,
      }.Stood();
    ShaperStationTests.Stand drawn = Stood("shaper");
    ShaperStationTests.Stand mirrored = Stood("shapermirror");

    var findings = new List<string>();
    foreach (
      string piece in jobs.SelectMany(j => j["inputs"]!.Concat(j["outputs"]!))
        .Select(p => (string)p["code"]!)
        .Distinct()
    ) {
      foreach (ShaperStationTests.Stand s in new[] { drawn, mirrored })
        s.Shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Piece(
          piece
        );
      var box = DrawnFootprint.SolidBox(ShapeFile(piece));
      float[] from = Lies(drawn, box);
      float[] got = Lies(mirrored, box);
      float[] want =
      [
        16f - from[3],
        from[1],
        from[2],
        16f - from[0],
        from[4],
        from[5],
      ];
      if (want.Zip(got).Any(p => Math.Abs(p.First - p.Second) > Meets))
        findings.Add(
          $"{piece}: {string.Join(' ', got)}, not {string.Join(' ', want)}"
        );
    }

    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }

  private static float[] Turned(ShaperStationTests.Stand s) {
    var draw = s.Shaper.MountedDraw()!.Value;
    return MachineAnchors.Compose(
      draw.Anchor,
      new Vec3f(),
      draw.Spindle,
      0f,
      null,
      draw.Turn
    );
  }

  // Fails when "evenAlong" is removed from "lapfaces", or when FindMount answers the mount's turn as it stands: the
  // piece then lies end for end.
  [Theory]
  [InlineData("iiex:castshaft", null, 0)]
  [InlineData("iiex:pinion", null, 0)]
  [InlineData("iiex:pinion", "y", 1)]
  [InlineData("iiex:pinion", "z", 2)]
  public void A_piece_is_turned_as_the_drawn_ones_mirror_image(
    string piece,
    string? gearEven,
    int evenColumn
  ) {
    JobRegistry registry = Shipped(JobFiles(), gearEven);
    var hands = new[] { "shaper", "shapermirror" }
      .Select(hand => {
        ShaperStationTests.Stand s = new ShaperStationTests(_shared) {
          Hand = hand,
          Registry = registry,
        }.Stood();
        s.Shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Piece(
          piece
        );
        return Turned(s);
      })
      .ToArray();

    for (int column = 0; column < 3; column++)
      for (int row = 0; row < 3; row++) {
        float sign = (row == 0) != (column == evenColumn) ? -1f : 1f;
        Assert.Equal(
          sign * hands[0][column * 4 + row],
          hands[1][column * 4 + row],
          4
        );
      }
  }
}
