using System;
using ExpandedLib.Industry;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Networks;

[Collection("WorldState")]
public class NetworkFamilyTests : RegistryLogFixture {
  // Fails when a family's interval, keyed state or type is not that of the network it creates, or its recorded
  // state or legacy flag changes.
  [Theory]
  [InlineData("pipe", NetworkState.Pool, false)]
  [InlineData("pipeflow", NetworkState.Keyed, false)]
  [InlineData("molten", NetworkState.Cell, false)]
  [InlineData("mpenergy", NetworkState.Pool, true)]
  [InlineData("mpshaft", NetworkState.Keyed, false)]
  public void Each_family_answers_as_its_network_does(
    string type,
    NetworkState state,
    bool legacy
  ) {
    var world = new TestWorld();
    IndustryModule.RegisterNetworkTypes(world.Networks);

    NetworkFamily family = world.Networks.FamilyOf(type)!;
    BlockNetwork network = family.Create(world.Networks);

    Assert.Equal(type, family.Type);
    Assert.Equal(type, network.NetworkType);
    Assert.Equal(network.StepIntervalMs, family.StepMs);
    Assert.Equal(
      network.SupportsPartialSplit,
      family.State == NetworkState.Keyed
    );
    Assert.Equal(state, family.State);
    Assert.Equal(legacy, family.Legacy);
  }

  // Fails when Register registers under its own assembly's name, or does not answer a replacement.
  [Fact]
  public void Register_takes_the_type_for_the_calling_assembly() {
    Log.Expect(EnumLogType.Warning, "");
    var networks = new BlockNetworkModSystem();
    var family = new NetworkFamily(
      "plantednet",
      system => new ExpandedLib.Industry.MechanicalPower.MpEnergyNetwork(
        system
      ),
      NetworkState.Pool,
      WaitsForChunks: false
    );

    Assert.False(networks.Register(family));
    Assert.True(networks.Register(family));
    Assert.Empty(Log.Warnings);
    networks.RegisterNetworkType(
      "plantednet",
      () => family.Create(networks),
      "modtwo"
    );

    Assert.Contains(
      $"registered by {RegistryOwners.NameOf(typeof(NetworkFamilyTests).Assembly)}",
      Assert.Single(Log.Warnings)
    );
  }
}

[Collection("MetalRegistry")] // MoltenMetal.SlagCode reads the process-wide registry
public class NetworkFamilyChunkTests {
  // The third node of each run is the first cell of the next chunk.
  private static BlockPos At(int i) =>
    new(GlobalConstants.ChunkSize - 2 + i, 0, 0);

  // Fails when a network's step holds or does not hold for an unloaded node against its family's WaitsForChunks.
  [Theory]
  [InlineData("pipe")]
  [InlineData("pipeflow")]
  [InlineData("molten")]
  [InlineData("mpenergy")]
  [InlineData("mpshaft")]
  public void A_run_with_an_unloaded_node_steps_unless_its_family_waits(
    string type
  ) {
    var w = new TestWorld();
    IndustryModule.RegisterNetworkTypes(w.Networks);
    for (int i = 0; i < 3; i++) {
      BlockEntity be = NodeEntity(type, i);
      w.Place(At(i), TestNetworkBlock.Create(type, "we", 1), be);
      if (type == "pipeflow")
        be.GetBehavior<BEBehaviorPipeFlowCell>()
          .FromTreeAttributes(PressedAir(), w.World);
      w.Initialize(be);
      w.AddNode(At(i), type);
    }
    BlockNetwork network = w.NetworkAt(At(0))!;
    Assert.Equal(3, network.Nodes.Count);
    Func<double> reading = Drive(w, network);
    bool waits = w.Networks.FamilyOf(type)!.WaitsForChunks;

    w.UnloadChunkAt(At(2));
    Assert.False(w.IsChunkLoaded(At(2)));
    double before = reading();
    network.OnTick(w.Accessor, 0.2f, w.Networks);

    Assert.Equal(waits, reading() == before);

    // A held run moves once the chunk is back, so the reading is one its step changes.
    w.LoadChunkAt(At(2));
    network.OnTick(w.Accessor, 0.2f, w.Networks);
    Assert.NotEqual(before, reading());
  }

  private static BlockEntity NodeEntity(string type, int i) =>
    type switch {
      "pipeflow" => new FlowNode(),
      "molten" => new MoltenNode { CellAmount = i == 0 ? 60 : 0 },
      "mpenergy" or "mpshaft" => i == 1 ? new DriveNode() : new FlywheelNode(),
      _ => new PlainNode(),
    };

  /// <summary>Gives the run something its step moves and returns the value that moves.</summary>
  private static Func<double> Drive(TestWorld w, BlockNetwork network) {
    switch (network) {
      case PipeNetwork pipe:
        Assert.True(pipe.TryProduceGas(10f, 100f, "air", w.Accessor));
        return () => pipe.State!.FlowRate;
      case PipeFlowNetwork flow:
        return () => flow.Store.OpeningCount;
      case MoltenNetwork:
        var next = (MoltenNode)w.GetBlockEntity(At(1))!;
        return () => next.CellAmount;
      case MpEnergyNetwork energy:
        return () => energy.State?.Speed ?? 0f;
      default:
        var shaft = (MpShaftNetwork)network;
        return () => shaft.Speed;
    }
  }

  private static TreeAttribute PressedAir() {
    var tree = new TreeAttribute();
    PipeFlowSave.Codec.Write(
      tree,
      0,
      new PipeNodeSave(0.1, 0, 0, 20, 20, 0, 0)
    );
    return tree;
  }

  #region Stand-ins

  private sealed class PlainNode : BlockEntity { }

  private sealed class MainCell(BlockEntity be) : BEBehaviorPipeFlowCell(be) {
    public override FlowBore? Bore =>
      new(0.25, 5, FlowBore.BurstFor(5), 4, 0.03, BlockPipe.FlangedJoint);
  }

  private sealed class FlowNode : BlockEntityNetworkNode {
    public override string NetworkType {
      get => "pipeflow";
      set { }
    }

    public FlowNode() => Behaviors.Add(new MainCell(this));
  }

  private sealed class MoltenNode : BlockEntity, IMoltenCell {
    public int CellAmount { get; set; }

    public string CellMetalType => CellAmount > 0 ? "game:ingot-iron" : "";

    public float CellTemperature => 1500f;

    public int MaxUnitCapacity => 100;

    public bool Sealed => false;

    public bool Solidified => false;

    public bool IsFlowSource => false;

    public bool AcceptsSubMinimumFlow => false;

    public void EnsureMetalStack(IWorldAccessor world) { }

    public int PushMetalRaw(
      int amount,
      string metalType,
      float temperature,
      IWorldAccessor world
    ) {
      int accepted = Math.Min(amount, MaxUnitCapacity - CellAmount);
      CellAmount += accepted;
      return accepted;
    }

    public int DrainMetal(int amount) {
      int drained = Math.Min(amount, CellAmount);
      CellAmount -= drained;
      return drained;
    }

    public void UpdateThermal(IWorldAccessor world) { }
  }

  private sealed class FlywheelNode : BlockEntity, IMpEnergyStorage {
    public float Inertia => 10f;
  }

  private sealed class DriveNode : BlockEntity, IMpEnergyProducer {
    public float DriveTorque(float speed) => 5f;
  }

  #endregion
}
