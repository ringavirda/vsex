using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The stands of a held megablock, the free one, and the moves between them.</summary>
public class MegablockStandsTests {
  private const string Offsets = """[{"x":1,"y":0,"z":0}]""";

  private static readonly BlockPos Cell = ExOrientableRig.Pos;
  private static readonly string[] Looks = ["north", "east", "south", "west"];

  private static BlockSelection Ground(double x = 0.5, double z = 0.5) =>
    new() {
      Position = Cell.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(x, 1, z),
      DidOffset = true,
    };

  private static string Placed(
    ExOrientableRig rig,
    string look,
    BlockSelection? selection = null
  ) {
    for (int x = -2; x <= 2; x++)
      for (int z = -2; z <= 2; z++)
        rig.World.Place(Cell.AddCopy(x, 0, z), rig.World.Accessor.GetBlock(0));
    Assert.True(rig.Place(look, selection ?? Ground()), rig.FailureCode);
    return rig.PlacedCode!;
  }

  private static ExOrientableRig TwoHanded(
    string? front = null,
    bool worked = false,
    bool mirrored = true
  ) =>
    ExOrientableRig.TwoHanded(
      () =>
        new BlockFilledMegastructure {
          Attributes = new JsonObject(
            JToken.Parse(
              front == null
                ? $$"""{"fillerOffsets":{{Offsets}}}"""
                : $$$"""{"fillerOffsets":{{{Offsets}}},"placed":{"front":"{{{front}}}","worked":{{{(worked ? "true" : "false")}}}}}"""
            )
          ),
        },
      mirrored: mirrored,
      choice: mirrored
    );

  private static List<MegablockStand> Stands(ExOrientableRig rig) =>
    MegablockStands.Of(rig.World.World, rig.Held, Cell);

  private static string Code(MegablockStand stand) => stand.Block.Code.Path;

  // Fails when Facing turns the front the wrong way round.
  [Theory]
  [InlineData("north", "s", "w", "n", "e")]
  [InlineData("east", "e", "s", "w", "n")]
  [InlineData("south", "n", "e", "s", "w")]
  [InlineData("west", "w", "n", "e", "s")]
  public void The_declared_front_is_toward_the_player(
    string front,
    string north,
    string east,
    string south,
    string west
  ) {
    var rig = ExOrientableRig
      .Megablock(Offsets, $$"""{"front":"{{front}}","worked":true}""")
      .ByBlock();

    Assert.Equal(
      new[] { north, east, south, west }.Select(t => "exlib:mega-" + t),
      Looks.Select(look => Placed(rig, look))
    );
  }

  // Fails when a block that declares it is not turned is given stands.
  [Theory]
  [InlineData("false", 0)]
  [InlineData("true", 4)]
  public void A_block_that_declares_it_is_not_turned_has_no_stand(
    string turned,
    int stands
  ) {
    var rig = ExOrientableRig
      .Megablock(Offsets, $$"""{"turned":{{turned}}}""")
      .ByBlock();

    Assert.Equal(stands, Stands(rig).Count);
  }

  // Fails when the placeholder the game keeps for a code no mod registers any more is counted as a stand.
  [Theory]
  [InlineData("press")]
  [InlineData("pressmirror")]
  public void A_state_the_block_no_longer_has_is_no_stand(string type) {
    ExOrientableRig rig = TwoHanded(front: "north", worked: true);
    Block placeholder = TestBlocks.Configure(
      new Block(),
      $"exlib:two-{type}-ns",
      95
    );
    placeholder.IsMissing = true;
    rig.World.Register(placeholder);

    Assert.Equal(8, Stands(rig).Count);
    Assert.DoesNotContain(Stands(rig), s => s.Block == placeholder);
  }

  // Fails when a two-way block is matched by facing, as a one-way block is.
  [Fact]
  public void A_two_way_block_lies_across_the_look() {
    var rig = ExOrientableRig.WithVariants(
      "exlib:axis",
      "orientation",
      ["ns", "we"],
      newBlock: () =>
        new BlockFilledMegastructure {
          Attributes = new JsonObject(
            JToken.Parse($$"""{"fillerOffsets":{{Offsets}}}""")
          ),
        }
    );

    Assert.Equal(2, Stands(rig).Count);
    Assert.Equal(
      ["axis-ns", "axis-we", "axis-ns", "axis-we"],
      Looks.Select(look =>
        MegablockStands
          .Free(Stands(rig), BlockFacing.FromCode(look).Opposite, _ => true)!
          .Value.Block.Code.Path
      )
    );
  }

  // Fails when Next steps through both hands, or turns anticlockwise.
  [Theory]
  [InlineData(false, "two-press")]
  [InlineData(true, "two-pressmirror")]
  public void Next_visits_each_facing_once_clockwise_in_one_hand(
    bool mirrored,
    string hand
  ) {
    List<MegablockStand> stands = Stands(TwoHanded());
    MegablockStand stand = stands.First(s =>
      s.Mirrored == mirrored && s.Facing == BlockFacing.NORTH
    );

    var seen = new List<string>();
    var faced = new List<BlockFacing>();
    for (int i = 0; i < 4; i++) {
      stand = MegablockStands.Next(stands, stand, _ => true);
      seen.Add(Code(stand));
      faced.Add(stand.Facing);
    }

    Assert.Equal(
      [
        BlockFacing.EAST,
        BlockFacing.SOUTH,
        BlockFacing.WEST,
        BlockFacing.NORTH,
      ],
      faced
    );
    Assert.Equal(new[] { "w", "n", "e", "s" }.Select(t => $"{hand}-{t}"), seen);
  }

  // Fails when the half turn is dropped, or added to a block that is not worked.
  [Theory]
  [InlineData("east", true, "two-pressmirror-n")]
  [InlineData("north", true, "two-pressmirror-s")]
  [InlineData("north", false, "two-pressmirror-n")]
  public void Flipped_keeps_the_token_unless_a_worked_front_is_reflected(
    string front,
    bool worked,
    string expected
  ) {
    List<MegablockStand> stands = Stands(TwoHanded(front, worked));
    MegablockStand drawn = stands.Single(s => Code(s) == "two-press-n");

    Assert.Equal(
      expected,
      Code(MegablockStands.Flipped(stands, drawn, _ => true))
    );
  }

  // Fails when the half turn is taken from one hand only.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Flipped_twice_is_the_start(bool worked) {
    List<MegablockStand> stands = Stands(TwoHanded("north", worked));

    Assert.Equal(8, stands.Count);
    foreach (MegablockStand stand in stands) {
      MegablockStand other = MegablockStands.Flipped(stands, stand, _ => true);
      Assert.NotEqual(stand.Mirrored, other.Mirrored);
      Assert.Equal(stand, MegablockStands.Flipped(stands, other, _ => true));
    }
  }

  // Fails when a block of one hand flips to some other stand.
  [Fact]
  public void Flipped_of_a_one_handed_block_is_itself() {
    List<MegablockStand> stands = Stands(TwoHanded(mirrored: false));

    Assert.Equal(4, stands.Count);
    foreach (MegablockStand stand in stands)
      Assert.Equal(stand, MegablockStands.Flipped(stands, stand, _ => true));
  }

  // Fails when a hit point picks the hand of a megablock placed by its own TryPlaceBlock.
  [Fact]
  public void The_free_rule_takes_the_drawn_hand_at_every_hit_point() {
    var rig = TwoHanded().ByBlock();

    foreach (double x in new[] { 0.0, 0.2, 0.5, 0.8, 1.0 })
      foreach (double z in new[] { 0.0, 0.2, 0.5, 0.8, 1.0 })
        Assert.Equal("exlib:two-press-n", Placed(rig, "north", Ground(x, z)));
  }

  // Fails when Next steps over the stands StandAllowed refuses, or Free takes one of them.
  [Fact]
  public void StandAllowed_narrows_Free_and_Next() {
    List<MegablockStand> stands = Stands(TwoHanded());
    bool Allowed(Block block) =>
      block.Code.Path.EndsWith("-n") || block.Code.Path.EndsWith("-e");

    MegablockStand free = MegablockStands
      .Free(stands, BlockFacing.NORTH, Allowed)!
      .Value;
    MegablockStand next = MegablockStands.Next(stands, free, Allowed);

    Assert.Equal("two-press-n", Code(free));
    Assert.Equal("two-press-e", Code(next));
    Assert.Equal(free, MegablockStands.Next(stands, next, Allowed));
  }

  // Fails when a block that allows nothing is left without a stand to step to.
  [Fact]
  public void StandAllowed_that_takes_none_gives_all_four() {
    List<MegablockStand> stands = Stands(TwoHanded());
    MegablockStand stand = MegablockStands
      .Free(stands, BlockFacing.NORTH, _ => false)!
      .Value;

    var seen = new HashSet<string>();
    for (int i = 0; i < 4; i++) {
      stand = MegablockStands.Next(stands, stand, _ => false);
      seen.Add(Code(stand));
    }

    Assert.Equal(4, seen.Count);
  }

  // Fails when Free never looks at the mirrored stands StandAllowed takes.
  [Theory]
  [InlineData("north", "two-pressmirror-e")]
  [InlineData("west", "two-pressmirror-e")]
  public void Free_takes_a_mirrored_stand_where_no_drawn_one_is_allowed(
    string look,
    string expected
  ) {
    List<MegablockStand> stands = Stands(TwoHanded());

    MegablockStand free = MegablockStands
      .Free(
        stands,
        BlockFacing.FromCode(look).Opposite,
        block => block.Code.Path == "two-pressmirror-e"
      )!
      .Value;

    Assert.Equal(expected, Code(free));
  }

  // Fails when Free takes a mirrored stand ahead of an allowed drawn one.
  [Fact]
  public void Free_takes_an_allowed_drawn_stand_before_a_mirrored_one() {
    List<MegablockStand> stands = Stands(TwoHanded());

    MegablockStand free = MegablockStands
      .Free(
        stands,
        BlockFacing.NORTH,
        block => block.Code.Path is "two-press-e" or "two-pressmirror-s"
      )!
      .Value;

    Assert.Equal("two-press-e", Code(free));
  }

  // Fails when Flipped does not ask what is allowed, or keeps a stand of a hand the site takes none of.
  [Theory]
  [InlineData("two-press-n", "two-press-n", "two-press-n")]
  [InlineData("two-pressmirror-e", "two-pressmirror-e", "two-pressmirror-e")]
  [InlineData("two-press-n", "two-pressmirror-e", "two-pressmirror-e")]
  public void Flipped_goes_only_to_an_allowed_stand(
    string from,
    string only,
    string expected
  ) {
    List<MegablockStand> stands = Stands(TwoHanded());

    MegablockStand flipped = MegablockStands.Flipped(
      stands,
      stands.Single(s => Code(s) == from),
      block => block.Code.Path == only
    );

    Assert.Equal(expected, Code(flipped));
  }

  // Fails when a block that allows nothing cannot be mirrored.
  [Fact]
  public void Flipped_of_a_block_that_allows_none_mirrors() {
    List<MegablockStand> stands = Stands(TwoHanded());

    MegablockStand flipped = MegablockStands.Flipped(
      stands,
      stands.Single(s => Code(s) == "two-press-n"),
      _ => false
    );

    Assert.Equal("two-pressmirror-n", Code(flipped));
  }

  private sealed class OneWay : BlockFilledMegastructure {
    public override bool StandAllowed(
      IWorldAccessor world,
      Block stand,
      BlockSelection placing
    ) => stand.Variant["side"] == "w";
  }

  // Fails when the placement does not ask the block which stands it allows.
  [Fact]
  public void A_placement_asks_the_block_which_stands_it_allows() {
    var rig = ExOrientableRig
      .WithVariants(
        "exlib:one",
        "side",
        ["n", "e", "s", "w"],
        newBlock: () =>
          new OneWay {
            Attributes = new JsonObject(
              JToken.Parse($$"""{"fillerOffsets":{{Offsets}}}""")
            ),
          }
      )
      .ByBlock();
    rig.World.Register(
      TestBlocks.Configure(
        new BlockStructureFiller(),
        StructureFillers.FillerCode.ToString(),
        90
      )
    );

    Assert.All(Looks, look => Assert.Equal("exlib:one-w", Placed(rig, look)));
  }

  private class Node : BlockNetworkNode, IFillerHost, IMegablockPlacement {
    public JsonObject? FillerOffsets => Attributes?["fillerOffsets"];

    public override string NetworkType => "test";

    public override Dictionary<string, string[]> AllowedOrientations { get; } =
      new() { { "end", ["n", "e", "s", "w"] } };

    public Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => MegablockStands.Free(world, byPlayer, this, blockSel);
  }

  private sealed class WestOnly : Node, IMegablockFootprint {
    public List<FillerCell> ReservedCellsAt(
      IWorldAccessor world,
      BlockPos pos
    ) => [];

    public bool HasRoomAt(IWorldAccessor world, BlockPos pos) => true;

    public bool PreviewsPlacedShape => true;

    protected override string[] ComputeValidOrientations(
      IBlockAccessor blockAccessor,
      BlockPos pos,
      string type,
      string? currentOrientation
    ) => ["w"];
  }

  private static ExOrientableRig Nodes(System.Func<Node> make) =>
    ExOrientableRig
      .WithVariants(
        "exlib:end",
        "orientation",
        ["n", "e", "s", "w"],
        newBlock: () => {
          Node node = make();
          node.Attributes = new JsonObject(
            JToken.Parse($$"""{"fillerOffsets":{{Offsets}}}""")
          );
          node.SetNetworkTypeForTest("end");
          return node;
        }
      )
      .WithBehaviour(block => new BlockBehaviorMegablock(block))
      .ByBlock();

  // Fails when a node is left with the interface's StandAllowed, which takes every stand.
  [Fact]
  public void A_node_footprint_answers_with_the_nodes_StandAllowed() {
    var rig = Nodes(() => new WestOnly());
    var footprint = (IMegablockFootprint)rig.Held;

    Assert.Equal(
      [false, false, false, true],
      rig.States.Select(stand =>
        footprint.StandAllowed(rig.World.World, stand, Ground())
      )
    );
  }

  // Fails when the default front of a side block, or of a node, is the other one.
  [Fact]
  public void An_undeclared_front_lands_what_the_look_alone_did() {
    var side = ExOrientableRig.Megablock(Offsets);
    var node = Nodes(() => new Node());
    node.World.Register(
      TestBlocks.Configure(
        new BlockStructureFiller(),
        StructureFillers.FillerCode.ToString(),
        90
      )
    );

    foreach ((string look, string back) in Looks.Zip(["s", "w", "n", "e"])) {
      Assert.Equal("exlib:mega-" + look[..1], Placed(side, look));
      Assert.Equal("exlib:mega-" + look[..1], Free(side, look));
      Assert.Equal("exlib:end-" + back, Placed(node, look));
      Assert.Equal("exlib:end-" + back, Free(node, look));
    }
  }

  private static string Free(ExOrientableRig rig, string look) =>
    MegablockStands
      .Free(rig.World.World, rig.PlayerLooking(look), rig.Held, Ground())!
      .Code.ToString();
}
