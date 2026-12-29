using System.Collections.Generic;
using System.Text;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the pipe HUD of a closed air main reads when the only tuyere on it is a hearth cupola's filler.</summary>
public class CupolaMainHudTests {
  private const float OfferLps = 418f;
  private const float Ceiling = 1.05132f;
  private static readonly BlockPos Blower = new(0, -64, 0);

  private sealed record Hud(float Flow, float GaugeAtm, bool Leaking);

  // A complete, never-lit cupola whose north tuyere cell is a filler with no pipe entity, a main pipe capped on its far
  // side beyond it, and a blower stand-in offering OfferLps into the main for 12 s.
  private static Hud ReadMain(bool fillerCarriesNoEntity = true) {
    TestLang.Init();
    var rig = new CupolaRig();
    TestWorld w = rig.World;
    BlockPos tuyere = rig.Structure.Cell(0, 2, -1);
    BlockPos at = rig.Structure.Cell(0, 2, -2);
    if (fillerCarriesNoEntity) {
      object store = ReflectionHelpers.GetField(w, "_blockEntities")!;
      store
        .GetType()
        .GetMethod("Remove", [typeof(BlockPos)])!
        .Invoke(store, [tuyere]);
    }

    var pipe = PipeTestWorld.MakePipe("cast", 60, "ns");
    var be = new BlockEntityPipe { Pos = at.Copy(), Block = pipe };
    w.Place(at, pipe, be);
    w.Attach(be);
    w.Place(
      rig.Structure.Cell(0, 2, -3),
      TestBlocks.Configure(new Block(), "game:rock", 99)
    );
    w.AddNode(at, "pipe");
    var main = (PipeNetwork)w.NetworkAt(at)!;
    Assert.Same(main, w.NetworkAt(tuyere));
    Assert.Equal(FurnaceState.Idle, rig.State);

    long now = 0;
    for (int i = 0; i < 12; i++) {
      now += 1000;
      w.World.ElapsedMilliseconds.Returns(now);
      double before = main.OfferedTotalLitres;
      main.TryProduceGas(
        OfferLps,
        20f,
        "Air",
        w.Accessor,
        maxOutputPressure: Ceiling
      );
      BlastMain.RecordOffer(
        main,
        Blower,
        at,
        (float)(main.OfferedTotalLitres - before),
        1f,
        now
      );
      rig.Tick(1);
      w.Networks.ServerTick(w.Accessor, 1f);
    }

    ClientTwin twin = ClientTwin.Stand(w, be)[0];
    twin.Sync();
    var shown = (BlockEntityPipe)twin.Twin;
    var text = new StringBuilder();
    shown.GetBlockInfo(w.Player().Player, text);
    return new Hud(
      (float)ReflectionHelpers.GetField(shown, "_clientFlowRate")!,
      shown.Pressure - 1f,
      text.ToString().Contains("pipe-info-leaking")
    );
  }

  /// <summary>A closed main on a complete cupola that has never been lit reads the blower's flow on its pipe, a little over
  /// ambient. Fails with the Idle furnace drawing no air (the line takes k 0 and the HUD reads 0.0 L/s).</summary>
  [Fact]
  public void A_closed_main_on_an_unlit_cupola_reads_the_blowers_flow() {
    Hud hud = ReadMain();

    Assert.Equal(OfferLps, hud.Flow, 15f);
    Assert.InRange(hud.GaugeAtm, 0.02f, 0.03f);
    Assert.False(hud.Leaking);
  }

  /// <summary>A cupola whose tuyere cell is a filler without a pipe entity takes its medium from the run it stands on and
  /// draws the blast. Fails with the medium read from the entity alone (the filler's line is skipped and the HUD reads 0.0 L/s).</summary>
  [Fact]
  public void A_cupola_filler_tuyere_takes_its_medium_from_the_run() {
    Hud hud = ReadMain();

    Assert.True(hud.Flow > 300f, $"{hud.Flow} L/s");
  }
}
