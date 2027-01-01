using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The corner bricks of the puddling furnace's stack foot, closed as plain banded bricks by the trowel.</summary>
[Collection(ItemViewsCollection.Name)]
public class StackFootCornerTests : IClassFixture<StackFootCornerTests.Loaded> {
  public sealed class Loaded : IDisposable {
    public TestWorld World { get; }

    public Loaded() {
      World = ItemViewsCollection.LoadIiex();
      World.World.Side.Returns(EnumAppSide.Server);
      foreach (
        Block block in World.World.Blocks.Where(b =>
          b?.Code?.Path.StartsWith("bandedbrick") == true
        )
      )
        block.OnLoadedNative(World.Api);
    }

    public void Dispose() {
      World.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private const string Red = "game:brickcourse-four-running-red";
  private const string Tan = "game:brickcourse-four-running-tan";
  private const string Tier1 = "game:refractorybricks-good-tier1";
  private const string PlainRed = "iiex:bandedbrick-plain-red";

  private static int _site;

  private readonly TestWorld _world;

  public StackFootCornerTests(Loaded loaded) => _world = loaded.World;

  private Block Get(string code) =>
    _world.World.GetBlock(new AssetLocation(code))
    ?? throw new InvalidOperationException(code);

  private Item Item(string code) =>
    _world.World.GetItem(new AssetLocation(code))
    ?? throw new InvalidOperationException(code);

  private BlockPos Site() =>
    new(
      6000 + System.Threading.Interlocked.Increment(ref _site) * 32,
      20,
      6000
    );

  private string CodeAt(BlockPos at) => _world.GetBlock(at).Code.ToString();

  private void Lay(BlockPos at, string code) {
    _world.Place(at, Get(code));
    _world.GetBlock(at).OnBlockPlaced(_world.World, at);
    _world.NotifyNeighbours(at);
  }

  private static StackFoot.Row[] CornerRows =>
    [
      .. StackFoot.Rows.Where(r =>
        StackFoot.Corners.Any(c => c.Cell.Equals(r.Cell))
      ),
    ];

  private sealed record Stood(
    BlockEntityPuddlingFurnace Furnace,
    StructureRig Rig,
    BlockPos Firebox,
    TestPlayer Player
  ) {
    public BlockPos Foot(StackFoot.Row row) => Furnace.FootCellPos(row);

    public BlockPos[] Corners => [.. CornerRows.Select(Foot)];
  }

  // A furnace standing but for its foot's irons and lining, the foot laid by hand in red or in what `laid` names.
  private Stood Stand(
    string side = "north",
    System.Func<StackFoot.Row, string?>? laid = null
  ) {
    BlockPos pos = Site();
    var furnace = new BlockEntityPuddlingFurnace {
      Pos = pos,
      Block = Get($"iiex:furnace-puddlinghearth-{side[0]}"),
    };
    _world.Place(pos, furnace.Block, furnace);
    _world.Initialize(furnace);
    StructureRig rig = StructureRig.Around(
      _world,
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      ExOrientation.AngleFromSide(side)
    );
    FurnaceLayoutRig.LoadFireboxes(rig, furnace, 9, lit: false, cased: false);
    BlockPos firebox = rig
      .Cells.Single(c => c.Wanted.StartsWith("iiex:furnace-puddlingfirebox"))
      .Pos;
    var part = (BlockEntityPuddlingFirebox)
      _world.Accessor.GetBlockEntity(firebox);
    _world.Place(firebox, Get($"iiex:furnace-puddlingfirebox-{side[0]}"), part);
    CasingRig.FitParts(furnace, part);
    foreach (StackFoot.Row row in StackFoot.Rows) {
      string code = laid?.Invoke(row) ?? (row.Floor ? Tier1 : Red);
      rig.Occupy(furnace.FootCellPos(row), Get(code));
    }
    rig.Raise();
    FurnaceLayoutRig.SeatChimney(rig, side, 9, 9);
    foreach (StackFoot.Row row in StackFoot.Rows)
      Lay(furnace.FootCellPos(row), CodeAt(furnace.FootCellPos(row)));

    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Hotbar[1].Itemstack = new ItemStack(Item("iiex:bolt"), 200);
    player.Hotbar[2].Itemstack = new ItemStack(
      Item("game:refractorybrick-fired-tier1"),
      64
    );
    player.Hotbar[3].Itemstack = new ItemStack(Item("game:mortar"), 16);
    player.HoldOffHand(new ItemStack(Item("game:wrench-iron")));
    Assert.True(rig.Missing == 0, rig.MissingReport);
    return new Stood(furnace, rig, firebox, player);
  }

  private void Line(Stood s) {
    s.Player.ActiveSlot.Itemstack = new ItemStack(Item("iiex:trowel-iron"));
    BlockPos at = s.Foot(StackFoot.Rows.First(r => r.Wall));
    Assert.True(
      LiningAct.TryLine(_world.World, s.Player.Player, at, out string failure),
      failure
    );
  }

  private bool Fit(
    Stood s,
    string iron,
    Vec3i cell,
    out string failure,
    out object[] args
  ) {
    ItemSlot slot = s.Player.ActiveSlot;
    slot.Itemstack = new ItemStack(Item(iron), 16);
    return CasingFit.TryFit(
      _world.World,
      slot,
      s.Player.Player,
      new BlockSelection {
        Position = ExOrientation.GlobalPos(
          s.Furnace.Pos,
          cell.X,
          cell.Y,
          cell.Z,
          s.Rig.Angle
        ),
      },
      false,
      out failure,
      out args
    );
  }

  private void Iron(Stood s) {
    foreach (
      Vec3i cell in new Vec3i[] { new(3, 2, -2), new(4, 2, -1), new(3, 2, 0) }
    )
      Assert.True(
        Fit(s, "iiex:castplate-casing", cell, out string failure, out _),
        failure
      );
    foreach (
      Vec3i cell in new Vec3i[]
      {
        new(2, 0, -2),
        new(4, 0, -2),
        new(2, 0, 0),
        new(4, 0, 0),
      }
    )
      Assert.True(
        Fit(s, "iiex:castbuckstay", cell, out string failure, out _),
        failure
      );
  }

  private void Light(Stood s) {
    s.Rig.Complete();
    // The loaded world's firebox is a bare Block, which takes no flame.
    Block loaded = _world.GetBlock(s.Firebox);
    _world.Place(
      s.Firebox,
      TestBlocks.Configure(
        new BlockPuddlingFirebox(),
        loaded.Code.ToString(),
        loaded.BlockId,
        ("type", "puddlingfirebox"),
        ("side", loaded.Code.EndVariant())
      ),
      _world.Accessor.GetBlockEntity(s.Firebox)
    );
    s.Player.UseHeld(
      s.Firebox,
      BlowInRig.LitTorch(_world),
      null,
      BlockFacing.NORTH,
      sneak: true,
      ctrl: false,
      3.2f
    );
    Assert.True(s.Furnace.Lit, s.Furnace.IgniteRefusal);
  }

  private static string Turned(Stood s, StackFoot.Row row, string brick) =>
    StackFoot.CodeFor(
      row.Kind,
      s.Furnace.FootSide(row),
      StackFoot.KindOf(row.Kind).LastFit,
      brick
    );

  // Mutants: the plain alternative dropped from StackFootBrick, the plain clause removed from StackFoot.Read,
  // Corners skipping a level other than the course's.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_lined_then_ironed_foot_lights(string side) {
    Stood s = Stand(side);

    Line(s);

    Assert.All(s.Corners, at => Assert.Equal(PlainRed, CodeAt(at)));
    Assert.True(s.Rig.Missing == 0, s.Rig.MissingReport);

    Iron(s);

    Assert.All(
      CornerRows,
      r => Assert.Equal(Turned(s, r, "red"), CodeAt(s.Foot(r)))
    );
    Assert.True(s.Furnace.FootComplete);
    Light(s);
  }

  // Fails when the irons' corner blocks are turned back into brick by a later lining (mutant: Corners puts the plain
  // brick over any block of the corner).
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void An_ironed_then_lined_foot_lights(string side) {
    Stood s = Stand(side);
    Iron(s);

    Line(s);

    Assert.All(
      CornerRows,
      r => Assert.Equal(Turned(s, r, "red"), CodeAt(s.Foot(r)))
    );
    Assert.True(s.Furnace.FootComplete);
    Light(s);
  }

  // Fails when a plain banded corner takes a banded look, a band unpaid, from a brick laid beside it (mutant: the
  // corner guard removed from BlockBandedBrick.Settle).
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_plain_corner_stays_plain_when_a_brick_is_laid_beside_it(
    string side
  ) {
    Stood s = Stand(side);
    Line(s);

    foreach (BlockPos at in s.Corners)
      foreach (BlockFacing face in BlockFacing.ALLFACES)
        _world
          .GetBlock(at)
          .OnNeighbourBlockChange(_world.World, at, at.AddCopy(face));

    Assert.All(s.Corners, at => Assert.Equal(PlainRed, CodeAt(at)));
    Assert.True(s.Rig.Missing == 0, s.Rig.MissingReport);
  }

  // Fails when a plain corner gives back other than its brick, or an ironed one loses its brick or its irons.
  [Fact]
  public void A_corner_gives_back_its_brick_broken_and_nothing_to_the_crowbar() {
    Stood s = Stand();
    Line(s);
    string[] Drops(BlockPos at) =>
      [
        .. _world
          .GetBlock(at)
          .GetDrops(_world.World, at, s.Player.Player)
          .Select(d => d.Collectible.Code.ToString()),
      ];

    foreach (BlockPos at in s.Corners) {
      Assert.False(BrickUnhoop.TryUnhoop(_world.World, s.Player.Player, at));
      Assert.Equal(PlainRed, CodeAt(at));
      Assert.Equal([Red], Drops(at));
    }

    Iron(s);

    foreach (BlockPos at in s.Corners) {
      Assert.False(BrickUnhoop.TryUnhoop(_world.World, s.Player.Player, at));
      string[] drops = Drops(at);
      Assert.Equal(Red, drops[0]);
      Assert.Contains("iiex:castbuckstay", drops);
    }
  }

  // Fails when a band on the foot of a standing furnace straps a side the hearth or a brick covers, or the crowbar
  // does not bring the foot back (mutant: BlockBandedBrick.IsOpen reads every side as open).
  [Fact]
  public void A_band_on_the_foot_shows_on_its_open_sides_and_comes_off() {
    Stood s = Stand();
    BlockPos At(int x, int z) => s.Furnace.Pos.AddCopy(x, 2, z);
    var slot = new DummySlot(new ItemStack(Item("iiex:band"), 2));

    Assert.True(
      ItemBand.TryBand(
        _world.World,
        slot,
        new BlockSelection { Position = At(3, -2) },
        false,
        true,
        out string failure
      ),
      failure
    );

    Assert.Equal(1, slot.StackSize);
    Assert.Equal(
      [
        "iiex:bandedbrick-face-red-n",
        "iiex:bandedbrick-face-red-n",
        "iiex:bandedbrick-corner-red-n",
        "iiex:bandedbrick-face-red-e",
        "iiex:bandedbrick-corner-red-e",
        "iiex:bandedbrick-face-red-s",
        "iiex:bandedbrick-face-red-s",
      ],
      new[]
      {
        (2, -2),
        (3, -2),
        (4, -2),
        (4, -1),
        (4, 0),
        (3, 0),
        (2, 0),
      }.Select(c => CodeAt(At(c.Item1, c.Item2)))
    );
    Assert.True(s.Rig.Missing == 0, s.Rig.MissingReport);

    Assert.True(
      BrickUnhoop.TryUnhoop(_world.World, s.Player.Player, At(3, -2))
    );
    Assert.True(s.Rig.Missing == 0, s.Rig.MissingReport);
  }

  // Fails when StackFoot.Read finds no brick under a band, or the casing takes the band's place and drops none.
  [Fact]
  public void The_irons_go_over_a_banded_foot_and_its_band_drops() {
    Stood s = Stand();
    Line(s);
    var slot = new DummySlot(new ItemStack(Item("iiex:band"), 1));
    Assert.True(
      ItemBand.TryBand(
        _world.World,
        slot,
        new BlockSelection { Position = s.Furnace.Pos.AddCopy(3, 2, -2) },
        false,
        true,
        out string failure
      ),
      failure
    );
    _world.World.ClearReceivedCalls();

    Iron(s);

    Assert.True(s.Rig.Missing == 0, s.Rig.MissingReport);
    _world
      .World.Received(1)
      .SpawnItemEntity(
        Arg.Is<ItemStack>(i =>
          i.Collectible.Code.Path == "band" && i.StackSize == 1
        ),
        Arg.Any<BlockPos>(),
        Arg.Any<Vec3d>()
      );
  }

  // Fails when the irons refuse a lined and strapped wall brick, lose its lining, or drop none of its iron (mutants:
  // StackFoot.Straps answers false for a lined brick; Read calls the strapped brick unlined).
  [Theory]
  [InlineData("iiex:bandedbrick-linedface-red-n", "band")]
  [InlineData("iiex:hoopedbrick-linedface-red-n", "hoop")]
  public void The_irons_keep_the_lining_of_a_strapped_wall(
    string strapped,
    string iron
  ) {
    StackFoot.Row wall = StackFoot.Rows.Single(r =>
      r.Cell.Equals(new Vec3i(3, 2, -2))
    );
    Stood s = Stand(laid: r => r == wall ? strapped : null);
    Assert.Equal(strapped, CodeAt(s.Foot(wall)));
    _world.World.ClearReceivedCalls();

    Assert.True(
      Fit(s, "iiex:castplate-casing", wall.Cell, out string failure, out _),
      failure
    );

    Assert.Equal(
      StackFoot.CodeFor(
        wall.Kind + StackFoot.LinedSuffix,
        "n",
        FurnaceCasing.PlatesFit,
        "red"
      ),
      CodeAt(s.Foot(wall))
    );
    _world
      .World.Received(1)
      .SpawnItemEntity(
        Arg.Is<ItemStack>(i =>
          i.Collectible.Code.Path == iron && i.StackSize == 1
        ),
        Arg.Any<BlockPos>(),
        Arg.Any<Vec3d>()
      );
  }

  // Fails when a refractory corner is banded by the trowel or the irons refuse it.
  [Fact]
  public void A_refractory_corner_is_left_and_takes_the_irons() {
    Stood s = Stand(laid: r => CornerRows.Contains(r) ? Tier1 : null);

    Line(s);
    Assert.All(s.Corners, at => Assert.Equal(Tier1, CodeAt(at)));
    Iron(s);

    Assert.All(
      CornerRows,
      r => Assert.Equal(Turned(s, r, "tier1"), CodeAt(s.Foot(r)))
    );
    Light(s);
  }

  // Fails when a plain corner of a second colour is not counted (mutant: the plain clause removed from Read).
  [Fact]
  public void A_plain_corner_of_a_second_colour_is_two_bricks() {
    StackFoot.Row odd = CornerRows[0];
    Stood s = Stand(laid: r => r == odd ? Tan : null);
    Line(s);
    Assert.Equal("iiex:bandedbrick-plain-tan", CodeAt(s.Foot(odd)));

    Assert.False(
      Fit(
        s,
        "iiex:castplate-casing",
        new Vec3i(3, 2, -2),
        out string failure,
        out object[] args
      )
    );

    Assert.Equal(CasingFit.TwoBricksCode, failure);
    Assert.Contains("puddling-footbrick-red", (string)args[0]);
  }

  // Fails when the trowel closes a corner of a shaft furnace with a brick its legend refuses, at once or after a
  // change beside it.
  [Theory]
  [InlineData("blast")]
  [InlineData("cupola")]
  public void A_shaft_furnace_takes_its_closed_corners(string name) {
    bool blast = name == "blast";
    LiningFurnace furnace = blast ? LiningFurnace.Blast : LiningFurnace.Cupola;
    BlockPos pos = Site();
    BlockEntityMultiblockStructure anchor = blast
      ? new BlockEntityBlastFurnaceCold()
      : new BlockEntityCupolaFurnace();
    anchor.Pos = pos;
    anchor.Block = Get(
      blast ? "iiex:furnace-coldblasthearth-n" : "iiex:furnace-cupolahearth-n"
    );
    _world.Place(pos, anchor.Block, anchor);
    _world.Attach(anchor);
    StructureRig rig = StructureRig.Around(_world, anchor, 0);
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Creative;
    player.ActiveSlot.Itemstack = new ItemStack(Item("iiex:trowel-iron"));
    int closed = 0;

    foreach (int y in furnace.Corners.Select(c => c.At.Y).Distinct()) {
      List<BlockPos> corners =
      [
        .. furnace
          .Corners.Where(c => c.At.Y == y)
          .Select(c => pos.AddCopy(c.At.X, c.At.Y, c.At.Z)),
      ];
      List<BlockPos> cells =
      [
        .. furnace
          .CellsOf(y)
          .Select(c => pos.AddCopy(c.Pos.X, c.Pos.Y, c.Pos.Z)),
      ];
      foreach (BlockPos at in cells.Concat(corners))
        Lay(at, Red);
      Assert.True(
        LiningAct.TryLine(
          _world.World,
          player.Player,
          cells[0],
          out string failure
        ),
        failure
      );
      foreach (BlockPos at in corners)
        foreach (BlockFacing face in BlockFacing.ALLFACES)
          _world
            .GetBlock(at)
            .OnNeighbourBlockChange(_world.World, at, at.AddCopy(face));

      foreach (BlockPos at in corners) {
        string wanted = rig.Cells.Single(c => c.Pos.Equals(at)).Wanted;
        Assert.StartsWith("iiex:bandedbrick-", CodeAt(at));
        Assert.True(
          WildcardUtil.Match(
            new AssetLocation(wanted),
            new AssetLocation(CodeAt(at))
          ),
          $"{CodeAt(at)} at {at} refused by {wanted}"
        );
        closed++;
      }
    }

    Assert.Equal(furnace.Corners.Count, closed);
    Assert.NotEqual(0, closed);
  }
}
