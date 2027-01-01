using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using IronIndustryExpanded.Structures.Furnaces.SmokeStack;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Smoke stacks laid brick by brick in the loaded game, and the flues and fires joined to them. A shaft is written
/// foot up, a letter a course: <c>b</c> small bands, <c>h</c> thin hoops, <c>B</c> bands, <c>H</c> wide hoops, a dot for bare
/// brick.</summary>
public static class SmokeStackSite {
  /// <summary>The loaded game its class's stacks stand in; the class is of <see cref="ItemViewsCollection"/>.</summary>
  public sealed class Loaded : IDisposable {
    public static TestWorld Current { get; private set; } = null!;

    public Loaded() {
      Current = ItemViewsCollection.LoadIiex();
      foreach (
        Block block in Current.World.Blocks.Where(b =>
          b?.Code?.Path is { } path
          && (path.StartsWith("bandedbrick") || path.StartsWith("hoopedbrick"))
        )
      )
        block.OnLoadedNative(Current.Api);
      Current
        .Accessor.When(a => a.TriggerNeighbourBlockUpdate(Arg.Any<BlockPos>()))
        .Do(ci => Current.NotifyNeighbours(ci.Arg<BlockPos>()));
    }

    public void Dispose() {
      Current.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  internal static TestWorld World => Loaded.Current;

  internal const string Red = "game:brickcourse-four-running-red";
  internal const int Foot = 3;

  private static int _site;

  internal static BlockPos Origin() => new(5008 + 128 * _site++, 100, 5008);

  internal static Block Named(string code) =>
    World.World.GetBlock(new AssetLocation(code))
    ?? throw new ArgumentException(code);

  /// <summary>A smoke stack at its intake; x runs to the right and z back, seen from the front.</summary>
  internal sealed record Stack(BlockPos Intake, string Side) {
    public BlockPos At(int x, int y, int z) {
      Vec3i off = ExOrientation.RotateOffset(
        x,
        y,
        z,
        ExOrientation.AngleFromSide(Side)
      );
      return Intake.AddCopy(off.X, off.Y, off.Z);
    }

    public BlockEntitySmokeStackIntake Entity =>
      Assert.IsType<BlockEntitySmokeStackIntake>(World.GetBlockEntity(Intake));

    public List<BlockPos> Course(int course) =>
      [
        .. from z in Enumerable.Range(0, 3)
        from x in Enumerable.Range(-1, 3)
        where (x, z) != (0, 1)
        select At(x, Foot + course, z),
      ];

    public IEnumerable<BlockPos> Base() =>
      from y in Enumerable.Range(-1, 4)
      from z in Enumerable.Range(0, 3)
      from x in Enumerable.Range(-1, 3)
      where y == -1 || (x, z) != (0, 1)
      where (x, y, z) != (0, 0, 0)
      select At(x, y, z);

    public List<BlockPos> SideOpenings() =>
      [
        .. from y in Enumerable.Range(0, 3)
        from x in new[] { -1, 1 }
        select At(x, y, 1),
      ];

    // With a stack, as a player sets it: the accessor runs OnBlockPlaced for no other.
    public void SetIntake() {
      Block block = Named($"iiex:smokestack-intake-red-{Side}");
      World.Accessor.SetBlock(block.BlockId, Intake, new ItemStack(block));
      World.NotifyNeighbours(Intake);
    }

    public Stack Lay(string shaft) {
      foreach (BlockPos at in Base())
        Set(at, Red);
      for (int c = 0; c < shaft.Length; c++) {
        foreach (BlockPos at in Course(c))
          Set(at, Red);
        if (shaft[c] != '.')
          Assert.Equal((true, 1), Spend(shaft[c], Course(c)[0]));
      }
      return this;
    }

    public bool Whole() {
      World.AdvanceBlockEntityTime(Entity.CompletionTickMs * 2);
      return Entity.StructureComplete;
    }

    public string Info() {
      using IDisposable lang = RealLang.Use("en");
      StringBuilder text = new();
      Entity.GetBlockInfo(World.Player().Player, text);
      return text.ToString().Replace("\r", "").TrimEnd('\n');
    }

    public string Kinds(int course) =>
      string.Join(' ', Course(course).Select(p => World.GetBlock(p).Code.Path));
  }

  internal static void Set(BlockPos at, string? code) {
    World.Accessor.SetBlock(code == null ? 0 : Named(code).BlockId, at);
    World.NotifyNeighbours(at);
  }

  internal static (bool Done, int Spent) Spend(char iron, BlockPos at) =>
    Iron(iron, at) is var (done, _, spent) ? (done, spent) : default;

  internal static (bool Done, string Code, int Spent) Iron(
    char iron,
    BlockPos at
  ) {
    bool thin = char.IsLower(iron),
      hoop = iron is 'h' or 'H';
    ItemStack stack = new(
      World.World.GetItem(
        new AssetLocation(
          $"iiex:{(hoop ? "hoop" : "band")}{(thin ? "-thin" : "")}"
        )
      ),
      2
    );
    DummySlot slot = new(stack);
    BlockSelection sel = new() { Position = at };
    string code;
    bool done = hoop
      ? ItemHoop.TryHoop(World.World, slot, sel, thin, false, true, out code)
      : ItemBand.TryBand(World.World, slot, sel, false, true, out code);
    return (done, code, 2 - (slot.Itemstack?.StackSize ?? 0));
  }

  internal static bool TakeIron(BlockPos at) =>
    BrickUnhoop.TryUnhoop(World.World, World.Player().Player, at);

  /// <summary>Irons <paramref name="code"/> dropped while a player breaks <paramref name="broken"/>.</summary>
  internal static int IronDropped(
    string code,
    EnumGameMode mode,
    params BlockPos[] broken
  ) {
    TestPlayer player = World.Player();
    player.GameMode = mode;
    World.World.ClearReceivedCalls();
    foreach (BlockPos at in broken) {
      World.GetBlock(at).OnBlockBroken(World.World, at, player.Player);
      Assert.Equal(0, World.GetBlock(at).BlockId);
      World.NotifyNeighbours(at);
    }
    return Spawned(code);
  }

  internal static int Spawned(string code) =>
    World
      .World.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnItemEntity)
      )
      .Select(c => c.GetArguments()[0])
      .OfType<ItemStack>()
      .Where(s => s.Collectible.Code.Path == code)
      .Sum(s => s.StackSize);

  /// <summary>Irons <paramref name="code"/> the crowbar gives back from <paramref name="cells"/>.</summary>
  internal static int IronBack(string code, IEnumerable<BlockPos> cells) {
    TestPlayer player = World.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Hold(CrowbarTool.In(World));
    foreach (BlockPos at in cells)
      BrickUnhoop.TryUnhoop(World.World, player.Player, at);
    return player
      .Hotbar.Where(s => s.Itemstack?.Collectible.Code.Path == code)
      .Sum(s => s.StackSize);
  }

  /// <summary>Irons <paramref name="code"/> dropped by the tick after one blast takes <paramref name="taken"/>.</summary>
  internal static int Blown(string code, params BlockPos[] taken) {
    World.World.ClearReceivedCalls();
    foreach (BlockPos at in taken)
      World
        .GetBlock(at)
        .OnBlockExploded(World.World, at, at, EnumBlastType.EntityBlast, null!);
    World.World.BulkBlockAccessor.Commit();
    foreach (BlockPos at in taken)
      World.NotifyNeighbours(at);
    World.FireBlockEntityTicks(0.05f);
    return Spawned(code);
  }

  internal static Stack Stand(string side = "n") {
    Stack stack = new(Origin(), side);
    stack.SetIntake();
    return stack;
  }

  internal sealed class Fire(FlueOpening opening) : Block, IFlueAnswer {
    public FlueOpening Opening { get; set; } = opening;

    public FlueOpening? FlueOpeningAt(
      IBlockAccessor blocks,
      BlockPos principal,
      BlockPos cell,
      BlockFacing face
    ) => cell.Equals(Opening.Cell) && face == Opening.Face ? Opening : null;
  }

  private static int _fire = 9700;

  // Letters: h a lit hood of 40 kW, f a lit hollow fire, s a lit one with its bricks in,
  // x one that is out, b a lit boiler.
  internal static Fire SetFire(char letter, BlockPos at, BlockFacing face) {
    int id = _fire++;
    var fire = new Fire(
      new FlueOpening(
        letter switch {
          'h' => FlueOpeningKind.Hood,
          'b' => FlueOpeningKind.Boiler,
          _ => FlueOpeningKind.Fire,
        },
        at,
        face,
        letter != 'x',
        letter == 'b' ? 288f : 300f,
        HeatKw: letter == 'h' ? 40f : 0f,
        PassesAir: letter != 's'
      )
    );
    TestBlocks.Configure(fire, $"test:fire{id}", id);
    World.Register(fire);
    World.Place(at, fire);
    World.NotifyNeighbours(at);
    return fire;
  }

  // A flue straight out of a side opening, a fire behind it at every third block from the second on.
  internal static List<Fire> Join(
    Stack stack,
    int side,
    int y,
    string fires,
    bool open = false
  ) {
    int length = 3 * fires.Length;
    for (int k = 1; k <= length; k++)
      Set(stack.At(side * k, y, 1), "iiex:flue-straight-red-we");
    if (!open)
      Set(stack.At(side * (length + 1), y, 1), Red);
    List<Fire> lit =
    [
      .. fires.Select(
        (f, i) =>
          SetFire(f, stack.At(side * (3 * i + 2), y, 2), BlockFacing.NORTH)
      ),
    ];
    for (int k = 1; k <= length; k++)
      FlueJoining.Join(World, stack.At(side * k, y, 1));
    return lit;
  }

  // The front is an open end with nothing against it.
  internal static Stack Closed(string shaft, string side = "n") {
    Stack stack = Stand(side).Lay(shaft);
    Set(stack.At(0, 0, -1), Red);
    return stack;
  }

  internal static SmokeStackDraught Tick(Stack stack) {
    World.AdvanceBlockEntityTime(2000);
    return Assert.IsType<SmokeStackDraught>(stack.Entity.Draught);
  }

  // Runs are written west and east from the lowest level up, a plus after one with an open end.
  internal static List<Fire>[] JoinAll(Stack stack, string joined) =>
    [
      .. joined
        .Split(' ')
        .Select(
          (r, i) =>
            Join(
              stack,
              i % 2 == 0 ? -1 : 1,
              i / 2,
              r.TrimEnd('+'),
              r.EndsWith('+')
            )
        ),
    ];

  internal static float ShareOf(Stack stack, Fire fire) =>
    stack.Entity.Draught!.ShareAt(fire.Opening.Cell, fire.Opening.Face);

  internal static SimpleParticleProperties[] Smoke(Stack stack) {
    World.World.ClearReceivedCalls();
    stack.Entity.EmitSmoke();
    return
    [
      .. World
        .World.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
        )
        .Select(c => c.GetArguments()[0])
        .OfType<SimpleParticleProperties>(),
    ];
  }
}
