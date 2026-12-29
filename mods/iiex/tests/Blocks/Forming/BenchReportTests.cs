using System;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every refusal a fastener bench can answer a feed with is reported, in every locale.</summary>
public class BenchReportTests {
  private static readonly string[] Machines =
  [
    BenchDieItemDefinitions.NailMachine,
    BenchDieItemDefinitions.RivetMachine,
    BenchDieItemDefinitions.BoltCutterMachine,
  ];

  private static readonly string[] Locales = ["en", "ru", "uk"];

  private static JObject Lang(string locale) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
      )
    );

  private static string KeyOf(
    BenchVerdict verdict,
    string machine,
    bool holdsOther
  ) {
    IServerPlayer player = Substitute.For<IServerPlayer>();
    BlockFastenerBench.Report(player, verdict, machine, holdsOther);
    return (string)player.ReceivedCalls().Single().GetArguments()[0]!;
  }

  // Fails when a verdict other than Ok has no Report case, so the player is told another verdict's reason.
  [Fact]
  public void Every_refusing_verdict_reports_a_line_of_its_own_in_every_locale() {
    foreach (string machine in Machines)
      foreach (bool other in new[] { false, true }) {
        string[] keys = Enum.GetValues<BenchVerdict>()
          .Where(v => v != BenchVerdict.Ok)
          .Select(v => KeyOf(v, machine, other))
          .ToArray();
        Assert.Equal(keys.Length, keys.Distinct().Count());
        foreach (string locale in Locales)
          Assert.All(
            keys,
            key =>
              Assert.False(
                string.IsNullOrEmpty(
                  (string?)Lang(locale)["game:ingameerror-" + key]
                ),
                $"{locale}: {key}"
              )
          );
      }
  }

  // Fails when the bin-full report ignores whether the bin holds another kind.
  [Fact]
  public void A_full_bin_and_a_bin_of_another_kind_report_different_lines() {
    string machine = BenchDieItemDefinitions.RivetMachine;

    Assert.NotEqual(
      KeyOf(BenchVerdict.BinFull, machine, false),
      KeyOf(BenchVerdict.BinFull, machine, true)
    );
  }

  // Fails when the bin-full report drops the bin's contents or the job's product from the line's arguments.
  [Fact]
  public void The_bin_report_carries_what_the_bin_holds_and_what_the_job_makes() {
    IServerPlayer player = Substitute.For<IServerPlayer>();

    BlockFastenerBench.Report(
      player,
      BenchVerdict.BinFull,
      BenchDieItemDefinitions.RivetMachine,
      true,
      "bolt",
      "rivet"
    );

    object[] args = (object[])
      player.ReceivedCalls().Single().GetArguments()[2]!;
    Assert.Equal(["bolt", "rivet"], args);
  }
}
