using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The hearth's door glow through the engine's own block-light code: the game's chunk illuminator relights
/// a same-block exchange the way the client's relight thread does, reading the glow from a client twin that the
/// server's entity packet reaches either before or after that relight. Each run prints the block light at the
/// principal, the door cell, the front cell and a room cell after every step.</summary>
/// <remarks>The rig stands the principal in open air with a filler at each cell that glows, which asks the principal
/// for its light as the hearth's fillers do. The furnace's own relight calls on the server and client accessors are
/// replayed into the illuminator. It has no client thread, packet handler, multiblock or mesh; the packet order is the
/// one ServerMain and ServerSystemBlockSimulation send in.</remarks>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingGlowRelightTests(ITestOutputHelper output) {
  private static readonly BlockPos Principal = new(48, 48, 48);
  private static readonly BlockPos DoorCell = new(48, 49, 48);
  private static readonly BlockPos Front = new(48, 48, 47);
  private static readonly BlockPos Room = new(48, 48, 44);

  private const int LadleId = 2;
  private const int FillerId = 3;
  private const float BathC = 1400f;

  // Fails when the illuminator's same-block relight reads the light it is replacing: the shut puts the light out.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Same_block_exchange_leaves_a_shut_door_lit(
    bool relightBeforeEntity
  ) {
    var run = new GlowRun(relightBeforeEntity, removeLastLit: false);
    run.Open();
    run.Shut();
    Print(run);

    Assert.True(run.Light(DoorCell) > 0, "the shut door went dark");
  }

  // Fails when the furnace's client twin drops its removal of the last lit value: the shut door stays lit.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Removing_the_last_lit_glow_puts_a_shut_door_out(
    bool relightBeforeEntity
  ) {
    var run = new GlowRun(relightBeforeEntity, removeLastLit: true);
    run.Open();
    Assert.Equal(24, run.Light(DoorCell));
    run.Shut();
    run.PlaceLadle();
    Print(run);

    Assert.All(
      new[] { Principal, DoorCell, Front, Room },
      p => Assert.Equal(0, run.Light(p))
    );
  }

  // Fails when the server rig relights before its entity changes: the server map is read in its post-change state.
  [Fact]
  public void Server_map_keeps_the_shut_door_lit() {
    var run = new GlowRun(
      relightBeforeEntity: false,
      removeLastLit: false,
      serverMap: true
    );
    run.Open();
    run.Shut();
    run.PlaceLadle();
    Print(run);

    Assert.True(run.Log[1].Door > 0, "the server map never lit");
    Assert.True(run.Log[2].Door > 0, "the server map went dark on shut");
  }

  // Fails when a door toggle, the tap-hole plug, a casing change, the boil or the bed syncs as MarkDirty(true): the redraw packet is a
  // same-id exchange that removes and places the lit door cells' light; the client redraws itself on the sync.
  [Fact]
  public void A_door_the_plug_and_the_casing_sync_the_entity_and_send_no_redraw_packet() {
    var run = new GlowRun(relightBeforeEntity: false, removeLastLit: false);
    IBlockAccessor server = run.World.Accessor;
    foreach (
      Action change in new Action[]
      {
        run.Server.ToggleMain,
        run.Server.ToggleSmall,
        () => run.Server.SetPlugged(!run.Server.IsPlugged),
        run.Server.CasingChanged,
        () => run.Server.Hearth.Work(1f, 1f),
        run.Server.Hearth.ClearBed,
      }
    ) {
      server.ClearReceivedCalls();

      change();

      server.Received().MarkBlockEntityDirty(Principal);
      server.DidNotReceive().MarkBlockDirty(Principal, Arg.Any<IPlayer>());
    }
  }

  // Fails when the client redraws on every sync (mutant: the MeshKey comparison in
  // BlockEntityPuddlingFurnace.FromTreeAttributes dropped).
  [Fact]
  public void The_client_redraws_on_a_sync_only_when_its_mesh_key_moves() {
    var run = new GlowRun(relightBeforeEntity: false, removeLastLit: false);
    IBlockAccessor client = run.World.ClientApi.World.BlockAccessor;

    client.ClearReceivedCalls();
    run.Server.CasingChanged();
    run.Sync();
    client.DidNotReceive().MarkBlockDirty(Principal, Arg.Any<IPlayer>());

    run.Server.SetPlugged(!run.Server.IsPlugged);
    run.Sync();
    client.Received(1).MarkBlockDirty(Principal, Arg.Any<IPlayer>());
  }

  private void Print(GlowRun run) {
    output.WriteLine(run.Title);
    output.WriteLine(
      "step | relight read v | principal | door cell | front | room (4 out)"
    );
    foreach (Reading r in run.Log)
      output.WriteLine(
        $"{r.Step} | {r.ReadAtRelight} | {r.Principal} | {r.Door} | {r.Front} | {r.Room}"
      );
  }

  private sealed record ReceivedCall(byte[]? Hsv, int Id, BlockPos Pos);

  private sealed record Reading(
    string Step,
    string ReadAtRelight,
    int Principal,
    int Door,
    int Front,
    int Room
  );

  /// <summary>A molten bath at <see cref="BathC"/> behind a shut main door, its client twin, and a chunk illuminator
  /// over the cells round it.</summary>
  private sealed class GlowRun {
    private readonly TestWorld _world = new();
    private readonly BlockEntityPuddlingFurnace _server;
    private readonly BlockEntityPuddlingFurnace _twin;
    private readonly ClientTwin _client;
    private readonly bool _relightBeforeEntity;
    private readonly bool _removeLastLit;
    private readonly bool _serverMap;
    private readonly LightRig _rig;

    public GlowRun(
      bool relightBeforeEntity,
      bool removeLastLit,
      bool serverMap = false
    ) {
      _relightBeforeEntity = relightBeforeEntity;
      _removeLastLit = removeLastLit;
      _serverMap = serverMap;
      _world.World.Side.Returns(EnumAppSide.Server);
      _world.World.ElapsedMilliseconds.Returns(60_000L);
      _server = new BlockEntityPuddlingFurnace {
        Pos = Principal.Copy(),
        Block = TestBlocks.Configure(
          new BlockPuddlingHearth(),
          "iiex:furnace-puddlinghearth-n",
          1,
          ("type", "puddlinghearth"),
          ("side", "north")
        ),
      };
      _world.Place(_server.Pos, _server.Block, _server);
      _world.Attach(_server);
      Assert.True(_server.Hearth.TryFettle());
      for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
        for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
          Assert.True(_server.Hearth.TryChargePig(row));
      Assert.True(_server.Hearth.MeltDown(1f));
      ReflectionHelpers.SetProperty(_server, "_internalTemp", BathC);
      _client = ClientTwin.Stand(_world, _server)[0];
      _twin = (BlockEntityPuddlingFurnace)_client.Twin;
      _client.Sync();
      var ladle = new Block { BlockId = LadleId, LightAbsorption = 99 };
      var principal = (BlockPuddlingHearth)_server.Block;
      var filler = new GlowFiller(principal) { BlockId = FillerId };
      _rig = new LightRig(
        serverMap
          ? _world.Api.World.BlockAccessor
          : _world.ClientApi.World.BlockAccessor,
        [new Block { BlockId = 0 }, _server.Block, ladle, filler]
      );
      _rig.SetBlock(Principal, _server.Block.Id);
      foreach (Vec3i local in PuddlingHearthLayout.GlowCells()) {
        BlockPos cell = ExOrientation.GlobalPos(
          Principal,
          local.X,
          local.Y,
          local.Z,
          principal.StructureAngle
        );
        _world.Api.World.BlockAccessor.GetBlock(cell).Returns(filler);
        _world.ClientApi.World.BlockAccessor.GetBlock(cell).Returns(filler);
        _rig.SetBlock(cell, FillerId);
      }
      _world
        .ClientApi.World.BlockAccessor.GetLightLevel(
          Arg.Any<BlockPos>(),
          EnumLightLevelType.OnlyBlockLight
        )
        .Returns(ci => _rig.Light(ci.Arg<BlockPos>()));
      Title = serverMap
        ? "server map, relight after the toggle"
        : $"client, relight {(relightBeforeEntity ? "before" : "after")} the entity packet"
          + (
            removeLastLit ? ", last lit glow removed on the twin's change" : ""
          );
      Record("start, shut", "-");
    }

    public string Title { get; }

    public TestWorld World => _world;

    public BlockEntityPuddlingFurnace Server => _server;

    /// <summary>Copies the server's tree onto the client twin when the server marked its entity dirty.</summary>
    public void Sync() => _client.Sync();

    public List<Reading> Log { get; } = [];

    public int Light(BlockPos pos) => _rig.Light(pos);

    public void Open() => Toggle("open");

    public void Shut() => Toggle("shut");

    /// <summary>Sets an absorbing block in the front cell, as the ladle set down there did.</summary>
    public void PlaceLadle() {
      _rig.SetBlock(Front, LadleId);
      Record("ladle at front", "-");
    }

    private void Toggle(string step) {
      IBlockAccessor server = _world.Api.World.BlockAccessor;
      IBlockAccessor client = _world.ClientApi.World.BlockAccessor;
      server.ClearReceivedCalls();
      client.ClearReceivedCalls();
      _server.ToggleMain();
      if (step == "shut") {
        _world.AdvanceHours(GlowHold.Hours + 0.01);
        _server.RelightGlow();
      }
      List<ReceivedCall> sent = Calls(server);
      var reads = new List<string>();
      if (_relightBeforeEntity)
        Replay(sent, reads);
      if (!_serverMap) {
        _client.Sync();
        Replay(Calls(client), reads);
      }
      if (!_relightBeforeEntity)
        Replay(sent, reads);
      Record($"{step} ({sent.Count} calls)", string.Join(" ", reads));
    }

    private static List<ReceivedCall> Calls(IBlockAccessor accessor) =>
      accessor
        .ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name
            is nameof(IBlockAccessor.RemoveBlockLight)
              or nameof(IBlockAccessor.ExchangeBlock)
        )
        .Select(c => {
          object?[] args = c.GetArguments();
          return c.GetMethodInfo().Name == nameof(IBlockAccessor.ExchangeBlock)
            ? new ReceivedCall(null, (int)args[0]!, (BlockPos)args[1]!)
            : new ReceivedCall((byte[])args[0]!, 0, (BlockPos)args[1]!);
        })
        .ToList();

    // Feeds the furnace's calls to the illuminator in order; the removals only when the run keeps them.
    private void Replay(List<ReceivedCall> calls, List<string> reads) {
      foreach (ReceivedCall call in calls)
        if (call.Hsv is not null) {
          if (_removeLastLit)
            _rig.Remove(call.Hsv, call.Pos);
        } else
          reads.Add(_rig.SameBlockExchange(call.Pos, call.Id).ToString());
    }

    private void Record(string step, string read) =>
      Log.Add(
        new Reading(
          step,
          read,
          _rig.Light(Principal),
          _rig.Light(DoorCell),
          _rig.Light(Front),
          _rig.Light(Room)
        )
      );
  }

  /// <summary>A cell of the hearth that glows, lit as the principal answers for it.</summary>
  private sealed class GlowFiller(BlockPuddlingHearth principal) : Block {
    public override byte[] GetLightHsv(
      IBlockAccessor blockAccessor,
      BlockPos pos,
      ItemStack? stack = null
    ) => principal.GetFillerLightHsv(blockAccessor, Principal, pos, stack);
  }
}
