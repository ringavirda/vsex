using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Structures.Machines.Lathe;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a main shaft cell draws and turns in the loaded game: the barrel and the lip, seams and key of each
/// end in the turning renderer, at the run's angle, which ends show a key, and how a lip meets a bevel's port.</summary>
[Collection(ItemViewsCollection.Name)]
public class ShaftEndsTests : IClassFixture<AxleWallWorld> {
  public ShaftEndsTests(AxleWallWorld shared) {
    this.shared = shared;
    ReflectionHelpers.SetStaticField(
      typeof(RoomRegistry),
      "blockAccessor",
      null
    );
    foreach (
      Block block in World.World.Blocks.Where(b =>
        b?.Code?.ToString().StartsWith("iiex:mpenergy-bevel") == true
      )
    )
      block.OnLoadedNative(World.Api);
  }

  private readonly AxleWallWorld shared;

  private TestWorld World => shared.World;

  private static int _row;

  /// <summary>A cell origin no other test in this class has used, far enough apart that no two builds touch.</summary>
  private static BlockPos Origin() {
    int row = System.Threading.Interlocked.Increment(ref _row);
    return new BlockPos(100 + row * 12, 100, 300);
  }

  private Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code));

  private BlockPos Set(string code, BlockPos pos) {
    World.Accessor.SetBlock(Get(code).BlockId, pos);
    return pos;
  }

  private BlockEntityCastIronShaft Shaft(BlockPos pos) =>
    (BlockEntityCastIronShaft)World.GetBlockEntity(pos)!;

  private static string ShaftCode(string orientation) =>
    $"iiex:mpenergy-shaft-main-{orientation}";

  private BlockFacing North(string orientation) =>
    ShaftEnds.NorthFace(Get(ShaftCode(orientation)));

  /// <summary>Two ns cells with the second against the first's north end, each with its ends worked out.</summary>
  private (BlockEntityCastIronShaft North, BlockEntityCastIronShaft South) Pair(
    out BlockPos pos
  ) {
    pos = Origin();
    Set(ShaftCode("ns"), pos);
    Set(ShaftCode("ns"), pos.AddCopy(North("ns")));
    BlockEntityCastIronShaft south = Shaft(pos);
    BlockEntityCastIronShaft north = Shaft(pos.AddCopy(North("ns")));
    south.RefreshEnds();
    north.RefreshEnds();
    return (south, north);
  }

  private void Fit(BlockPos pos, BlockFacing face) =>
    World
      .GetBlockEntity(pos)!
      .GetBehavior<BEBehaviorAssembled>()!
      .SetFastener(face, new ItemStack(Get(ShaftCode("ns"))));

  private sealed class HubMember : BEBehaviorFlywheelHub {
    public HubMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private sealed class RunMember : BEBehaviorTakeoffRun {
    public RunMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private static int _memberId = 9700;

  /// <summary>A footprint cell at <paramref name="pos"/> hosting the membership <paramref name="make"/> builds, on
  /// both ends of its north-south axis.</summary>
  private void Member(
    BlockPos pos,
    System.Func<BlockEntity, BEBehaviorNetworkMember> make
  ) {
    int id = System.Threading.Interlocked.Increment(ref _memberId);
    var cell = new BlockEntityStructureFiller { Principal = pos.UpCopy() };
    cell.Behaviors.Add(make(cell));
    World.Place(
      pos,
      TestBlocks.Configure(new Block(), $"iiex:shaftendsmember{id}", id),
      cell
    );
  }

  /// <summary>A shaft cell with <paramref name="neighbour"/> on its N end, its key fitted there, its ends worked out.</summary>
  private BlockEntityCastIronShaft KeyedAgainst(
    System.Action<BlockPos> neighbour
  ) {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    neighbour(pos.AddCopy(North("ns")));
    Fit(pos, North("ns"));
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();
    return cell;
  }

  private ClientTwin Stand(BlockEntityCastIronShaft server) =>
    ClientTwin.Stand(World, server)[0];

  private static BEBehaviorTurningParts Turning(ClientTwin twin) =>
    twin.Twin.GetBehavior<BEBehaviorTurningParts>()!;

  private static List<string> Drawn(ClientTwin twin) =>
    [.. Turning(twin).Parts.SelectMany(part => part.Elements)];

  private MpRunAngles Angles() => MpRunAngles.For(World.ClientApi);

  private static MpRunAnglePacket Packet(
    BlockPos anchor,
    double angle,
    float speed
  ) =>
    new() {
      X = [anchor.X],
      Y = [anchor.Y],
      Z = [anchor.Z],
      Slot = [0],
      Angle = [angle],
      Speed = [speed],
    };

  private ClientTwin RunningTwin(float ratio, float speed) {
    BlockPos pos = Origin();
    BlockPos anchor = pos.UpCopy(50);
    Set(ShaftCode("ns"), pos);
    BlockEntityCastIronShaft server = Shaft(pos);
    server
      .GetBehavior<BEBehaviorTurningParts>()!
      .SetRun(0, new NodeKey(anchor, 0), ratio);
    ClientTwin twin = Stand(server);
    Angles().Receive(Packet(anchor, 0, speed), 0);
    return twin;
  }

  private static double Theta(ClientTwin twin) =>
    Turning(twin).Instances.Single().Theta;

  #region Turning

  // Fails when the cell's angle is not the run's angle times the node's ratio.
  [Fact]
  public void A_running_line_turns_its_shaft_cells_at_line_speed() {
    ClientTwin twin = RunningTwin(-1f, 2f);

    for (int i = 1; i <= 10; i++)
      Angles().Advance(0.1f, i * 100);

    Assert.Equal(BEBehaviorTurningParts.Wrap(-2.0), Theta(twin), 3);
  }

  // Fails when a run that has gone silent keeps the speed of its last packet.
  [Fact]
  public void A_stopped_line_holds_its_shaft_cells_still() {
    ClientTwin twin = RunningTwin(1f, 2f);
    Angles().Advance(0.1f, 100);
    double held = Theta(twin);

    for (int i = 0; i < 5; i++)
      Angles().Advance(0.1f, MpRunAngles.SilenceMs + 1000 + i * 100);

    Assert.Equal(0.2, held, 3);
    Assert.Equal(held, Theta(twin), 6);
  }

  // Fails when parting a cell on a client leaves its parts turning.
  [Fact]
  public void A_sheared_cell_stands_while_its_line_runs() {
    ClientTwin twin = RunningTwin(1f, 2f);
    Assert.NotEmpty(Turning(twin).Instances);

    ((BlockEntityCastIronShaft)twin.Twin).Part();
    Angles().Advance(0.1f, 100);

    Assert.Empty(Turning(twin).Parts);
    Assert.Empty(Turning(twin).Instances);
  }

  // Fails when a client that reads a sheared tree keeps the cell's parts turning.
  [Fact]
  public void A_sheared_cell_reloaded_stays_still() {
    ClientTwin twin = RunningTwin(1f, 2f);
    Assert.NotEmpty(Turning(twin).Instances);

    ((BlockEntityCastIronShaft)twin.Server).Part();
    Assert.True(twin.Sync());
    Angles().Advance(0.1f, 100);

    Assert.Empty(Turning(twin).Parts);
    Assert.Empty(Turning(twin).Instances);
  }

  #endregion

  #region Ends

  // Fails when a joined pair shows the key on the south cell's end as well as the north cell's.
  [Fact]
  public void A_joined_pair_shows_one_key_the_north_cells() {
    var (south, north) = Pair(out BlockPos pos);
    Fit(pos, North("ns"));
    south.OnNetworkUpdate(null);
    north.OnNetworkUpdate(null);

    List<string> southDrawn = Drawn(Stand(south));
    List<string> northDrawn = Drawn(Stand(north));

    Assert.Contains("Shaft1/EndNJoint", southDrawn);
    Assert.Contains("Shaft1/KeyN", southDrawn);
    Assert.DoesNotContain("Shaft1/KeyS", southDrawn);
    Assert.Contains("Shaft1/EndSJoint", northDrawn);
    Assert.DoesNotContain("Shaft1/KeyN", northDrawn);
    Assert.DoesNotContain("Shaft1/KeyS", northDrawn);
  }

  // Fails when a joined pair shows its key before the shaft key is fitted.
  [Fact]
  public void An_unkeyed_joined_pair_shows_no_key() {
    var (south, north) = Pair(out _);

    List<string> southDrawn = Drawn(Stand(south));

    Assert.Contains("Shaft1/EndNJoint", southDrawn);
    Assert.DoesNotContain("Shaft1/KeyN", southDrawn);
    Assert.Equal(0, south.Ends);
    Assert.Equal(0, north.Ends);
  }

  // Fails when the two ends of a joint pick their lip by the same rule as one end, so both draw one half (mutant:
  // `!=` for `==` in ShaftEnds.Lip draws LipS on the N end).
  [Fact]
  public void A_joined_ns_pair_shows_complementary_halves() {
    var (south, north) = Pair(out _);

    List<string> southDrawn = Drawn(Stand(south));
    List<string> northDrawn = Drawn(Stand(north));

    Assert.Contains("Shaft1/EndNLipN", southDrawn);
    Assert.DoesNotContain("Shaft1/EndNLipS", southDrawn);
    Assert.Contains("Shaft1/EndSLipS", northDrawn);
    Assert.DoesNotContain("Shaft1/EndSLipN", northDrawn);
  }

  // Fails when NorthFace(axis) ignores the axis, so a turned cell's N end, which looks onto its axis' north face,
  // takes LipS.
  [Theory]
  [InlineData("we")]
  [InlineData("ud")]
  public void A_turned_shaft_picks_LipN_on_its_north_face_end(
    string orientation
  ) {
    BlockPos pos = Origin();
    Set(ShaftCode(orientation), pos);
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();

    List<string> drawn = Drawn(Stand(cell));

    Assert.Equal("LipN", ShaftEnds.Lip(North(orientation)));
    Assert.Contains("Shaft1/EndNLipN", drawn);
    Assert.DoesNotContain("Shaft1/EndNLipS", drawn);
    Assert.Contains("Shaft1/EndSLipS", drawn);
  }

  /// <summary>The element of <paramref name="shape"/> at the slash path <paramref name="path"/>; null when a step
  /// names no child.</summary>
  private static ShapeElement? Element(Shape shape, string path) {
    ShapeElement[] level = shape.Elements;
    ShapeElement? found = null;
    foreach (string name in path.Split('/')) {
      found = level.FirstOrDefault(el => el.Name == name);
      if (found == null)
        return null;
      level = found.Children ?? [];
    }
    return found;
  }

  // Fails when a FreeForm path names no element of shaft.json, or a subtree pattern names a leaf.
  [Fact]
  public void The_free_form_names_exist_in_the_shape() {
    Shape shape = ExMeshCache.LoadShape(
      World.ClientApi,
      ExMeshCache.ShapePathOf(Get(ShaftCode("ns")))
    )!;

    foreach (string path in BlockCastIronShaft.FreeForm) {
      bool subtree = path.EndsWith("/*");
      ShapeElement? found = Element(shape, subtree ? path[..^2] : path);
      Assert.True(found != null, $"{path} is not in shaft.json");
      Assert.True(
        !subtree || found!.Children?.Length > 0,
        $"{path} names a leaf"
      );
    }
  }

  // Fails when fitting or taking off the key does not redraw the end on the next network update.
  [Fact]
  public void A_key_fitted_or_taken_off_redraws_the_end() {
    var (south, _) = Pair(out BlockPos pos);
    Assert.Equal(0, south.Ends);

    Fit(pos, North("ns"));
    south.OnNetworkUpdate(null);
    Assert.Equal((int)EndState.Keyed, south.Ends);

    World
      .GetBlockEntity(pos)!
      .GetBehavior<BEBehaviorAssembled>()!
      .SetFastener(North("ns"), null);
    south.OnNetworkUpdate(null);
    Assert.Equal(0, south.Ends);
  }

  // Fails when an end with nothing against it is drawn keyed or bare.
  [Fact]
  public void A_free_end_shows_its_lip_and_seams_and_no_key() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();

    List<string> drawn = Drawn(Stand(cell));

    Assert.Equal(0, cell.Ends);
    Assert.Contains("Shaft1/EndNLipN", drawn);
    Assert.Contains("Shaft1/EndNJoint", drawn);
    Assert.Contains("Shaft1/EndSLipS", drawn);
    Assert.Contains("Shaft1/EndSJoint", drawn);
    Assert.DoesNotContain("Shaft1/KeyN", drawn);
    Assert.DoesNotContain("Shaft1/KeyS", drawn);
  }

  // Fails when an end against a wall box's shaft draws no lap, or its key never shows (mutant: End frees every
  // EndKind.Box).
  [Fact]
  public void An_end_beside_a_wall_box_draws_its_lap_and_key() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    Set("iiex:castiron-wallboxmain-red-ns", pos.AddCopy(North("ns")));
    BlockEntityCastIronShaft cell = Shaft(pos);
    Fit(pos, North("ns"));
    cell.RefreshEnds();

    List<string> drawn = Drawn(Stand(cell));

    Assert.Equal(EndState.Keyed, ShaftEnds.Of(cell.Ends, true));
    Assert.Contains("Shaft1/EndNLipN", drawn);
    Assert.Contains("Shaft1/EndNJoint", drawn);
    Assert.Contains("Shaft1/KeyN", drawn);
  }

  // Fails when the box draws no lip of its own, the wrong half, or a part of its wall in the turning renderer
  // (mutant: EndParts drops its Turns filter).
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void A_wall_box_turns_one_lip_half_at_each_face(string o) {
    BlockPos pos = Origin();
    Set($"iiex:castiron-wallboxmain-red-{o}", pos);
    BlockEntityCastIronShaft box = Shaft(pos);
    box.RefreshEnds();

    List<string> drawn = Drawn(Stand(box));

    BlockFacing north = North(o);
    Assert.Contains($"Shaft1/EndN{ShaftEnds.Lip(north)}", drawn);
    Assert.Contains($"Shaft1/EndS{ShaftEnds.Lip(north.Opposite)}", drawn);
    Assert.DoesNotContain($"Shaft1/EndN{ShaftEnds.Lip(north.Opposite)}", drawn);
    Assert.All(drawn, path => Assert.StartsWith("Shaft1/", path));
  }

  // Fails when the box takes no new ends once a shaft is set against it (mutant: an empty OnNeighbourBlockChange).
  [Fact]
  public void A_wall_box_redraws_its_ends_on_a_neighbour_change() {
    BlockPos pos = Origin();
    Set("iiex:castiron-wallboxmain-red-ns", pos);
    BlockEntityCastIronShaft box = Shaft(pos);
    box.RefreshEnds();
    BlockPos beside = Set(ShaftCode("ns"), pos.AddCopy(North("ns")));
    Fit(pos, North("ns"));

    World
      .Accessor.GetBlock(pos)
      .OnNeighbourBlockChange(World.World, pos, beside);

    Assert.Equal(EndState.Keyed, ShaftEnds.Of(box.Ends, true));
  }

  // Fails when the box's shaft and the shaft cell against it turn in different senses, so their lips drift apart.
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void A_wall_box_and_its_shaft_turn_in_phase(string o) {
    BlockPos pos = Origin();
    Set($"iiex:castiron-wallboxmain-red-{o}", pos);
    BlockPos beside = Set(ShaftCode(o), pos.AddCopy(North(o)));
    BlockEntityCastIronShaft box = Shaft(pos);
    BlockEntityCastIronShaft cell = Shaft(beside);
    box.RefreshEnds();
    cell.RefreshEnds();
    TurningPart boxPart = Turning(Stand(box)).Parts.Single();
    TurningPart cellPart = Turning(Stand(cell)).Parts.Single();

    float[] Turned(Block block, TurningPart part, bool isBox) {
      var turn = new Vec3f(
        block.Shape.rotateX,
        block.Shape.rotateY,
        block.Shape.rotateZ
      );
      float[] still = BEBehaviorTurningParts.Compose(
        new Vec3f(0f, 0f, 0f),
        turn,
        part,
        0.0
      );
      float[] turned = BEBehaviorTurningParts.Compose(
        new Vec3f(0f, 0f, 0f),
        turn,
        part,
        0.7 * part.Sign
      );
      // The point of the key's side, in the shape's frame before any element rotation of its own.
      float[] at = [0.5f, 0.7f, 0.5f, 1f];
      if (isBox && o == "ud")
        at = [0.5f, 0.5f, 0.7f, 1f];
      float[] from = Mat4f.MulWithVec4(still, at);
      float[] to = Mat4f.MulWithVec4(turned, at);
      return [from[0], from[1], from[2], to[0], to[1], to[2]];
    }

    float[] a = Turned(box.Block, boxPart, true);
    float[] b = Turned(cell.Block, cellPart, false);
    int axis =
      North(o).Axis == EnumAxis.X ? 0
      : North(o).Axis == EnumAxis.Y ? 1
      : 2;
    for (int i = 0; i < 6; i++)
      if (i % 3 != axis)
        Assert.Equal(b[i], a[i], 0.001f);
  }

  // Fails when a wall box's brick side is taken for its shaft (mutant: OnShaft true for any wall box).
  [Fact]
  public void An_end_against_the_brick_side_of_a_wall_box_is_free() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    Set("iiex:castiron-wallboxmain-red-we", pos.AddCopy(North("ns")));
    BlockEntityCastIronShaft cell = Shaft(pos);
    Fit(pos, North("ns"));
    cell.RefreshEnds();

    Assert.Equal(EndState.Free, ShaftEnds.Of(cell.Ends, true));
  }

  // Fails when a bevel against the end is taken for a housing, so the end shows no lip, or for a free end, so its
  // fitted key does not show.
  [Fact]
  public void An_end_beside_a_bevel_shows_a_lip() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    Set("iiex:mpenergy-bevel-ns", pos.AddCopy(North("ns")));
    BlockEntityCastIronShaft cell = Shaft(pos);
    Fit(pos, North("ns"));
    cell.RefreshEnds();

    List<string> drawn = Drawn(Stand(cell));

    Assert.Equal(EndState.Keyed, ShaftEnds.Of(cell.Ends, true));
    Assert.Contains("Shaft1/EndNLipN", drawn);
    Assert.DoesNotContain("Shaft1/EndNLipS", drawn);
    Assert.Contains("Shaft1/EndNJoint", drawn);
    Assert.Contains("Shaft1/KeyN", drawn);
    Assert.Contains("Shaft1/EndSLipS", drawn);
  }

  // Fails when the coupling's port is taken for a housing (no lap) or for a free end (no key once keyed).
  [Fact]
  public void An_end_on_the_coupling_shows_its_lap_and_once_keyed_its_key() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    Set("iiex:mpenergy-disengagingcoupling-n-drawn", pos.AddCopy(North("ns")));
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();
    List<string> unkeyed = Drawn(Stand(cell));

    Fit(pos, North("ns"));
    cell.RefreshEnds();
    List<string> keyed = Drawn(Stand(cell));

    Assert.Contains("Shaft1/EndNJoint", unkeyed);
    Assert.DoesNotContain("Shaft1/KeyN", unkeyed);
    Assert.Contains("Shaft1/EndNJoint", keyed);
    Assert.Contains("Shaft1/KeyN", keyed);
    Assert.Equal(EndState.Keyed, ShaftEnds.Of(cell.Ends, true));
  }

  // Fails when a flywheel's axle end is taken for a housing (no lap) or for a free end (no key once keyed). The
  // normal and the large wheel host the same hub membership on their axle cells.
  [Fact]
  public void An_end_on_a_flywheel_axle_shows_its_lap_and_once_keyed_its_key() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    BlockFacing south = North("ns").Opposite;
    Member(pos.AddCopy(south), be => new HubMember(be));
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();
    List<string> unkeyed = Drawn(Stand(cell));

    Fit(pos, south);
    cell.RefreshEnds();
    List<string> keyed = Drawn(Stand(cell));

    Assert.Contains("Shaft1/EndSJoint", unkeyed);
    Assert.DoesNotContain("Shaft1/KeyS", unkeyed);
    Assert.Contains("Shaft1/EndSJoint", keyed);
    Assert.Contains("Shaft1/KeyS", keyed);
    Assert.Equal(EndState.Keyed, ShaftEnds.Of(cell.Ends, false));
  }

  // Fails when a sheared cell stops refreshing its ends (mutant: `|| Sheared` back in RefreshEnds' guard).
  [Fact]
  public void A_sheared_cell_shows_a_key_fitted_after_it_sheared() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    Set("iiex:mpenergy-disengagingcoupling-n-drawn", pos.AddCopy(North("ns")));
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();
    cell.Part();
    byte before = cell.Ends;

    Fit(pos, North("ns"));
    cell.RefreshEnds();

    Assert.True(cell.Sheared);
    Assert.NotEqual(before, cell.Ends);
    Assert.Equal(EndState.Keyed, ShaftEnds.Of(cell.Ends, true));
  }

  // Fails when the crossing test is dropped, so a take-off's iron cell against the S end counts as a free end.
  [Fact]
  public void An_end_on_a_takeoff_port_shows_its_own_key() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    BlockFacing south = North("ns").Opposite;
    Member(pos.AddCopy(south), be => new RunMember(be));
    Fit(pos, south);
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();

    List<string> drawn = Drawn(Stand(cell));

    Assert.Equal(EndState.Keyed, ShaftEnds.Of(cell.Ends, false));
    Assert.Contains("Shaft1/EndSJoint", drawn);
    Assert.Contains("Shaft1/KeyS", drawn);
    Assert.DoesNotContain("Shaft1/KeyN", drawn);
  }

  // Fails when a neighbour placed or broken is not seen until something else refreshes the cell.
  [Fact]
  public void A_neighbour_placed_then_broken_redraws_the_end() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    Set(ShaftCode("ns"), pos.AddCopy(North("ns").Opposite));
    BlockPos beside = pos.AddCopy(North("ns"));
    Block shaft = Get(ShaftCode("ns"));
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();
    Assert.Equal(EndState.Free, ShaftEnds.Of(cell.Ends, true));

    Set("iiex:castiron-wallboxmain-red-ns", beside);
    shaft.OnNeighbourBlockChange(World.World, pos, beside);
    Assert.Equal(EndState.Free, ShaftEnds.Of(cell.Ends, true));

    World.Accessor.SetBlock(0, beside);
    shaft.OnNeighbourBlockChange(World.World, pos, beside);
    Assert.Equal(EndState.Free, ShaftEnds.Of(cell.Ends, true));
  }

  // Fails when a port that appears beside a free end is not seen on the next network update.
  [Fact]
  public void A_port_completed_beside_a_free_end_shows_its_key() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    Fit(pos, North("ns"));
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();
    Assert.Equal(EndState.Free, ShaftEnds.Of(cell.Ends, true));

    Member(pos.AddCopy(North("ns")), be => new HubMember(be));
    cell.OnNetworkUpdate(null);

    Assert.Equal(EndState.Keyed, ShaftEnds.Of(cell.Ends, true));
    Assert.Contains("Shaft1/KeyN", Drawn(Stand(cell)));
  }

  // Fails when a client that reads the cell's tree does not take its ends from it, and again when a later change is
  // not read on the next sync.
  [Fact]
  public void A_reloaded_cell_keeps_its_ends() {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    Set("iiex:castiron-wallboxmain-red-ns", pos.AddCopy(North("ns")));
    Set(ShaftCode("ns"), pos.AddCopy(North("ns").Opposite));
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();
    ClientTwin twin = Stand(cell);
    var onTwin = (BlockEntityCastIronShaft)twin.Twin;

    Assert.Equal(cell.Ends, onTwin.Ends);
    Assert.Equal(EndState.Free, ShaftEnds.Of(onTwin.Ends, true));

    World.Accessor.SetBlock(0, pos.AddCopy(North("ns")));
    cell.RefreshEnds();
    Assert.True(twin.Sync());

    Assert.Equal(EndState.Free, ShaftEnds.Of(cell.Ends, true));
    Assert.Equal(cell.Ends, onTwin.Ends);
    Assert.Contains("Shaft1/EndNJoint", Drawn(twin));
  }

  private int Still(ClientTwin twin) {
    var meshes = new List<MeshData>();
    var pool = Substitute.For<ITerrainMeshPool>();
    pool.When(p => p.AddMeshData(Arg.Any<MeshData>(), Arg.Any<int>()))
      .Do(call => meshes.Add(call.Arg<MeshData>()));
    var capi = (ICoreClientAPI)twin.Twin.Api;
    twin.Twin.OnTesselation(pool, capi.Tesselator);
    return meshes.Sum(mesh => mesh.VerticesCount);
  }

  // Fails when a sheared cell tesselates its whole shape into the chunk, so its keys show whatever its ends hold.
  [Fact]
  public void A_sheared_cell_draws_its_ends_static() {
    World.ClientTesselates = true;
    try {
      BlockPos pos = Origin();
      Set(ShaftCode("ns"), pos);
      Set(ShaftCode("ns"), pos.AddCopy(North("ns")));
      BlockEntityCastIronShaft cell = Shaft(pos);
      cell.RefreshEnds();
      cell.Part();
      ClientTwin free = Stand(cell);
      ClientTwin north = ClientTwin.Stand(World, cell)[0];
      ReflectionHelpers.SetField(
        north.Twin,
        "_ends",
        (byte)(int)EndState.Keyed
      );
      ClientTwin both = ClientTwin.Stand(World, cell)[0];
      ReflectionHelpers.SetField(
        both.Twin,
        "_ends",
        (byte)((int)EndState.Keyed + 3 * (int)EndState.Keyed)
      );

      int none = Still(free);
      int keyN = Still(north);
      int keyNS = Still(both);

      Assert.True(none > 0, "a sheared cell draws its barrel");
      Assert.True(keyN > none, "KeyN is in the chunk mesh");
      Assert.True(keyNS > keyN, "KeyS is in the chunk mesh only when held");
    } finally {
      World.ClientTesselates = false;
    }
  }

  // Fails when NorthFace names a face other than the one the shape's KeyN group sits on once the renderer turns the
  // shape by the block's rotation.
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void The_north_end_is_the_face_KeyN_sits_on(string orientation) {
    Block block = Get(ShaftCode(orientation));
    Shape shape = ExMeshCache.LoadShape(
      World.ClientApi,
      ExMeshCache.ShapePathOf(block)
    )!;
    ShapeElement barrel = shape.Elements.Single(el => el.Name == "Shaft1");
    ShapeElement group = barrel.Children.Single(el => el.Name == "KeyN");
    ShapeElement key = group.Children.Single(el => el.Name == "Key");
    double[] centre =
    [
      .. Enumerable
        .Range(0, 3)
        .Select(i =>
          barrel.From[i] + group.From[i] + (key.From[i] + key.To[i]) / 2
        ),
    ];

    float[] m = BEBehaviorTurningParts.Compose(
      new Vec3f(0f, 0f, 0f),
      new Vec3f(block.Shape.rotateX, block.Shape.rotateY, block.Shape.rotateZ),
      new TurningPart(["Shaft1/KeyN"]),
      0.0
    );
    float x = (float)centre[0] / 16f;
    float y = (float)centre[1] / 16f;
    float z = (float)centre[2] / 16f;
    BlockFacing seen = BlockFacing.FromVector(
      m[0] * x + m[4] * y + m[8] * z + m[12] - 0.5f,
      m[1] * x + m[5] * y + m[9] * z + m[13] - 0.5f,
      m[2] * x + m[6] * y + m[10] * z + m[14] - 0.5f
    );

    Assert.Equal(seen, ShaftEnds.NorthFace(block));
  }

  #endregion

  #region Bevel ports

  /// <summary>The unturned leaves of <paramref name="shape"/> whose name or a parent's holds <paramref name="mark"/>, in
  /// voxels of the shape's frame.</summary>
  private static List<(string Name, float[] From, float[] To)> LipLeaves(
    Shape shape,
    string mark = "Lip"
  ) {
    var leaves = new List<(string, float[], float[])>();
    void Walk(ShapeElement[]? level, float[] offset, bool inLip) {
      foreach (ShapeElement el in level ?? []) {
        float[] from =
        [
          .. Enumerable.Range(0, 3).Select(i => offset[i] + (float)el.From[i]),
        ];
        float[] to =
        [
          .. Enumerable.Range(0, 3).Select(i => offset[i] + (float)el.To[i]),
        ];
        bool lip = inLip || el.Name.Contains(mark);
        if (el.Children is { Length: > 0 })
          Walk(el.Children, from, lip);
        else if (
          lip
          && el.RotationX == 0
          && el.RotationY == 0
          && el.RotationZ == 0
        )
          leaves.Add((el.Name, from, to));
      }
    }
    Walk(shape.Elements, [0f, 0f, 0f], false);
    return leaves;
  }

  private static float[] Corners(float[] from, float[] to) =>
    [
      .. Enumerable
        .Range(0, 8)
        .SelectMany(c =>
          new[]
          {
            (c & 1) == 0 ? from[0] : to[0],
            (c & 2) == 0 ? from[1] : to[1],
            (c & 4) == 0 ? from[2] : to[2],
          }
        ),
    ];

  private static (float[] Min, float[] Max) Bounds(float[] xyz) {
    float[] min = [float.MaxValue, float.MaxValue, float.MaxValue];
    float[] max = [float.MinValue, float.MinValue, float.MinValue];
    for (int i = 0; i < xyz.Length; i++) {
      min[i % 3] = System.Math.Min(min[i % 3], xyz[i]);
      max[i % 3] = System.Math.Max(max[i % 3], xyz[i]);
    }
    return (min, max);
  }

  /// <summary>The lip boxes <paramref name="cell"/> draws, or the boxes <paramref name="mark"/> picks as
  /// <see cref="LipLeaves"/> does, in voxels of the frame of the cell at <paramref name="frame"/>, turned as the
  /// turning renderer turns them.</summary>
  private List<(string Name, float[] Min, float[] Max)> CellLips(
    BlockEntityCastIronShaft cell,
    BlockPos frame,
    string mark = "Lip"
  ) {
    Block block = cell.Block;
    Shape shape = ExShapeElements.Pruned(
      ExMeshCache.LoadShape(World.ClientApi, ExMeshCache.ShapePathOf(block))!,
      ShaftEnds.Paths(World.ClientApi, block, cell.Ends)
    );
    float[] m = BEBehaviorTurningParts.Compose(
      new Vec3f(0f, 0f, 0f),
      new Vec3f(block.Shape.rotateX, block.Shape.rotateY, block.Shape.rotateZ),
      new TurningPart(["*"]),
      0.0
    );
    int[] offset =
    [
      cell.Pos.X - frame.X,
      cell.Pos.Y - frame.Y,
      cell.Pos.Z - frame.Z,
    ];
    var boxes = new List<(string, float[], float[])>();
    foreach ((string name, float[] from, float[] to) in LipLeaves(shape, mark)) {
      float[] xyz = Corners(from, to);
      for (int v = 0; v < 8; v++) {
        float x = xyz[v * 3] / 16f;
        float y = xyz[v * 3 + 1] / 16f;
        float z = xyz[v * 3 + 2] / 16f;
        for (int i = 0; i < 3; i++)
          xyz[v * 3 + i] =
            16f
            * (m[i] * x + m[4 + i] * y + m[8 + i] * z + m[12 + i] + offset[i]);
      }
      (float[] min, float[] max) = Bounds(xyz);
      boxes.Add((name, min, max));
    }
    return boxes;
  }

  /// <summary>The lip boxes the bevel at <paramref name="pos"/> draws, in voxels of its own frame, each part turned
  /// through a mesh as the junction's tesselation turns it.</summary>
  private List<(string Name, float[] Min, float[] Max)> BevelLips(
    BlockPos pos,
    string orientation
  ) {
    Shape shape = ExMeshCache.LoadShape(
      World.ClientApi,
      ExMeshCache.ShapePathOf(Get($"iiex:mpenergy-bevel-{orientation}"))
    )!;
    var junction = (BlockEntityCastIronBevel)World.GetBlockEntity(pos)!;
    BevelPlan plan = BevelJunction.Plan(
      World.Accessor,
      pos,
      orientation,
      junction.ThroughEnd,
      junction.BranchGears
    );
    var boxes = new List<(string, float[], float[])>();
    foreach (BevelPart part in BevelJunction.Parts(plan, orientation, false)) {
      Shape kept = ExShapeElements.Without(
        ExShapeElements.Pruned(shape, part.Keep),
        part.Drop
      );
      Vec3f turn = EnergyMeshes.GearRotation(part.Face!);
      foreach ((string name, float[] from, float[] to) in LipLeaves(kept)) {
        var mesh = new MeshData(false) {
          xyz = [.. Corners(from, to).Select(c => c / 16f)],
          VerticesCount = 8,
        };
        mesh.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), turn.X, turn.Y, turn.Z);
        (float[] min, float[] max) = Bounds([
          .. mesh.xyz.Take(24).Select(c => c * 16f),
        ]);
        boxes.Add((name, min, max));
      }
    }
    return boxes;
  }

  private static float Overlap(
    float[] aMin,
    float[] aMax,
    float[] bMin,
    float[] bMax
  ) {
    float volume = 1f;
    for (int i = 0; i < 3; i++)
      volume *= System.Math.Max(
        0f,
        System.Math.Min(aMax[i], bMax[i]) - System.Math.Max(aMin[i], bMin[i])
      );
    return volume;
  }

  // Fails when a bevel port and the shaft end against it draw the same lip half, either draws none, or their holes do
  // not line up, on every face of each orientation.
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void A_bevel_port_and_its_shaft_end_draw_the_two_halves(
    string orientation
  ) {
    var misses = new List<string>();
    foreach (BlockFacing face in BlockFacing.ALLFACES) {
      BlockPos pos = Origin();
      Set($"iiex:mpenergy-bevel-{orientation}", pos);
      var junction = (BlockEntityCastIronBevel)World.GetBlockEntity(pos)!;
      EnumAxis main = BevelJunction.AxisOf(orientation);
      if (face.Axis != main) {
        junction.SetThroughEnd(BevelJunction.Positive(main));
        junction.SetBranchGear(face, true);
      }
      string shaftOrientation = face.Axis switch {
        EnumAxis.X => "we",
        EnumAxis.Y => "ud",
        _ => "ns",
      };
      BlockPos beside = Set(ShaftCode(shaftOrientation), pos.AddCopy(face));
      BlockEntityCastIronShaft cell = Shaft(beside);
      cell.RefreshEnds();

      int axis = face.Axis switch {
        EnumAxis.X => 0,
        EnumAxis.Y => 1,
        _ => 2,
      };
      float plane = face.Normali[axis] > 0 ? 16f : 0f;
      bool AtJoint((string Name, float[] Min, float[] Max) box) =>
        System.Math.Abs((box.Min[axis] + box.Max[axis]) / 2f - plane) < 3.5f;
      var shaft = CellLips(cell, pos).Where(AtJoint).ToList();
      var bevel = BevelLips(pos, orientation).Where(AtJoint).ToList();

      float overlap = shaft.Sum(a =>
        bevel.Sum(b => Overlap(a.Min, a.Max, b.Min, b.Max))
      );
      (float, float) Holes(List<(string Name, float[] Min, float[] Max)> boxes) {
        var holes = boxes.Where(b => b.Name.Contains("Hole")).ToList();
        return holes.Count == 0
          ? (float.NaN, float.NaN)
          : (holes.Min(b => b.Min[axis]), holes.Max(b => b.Max[axis]));
      }
      (float shaftLow, float shaftHigh) = Holes(shaft);
      (float bevelLow, float bevelHigh) = Holes(bevel);

      if (ShaftEnds.Kind(World.Accessor, beside, face.Opposite) != EndKind.Port)
        misses.Add($"{face.Code}: the shaft end is not a port");
      else if (shaft.Count == 0 || bevel.Count == 0)
        misses.Add(
          $"{face.Code}: shaft {shaft.Count} and bevel {bevel.Count} lip leaves"
        );
      else if (overlap > 1f)
        misses.Add(
          $"{face.Code}: the halves overlap by {overlap:0.##} cubic voxels"
        );
      else if (
        !(System.Math.Abs(shaftLow - bevelLow) < 0.05f)
        || !(System.Math.Abs(shaftHigh - bevelHigh) < 0.05f)
      )
        misses.Add(
          $"{face.Code}: holes at {shaftLow:0.##}..{shaftHigh:0.##} on the shaft, {bevelLow:0.##}..{bevelHigh:0.##} on the bevel"
        );
    }

    Assert.True(misses.Count == 0, string.Join("; ", misses));
  }

  #endregion

  #region Flush ports

  // Fails when End never reads the port's flush flag, or reads it off any port membership: only an end against a
  // flush port draws its barrel short and its lip, seam and key out of FlushS.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_end_on_a_flush_port_draws_its_flush_barrel_and_end(bool flush) {
    BlockPos pos = Origin();
    Set(ShaftCode("ns"), pos);
    BlockFacing south = North("ns").Opposite;
    Member(pos.AddCopy(south), be => new RunMember(be) { FlushPort = flush });
    Fit(pos, south);
    BlockEntityCastIronShaft cell = Shaft(pos);
    cell.RefreshEnds();

    List<string> drawn = Drawn(Stand(cell));

    Assert.Equal(EndState.Keyed, ShaftEnds.Of(cell.Ends, false));
    Assert.Equal(flush, ShaftEnds.Flush(cell.Ends, false));
    Assert.False(ShaftEnds.Flush(cell.Ends, true));
    Assert.Contains("Shaft1/EndNLipN", drawn);
    string[] flushed =
    [
      "Shaft1/BarrelS",
      "Shaft1/FlushS/EndSLipS",
      "Shaft1/FlushS/EndSJoint",
      "Shaft1/FlushS/KeyS",
    ];
    string[] whole =
    [
      "Shaft1/Core",
      "Shaft1/Shaft2",
      "Shaft1/EndSLipS",
      "Shaft1/EndSJoint",
      "Shaft1/KeyS",
    ];
    foreach (string path in flush ? flushed : whole)
      Assert.Contains(path, drawn);
    foreach (string path in flush ? whole : flushed)
      Assert.DoesNotContain(path, drawn);
  }

  // Fails when a group Paths names is missing from any of the six shaft shapes, for any ends byte: both states of
  // each end and both flush bits.
  [Fact]
  public void Every_path_of_every_ends_byte_is_in_each_shaft_shape() {
    Block[] shafts =
    [
      .. World.World.Blocks.Where(b =>
        b is BlockShaftWallBox
        || b is BlockCastIronShaft
          && b.Code.ToString().StartsWith("iiex:mpenergy-shaft")
      ),
    ];
    Assert.Equal(
      8,
      shafts.Select(b => b.Shape.Base.ToString()).Distinct().Count()
    );
    byte[] flushBits =
    [
      0,
      ShaftEnds.FlushNBit,
      ShaftEnds.FlushSBit,
      ShaftEnds.FlushNBit | ShaftEnds.FlushSBit,
    ];

    var misses = new List<string>();
    foreach (Block block in shafts) {
      Shape shape = ExMeshCache.LoadShape(
        World.ClientApi,
        ExMeshCache.ShapePathOf(block)
      )!;
      // A line gear shaft draws seams, not lips, at an end against no flush port.
      bool lipless = Element(shape, "Shaft1/EndNJoint") == null;
      for (int ends = 0; ends < 9; ends++)
        foreach (byte bits in flushBits)
          foreach (
            string path in ShaftEnds.Paths(
              World.ClientApi,
              block,
              (byte)(ends + bits)
            )
          )
            if (
              Element(shape, path) == null
              && !(lipless && path.StartsWith("Shaft1/End"))
            )
              misses.Add($"{block.Shape.Base} {ends + bits}: {path}");
    }

    Assert.True(misses.Count == 0, string.Join("; ", misses.Distinct()));
  }

  /// <summary>The unturned lip boxes the port <paramref name="block"/> draws at its rest pose without the groups
  /// <paramref name="hidden"/> names, in voxels of its principal's cell, turned by the block's shape
  /// rotation.</summary>
  private List<(string Name, float[] Min, float[] Max)> MachineLips(
    Block block,
    string[] hidden
  ) {
    Shape shape = ExMeshCache.LoadShape(
      World.ClientApi,
      ExMeshCache.ShapePathOf(block)
    )!;
    var boxes = new List<(string, float[], float[])>();
    void Walk(ShapeElement[]? level, float[] parent, bool inLip) {
      foreach (ShapeElement el in level ?? []) {
        if (hidden.Contains(el.Name))
          continue;
        float[] m = Mat4f.Mul(
          Mat4f.Create(),
          parent,
          el.GetLocalTransformMatrix(0)
        );
        bool lip =
          inLip || (el.Name.StartsWith("Coupling") && el.Name.Contains("Lip"));
        if (el.Children is { Length: > 0 })
          Walk(el.Children, m, lip);
        else if (
          lip
          && el.RotationX % 90 == 0
          && el.RotationY % 90 == 0
          && el.RotationZ % 90 == 0
        ) {
          float[] size =
          [
            .. Enumerable
              .Range(0, 3)
              .Select(i => (float)(el.To[i] - el.From[i]) / 16f),
          ];
          float[] xyz = Corners([0f, 0f, 0f], size);
          for (int v = 0; v < 24; v += 3) {
            float[] at = Mat4f.MulWithVec4(
              m,
              [xyz[v], xyz[v + 1], xyz[v + 2], 1f]
            );
            for (int i = 0; i < 3; i++)
              xyz[v + i] = 16f * at[i];
          }
          (float[] min, float[] max) = Bounds(xyz);
          boxes.Add((el.Name, min, max));
        }
      }
    }
    float[] turn = Mat4f.Create();
    Mat4f.Translate(turn, turn, 0.5f, 0.5f, 0.5f);
    Mat4f.RotateY(turn, turn, block.Shape.rotateY * GameMath.DEG2RAD);
    Mat4f.Translate(turn, turn, -0.5f, -0.5f, -0.5f);
    Walk(shape.Elements, turn, false);
    return boxes;
  }

  // Fails when a port's flushPort disagrees with its drawn lip, so the halves lie 3 voxels apart (mutants: flushPort
  // set on the take-off's and the wheels' port, dropped from the lathe's).
  [Theory]
  [InlineData("forming-lathe", "n")]
  [InlineData("forming-lathe", "e")]
  [InlineData("forming-lathe", "s")]
  [InlineData("forming-lathe", "w")]
  [InlineData("forming-lathemirror", "n")]
  [InlineData("forming-lathemirror", "e")]
  [InlineData("forming-lathemirror", "s")]
  [InlineData("forming-lathemirror", "w")]
  [InlineData("mpenergy-takeoff", "n")]
  [InlineData("mpenergy-takeoff", "e")]
  [InlineData("mpenergy-takeoff", "s")]
  [InlineData("mpenergy-takeoff", "w")]
  [InlineData("mpenergy-breastwheel-large-red", "n")]
  [InlineData("mpenergy-breastwheel-large-red", "e")]
  [InlineData("mpenergy-breastwheel-large-red", "s")]
  [InlineData("mpenergy-breastwheel-large-red", "w")]
  [InlineData("mpenergy-breastwheel-normal-red", "n")]
  [InlineData("mpenergy-breastwheel-normal-red", "e")]
  [InlineData("mpenergy-breastwheel-normal-red", "s")]
  [InlineData("mpenergy-breastwheel-normal-red", "w")]
  public void A_shaft_end_meets_the_lip_of_the_port_it_stands_at(
    string machine,
    string side
  ) {
    Block block = Get($"iiex:{machine}-{side}");
    BlockPos principal = Origin();
    (BlockPos portCell, FillerBehavior hosted) = StructureFillers
      .FootprintCells(
        (IFillerHost)block,
        principal,
        ((BlockFilledMegastructure)block).StructureAngle
      )
      .SelectMany(c => (c.Behaviors ?? []).Select(b => (c.Pos, b)))
      .Single(c => c.b.Properties?["networkType"].AsString() == "mpshaft");
    BlockFacing outward = hosted.ConnectorFace!;
    bool through = hosted.Properties!["passThrough"].AsBool(false);
    string[] hidden = block switch {
      BlockLathe => [BlockLathe.HiddenPortLip(block)],
      BlockTakeoff => BlockTakeoff.HiddenLips(block),
      _ => BlockBreastWheel.HiddenLips(block, World.World)!,
    };
    var machineLips = MachineLips(block, hidden);
    Member(
      portCell,
      be => new RunMember(be) {
        FlushPort = hosted.Properties["flushPort"].AsBool(false),
        Connectors = [outward, outward.Opposite],
      }
    );

    foreach (
      BlockFacing face in through
        ? [outward, outward.Opposite]
        : new[] { outward }
    ) {
      int axis = face.Axis == EnumAxis.X ? 0 : 2;
      BlockPos beside = Set(
        ShaftCode(axis == 0 ? "we" : "ns"),
        portCell.AddCopy(face)
      );
      BlockEntityCastIronShaft cell = Shaft(beside);
      cell.RefreshEnds();
      int offset =
        16 * (axis == 0 ? portCell.X - principal.X : portCell.Z - principal.Z);
      float plane = offset + (face.Normali[axis] > 0 ? 16f : 0f);
      bool AtPort((string Name, float[] Min, float[] Max) box) =>
        System.Math.Abs((box.Min[axis] + box.Max[axis]) / 2f - plane) < 6.5f;
      var port = machineLips.Where(AtPort).ToList();
      var shaft = CellLips(cell, principal).Where(AtPort).ToList();

      Assert.Equal(
        EndKind.Port,
        ShaftEnds.Kind(World.Accessor, beside, face.Opposite)
      );
      Assert.NotEmpty(port);
      Assert.NotEmpty(shaft);
      Assert.True(
        shaft.Sum(a => port.Sum(b => Overlap(a.Min, a.Max, b.Min, b.Max))) < 1f
      );
      Assert.True(Touch(CellLips(cell, principal, ""), machineLips));
      foreach (string part in new[] { "Hole", "Side", "Cross" }) {
        var portPart = port.Where(b => b.Name.Contains(part)).ToList();
        var shaftPart = shaft.Where(b => b.Name.Contains(part)).ToList();
        Assert.Equal(
          portPart.Min(b => b.Min[axis]),
          shaftPart.Min(b => b.Min[axis]),
          0.05f
        );
        Assert.Equal(
          portPart.Max(b => b.Max[axis]),
          shaftPart.Max(b => b.Max[axis]),
          0.05f
        );
      }
    }
  }

  #region Drawn joints

  /// <summary>Whether any box of <paramref name="a"/> meets or overlaps one of <paramref name="b"/>, to 0.05 voxel.</summary>
  private static bool Touch(
    List<(string Name, float[] Min, float[] Max)> a,
    List<(string Name, float[] Min, float[] Max)> b
  ) =>
    a.Any(x =>
      b.Any(y =>
        Enumerable
          .Range(0, 3)
          .All(i =>
            x.Min[i] - y.Max[i] <= 0.05f && y.Min[i] - x.Max[i] <= 0.05f
          )
      )
    );

  private static float LipOverlap(
    List<(string Name, float[] Min, float[] Max)> a,
    List<(string Name, float[] Min, float[] Max)> b
  ) =>
    a.Where(x => x.Name.Contains("Lip"))
      .Sum(x =>
        b.Where(y => y.Name.Contains("Lip"))
          .Sum(y => Overlap(x.Min, x.Max, y.Min, y.Max))
      );

  private static string OrientationOf(EnumAxis axis) =>
    axis switch {
      EnumAxis.X => "we",
      EnumAxis.Y => "ud",
      _ => "ns",
    };

  /// <summary>The turning boxes the wall box at <paramref name="pos"/> draws with its ends worked out, in voxels of
  /// <paramref name="frame"/>.</summary>
  private List<(string Name, float[] Min, float[] Max)> BoxBoxes(
    BlockPos pos,
    BlockPos frame
  ) {
    BlockEntityCastIronShaft box = Shaft(pos);
    box.RefreshEnds();
    Block block = box.Block;
    string[] turning =
    [
      .. ShaftEnds
        .Paths(World.ClientApi, block, box.Ends)
        .Where(p => p.StartsWith("Shaft1/")),
    ];
    Shape shape = ExShapeElements.Pruned(
      ExMeshCache.LoadShape(World.ClientApi, ExMeshCache.ShapePathOf(block))!,
      turning
    );
    ShapeElement shaft = shape.Elements.Single(e => e.Name == "Shaft1");
    var boxes = new List<(string, float[], float[])>();
    float[] m = BEBehaviorTurningParts.Compose(
      new Vec3f(0f, 0f, 0f),
      new Vec3f(block.Shape.rotateX, block.Shape.rotateY, block.Shape.rotateZ),
      new TurningPart(["*"]),
      0.0
    );
    if (shaft.RotationX != 0)
      Mat4f.Mul(
        m,
        m,
        BEBehaviorTurningParts.Compose(
          new Vec3f(0f, 0f, 0f),
          new Vec3f((float)shaft.RotationX, 0f, 0f),
          new TurningPart(["*"]),
          0.0
        )
      );
    foreach ((string name, float[] from, float[] to) in LipLeaves(shape, "")) {
      float[] xyz = Corners(from, to);
      for (int v = 0; v < 24; v += 3) {
        float[] at = Mat4f.MulWithVec4(
          m,
          [xyz[v] / 16f, xyz[v + 1] / 16f, xyz[v + 2] / 16f, 1f]
        );
        for (int i = 0; i < 3; i++)
          xyz[v + i] = 16f * at[i];
      }
      (float[] min, float[] max) = Bounds(xyz);
      boxes.Add((name, min, max));
    }
    return Moved(boxes, pos, frame);
  }

  private static List<(string Name, float[] Min, float[] Max)> Moved(
    List<(string Name, float[] Min, float[] Max)> boxes,
    BlockPos from,
    BlockPos frame
  ) {
    int[] by = [from.X - frame.X, from.Y - frame.Y, from.Z - frame.Z];
    return
    [
      .. boxes.Select(b =>
        (
          b.Name,
          b.Min.Select((v, i) => v + 16f * by[i]).ToArray(),
          b.Max.Select((v, i) => v + 16f * by[i]).ToArray()
        )
      ),
    ];
  }

  // Fails when an end draws short of what stands against it: every main shaft cell against every other shaft, a wall
  // box and a bevel, on both faces of each axis.
  [Fact]
  public void The_two_parts_drawn_at_a_joint_touch() {
    Block[] shafts =
    [
      .. World
        .World.Blocks.Where(b =>
          b is BlockCastIronShaft and not BlockShaftWallBox
          && b.Code.ToString().StartsWith("iiex:mpenergy-shaft")
        )
        .GroupBy(b => b.Shape.Base.ToString())
        .Select(g => g.First()),
    ];
    Assert.Equal(6, shafts.Length);

    var misses = new List<string>();
    foreach (EnumAxis axis in new[] { EnumAxis.X, EnumAxis.Y, EnumAxis.Z }) {
      string o = OrientationOf(axis);
      string[] others =
      [
        .. shafts.Select(s => s.CodeWithVariant("orientation", o).ToString()),
        $"iiex:castiron-wallboxmain-red-{o}",
        $"iiex:mpenergy-bevel-{o}",
      ];
      var pairs = shafts
        .SelectMany(s => others.Select(n => (s, n)))
        .Where(p =>
          p.s.Code.Path.Contains("-main-") || p.n.Contains("wallbox")
        );
      foreach ((Block shaft, string neighbour) in pairs)
        foreach (BlockFacing face in BlockFacing.ALLFACES) {
          if (face.Axis != axis)
            continue;
          BlockPos pos = Origin();
          Set(shaft.CodeWithVariant("orientation", o).ToString(), pos);
          BlockPos beside = Set(neighbour, pos.AddCopy(face));
          BlockEntityCastIronShaft cell = Shaft(pos);
          cell.RefreshEnds();
          if (
            neighbour.Contains("bevel")
            && ShaftEnds.Kind(World.Accessor, pos, face) != EndKind.Port
          )
            continue;
          if (World.GetBlockEntity(beside) is BlockEntityCastIronShaft other)
            if (!neighbour.Contains("wallbox"))
              other.RefreshEnds();
          var mine = CellLips(cell, pos, "");
          var theirs =
            neighbour.Contains("wallbox") ? BoxBoxes(beside, pos)
            : neighbour.Contains("bevel")
              ? Moved(BevelLips(beside, o), beside, pos)
            : CellLips((BlockEntityCastIronShaft)Shaft(beside), pos, "");
          string pair = $"{shaft.Code.Path} {face.Code} {neighbour}";
          if (!Touch(mine, theirs))
            misses.Add($"apart: {pair}");
          if (neighbour.Contains("wallbox") && LipOverlap(mine, theirs) >= 1f)
            misses.Add($"lips overlap: {pair}");
        }
    }

    Assert.True(misses.Count == 0, string.Join("; ", misses.Take(20)));
  }

  // Fails when a port's lip, drawn into a wall box's cell, lies apart from the box's shaft or fills the box's lip.
  [Theory]
  [InlineData("forming-lathe")]
  [InlineData("forming-lathemirror")]
  [InlineData("mpenergy-takeoff")]
  [InlineData("mpenergy-breastwheel-large-red")]
  [InlineData("mpenergy-breastwheel-normal-red")]
  [InlineData("mpenergy-disengagingcoupling")]
  public void A_wall_box_meets_the_lip_of_the_port_behind_it(string machine) {
    var misses = new List<string>();
    foreach (string side in new[] { "n", "e" }) {
      Block block = Get(
        machine.EndsWith("coupling")
          ? $"iiex:{machine}-{side}-drawn"
          : $"iiex:{machine}-{side}"
      );
      BlockPos principal = Origin();
      BlockPos portCell = principal;
      BlockFacing outward = BlockFacing.FromFirstLetter(side);
      List<(string Name, float[] Min, float[] Max)> lips;
      if (block is IFillerHost host && block is not BlockDisengagingCoupling) {
        (portCell, FillerBehavior hosted) = StructureFillers
          .FootprintCells(
            host,
            principal,
            ((BlockFilledMegastructure)block).StructureAngle
          )
          .SelectMany(c => (c.Behaviors ?? []).Select(b => (c.Pos, b)))
          .Single(c => c.b.Properties?["networkType"].AsString() == "mpshaft");
        outward = hosted.ConnectorFace!;
        lips = MachineLips(
          block,
          block switch {
            BlockLathe => [BlockLathe.HiddenPortLip(block)],
            BlockTakeoff => BlockTakeoff.HiddenLips(block),
            _ => BlockBreastWheel.HiddenLips(block, World.World)!,
          }
        );
      } else
        lips = MachineLips(block, BlockDisengagingCoupling.HiddenLips(block));

      int axis = outward.Axis == EnumAxis.X ? 0 : 2;
      BlockPos beside = Set(
        $"iiex:castiron-wallboxmain-red-{OrientationOf(outward.Axis)}",
        portCell.AddCopy(outward)
      );
      var box = BoxBoxes(beside, principal);
      float plane =
        16f * (axis == 0 ? portCell.X - principal.X : portCell.Z - principal.Z)
        + (outward.Normali[axis] > 0 ? 16f : 0f);
      var port = lips.Where(b =>
          System.Math.Abs((b.Min[axis] + b.Max[axis]) / 2f - plane) < 6.5f
        )
        .ToList();
      Assert.NotEmpty(port);
      if (!Touch(port, box))
        misses.Add($"apart: {machine}-{side}");
      if (LipOverlap(port, box) >= 1f)
        misses.Add($"lips overlap: {machine}-{side}");
    }

    Assert.True(misses.Count == 0, string.Join("; ", misses.Take(20)));
  }

  #endregion

  private static IEnumerable<ExBlockDef> LippedMachines() =>
    BlockLathe
      .Definitions("iiex")
      .Concat(BlockTakeoff.Definitions("iiex"))
      .Concat(BlockBreastWheel.Definitions("iiex"));

  /// <summary>The mpshaft port <paramref name="block"/>'s footprint hosts with its principal at the origin.</summary>
  private static FillerBehavior HostedPort(Block block) =>
    StructureFillers
      .FootprintCells(
        (IFillerHost)block,
        new BlockPos(0, 0, 0),
        ((BlockFilledMegastructure)block).StructureAngle
      )
      .SelectMany(c => c.Behaviors ?? [])
      .Single(b => b.Properties?["networkType"].AsString() == "mpshaft");

  // Fails when a machine whose lip lies outside its port face hosts a port that is not flush, or a lip that
  // straddles the face is hosted flush.
  [Theory]
  [InlineData("iiex:forming-lathe-n", true)]
  [InlineData("iiex:forming-lathemirror-n", true)]
  [InlineData("iiex:mpenergy-takeoff-n", false)]
  [InlineData("iiex:mpenergy-breastwheel-large-red-n", false)]
  [InlineData("iiex:mpenergy-breastwheel-normal-red-n", false)]
  public void A_port_with_its_lip_outside_the_face_is_hosted_flush(
    string code,
    bool flush
  ) {
    using TestWorld world = PortLips.World(LippedMachines(), shafts: false);

    FillerBehavior port = HostedPort(PortLips.Block(world, code));

    Assert.Equal(flush, port.Properties?["flushPort"].AsBool(false) == true);
    Assert.True(
      typeof(BEBehaviorFlushPortMember).IsAssignableFrom(
        world.Api.ClassRegistry.GetBlockEntityBehaviorClass(port.Code)
      ),
      $"{port.Code} reads no flushPort"
    );
  }

  // Fails when the lathe's or the take-off's port hides the half it shows: each port hides the half the shaft end on
  // its hosted face shows, on every side.
  [Theory]
  [InlineData("forming-lathe", "n")]
  [InlineData("forming-lathe", "e")]
  [InlineData("forming-lathe", "s")]
  [InlineData("forming-lathe", "w")]
  [InlineData("forming-lathemirror", "n")]
  [InlineData("forming-lathemirror", "e")]
  [InlineData("forming-lathemirror", "s")]
  [InlineData("forming-lathemirror", "w")]
  [InlineData("mpenergy-takeoff", "n")]
  [InlineData("mpenergy-takeoff", "e")]
  [InlineData("mpenergy-takeoff", "s")]
  [InlineData("mpenergy-takeoff", "w")]
  public void A_flush_port_hides_the_half_its_shaft_shows(
    string machine,
    string side
  ) {
    using TestWorld world = PortLips.World(LippedMachines(), shafts: false);
    Block block = PortLips.Block(world, $"iiex:{machine}-{side}");
    BlockFacing face = HostedPort(block).ConnectorFace!;

    string[] hidden =
      block is BlockLathe
        ? [BlockLathe.HiddenPortLip(block)]
        : BlockTakeoff.HiddenLips(block);
    string[] shownByShaft =
      block is BlockLathe
        ? ["CouplingE" + ShaftEnds.Lip(face.Opposite)]
        :
        [
          "CouplingN" + ShaftEnds.Lip(face.Opposite),
          "CouplingS" + ShaftEnds.Lip(face),
        ];

    Assert.Equal(shownByShaft, hidden);
  }

  #endregion
}
