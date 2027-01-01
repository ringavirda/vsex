using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using ExpandedLib;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Shear;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A shaft fixed against a machine's shaft port keys that joint as it keys a shaft-to-shaft joint: the key is spent in survival, recorded free in creative, drawn on the end, and returned by the take-off.</summary>
[Collection(IiexWorldCollection.Name)]
public class PortKeyTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const string ShaftCode = "iiex:mpenergy-shaft-main-ns";

  private readonly TestWorld _world = shared.World;

  private sealed class PlainPort : BEBehaviorNetworkMember {
    public PlainPort(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private sealed class HubPort : BEBehaviorFlywheelHub {
    public HubPort(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private sealed class RunPort : BEBehaviorTakeoffRun {
    public RunPort(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private sealed class WheelPort : BEBehaviorBreastWheelPort {
    public WheelPort(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private sealed class RingPort : BEBehaviorBellyHelveRing {
    public RingPort(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private static int _id = 9800;

  // Each row is a port kind whose membership latches until a stage is paid (the principal is absent, so the stage is unpaid) or answers at once.
  public static IEnumerable<object[]> Ports() {
    yield return ["plain"];
    yield return ["hub"];
    yield return ["run"];
    yield return ["wheel"];
    yield return ["ring"];
  }

  private static BEBehaviorNetworkMember Make(string kind, BlockEntity be) =>
    kind switch {
      "plain" => new PlainPort(be),
      "hub" => new HubPort(be),
      "run" => new RunPort(be),
      "wheel" => new WheelPort(be),
      _ => new RingPort(be),
    };

  private Block Get(string code) {
    Block block = _world.World.GetBlock(new AssetLocation(code));
    block.OnLoaded(_world.Api);
    return block;
  }

  private ItemStack Stack(string code, int count = 1) =>
    new(_world.World.GetItem(new AssetLocation(code)), count);

  private static int Keys(TestPlayer player) =>
    player
      .Hotbar.Where(s => s.Itemstack?.Collectible.Code.Path == "shaftkey")
      .Sum(s => s.StackSize);

  private object? Reflect(string method, params object[] args) =>
    typeof(HandAssemblySpec)
      .Assembly.GetType("ExpandedLib.Assembling.HandAssemblyServer")!
      .GetMethod(method)!
      .Invoke(null, args);

  private object Packet(string type, params (string Name, object Value)[] set) {
    object packet = System.Activator.CreateInstance(
      typeof(HandAssemblySpec).Assembly.GetType(
        "ExpandedLib.Assembling." + type
      )!
    )!;
    foreach ((string name, object value) in set)
      packet.GetType().GetField(name)!.SetValue(packet, value);
    return packet;
  }

  // The port cell stands at the shaft cell's north end, hosted on a footprint filler with no principal.
  private (BlockPos Port, BlockPos Cell) Stand(string kind) {
    BlockPos corner = shared.Cell(4);
    BlockPos cell = corner.AddCopy(2, 1, 2);
    BlockFacing north = ShaftEnds.NorthFace(Get(ShaftCode));
    BlockPos port = cell.AddCopy(north);
    int id = System.Threading.Interlocked.Increment(ref _id);
    var filler = new BlockEntityStructureFiller { Principal = port.UpCopy() };
    filler.Behaviors.Add(Make(kind, filler));
    _world.Place(
      port,
      TestBlocks.Configure(new Block(), $"iiex:portkeymember{id}", id),
      filler
    );
    return (port, cell);
  }

  private TestPlayer Player(BlockPos cell, EnumGameMode mode, int keys) {
    TestPlayer player = _world.Player();
    player.GameMode = mode;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    player.OffHandSlot.Itemstack = Stack("game:hammer-iron");
    player.Hotbar[1].Itemstack = keys > 0 ? Stack("iiex:shaftkey", keys) : null;
    return player;
  }

  private void Fix(TestPlayer player, BlockPos port, BlockFacing face) {
    Block shaft = Get(ShaftCode);
    player.Hold(new ItemStack(shaft));
    object? refusal = Reflect(
      "Fix",
      _world.World,
      player.Player,
      Packet(
        "AssemblyFix",
        ("X", port.X),
        ("Y", port.Y),
        ("Z", port.Z),
        ("Face", face.Index),
        ("HitX", 0.5),
        ("HitY", 0.5),
        ("HitZ", 0.5),
        ("Slot", player.ActiveNumber),
        ("PartCode", shaft.Code.ToString()),
        ("CandidateCode", shaft.Code.ToString())
      )
    );
    Assert.Null(refusal);
  }

  private BEBehaviorAssembled Record(BlockPos cell) =>
    Assert.IsType<BEBehaviorAssembled>(
      _world
        .World.BlockAccessor.GetBlockEntity(cell)
        ?.GetBehavior<BEBehaviorAssembled>()
    );

  private void KeyAgainst(TestPlayer player, BlockPos principal) =>
    typeof(HandAssemblySpec)
      .Assembly.GetType("ExpandedLib.Assembling.HandAssemblyMachineKeys")!
      .GetMethod("KeyAgainst")!
      .Invoke(null, [_world.World, player.Player, principal]);

  // A fixed shaft whose north end faces the port cell, unkeyed.
  private (BlockPos Port, BlockPos Cell, BlockFacing North) StandFixedShaft(
    string kind
  ) {
    (BlockPos port, BlockPos cell) = Stand(kind);
    Block shaft = Get(ShaftCode);
    shaft.DoPlaceBlock(
      _world.World,
      _world.Player().Player,
      new BlockSelection { Position = cell.Copy(), Face = BlockFacing.UP },
      new ItemStack(shaft)
    );
    Record(cell).Fixed = true;
    return (port, cell, ShaftEnds.NorthFace(shaft));
  }

  // Fails when a machine placed against a fixed shaft end spends no key in survival (mutant: the spend branch dropped from HandAssemblyMachineKeys.KeyAgainst).
  [Fact]
  public void A_machine_with_a_live_port_keys_the_shaft_end_beside_it_in_survival() {
    (BlockPos port, BlockPos cell, BlockFacing north) = StandFixedShaft(
      "plain"
    );
    TestPlayer player = Player(cell, EnumGameMode.Survival, 4);

    KeyAgainst(player, port);

    Assert.Equal(3, Keys(player));
    Assert.NotNull(Record(cell).FastenerAt(north));
  }

  // Fails when creative spends a key or records nothing (mutant: the creative branch swapped for the spend).
  [Fact]
  public void A_machine_with_a_live_port_records_the_shaft_end_free_in_creative() {
    (BlockPos port, BlockPos cell, BlockFacing north) = StandFixedShaft(
      "plain"
    );
    TestPlayer player = Player(cell, EnumGameMode.Creative, 0);

    KeyAgainst(player, port);

    Assert.True(Record(cell).FreeAt(north));
    Assert.Equal(0, Keys(player));
  }

  // Fails when an end is recorded without a key to pay it (mutant: the ExCarried.Take guard in HandAssemblyMachineKeys.KeyAgainst turned into a record of a null stack).
  [Fact]
  public void A_machine_leaves_the_shaft_end_unkeyed_when_the_player_has_no_key() {
    (BlockPos port, BlockPos cell, BlockFacing north) = StandFixedShaft(
      "plain"
    );
    TestPlayer player = Player(cell, EnumGameMode.Survival, 0);

    KeyAgainst(player, port);

    Assert.Null(Record(cell).FastenerAt(north));
    Assert.False(Record(cell).FreeAt(north));
  }

  // Fails when a port still latched (its stage unpaid) is keyed (mutant: the PortLive test in HandAssemblyMachineKeys.KeyAgainst replaced by the DrawnConnectorAt test of Dormant).
  [Theory]
  [InlineData("hub")]
  [InlineData("run")]
  [InlineData("wheel")]
  [InlineData("ring")]
  public void A_latched_port_keys_nothing_until_its_stage_is_paid(string kind) {
    (BlockPos port, BlockPos cell, BlockFacing north) = StandFixedShaft(kind);
    TestPlayer player = Player(cell, EnumGameMode.Survival, 4);

    KeyAgainst(player, port);

    Assert.Equal(4, Keys(player));
    Assert.Null(Record(cell).FastenerAt(north));
  }

  // Fails when an end that holds a record is keyed again (mutant: the JointFaces test dropped from HandAssemblyMachineKeys.OpenEnd).
  [Fact]
  public void A_keyed_shaft_end_is_not_charged_a_second_time() {
    (BlockPos port, BlockPos cell, BlockFacing north) = StandFixedShaft(
      "plain"
    );
    TestPlayer player = Player(cell, EnumGameMode.Survival, 4);
    KeyAgainst(player, port);

    KeyAgainst(player, port);

    Assert.Equal(3, Keys(player));
  }

  // Fails when a placement against a port is not counted as a joint (mutant: the dormant branch dropped from HandAssemblyCandidates.CrossingAt, or DrawnConnectorAt not overridden on the latched memberships).
  [Theory]
  [MemberData(nameof(Ports))]
  public void A_shaft_fixed_against_a_port_spends_a_key_in_survival(string kind) {
    (BlockPos port, BlockPos cell) = Stand(kind);
    BlockFacing north = ShaftEnds.NorthFace(Get(ShaftCode));
    TestPlayer player = Player(cell, EnumGameMode.Survival, 4);

    Fix(player, port, north.Opposite);

    Assert.IsType<BlockCastIronShaft>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
    Assert.Equal(3, Keys(player));
    Assert.NotNull(Record(cell).FastenerAt(north));
    var shaftBe = (BlockEntityCastIronShaft)_world.GetBlockEntity(cell)!;
    shaftBe.RefreshEnds();
    Assert.Equal(EndState.Keyed, ShaftEnds.Of(shaftBe.Ends, true));
  }

  // Fails when the creative placement against a port is not recorded free (mutant: as above).
  [Theory]
  [MemberData(nameof(Ports))]
  public void A_shaft_fixed_against_a_port_in_creative_records_a_free_key(
    string kind
  ) {
    (BlockPos port, BlockPos cell) = Stand(kind);
    BlockFacing north = ShaftEnds.NorthFace(Get(ShaftCode));
    TestPlayer player = Player(cell, EnumGameMode.Creative, 0);

    Fix(player, port, north.Opposite);

    Assert.True(Record(cell).FreeAt(north));
    Assert.Equal(0, Keys(player));
  }

  // Fails when the take-off does not return the key a port joint was paid with (mutant: SetFastener dropped from HandAssemblyServer.Place for an arm against a port).
  [Theory]
  [MemberData(nameof(Ports))]
  public void The_take_off_returns_the_key_a_port_joint_spent(string kind) {
    (BlockPos port, BlockPos cell) = Stand(kind);
    BlockFacing north = ShaftEnds.NorthFace(Get(ShaftCode));
    TestPlayer player = Player(cell, EnumGameMode.Survival, 4);
    Fix(player, port, north.Opposite);
    Assert.Equal(3, Keys(player));
    Record(cell).Fixed = true;
    player.Sneaking = true;
    player.Hold(CrowbarTool.In(_world));

    object? refusal = Reflect(
      "TakeOff",
      _world.World,
      player.Player,
      Packet(
        "AssemblyTakeOff",
        ("X", cell.X),
        ("Y", cell.Y),
        ("Z", cell.Z),
        ("HitX", 0.5),
        ("HitY", 0.5),
        ("HitZ", 0.5)
      )
    );

    Assert.Null(refusal);
    Assert.Equal(4, Keys(player));
  }

  private static readonly BindingFlags AnyStatic =
    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

  // The take-off cannot be placed whole in the test world, so it latches no port here; PortStageGuardTests covers its flag.
  public static IEnumerable<object[]> Machines() {
    yield return ["hub"];
    yield return ["wheel"];
    yield return ["ring"];
    yield return ["shear"];
  }

  public static IEnumerable<object[]> Benches() {
    yield return ["boltcutter"];
    yield return ["nailcutter"];
    yield return ["riveter"];
  }

  public static IEnumerable<object[]> StagedMachines() =>
    Machines().Concat(Benches());

  private static string MachineCode(string kind) =>
    kind switch {
      "hub" => "iiex:mpenergy-flywheel-normal-ns",
      "run" => "iiex:mpenergy-takeoff-n",
      "wheel" => "iiex:mpenergy-breastwheel-normal-cream-n",
      "ring" => "iiex:forming-bellyhelve-n",
      "boltcutter" => "iiex:forming-boltcutter-s",
      "nailcutter" => "iiex:forming-nailcutter-s",
      "riveter" => "iiex:forming-riveter-w",
      _ => "iiex:forming-shear-n",
    };

  private sealed record MachineSite(
    BlockPos Principal,
    BlockPos ShaftPos,
    BlockFacing End,
    ExRightClickConstructable Rcc,
    object Construction,
    int Opens
  );

  private int Completed(MachineSite site) =>
    (int)
      site
        .Construction.GetType()
        .GetField("CurrentCompletedStage")!
        .GetValue(site.Construction)!;

  private void SetCompleted(MachineSite site, int stage) =>
    site
      .Construction.GetType()
      .GetField("CurrentCompletedStage")!
      .SetValue(site.Construction, stage);

  // The real machine placed whole with a fixed unkeyed shaft against one of its latched ports; its flagged stage is stripped to the flag alone, so a click pays it with no materials.
  private MachineSite StandMachine(string kind) {
    BlockPos corner = shared.Cell(4);
    shared.Cell(4);
    BlockPos principal = corner.AddCopy(4, 1, 4);
    Block machine = Get(MachineCode(kind));
    machine.DoPlaceBlock(
      _world.World,
      _world.Player().Player,
      new BlockSelection { Position = principal.Copy(), Face = BlockFacing.UP },
      new ItemStack(machine)
    );
    BlockEntity entity = Assert.IsAssignableFrom<BlockEntity>(
      _world.World.BlockAccessor.GetBlockEntity(principal)
    );
    ExRightClickConstructable rcc =
      entity.GetBehavior<ExRightClickConstructable>()!;
    object construction = ReflectionHelpers.GetField(rcc, "rcc")!;
    var stages = (ExConstructionStage[])
      construction.GetType().GetField("Stages")!.GetValue(construction)!;
    int opens = Assert
      .Single(
        stages.Select((s, i) => (s, i)).Where(x => x.s.OpensPorts),
        x => true
      )
      .i;

    (BlockPos cell, BlockFacing face) = LatchedPort(principal);
    string axis = face.Axis switch {
      EnumAxis.X => "we",
      EnumAxis.Y => "ud",
      _ => "ns",
    };
    Block shaft = Get($"iiex:mpenergy-shaft-main-{axis}");
    BlockPos shaftPos = cell.AddCopy(face);
    shaft.DoPlaceBlock(
      _world.World,
      _world.Player().Player,
      new BlockSelection { Position = shaftPos.Copy(), Face = BlockFacing.UP },
      new ItemStack(shaft)
    );
    Record(shaftPos).Fixed = true;

    stages[opens] = new ExConstructionStage {
      Name = stages[opens].Name,
      OpensPorts = true,
    };
    construction
      .GetType()
      .GetField("CurrentCompletedStage")!
      .SetValue(construction, opens - 1);
    return new MachineSite(
      principal,
      shaftPos,
      face.Opposite,
      rcc,
      construction,
      opens
    );
  }

  // The first face of a footprint filler that draws a port, with the machine's own cells and the cell it looks onto empty.
  private (BlockPos Cell, BlockFacing Face) LatchedPort(BlockPos principal) {
    foreach (BlockFacing face in BlockFacing.ALLFACES)
      if (
        _world.World.BlockAccessor.GetBlock(principal) is INetworkMember own
        && own.DrawnConnectorAt(_world.World.BlockAccessor, principal, face)
        && _world.World.BlockAccessor.GetBlock(principal.AddCopy(face)).Id == 0
      )
        return (principal, face);
    for (int x = -4; x <= 4; x++)
      for (int y = -4; y <= 4; y++)
        for (int z = -4; z <= 4; z++) {
          BlockPos cell = principal.AddCopy(x, y, z);
          if (
            _world.World.BlockAccessor.GetBlockEntity(cell)
              is not BlockEntityStructureFiller { Principal: { } owner } filler
            || !owner.Equals(principal)
            || filler.GetBehavior<BEBehaviorNetworkMember>() is not { } member
          )
            continue;
          foreach (BlockFacing face in BlockFacing.ALLFACES)
            if (
              member.DrawnConnectorAt(_world.World.BlockAccessor, cell, face)
              && _world.World.BlockAccessor.GetBlock(cell.AddCopy(face)).Id == 0
            )
              return (cell, face);
        }
    throw new Xunit.Sdk.XunitException("The machine draws no port.");
  }

  private bool Pay(MachineSite site, TestPlayer player) {
    EnumHandling handling = EnumHandling.PassThrough;
    return site.Rcc.OnBlockInteractStart(
      _world.World,
      player.Player,
      new BlockSelection { Position = site.Principal.Copy() },
      ref handling
    );
  }

  // Fails when the stage is not flagged (mutant: OpensPorts removed from that block's stage, so the stage is paid with no key and the end stays open), or when a machine keys a shaft end placement before the stage is paid (mutant: DriveFitted returns true in BlockEntityFastenerBench).
  [Theory]
  [MemberData(nameof(StagedMachines))]
  public void A_stage_that_opens_a_port_keys_the_shaft_end_beside_it(
    string kind
  ) {
    MachineSite site = StandMachine(kind);
    TestPlayer player = Player(site.Principal, EnumGameMode.Survival, 4);

    KeyAgainst(player, site.Principal);

    Assert.Equal(4, Keys(player));
    Assert.Null(Record(site.ShaftPos).FastenerAt(site.End));
    Assert.False(Record(site.ShaftPos).FreeAt(site.End));
    Assert.True(Pay(site, player));

    Assert.Equal(site.Opens, Completed(site));
    Assert.Equal(3, Keys(player));
    Assert.NotNull(Record(site.ShaftPos).FastenerAt(site.End));
    var shaftBe = (BlockEntityCastIronShaft)
      _world.GetBlockEntity(site.ShaftPos)!;
    shaftBe.RefreshEnds();
    Assert.Equal(
      EndState.Keyed,
      ShaftEnds.Of(shaftBe.Ends, ShaftEnds.NorthFace(shaftBe.Block) == site.End)
    );
  }

  // Fails when the stage bills no key (mutant: ExtraStacks of ExRightClickConstructable.KeyStacks returns nothing, so the stage is paid with none held).
  [Theory]
  [MemberData(nameof(StagedMachines))]
  public void A_stage_that_opens_a_port_waits_when_no_key_is_held(string kind) {
    MachineSite site = StandMachine(kind);
    TestPlayer player = Player(site.Principal, EnumGameMode.Survival, 0);

    Pay(site, player);

    Assert.Equal(site.Opens - 1, Completed(site));
    Assert.Null(Record(site.ShaftPos).FastenerAt(site.End));
    Assert.False(Record(site.ShaftPos).FreeAt(site.End));
  }

  // Fails when a joint either item keys is written as its pattern, or shown with no item (mutants: IsPattern dropped from the keys of ExRightClickConstruction.AppendNextStage, and from those of its GetInteractionHelp).
  [Fact]
  public void The_block_info_and_the_help_name_both_items_that_key_the_shaft() {
    MachineSite site = StandMachine("shear");
    TestPlayer player = Player(site.Principal, EnumGameMode.Survival, 0);
    using IDisposable lang = RealLang.Use("en");
    var info = new StringBuilder();
    EnumHandling handling = EnumHandling.PassThrough;

    site.Rcc.GetBlockInfo(player.Player, info);
    WorldInteraction[] help = site.Rcc.GetPlacedBlockInteractionHelp(
      _world.World,
      new BlockSelection { Position = site.Principal.Copy() },
      player.Player,
      ref handling
    )!;

    Assert.Contains(
      "  1x Shaft key or small square half to key the shaft at the port",
      info.ToString()
    );
    WorldInteraction key = Assert.Single(
      help,
      w => w.ActionLangCode == "exlib:rcc-key"
    );
    Assert.Equal(
      ["iiex:shaftkey 1", "iiex:smallsquarehalf 1"],
      key.Itemstacks.Select(s => $"{s.Collectible.Code} {s.StackSize}")
        .Order(StringComparer.Ordinal)
    );
  }

  // Fails when the hand key click records nothing (mutant: the record dropped from HandAssemblyServer.Key).
  [Theory]
  [MemberData(nameof(Machines))]
  public void A_machine_placed_with_no_key_is_keyed_by_the_hand_click(
    string kind
  ) {
    MachineSite site = StandMachine(kind);
    SetCompleted(site, site.Opens);
    TestPlayer player = Player(site.Principal, EnumGameMode.Survival, 0);
    player.Hold(Stack("iiex:shaftkey", 4));

    object? refusal = typeof(HandAssemblySpec)
      .Assembly.GetType("ExpandedLib.Assembling.HandAssemblyServer")!
      .GetMethod("Key", AnyStatic)!
      .Invoke(null, [_world.World, player.Player, site.ShaftPos, site.End]);

    Assert.Null(refusal);
    Assert.Equal(3, Keys(player));
    Assert.NotNull(Record(site.ShaftPos).FastenerAt(site.End));
  }

  // Fails when the shear's principal couples the shaft against its north or south face before the shaft stage is paid (mutant: BlockShear.HasConnectorAt drops its ShaftFitted check).
  [Fact]
  public void A_shear_joins_nothing_at_its_shaft_end_until_the_stage_is_paid() {
    MachineSite site = StandMachine("shear");
    var shear = (BlockShear)_world.World.BlockAccessor.GetBlock(site.Principal);

    Assert.Equal(site.Principal, site.ShaftPos.AddCopy(site.End));
    Assert.False(
      shear.HasConnectorAt(
        _world.World.BlockAccessor,
        site.Principal,
        site.End.Opposite
      )
    );

    SetCompleted(site, site.Opens);

    Assert.True(
      shear.HasConnectorAt(
        _world.World.BlockAccessor,
        site.Principal,
        site.End.Opposite
      )
    );
  }
}
