using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the shipped crop table: every row names a reachable stage and a real output.</summary>
public class ShippedCropTableTests {
  private const string Domain = "iiex";

  #region The table is real

  [Fact]
  public void The_shipped_table_declares_the_crops_the_shear_can_reach_today() {
    // Three pile rows, the small square and heading rod rows, the shaft key cut, the nail plate and the two whole bars cut to halves; the cast forms have no row.
    Assert.Equal(9, ShearStationTests.Cuts().Length);
  }

  [Fact]
  public void Every_crop_names_a_stage_its_family_actually_reaches() {
    var routes = new ProcessRouteRegistry();
    foreach (ProcessRoute route in ShippedRoutes())
      routes.Contribute(route);

    var offenders = new List<string>();
    foreach (StrokeJob job in ShearStationTests.Cuts()) {
      if (job.Stage is not { } stage)
        continue; // a whole-item job is addressed by code, not by gauge

      string form = job.Input.Split(':').Last().Replace("stock-", "");
      // A cut piece is never rolled: it is read at its form's base gauge, with no family.
      if (
        job.Family == null
        && StockFormRegistry.Shared.TryGet(form, out StockForm? cut)
      ) {
        if (!ProcessRoute.SameThickness(cut!.BaseThickness, stage))
          offenders.Add(
            $"{job.Input}: '{form}' is {cut.BaseThickness} thick, not {stage}"
          );
        continue;
      }

      // The bar rolls down the bloom's route.
      ProcessRoute? route = routes.Route(
        form == "merchantbar" ? "bloom" : form
      );
      if (route == null) {
        offenders.Add($"{job.Input}: no stage route ships for '{form}'");
        continue;
      }

      // The gauge must be a stage the job's family walks, the half-step of a gap included.
      if (route.StageAt(stage, job.Family) == null)
        offenders.Add(
          $"{job.Input}: '{form}' has no stage at {stage} that family '{job.Family}' walks"
        );
    }

    Assert.True(
      offenders.Count == 0,
      "crop row(s) name a stage the mill cannot reach:\n  "
        + string.Join("\n  ", offenders)
    );
  }

  [Fact]
  public void Every_crop_output_names_something_that_exists() {
    var ours = RolledItemDefinitions
      .Definitions(Domain)
      .Select(d => $"{d.Domain}:{d.Code}")
      .Append($"{Domain}:{FastenerItemDefinitions.ShaftKeyCode}")
      .Concat(
        StockItemDefinitions
          .Definitions(Domain)
          .Select(d => $"{d.Domain}:{d.Code}")
      )
      .ToHashSet();

    var offenders = new List<string>();
    foreach (StrokeJob job in ShearStationTests.Cuts()) {
      // Vanilla output codes are not in this harness's registry.
      if (job.Output.StartsWith("game:", System.StringComparison.Ordinal))
        continue;
      if (!ours.Contains(job.Output))
        offenders.Add($"{job.Output} (from {job.Input} at {job.Stage})");
    }

    Assert.True(
      offenders.Count == 0,
      "crop row(s) output a code no rolled item declares - the stroke would produce nothing:\n  "
        + string.Join("\n  ", offenders)
    );
  }

  // Fails when a hot shipped crop's peak torque passes the bare coupling's cap, which a bare wheel could never cut. The
  // four-bar pile parted at 1.25 is past it: ShearStationTests cuts that one on the flywheels.
  [Fact]
  public void Every_hot_crop_peaks_under_the_bare_couplings_cap() {
    var offenders = new List<string>();
    foreach (
      StrokeJob job in ShearStationTests
        .Cuts()
        .Where(j => j.Output != "iiex:stock-pile2")
    ) {
      string form = job.Input.Split(':').Last().Replace("stock-", "");
      Assert.True(
        StockFormRegistry.Shared.TryGet(form, out StockForm? stock),
        form
      );
      float depth = job.Stage ?? stock!.BaseThickness;
      float width = stock!.WidthAt(depth, job.Family);
      float energy = ShearFeed.CutEnergy(
        IiexValues.ShearHotStrength,
        width,
        depth,
        1f
      );
      float peak = StrokeCut.Torque(
        energy,
        StrokeCut.Arc(
          depth,
          BlockEntityShear.BladeTravelVx,
          BlockEntityShear.CrankRatio
        )
      );
      if (peak >= IndustryValues.MpOverrunCapNm)
        offenders.Add(
          $"{job.Input} at {job.Stage}: {energy} J, peak {peak} N m"
        );
    }

    Assert.True(
      offenders.Count == 0,
      "crop row(s) peak past the coupling's cap:\n  "
        + string.Join("\n  ", offenders)
    );
  }

  // Fails when a piece can stand at a gauge no heater takes and no crop parts (mutant: the four-bar pile's 1.25 row
  // removed from shear.json).
  [Fact]
  public void Every_stage_fits_the_hollow_fire_or_is_cut_at_the_shear() {
    JobRegistry jobs = ShearStationTests.Shipped();
    var stranded = new List<string>();
    int walked = 0;
    foreach (ProcessRoute route in ShippedRoutes()) {
      Assert.True(
        StockFormRegistry.Shared.TryGet(route.Family, out StockForm? form)
      );
      foreach (
        string family in route.Stages.SelectMany(s => s.AcceptedBy).Distinct()
      ) {
        WorkPiece piece = WorkPiece.Fresh(form!) with { Family = family };
        foreach (ProcessStage rung in route.RungsFor(family))
          for (int feed = 0; feed < WorkPiece.FeedsPerGap; feed++) {
            piece = piece.Feed(rung.Thickness);
            walked++;
            if (
              HollowFireLayout.Admit(piece) != HollowFireLayout.Refusal.None
              && StrokeJobs.For(
                jobs,
                BlockEntityShear.MachineKey,
                null,
                $"{Domain}:stock-{route.Family}",
                piece.Thickness,
                family
              ) == null
            )
              stranded.Add(
                $"{route.Family} on {family} at {piece.Thickness}: {piece.Length} long"
              );
          }
      }
    }

    Assert.True(walked > 0);
    Assert.True(
      stranded.Count == 0,
      "stage(s) neither heated nor cut:\n  " + string.Join("\n  ", stranded)
    );
  }

  #endregion

  private static IEnumerable<ProcessRoute> ShippedRoutes() {
    string dir = Path.Combine(
      RepoPaths.Assets(Domain),
      "config",
      "processroutes"
    );
    foreach (string file in Directory.EnumerateFiles(dir, "*.json")) {
      Assert.True(
        ProcessRoute.TryParse(
          new JsonObject(JToken.Parse(File.ReadAllText(file))),
          out ProcessRoute? route,
          out string? error
        ),
        $"shipped route {Path.GetFileName(file)} does not parse: {error}"
      );
      yield return route!;
    }
  }
}
