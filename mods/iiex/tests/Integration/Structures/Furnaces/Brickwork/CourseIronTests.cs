using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The course iron verbs against a part that answers for itself: two cells, its principal and one filler.</summary>
public class CourseIronTests {
  private sealed class FakePart : BlockEntity, ICourseIron {
    public CourseIron Iron;
    public CourseIron? Filled;
    public string? Refusal;
    public string? Kept;
    public readonly List<CourseIron> Laid = [];

    public IReadOnlyList<BlockPos> Course(BlockPos cell) =>
      [Pos.Copy(), Pos.EastCopy()];

    public CourseIron IronAt(BlockPos cell) =>
      cell.Equals(Pos) ? Iron : Filled ?? Iron;

    public CourseAnswer Asks(BlockPos cell, CourseIron iron) => new(Refusal);

    public void Set(BlockPos cell, CourseIron iron) {
      Laid.Add(iron);
      Iron = iron;
    }

    public string? KeepsIron(BlockPos cell) => Kept;
  }

  private static (TestWorld World, FakePart Part) Standing() {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    var part = new FakePart();
    var pos = new BlockPos(0, 16, 0);
    world.Place(
      pos,
      TestBlocks.Configure(new Block(), "iiex:fakepart", 90),
      part
    );
    world.PlaceFiller(pos.EastCopy(), principal: pos);
    return (world, part);
  }

  private static ItemSlot Bands(TestWorld world) =>
    new DummySlot(new ItemStack(world.RegisterItem("iiex:band"), 2));

  private static BlockSelection Filler(FakePart part) =>
    new() { Position = part.Pos.EastCopy() };

  [Theory]
  [InlineData(CourseIron.Band, "iiex:band")]
  [InlineData(CourseIron.SmallBand, "iiex:band-thin")]
  [InlineData(CourseIron.Hoop, "iiex:hoop")]
  [InlineData(CourseIron.ThinHoop, "iiex:hoop-thin")]
  public void ItemCode_AndOf_AreInverse(CourseIron iron, string code) {
    Assert.Equal(code, CourseIrons.ItemCode(iron));
    Assert.Equal(iron, CourseIrons.Of(new TestWorld().RegisterItem(code)));
  }

  [Fact]
  public void OtherItems_AreNoIron() {
    Assert.Null(CourseIrons.ItemCode(CourseIron.None));
    Assert.Equal(
      CourseIron.None,
      CourseIrons.Of(new TestWorld().RegisterItem("game:band"))
    );
  }

  [Fact]
  public void ARefusal_SpendsNothing() {
    var (world, part) = Standing();
    part.Refusal = "iiex-fake-refusal";
    ItemSlot slot = Bands(world);

    bool banded = ItemBand.TryBand(
      world.World,
      slot,
      Filler(part),
      false,
      true,
      out string code
    );

    Assert.False(banded);
    Assert.Equal("iiex-fake-refusal", code);
    Assert.Equal(2, slot.StackSize);
    Assert.Empty(part.Laid);
  }

  [Fact]
  public void ABand_IsSetOnceForTheCourse_FromEitherCell() {
    var (world, part) = Standing();
    ItemSlot slot = Bands(world);

    var (change, _) = ItemBand.Preview(world.World, part.Pos.EastCopy());
    bool banded = ItemBand.TryBand(
      world.World,
      slot,
      Filler(part),
      false,
      true,
      out _
    );

    Assert.True(banded);
    Assert.Equal(
      [part.Pos.ToString(), part.Pos.EastCopy().ToString()],
      change.Select(p => p.ToString()).Order()
    );
    Assert.Equal([CourseIron.Band], part.Laid);
    Assert.Equal(1, slot.StackSize);
  }

  [Fact]
  public void TheCrowbar_GivesBackTheIronThePartCarries() {
    var (world, part) = Standing();
    part.Iron = CourseIron.SmallBand;
    world.RegisterItem("iiex:band");
    world.RegisterItem("iiex:band-thin");
    var player = world.Player();
    player.Hold(CrowbarTool.In(world));

    Assert.True(
      BrickUnhoop.TryUnhoop(world.World, player.Player, part.Pos.EastCopy())
    );

    Assert.Equal(CourseIron.None, part.Iron);
    Assert.Equal(
      ["iiex:band-thin"],
      player
        .Hotbar.Select(s => s.Itemstack?.Collectible.Code.ToString())
        .Where(c => c?.StartsWith("iiex:") == true)
    );
  }

  [Fact]
  // Fails when a part that wears two irons gives one back for both.
  public void TheCrowbar_GivesEachIronOfAPartOnce() {
    var (world, part) = Standing();
    part.Iron = CourseIron.SmallBand;
    part.Filled = CourseIron.Hoop;
    world.RegisterItem("iiex:band-thin");
    world.RegisterItem("iiex:hoop");
    var player = world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Hold(CrowbarTool.In(world));

    Assert.True(BrickUnhoop.TryUnhoop(world.World, player.Player, part.Pos));

    Assert.Equal(
      [("iiex:band-thin", 1), ("iiex:hoop", 1)],
      player
        .Hotbar.Where(s => s.Itemstack?.Collectible.Code.Domain == "iiex")
        .Select(s => (s.Itemstack!.Collectible.Code.ToString(), s.StackSize))
        .Order()
    );
  }

  [Fact]
  public void AKeptIron_StaysAndSaysWhy() {
    var (world, part) = Standing();
    part.Iron = CourseIron.Band;
    part.Kept = "iiex-fake-kept";
    world.RegisterItem("iiex:band");
    var player = world.Player();
    player.Hold(CrowbarTool.In(world));

    Assert.False(
      BrickUnhoop.TryUnhoop(world.World, player.Player, part.Pos.EastCopy())
    );

    Assert.Empty(part.Laid);
    Assert.DoesNotContain(
      player.Hotbar,
      s => s.Itemstack?.Collectible.Code.ToString() == "iiex:band"
    );
    player
      .ServerPlayer!.Received(1)
      .SendIngameError("iiex-fake-kept", Arg.Any<string>());
  }
}
