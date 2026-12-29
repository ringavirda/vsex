using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The brass a player pays comes back: its cuttings remelt, its patterns take a small remelt and its
/// jobs lose no metal.</summary>
[Collection(IiexWorldCollection.Name)]
public class BrassMassGuards(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const int BitUnits = 5;
  private const int CuttingUnits = 25;

  private CollectibleObject Loaded(string code) {
    var at = new AssetLocation(code);
    CollectibleObject? found =
      (CollectibleObject?)shared.World.World.GetItem(at)
      ?? shared.World.World.GetBlock(at);
    Assert.NotNull(found);
    return found;
  }

  private int Units(string code) =>
    code.StartsWith("game:metalbit-", StringComparison.Ordinal)
      ? BitUnits
      : Loaded(code).Attributes["materialUnits"].AsInt();

  // Fails when brass cuttings lose a bit's size or the metallurgy storage flag, either of which a crucible's
  // slot refuses them for.
  [Fact]
  public void A_brass_cutting_goes_into_a_fired_crucible() {
    var inventory = new InventorySmelting("smelting-brass", shared.World.Api);
    inventory[1].Itemstack = new ItemStack(
      shared.World.World.GetBlock(new AssetLocation("game:crucible-blue-fired"))
    );
    inventory.LateInitialize("smelting-brass", shared.World.Api);
    var held = new DummySlot(new ItemStack(Loaded("iiex:cuttings-brass")));

    Assert.True(inventory[3].CanHold(held));
  }

  // Fails when a pattern that takes brass asks more than 960 C.
  [Fact]
  public void Brass_patterns_pour_from_960() {
    var temps = Premise.NotEmpty(
      CastingJobSpecs
        .Molds()
        .Select(m => m.Mold)
        .Where(m => m["metals"]!.Any(x => (string?)x == "game:ingot-brass"))
        .Select(m => (float)m["minPourTemp"]!)
        .ToList(),
      "brass patterns"
    );

    Assert.All(temps, t => Assert.Equal(960f, t));
  }

  private sealed record Job(
    string Name,
    string Input,
    string Output,
    List<(string Code, int Count)> Byproducts,
    int Tolerance
  );

  private static IEnumerable<Job> Jobs() {
    string config = Path.Combine(RepoPaths.Assets("iiex"), "config");
    foreach (
      string path in Premise.NotEmpty(
        Directory.GetFiles(
          Path.Combine(config, "jobs", "workbench-vice"),
          "*.json"
        ),
        "iiex vice jobs"
      )
    ) {
      var job = JObject.Parse(File.ReadAllText(path));
      yield return new Job(
        "vice " + Path.GetFileNameWithoutExtension(path),
        (string)job["inputs"]![0]!["code"]!,
        (string)job["outputs"]![0]!["code"]!,
        [
          .. (job["byproducts"] ?? new JArray()).Select(b =>
            ((string)b["code"]!, (int?)b["quantity"] ?? 1)
          ),
        ],
        BitUnits
      );
    }
    foreach (
      MachiningJobFiles.Row job in Premise.NotEmpty(
        MachiningJobFiles.All,
        "iiex machining jobs"
      )
    )
      yield return new Job(
        $"{job.Machine} {job.Input}",
        job.Input,
        job.Output,
        [.. job.Byproducts],
        CuttingUnits
      );
  }

  // Fails when a brass job sheds more or less than it cuts, past one bit at the vice or one cutting at a
  // machine.
  [Fact]
  public void Brass_jobs_give_back_what_they_cut() {
    var brass = Jobs()
      .Where(j => j.Input.Contains(':') && !j.Input.Contains('*'))
      .Where(j => Loaded(j.Input).MaterialDensity == 8500)
      .ToList();

    Assert.Equal(
      [
        "lathe iiex:bushblank-brass",
        "lathe iiex:rollingmill-screwboxblank",
        "shaper iiex:rollingmill-screwboxblank-threaded",
        "vice bush",
        "vice rolling-mill-screw-box",
      ],
      brass.Select(j => j.Name).Order(StringComparer.Ordinal).ToArray()
    );
    var off = OffBalance(
      brass.Select(j =>
        (
          j.Name,
          Units(j.Input),
          Units(j.Output) + j.Byproducts.Sum(b => Units(b.Code) * b.Count),
          j.Tolerance
        )
      )
    );

    Assert.Empty(off);
  }

  /// <summary>The jobs whose metal out differs from their metal in by more than their tolerance.</summary>
  /// <param name="jobs">Each job's name, its units in and out, and the units it may be off by.</param>
  /// <returns>One line per job, in the order given; empty when every job balances.</returns>
  public static IReadOnlyList<string> OffBalance(
    IEnumerable<(string Name, int In, int Out, int Tolerance)> jobs
  ) =>
    [
      .. jobs.Where(j => Math.Abs(j.In - j.Out) > j.Tolerance)
        .Select(j => $"{j.Name}: {j.In} u in, {j.Out} u out"),
    ];

  // Fails when a job may be off by more than its tolerance, or only one that loses metal is named.
  [Fact]
  [PlantedDefect(typeof(BrassMassGuards), nameof(OffBalance))]
  public void A_job_off_by_more_than_its_tolerance_is_named() =>
    Assert.Equal(
      ["loses: 100 u in, 94 u out", "gains: 100 u in, 106 u out"],
      OffBalance([
        ("even", 100, 95, 5),
        ("loses", 100, 94, 5),
        ("gains", 100, 106, 5),
      ])
    );
}
