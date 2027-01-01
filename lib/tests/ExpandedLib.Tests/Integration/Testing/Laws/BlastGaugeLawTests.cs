using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Covers <see cref="BlastGaugeLaw"/> on a stand-in main shut on both ends.</summary>
public class BlastGaugeLawTests {
  private const float Ceiling = 1.05f;
  private static readonly BlockPos At = new(0, 0, 0);
  private static readonly BlockPos Producer = new(0, 1, 0);

  private static (TestWorld, PipeNetwork) Main() {
    var w = new TestWorld();
    w.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    w.PlaceFillerNode(At, "pipe", "w");
    w.Place(
      At.WestCopy(),
      TestBlocks.Configure(new Block(), "game:rock-granite", 10)
    );
    w.AddNode(At, "pipe");
    return (w, Assert.IsType<PipeNetwork>(w.NetworkAt(At)));
  }

  // The industry library calls BlastMain.Blow nowhere, so a case named after its type owes no other caller.
  private static BlockLaws.Law Run(
    TestWorld w,
    PipeNetwork main,
    Action<float> blow
  ) =>
    BlastGaugeLaw.Run(
      w,
      new BlastGaugeLaw.Blower("test:blower", typeof(PipeNetwork), main, blow)
    );

  // Fails with the settled gauge not handed to the pool in BlastMain.Blow.
  [Fact]
  public void A_blower_through_the_shared_main_keeps_its_gauge() {
    var (w, main) = Main();

    BlockLaws.Law law = Run(
      w,
      main,
      dt => BlastMain.Blow(main, Producer, At, 30f * dt, dt, 20f, Ceiling)
    );

    Assert.Empty(law.Findings);
    Assert.Equal((1, 6), (law.Blocks, law.Cases));
  }

  // Fails with the gauge not compared.
  [Fact]
  [PlantedDefect(typeof(BlastGaugeLaw), nameof(BlastGaugeLaw.Run))]
  public void A_blower_that_fills_the_pool_itself_is_found_at_every_moment() {
    var (w, main) = Main();

    BlockLaws.Law law = Run(
      w,
      main,
      dt => main.TryProduceGas(30f * dt, 20f, "Air", w.Accessor, Ceiling)
    );

    Assert.Equal(6, law.Findings.Count);
    Assert.All(law.Findings, f => Assert.Contains("the gauge reads", f));
  }

  // Fails with the pressure premise dropped.
  [Fact]
  [PlantedDefect(typeof(BlastGaugeLaw), nameof(BlastGaugeLaw.Run))]
  public void A_blower_that_raises_no_pressure_is_found() {
    var (w, main) = Main();

    BlockLaws.Law law = Run(w, main, _ => { });

    Assert.All(law.Findings, f => Assert.Contains("holds no pressure", f));
    Assert.Equal(6, law.Findings.Count);
  }

  // Fails with the offer premise dropped.
  [Fact]
  [PlantedDefect(typeof(BlastGaugeLaw), nameof(BlastGaugeLaw.Run))]
  public void A_blower_that_stops_once_the_main_is_full_is_found() {
    var (w, main) = Main();
    bool full = false;

    BlockLaws.Law law = Run(
      w,
      main,
      dt => {
        if (!full)
          BlastMain.Blow(main, Producer, At, 90f * dt, dt, 20f, Ceiling);
        full = true;
      }
    );

    Assert.Contains(law.Findings, f => f.Contains("is offered no air"));
  }

  // Fails with the callers of the judged assembly not read.
  [Fact]
  [PlantedDefect(typeof(BlastGaugeLaw), nameof(BlastGaugeLaw.Run))]
  public void A_caller_that_is_not_judged_is_found() {
    var (w, main) = Main();

    BlockLaws.Law law = BlastGaugeLaw.Run(
      w,
      new BlastGaugeLaw.Blower(
        "test:blower",
        typeof(BlastGaugeLawTests),
        main,
        dt => BlastMain.Blow(main, Producer, At, 30f * dt, dt, 20f, Ceiling)
      )
    );

    Assert.Contains(
      law.Findings,
      f => f.StartsWith(typeof(BlastMainTests).FullName + " calls")
    );
    Assert.DoesNotContain(
      law.Findings,
      f => f.StartsWith(typeof(BlastGaugeLawTests).FullName!)
    );
  }

  // Fails with a type that never blows named, a closure not read as its outermost type, or a type named per method.
  [Fact]
  [PlantedDefect(typeof(BlastGaugeLaw), nameof(BlastGaugeLaw.Callers))]
  public void A_caller_is_named_once_by_its_outermost_type() {
    IReadOnlyList<Type> callers = BlastGaugeLaw.Callers(
      typeof(BlastGaugeLawTests).Assembly
    );

    Assert.Single(callers, typeof(BlastGaugeLawTests));
    Assert.Contains(typeof(BlastMainTests), callers);
    Assert.All(callers, type => Assert.Null(type.DeclaringType));
    Assert.DoesNotContain(typeof(SaveFormatTests), callers);
    Assert.Empty(BlastGaugeLaw.Callers(typeof(PipeNetwork).Assembly));
  }
}
