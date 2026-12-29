using System;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the pulley a cast main shaft cell carries: the fit and take-back verbs, the ring a size 2 pulley holds, drops and saving.</summary>
public class PulleyTests {
  private const string FillerClass = "exlib.BlockEntityStructureFiller";

  private sealed class NotifyingFiller : BlockStructureFiller {
    public TestWorld? Notify { get; set; }

    public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos) {
      base.OnBlockRemoved(world, pos);
      Notify?.NotifyNeighbours(pos);
    }
  }

  internal sealed class Rig {
    public TestWorld World { get; } = new();
    public BlockPos Pos { get; } = new(10, 10, 10);
    public BlockEntityCastIronShaft Be { get; } = new();
    public BEBehaviorPulley Pulley { get; }
    public BEBehaviorMpBelt Belt { get; }
    public TestPlayer Player { get; }

    public Rig(string orientation = "ns", bool notify = false) {
      var filler = TestBlocks.Configure(
        new NotifyingFiller { Notify = notify ? World : null },
        "exlib:structurefiller",
        70
      );
      filler.EntityClass = FillerClass;
      World.Register(filler);
      World.RegisterBlockEntityFactory(
        FillerClass,
        () => new BlockEntityStructureFiller()
      );
      World.Register(
        TestBlocks.Configure(
          new Block(),
          "iiex:mpenergy-bevel-" + orientation,
          80
        )
      );
      World.RegisterItem("iiex:bevelgear");
      var bare = Register(orientation, "main", new BlockCastIronShaft(), 100);
      if (orientation != "ns")
        Register("ns", "main", new BlockCastIronShaft(), 110);
      Register(orientation, "pulley1", new BlockCastIronPulleyShaft(), 101);
      Register(orientation, "pulley2", new BlockCastIronPulleyShaft(), 102);
      foreach (int size in PulleyItemDefinitions.Sizes)
        World.RegisterItem(
          "iiex:"
            + PulleyItemDefinitions.CodeOf(size, PulleyItemDefinitions.MainBore)
        );
      Pulley = new BEBehaviorPulley(Be);
      Belt = new BEBehaviorMpBelt(Be);
      Be.Behaviors.Add(Pulley);
      Be.Behaviors.Add(Belt);
      World.Place(Pos, bare, Be);
      World.Attach(Be);
      Anchor(Pos, orientation);
      Player = World.Player();
      Player.GameMode = EnumGameMode.Creative;
    }

    private void Anchor(BlockPos pos, string orientation) {
      BlockFacing back = orientation switch {
        "ns" => BlockFacing.SOUTH,
        "we" => BlockFacing.WEST,
        _ => BlockFacing.DOWN,
      };
      BlockPos beside = pos.AddCopy(back);
      World.Place(
        beside,
        World.World.GetBlock(
          new AssetLocation($"iiex:mpenergy-shaft-main-{orientation}")
        )
      );
      World.Place(
        orientation == "ud" ? beside.WestCopy() : beside.DownCopy(),
        TestBlocks.Configure(
          new Block { SideSolid = new SmallBoolArray(0x3F) },
          "game:anchorrock",
          901
        )
      );
      BlockPos front = beside.AddCopy(back);
      World.Place(
        front,
        World.World.GetBlock(
          new AssetLocation($"iiex:mpenergy-shaft-main-{orientation}")
        )
      );
      World.Place(
        orientation == "ud" ? front.WestCopy() : front.DownCopy(),
        TestBlocks.Configure(
          new Block { SideSolid = new SmallBoolArray(0x3F) },
          "game:anchorrock",
          902
        )
      );
    }

    // Fits a size 1 pulley four cells east of this one and strings a belt that both ends hold.
    public void Strung() {
      BlockPos far = Pos.AddCopy(4, 0, 0);
      var be = new BlockEntityCastIronShaft();
      var pulley = new BEBehaviorPulley(be);
      be.Behaviors.Add(pulley);
      be.Behaviors.Add(new BEBehaviorMpBelt(be));
      World.Place(
        far,
        World.World.GetBlock(new AssetLocation("iiex:mpenergy-shaft-main-ns")),
        be
      );
      World.Attach(be);
      Anchor(far, "ns");
      Player.Hold(Stack(1));
      Assert.True(pulley.Fit(Player.ActiveSlot, false, out _));
      Belt.Connect(NodeKey.Centre(Pos), NodeKey.Centre(far), 1, 1);
    }

    private BlockCastIronShaft Register(
      string orientation,
      string fit,
      BlockCastIronShaft block,
      int id
    ) {
      bool bare = fit == "main";
      TestBlocks.Configure(
        block,
        $"iiex:mpenergy-shaft-{fit}-{orientation}",
        id,
        ("type", "shaft"),
        (bare ? "size" : "fit", fit),
        ("orientation", orientation)
      );
      block.EntityClass = "iiex.CastIronShaft";
      block.Shape = new CompositeShape {
        Base = new AssetLocation("block/basic/cube"),
        rotateX = orientation == "ud" ? 90 : 0,
        rotateY = orientation == "we" ? 90 : 0,
      };
      block.SetNetworkTypeForTest("shaft");
      block.ApplyOrientationForTest(orientation);
      World.Register(block);
      return block;
    }

    public ItemStack Stack(int size, int count = 1) =>
      new(
        World.World.GetItem(new AssetLocation("iiex:pulley-" + size + "-main")),
        count
      );

    public bool Click(ItemStack? held, bool sneak = false) {
      Player.Hold(held);
      return Player.Interact(Pos, held, sneak);
    }

    public string CodeAt(BlockPos pos) => World.GetBlock(pos).Code.ToString();

    public void AssertError(string code) =>
      Player
        .ServerPlayer!.Received()
        .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());
  }

  // Fails when the shaft block's interact does not hand a pulley click to the behavior.
  [Fact]
  public void Pulley_fits_a_main_cell() {
    var rig = new Rig();
    ItemStack held = rig.Stack(1, 2);

    Assert.True(rig.Click(held));

    Assert.True(rig.Pulley.Fitted);
    Assert.Equal(1, rig.Pulley.Size);
    Assert.Equal("main", rig.Pulley.Bore);
    Assert.Equal("iiex:mpenergy-shaft-pulley1-ns", rig.CodeAt(rig.Pos));
    Assert.Equal(2, rig.Player.ActiveSlot.StackSize);
  }

  // Fails when the sheared check is removed from BEBehaviorPulley.TryFit.
  [Fact]
  public void Fit_refused_on_a_sheared_cell() {
    var rig = new Rig();
    rig.Be.Part();

    rig.Click(rig.Stack(1));

    Assert.False(rig.Pulley.Fitted);
    Assert.Equal("iiex:mpenergy-shaft-main-ns", rig.CodeAt(rig.Pos));
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
    rig.AssertError("iiex-pulley-sheared");
  }

  // Fails when BEBehaviorPulley.TryFit no longer refuses a cell that holds a pulley, so the second overwrites the first.
  [Fact]
  public void Second_pulley_refused() {
    var rig = new Rig();
    rig.Click(rig.Stack(1));

    rig.Click(rig.Stack(2));

    Assert.Equal(1, rig.Pulley.Size);
    Assert.Equal("iiex:mpenergy-shaft-pulley1-ns", rig.CodeAt(rig.Pos));
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
    rig.AssertError("iiex-pulley-fitted");
  }

  // Fails when the ring check is removed from BEBehaviorPulley.TryFit: the size 2 pulley is then fitted against the wall.
  [Fact]
  public void Size2_needs_its_ring_clear() {
    var rig = new Rig();
    var wall = TestBlocks.Configure(new Block(), "game:testrock", 900);
    BlockPos corner = rig.Pos.AddCopy(1, 1, 0);
    rig.World.Place(corner, wall);

    rig.Click(rig.Stack(2));

    Assert.False(rig.Pulley.Fitted);
    Assert.Equal("iiex:mpenergy-shaft-main-ns", rig.CodeAt(rig.Pos));
    Assert.Equal("game:testrock", rig.CodeAt(corner));
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
    rig.AssertError("iiex-pulley-ring");
  }

  // Fails when a ring cell in another player's claim is laid by a creative click, or the owner is not named.
  [Fact]
  public void Size2_is_refused_with_its_ring_in_a_claim() {
    var rig = new Rig();
    BlockPos corner = rig.Pos.AddCopy(1, 1, 0);
    ClaimedLand.Take(rig.World, [corner]);

    rig.Click(rig.Stack(2));

    Assert.False(rig.Pulley.Fitted);
    Assert.Equal("iiex:mpenergy-shaft-main-ns", rig.CodeAt(rig.Pos));
    Assert.Equal(0, rig.World.GetBlock(corner).Id);
    ClaimedLand.AssertOwnerNamed(rig.World, rig.Player.Player, corner);
    rig.Player.ServerPlayer!.DidNotReceive()
      .SendIngameError(
        "exlib-handassembly-claimed",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );

    rig.Click(rig.Stack(1));
    Assert.Equal(1, rig.Pulley.Size);
  }

  // Fails when the hand assembly's fit does not ask the claim for its player.
  [Fact]
  public void A_hand_fit_of_size2_is_refused_with_its_ring_in_a_claim() {
    var rig = new Rig();
    rig.Player.GameMode = EnumGameMode.Survival;
    ClaimedLand.Take(rig.World, [rig.Pos.AddCopy(-1, 0, 0)]);
    rig.Player.Hold(rig.Stack(2));
    string code = "";

    Assert.False(
      ((BlockCastIronShaft)rig.World.GetBlock(rig.Pos)).Fit(
        rig.World.World,
        rig.Pos,
        rig.Player.Player,
        rig.Player.ActiveSlot,
        ref code
      )
    );

    Assert.Equal("exlib-handassembly-claimed", code);
    Assert.False(rig.Pulley.Fitted);
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
  }

  // Fails when a size 2 pulley claims its ring over an entity standing in it.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Size2_is_refused_while_an_entity_stands_in_its_ring(bool animal) {
    var rig = new Rig();
    BlockPos corner = rig.Pos.AddCopy(1, 1, 0);
    Action leave = StandingEntity.In(rig.World, corner, animal);
    ItemStack held = rig.Stack(2);

    rig.Click(held);

    Assert.False(rig.Pulley.Fitted);
    Assert.Equal("iiex:mpenergy-shaft-main-ns", rig.CodeAt(rig.Pos));
    Assert.Equal(0, rig.World.GetBlock(corner).Id);
    Assert.Equal(1, rig.Player.ActiveSlot.StackSize);
    rig.AssertError("entityintersecting");

    leave();
    rig.Click(held);

    Assert.True(rig.Pulley.Fitted);
    Assert.IsType<NotifyingFiller>(rig.World.GetBlock(corner));
  }

  // Fails when the ring refusal names no block or no side (mutant: FitRefusal returns the bare iiex-pulley-ring code).
  [Fact]
  public void Size2_ring_refusal_names_the_block_and_its_side() {
    var rig = new Rig();
    var wall = TestBlocks.Configure(new Block(), "game:testrock", 900);
    rig.World.Place(rig.Pos.AddCopy(-1, -1, 0), wall);

    string? refusal = rig.Pulley.FitRefusal(2);

    string[] parts = Assert.IsType<string>(refusal).Split('|');
    Assert.Equal(3, parts.Length);
    Assert.Equal("iiex-pulley-ring", parts[0]);
    Assert.Contains("testrock", parts[1]);
    Assert.Contains("west", parts[2]);
    Assert.Contains("down", parts[2]);
  }

  // Fails when a size 2 fit sets no fillers round the axis, or sets them on the wrong axis.
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void Size2_holds_the_ring_across_its_axis(string orientation) {
    var rig = new Rig(orientation);

    rig.Click(rig.Stack(2));

    BlockPos[] ring = [.. BEBehaviorPulley.RingCells(rig.Pos, orientation)];
    Assert.Equal(8, ring.Length);
    Assert.All(
      ring,
      cell => Assert.Equal("exlib:structurefiller", rig.CodeAt(cell))
    );
    BlockFacing along = orientation switch {
      "ns" => BlockFacing.NORTH,
      "we" => BlockFacing.EAST,
      _ => BlockFacing.UP,
    };
    Assert.Equal(
      "air",
      rig.World.GetBlock(rig.Pos.AddCopy(along)).Code?.Path ?? "air"
    );
  }

  // Fails when a size 1 fit sets fillers.
  [Fact]
  public void Size1_holds_no_ring() {
    var rig = new Rig();

    rig.Click(rig.Stack(1));

    Assert.All(
      BEBehaviorPulley.RingCells(rig.Pos, "ns"),
      cell => Assert.Equal(0, rig.World.GetBlock(cell).Id)
    );
  }

  // Fails when a sneaking empty-hand click on a belted pulley takes the pulley off instead of the belt.
  [Fact]
  public void Sneak_click_on_a_belted_pulley_takes_the_belt_off() {
    var rig = new Rig();
    rig.Click(rig.Stack(1));
    rig.Strung();

    Assert.True(rig.Click(null, sneak: true));

    Assert.True(rig.Pulley.Fitted);
    Assert.Equal("iiex:mpenergy-shaft-pulley1-ns", rig.CodeAt(rig.Pos));
    Assert.Null(rig.Belt.FarCell);
  }

  private static object[] BeltInfoArgs(Rig rig) {
    TestLang.Init();
    TestLang.Service.ClearReceivedCalls();
    rig.Pulley.GetBlockInfo(rig.Player.Player, new StringBuilder());
    return TestLang
      .Service.ReceivedCalls()
      .Select(c => c.GetArguments())
      .Where(a => a[0] is "iiex:pulley-belt" && a[1] is object[])
      .Select(a => (object[])a[1]!)
      .Single();
  }

  // Fails when a belted pulley's info leaves out the drag the belt puts on the driving line or shows it at none (mutant:
  // the drag line of BEBehaviorPulley.GetBlockInfo dropped).
  [Theory]
  [InlineData(0f, 0)]
  [InlineData(1230f, 1)]
  public void Belted_pulley_info_names_the_drag_on_the_driving_line(
    float dragNm,
    int lines
  ) {
    var rig = new Rig();
    rig.Click(rig.Stack(1));
    rig.Strung();
    var tree = new TreeAttribute();
    rig.Pulley.ToTreeAttributes(tree);
    tree.SetFloat("pulleyBeltDragNm", dragNm);
    rig.Pulley.FromTreeAttributes(tree, rig.World.World);
    TestLang.Init();
    TestLang.Service.ClearReceivedCalls();

    rig.Pulley.GetBlockInfo(rig.Player.Player, new StringBuilder());

    Assert.Equal(
      lines,
      TestLang
        .Service.ReceivedCalls()
        .Select(c => c.GetArguments())
        .Count(a =>
          a[0] is "iiex:pulley-belt-drag"
          && a[1] is object[] { Length: 1 } args
          && args[0].Equals(dragNm)
        )
    );
  }

  // Fails when the info on a belted pulley drops the grip, the holding word or the wear per cent.
  [Fact]
  public void Belted_pulley_info_names_grip_state_and_wear() {
    var rig = new Rig();
    rig.Click(rig.Stack(1));
    rig.Strung();
    rig.Belt.Wear = 0.25f;

    var args = BeltInfoArgs(rig);

    Assert.Equal(
      new object[]
      {
        rig.Belt.CapNm.ToString("0"),
        "iiex:transmission-belt-holding",
        "25",
      },
      args
    );
  }

  // Fails when the belt line's args carry the partner pulley's X, Y or Z (mutant: GetBlockInfo passes other.X/Y/Z).
  [Fact]
  public void Belted_pulley_info_prints_no_partner_coordinates() {
    var rig = new Rig();
    rig.Click(rig.Stack(1));
    rig.Strung();
    rig.Belt.Wear = 0.25f;
    BlockPos partner = rig.Pos.AddCopy(4, 0, 0);

    var args = BeltInfoArgs(rig);

    Assert.Equal(3, args.Length);
    Assert.DoesNotContain(partner.X, args);
    Assert.DoesNotContain(partner.Y, args);
    Assert.DoesNotContain(partner.Z, args);
  }

  // Fails when the take-off leaves the ring fillers set, keeps the pulley block, or gives the pulley itself (mutant: BEBehaviorPulley.TakeOff skips ClearRing).
  [Fact]
  public void Taking_off_clears_the_ring_and_gives_nothing() {
    var rig = new Rig();
    rig.Click(rig.Stack(2));

    Assert.True(rig.Pulley.TakeOff());

    Assert.False(rig.Pulley.Fitted);
    Assert.Equal("iiex:mpenergy-shaft-main-ns", rig.CodeAt(rig.Pos));
    Assert.All(
      BEBehaviorPulley.RingCells(rig.Pos, "ns"),
      cell => Assert.Equal(0, rig.World.GetBlock(cell).Id)
    );
    Assert.Equal(0, Spawned(rig, "iiex:pulley-2-main"));
  }

  // Fails when an empty hand without sneaking takes the pulley back.
  [Fact]
  public void An_empty_hand_without_sneaking_leaves_the_pulley() {
    var rig = new Rig();
    rig.Click(rig.Stack(1));

    rig.Click(null);

    Assert.True(rig.Pulley.Fitted);
  }

  private static int Spawned(Rig rig, string code) =>
    rig.World.Spawns.Count(s => s.Stack.Collectible.Code.ToString() == code);

  // Fails when BEBehaviorPulley.OnBlockBroken does not spawn the pulley item, or spawns it more than once.
  [Fact]
  public void Broken_shaft_drops_its_pulley_once() {
    var rig = new Rig();
    rig.Click(rig.Stack(2));

    rig.Player.GameMode = EnumGameMode.Survival;
    rig.World.Accessor.BreakBlock(rig.Pos, rig.Player.Player);

    Assert.Equal(1, Spawned(rig, "iiex:pulley-2-main"));
    Assert.Equal(1, Spawned(rig, "iiex:mpenergy-shaft-main-ns"));
    Assert.All(
      BEBehaviorPulley.RingCells(rig.Pos, "ns"),
      cell => Assert.Equal(0, rig.World.GetBlock(cell).Id)
    );
  }

  // Fails when the ring clearing of a break lets the neighbour updates break the cell again from inside its own
  // break (the BlockStructureFiller below notifies as the game's SetBlock does), so more than one pulley and shaft drop.
  [Fact]
  public void A_cell_whose_support_is_gone_drops_each_part_once() {
    var rig = new Rig(notify: true);
    rig.Click(rig.Stack(2));

    rig.Player.GameMode = EnumGameMode.Survival;
    rig.World.Accessor.BreakBlock(rig.Pos, rig.Player.Player);

    Assert.Equal(1, Spawned(rig, "iiex:pulley-2-main"));
    Assert.Equal(1, Spawned(rig, "iiex:mpenergy-shaft-main-ns"));
    Assert.Equal(0, rig.World.GetBlock(rig.Pos).Id);
    Assert.All(
      BEBehaviorPulley.RingCells(rig.Pos, "ns"),
      cell => Assert.Equal(0, rig.World.GetBlock(cell).Id)
    );
  }

  // Fails when a break struck on a ring filler does not give the pulley and the shaft once each or leaves the ring.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Breaking_a_ring_filler_drops_each_part_once(bool notify) {
    var rig = new Rig(notify: notify);
    rig.Click(rig.Stack(2));

    rig.Player.GameMode = EnumGameMode.Survival;
    rig.World.Accessor.BreakBlock(rig.Pos.AddCopy(1, 0, 0), rig.Player.Player);

    Assert.Equal(1, Spawned(rig, "iiex:pulley-2-main"));
    Assert.Equal(1, Spawned(rig, "iiex:mpenergy-shaft-main-ns"));
    Assert.Equal(0, rig.World.GetBlock(rig.Pos).Id);
    Assert.All(
      BEBehaviorPulley.RingCells(rig.Pos, "ns"),
      cell => Assert.Equal(0, rig.World.GetBlock(cell).Id)
    );
  }

  // Fails when the ring fillers carry no boxes of their own and fall back to the full cube, or collision and
  // selection part.
  [Theory]
  [InlineData("ns", 2, 0.3125f, 0.6875f)]
  [InlineData("we", 0, 0.3125f, 0.6875f)]
  [InlineData("ud", 1, 0.3125f, 0.6875f)]
  public void Ring_fillers_stay_inside_the_slab_across_the_axis(
    string orientation,
    int axis,
    float from,
    float to
  ) {
    var rig = new Rig(orientation);
    rig.Click(rig.Stack(2));

    foreach (BlockPos cell in BEBehaviorPulley.RingCells(rig.Pos, orientation)) {
      Block filler = rig.World.GetBlock(cell);
      Cuboidf[] collision = filler.GetCollisionBoxes(rig.World.Accessor, cell);
      Cuboidf[] selection = filler.GetSelectionBoxes(rig.World.Accessor, cell);
      Assert.NotEmpty(selection);
      Assert.Equal(collision.Length, selection.Length);
      foreach (Cuboidf box in selection) {
        float[] lo = [box.X1, box.Y1, box.Z1];
        float[] hi = [box.X2, box.Y2, box.Z2];
        Assert.InRange(lo[axis], from, to);
        Assert.InRange(hi[axis], from, to);
      }
    }
  }

  // Fails when the cell is removed with no break and the ring fillers stay behind.
  [Fact]
  public void A_removed_cell_clears_the_ring() {
    var rig = new Rig();
    rig.Click(rig.Stack(2));

    rig.Be.OnBlockRemoved();

    Assert.All(
      BEBehaviorPulley.RingCells(rig.Pos, "ns"),
      cell => Assert.Equal(0, rig.World.GetBlock(cell).Id)
    );
  }

  // Fails when the fitted block's drops are not the bare shaft's own drop (the ns stack) on every axis.
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void A_fitted_block_drops_the_bare_shaft(string orientation) {
    var rig = new Rig(orientation);
    rig.Click(rig.Stack(1));

    ItemStack[] drops = rig
      .World.GetBlock(rig.Pos)
      .GetDrops(rig.World.World, rig.Pos, rig.Player.Player);

    Assert.Equal(
      "iiex:mpenergy-shaft-main-ns",
      Assert.Single(drops).Collectible.Code.ToString()
    );
  }

  // Fails when a creative pick-block on a fitted cell hands out the fitted code.
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void Pick_block_gives_the_bare_shaft(string orientation) {
    var rig = new Rig(orientation);
    rig.Click(rig.Stack(2));

    ItemStack picked = rig
      .World.GetBlock(rig.Pos)
      .OnPickBlock(rig.World.World, rig.Pos);

    Assert.Equal(
      "iiex:mpenergy-shaft-main-ns",
      picked.Collectible.Code.ToString()
    );
  }

  // Fails when the fitted cell names the bare shaft its pick-block hands out (mutant: BlockCastIronPulleyShaft without its GetPlacedBlockName).
  [Fact]
  public void A_fitted_cell_reads_by_its_own_name_not_the_bare_shafts() {
    var rig = new Rig();
    rig.Click(rig.Stack(2));
    Block fitted = rig.World.GetBlock(rig.Pos);

    string shown = fitted.GetPlacedBlockName(rig.World.World, rig.Pos);

    Assert.Contains("pulley2", shown);
    Assert.Equal(new ItemStack(fitted).GetName(), shown);
    Assert.NotEqual(
      fitted.OnPickBlock(rig.World.World, rig.Pos).GetName(),
      shown
    );
  }

  // Fails when BlockEntityCastIronShaft.OnExchanged does not redraw the client cell after a swap. The rig has no
  // game shapes, so the turning instances' group (the mesh the renderer draws) is not seen, only the redraw mark.
  [Fact]
  public void A_swap_redraws_the_client_cell() {
    var rig = new Rig();
    var client = new BlockEntityCastIronShaft {
      Api = rig.World.ClientApi,
      Pos = rig.Pos.Copy(),
      Block = rig.World.GetBlock(rig.Pos),
    };
    var turning = new BEBehaviorTurningParts(client);
    client.Behaviors.Add(turning);
    turning.Initialize(client.Api, new JsonObject(JToken.Parse("{}")));

    client.OnExchanged(client.Block);

    rig.World.ClientApi.World.BlockAccessor.Received()
      .MarkBlockDirty(
        Arg.Is<BlockPos>(p => p.Equals(rig.Pos)),
        Arg.Any<IPlayer>()
      );
  }

  // Fails when the size or the bore is not written to the tree, or not read back.
  [Fact]
  public void Pulley_survives_save() {
    var rig = new Rig();
    rig.Click(rig.Stack(2));
    var tree = new TreeAttribute();
    rig.Be.ToTreeAttributes(tree);

    var loaded = new BlockEntityCastIronShaft();
    var behavior = new BEBehaviorPulley(loaded);
    loaded.Behaviors.Add(behavior);
    loaded.Pos = rig.Pos.Copy();
    loaded.Block = rig.World.GetBlock(rig.Pos);
    rig.World.Attach(loaded);
    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(2, behavior.Size);
    Assert.Equal("main", behavior.Bore);
  }

  // Fails when the bevel-gear click is let through to a fitted cell and swaps the pulley away.
  [Fact]
  public void A_bevel_gear_refused_on_a_fitted_shaft() {
    var rig = new Rig();
    rig.Click(rig.Stack(1));
    var gear = new ItemStack(
      rig.World.World.GetItem(new AssetLocation("iiex:bevelgear"))
    );

    rig.Click(gear);

    Assert.True(rig.Pulley.Fitted);
    Assert.Equal("iiex:mpenergy-shaft-pulley1-ns", rig.CodeAt(rig.Pos));
  }

  // Fails when a fitted pulley prints a line of its own beyond the belt's (the size and bore the block name gives).
  [Fact]
  public void A_fitted_pulley_prints_no_size_line() {
    var rig = new Rig();
    rig.Click(rig.Stack(2));
    var fitted = new StringBuilder();

    rig.Be.GetBlockInfo(rig.Player.Player, fitted);

    Assert.True(rig.Pulley.Fitted);
    Assert.DoesNotContain("pulley-info", fitted.ToString());
    Assert.DoesNotContain("pulley-bore", fitted.ToString());
  }

  // Fails when the fitted block lets a wrench turn it, which would leave a size 2 ring on the old axis.
  [Fact]
  public void A_fitted_shaft_is_not_wrench_rotated() {
    var rig = new Rig();
    rig.Click(rig.Stack(2));

    object? can = ReflectionHelpers.Invoke(
      rig.World.GetBlock(rig.Pos),
      "CanWrenchRotate",
      rig.World.World,
      rig.Pos
    );

    Assert.Equal(false, can);
  }

  // Fails when another domain's item of the pulley's path is taken as a pulley.
  [Fact]
  public void Another_domains_pulley_is_no_pulley() {
    var rig = new Rig();
    var other = new ItemStack(rig.World.RegisterItem("othermod:pulley-1-main"));

    Assert.False(rig.Pulley.OnClick(rig.Player.Player, new DummySlot(other)));
  }

  // Fails when a stack of a pulley path with a size or bore the item does not make reads as a pulley.
  [Theory]
  [InlineData("iiex:pulley-3-main", false)]
  [InlineData("iiex:pulley-1-line", false)]
  [InlineData("iiex:pulley-1", false)]
  [InlineData("iiex:pulley-2-main", true)]
  public void Only_a_made_pulley_reads_as_one(string code, bool expected) {
    var world = new TestWorld();
    var stack = new ItemStack(world.RegisterItem(code));

    Assert.Equal(expected, PulleyItemDefinitions.TryRead(stack, out _, out _));
  }
}
