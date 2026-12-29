using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cold blast furnace forms only from finished parts: the hearth part at its last stage, the top
/// part's cell likewise, and the tuyeres read off the hearth's nozzle cells when it completes.</summary>
public class ColdBlastFormTests {
  private const int MonitorMs = 3000;

  private sealed class Scene {
    public readonly TestWorld World = new();
    public readonly BlockEntityBlastFurnaceCold Furnace;
    public readonly StructureRig Structure;
    public readonly BlockEntityTunnelDoor Door;

    public Scene(int bare = -1) {
      World.World.Side.Returns(EnumAppSide.Server);
      Furnace = new BlockEntityBlastFurnaceCold {
        Pos = new BlockPos(0, 16, 0),
        Block = TestBlocks.Configure(
          new Block(),
          "iiex:furnace-coldblasthearth-n",
          1,
          ("side", "north")
        ),
      };
      World.Place(Furnace.Pos, Furnace.Block, Furnace);
      World.Attach(Furnace);
      FurnaceLayoutRig.BandHearth(Furnace);
      if (bare is >= 0 and < ColdBlastHearthLayout.BandGroups)
        Furnace.SetBanded(bare, false);
      Structure = StructureRig.Around(
        World,
        Furnace,
        BlockColdBlastHearth.Definitions("iiex").Single(),
        0
      );
      var (pos, wanted) = Structure.Cells.Single(c =>
        c.Wanted == ColdBlastFurnaceLayout.TopCode
      );
      Block block = TestBlocks.Configure(
        new BlockColdBlastTop(),
        wanted,
        80,
        ("side", "n")
      );
      Door = new BlockEntityTunnelDoor { Pos = pos.Copy(), Block = block };
      World.Place(pos, block, Door);
      World.Attach(Door);
      Door.OnBlockPlaced();
      FurnaceLayoutRig.BandTop(Door);
      int top = bare - ColdBlastHearthLayout.BandGroups;
      if (top >= 0)
        Door.Set(Door.Pos.UpCopy(top), CourseIron.None);
      if (bare < 0)
        Structure.Complete();
      else
        Structure.Raise();
    }

    public void Monitor() => World.AdvanceBlockEntityTime(MonitorMs);

    public IReadOnlyList<BlockPos> Tuyeres =>
      (IReadOnlyList<BlockPos>)ReflectionHelpers.GetField(Furnace, "_tuyeres")!;
  }

  private static ExRightClickConstruction Build(BlockEntity be, int completed) {
    var construction = new ExRightClickConstruction {
      Stages =
      [
        new ExConstructionStage { Name = "north-tuyere" },
        new ExConstructionStage { Name = "south-tuyere" },
      ],
      CurrentCompletedStage = completed,
    };
    var rcc = new ExRightClickConstructable(be);
    ReflectionHelpers.SetField(rcc, "rcc", construction);
    ReflectionHelpers.SetField(rcc, "Api", be.Api);
    be.Behaviors.Add(rcc);
    return construction;
  }

  // Fails when a hearth part below its last stage still counts as the furnace's core cell.
  [Fact]
  public void UnfinishedHearth_DoesNotForm() {
    var scene = new Scene();
    ExRightClickConstruction hearth = Build(scene.Furnace, completed: 0);

    scene.Monitor();

    Assert.False(scene.Furnace.StructureComplete);
    Assert.True(scene.Structure.Missing == 1, scene.Structure.MissingReport);
    Assert.Contains("is at stage 0", scene.Structure.MissingReport);

    hearth.CurrentCompletedStage = 1;
    scene.Monitor();

    Assert.True(scene.Furnace.StructureComplete, scene.Structure.MissingReport);
    Assert.Equal(0, scene.Structure.Missing);
  }

  // Fails when a part standing on the top cell below its last stage still counts as the top part.
  [Fact]
  public void UnfinishedTop_DoesNotForm() {
    var scene = new Scene();
    ExRightClickConstruction top = Build(scene.Door, completed: 0);

    scene.Monitor();

    Assert.False(scene.Furnace.StructureComplete);
    Assert.True(scene.Structure.Missing == 1, scene.Structure.MissingReport);
    Assert.Contains(
      scene.Structure.Cell(-1, 10, 0).ToString(),
      scene.Structure.MissingReport
    );

    top.CurrentCompletedStage = 1;
    scene.Monitor();

    Assert.True(scene.Furnace.StructureComplete, scene.Structure.MissingReport);
  }

  // Fails when a furnace forms with a course bare or the line is not at the part's own cell (mutants: the hearth's
  // courses alone counted, the top's reason at the furnace's cell, the turned cell not asked for its reason).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  [InlineData(5)]
  [InlineData(6)]
  [InlineData(7)]
  public void AnyIronMissing_DoesNotForm(int bare) {
    var scene = new Scene(bare);

    scene.Monitor();

    bool hearth = bare < ColdBlastHearthLayout.BandGroups;
    BlockPos part = hearth ? scene.Furnace.Pos : scene.Door.Pos;
    BlockPos other = hearth ? scene.Door.Pos : scene.Furnace.Pos;
    Assert.False(scene.Furnace.StructureComplete);
    Assert.True(scene.Structure.Missing == 1, scene.Structure.MissingReport);
    Assert.Contains(part.ToString(), scene.Structure.MissingReport);
    Assert.Equal(
      hearth
        ? Lang.Get(IiexLang.BfInfoUnbanded, 1, 3)
        : Lang.Get(IiexLang.BfInfoTopunbanded, 1, 5),
      (string?)ReflectionHelpers.Invoke(scene.Furnace, "UnfinishedReason", part)
    );
    Assert.Null(
      ReflectionHelpers.Invoke(scene.Furnace, "UnfinishedReason", other)
    );
  }

  // Fails when completing does not rescan the tuyeres: they stay empty after the parts are finished.
  [Fact]
  public void Formed_FromParts() {
    var scene = new Scene();
    ExRightClickConstruction hearth = Build(scene.Furnace, completed: 1);
    ExRightClickConstruction top = Build(scene.Door, completed: 1);
    scene.Monitor();
    ReflectionHelpers.SetField(scene.Furnace, "_tuyeres", new List<BlockPos>());
    hearth.CurrentCompletedStage = 0;
    top.CurrentCompletedStage = 0;
    scene.Monitor();
    Assert.False(scene.Furnace.StructureComplete);
    Assert.Empty(scene.Tuyeres);

    hearth.CurrentCompletedStage = 1;
    top.CurrentCompletedStage = 1;
    scene.Monitor();

    Assert.True(scene.Furnace.StructureComplete, scene.Structure.MissingReport);
    Assert.Equal(0, scene.Structure.Missing);
    Assert.Equal(
      [scene.Structure.Cell(0, 2, -2), scene.Structure.Cell(0, 2, 2)],
      scene.Tuyeres.OrderBy(p => p.Z).ToArray()
    );
  }

  #region A furnace standing in full refractory brick

  // The four cells of y9 round the throat, which stand in refractory with the 56 of the wall.
  private static readonly (int X, int Z)[] Throat =
  [
    (0, -1),
    (0, 1),
    (-1, 0),
    (1, 0),
  ];

  private const string Refractory = "game:refractorybricks-good-tier1";
  private const string Common = "game:claybricks-good-fire";
  private const string LinedFace = "iiex:bandedbrick-linedface-fire-n";

  private static List<BlockPos> Sixty(StructureRig rig) =>
    [
      .. rig.Cells.Where(c => c.Wanted == IiexCodes.Lining).Select(c => c.Pos),
      .. Throat.Select(t => rig.Cell(t.X, 9, t.Z)),
    ];

  // The eight cells of y6 and y7 that show outside, in the middle of the faces.
  private static List<BlockPos> Middles(StructureRig rig, int y) =>
    [
      rig.Cell(0, y, -2),
      rig.Cell(0, y, 2),
      rig.Cell(-2, y, 0),
      rig.Cell(2, y, 0),
    ];

  private static void Lay(
    ColdBlastFurnaceRig scene,
    IEnumerable<BlockPos> cells,
    string code
  ) {
    Block? block = scene.World.World.GetBlock(new AssetLocation(code));
    if (block == null || block.Id == 0) {
      int id = 600;
      while (scene.World.World.GetBlock(id).Id != 0)
        id++;
      block = TestBlocks.Configure(
        code.Contains("bandedbrick") ? new BlockBandedBrick() : new Block(),
        code,
        id
      );
      scene.World.Register(block);
    }
    foreach (BlockPos at in cells)
      scene.World.Place(at, block);
  }

  // Charged, blown in and firing, with the sixty cells in full refractory brick.
  private static ColdBlastFurnaceRig LitInRefractory(
    string side,
    int topQuarter
  ) {
    var scene = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      side: side,
      topQuarter: topQuarter
    ).PressuriseBlast();
    Assert.Equal(60, Sixty(scene.Structure).Distinct().Count());
    Lay(scene, Sixty(scene.Structure), Refractory);
    scene.BlowIn();
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Firing, 30) > 0,
      scene.Structure.MissingReport
    );
    return scene;
  }

  private static string Saved(BlockEntity be) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    return tree.ToJsonToken();
  }

  private static List<string> Standing(ColdBlastFurnaceRig scene) =>
    [
      .. scene.Structure.Cells.Select(c =>
        scene.World.GetBlock(c.Pos).Code?.ToString() ?? "air"
      ),
    ];

  // Fails when a furnace standing in full refractory brick is lost on load: a wall or a throat cell no longer
  // taking it (mutants: the refractory codes dropped from IiexCodes.Lining, or from IiexCodes.StackFill).
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_lit_furnace_in_full_refractory_loads_whole_and_blown(
    string side
  ) {
    var scene = LitInRefractory(side, topQuarter: 2);
    List<string> before = Standing(scene);
    string saved = Saved(scene.Core);

    var loaded = (BlockEntityBlastFurnaceCold)
      scene.World.Reload(scene.Core.Pos)!;
    Assert.Equal(saved, Saved(loaded));

    scene.RunLive(
      10,
      _ => Assert.True(loaded.StructureComplete, "lost after the load")
    );

    Assert.True(loaded.BlownIn);
    Assert.True(loaded.BlastPassing);
    Assert.NotEqual(FurnaceState.Idle, loaded.State);
    Assert.Equal(before, Standing(scene));

    string again = Saved(loaded);
    Assert.Equal(again, Saved(scene.World.Reload(loaded.Pos)!));
  }

  // Fails when the middle cells of y6 and y7, swapped for common brick and lined while the furnace burns, do not
  // count again at the next check, or a bare one leaves it whole.
  [Fact]
  public void A_swap_under_fire_is_whole_again_at_the_next_check() {
    var scene = LitInRefractory("north", topQuarter: 0);
    List<BlockPos> eight =
    [
      .. Middles(scene.Structure, 6),
      .. Middles(scene.Structure, 7),
    ];

    Lay(scene, eight, Common);
    scene.RunLive(3);
    Assert.False(scene.Core.StructureComplete);
    Assert.NotEqual(FurnaceState.Idle, scene.State);

    Lay(scene, eight, LinedFace);
    scene.RunLive(3);

    Assert.True(scene.Core.StructureComplete, scene.Structure.MissingReport);
    Assert.True(scene.Core.BlastPassing);
    Assert.NotEqual(FurnaceState.Idle, scene.State);
  }

  // Fails when a lit furnace with a wall cell and the brick behind it relaid bare is whole, or does not take the
  // blast again once lined.
  [Fact]
  public void A_breach_under_fire_is_mended_by_lining_it() {
    var scene = LitInRefractory("north", topQuarter: 0);
    BlockPos lining = scene.Structure.Cell(0, 3, -2);
    BlockPos behind = scene.Structure.Cell(0, 3, -3);
    var stack = scene.World.GetBlock(behind);

    scene.World.Accessor.SetBlock(0, lining);
    scene.World.Accessor.SetBlock(0, behind);
    scene.RunLive(3);
    Assert.False(scene.Core.StructureComplete);

    scene.World.Place(behind, stack);
    Lay(scene, [lining], Common);
    scene.RunLive(3);
    Assert.False(scene.Core.StructureComplete);
    Assert.NotEqual(FurnaceState.Idle, scene.State);

    Lay(scene, [lining], LinedFace);
    scene.RunLive(3);

    Assert.True(scene.Core.StructureComplete, scene.Structure.MissingReport);
    Assert.True(scene.Core.BlastPassing);
    Assert.NotEqual(FurnaceState.Idle, scene.State);
  }

  #endregion

  /// <summary>The swap and the breach by the player's own tools, on the game's blocks.</summary>
  [Collection(ItemViewsCollection.Name)]
  public class InTheLoadedGame : IClassFixture<InTheLoadedGame.Loaded> {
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

    private const string Banded = "iiex:bandedbrick-face-fire-n";

    private readonly TestWorld _world;

    public InTheLoadedGame(Loaded loaded) => _world = loaded.World;

    private static int _site;

    private Block Get(string code) =>
      _world.World.GetBlock(new AssetLocation(code))
      ?? throw new InvalidOperationException(code);

    private ItemStack Stack(string code, int count) =>
      new(
        _world.World.GetItem(new AssetLocation(code))
          ?? throw new InvalidOperationException(code),
        count
      );

    private static BlockSelection Aimed(BlockPos at) =>
      new() {
        Position = at.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      };

    private void Settle(IEnumerable<BlockPos> cells) {
      foreach (BlockPos at in cells)
        _world.GetBlock(at).OnNeighbourBlockChange(_world.World, at, at);
    }

    // A whole furnace with its stack and its top banded, the sixty cells full refractory brick of the three tiers in turn.
    private (BlockEntityBlastFurnaceCold, StructureRig) Standing() {
      var furnace = new BlockEntityBlastFurnaceCold {
        Pos = new BlockPos(
          3000 + System.Threading.Interlocked.Increment(ref _site) * 32,
          20,
          3000
        ),
        Block = Get("iiex:furnace-coldblasthearth-n"),
      };
      _world.Place(furnace.Pos, furnace.Block, furnace);
      _world.Attach(furnace);
      FurnaceLayoutRig.BandHearth(furnace);
      StructureRig rig = StructureRig.Around(_world, furnace, 0);

      List<BlockPos> sixty = Sixty(rig);
      for (int i = 0; i < sixty.Count; i++)
        rig.Occupy(
          sixty[i],
          Get($"game:refractorybricks-good-tier{1 + i % 3}")
        );
      List<BlockPos> stack = [];
      BlockPos top = rig.Cell(-1, 10, 0);
      foreach ((BlockPos at, string wanted) in rig.Cells) {
        if (wanted == IiexCodes.Stack) {
          rig.Occupy(at, Get(Banded));
          stack.Add(at);
        } else if (wanted == IiexCodes.StackFill && !sixty.Contains(at))
          rig.Occupy(at, Get(Common));
        else if (wanted == ExCodes.Filler)
          _world.Place(
            at,
            Get(ExCodes.Filler),
            new BlockEntityStructureFiller {
              Pos = at.Copy(),
              Principal = at.Y < top.Y ? furnace.Pos.Copy() : top.Copy(),
            }
          );
      }
      var door = new BlockEntityTunnelDoor {
        Pos = top.Copy(),
        Block = Get(ColdBlastFurnaceLayout.TopCode),
      };
      rig.Occupy(top, Get(ColdBlastFurnaceLayout.TopCode), door);
      door.OnBlockPlaced();
      FurnaceLayoutRig.BandTop(door);
      Settle(stack);
      rig.Complete();
      return (furnace, rig);
    }

    private TestPlayer Player() {
      var player = _world.Player();
      player.GameMode = EnumGameMode.Survival;
      player.ActiveSlot.Itemstack = Stack("iiex:trowel-iron", 1);
      player.Hotbar[1].Itemstack = Stack(
        "game:refractorybrick-fired-tier1",
        64
      );
      player.Hotbar[2].Itemstack = Stack("game:mortar", 16);
      return player;
    }

    private int BandCourse(BlockPos at) {
      var slot = new DummySlot(Stack("iiex:band", 8));
      Assert.True(
        ItemBand.TryBand(
          _world.World,
          slot,
          Aimed(at),
          false,
          true,
          out string failure
        ),
        failure
      );
      return 8 - slot.StackSize;
    }

    private void Light(BlockEntityBlastFurnaceCold furnace) {
      int round = furnace.Shaft().Round + 1;
      foreach (var (x, z) in furnace.ShaftColumns.Keys.ToList()) {
        ChargeColumn column = furnace.ChargeColumnAt(x, z)!;
        if (furnace.CrucibleUnits(x, z) is > 0 and var crucible)
          column.Push(
            "game:coke",
            crucible,
            20f,
            default,
            BlockEntityShaftFurnace.CrucibleRound
          );
        column.Push("game:coke", 2, 20f, default, round);
        column.Push("iiex:burden", 2, 20f, ColdBlastFurnaceScenes.Bed, round);
      }
      furnace.SyncChargeBlocks();
      BlowInRig.BlowIn(_world, furnace);
      Assert.True(furnace.BlownIn);
    }

    private void Check() => _world.AdvanceBlockEntityTime(3000);

    private static void WithToLineText(Action test) {
      TestLang
        .Service.Get("iiex:bf-info-toline", Arg.Any<object[]>())
        .Returns(ci => "toline " + string.Join('/', ci.Arg<object[]>()));
      try {
        test();
      } finally {
        TestLang
          .Service.Get("iiex:bf-info-toline", Arg.Any<object[]>())
          .Returns("iiex:bf-info-toline");
      }
    }

    // Fails when a broken refractory brick gives other than itself, the trowel bills the cells still in refractory
    // (mutant: LiningAct.Plan counts every cell of the course), or the mended furnace does not light.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void The_swap_to_lined_brick_pays_only_for_the_swapped_cells(
      int courses
    ) =>
      WithToLineText(() => {
        var (furnace, rig) = Standing();
        var player = Player();
        ItemStack crowbar = CrowbarTool.In(_world);
        int[] levels = [.. Enumerable.Range(6, courses)];
        List<BlockPos> swapped = [.. levels.SelectMany(y => Middles(rig, y))];
        var kept = Sixty(rig)
          .Except(swapped)
          .Select(at => (at, _world.GetBlock(at).Code.ToString()))
          .ToList();
        Assert.Equal(60 - swapped.Count, kept.Count);

        foreach (int y in levels)
          Assert.True(
            player.Interact(rig.Cell(-2, y, -2), crowbar, seconds: 1f)
          );
        Assert.Equal(
          courses,
          player
            .Hotbar.Where(s =>
              s.Itemstack?.Collectible.Code.ToString() == "iiex:band"
            )
            .Sum(s => s.StackSize)
        );

        foreach (BlockPos at in swapped) {
          Block full = _world.GetBlock(at);
          ItemStack drop = Assert.Single(
            full.GetDrops(_world.World, at, player.Player)
          );
          Assert.Equal(full.Code, drop.Collectible.Code);
          Assert.Equal(1, drop.StackSize);
          _world.Accessor.SetBlock(0, at);
          _world.Accessor.SetBlock(Get(Common).Id, at);
        }
        Check();

        Assert.False(furnace.StructureComplete);
        Assert.Contains($"toline {courses}/8", furnace.InfoText(null, false));

        player.ActiveSlot.Itemstack = Stack("iiex:trowel-iron", 1);
        foreach (int y in levels)
          Assert.True(
            LiningAct.TryLine(
              _world.World,
              player.Player,
              rig.Cell(0, y, -2),
              out string failure
            ),
            failure
          );
        Assert.Equal(64 - 6 * courses, player.Hotbar[1].StackSize);
        Assert.Equal(16 - courses, player.Hotbar[2].StackSize);
        Assert.DoesNotContain("toline", furnace.InfoText(null, true));

        foreach (int y in levels)
          Assert.Equal(1, BandCourse(rig.Cell(-2, y, -2)));
        Check();

        Assert.True(furnace.StructureComplete, rig.MissingReport);
        Assert.All(
          kept,
          k => Assert.Equal(k.Item2, _world.GetBlock(k.at).Code.ToString())
        );
        Light(furnace);
      });

    // Fails when the furnace forms over a bare hearth course, or does not count and name it
    // (mutant: UnfinishedReason asks nothing of the hearth part's lining).
    [Theory]
    [InlineData(1, 17, 2)]
    [InlineData(2, 21, 2)]
    public void The_furnace_forms_with_the_last_hearth_course_lined(
      int course,
      int bricks,
      int mortar
    ) =>
      WithToLineText(() => {
        var (furnace, rig) = Standing();
        var player = Player();
        Check();
        Assert.True(furnace.StructureComplete, rig.MissingReport);

        furnace = (BlockEntityBlastFurnaceCold)
          _world.Reload(
            furnace.Pos,
            tree =>
              tree.SetInt(
                "lined",
                ColdBlastHearthLayout.LinedCourses & ~(1 << course)
              )
          )!;
        int last = DefinitionStages.Last(BlockColdBlastHearth.Definitions);
        CupolaScenes.Stage(furnace, last + 1, last);
        Check();
        Assert.False(furnace.StructureComplete);
        Assert.Contains("toline 1/8", furnace.InfoText(null, false));

        Assert.True(
          LiningAct.TryLine(
            _world.World,
            player.Player,
            rig.Cell(0, course, -2),
            out string failure
          ),
          failure
        );
        Assert.Equal(64 - bricks, player.Hotbar[1].StackSize);
        Assert.Equal(16 - mortar, player.Hotbar[2].StackSize);
        Check();

        Assert.True(furnace.StructureComplete, rig.MissingReport);
        Assert.DoesNotContain("toline", furnace.InfoText(null, false));
      });

    // Fails when a breached lit furnace does not name the course to line (mutant: UnfinishedReason names none for a
    // lining cell), or the one relaid brick costs other than 2 and 1.
    [Fact]
    public void A_breach_relaid_in_common_brick_is_lined_for_two_and_one() =>
      WithToLineText(() => {
        var (furnace, rig) = Standing();
        var player = Player();
        Light(furnace);
        BlockPos lining = rig.Cell(0, 3, -2);
        BlockPos behind = rig.Cell(0, 3, -3);

        _world.Accessor.SetBlock(0, lining);
        _world.Accessor.SetBlock(0, behind);
        Check();
        Assert.False(furnace.StructureComplete);

        _world.Accessor.SetBlock(Get(Banded).Id, behind);
        Settle([behind]);
        _world.Accessor.SetBlock(Get(Common).Id, lining);
        Check();

        Assert.False(furnace.StructureComplete);
        Assert.True(furnace.BlownIn);
        Assert.Equal(1, rig.Missing);
        Assert.Contains("is at stage", rig.MissingReport);
        Assert.Contains("toline 1/8", furnace.InfoText(null, false));

        Assert.True(
          LiningAct.TryLine(
            _world.World,
            player.Player,
            lining,
            out string failure
          ),
          failure
        );
        Assert.Equal(62, player.Hotbar[1].StackSize);
        Assert.Equal(15, player.Hotbar[2].StackSize);
        Check();

        Assert.True(furnace.StructureComplete, rig.MissingReport);
      });

    #region A top saved before it took the chimney

    // The stage names a preview saved, by the number the alpha saved.
    private static readonly string[] OldStages =
    [
      "frame",
      "first-course",
      "second-course",
      "third-course",
      "bands",
      "shutter",
    ];

    private const string FireBrick = "game:burnedbrick-fire";

    // The tree an earlier release saved at stage `stage`: no kind of common brick, no claim, no iron.
    private static void AsSaved(ITreeAttribute tree, int stage, bool named) {
      tree.SetInt("currentStage", stage);
      if (named)
        tree.SetString("currentStageName", OldStages[stage]);
      else
        tree.RemoveAttribute("currentStageName");
      foreach (string key in new[] { "grown", "bands", "hoops" })
        tree.RemoveAttribute(key);
      var paid = new TreeAttribute();
      for (int course = 1; course <= Math.Min(stage, 3); course++) {
        paid.SetString($"brick{course}", "tier1");
        paid.SetString($"fire{course}", "fire");
      }
      if (stage >= 2)
        paid.SetString("wood", "oak");
      tree["wildcards"] = paid;
    }

    private BlockEntityTunnelDoor Load(
      BlockPos top,
      int stage,
      bool named = false
    ) =>
      (BlockEntityTunnelDoor)
        _world.Reload(top, tree => AsSaved(tree, stage, named))!;

    // The cells of the chimney an earlier release never held.
    private void FreeChimney(StructureRig rig) {
      foreach (BlockPos cell in Chimney(rig))
        _world.Accessor.SetBlock(0, cell);
    }

    private static BlockPos[] Chimney(StructureRig rig) =>
      [
        .. from y in new[] { 13, 14 }
        from x in Enumerable.Range(-1, 3)
        from z in Enumerable.Range(-1, 3)
        select rig.Cell(x, y, z),
      ];

    private static BlockPos TopOf(StructureRig rig) => rig.Cell(-1, 10, 0);

    private BlockEntityTunnelDoor LoneTop() {
      var top = new BlockPos(
        3000 + System.Threading.Interlocked.Increment(ref _site) * 32,
        30,
        3200
      );
      var door = new BlockEntityTunnelDoor {
        Pos = top,
        Block = Get(ColdBlastFurnaceLayout.TopCode),
      };
      _world.Place(top, door.Block, door);
      _world.Attach(door);
      door.OnBlockPlaced();
      return door;
    }

    private static TreeAttribute Tree(BlockEntity be) {
      var tree = new TreeAttribute();
      be.ToTreeAttributes(tree);
      return tree;
    }

    private void Run(int ticks) {
      for (int i = 0; i < ticks; i++)
        Check();
    }

    private int Cells(BlockEntityTunnelDoor door) =>
      ((BlockShaftTop)door.Block).ReservedCellsAt(_world.World, door.Pos).Count;

    private static string Info(BlockEntity be) {
      var sb = new System.Text.StringBuilder();
      be.GetBlockInfo(null!, sb);
      return sb.ToString();
    }

    // Fails when an old top loads at another stage, without its brick's kind or its bands (mutants: no row for a
    // gone stage, OldBrick null).
    [Theory]
    [InlineData(0, false, "frame", 0)]
    [InlineData(1, false, "first-course", 0)]
    [InlineData(2, false, "second-course", 0)]
    [InlineData(3, false, "third-course", 0)]
    [InlineData(4, false, "third-course", 31)]
    [InlineData(5, false, "door-shutter", 31)]
    [InlineData(4, true, "third-course", 31)]
    [InlineData(5, true, "door-shutter", 31)]
    public void An_old_top_loads_at_its_stage(
      int stage,
      bool named,
      string name,
      int bands
    ) {
      var (furnace, rig) = Standing();
      FreeChimney(rig);
      foreach (BlockPos at in new[] { TopOf(rig), LoneTop().Pos }) {
        BlockEntityTunnelDoor door = Load(at, stage, named);

        TreeAttribute saved = Tree(door);
        Assert.Equal(name, saved.GetString("currentStageName"));
        Assert.Equal(
          stage == 0 ? null : FireBrick,
          saved.GetTreeAttribute("wildcards")?.GetString("common")
        );
        Assert.Equal(bands, door.BandMask);
        Assert.Equal(stage == 5, door.IsConstructed);
        Assert.False(door.IsGrown);
      }
      Run(1);
      Assert.True(furnace.StructureComplete == (stage == 5), rig.MissingReport);
    }

    // Fails when a converted top gives back another brick than the one it was built of (mutant: OldBrick tier1), or
    // not its bands.
    [Fact]
    public void A_converted_top_broken_gives_back_fire_brick_and_its_bands() {
      BlockEntityTunnelDoor door = Load(LoneTop().Pos, 5);
      var player = Player();
      int before = _world.Drops.Count;

      _world.Accessor.BreakBlock(door.Pos, player.Player);

      List<ItemStack> got = [.. _world.Drops.Skip(before)];
      int Count(string code) =>
        got.Where(s => s.Collectible.Code.ToString() == code)
          .Sum(s => s.StackSize);
      float ratio = IiexValues.RccBrokenDropsRatio;
      int[] courses = [15, 16, 15];
      Assert.InRange(
        Count(FireBrick),
        courses.Sum(n => (int)MathF.Floor(n * ratio)),
        courses.Sum(n => (int)MathF.Ceiling(n * ratio))
      );
      Assert.Equal(0, Count("game:refractorybrick-fired-tier1"));
      Assert.Equal(2, Count("iiex:band"));
      Assert.Equal(3, Count("iiex:band-thin"));
    }

    // Fails when a tile over the chimney or its ring loses the furnace, half the chimney is claimed, or the top does
    // not grow once the tile is off (mutant: FurtherCells of the middle cells alone).
    [Theory]
    [InlineData(0, 13, 0)]
    [InlineData(0, 14, 0)]
    [InlineData(-1, 13, 0)]
    [InlineData(1, 14, 1)]
    public void A_tile_over_an_old_top_holds_its_old_form(int x, int y, int z) {
      var (furnace, rig) = Standing();
      FreeChimney(rig);
      BlockPos tile = rig.Cell(x, y, z);
      _world.Accessor.SetBlock(Get(Common).Id, tile);
      BlockEntityTunnelDoor door = Load(TopOf(rig), 5);

      Run(3);

      Assert.False(door.IsGrown);
      Assert.Equal(23, Cells(door));
      Assert.All(
        Chimney(rig).Where(c => !c.Equals(tile)),
        c => Assert.Equal(0, _world.GetBlock(c).Id)
      );
      Assert.True(furnace.StructureComplete, rig.MissingReport);
      Assert.Equal(13, furnace.ChimneyTopY);
      Assert.Contains("iiex:tunneldoor-chimneyroom", Info(door));
      Assert.DoesNotContain("iiex:bf-info-topunbanded", Info(furnace));

      _world.Accessor.SetBlock(0, tile);
      Run(3);

      Assert.True(door.IsGrown);
      Assert.Equal(41, Cells(door));
      foreach (BlockPos cell in Chimney(rig)) {
        var filler = Assert.IsType<BlockEntityStructureFiller>(
          _world.GetBlockEntity(cell)
        );
        Assert.Equal(door.Pos, filler.Principal);
      }
      // The steps of the grown form, where the old third course stood square.
      Assert.Contains(
        Enumerable
          .Range(-1, 3)
          .SelectMany(x =>
            Enumerable.Range(-1, 3).Select(z => rig.Cell(x, 12, z))
          ),
        at =>
          _world.GetBlock(at) is BlockStructureFiller block
          && block.GetCollisionBoxes(_world.Accessor, at).Any(box => box.Y2 < 1)
      );
      Assert.Equal(15, furnace.ChimneyTopY);
      Assert.DoesNotContain("iiex:tunneldoor-chimneyroom", Info(door));
      Assert.True(furnace.StructureComplete, rig.MissingReport);
      Assert.True(((BlockEntityTunnelDoor)_world.Reload(door.Pos)!).IsGrown);
    }

    // Fails when the load drops the open shutter, the tank or the tally (mutant: an old top's shutter shut on
    // load).
    [Fact]
    public void An_old_top_keeps_its_shutter_tank_and_tally() {
      BlockEntityTunnelDoor door = LoneTop();
      door.Toggle();
      ReflectionHelpers.SetField(door, "_tank", Stack("game:coke", 7));
      ReflectionHelpers.SetField(door, "_tipped", 3);
      ReflectionHelpers.SetField(door, "_droppedFuel", 2);

      BlockEntityTunnelDoor loaded = Load(door.Pos, 5);

      Assert.True(loaded.IsOpen);
      Assert.Equal(7, Assert.Single(loaded.TankLoads).StackSize);
      Assert.Equal(3, Tree(loaded).GetInt("tipped"));
      Assert.Equal(2, loaded.DroppedFuelBoxes);
    }

    // Fails when an old top saved and loaded again is not what it was (mutant: the brick's kind written over
    // what the tree already holds).
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void An_old_top_saves_and_loads_the_same(int stage) {
      BlockEntityTunnelDoor door = Load(LoneTop().Pos, stage, named: true);
      string saved = Saved(door);

      var again = (BlockEntityTunnelDoor)_world.Reload(door.Pos)!;

      Assert.Equal(saved, Saved(again));
    }

    // Fails when a top from a chest is another item after the load, or is placed in the old form (mutant:
    // OnBlockPlaced leaves it ungrown).
    [Fact]
    public void A_top_from_a_chest_is_placed_in_the_new_form() {
      var chest = new ItemStack(Get(ColdBlastFurnaceLayout.TopCode));
      var loaded = new ItemStack(chest.ToBytes());
      loaded.ResolveBlockOrItem(_world.World);
      Assert.Equal(chest.Collectible.Code, loaded.Collectible.Code);

      BlockEntityTunnelDoor placed = LoneTop();

      Assert.True(placed.IsGrown);
      Assert.Equal(41, Cells(placed));
    }

    // Fails when the grown form draws an old group, as the placed part (mutant: a grown part hides nothing old),
    // its preview (mutant: the finished look takes every stage) or its item (mutant: the item draws stage 3).
    [Fact]
    public void The_new_form_draws_no_old_group() {
      var block = (BlockColdBlastTop)Get(ColdBlastFurnaceLayout.TopCode);
      BlockEntityTunnelDoor grown = LoneTop();
      BlockEntityTunnelDoor old = Load(LoneTop().Pos, 5);

      string[] hidden = grown.FrameSetup().Hidden!()!;
      Assert.Contains("OldY12Brick", hidden);
      Assert.Contains("OldY12Band", hidden);
      Assert.DoesNotContain("OldY12Brick", old.FrameSetup().Hidden!()!);
      Assert.DoesNotContain("OldY12Band", old.FrameSetup().Hidden!()!);
      string[] preview = ((IFinishedLook)block).FinishedElements;
      Assert.Contains("Stage3/*", preview);
      Assert.DoesNotContain(preview, e => e.Contains("Old"));
      Assert.All(
        block.Shape.SelectiveElements,
        e => Assert.Equal("Stage0/*", e)
      );
    }

    #endregion
  }
}
