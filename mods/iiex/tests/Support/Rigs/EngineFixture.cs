using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockStructures.Engine.BlockEntities;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>A Watt whose beam carries its full load, the demand a refit on the beam gives it.</summary>
internal sealed class LoadedWatt : BlockEntityEngineWatt {
  protected override float PowerDemand => 1f;
}

/// <summary>A constructed Watt engine in a shared <see cref="Scene"/>, wired with a sealed steam
/// inlet pipe. North-facing: the steam inlet is south.</summary>
internal sealed class EngineFixture {
  public readonly BlockEntityEngineWatt Engine;
  public readonly BlockEngineWatt Block;

  private readonly Scene _scene;
  private readonly BlockPos _inletPipe;

  /// <param name="loaded">Whether the engine is a <see cref="LoadedWatt"/>; else it has no load and draws
  /// no steam.</param>
  public EngineFixture(Scene scene, BlockPos pos, bool loaded = false) {
    _scene = scene;

    Block = TestBlocks.Configure(
      new BlockEngineWatt { Attributes = ShippedAttributes.EngineWatt },
      "iiex:enginewatt-n",
      20,
      ("side", "north")
    );
    Engine = loaded ? new LoadedWatt() : new BlockEntityEngineWatt();
    Engine.Pos = pos.Copy();
    Engine.Block = Block;
    scene.Machine(pos, Block, Engine); // Initialize registers the production tick
    RccFake.Complete(Engine); // re-apply: Initialize clears _rcc from the absent behaviors

    // The beam column's own steam-port filler, one cell above the engine.
    scene.World.Place(
      Block.SteamInletPos(pos),
      scene.World.Filler,
      new BlockEntityStructureFiller {
        Principal = pos.Copy(),
        PortFace = Block.SteamInletFace.Code[..1],
        PortNetworkType = "pipe",
      }
    );

    // Sealed single-cell steam inlet on the south face, one cell above the engine: south end capped.
    _inletPipe = pos.AddCopy(0, 1, 1);
    // Cast (iiex) tier: the engine runs on 3-4 atm steam, over the riveted tier's burst rating.
    var nsPipe = PipeTestWorld.MakePipe(
      material: "steel",
      orientation: "ns",
      id: 21
    );
    scene.Node(
      _inletPipe,
      nsPipe,
      new BlockEntityPipe { Pos = _inletPipe.Copy(), Block = nsPipe },
      "pipe"
    );
    scene.Block(pos.AddCopy(0, 1, 2), IiexScenes.Cap(98));
  }

  /// <summary>Charges the inlet steam network to <paramref name="atm"/> (a single 30 L pipe),
  /// over several passes.</summary>
  public EngineFixture SetInletPressure(float atm) {
    var net = _scene.NetworkAt<PipeNetwork>(_inletPipe)!;
    float target = atm * 30f;
    for (int i = 0; i < 512 && (net.State?.Volume ?? 0f) < target; i++) {
      float before = net.State?.Volume ?? 0f;
      net.TryProduceGas(
        target,
        150f,
        "Steam",
        _scene.World.Accessor,
        maxOutputPressure: atm
      );
      if ((net.State?.Volume ?? 0f) - before <= 0.0001f)
        break; // the run refuses more - its own ceiling, not the rate
    }
    return this;
  }

  public float InletVolume =>
    _scene.NetworkAt<PipeNetwork>(_inletPipe)!.State?.Volume ?? 0f;
}
