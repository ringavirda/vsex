using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shaper;
using IronIndustryExpanded.Structures.Machines.Shear;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>One kind of block entity that joins an "mpshaft" run with a load, a standing torque or an inertia, and how to
/// make one unbuilt or built.</summary>
/// <param name="Name">The kind as the guards name it.</param>
/// <param name="Type">The class the kind stands for, which the discovery of members matches.</param>
/// <param name="Make">A fresh entity, built or not.</param>
/// <param name="Store">Why the kind may coast on its own after losing its drive, or null when it must stop at once.</param>
internal sealed record MpMemberKind(
  string Name,
  Type Type,
  System.Func<bool, BlockEntity> Make,
  string? Store = null
);

/// <summary>The law that no shaft-run member declares inertia without a standing torque to stop it: what the network
/// reads of an entity, and the members found in the assemblies against the kinds the guards know.</summary>
internal static class MpCoastLaw {
  public static float InertiaOf(BlockEntity be) =>
    (
      (be as IMpEnergyStorage)
      ?? be.Behaviors.OfType<IMpEnergyStorage>().FirstOrDefault()
    )?.Inertia
    ?? 0f;

  /// <summary>The standing torque the run sums for the entity: its segment's and its consumer's.</summary>
  public static float StandingOf(BlockEntity be) {
    var consumer =
      be as IMpEnergyConsumer
      ?? be.Behaviors.OfType<IMpEnergyConsumer>().FirstOrDefault();
    return ((be as IMpEnergySegment)?.StandingNm ?? 0f)
      + (consumer?.StandingNm ?? 0f);
  }

  /// <summary>The concrete block entities and behaviours in <paramref name="assemblies"/> that take a node's inertia,
  /// standing torque or load from a shaft run.</summary>
  public static IEnumerable<Type> Members(
    IEnumerable<System.Reflection.Assembly> assemblies
  ) =>
    assemblies
      .SelectMany(a => a.GetTypes())
      .Where(t =>
        !t.IsAbstract
        && (
          typeof(BlockEntity).IsAssignableFrom(t)
          || typeof(BlockEntityBehavior).IsAssignableFrom(t)
        )
        && (
          typeof(IMpEnergyStorage).IsAssignableFrom(t)
          || typeof(IMpEnergySegment).IsAssignableFrom(t)
          || typeof(IMpEnergyConsumer).IsAssignableFrom(t)
        )
      );

  /// <summary>The members that no kind stands for.</summary>
  public static IEnumerable<string> Unlisted(
    IEnumerable<Type> members,
    IEnumerable<MpMemberKind> kinds
  ) {
    var known = kinds.Select(k => k.Type).ToHashSet();
    return members.Where(t => !known.Contains(t)).Select(t => t.FullName!);
  }

  /// <summary>The kinds and states that declare inertia and no standing torque and are not a named store.</summary>
  public static IEnumerable<string> BareInertia(IEnumerable<MpMemberKind> kinds) {
    foreach (var kind in kinds)
      foreach (bool built in new[] { false, true }) {
        var be = kind.Make(built);
        if (InertiaOf(be) > 0f && StandingOf(be) <= 0f && kind.Store is null)
          yield return $"{kind.Name} {(built ? "built" : "unbuilt")}";
      }
  }
}

/// <summary>Every member of an "mpshaft" run in exlib and iiex, in each state it can be placed in: none declares inertia
/// without a standing torque, and a member whose drive is cut, or that was never driven, comes to rest.</summary>
public class MpCoastGuards {
  private const float Dt = 0.2f;
  private const int RestTicks = 60;
  private const float LineSpeedRadS = 5f;

  private static readonly BlockPos DriveCell = new(0, 0, 0);
  private static readonly BlockPos InputCell = new(1, 0, 0);
  private static readonly BlockPos MemberCell = new(2, 0, 0);

  private const string BreastWheelStore =
    "a shut wheel coasts to rest on its own standing torque, over I * w / StandingNm seconds";

  private const string FlywheelStore =
    "a flywheel is a store: it runs down on its journal friction over I * w / StandingNm seconds";

  private static int _ids = 41000;

  private class Cell : BlockEntity, IMpEnergyStorage {
    public virtual float Inertia => 1f;
  }

  private sealed class Drive : Cell, IMpEnergyProducer {
    public bool Driven = true;

    public override float Inertia => 50f;

    public float DriveTorque(float speed) =>
      Driven ? 2_000_000f * MathF.Max(0f, 1f - MathF.Abs(speed) / 8f) : 0f;

    public float DriveSlope(float speed) =>
      Driven && MathF.Abs(speed) < 8f ? -250_000f : 0f;
  }

  private sealed class Member : BEBehaviorNetworkMember {
    public Member(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.WEST, BlockFacing.EAST];
    }
  }

  private sealed class Lathe(bool built, float standing) : BlockEntityLathe {
    protected override MachineKind? Kind => Of(standing);

    protected override bool IsBuilt => built;
  }

  private sealed class Shaper(bool built, float standing) : BlockEntityShaper {
    protected override MachineKind? Kind => Of(standing);

    protected override bool IsBuilt => built;
  }

  private sealed class Press(bool built, float standing)
    : BlockEntityDrillingPress {
    protected override MachineKind? Kind => Of(standing);

    protected override bool IsBuilt => built;
  }

  private static MachineKind Of(float standing) =>
    new("test:tool", 10f, standing, [], []);

  private static ExConstructionStage[] Named(ExBlockDef def) =>
    [
      .. DefinitionStages
        .Of(def)
        .Select(s => new ExConstructionStage { Name = (string)s["name"]! }),
    ];

  // Marks the entity's construction paid to the end, or short of its first stage past the start.
  private static BlockEntity Plant(BlockEntity be, bool built) {
    // The shear, nail machine, breast wheel, belly helve and flywheels ask for a stage by name.
    ExConstructionStage[] stages = be switch {
      BlockEntityShear => Named(BlockShear.Definitions("iiex").First()),
      BlockEntityBellyHelve => Named(
        BlockBellyHelve.Definitions("iiex").Single()
      ),
      BlockEntityFlywheelLarge => Named(
        BlockFlywheelLarge.Definitions("iiex").First()
      ),
      BlockEntityFlywheel => Named(BlockFlywheel.Definitions("iiex").First()),
      BlockEntityBreastWheel => Named(
        BlockBreastWheel.Definitions("iiex").First()
      ),
      BlockEntityFastenerBench => Named(
        BlockFastenerBench
          .Definitions("iiex")
          .Single(d =>
            d.VariantGroups.Single(g => g.Name == "type").States[0]
            == BlockFastenerBench.NailCutter
          )
      ),
      _ => [.. Enumerable.Range(0, 7).Select(_ => new ExConstructionStage())],
    };
    var construction = new ExRightClickConstruction {
      Stages = stages,
      CurrentCompletedStage = built ? stages.Length - 1 : 0,
    };
    be.Block ??= TestBlocks.Configure(new Block(), "test:planted", 1);
    var rcc = new ExRightClickConstructable(be);
    ReflectionHelpers.SetField(rcc, "rcc", construction);
    // The other hosts here plant on a block that declares no construction, which reads built.
    if (
      be
      is BlockEntityShear
        or BlockEntityFastenerBench
        or BlockEntityRollingMill
        or BlockEntityBreastWheel
        or BlockEntityFlywheel
        or BlockEntityTakeoff
        or BlockEntityBellyHelve
    )
      be.Behaviors.Add(rcc);
    if (ReflectionHelpers.TryGetField(be, "_animator", out object? existing)) {
      object animator = existing ?? new ConstructedAnimator(be, () => "");
      ReflectionHelpers.SetField(be, "_animator", animator);
      ReflectionHelpers.SetField(animator, "_rcc", rcc);
    } else if (ReflectionHelpers.TryGetField(be, "_construction", out _))
      ReflectionHelpers.SetField(be, "_construction", rcc);
    else if (
      be
      is not (
        BlockEntityShear
        or BlockEntityFastenerBench
        or BlockEntityBreastWheel
        or BlockEntityFlywheel
        or BlockEntityTakeoff
        or BlockEntityBellyHelve
      )
    )
      ReflectionHelpers.SetField(be, "_rcc", rcc);
    return be;
  }

  private static Block Typed(
    string code,
    int id,
    params (string, string)[] v
  ) => TestBlocks.Configure(new Block(), code, id, v);

  private sealed class Host : BlockEntity;

  private static BlockEntity Hosting(
    System.Func<BlockEntity, BlockEntityBehavior> make
  ) {
    var host = new Host();
    host.Behaviors.Add(make(host));
    return host;
  }

  private static BlockEntity WithBlock(BlockEntity be, Block block) {
    be.Block = block;
    return be;
  }

  private static readonly MpMemberKind[] KindTable =
  [
    new(
      "cast-iron shaft",
      typeof(BlockEntityCastIronShaft),
      _ => new BlockEntityCastIronShaft()
    ),
    new(
      "cast-iron bevel",
      typeof(BlockEntityCastIronBevel),
      _ => new BlockEntityCastIronBevel()
    ),
    new(
      "disengaging coupling",
      typeof(BlockEntityDisengagingCoupling),
      _ => new BlockEntityDisengagingCoupling()
    ),
    new(
      "flywheel",
      typeof(BlockEntityFlywheel),
      built =>
        Plant(
          WithBlock(
            new BlockEntityFlywheel(),
            TestBlocks.Configure(
              new BlockFlywheel(),
              "iiex:mpenergy-flywheel-normal-ns",
              1,
              ("type", "flywheel"),
              ("size", "normal"),
              ("orientation", "ns")
            )
          ),
          built
        ),
      FlywheelStore
    ),
    new(
      "large flywheel",
      typeof(BlockEntityFlywheelLarge),
      built =>
        Plant(
          WithBlock(
            new BlockEntityFlywheelLarge(),
            TestBlocks.Configure(
              new BlockFlywheelLarge(),
              "iiex:mpenergy-flywheel-large-ns",
              2,
              ("type", "flywheel"),
              ("size", "large"),
              ("orientation", "ns")
            )
          ),
          built
        ),
      FlywheelStore
    ),
    new(
      "breast wheel",
      typeof(BlockEntityBreastWheel),
      built =>
        Plant(
          WithBlock(
            new BlockEntityBreastWheel(),
            TestBlocks.Configure(
              new BlockBreastWheel(),
              "iiex:breastwheel-normal-cream-n",
              3,
              ("type", "breastwheel"),
              ("size", "normal"),
              ("brick", "cream"),
              ("side", "n")
            )
          ),
          built
        ),
      BreastWheelStore
    ),
    new(
      "belly helve",
      typeof(BlockEntityBellyHelve),
      built =>
        Plant(
          WithBlock(
            new BlockEntityBellyHelve(),
            TestBlocks.Configure(
              new BlockBellyHelve(),
              "iiex:forming-bellyhelve-n",
              5,
              ("type", "bellyhelve"),
              ("orientation", "n")
            )
          ),
          built
        )
    ),
    new(
      "rolling mill",
      typeof(BlockEntityRollingMill),
      built => Plant(new BlockEntityRollingMill(), built)
    ),
    new(
      "shear",
      typeof(BlockEntityShear),
      built => Plant(new BlockEntityShear(), built)
    ),
    new(
      "nail machine",
      typeof(BlockEntityFastenerBench),
      built =>
        Plant(
          WithBlock(
            new BlockEntityFastenerBench(),
            Typed(
              "iiex:forming-nailcutter-s",
              4,
              ("type", BlockFastenerBench.NailCutter)
            )
          ),
          built
        )
    ),
    new(
      "shaft wall box",
      typeof(BlockEntityShaftWallBox),
      _ => new BlockEntityShaftWallBox()
    ),
    new(
      "takeoff behaviour",
      typeof(BEBehaviorMpTakeoff),
      _ => Hosting(be => new BEBehaviorMpTakeoff(be))
    ),
    new(
      "takeoff port",
      typeof(BEBehaviorTakeoffPort),
      _ => Hosting(be => new BEBehaviorTakeoffPort(be))
    ),
    new(
      "takeoff",
      typeof(BlockEntityTakeoff),
      built => Plant(new BlockEntityTakeoff(), built)
    ),
    new("lathe", typeof(BlockEntityLathe), built => new Lathe(built, 30f)),
    new("shaper", typeof(BlockEntityShaper), built => new Shaper(built, 21f)),
    new(
      "drilling press",
      typeof(BlockEntityDrillingPress),
      built => new Press(built, 13f)
    ),
  ];

  public static IEnumerable<object[]> Kinds() =>
    KindTable.SelectMany(k =>
      new[] { false, true }.Select(built => new object[] { k.Name, built })
    );

  private static MpMemberKind KindNamed(string name) =>
    KindTable.Single(k => k.Name == name);

  private static string Label(string name, bool built) =>
    $"{name} {(built ? "built" : "unbuilt")}";

  private sealed class Line : IDisposable {
    public readonly TestWorld World = new();
    public readonly Drive? Producer;
    public readonly BlockEntity Entity;

    public Line(BlockEntity entity, bool driven) {
      World.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
      Entity = entity;
      if (driven) {
        Producer = new Drive();
        Put(DriveCell, Producer);
      }
      Put(InputCell, new Cell());
      Put(MemberCell, entity);
    }

    private void Put(BlockPos pos, BlockEntity be) {
      be.Behaviors.RemoveAll(b => b is INetworkMember);
      be.Behaviors.Add(new Member(be) { NetworkSystem = World.Networks });
      be.Api ??= World.Api;
      int id = _ids++;
      World.Place(
        pos,
        be.Block ?? TestBlocks.Configure(new Block(), $"test:coast{id}", id),
        be
      );
      World.AddNode(pos, "mpshaft");
    }

    public MpShaftNetwork Net(BlockPos pos) =>
      (MpShaftNetwork)World.NetworkAt(pos)!;

    public float SpeedAt(BlockPos pos) {
      var store = Net(pos).Store;
      var key = store.Nodes.Keys.FirstOrDefault(k => k.Pos.Equals(pos));
      if (key.Pos is null)
        throw new InvalidOperationException(
          $"no node at {pos}: {string.Join(" ", store.Nodes.Keys)}; members {string.Join(",", Entity.Behaviors.Select(b => b.GetType().Name))}"
        );
      return store.NodeSpeed(store.IndexOf(key));
    }

    public void Tick(BlockPos pos, int times) {
      for (int i = 0; i < times; i++)
        Net(pos).OnTick(World.Accessor, Dt, World.Networks);
    }

    public void Dispose() => World.Dispose();
  }

  #region Standing torque

  [Fact]
  public void Every_member_in_exlib_and_iiex_has_a_kind() {
    var members = MpCoastLaw.Members([
      typeof(MpShaftNetwork).Assembly,
      typeof(BlockEntityCastIronShaft).Assembly,
    ]);

    var unlisted = MpCoastLaw.Unlisted(members, KindTable).ToList();

    Assert.True(unlisted.Count == 0, string.Join(" | ", unlisted));
  }

  [Theory]
  [MemberData(nameof(Kinds))]
  public void A_member_with_inertia_has_a_standing_torque(
    string name,
    bool built
  ) {
    var kind = KindNamed(name);
    var be = kind.Make(built);
    float inertia = MpCoastLaw.InertiaOf(be);
    float standing = MpCoastLaw.StandingOf(be);

    Assert.True(
      inertia <= 0f || standing > 0f || kind.Store is not null,
      $"{Label(name, built)} has inertia {inertia} and standing {standing}"
    );
  }

  // Fails when the law lets inertia with no standing torque through: this member is in the table, so only this law
  // names it.
  [Fact]
  public void The_law_names_inertia_with_no_standing_torque() {
    var bare = new MpMemberKind("bare", typeof(Cell), _ => new Cell());

    Assert.Equal(
      ["bare unbuilt", "bare built"],
      MpCoastLaw.BareInertia([bare])
    );
  }

  // Fails when a named store is held to the standing law: it coasts by design.
  [Fact]
  public void The_law_lets_a_named_store_coast() {
    var store = new MpMemberKind(
      "store",
      typeof(Cell),
      _ => new Cell(),
      "a flywheel"
    );

    Assert.Empty(MpCoastLaw.BareInertia([store]));
  }

  // Fails when discovery stops at the kinds that are listed: this type has inertia and no kind, which only the
  // discovery names.
  [Fact]
  public void The_law_names_a_member_with_no_kind() {
    var listed = new MpMemberKind(
      "shaft",
      typeof(BlockEntityCastIronShaft),
      _ => new BlockEntityCastIronShaft()
    );

    Assert.Equal(
      [typeof(Cell).FullName!],
      MpCoastLaw.Unlisted(
        [typeof(BlockEntityCastIronShaft), typeof(Cell)],
        [listed]
      )
    );
  }

  #endregion

  #region Rest

  // Fails when a cut member keeps its speed: a group with no inertia and no standing torque holds it, one with
  // inertia and none coasts for ever. A store is given its own coast time.
  [Theory]
  [MemberData(nameof(Kinds))]
  public void A_member_cut_from_its_drive_comes_to_rest(string name, bool built) {
    var kind = KindNamed(name);
    using var line = new Line(kind.Make(built), driven: true);
    line.Tick(DriveCell, 1);
    for (int i = 0; i < 4000 && line.SpeedAt(MemberCell) < LineSpeedRadS; i++)
      line.Tick(DriveCell, 1);
    float atCut = line.SpeedAt(MemberCell);
    Assert.True(
      atCut >= LineSpeedRadS,
      $"{Label(name, built)} reached {atCut} rad/s"
    );

    line.World.RemoveNode(InputCell);
    var run = line.Net(MemberCell);
    Assert.NotSame(line.Net(DriveCell), run);
    int ticks = RestTicks;
    if (kind.Store is not null) {
      float inertia = MpCoastLaw.InertiaOf(line.Entity);
      float standing = MpCoastLaw.StandingOf(line.Entity);
      ticks = (int)MathF.Ceiling(inertia * atCut / standing / Dt) + 1;
    }
    line.Tick(MemberCell, ticks);

    Assert.True(
      line.SpeedAt(MemberCell) == 0f,
      $"{Label(name, built)}: {atCut} rad/s at the cut, {line.SpeedAt(MemberCell)} after {ticks} ticks, inertia {MpCoastLaw.InertiaOf(line.Entity)}, standing {MpCoastLaw.StandingOf(line.Entity)}"
    );
  }

  // Fails when a member turns that no drive ever reached.
  [Theory]
  [MemberData(nameof(Kinds))]
  public void A_member_never_powered_never_turns(string name, bool built) {
    using var line = new Line(KindNamed(name).Make(built), driven: false);

    for (int i = 0; i < RestTicks; i++) {
      line.Tick(MemberCell, 1);
      Assert.Equal(0f, line.SpeedAt(MemberCell));
    }
  }

  #endregion
}
