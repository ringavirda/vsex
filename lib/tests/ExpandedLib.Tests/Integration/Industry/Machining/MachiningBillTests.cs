using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests.Machining;

/// <summary>A machining job read as a bill edge.</summary>
[Collection("WorldState")]
public class MachiningBillTests : IDisposable {
  private const float Energy = 5000f;
  private const float Power = 100f;

  private readonly TestWorld _world = new();
  private readonly ToolJobBridge _bridge = new();
  private readonly TestCuts _cuts = new();

  private static readonly MachineKind Lathe = new(
    "t:lathe",
    4f,
    0f,
    [],
    [new MachineKindStep("turn", CutMotion.Rotary, Power, "bit", null, null)]
  );

  public MachiningBillTests() {
    CuttingMaterialRegistry.Shared.Clear();
    foreach (
      (string code, int id) in new[]
      {
        ("test:lathe", 6201),
        ("test:lathe2", 6202),
      }
    )
      _world.Register(TestBlocks.Configure(new Block(), code, id));
    Add(
      MachiningTestData.Job("turn", "game:ingot-iron", "t:holed") with {
        Fixture = "game:chuck",
        Energy = Energy,
        Byproducts = [new MachiningByproduct("t:chips", 2)],
      }
    );
    BillSources.ResetForWorld();
    BillSources.Register("exlib:machining", new Lazy(this));
  }

  public void Dispose() {
    BillSources.ResetForWorld();
    CuttingMaterialRegistry.Shared.Clear();
  }

  private void Add(MachiningJob cut) {
    ToolJobBridge.Stock(_world, [cut]);
    _cuts.Contribute(cut);
  }

  private JobBillSource Source() =>
    new(_bridge.Of(Lathe, _cuts, CuttingMaterialRegistry.Shared, _world.World));

  private sealed class Lazy(MachiningBillTests tests) : IBillSource {
    public IEnumerable<BillEdge> Edges(IWorldAccessor world) =>
      tests.Source().Edges(world);
  }

  // Fails when a byproduct is taken off the input instead of credited: 3 jobs read 6 chips left over
  // and still ask 3 iron.
  [Fact]
  public void A_job_keeps_its_fixture_and_machine_and_credits_its_byproduct() {
    IReadOnlyList<BillLine> bill = Bill.Expand(_world.World, "t:holed", 3);

    BillLine work = Assert.Single(bill, l => l.Kind == BillLineKind.Work);
    Assert.Equal(
      (BillDepartment.MachineShop, 3d, "test:lathe"),
      (work.Department, work.Count, work.Text)
    );
    Assert.Equal(
      6,
      Assert
        .Single(
          bill,
          l => l.Kind == BillLineKind.Byproduct && l.Code == "t:chips"
        )
        .Count
    );
    Assert.Equal(
      3,
      Assert.Single(bill, l => l.Code == "game:ingot-iron").Count
    );
    Assert.Equal(
      ["game:chuck", "test:lathe"],
      bill.Where(l => l.Kind == BillLineKind.Kept).Select(l => l.Code).Order()
    );
  }

  // Fails when the seconds are read from another step's power or the declared energy is ignored.
  [Fact]
  public void A_job_reads_its_seconds_at_its_kinds_step_power() {
    BillEdge edge = Source()
      .Edges(_world.World)
      .First(e => e.Output == "t:holed");

    Assert.Equal(MachineCut.JobSeconds(Energy, Power), edge.Seconds);
    Assert.Equal(BillDepartment.MachineShop, edge.Department);
  }

  // Fails when a job that ends on strokes is given the time its energy would take.
  [Fact]
  public void A_job_that_ends_on_strokes_has_no_seconds() {
    Add(
      MachiningTestData.Job("turn", "game:ingot-steel", "t:toothed") with {
        Energy = Energy,
        Strokes = 12,
      }
    );

    BillEdge edge = Source()
      .Edges(_world.World)
      .First(e => e.Output == "t:toothed");

    Assert.Equal(0d, edge.Seconds);
  }
}
